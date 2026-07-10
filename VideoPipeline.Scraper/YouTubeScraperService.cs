using Microsoft.Playwright;
using VideoPipeline.Data;

namespace VideoPipeline.Scraper
{
    public class YouTubeScraperService
    {
        private static readonly Dictionary<string, string[]> CategoryKeywords = new()
        {
            ["Aircraft"] = new[] { "aircraft", "plane", "airplane", "jet", "airliner", "boeing", "airbus", "fighter", "bomber", "airline" },
            ["Helicopter"] = new[] { "helicopter", "chopper", "rotorcraft", "chinook", "apache", "blackhawk", "black hawk" }
        };

        private static readonly Dictionary<string, string[]> SubCategoryKeywords = new()
        {
            ["Takeoff"] = new[] { "takeoff", "take off", "departure" },
            ["Landing"] = new[] { "landing", "touchdown" },
            ["Crash/Incident"] = new[] { "crash", "emergency", "incident", "accident", "mayday" },
            ["Rescue"] = new[] { "rescue", "medevac", "evacuation" },
            ["Airshow"] = new[] { "airshow", "air show", "aerobatic" },
            ["Cockpit view"] = new[] { "cockpit" },
            ["In-flight"] = new[] { "in flight", "in-flight", "flying" },
        };

        // Guesses category/subcategory from a title - returns null category if it's not aviation-related at all,
        // which is how we keep a "related videos" crawl from drifting off-topic into unrelated content
        public static (string? Category, string? SubCategory) ClassifyTitle(string title)
        {
            var lower = title.ToLowerInvariant();
            string? category = null;
            foreach (var kv in CategoryKeywords)
            {
                if (kv.Value.Any(k => lower.Contains(k))) { category = kv.Key; break; }
            }
            if (category == null) return (null, null);

            string subCategory = "Other";
            foreach (var kv in SubCategoryKeywords)
            {
                if (kv.Value.Any(k => lower.Contains(k))) { subCategory = kv.Key; break; }
            }
            return (category, subCategory);
        }

        // Converts YouTube's rendered duration text ("4:13" or "1:02:15") into total seconds.
        // Livestreams show "LIVE" in this slot instead of a duration - int.TryParse fails safely
        // and we return 0, which is correct (a live video doesn't have a fixed length yet).
        private static int ParseDuration(string? durationText)
        {
            if (string.IsNullOrWhiteSpace(durationText)) return 0;

            var parts = durationText.Trim().Split(':');
            int seconds = 0;
            foreach (var part in parts)
            {
                if (!int.TryParse(part, out var value)) return 0;
                seconds = seconds * 60 + value;
            }
            return seconds;
        }

        // YouTube has changed the markup for the duration badge more than once (older
        // "ytd-thumbnail-overlay-time-status-renderer" renderer vs newer "badge-shape-wiz"
        // web component). Try every known variant instead of hardcoding one, and log what
        // we actually find so a future markup change is easy to diagnose instead of silently
        // producing zeros again.
        private static async Task<string?> GetDurationTextAsync(IElementHandle container, string logLabel)
        {
            var selectors = new[]
            {
                "ytd-thumbnail-overlay-time-status-renderer #text",
                "ytd-thumbnail-overlay-time-status-renderer span",
                ".badge-shape-wiz__text",
                "badge-shape-wiz .badge-shape-wiz__text",
                "[aria-label][class*='badge']"
            };

            foreach (var selector in selectors)
            {
                var el = await container.QuerySelectorAsync(selector);
                if (el == null) continue;

                var text = (await el.InnerTextAsync()).Trim();
                if (string.IsNullOrWhiteSpace(text) || text.Equals("LIVE", StringComparison.OrdinalIgnoreCase))
                    continue;

                Console.WriteLine($"[duration:{logLabel}] matched selector '{selector}' -> '{text}'");
                return text;
            }

            Console.WriteLine($"[duration:{logLabel}] no selector matched - dumping thumbnail overlay HTML:");
            var overlay = await container.QuerySelectorAsync("[class*='thumbnail']");
            if (overlay != null)
                Console.WriteLine(await overlay.InnerHTMLAsync());

            return null;
        }

