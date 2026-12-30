namespace YouTubeClipDownloaderAPI.Models
{
    public class ClipOptions
    {
        public int MaxFileSizeMb { get; set; } = 200;
        public int MaxVideoMinutes { get; set; } = 60;
        public int MaxClipMinutes { get; set; } = 10;
        public string FfmpegPath { get; set; } = "ffmpeg";
        public string FfprobePath { get; set; } = "ffprobe";

        public long MaxFileSizeBytes => MaxFileSizeMb * 1024L * 1024L;
    }
}
