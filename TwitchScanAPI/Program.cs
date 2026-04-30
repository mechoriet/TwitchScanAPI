using System;
using System.Threading;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Hosting;

namespace TwitchScanAPI
{
    public class Program
    {
        public static void Main(string[] args)
        {
            // Set ThreadPool limits to control thread creation
            // Min threads: reduces thread injection delays (default behavior is 1 thread/sec under pressure)
            // Max threads: hard limit to prevent runaway thread creation
            ThreadPool.SetMinThreads(workerThreads: 50, completionPortThreads: 50);
            ThreadPool.SetMaxThreads(workerThreads: 300, completionPortThreads: 300);

            Console.WriteLine($"ThreadPool configured - Min Workers: 100, Min IO: 100");
            LogThreadPoolInfo();

            CreateHostBuilder(args).Build().Run();
        }

        private static void LogThreadPoolInfo()
        {
            ThreadPool.GetMinThreads(out var minWorker, out var minIo);
            ThreadPool.GetMaxThreads(out var maxWorker, out var maxIo);
            ThreadPool.GetAvailableThreads(out var availWorker, out var availIo);

            Console.WriteLine($"ThreadPool Info - Min: ({minWorker}, {minIo}), Max: ({maxWorker}, {maxIo}), Available: ({availWorker}, {availIo})");
        }

        private static IHostBuilder CreateHostBuilder(string[] args)
        {
            return Host.CreateDefaultBuilder(args)
                .ConfigureWebHostDefaults(webBuilder => { webBuilder.UseStartup<Startup>(); });
        }
    }
}