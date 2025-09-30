using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace EsphomeNetdaemonServer
{
    public class HostedEsphomeService : IHostedService, IDisposable
    {
        private readonly IEsphomeServer _server;
        private readonly IServiceProvider _services;
        private readonly ILogger<HostedEsphomeService> _logger;
        private TcpListener? _listener;
        private CancellationTokenSource? _cts;

        public HostedEsphomeService(IEsphomeServer server, IServiceProvider services, ILogger<HostedEsphomeService> logger)
        {
            _server = server ?? throw new ArgumentNullException(nameof(server));
            _services = services ?? throw new ArgumentNullException(nameof(services));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public Task StartAsync(CancellationToken cancellationToken)
        {
            _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _listener = new TcpListener(IPAddress.Any, AppConfig.Port);
            _listener.Start();
            _logger.LogInformation("HostedEsphomeService listening on {port}", AppConfig.Port);
            _ = Task.Run(() => AcceptLoop(_cts.Token));
            return Task.CompletedTask;
        }

        private async Task AcceptLoop(CancellationToken ct)
        {
            try
            {
                while (!ct.IsCancellationRequested && _listener != null)
                {
                    var client = await _listener.AcceptTcpClientAsync(ct);
                    // Resolve a ConnectionHandler from DI per-connection so it gets its ILogger and framing injected
                    var scope = _services.CreateScope();
                    var handler = scope.ServiceProvider.GetRequiredService<ConnectionHandler>();
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            await handler.HandleClient(client);
                        }
                        finally
                        {
                            scope.Dispose();
                        }
                    }, ct);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                _logger.LogError(ex, "HostedEsphomeService accept loop error");
            }
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            _cts?.Cancel();
            try { _listener?.Stop(); } catch { }
            return Task.CompletedTask;
        }

        public void Dispose()
        {
            _cts?.Dispose();
            try { _listener?.Stop(); } catch { }
        }
    }
}
