using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using YouTubeClipDownloaderAPI.Models;
using YouTubeClipDownloaderAPI.Services;

namespace YouTubeClipDownloaderAPI.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class ClipsController(FfmpegService ffmpeg, IOptions<ClipOptions> options) : ControllerBase
    {
        // Browsers round the video length, so an end time slightly past the end is accepted
        private static readonly TimeSpan EndTolerance = TimeSpan.FromSeconds(0.5);

        private static readonly string WorkFolder = Path.Combine(Path.GetTempPath(), "clip-maker");

        [HttpPost]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> CreateClip([FromForm] ClipRequest request)
        {
            var limits = options.Value;
            var video = request.Video!;

            if (!ClipTime.TryParse(request.StartTime, out var start))
                return Invalid(nameof(request.StartTime), ClipTime.FormatHelp);
            if (!ClipTime.TryParse(request.EndTime, out var end))
                return Invalid(nameof(request.EndTime), ClipTime.FormatHelp);
            if (end <= start)
                return Invalid(nameof(request.EndTime), "The end time must be after the start time.");
            if (end - start > TimeSpan.FromMinutes(limits.MaxClipMinutes))
                return Invalid(nameof(request.EndTime), $"A clip can be up to {limits.MaxClipMinutes} minutes long.");

            if (video.Length == 0)
                return Invalid(nameof(request.Video), "The video file is empty.");
            if (video.Length > limits.MaxFileSizeBytes)
                return Invalid(nameof(request.Video), $"The video can be up to {limits.MaxFileSizeMb} MB.");
            if (!FfmpegService.AllowedExtensions.Contains(Path.GetExtension(video.FileName)))
                return Invalid(nameof(request.Video), FfmpegService.TypeHelp);

            // The uploaded file name is never used on disk
            Directory.CreateDirectory(WorkFolder);
            var id = Guid.NewGuid().ToString("N");
            var inputPath = Path.Combine(WorkFolder, $"{id}-input");
            var outputPath = Path.Combine(WorkFolder, $"{id}-clip.mp4");
            var completed = false;

            try
            {
                await using (var input = System.IO.File.Create(inputPath))
                    await video.CopyToAsync(input);

                var duration = await ffmpeg.GetVideoDurationAsync(inputPath);
                if (duration is null)
                    return Invalid(nameof(request.Video), $"The file could not be read as a video. {FfmpegService.TypeHelp}");
                if (duration > TimeSpan.FromMinutes(limits.MaxVideoMinutes))
                    return Invalid(nameof(request.Video), $"The video can be up to {limits.MaxVideoMinutes} minutes long.");
                if (start >= duration)
                    return Invalid(nameof(request.StartTime), "The start time is after the end of the video.");
                if (end > duration + EndTolerance)
                    return Invalid(nameof(request.EndTime), "The end time is after the end of the video.");

                if (!await ffmpeg.CreateClipAsync(inputPath, outputPath, start, end - start, request.NormalizeAudio))
                    return Problem("The clip could not be created.");

                var clip = new FileStream(outputPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920,
                    FileOptions.Asynchronous | FileOptions.DeleteOnClose);
                completed = true;
                return File(clip, "video/mp4", $"clip-{id}.mp4");
            }
            finally
            {
                System.IO.File.Delete(inputPath);
                if (!completed) System.IO.File.Delete(outputPath);
            }
        }

        private ActionResult Invalid(string field, string message)
        {
            ModelState.AddModelError(field, message);
            return ValidationProblem();
        }
    }
}
