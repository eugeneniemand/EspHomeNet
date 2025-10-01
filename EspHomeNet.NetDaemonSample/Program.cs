using System;
using System.Threading.Tasks;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NetDaemon.AppModel;
using NetDaemon.Runtime;
using EspHomeNet;

namespace EspHomeNet.NetDaemonSample
{
    internal static class Program
    {
        static async Task Main(string[] args)
        {
            await Host.CreateDefaultBuilder(args)
                .UseNetDaemonAppSettings()
                .UseNetDaemonRuntime()
                .ConfigureServices((ctx, services) =>
                {
                    services
                        .AddNetDaemonAppModel()       // ensure AppModel services exist
                        .AddNetDaemonStateManager()
                        .AddAppsFromAssembly(Assembly.GetExecutingAssembly())
                        .AddLogging(builder =>
                        {
                            builder.AddConsole();
                            builder.SetMinimumLevel(LogLevel.Information);
                            builder.AddFilter("NetDaemon", LogLevel.Information);
                            builder.AddFilter("NetDaemon.AppModel", LogLevel.Information);
                            builder.AddFilter("NetDaemon.Runtime", LogLevel.Information);
                            builder.AddFilter("Microsoft.Hosting", LogLevel.Warning);
                        })
                        .AddEsphomeServer();
                })
                .Build()
                .RunAsync()
                .ConfigureAwait(false);
        }
    }
}

