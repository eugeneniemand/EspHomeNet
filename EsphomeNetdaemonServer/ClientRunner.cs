using System;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Google.Protobuf;
using Esphome.Api;
using Microsoft.Extensions.Logging;

namespace EsphomeNetdaemonServer
{
    public class ClientRunner
    {
        private readonly IFramingHelpers _framing;
        private readonly Microsoft.Extensions.Logging.ILogger<ClientRunner> _logger;

        public ClientRunner(IFramingHelpers framing, Microsoft.Extensions.Logging.ILogger<ClientRunner> logger)
        {
            _framing = framing;
            _logger = logger;
        }

        public async Task RunClient()
        {
            _logger.LogInformation("Client: connecting to localhost:{port}...", AppConfig.Port);
            using var tcp = new TcpClient();
            await tcp.ConnectAsync(IPAddress.Loopback, AppConfig.Port);
            using var s = tcp.GetStream();

            // Send HelloRequest
            var hello = new HelloRequest { ClientInfo = "CSharp-TestClient", ApiVersionMajor = 1, ApiVersionMinor = 8 };
            await _framing.WritePlaintext(s, hello, messageType: 1);
            _logger.LogInformation("Client: HelloRequest sent, waiting for HelloResponse...");

            var helloResp = await _framing.ReadPlaintext<HelloResponse>(s);
            _logger.LogInformation("Client: Got HelloResponse name='{name}', server_info='{info}', api={major}.{minor}", helloResp.Name, helloResp.ServerInfo, helloResp.ApiVersionMajor, helloResp.ApiVersionMinor);

            var authReq = new AuthenticationRequest { Password = string.Empty };
            await _framing.WritePlaintext(s, authReq, messageType: 3);
            var authResp = await _framing.ReadPlaintext<AuthenticationResponse>(s);
            _logger.LogInformation("Client: AuthenticationResponse invalid_password={invalid}", authResp.InvalidPassword);

            await _framing.WritePlaintext(s, new DeviceInfoRequest(), messageType: 9);
            var devInfo = await _framing.ReadPlaintext<DeviceInfoResponse>(s);
            _logger.LogInformation("Client: DeviceInfo name='{name}', mac='{mac}'", devInfo.Name, devInfo.MacAddress);

            await _framing.WritePlaintext(s, new ListEntitiesRequest(), messageType: 11);
            var listEnt = await _framing.ReadPlaintext<ListEntitiesSensorResponse>(s);
            _logger.LogInformation("Client: Listed entity '{objectId}' name='{name}' unit='{unit}'", listEnt.ObjectId, listEnt.Name, listEnt.UnitOfMeasurement);
            var done = await _framing.ReadPlaintext<ListEntitiesDoneResponse>(s);
            _logger.LogInformation("Client: ListEntitiesDone received");

            await _framing.WritePlaintext(s, new SubscribeStatesRequest(), messageType: 20);
            var state = await _framing.ReadPlaintext<SensorStateResponse>(s);
            _logger.LogInformation("Client: Sensor state key={key} value={value}", state.Key, state.State);

            _logger.LogInformation("Client: test finished");
        }
    }
}
