using Microsoft.EntityFrameworkCore;
using Polly;
using Polly.Retry;
using VideoPipeline.Data;
using VideoPipeline.Scraper;

namespace VideoPipeline.Orchestrator
{
    public class Worker : BackgroundService
    {
        private readonly ILogger<Worker> _logger;
        private readonly IServiceProvider _services;
        private readonly YouTubeScraperService _scraperService;
        private readonly AsyncRetryPolicy _retryPolicy;

        private readonly Queue<string> _crawlFrontier = new();
        private readonly HashSet<string> _seenUrls = new();
        private int _videosThisRun = 0;

        private readonly List<(string SearchTerm, string Category, string SubCategory)> _seedQueries = new()
        {
            ("aircraft takeoff", "Aircraft", "Takeoff"),
            ("aircraft landing", "Aircraft", "Landing"),
            ("aircraft in flight", "Aircraft", "In-flight"),
            ("aircraft crash", "Aircraft", "Crash/Incident"),
            ("aircraft airshow", "Aircraft", "Airshow"),
            ("aircraft cockpit view", "Aircraft", "Cockpit view"),
            ("fighter jet takeoff", "Aircraft", "Takeoff"),
            ("commercial airliner landing", "Aircraft", "Landing"),
            ("cargo plane landing", "Aircraft", "Landing"),
            ("private jet takeoff", "Aircraft", "Takeoff"),
            ("aircraft emergency landing", "Aircraft", "Crash/Incident"),
            ("aerobatic plane show", "Aircraft", "Airshow"),
            ("helicopter takeoff", "Helicopter", "Takeoff"),
            ("helicopter landing", "Helicopter", "Landing"),
            ("helicopter in flight", "Helicopter", "In-flight"),
            ("helicopter crash", "Helicopter", "Crash/Incident"),
            ("helicopter rescue", "Helicopter", "Rescue"),
            ("helicopter cockpit view", "Helicopter", "Cockpit view"),
            ("military helicopter", "Helicopter", "Other"),
            ("medical helicopter rescue", "Helicopter", "Rescue"),
            ("police helicopter chase", "Helicopter", "Other"),
            ("helicopter hovering", "Helicopter", "In-flight"),
            ("news helicopter footage", "Helicopter", "Other"),
            ("helicopter airshow", "Helicopter", "Airshow"),
        };

        public Worker(ILogger<Worker> logger, IServiceProvider services)
        {
            _logger = logger;
            _services = services;
            _scraperService = new YouTubeScraperService();

            _retryPolicy = Policy
                .Handle<Exception>()
                .WaitAndRetryAsync(3, attempt => TimeSpan.FromSeconds(Math.Pow(2, attempt)),
                    onRetry: (exception, timeSpan, attempt, context) =>
                    {
                        _logger.LogWarning("Retry {Attempt} after error: {Message}", attempt, exception.Message);
                    });
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("Worker started. Waiting for a start command via the API...");
            await EnsureStatusRowExistsAsync();

            var reseedCounter = 0;
            var seedIndex = 0;
            var seedingDone = false;

            while (!stoppingToken.IsCancellationRequested)
            {
                // Pause here until someone calls POST /api/Pipeline/start
                await WaitUntilRunningAsync(stoppingToken);
                if (stoppingToken.IsCancellationRequested) break;

                if (!seedingDone)
                {
                    var query = _seedQueries[seedIndex];
                    await UpdateCurrentQueryAsync(query.SearchTerm);

                    await SafeRun(async () =>
                    {
                        var found = await _retryPolicy.ExecuteAsync(() =>
                            _scraperService.SearchVideosAsync(query.SearchTerm, query.Category, query.SubCategory, maxResults: 60));
                        await SaveAndEnqueueAsync(found, stoppingToken);
                    }, $"seed search '{query.SearchTerm}'");

                    seedIndex++;
                    if (seedIndex >= _seedQueries.Count)
                    {
                        seedingDone = true;
                        _logger.LogInformation("Seeding complete. {Count} videos queued for expansion.", _crawlFrontier.Count);
                    }

                    await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                    continue;
                }

                if (_crawlFrontier.Count == 0)
                {
                    var reseed = _seedQueries[reseedCounter % _seedQueries.Count];
                    reseedCounter++;
                    await UpdateCurrentQueryAsync($"(reseed) {reseed.SearchTerm}");

                    await SafeRun(async () =>
                    {
                        var found = await _retryPolicy.ExecuteAsync(() =>
                            _scraperService.SearchVideosAsync(reseed.SearchTerm, reseed.Category, reseed.SubCategory, maxResults: 60));
                        await SaveAndEnqueueAsync(found, stoppingToken);
                    }, $"reseed search '{reseed.SearchTerm}'");
                    continue;
                }

                var nextUrl = _crawlFrontier.Dequeue();
                await UpdateCurrentQueryAsync($"related videos of {nextUrl}");

                await SafeRun(async () =>
                {
                    var related = await _retryPolicy.ExecuteAsync(() =>
                        _scraperService.ScrapeRelatedVideosAsync(nextUrl, maxResults: 20));
                    await SaveAndEnqueueAsync(related, stoppingToken);
                }, $"crawl from '{nextUrl}'");

                await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
            }

            _logger.LogInformation("Worker stopped.");
        }

