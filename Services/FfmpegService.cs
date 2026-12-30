using System.Diagnostics;
using System.Globalization;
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

        /// <summary>Returns null when the file is not a supported video.</summary>
        public async Task<TimeSpan?> GetVideoDurationAsync(string path)
        {
            var (succeeded, output) = await RunAsync(options.Value.FfprobePath,
            [
                "-v", "error", .. SafeInput,
                "-select_streams", "V:0",
                "-show_entries", "stream=codec_type:format=duration",
                "-of", "default=noprint_wrappers=1",
                path
            ]);
            if (!succeeded) return null;

            var lines = output.Split('\n', StringSplitOptions.TrimEntries);
            var duration = lines.FirstOrDefault(line => line.StartsWith("duration="))?["duration=".Length..];
            return lines.Contains("codec_type=video")
                && double.TryParse(duration, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds)
                && seconds > 0 && seconds < TimeSpan.MaxValue.TotalSeconds
                    ? TimeSpan.FromSeconds(seconds)
                    : null;
        }

        public async Task<bool> CreateClipAsync(string inputPath, string outputPath, TimeSpan start, TimeSpan length, bool normalizeAudio)
        {
            // Encoding again, instead of copying, makes the cut exact and the MP4 playable on all common devices
            List<string> arguments =
            [
                "-nostdin", "-v", "error", "-y", .. SafeInput,
                "-ss", Seconds(start), "-i", inputPath, "-t", Seconds(length),
                "-map", "0:V:0", "-map", "0:a:0?",
                "-vf", "scale=trunc(iw/2)*2:trunc(ih/2)*2",
                "-c:v", "libx264", "-preset", "veryfast", "-crf", "20", "-pix_fmt", "yuv420p",
                "-c:a", "aac", "-b:a", "192k", "-ar", "48000"
            ];
            if (normalizeAudio) arguments.AddRange(["-af", "loudnorm"]);
            arguments.AddRange(["-movflags", "+faststart", outputPath]);

            var (succeeded, _) = await RunAsync(options.Value.FfmpegPath, arguments);
            return succeeded && File.Exists(outputPath);
        }

        private static string Seconds(TimeSpan time) => time.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture);

        private async Task<(bool Succeeded, string Output)> RunAsync(string fileName, IEnumerable<string> arguments)
        {
            var startInfo = new ProcessStartInfo(fileName)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            foreach (var argument in arguments) startInfo.ArgumentList.Add(argument);

            using var process = Process.Start(startInfo)!;
            // Both streams are read together because a full, unread stream would block the process
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            await Task.WhenAll(output, error, process.WaitForExitAsync());

            if (process.ExitCode != 0)
                logger.LogWarning("{Program} failed with exit code {ExitCode}: {Error}", fileName, process.ExitCode, await error);
            return (process.ExitCode == 0, await output);
        }
    }
}