        public async Task<List<VideoRecord>> SearchVideosAsync(
            string searchTerm, string category, string subCategory, int maxResults = 60)
        {
            var results = new List<VideoRecord>();

            using var playwright = await Playwright.CreateAsync();
            await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
            var page = await browser.NewPageAsync();

            var searchUrl = $"https://www.youtube.com/results?search_query={Uri.EscapeDataString(searchTerm)}";
            await page.GotoAsync(searchUrl);

            try
            {
                var rejectButton = page.GetByRole(AriaRole.Button, new() { NameString = "Reject all" });
                await rejectButton.ClickAsync(new LocatorClickOptions { Timeout = 3000 });
            }
            catch { }

            await page.WaitForSelectorAsync("ytd-video-renderer", new PageWaitForSelectorOptions { Timeout = 15000 });

            var previousCount = 0;
            var stableRounds = 0;
            for (var i = 0; i < 15 && stableRounds < 2; i++)
            {
                var currentCount = await page.Locator("ytd-video-renderer").CountAsync();
                if (currentCount >= maxResults) break;

                await page.Mouse.WheelAsync(0, 4000);
                await page.WaitForTimeoutAsync(1200);

                var newCount = await page.Locator("ytd-video-renderer").CountAsync();
                if (newCount == previousCount) stableRounds++;
                else stableRounds = 0;
                previousCount = newCount;
            }

            var videoElements = await page.QuerySelectorAllAsync("ytd-video-renderer");

            foreach (var video in videoElements.Take(maxResults))
            {
                try
                {
                    var titleElement = await video.QuerySelectorAsync("#video-title");
                    var title = (await titleElement!.InnerTextAsync()).Trim();
                    var relativeUrl = await titleElement.GetAttributeAsync("href");
                    if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(relativeUrl)) continue;

                    var thumbnailElement = await video.QuerySelectorAsync("img");
                    var thumbnailUrl = thumbnailElement != null ? await thumbnailElement.GetAttributeAsync("src") : null;

                    var durationText = await GetDurationTextAsync(video, "search");
                    var durationSeconds = ParseDuration(durationText);

                    results.Add(new VideoRecord
                    {
                        Title = title,
                        Category = category,
                        SubCategory = subCategory,
                        SourceUrl = "https://www.youtube.com" + relativeUrl,
                        ThumbnailUrl = thumbnailUrl ?? string.Empty,
                        DurationSeconds = durationSeconds,
                        Platform = "YouTube",
                        SearchTermUsed = searchTerm,
                        Status = "Scraped",
                        ScrapedAtUtc = DateTime.UtcNow
                    });
                }
                catch { continue; }
            }

            return results;
        }

        // Visits a video page and reads its "related videos" sidebar - this is how we crawl outward
        // indefinitely instead of being limited to a fixed list of search terms
        public async Task<List<VideoRecord>> ScrapeRelatedVideosAsync(string videoUrl, int maxResults = 20)
        {
            var results = new List<VideoRecord>();

            using var playwright = await Playwright.CreateAsync();
            await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
            var page = await browser.NewPageAsync();

            await page.GotoAsync(videoUrl);

            try
            {
                var rejectButton = page.GetByRole(AriaRole.Button, new() { NameString = "Reject all" });
                await rejectButton.ClickAsync(new LocatorClickOptions { Timeout = 3000 });
            }
            catch { }

            try
            {
                await page.WaitForSelectorAsync("ytd-compact-video-renderer", new PageWaitForSelectorOptions { Timeout = 15000 });
            }
            catch
            {
                return results;
            }

            var relatedElements = await page.QuerySelectorAllAsync("ytd-compact-video-renderer");

            foreach (var el in relatedElements.Take(maxResults))
            {
                try
                {
                    var titleElement = await el.QuerySelectorAsync("#video-title");
                    if (titleElement == null) continue;

                    var title = (await titleElement.InnerTextAsync()).Trim();
                    var relativeUrl = await titleElement.GetAttributeAsync("href");
                    if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(relativeUrl)) continue;

                    var (category, subCategory) = ClassifyTitle(title);
                    if (category == null) continue; // not aviation-related - skip to stay on-topic

                    var thumbnailElement = await el.QuerySelectorAsync("img");
                    var thumbnailUrl = thumbnailElement != null ? await thumbnailElement.GetAttributeAsync("src") : null;

                    var durationText = await GetDurationTextAsync(el, "related");
                    var durationSeconds = ParseDuration(durationText);

                    results.Add(new VideoRecord
                    {
                        Title = title,
                        Category = category,
                        SubCategory = subCategory!,
                        SourceUrl = "https://www.youtube.com" + relativeUrl,
                        ThumbnailUrl = thumbnailUrl ?? string.Empty,
                        DurationSeconds = durationSeconds,
                        Platform = "YouTube",
                        SearchTermUsed = "(related video crawl)",
                        Status = "Scraped",
                        ScrapedAtUtc = DateTime.UtcNow
                    });
                }
                catch { continue; }
            }

            return results;
        }
    }
}