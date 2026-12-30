using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using YouTubeClipDownloaderAPI.Models;

namespace YouTubeClipDownloaderAPI.Services
{
    public class FfmpegService(IOptions<ClipOptions> options, ILogger<FfmpegService> logger)
    {
        public const string TypeHelp = "Use an MP4, MOV, MKV or WebM video.";

        public static readonly HashSet<string> AllowedExtensions =
            new(StringComparer.OrdinalIgnoreCase) { ".mp4", ".mov", ".mkv", ".webm" };

        // Without these limits, a playlist disguised as a video could make ffmpeg open other files or web addresses
        private static readonly string[] SafeInput = ["-protocol_whitelist", "file", "-format_whitelist", "mov,matroska"];

        private readonly SemaphoreSlim _jobs = new(options.Value.MaxParallelJobs);

        /// <summary>Waits until a video can be processed. Dispose the result to let the next one start.</summary>
        public async Task<IDisposable> WaitForTurnAsync(CancellationToken cancellationToken)
        {
            if (!await _jobs.WaitAsync(TimeSpan.FromSeconds(options.Value.MaxQueueSeconds), cancellationToken))
                throw new ClipException(StatusCodes.Status503ServiceUnavailable, "The server is busy. Please try again in a few minutes.");
            return new Turn(_jobs);
        }

        /// <summary>Returns null when the file is not a supported video.</summary>
        public async Task<TimeSpan?> GetVideoDurationAsync(string path, CancellationToken cancellationToken)
        {
            var (succeeded, output) = await RunAsync(options.Value.FfprobePath,
            [
                "-v", "error", .. SafeInput,
                "-select_streams", "V:0",
                "-show_entries", "stream=codec_type:format=duration",
                "-of", "default=noprint_wrappers=1",
                path
            ], options.Value.ProbeTimeoutSeconds, cancellationToken);
            if (!succeeded) return null;

            var lines = output.Split('\n', StringSplitOptions.TrimEntries);
            var duration = lines.FirstOrDefault(line => line.StartsWith("duration="))?["duration=".Length..];
            return lines.Contains("codec_type=video")
                && double.TryParse(duration, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds)
                && seconds > 0 && seconds < TimeSpan.MaxValue.TotalSeconds
                    ? TimeSpan.FromSeconds(seconds)
                    : null;
        }

        /// <summary>Saves the sound of a clip for SpeechAudio. Returns false when the video has no sound.</summary>
        public async Task<bool> ExtractAudioAsync(string inputPath, string outputPath, ClipRange clip, CancellationToken cancellationToken)
        {
            var (succeeded, _) = await RunAsync(options.Value.FfmpegPath,
            [
                "-nostdin", "-v", "error", "-y", .. SafeInput,
                "-ss", Seconds(clip.Start), "-i", inputPath, "-t", Seconds(clip.Length),
                "-map", "0:a:0", "-ac", "1", "-ar", $"{SpeechAudio.SampleRate}",
                // Sound that starts late, or has gaps, is filled with silence to keep the caption times right
                "-af", "aresample=async=1:first_pts=0",
                "-f", "s16le", outputPath
            ], options.Value.ClipTimeoutSeconds, cancellationToken);
            return succeeded;
        }

