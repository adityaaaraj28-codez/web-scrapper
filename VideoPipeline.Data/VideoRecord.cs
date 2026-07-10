using System.ComponentModel.DataAnnotations;

namespace VideoPipeline.Data
{
    public class VideoRecord
    {
        [Key]
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Title { get; set; } = "";
        public string Category { get; set; } = "";
        public string SubCategory { get; set; } = "";
        public string SourceUrl { get; set; } = "";
        public string ThumbnailUrl { get; set; } = "";
        public string Platform { get; set; } = "YouTube";
        public string SearchTermUsed { get; set; } = "";
        public int DurationSeconds { get; set; } = 0;
        public long? ViewCount { get; set; }
        public DateTime? PublishedAtUtc { get; set; }
        public DateTime ScrapedAtUtc { get; set; } = DateTime.UtcNow;
        public string Status { get; set; } = "Scraped";
        public string? ErrorLog { get; set; }
        public DateTime? LastAttemptUtc { get; set; }

        // NEW — download fields
        public string? LocalFilePath { get; set; }
        public long? FileSizeBytes { get; set; }
        public bool IsDownloaded { get; set; } = false;
    }
}