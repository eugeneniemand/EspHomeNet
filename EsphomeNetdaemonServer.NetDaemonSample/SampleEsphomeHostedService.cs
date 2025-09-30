using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EsphomeNetdaemonServer.NetDaemonSample
{
    public class SampleEsphomeHostedService : IHostedService, IDisposable
    {
        private readonly EsphomeNetdaemonServer.IEsphomeServer _server;
        private readonly ILogger<SampleEsphomeHostedService> _logger;
        private Timer? _timer;

        public SampleEsphomeHostedService(EsphomeNetdaemonServer.IEsphomeServer server, ILogger<SampleEsphomeHostedService> logger)
        {
            _server = server ?? throw new ArgumentNullException(nameof(server));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public Task StartAsync(CancellationToken cancellationToken)
        {
            // Register an example sensor entity on startup.
            var sensor = new EsphomeNetdaemonServer.SensorEntity
            {
                Key = 100,
                ObjectId = "netdaemon_sample_temp",
                Name = "NetDaemon Sample Temperature",
                UnitOfMeasurement = "°C",
                AccuracyDecimals = 1,
                Icon = "mdi:thermometer"
            };
            var added = _server.RegisterEntity(sensor);
            _logger.LogInformation("Sample host: registered sensor {objectId} (added={added})", sensor.ObjectId, added);

            // Start a background monitor that watches for subscribers and starts/stops periodic updates.
            _ = Task.Run(async () => await MonitorSubscribersAsync(sensor.Key, CancellationToken.None));

            return Task.CompletedTask;
        }

        private async Task MonitorSubscribersAsync(int key, CancellationToken ct)
        {
            _logger.LogInformation("Sample host: monitoring for subscribers; will start updates when a client subscribes.");

            try
            {
                int lastCount = _server.SubscriberCount;
                while (!ct.IsCancellationRequested)
                {
                    int current = _server.SubscriberCount;
                    if (current > 0 && _timer == null)
                    {
                        _logger.LogInformation("Sample host: detected {count} subscriber(s). Starting periodic updates.", current);
                        _timer = new Timer(DoUpdate, key, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5));
                    }
                    else if (current == 0 && _timer != null)
                    {
                        _logger.LogInformation("Sample host: no subscribers present. Stopping periodic updates.");
                        _timer?.Change(Timeout.Infinite, 0);
                        _timer?.Dispose();
                        _timer = null;
                    }

                    lastCount = current;
                    await Task.Delay(500, ct).ContinueWith(_ => { });
                }
            }
            catch (OperationCanceledException) { }
        }

        private void DoUpdate(object? state)
        {
            if (state is not int key) return;
            var rnd = new Random();
            float value = 20.0f + (float)rnd.NextDouble() * 5;
            var ok = _server.UpdateEntityValue(key, value);
            if (ok) _logger.LogInformation("Sample host: updated sensor {key} -> {value}", key, value);
            else _logger.LogWarning("Sample host: failed to update sensor {key}", key);
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            _timer?.Change(Timeout.Infinite, 0);
            return Task.CompletedTask;
        }

        public void Dispose()
        {
            _timer?.Dispose();
        }
    }
}

