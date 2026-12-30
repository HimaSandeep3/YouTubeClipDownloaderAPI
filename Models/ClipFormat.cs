namespace YouTubeClipDownloaderAPI.Models
{
    public enum ClipFormat
    {
        /// <summary>Keeps the shape of the uploaded video.</summary>
        Original,

        /// <summary>Vertical, with the whole video visible over a blurred copy of itself.</summary>
        ShortsBlur,

        /// <summary>Vertical, filled by the centre of the video. The sides are cut off.</summary>
        ShortsCrop
    }
}