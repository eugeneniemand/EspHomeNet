using System;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace EsphomeNetdaemonServer
{
    internal static class Program
    {
        static async Task Main(string[] args)
        {
            // optional client helper
            if (args.Length > 0 && args[0].Equals("client", StringComparison.OrdinalIgnoreCase))
            {
                await ClientRunner.RunClient();
                return;
            }

            var listener = new TcpListener(IPAddress.Any, AppConfig.Port);
            listener.Start();
            Console.WriteLine($"ESPHome server listening on {AppConfig.Port}… (run with 'client' arg to exercise)");

            while (true)
            {
                var client = await listener.AcceptTcpClientAsync();
                _ = Task.Run(() => new ConnectionHandler().HandleClient(client));
            }
        }
    }
}
