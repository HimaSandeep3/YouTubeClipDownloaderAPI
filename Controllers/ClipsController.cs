using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using YouTubeClipDownloaderAPI.Models;
using YouTubeClipDownloaderAPI.Services;

namespace YouTubeClipDownloaderAPI.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class ClipsController(FfmpegService ffmpeg, IOptions<ClipOptions> options, ILogger<ClipsController> logger) : ControllerBase
    {
        // Browsers round the video length, so an end time slightly past the end is accepted
        private static readonly TimeSpan EndTolerance = TimeSpan.FromSeconds(0.5);

        [HttpPost]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> CreateClip([FromForm] ClipRequest request, CancellationToken cancellationToken)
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

            // Deleted once the response has been sent, or has failed
            var folder = new WorkFolder(logger);
            Response.RegisterForDispose(folder);

            // The uploaded file name is never used on disk
            var inputPath = folder.File("input");
            var outputPath = folder.File("clip.mp4");

            try
            {
                await using (var input = System.IO.File.Create(inputPath))
                    await video.CopyToAsync(input, cancellationToken);

                using (await ffmpeg.WaitForTurnAsync(cancellationToken))
                {
                    var duration = await ffmpeg.GetVideoDurationAsync(inputPath, cancellationToken);
                    if (duration is null)
                        return Invalid(nameof(request.Video), $"The file could not be read as a video. {FfmpegService.TypeHelp}");
                    if (duration > TimeSpan.FromMinutes(limits.MaxVideoMinutes))
                        return Invalid(nameof(request.Video), $"The video can be up to {limits.MaxVideoMinutes} minutes long.");
                    if (start >= duration)
                        return Invalid(nameof(request.StartTime), "The start time is after the end of the video.");
                    if (end > duration + EndTolerance)
                        return Invalid(nameof(request.EndTime), "The end time is after the end of the video.");

                    await ffmpeg.CreateClipAsync(inputPath, outputPath, start, end - start, request.NormalizeAudio, cancellationToken);
                }

                System.IO.File.Delete(inputPath);
                return PhysicalFile(outputPath, "video/mp4", $"clip-{DateTime.UtcNow:yyyyMMdd-HHmmss}.mp4");
            }
            catch (ClipException ex)
            {
                return Problem(ex.Message, statusCode: ex.StatusCode);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                logger.LogInformation("The visitor left before the clip was ready");
                return new EmptyResult();
            }
        }

        private ActionResult Invalid(string field, string message)
        {
            ModelState.AddModelError(field, message);
            return ValidationProblem();
        }
    }
}
