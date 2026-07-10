using Microsoft.AspNetCore.Mvc;
using VideoPipeline.Data;

namespace VideoPipeline.Api.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class PipelineController : ControllerBase
    {
        private readonly PipelineDbContext _db;

        public PipelineController(PipelineDbContext db)
        {
            _db = db;
        }

        // GET /api/Pipeline/status
        [HttpGet("status")]
        public async Task<ActionResult> GetStatus()
        {
            var status = await _db.PipelineStatus.FindAsync(1);

            if (status == null)
                return Ok(new { isRunning = false, currentQuery = "(not started yet)", videosThisRun = 0, totalVideosCollected = 0 });

            return Ok(new
            {
                isRunning = status.IsRunning,
                currentQuery = status.CurrentQuery,
                videosThisRun = status.VideosThisRun,
                totalVideosCollected = status.TotalVideosCollected,
                startedAt = status.StartedAtUtc,
                lastUpdated = status.LastUpdatedUtc
            });
        }

        // POST /api/Pipeline/start
        [HttpPost("start")]
        public async Task<ActionResult> Start()
        {
            var status = await _db.PipelineStatus.FindAsync(1) ?? new PipelineStatus { Id = 1 };
            status.IsRunning = true;
            status.StartedAtUtc ??= DateTime.UtcNow;
            status.LastUpdatedUtc = DateTime.UtcNow;

            if (_db.Entry(status).State == Microsoft.EntityFrameworkCore.EntityState.Detached)
                _db.PipelineStatus.Add(status);

            await _db.SaveChangesAsync();
            return Ok(new { message = "Pipeline start requested." });
        }

        // POST /api/Pipeline/stop
        [HttpPost("stop")]
        public async Task<ActionResult> Stop()
        {
            var status = await _db.PipelineStatus.FindAsync(1) ?? new PipelineStatus { Id = 1 };
            status.IsRunning = false;
            status.LastUpdatedUtc = DateTime.UtcNow;

            if (_db.Entry(status).State == Microsoft.EntityFrameworkCore.EntityState.Detached)
                _db.PipelineStatus.Add(status);

            await _db.SaveChangesAsync();
            return Ok(new { message = "Pipeline stop requested." });
        }
    }
}