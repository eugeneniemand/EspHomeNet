using System;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf;
using Esphome.Api;
using Microsoft.Extensions.Logging;

namespace EspHomeNet
{
    public class ConnectionHandler
    {
        private readonly IEsphomeServer _server;
        private readonly IFramingHelpers _framing;
        private readonly ILogger<ConnectionHandler> _logger;

        public ConnectionHandler(IEsphomeServer server, IFramingHelpers framing, ILogger<ConnectionHandler> logger)
        {
            _server = server ?? throw new ArgumentNullException(nameof(server));
            _framing = framing ?? throw new ArgumentNullException(nameof(framing));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async Task HandleClient(TcpClient client)
        {
            using var stream = client.GetStream();
            int disconnectInitiated = 0;
            EventHandler<EntityRegisteredEventArgs>? entityRegisteredHandler = null;
            // single sender used to push frames to this connection when the server broadcasts
            Func<IMessage, int, Task> sender = async (msg, type) =>
            {
                try
                {
                    await _framing.WritePlaintext(stream, msg, type);
                }
                catch { /* ignore */ }
            };
            try
            {
                _logger.LogInformation("Accepted connection from {remote}", client.Client.RemoteEndPoint);

                var helloRaw = await _framing.ReadRawPlaintext(stream);
                if (helloRaw.MsgType != 1)
                {
                    _logger.LogWarning("Warning: expected HelloRequest (1) but got msgType={msgType}", helloRaw.MsgType);
                }
                var helloReq = HelloRequest.Parser.ParseFrom(helloRaw.Payload);
                await _framing.WritePlaintext(stream, new HelloResponse
                {
                    ApiVersionMajor = helloReq.ApiVersionMajor,
                    ApiVersionMinor = helloReq.ApiVersionMinor,
                    ServerInfo = "ESPHomeNet",
                    Name = "esphomenet"
                }, messageType: 2);

                var firstRaw = await _framing.ReadRawPlaintext(stream);
                RawMsg? pendingPreDeviceRaw = null;
                if (firstRaw.MsgType == 3)
                {
                    var connectReq = AuthenticationRequest.Parser.ParseFrom(firstRaw.Payload);
                    await _framing.WritePlaintext(stream, new AuthenticationResponse { InvalidPassword = false }, messageType: 4);
                }
                else
                {
                    pendingPreDeviceRaw = firstRaw;
                }

                var rand = new Random();
                bool sawDeviceInfo = false;
                while (client.Connected && !sawDeviceInfo)
                {
                    var raw = pendingPreDeviceRaw ?? await _framing.ReadRawPlaintext(stream);
                    pendingPreDeviceRaw = null;
                    _logger.LogInformation("Pre-device routing incoming msgType={msgType} size={size}", raw.MsgType, raw.Payload.Length);
                    switch (raw.MsgType)
                    {
                        case 9:
                            var devInfoReq2 = DeviceInfoRequest.Parser.ParseFrom(raw.Payload);
                            await _framing.WritePlaintext(stream, new DeviceInfoResponse
                            {
                                Name = "esphomenet",
                                FriendlyName = "ESPHomeNet",
                                MacAddress = "DE:AD:BE:EF:00:01",
                                EsphomeVersion = "v0.1",
                                Manufacturer = "ESPHomeNet",
                                Model = "VirtualDevice",
                                ApiEncryptionSupported = false
                            }, messageType: 10);
                            sawDeviceInfo = true;
                            break;

                        case 7:
                            await _framing.WritePlaintext(stream, new PingResponse(), messageType: 8);
                            _logger.LogInformation("Replied to PingRequest with PingResponse (pre-device)");
                            break;

                        case 5:
                            await _framing.WritePlaintext(stream, new DisconnectResponse(), messageType: 6);
                            _logger.LogInformation("Received DisconnectRequest (pre-device); replying and closing connection");
                            client.Close();
                            break;

                        case 11:
                            // ListEntitiesRequest - enumerate server registry and send appropriate ListEntities responses
                            try
                            {
                                foreach (var ent in _server?.Registry.GetAll() ?? Array.Empty<Entity>())
                                {
                                    if (ent is SensorEntity se)
                                    {
                                        await _framing.WritePlaintext(stream, new ListEntitiesSensorResponse
                                        {
                                            ObjectId = se.ObjectId,
                                            Key = (uint)se.Key,
                                            Name = se.Name,
                                            UnitOfMeasurement = se.UnitOfMeasurement,
                                            AccuracyDecimals = se.AccuracyDecimals,
                                            Icon = se.Icon
                                        }, messageType: 16);
                                    }
                                    else
                                    {
                                        // For other entity types we could extend here
                                    }
                                }
                                await _framing.WritePlaintext(stream, new ListEntitiesDoneResponse { }, messageType: 19);
                            }
                            catch (Exception ex)
                            {
                                _logger.LogError(ex, "Error while listing entities");
                            }
                            break;

                        case 20:
                            // SubscribeStatesRequest - subscribe this connection to server broadcasts
                            try
                            {
                                _server?.SubscribeConnection(sender);
                                // send the current state for sensors immediately if available
                                foreach (var ent in _server?.Registry.GetAll() ?? Array.Empty<Entity>())
                                {
                                    if (ent is SensorEntity se && se.LastValue is float lv)
                                    {
                                        await _framing.WritePlaintext(stream, new SensorStateResponse { Key = (uint)se.Key, State = lv }, messageType: 25);
                                    }
                                }
                            }
                            catch (Exception ex)
                            {
                                _logger.LogError(ex, "Failed to subscribe to states");
                            }
                            break;

                        case 28:
                            try
                            {
                                var req = SubscribeLogsRequest.Parser.ParseFrom(raw.Payload);
                                _logger.LogInformation("Client requested logs level={level} (pre-device)", req.Level);
                                var initialLog = new SubscribeLogsResponse { Level = req.Level, Message = Google.Protobuf.ByteString.CopyFromUtf8("[sim] Connected") };
                                await _framing.WritePlaintext(stream, initialLog, messageType: 29);
                            }
                            catch (Exception ex)
                            {
                                _logger.LogError(ex, "Failed to parse SubscribeLogsRequest (pre-device)");
                            }
                            break;

                        default:
                            _logger.LogInformation("Unhandled pre-device message type {msgType} — ignoring.", raw.MsgType);
                            break;
                    }
                }

                if (_server is not null)
                {
                    entityRegisteredHandler = (s, args) =>
                    {
                        if (Interlocked.Exchange(ref disconnectInitiated, 1) != 0) return;
                        _logger.LogInformation("Entity {objectId} registered; forcing client reconnect", args.Entity.ObjectId);
                        _ = Task.Run(async () =>
                        {
                            try
                            {
                                await _framing.WritePlaintext(stream, new DisconnectResponse(), messageType: 6);
                            }
                            catch (Exception ex)
                            {
                                _logger.LogDebug(ex, "Failed to send DisconnectResponse during forced reconnect");
                            }
                            finally
                            {
                                try
                                {
                                    client.Close();
                                }
                                catch
                                {
                                    // ignore
                                }
                            }
                        });
                    };
                    _server.EntityRegistered += entityRegisteredHandler;
                }
                _server?.SubscribeConnection(sender);

                while (client.Connected)
                {
                    var raw = await _framing.ReadRawPlaintext(stream);
                    _logger.LogInformation("Routing incoming msgType={msgType} size={size}", raw.MsgType, raw.Payload.Length);
                    switch (raw.MsgType)
                    {
                        case 7:
                            try
                            {
                                await _framing.WritePlaintext(stream, new PingResponse(), messageType: 8);
                                _logger.LogInformation("Replied to PingRequest with PingResponse");
                            }
                            catch (Exception ex)
                            {
                                _logger.LogError(ex, "Error replying to Ping");
                            }
                            break;

                        case 5:
                            try
                            {
                                await _framing.WritePlaintext(stream, new DisconnectResponse(), messageType: 6);
                                _logger.LogInformation("Received DisconnectRequest; replying and closing connection");
                                client.Close();
                            }
                            catch (Exception ex)
                            {
                                _logger.LogError(ex, "Error handling DisconnectRequest");
                            }
                            break;

                        case 11:
                            // ListEntitiesRequest - enumerate server registry and send appropriate ListEntities responses
                            try
                            {
                                foreach (var ent in _server?.Registry.GetAll() ?? Array.Empty<Entity>())
                                {
                                    if (ent is SensorEntity se)
                                    {
                                        await _framing.WritePlaintext(stream, new ListEntitiesSensorResponse
                                        {
                                            ObjectId = se.ObjectId,
                                            Key = (uint)se.Key,
                                            Name = se.Name,
                                            UnitOfMeasurement = se.UnitOfMeasurement,
                                            AccuracyDecimals = se.AccuracyDecimals,
                                            Icon = se.Icon
                                        }, messageType: 16);
                                    }
                                }
                                await _framing.WritePlaintext(stream, new ListEntitiesDoneResponse { }, messageType: 19);
                            }
                            catch (Exception ex)
                            {
                                _logger.LogError(ex, "Error while listing entities");
                            }
                            break;

                        case 20:
                            // SubscribeStatesRequest - subscribe this connection to server broadcasts
                            try
                            {
                                _server?.SubscribeConnection(sender);
                                // send the current state for sensors immediately if available
                                foreach (var ent in _server?.Registry.GetAll() ?? Array.Empty<Entity>())
                                {
                                    if (ent is SensorEntity se && se.LastValue is float lv)
                                    {
                                        await _framing.WritePlaintext(stream, new SensorStateResponse { Key = (uint)se.Key, State = lv }, messageType: 25);
                                    }
                                }
                            }
                            catch (Exception ex)
                            {
                                _logger.LogError(ex, "Failed to subscribe to states");
                            }
                            break;

                        case 28:
                            try
                            {
                                var req = SubscribeLogsRequest.Parser.ParseFrom(raw.Payload);
                                _logger.LogInformation("Client requested logs level={level}", req.Level);
                                var initialLog = new SubscribeLogsResponse { Level = req.Level, Message = Google.Protobuf.ByteString.CopyFromUtf8("[sim] Connected") };
                                await _framing.WritePlaintext(stream, initialLog, messageType: 29);
                            }
                            catch (Exception ex)
                            {
                                _logger.LogError(ex, "Failed to parse SubscribeLogsRequest");
                            }
                            break;

                        default:
                            _logger.LogInformation("Unhandled incoming message type {msgType} — ignoring.", raw.MsgType);
                            break;
                    }
                }
            }
            catch (Exception ex)
            {
                if (IsExpectedDisconnect(ex, disconnectInitiated))
                {
                    _logger.LogDebug("Client connection closed: {message}", ex.Message);
                }
                else
                {
                    _logger.LogError(ex, "Client handler exception");
                }
            }
            finally
            {
                if (_server is not null && entityRegisteredHandler is not null)
                {
                    _server.EntityRegistered -= entityRegisteredHandler;
                }
                _server?.UnsubscribeConnection(sender);
            }
        }

        private static bool IsExpectedDisconnect(Exception ex, int disconnectInitiated)
        {
            if (disconnectInitiated != 0 && ex is IOException)
            {
                return true;
            }

            if (ex is IOException ioEx && ioEx.InnerException is SocketException socketEx &&
                (socketEx.SocketErrorCode == SocketError.ConnectionReset || socketEx.SocketErrorCode == SocketError.ConnectionAborted))
            {
                return true;
            }

            if (ex is SocketException socket &&
                (socket.SocketErrorCode == SocketError.ConnectionReset || socket.SocketErrorCode == SocketError.ConnectionAborted))
            {
                return true;
            }

            if (ex is ObjectDisposedException)
            {
                return true;
            }

            return false;
        }
    }
}

