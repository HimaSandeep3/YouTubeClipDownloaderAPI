using System.ComponentModel.DataAnnotations;

namespace YouTubeClipDownloaderAPI.Models
{
    public class ClipRequest
    {
        [Required]
        public IFormFile? Video { get; set; }

        /// <summary>One start time per clip. The first start time belongs to the first end time, and so on.</summary>
        [Required]
        public List<string?>? StartTime { get; set; }

        [Required]
        public List<string?>? EndTime { get; set; }

        public ClipFormat Format { get; set; } = ClipFormat.Original;

        public CaptionChoice Captions { get; set; } = CaptionChoice.None;

        /// <summary>The language spoken in the video.</summary>
        public CaptionLanguage CaptionLanguage { get; set; } = CaptionLanguage.Auto;

        public bool NormalizeAudio { get; set; } = false;
    }
}