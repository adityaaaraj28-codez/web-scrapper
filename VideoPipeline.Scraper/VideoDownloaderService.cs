using System.Diagnostics;

namespace VideoPipeline.Scraper
{
    public class VideoDownloaderService
    {
        private readonly string _downloadFolder = @"C:\VideoDownloads";
        private static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(10);

        public VideoDownloaderService()
        {
            Directory.CreateDirectory(_downloadFolder);
        }

        public async Task<(string? filePath, long fileSizeBytes, bool success, string? error)> DownloadVideoAsync(string youtubeUrl, string title)
        {
            var safeTitle = string.Concat(title.Split(Path.GetInvalidFileNameChars()));
            var outputTemplate = Path.Combine(_downloadFolder, $"{safeTitle}.%(ext)s");

            var psi = new ProcessStartInfo
            {
                FileName = @"C:\Users\Aditya\AppData\Local\Programs\Python\Python311\Scripts\yt-dlp.exe",
                Arguments = $"-f \"best[ext=mp4]\" -o \"{outputTemplate}\" \"{youtubeUrl}\"",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var process = Process.Start(psi);
            if (process == null)
                return (null, 0, false, "Failed to start yt-dlp process.");

            using var cts = new CancellationTokenSource(DownloadTimeout);

            try
            {
                string stdout = await process.StandardOutput.ReadToEndAsync(cts.Token);
                string stderr = await process.StandardError.ReadToEndAsync(cts.Token);
                await process.WaitForExitAsync(cts.Token);

                if (process.ExitCode != 0)
                    return (null, 0, false, stderr);

                var expectedPath = Path.Combine(_downloadFolder, $"{safeTitle}.mp4");

                if (!File.Exists(expectedPath))
                {
                    var match = Directory.GetFiles(_downloadFolder, $"{safeTitle}*.mp4").FirstOrDefault();
                    if (match == null)
                        return (null, 0, false, "Downloaded file not found on disk");
                    expectedPath = match;
                }

                var fileInfo = new FileInfo(expectedPath);
                return (expectedPath, fileInfo.Length, true, null);
            }
            catch (OperationCanceledException)
            {
                // Timed out — kill the hung process so it doesn't linger
                try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { }
                return (null, 0, false, $"Download timed out after {DownloadTimeout.TotalMinutes} minutes.");
            }
            catch (Exception ex)
            {
                try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { }
                return (null, 0, false, ex.Message);
            }
        }
    }
}