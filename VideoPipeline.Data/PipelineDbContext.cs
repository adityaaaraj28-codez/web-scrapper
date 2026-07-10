using Microsoft.EntityFrameworkCore;

namespace VideoPipeline.Data
{
    public class PipelineDbContext : DbContext
    {
        public PipelineDbContext(DbContextOptions<PipelineDbContext> options)
            : base(options) { }

        public DbSet<VideoRecord> Videos { get; set; }
        public DbSet<PipelineStatus> PipelineStatus { get; set; }
    }
}