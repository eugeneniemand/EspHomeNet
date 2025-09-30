using System;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EsphomeNetdaemonServer.NetDaemonSample
{
    internal static class Program
    {
        static async Task Main(string[] args)
        {
            using var host = Host.CreateDefaultBuilder(args)
                .ConfigureServices((ctx, services) =>
                {
                    services.AddLogging(builder => builder.AddConsole());
                    // Register the Esphome server and its internal dependencies
                    services.AddEsphomeServer();
                    services.AddHostedService<SampleEsphomeHostedService>();
                })
                .Build();

            await host.RunAsync();
        }
    }
}

