using System.ComponentModel.DataAnnotations;

namespace YouTubeClipDownloaderAPI.Models
{
    public class ClipRequest
    {
        [Required]
        public IFormFile? Video { get; set; }

        [Required]
        public string? StartTime { get; set; }

        [Required]
        public string? EndTime { get; set; }

        public bool NormalizeAudio { get; set; } = false;
    }
}