        // Checks the shared database flag every 2 seconds. As long as someone has called
        // POST /api/Pipeline/stop, this just waits here and does nothing - no scraping happens.
        private async Task WaitUntilRunningAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                using var scope = _services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<PipelineDbContext>();
                var status = await db.PipelineStatus.FindAsync(new object[] { 1 }, stoppingToken);

                if (status != null && status.IsRunning) return;

                await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
            }
        }

        private async Task EnsureStatusRowExistsAsync()
        {
            using var scope = _services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PipelineDbContext>();
            var existing = await db.PipelineStatus.FindAsync(1);
            if (existing == null)
            {
                db.PipelineStatus.Add(new PipelineStatus { Id = 1, IsRunning = false, CurrentQuery = "(idle)" });
                await db.SaveChangesAsync();
            }
        }

        private async Task SafeRun(Func<Task> action, string description)
        {
            try
            {
                await action();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Step failed and was skipped: {Description}", description);
            }
        }

        private async Task SaveAndEnqueueAsync(List<VideoRecord> videos, CancellationToken stoppingToken)
        {
            using var scope = _services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PipelineDbContext>();

            var newCount = 0;
            foreach (var video in videos)
            {
                if (_seenUrls.Contains(video.SourceUrl)) continue;

                var alreadyExists = await db.Videos.AnyAsync(v => v.SourceUrl == video.SourceUrl, stoppingToken);
                if (!alreadyExists)
                {
                    db.Videos.Add(video);
                    newCount++;
                }

                _seenUrls.Add(video.SourceUrl);
                _crawlFrontier.Enqueue(video.SourceUrl);
            }

            await db.SaveChangesAsync(stoppingToken);
            _videosThisRun += newCount;

            var totalCount = await db.Videos.CountAsync(stoppingToken);

            var status = await db.PipelineStatus.FindAsync(new object[] { 1 }, stoppingToken)
                         ?? new PipelineStatus { Id = 1 };
            status.VideosThisRun = _videosThisRun;
            status.TotalVideosCollected = totalCount;
            status.LastUpdatedUtc = DateTime.UtcNow;
            if (db.Entry(status).State == EntityState.Detached) db.PipelineStatus.Add(status);
            await db.SaveChangesAsync(stoppingToken);

            _logger.LogInformation("Saved {New} new videos. Frontier: {Frontier} | Total: {Total}",
                newCount, _crawlFrontier.Count, totalCount);
        }

        private async Task UpdateCurrentQueryAsync(string currentQuery)
        {
            using var scope = _services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PipelineDbContext>();

            var status = await db.PipelineStatus.FindAsync(1) ?? new PipelineStatus { Id = 1 };
            status.CurrentQuery = currentQuery;
            status.LastUpdatedUtc = DateTime.UtcNow;
            if (db.Entry(status).State == EntityState.Detached) db.PipelineStatus.Add(status);
            await db.SaveChangesAsync();
        }
    }
}