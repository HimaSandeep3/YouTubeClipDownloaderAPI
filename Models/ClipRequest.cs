namespace YouTubeClipDownloaderAPI.Models
{
    public class ClipRequest
    {
        public string? Url { get; set; }
        public string? StartTime { get; set; }
        public string? EndTime { get; set; }
        public bool NormalizeAudio { get; set; } = false;
    }
}
