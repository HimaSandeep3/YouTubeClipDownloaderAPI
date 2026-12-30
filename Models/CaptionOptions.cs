namespace YouTubeClipDownloaderAPI.Models
{
    public class CaptionOptions
    {
        /// <summary>Keep this in user secrets or an environment variable, never in appsettings.json.</summary>
        public string? ApiKey { get; set; }

        public string Url { get; set; } = "https://api.sarvam.ai/speech-to-text";

        /// <summary>For all visitors together, because every minute costs money.</summary>
        public int MaxMinutesPerDay { get; set; } = 60;
    }
}