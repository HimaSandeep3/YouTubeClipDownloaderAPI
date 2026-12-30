using System.IO.Compression;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using YouTubeClipDownloaderAPI.Models;
using YouTubeClipDownloaderAPI.Services;

namespace YouTubeClipDownloaderAPI.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class ClipsController(FfmpegService ffmpeg, SpeechService speech, IOptions<ClipOptions> options,
        ILogger<ClipsController> logger) : ControllerBase
    {
        // Browsers round the video length, so an end time slightly past the end is accepted
        private static readonly TimeSpan EndTolerance = TimeSpan.FromSeconds(0.5);

        /// <summary>Returns an MP4 for one clip, or a ZIP file for several clips or SRT captions.</summary>
        [HttpPost]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> CreateClips([FromForm] ClipRequest request, CancellationToken cancellationToken)
        {
            var limits = options.Value;
            var video = request.Video!;

            var clips = ReadClips(request.StartTime!, request.EndTime!, request.Format);
            if (!ModelState.IsValid) return ValidationProblem();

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
            var clipsFolder = Directory.CreateDirectory(folder.File("clips")).FullName;
            var clipPaths = clips.Select((clip, index) => Path.Combine(clipsFolder, FileName(clip, index))).ToList();
            var captionFiles = new string?[clips.Count];

            try
            {
                if (request.Captions != CaptionChoice.None) speech.CheckIsSetUp();

                await using (var input = System.IO.File.Create(inputPath))
                    await video.CopyToAsync(input, cancellationToken);

                using (await ffmpeg.WaitForTurnAsync(cancellationToken))
                {
                    var duration = await ffmpeg.GetVideoDurationAsync(inputPath, cancellationToken);
                    if (duration is null)
                        return Invalid(nameof(request.Video), $"The file could not be read as a video. {FfmpegService.TypeHelp}");
                    if (duration > TimeSpan.FromMinutes(limits.MaxVideoMinutes))
                        return Invalid(nameof(request.Video), $"The video can be up to {limits.MaxVideoMinutes} minutes long.");

                    for (var i = 0; i < clips.Count; i++)
                    {
                        if (clips[i].Start >= duration)
                            AddClipError(nameof(request.StartTime), i, clips.Count, "The start time is after the end of the video.");
                        else if (clips[i].End > duration + EndTolerance)
                            AddClipError(nameof(request.EndTime), i, clips.Count, "The end time is after the end of the video.");
                    }
                    if (!ModelState.IsValid) return ValidationProblem();

                    // Captions come first because they can fail, and making the videos takes longer
                    if (request.Captions != CaptionChoice.None)
                        captionFiles = await CreateCaptionsAsync(request, clips, clipPaths, inputPath, folder, cancellationToken);

                    for (var i = 0; i < clips.Count; i++)
                        await ffmpeg.CreateClipAsync(inputPath, clipPaths[i], clips[i], request.Format, captionFiles[i], request.NormalizeAudio, cancellationToken);
                }

                System.IO.File.Delete(inputPath);
                var time = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");
                if (clips.Count == 1 && request.Captions is (CaptionChoice.None or CaptionChoice.OnVideo))
                    return PhysicalFile(clipPaths[0], "video/mp4", $"clip-{time}.mp4");

                // Videos are already compressed, so compressing them again would only take time
                var zipPath = folder.File("clips.zip");
                await ZipFile.CreateFromDirectoryAsync(clipsFolder, zipPath, CompressionLevel.NoCompression, includeBaseDirectory: false, cancellationToken);
                return PhysicalFile(zipPath, "application/zip", $"clips-{time}.zip");
            }
            catch (ClipException ex)
            {
                return Problem(ex.Message, statusCode: ex.StatusCode);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                logger.LogInformation("The visitor left before the clips were ready");
                return new EmptyResult();
            }
        }

        /// <summary>Saves SRT files next to the clips if asked. Returns the files to draw on each clip, if any.</summary>
        private async Task<string?[]> CreateCaptionsAsync(ClipRequest request, List<ClipRange> clips, List<string> clipPaths,
            string inputPath, WorkFolder folder, CancellationToken cancellationToken)
        {
            var filesToDraw = new string?[clips.Count];
            var foundSpeech = false;

            for (var i = 0; i < clips.Count; i++)
            {
                if (!await ffmpeg.ExtractAudioAsync(inputPath, folder.File($"audio-{i}"), clips[i], cancellationToken))
                    throw new ClipException(StatusCodes.Status422UnprocessableEntity, "Captions need a video with sound.");
            }
            speech.UseMinutes(clips.Sum(clip => clip.Length.TotalMinutes));

            for (var i = 0; i < clips.Count; i++)
            {
                var words = await speech.ReadWordsAsync(folder.File($"audio-{i}"), request.CaptionLanguage, cancellationToken);
                var (width, height) = await ffmpeg.GetClipSizeAsync(inputPath, clips[i], request.Format, cancellationToken);
                var captions = CaptionText.Group(words, maxCharacters: height > width ? 36 : 70);
                if (captions.Count == 0) continue;
                foundSpeech = true;

                if (request.Captions is CaptionChoice.SrtFile or CaptionChoice.Both)
                    await System.IO.File.WriteAllTextAsync(Path.ChangeExtension(clipPaths[i], ".srt"), CaptionText.ToSrt(captions), cancellationToken);
                if (request.Captions is CaptionChoice.OnVideo or CaptionChoice.Both)
                {
                    filesToDraw[i] = folder.File($"captions-{i}.ass");
                    await System.IO.File.WriteAllTextAsync(filesToDraw[i]!, CaptionText.ToAss(captions, width, height), cancellationToken);
                }
            }

            if (!foundSpeech)
                throw new ClipException(StatusCodes.Status422UnprocessableEntity, "No speech was found, so captions could not be made.");
            return filesToDraw;
        }

        /// <summary>Reads all clip times, adding every problem found to ModelState.</summary>
        private List<ClipRange> ReadClips(List<string?> startTimes, List<string?> endTimes, ClipFormat format)
        {
            const string startField = nameof(ClipRequest.StartTime), endField = nameof(ClipRequest.EndTime);
            var limits = options.Value;
            var clips = new List<ClipRange>();
            var (clipName, maxMinutes) = format == ClipFormat.Original ? ("clip", limits.MaxClipMinutes) : ("Short", limits.MaxShortsMinutes);

            if (startTimes.Count != endTimes.Count)
            {
                ModelState.AddModelError(endField, "Every clip needs a start time and an end time.");
                return clips;
            }
            if (startTimes.Count > limits.MaxClips)
            {
                ModelState.AddModelError(startField, $"You can make up to {limits.MaxClips} clips at once.");
                return clips;
            }

            for (var i = 0; i < startTimes.Count; i++)
            {
                var startIsValid = ClipTime.TryParse(startTimes[i], out var start);
                var endIsValid = ClipTime.TryParse(endTimes[i], out var end);

                if (!startIsValid) AddClipError(startField, i, startTimes.Count, ClipTime.FormatHelp);
                if (!endIsValid) AddClipError(endField, i, startTimes.Count, ClipTime.FormatHelp);
                if (!startIsValid || !endIsValid) continue;

                if (end <= start)
                    AddClipError(endField, i, startTimes.Count, "The end time must be after the start time.");
                else if (end - start > TimeSpan.FromMinutes(maxMinutes))
                    AddClipError(endField, i, startTimes.Count, $"A {clipName} can be up to {maxMinutes} minutes long.");
                else
                    clips.Add(new ClipRange(start, end));
            }

            if (clips.Sum(clip => clip.Length.TotalMinutes) > limits.MaxTotalClipMinutes)
                ModelState.AddModelError(endField, $"All clips together can be up to {limits.MaxTotalClipMinutes} minutes long.");
            return clips;
        }

        // For example clip-02_00-01-30_to_00-02-00.mp4, so the clips are easy to tell apart
        private static string FileName(ClipRange clip, int index) =>
            $@"clip-{index + 1:00}_{clip.Start:hh\-mm\-ss}_to_{clip.End:hh\-mm\-ss}.mp4";

        private void AddClipError(string field, int index, int count, string message) =>
            ModelState.AddModelError($"{field}[{index}]", count == 1 ? message : $"Clip {index + 1}: {message}");

        private ActionResult Invalid(string field, string message)
        {
            ModelState.AddModelError(field, message);
            return ValidationProblem();
        }
    }
}