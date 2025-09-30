using System;
using Microsoft.Extensions.Logging;

namespace EsphomeNetdaemonServer
{
    internal static class LoggerFacade
    {
        // This gets set from the Host's IServiceProvider at startup via Program
        public static ILogger? Logger { get; set; }

        public static void Log(string message)
        {
            if (Logger is not null)
            {
                Logger.LogInformation(message);
            }
            else
            {
                Console.WriteLine(message);
            }
        }

        public static void LogError(string message)
        {
            if (Logger is not null)
            {
                Logger.LogError(message);
            }
            else
            {
                Console.WriteLine(message);
            }
        }
    }
}
