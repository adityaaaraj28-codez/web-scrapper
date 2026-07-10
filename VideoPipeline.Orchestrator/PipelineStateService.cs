namespace VideoPipeline.Orchestrator
{
    public class PipelineStateService
    {
        public bool IsRunning { get; private set; } = false;
        public DateTime? StartedAt { get; private set; }
        public int VideosThisRun { get; set; } = 0;
        public string CurrentQuery { get; set; } = "";

        private CancellationTokenSource? _cts;

        public CancellationToken Token => _cts?.Token ?? CancellationToken.None;

        public void Start()
        {
            if (IsRunning) return;
            _cts = new CancellationTokenSource();
            IsRunning = true;
            StartedAt = DateTime.UtcNow;
            VideosThisRun = 0;
            CurrentQuery = "";
        }

        public void Stop()
        {
            if (!IsRunning) return;
            _cts?.Cancel();
            IsRunning = false;
            CurrentQuery = "Stopped";
        }
    }
}