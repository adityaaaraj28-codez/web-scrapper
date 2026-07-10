using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace VideoPipeline.Data
{
    public class PipelineStatus
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.None)]
        public int Id { get; set; } = 1;
        public bool IsRunning { get; set; } = false;
        public DateTime? StartedAt { get; set; }
        public DateTime? StartedAtUtc { get; set; }
        public string CurrentQuery { get; set; } = "(idle)";
        public int VideosThisRun { get; set; } = 0;
        public int TotalVideosCollected { get; set; } = 0;
        public DateTime? LastUpdatedUtc { get; set; }
    }
}