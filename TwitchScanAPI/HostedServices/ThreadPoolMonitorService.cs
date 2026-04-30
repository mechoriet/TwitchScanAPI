using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace TwitchScanAPI.HostedServices
{
    /// <summary>
    /// Monitors ThreadPool pressure and logs statistics periodically
    /// </summary>
    public class ThreadPoolMonitorService : BackgroundService
    {
        private readonly TimeSpan _logInterval = TimeSpan.FromSeconds(30);
        private readonly ILogger<ThreadPoolMonitorService> _logger;

        public ThreadPoolMonitorService(ILogger<ThreadPoolMonitorService> logger)
        {
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    LogThreadPoolStats();
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error logging ThreadPool stats");
                }

                await Task.Delay(_logInterval, stoppingToken);
            }
        }

        private void LogThreadPoolStats()
        {
            ThreadPool.GetMinThreads(out var minWorker, out var minIo);
            ThreadPool.GetMaxThreads(out var maxWorker, out var maxIo);
            ThreadPool.GetAvailableThreads(out var availWorker, out var availIo);

            var busyWorker = maxWorker - availWorker;
            var busyIo = maxIo - availIo;

            // Calculate pressure as percentage of max threads in use
            var workerPressure = (double)busyWorker / maxWorker * 100;
            var ioPressure = (double)busyIo / maxIo * 100;

            // Get the actual thread count via performance counter alternative
            var workerThreads = GetCurrentWorkerThreadCount();

            _logger.LogInformation(
                "ThreadPool Stats - Workers: {BusyWorker}/{MaxWorker} busy ({WorkerPressure:F1}%), " +
                "IO: {BusyIo}/{MaxIo} busy ({IoPressure:F1}%), " +
                "Active Workers: {ActiveWorkers}, " +
                "Available: {AvailWorker}/{AvailIo}",
                busyWorker, maxWorker, workerPressure,
                busyIo, maxIo, ioPressure,
                workerThreads,
                availWorker, availIo);

            // Warn if pressure is high
            if (workerPressure > 80)
            {
                _logger.LogWarning("HIGH THREAD PRESSURE: {Pressure:F1}% - Consider investigating thread usage!", workerPressure);
            }
        }

        private static int GetCurrentWorkerThreadCount()
        {
            // Use a simple heuristic: max - available gives us busy count
            // For actual thread count, we can use the process thread count
            try
            {
                using var process = System.Diagnostics.Process.GetCurrentProcess();
                return process.Threads.Count;
            }
            catch
            {
                ThreadPool.GetAvailableThreads(out var availWorker, out _);
                ThreadPool.GetMaxThreads(out var maxWorker, out _);
                return maxWorker - availWorker;
            }
        }
    }
}
