namespace YouTubeClipDownloaderAPI.Models
{
    public enum CaptionChoice
    {
        None,

        /// <summary>Always visible, drawn on the video.</summary>
        OnVideo,

        /// <summary>A separate SRT file, which can be edited or uploaded to YouTube.</summary>
        SrtFile,

        Both
    }

    /// <summary>The language spoken in the video. Choosing it gives better captions than Auto.</summary>
    public enum CaptionLanguage
    {
        Auto,
        Telugu,
        Hindi,
        English
    }
}