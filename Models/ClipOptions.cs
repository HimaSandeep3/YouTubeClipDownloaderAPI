namespace YouTubeClipDownloaderAPI.Models
{
    public class ClipOptions
    {
        public int MaxFileSizeMb { get; set; } = 200;
        public int MaxVideoMinutes { get; set; } = 60;
        public int MaxClipMinutes { get; set; } = 10;
        public int MaxShortsMinutes { get; set; } = 3;
        public int MaxClips { get; set; } = 10;
        public int MaxTotalClipMinutes { get; set; } = 20;
        public int ClipsPerVisitor { get; set; } = 10;
        public int VisitorWindowMinutes { get; set; } = 10;
        public int MaxActiveRequests { get; set; } = 10;
        public int MaxParallelJobs { get; set; } = 2;
        public int MaxQueueSeconds { get; set; } = 120;
        public int ProbeTimeoutSeconds { get; set; } = 30;
        public int ClipTimeoutSeconds { get; set; } = 300;
        public string FfmpegPath { get; set; } = "ffmpeg";
        public string FfprobePath { get; set; } = "ffprobe";

        public long MaxFileSizeBytes => MaxFileSizeMb * 1024L * 1024L;
    }
}
