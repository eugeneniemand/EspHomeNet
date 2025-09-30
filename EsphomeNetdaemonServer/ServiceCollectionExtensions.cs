using Microsoft.Extensions.DependencyInjection;

namespace EsphomeNetdaemonServer
{
    public static class ServiceCollectionExtensions
    {
        /// <summary>
        /// Registers the Esphome server and its internal dependencies in one call.
        /// </summary>
        public static IServiceCollection AddEsphomeServer(this IServiceCollection services)
        {
            services.AddSingleton<IEsphomeServer, EsphomeServer>();
            services.AddSingleton<IFramingHelpers, FramingHelpers>();
            services.AddTransient<ConnectionHandler>();
            services.AddTransient<ClientRunner>();
            services.AddHostedService<HostedEsphomeService>();
            return services;
        }
    }
}
