using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using VideoPipeline.Data;
using VideoPipeline.Scraper;

namespace VideoPipeline.Orchestrator
{
    public class VideoDownloadWorker : BackgroundService
    {
        private readonly IServiceProvider _serviceProvider;
        private readonly ILogger<VideoDownloadWorker> _logger;
        private const int ParallelDownloads = 5;

        public VideoDownloadWorker(IServiceProvider serviceProvider, ILogger<VideoDownloadWorker> logger)
        {
            _serviceProvider = serviceProvider;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("VideoDownloadWorker started with {Count} parallel workers.", ParallelDownloads);

            // Reset any videos stuck as "Downloading" from a previous crashed run
            using (var scope = _serviceProvider.CreateScope())
            {
                var context = scope.ServiceProvider.GetRequiredService<PipelineDbContext>();
                var stuck = await context.Videos
                    .Where(v => v.Status == "Downloading")
                    .ToListAsync(stoppingToken);

                foreach (var v in stuck)
                    v.Status = "Scraped";

                if (stuck.Count > 0)
                {
                    await context.SaveChangesAsync(stoppingToken);
                    _logger.LogInformation("Reset {Count} videos stuck in Downloading state.", stuck.Count);
                }
            }

            // Launch N parallel download loops
            var tasks = new List<Task>();
            for (int i = 0; i < ParallelDownloads; i++)
            {
                int workerId = i + 1;
                tasks.Add(RunDownloadLoop(workerId, stoppingToken));
            }

            await Task.WhenAll(tasks);
        }

        private async Task RunDownloadLoop(int workerId, CancellationToken stoppingToken)
        {
            var downloader = new VideoDownloaderService();

            while (!stoppingToken.IsCancellationRequested)
            {
                using var scope = _serviceProvider.CreateScope();
                var context = scope.ServiceProvider.GetRequiredService<PipelineDbContext>();

                // Pick the oldest-attempted video that isn't downloaded and isn't
                // currently being downloaded by another parallel worker
                var next = await context.Videos
                    .Where(v => !v.IsDownloaded && v.Status != "Downloading")
                    .OrderBy(v => v.LastAttemptUtc == null ? DateTime.MinValue : v.LastAttemptUtc)
                    .FirstOrDefaultAsync(stoppingToken);

                if (next == null)
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                    continue;
                }

                // Claim it immediately so other parallel workers skip it
                next.Status = "Downloading";
                next.LastAttemptUtc = DateTime.UtcNow;

                try
                {
                    await context.SaveChangesAsync(stoppingToken);
                }
                catch (DbUpdateConcurrencyException)
                {
                    // Another worker grabbed it first, just retry the loop
                    continue;
                }

                _logger.LogInformation("[Worker {WorkerId}] Downloading: {Title}", workerId, next.Title);

                var (filePath, fileSize, success, error) = await downloader.DownloadVideoAsync(next.SourceUrl, next.Title);

                if (success)
                {
                    next.LocalFilePath = filePath;
                    next.FileSizeBytes = fileSize;
                    next.IsDownloaded = true;
                    next.Status = "Downloaded";
                    next.ErrorLog = null;
                }
                else
                {
                    next.Status = "DownloadRetryPending";
                    next.ErrorLog = error;
                }

                await context.SaveChangesAsync(stoppingToken);
            }
        }
    }
}