        /// <summary>Returns the size of the finished clip, after any rotation or change of format.</summary>
        public async Task<(int Width, int Height)> GetClipSizeAsync(string inputPath, ClipRange clip, ClipFormat format, CancellationToken cancellationToken)
        {
            var (_, output) = await RunAsync(options.Value.FfmpegPath,
            [
                "-nostdin", "-v", "error", .. SafeInput,
                "-ss", Seconds(clip.Start), "-i", inputPath,
                "-map", "0:V:0", "-vf", VideoFilter(format), "-frames:v", "1", "-f", "framecrc", "-"
            ], options.Value.ProbeTimeoutSeconds, cancellationToken);

            var size = Regex.Match(output, @"#dimensions 0: (\d+)x(\d+)");
            if (!size.Success)
                throw new ClipException(StatusCodes.Status422UnprocessableEntity, "The clip could not be created. The video may be damaged.");
            return (int.Parse(size.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(size.Groups[2].Value, CultureInfo.InvariantCulture));
        }

        /// <param name="captionsPath">An ASS file to draw on the video, or null for no captions.</param>
        public async Task CreateClipAsync(string inputPath, string outputPath, ClipRange clip, ClipFormat format,
            string? captionsPath, bool normalizeAudio, CancellationToken cancellationToken)
        {
            // Only the file name is used, because a full Windows path has characters with a special meaning in filters
            var filter = VideoFilter(format);
            if (captionsPath is not null) filter += $",ass={Path.GetFileName(captionsPath)}:shaping=complex";

            // Encoding again, instead of copying, makes the cut exact and the MP4 playable on all common devices
            List<string> arguments =
            [
                "-nostdin", "-v", "error", "-y", .. SafeInput,
                "-ss", Seconds(clip.Start), "-i", inputPath, "-t", Seconds(clip.Length),
                "-map", "0:V:0", "-map", "0:a:0?",
                "-vf", filter,
                "-c:v", "libx264", "-preset", "veryfast", "-crf", "20", "-pix_fmt", "yuv420p",
                "-c:a", "aac", "-b:a", "192k", "-ar", "48000"
            ];
            if (normalizeAudio) arguments.AddRange(["-af", "loudnorm"]);
            arguments.AddRange(["-movflags", "+faststart", outputPath]);

            var (succeeded, _) = await RunAsync(options.Value.FfmpegPath, arguments, options.Value.ClipTimeoutSeconds, cancellationToken,
                workingFolder: Path.GetDirectoryName(captionsPath));
            if (!succeeded || !File.Exists(outputPath))
                throw new ClipException(StatusCodes.Status422UnprocessableEntity, "The clip could not be created. The video may be damaged.");
        }

        private static string VideoFilter(ClipFormat format)
        {
            // Some videos store stretched pixels, which must be corrected before changing the shape
            const string squarePixels = "scale=iw*sar:ih,setsar=1";
            const string fill = "force_original_aspect_ratio=increase:force_divisible_by=2";
            const string fit = "force_original_aspect_ratio=decrease:force_divisible_by=2";

            return format switch
            {
                // The background is blurred at a small size because that is much faster and looks the same
                ClipFormat.ShortsBlur =>
                    $"{squarePixels},split[back][front];" +
                    $"[back]scale=270:480:{fill},crop=270:480,boxblur=10:2,scale=1080:1920,setsar=1[blurred];" +
                    $"[front]scale=1080:1920:{fit},setsar=1[video];" +
                    "[blurred][video]overlay=(W-w)/2:(H-h)/2",
                ClipFormat.ShortsCrop => $"{squarePixels},scale=1080:1920:{fill},crop=1080:1920,setsar=1",
                _ => "scale=trunc(iw/2)*2:trunc(ih/2)*2"
            };
        }

        private static string Seconds(TimeSpan time) => time.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture);

        private async Task<(bool Succeeded, string Output)> RunAsync(string fileName, IEnumerable<string> arguments,
            int timeoutSeconds, CancellationToken cancellationToken, string? workingFolder = null)
        {
            var startInfo = new ProcessStartInfo(fileName)
            {
                WorkingDirectory = workingFolder ?? "",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            foreach (var argument in arguments) startInfo.ArgumentList.Add(argument);

            using var process = new Process { StartInfo = startInfo };
            try
            {
                process.Start();
            }
            catch (Win32Exception ex)
            {
                logger.LogError(ex, "{Program} could not be started. Is ffmpeg installed?", fileName);
                throw new ClipException(StatusCodes.Status503ServiceUnavailable, "Video processing is not available on this server right now.");
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

            // Both streams are read together because a full, unread stream would block the process
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                // The files can only be deleted after the process has fully stopped
                await process.WaitForExitAsync(CancellationToken.None);
                cancellationToken.ThrowIfCancellationRequested();

                logger.LogWarning("{Program} was stopped after {Seconds} seconds", fileName, timeoutSeconds);
                throw new ClipException(StatusCodes.Status503ServiceUnavailable, "The video took too long to process. Try a shorter clip.");
            }

            if (process.ExitCode != 0)
                logger.LogWarning("{Program} failed with exit code {ExitCode}: {Error}", fileName, process.ExitCode, await error);
            return (process.ExitCode == 0, await output);
        }

        private sealed class Turn(SemaphoreSlim jobs) : IDisposable
        {
            public void Dispose() => jobs.Release();
        }
    }
}
