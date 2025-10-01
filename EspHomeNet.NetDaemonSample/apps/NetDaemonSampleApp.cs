using System;
using System.Reactive.Linq;
using EspHomeNet;
using Microsoft.Extensions.Logging;
using NetDaemon.AppModel;
using NetDaemon.HassModel;
using NetDaemon.HassModel.Integration;

namespace EspHomeNet.NetDaemonSample;

[NetDaemonApp]
public class NetDaemonSampleApp : IAsyncInitializable
{
    private readonly IEsphomeServer _server;
    private readonly ILogger<NetDaemonSampleApp> _logger;

    public NetDaemonSampleApp(IHaContext ha, IEsphomeServer server, ILogger<NetDaemonSampleApp> logger)
    {
        _server = server ?? throw new ArgumentNullException(nameof(server));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        _logger.LogInformation("App Started");

        ha.Entity("input_button.test_routine")
            .StateAllChanges()
            .Subscribe(_ =>
            {
                _logger.LogInformation("Button pressed");
                RegisterEntities();
                _server.UpdateEntityValue(100, 1f);
            });
    }

    public Task InitializeAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("✅ MyFirstApp initialised!");
        return Task.CompletedTask;
    }

    private void RegisterEntities()
    {
        var sensor = new SensorEntity
        {
            Key = 100,
            ObjectId = "netdaemon_button_counter",
            Name = "NetDaemon Button Counter",
            UnitOfMeasurement = "",
            AccuracyDecimals = 0,
            Icon = "mdi:counter"
        };

        var added = _server.RegisterEntity(sensor);
        if (added)
        {
            _logger.LogInformation("Registered sensor {objectId}", sensor.ObjectId);
        }
        else
        {
            _logger.LogInformation("Sensor {objectId} already registered", sensor.ObjectId);
        }
    }
}

