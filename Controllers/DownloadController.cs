using Microsoft.AspNetCore.Mvc;
using System.Diagnostics;
using YouTubeClipDownloaderAPI.Models;

namespace YouTubeClipDownloaderAPI.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class DownloadController : ControllerBase
    {
        [HttpPost("clip")]
        public async Task<IActionResult> DownloadClip([FromBody] ClipRequest request)
        {
            if (!Directory.Exists("Downloads")) Directory.CreateDirectory("Downloads");
            if (!Directory.Exists("Clips")) Directory.CreateDirectory("Clips");

            // Get video title
            var titleCommand = $"yt-dlp --get-title {request.Url}";
            string videoTitle = RunCommandWithOutput(titleCommand);
            if (string.IsNullOrEmpty(videoTitle))
                videoTitle = Guid.NewGuid().ToString("N");

            videoTitle = SanitizeFilename(videoTitle);

            var downloadPath = Path.Combine("Downloads", $"{videoTitle}.mp4");
            var clipPath = Path.Combine("Clips", $"{videoTitle}_clip.mp4");

            // Download video
            var ytCommand = $"yt-dlp -f bestvideo+bestaudio --merge-output-format mp4 -o \"{downloadPath}\" {request.Url}";
            bool downloadSuccess = RunCommand(ytCommand);

            if (!downloadSuccess || !System.IO.File.Exists(downloadPath))
                return BadRequest("Failed to download video.");

            // Trim with or without normalization based on flag
            string ffmpegCommand;

            if (request.NormalizeAudio)
            {
                // Normalize audio (slower)
                ffmpegCommand = $"ffmpeg -y -i \"{downloadPath}\" -ss {request.StartTime} -to {request.EndTime} -af loudnorm -c:v copy \"{clipPath}\"";
            }
            else
            {
                // Fast trim (no audio processing)
                ffmpegCommand = $"ffmpeg -y -i \"{downloadPath}\" -ss {request.StartTime} -to {request.EndTime} -c copy \"{clipPath}\"";
            }

            bool trimSuccess = RunCommand(ffmpegCommand);

            if (!trimSuccess || !System.IO.File.Exists(clipPath))
                return BadRequest("Failed to trim video.");

            var content = await System.IO.File.ReadAllBytesAsync(clipPath);
            return File(content, "video/mp4", $"{videoTitle}_clip.mp4");
        }

        private string SanitizeFilename(string filename)
        {
            foreach (var c in Path.GetInvalidFileNameChars())
                filename = filename.Replace(c, '_');
            return filename;
        }

        private bool RunCommand(string command)
        {
            try
            {
                var process = new Process
                {
                    StartInfo = new ProcessStartInfo
                    {
                        FileName = "cmd.exe",
                        Arguments = $"/c {command}",
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        UseShellExecute = false,
                        CreateNoWindow = true
                    }
                };

                process.Start();
                string output = process.StandardOutput.ReadToEnd();
                string error = process.StandardError.ReadToEnd();
                process.WaitForExit();

                return process.ExitCode == 0;
            }
            catch
            {
                return false;
            }
        }

        private string RunCommandWithOutput(string command)
        {
            try
            {
                var process = new Process
                {
                    StartInfo = new ProcessStartInfo
                    {
                        FileName = "cmd.exe",
                        Arguments = $"/c {command}",
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        UseShellExecute = false,
                        CreateNoWindow = true
                    }
                };

                process.Start();
                string output = process.StandardOutput.ReadToEnd().Trim();
                process.WaitForExit();

                return process.ExitCode == 0 ? output : null;
            }
            catch
            {
                return null;
            }
        }
    }
}
