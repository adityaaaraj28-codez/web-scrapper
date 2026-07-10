using Microsoft.EntityFrameworkCore;
using Serilog;
using VideoPipeline.Data;
using VideoPipeline.Orchestrator;

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .WriteTo.File("logs/pipeline-.log", rollingInterval: RollingInterval.Day)
    .CreateLogger();

try
{
    var builder = Host.CreateApplicationBuilder(args);

    builder.Logging.ClearProviders();
    builder.Services.AddSerilog();

    var connectionString = builder.Configuration.GetConnectionString("PipelineDb");

    builder.Services.AddDbContext<PipelineDbContext>(options =>
        options.UseSqlServer(connectionString));

    builder.Services.AddHostedService<Worker>();
    builder.Services.AddHostedService<VideoDownloadWorker>();
    builder.Services.AddSingleton<PipelineStateService>();

    var host = builder.Build();
    host.Run();
}
finally
{
    Log.CloseAndFlush();
}