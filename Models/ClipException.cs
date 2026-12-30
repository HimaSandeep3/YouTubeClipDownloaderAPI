namespace YouTubeClipDownloaderAPI.Models
{
    /// <summary>A failure whose message is safe to show to the visitor.</summary>
    public class ClipException(int statusCode, string message) : Exception(message)
    {
        public int StatusCode { get; } = statusCode;
    }
}