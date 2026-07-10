using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VideoPipeline.Data;

namespace VideoPipeline.Api.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class VideosController : ControllerBase
    {
        private readonly PipelineDbContext _db;

        public VideosController(PipelineDbContext db)
        {
            _db = db;
        }

        // GET /api/videos
        // GET /api/videos?category=Helicopter
        // GET /api/videos?category=Aircraft&subCategory=Crash/Incident
        [HttpGet]
        public async Task<ActionResult<IEnumerable<VideoRecord>>> GetVideos(
            [FromQuery] string? category,
            [FromQuery] string? subCategory)
        {
            var query = _db.Videos.AsQueryable();

            if (!string.IsNullOrWhiteSpace(category))
                query = query.Where(v => v.Category == category);

            if (!string.IsNullOrWhiteSpace(subCategory))
                query = query.Where(v => v.SubCategory == subCategory);

            var results = await query
                .OrderByDescending(v => v.ScrapedAtUtc)
                .ToListAsync();

            return Ok(results);
        }

        // GET /api/videos/{id}
        [HttpGet("{id}")]
        public async Task<ActionResult<VideoRecord>> GetVideoById(Guid id)
        {
            var video = await _db.Videos.FindAsync(id);

            if (video == null)
                return NotFound();

            return Ok(video);
        }

        // GET /api/videos/{id}/stream
        [HttpGet("{id}/stream")]
        public async Task<IActionResult> StreamVideo(Guid id)
        {
            var video = await _db.Videos.FindAsync(id);

            if (video == null)
                return NotFound();

            if (!video.IsDownloaded || string.IsNullOrEmpty(video.LocalFilePath))
                return NotFound("Video has not been downloaded yet.");

            if (!System.IO.File.Exists(video.LocalFilePath))
                return NotFound("File missing on disk.");

            var stream = new FileStream(video.LocalFilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            return File(stream, "video/mp4", enableRangeProcessing: true);
        }

        // GET /api/videos/summary
        [HttpGet("summary")]
        public async Task<ActionResult> GetSummary()
        {
            var summary = await _db.Videos
                .GroupBy(v => new { v.Category, v.SubCategory })
                .Select(g => new
                {
                    g.Key.Category,
                    g.Key.SubCategory,
                    Count = g.Count()
                })
                .ToListAsync();

            return Ok(summary);
        }
    }
}