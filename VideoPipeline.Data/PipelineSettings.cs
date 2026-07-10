using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace VideoPipeline.Data
{
    public class PipelineSettings
    {
        [Key]
        public int Id { get; set; }
        public bool IsRunning { get; set; } = false;
        public DateTime? StartedAt { get; set; }
        public string CurrentQuery { get; set; } = "";
        public int VideosThisRun { get; set; } = 0;
    }
}