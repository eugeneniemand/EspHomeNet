using System;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Google.Protobuf;
using Esphome.Api;

namespace EsphomeNetdaemonServer
{
    internal static class ClientRunner
    {
        public static async Task RunClient()
        {
            Console.WriteLine("Client: connecting to localhost:6053...");
            using var tcp = new TcpClient();
            await tcp.ConnectAsync(IPAddress.Loopback, AppConfig.Port);
            using var s = tcp.GetStream();

            // Send HelloRequest
            var hello = new HelloRequest { ClientInfo = "CSharp-TestClient", ApiVersionMajor = 1, ApiVersionMinor = 8 };
            await FramingHelpers.WritePlaintext(s, hello, messageType: 1);
            Console.WriteLine("Client: HelloRequest sent, waiting for HelloResponse...");

            var helloResp = await FramingHelpers.ReadPlaintext<HelloResponse>(s);
            Console.WriteLine($"Client: Got HelloResponse name='{helloResp.Name}', server_info='{helloResp.ServerInfo}', api={helloResp.ApiVersionMajor}.{helloResp.ApiVersionMinor}");

            // Send AuthenticationRequest if server indicated password usage (we'll just send empty)
            var authReq = new AuthenticationRequest { Password = string.Empty };
            await FramingHelpers.WritePlaintext(s, authReq, messageType: 3);
            var authResp = await FramingHelpers.ReadPlaintext<AuthenticationResponse>(s);
            Console.WriteLine($"Client: AuthenticationResponse invalid_password={authResp.InvalidPassword}");

            // Request device info
            await FramingHelpers.WritePlaintext(s, new DeviceInfoRequest(), messageType: 9);
            var devInfo = await FramingHelpers.ReadPlaintext<DeviceInfoResponse>(s);
            Console.WriteLine($"Client: DeviceInfo name='{devInfo.Name}', mac='{devInfo.MacAddress}'");

            // Ask for list entities
            await FramingHelpers.WritePlaintext(s, new ListEntitiesRequest(), messageType: 11);
            // Read announced ListEntitiesSensorResponse
            var listEnt = await FramingHelpers.ReadPlaintext<ListEntitiesSensorResponse>(s);
            Console.WriteLine($"Client: Listed entity '{listEnt.ObjectId}' name='{listEnt.Name}' unit='{listEnt.UnitOfMeasurement}'");
            var done = await FramingHelpers.ReadPlaintext<ListEntitiesDoneResponse>(s);
            Console.WriteLine("Client: ListEntitiesDone received");

            // Subscribe to states
            await FramingHelpers.WritePlaintext(s, new SubscribeStatesRequest(), messageType: 20);
            // Read one sensor state
            var state = await FramingHelpers.ReadPlaintext<SensorStateResponse>(s);
            Console.WriteLine($"Client: Sensor state key={state.Key} value={state.State}");

            Console.WriteLine("Client: test finished");
        }
    }
}
