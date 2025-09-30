using System;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace EsphomeNetdaemonServer
{
    internal static class Program
    {
        static async Task Main(string[] args)
        {
            // start host (client mode is handled after the host is built so DI can resolve ClientRunner)

            using var host = Host.CreateDefaultBuilder(args)
                .ConfigureServices((context, services) =>
                {
                    services.AddLogging();
                    services.AddSingleton<IEsphomeServer, EsphomeServer>();
                    services.AddSingleton<IFramingHelpers, FramingHelpers>();
                    services.AddTransient<ConnectionHandler>();
                    services.AddTransient<ClientRunner>();
                    services.AddHostedService<HostedEsphomeService>();
                })
                .Build();

            if (args.Length > 0 && args[0].Equals("client", StringComparison.OrdinalIgnoreCase))
            {
                // Resolve ClientRunner from DI and run it (useful for testing)
                using var scope = host.Services.CreateScope();
                var runner = scope.ServiceProvider.GetRequiredService<ClientRunner>();
                await runner.RunClient();
                return;
            }

            await host.RunAsync();
        }
    }
}
