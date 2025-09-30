using System;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Threading.Tasks;
using Google.Protobuf;
using Esphome.Api;

namespace EsphomeNetdaemonServer
{
    internal class ConnectionHandler
    {
    // Use FramingHelpers.RawMsg for raw frames

        public async Task HandleClient(TcpClient client)
        {
            using var stream = client.GetStream();
            try
            {
                Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Accepted connection from {client.Client.RemoteEndPoint}");

                // Read HelloRequest (validate numeric message type)
                var helloRaw = await FramingHelpers.ReadRawPlaintext(stream);
                if (helloRaw.MsgType != 1)
                {
                    Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Warning: expected HelloRequest (1) but got msgType={helloRaw.MsgType}");
                }
                var helloReq = HelloRequest.Parser.ParseFrom(helloRaw.Payload);
                // Reply Hello
                await FramingHelpers.WritePlaintext(stream, new HelloResponse
                {
                    ApiVersionMajor = helloReq.ApiVersionMajor,
                    ApiVersionMinor = helloReq.ApiVersionMinor,
                    ServerInfo = "CSharp-ESPHome-Sim",
                    Name = "netdaemon-node"
                }, messageType: 2);

                // Read the next frame — it may be an AuthenticationRequest, but some clients skip
                // authentication (or send DeviceInfo/SubscribeLogs early). Read one raw frame and
                // branch: if it's auth, handle it; otherwise hand the frame into the pre-device loop.
                var firstRaw = await FramingHelpers.ReadRawPlaintext(stream);
                bool respondedAuth = false;
                FramingHelpers.RawMsg? pendingPreDeviceRaw = null;
                if (firstRaw.MsgType == 3)
                {
                    // Authentication
                    var connectReq = AuthenticationRequest.Parser.ParseFrom(firstRaw.Payload);
                    await FramingHelpers.WritePlaintext(stream, new AuthenticationResponse { InvalidPassword = false }, messageType: 4);
                    respondedAuth = true;
                }
                else
                {
                    // Not an auth frame — pass it to the pre-device routing loop below
                    pendingPreDeviceRaw = firstRaw;
                }

                // After authentication (if any) we don't assume the device_info request is next; some clients may
                // request logs or other things early. Read raw frames and handle them until we see
                // DeviceInfoRequest (msgType=9), then reply and continue with the normal routing loop.
                var rand = new Random();
                bool sawDeviceInfo = false;
                while (client.Connected && !sawDeviceInfo)
                {
                    // If we already have a pending frame (the one we read above), handle it first
                    var raw = pendingPreDeviceRaw ?? await FramingHelpers.ReadRawPlaintext(stream);
                    pendingPreDeviceRaw = null;
                    Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Pre-device routing incoming msgType={raw.MsgType} size={raw.Payload.Length}");
                    switch (raw.MsgType)
                    {
                        case 9: // DeviceInfoRequest
                            var devInfoReq2 = DeviceInfoRequest.Parser.ParseFrom(raw.Payload);
                            await FramingHelpers.WritePlaintext(stream, new DeviceInfoResponse
                            {
                                Name = "netdaemon-node",
                                FriendlyName = "NetDaemon Node",
                                MacAddress = "DE:AD:BE:EF:00:01",
                                EsphomeVersion = "CSharp-Prototype",
                                Manufacturer = "You",
                                Model = "VirtualDevice",
                                ApiEncryptionSupported = false
                            }, messageType: 10);
                            sawDeviceInfo = true;
                            break;

                        case 7: // PingRequest
                            await FramingHelpers.WritePlaintext(stream, new PingResponse(), messageType: 8);
                            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Replied to PingRequest with PingResponse (pre-device)");
                            break;

                        case 5: // DisconnectRequest
                            await FramingHelpers.WritePlaintext(stream, new DisconnectResponse(), messageType: 6);
                            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Received DisconnectRequest (pre-device); replying and closing connection");
                            client.Close();
                            break;

                        case 11: // ListEntitiesRequest
                            await FramingHelpers.WritePlaintext(stream, new ListEntitiesSensorResponse
                            {
                                ObjectId = "example_temp",
                                Key = 1,
                                Name = "Example Temperature",
                                UnitOfMeasurement = "°C",
                                AccuracyDecimals = 1,
                                Icon = "mdi:thermometer"
                            }, messageType: 16);
                            await FramingHelpers.WritePlaintext(stream, new ListEntitiesDoneResponse { }, messageType: 19);
                            break;

                        case 20: // SubscribeStatesRequest
                            // spawn state sender but continue waiting for device_info
                            _ = Task.Run(async () =>
                            {
                                while (client.Connected)
                                {
                                    float value = 20.0f + (float)rand.NextDouble() * 5;
                                    try
                                    {
                                        await FramingHelpers.WritePlaintext(stream, new SensorStateResponse { Key = 1, State = value }, messageType: 25);
                                        Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Sent SensorState key=1 value={value} (pre-device)");
                                    }
                                    catch { break; }
                                    await Task.Delay(TimeSpan.FromSeconds(5));
                                }
                            });
                            break;

                        case 28: // SubscribeLogsRequest
                            try
                            {
                                var req = SubscribeLogsRequest.Parser.ParseFrom(raw.Payload);
                                Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Client requested logs level={req.Level} (pre-device)");
                                // Send a first log line to unblock clients; do not send an empty ack which causes
                                // the CLI to print a timestamp-only blank line.
                                var initialLog = new SubscribeLogsResponse { Level = req.Level, Message = Google.Protobuf.ByteString.CopyFromUtf8("[sim] Connected") };
                                await FramingHelpers.WritePlaintext(stream, initialLog, messageType: 29);
                            }
                            catch (Exception ex)
                            {
                                Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Failed to parse SubscribeLogsRequest (pre-device): {ex.Message}");
                            }
                            break;

                        default:
                            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Unhandled pre-device message type {raw.MsgType} — ignoring.");
                            break;
                    }
                }

                // After we've seen and replied to DeviceInfoRequest, continue to the main routing loop.
                while (client.Connected)
                {
                    var raw = await FramingHelpers.ReadRawPlaintext(stream);
                    Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Routing incoming msgType={raw.MsgType} size={raw.Payload.Length}");
                    switch (raw.MsgType)
                    {
                        case 7: // PingRequest
                            // Reply with PingResponse (id=8)
                            try
                            {
                                await FramingHelpers.WritePlaintext(stream, new PingResponse(), messageType: 8);
                                Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Replied to PingRequest with PingResponse");
                            }
                            catch (Exception ex)
                            {
                                Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Error replying to Ping: {ex.Message}");
                            }
                            break;

                        case 5: // DisconnectRequest
                            try
                            {
                                await FramingHelpers.WritePlaintext(stream, new DisconnectResponse(), messageType: 6);
                                Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Received DisconnectRequest; replying and closing connection");
                                client.Close();
                            }
                            catch (Exception ex)
                            {
                                Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Error handling DisconnectRequest: {ex.Message}");
                            }
                            break;

                        case 11: // ListEntitiesRequest
                            // Announce a single sensor entity
                            await FramingHelpers.WritePlaintext(stream, new ListEntitiesSensorResponse
                            {
                                ObjectId = "example_temp",
                                Key = 1,
                                Name = "Example Temperature",
                                UnitOfMeasurement = "°C",
                                AccuracyDecimals = 1,
                                Icon = "mdi:thermometer"
                            }, messageType: 16);
                            await FramingHelpers.WritePlaintext(stream, new ListEntitiesDoneResponse { }, messageType: 19);
                            break;

                        case 20: // SubscribeStatesRequest
                            // Start sending periodic sensor state updates on the same connection
                            _ = Task.Run(async () =>
                            {
                                while (client.Connected)
                                {
                                    float value = 20.0f + (float)rand.NextDouble() * 5;
                                    try
                                    {
                                        await FramingHelpers.WritePlaintext(stream, new SensorStateResponse
                                        {
                                            Key = 1,
                                            State = value
                                        }, messageType: 25);
                                        Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Sent SensorState key=1 value={value}");
                                    }
                                    catch (Exception ex)
                                    {
                                        Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Error sending state: {ex.Message}");
                                        break;
                                    }
                                    await Task.Delay(TimeSpan.FromSeconds(5));
                                }
                            });
                            break;

                        case 28: // SubscribeLogsRequest
                            // Parse request to know the requested log level (optional) and respond with a SubscribeLogsResponse
                            try
                            {
                                var req = SubscribeLogsRequest.Parser.ParseFrom(raw.Payload);
                                Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Client requested logs level={req.Level}");
                                // Send a first log line to unblock clients; avoid sending an empty ack which
                                // causes the CLI to display a timestamp-only blank line.
                                var initialLog = new SubscribeLogsResponse { Level = req.Level, Message = Google.Protobuf.ByteString.CopyFromUtf8("[sim] Connected") };
                                await FramingHelpers.WritePlaintext(stream, initialLog, messageType: 29);
                            }
                            catch (Exception ex)
                            {
                                Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Failed to parse SubscribeLogsRequest: {ex.Message}");
                            }
                            break;

                        default:
                            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Unhandled incoming message type {raw.MsgType} — ignoring.");
                            break;
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Client handler exception: {ex.Message}");
            }
        }
    }
}
