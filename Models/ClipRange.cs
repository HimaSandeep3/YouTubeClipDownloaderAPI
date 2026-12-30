namespace YouTubeClipDownloaderAPI.Models
{
    public record ClipRange(TimeSpan Start, TimeSpan End)
    {
        public TimeSpan Length => End - Start;
    }
}