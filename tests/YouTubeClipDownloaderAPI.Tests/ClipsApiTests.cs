using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.AspNetCore.Mvc.Testing;

namespace YouTubeClipDownloaderAPI.Tests
{
    public class ClipsApiTests
    {
        private static readonly byte[] SomeBytes = Encoding.ASCII.GetBytes("not a real video");

        [Theory]
        [InlineData("abc", "10", "Use seconds")]
        [InlineData("0", "10 & calc", "Use seconds")]
        [InlineData("10", "5", "must be after the start")]
        [InlineData("5", "0:05", "must be after the start")]
        [InlineData("0", "10:01", "up to 10 minutes")]
        [InlineData(null, "10", "StartTime")]
        [InlineData("0", null, "EndTime")]
        public async Task RejectsInvalidTimes(string? start, string? end, string message)
        {
            using var app = new ClipApp();
            await AssertRejected(await app.Send("video.mp4", SomeBytes, start, end), HttpStatusCode.BadRequest, message);
        }

        [Theory]
        [InlineData(new[] { "0", "5" }, new[] { "10" }, "Every clip needs")]
        [InlineData(new[] { "0", "9" }, new[] { "10", "5" }, "Clip 2: The end time must be after")]
        [InlineData(new[] { "0", "" }, new[] { "10", "5" }, "Clip 2: Use seconds")]
        [InlineData(new[] { "0", "0", "0" }, new[] { "9:00", "9:00", "9:00" }, "together can be up to 20 minutes")]
        [InlineData(new[] { "0", "0", "0", "0" }, new[] { "1", "1", "1", "1" }, "up to 3 clips")]
        public async Task RejectsInvalidClipLists(string[] starts, string[] ends, string message)
        {
            using var app = new ClipApp(("MaxClips", "3"));
            await AssertRejected(await app.Send("video.mp4", SomeBytes, starts, ends), HttpStatusCode.BadRequest, message);
        }

        [Fact]
        public async Task ReportsEveryInvalidClip()
        {
            using var app = new ClipApp();
            var response = await app.Send("video.mp4", SomeBytes, ["abc", "0", "9"], ["5", "5", "2"]);
            await AssertRejected(response, HttpStatusCode.BadRequest, "Clip 1:");
            await AssertRejected(response, HttpStatusCode.BadRequest, "Clip 3:");
        }

        [Fact]
        public async Task ReturnsOneMp4OrAZipOfClips()
        {
            Assert.SkipUnless(IsInstalled("ffmpeg"), "ffmpeg is not installed");
            var video = await CreateVideo(seconds: 6);
            using var app = new ClipApp();

            var one = await app.Send("video.mp4", video, "1", "2");
            Assert.Equal("video/mp4", one.Content.Headers.ContentType?.MediaType);

            var several = await app.Send("video.mp4", video, ["0", "0:03"], ["2", "0:06"]);
            Assert.Equal("application/zip", several.Content.Headers.ContentType?.MediaType);
            using var zip = new ZipArchive(await several.Content.ReadAsStreamAsync(TestContext.Current.CancellationToken));
            Assert.Equal(["clip-01_00-00-00_to_00-00-02.mp4", "clip-02_00-00-03_to_00-00-06.mp4"],
                zip.Entries.Select(entry => entry.FullName).Order());
            Assert.All(zip.Entries, entry => Assert.True(entry.Length > 0));

            var tooLate = await app.Send("video.mp4", video, ["0", "20"], ["2", "25"]);
            await AssertRejected(tooLate, HttpStatusCode.BadRequest, "Clip 2: The start time is after the end of the video");
        }

        [Theory]
        [InlineData("program.exe")]
        [InlineData("playlist.m3u8")]
        [InlineData("video.mp4.txt")]
        [InlineData("video")]
        public async Task RejectsOtherFileTypes(string fileName)
        {
            using var app = new ClipApp();
            await AssertRejected(await app.Send(fileName, SomeBytes), HttpStatusCode.BadRequest, "Use an MP4");
        }

        [Fact]
        public async Task RejectsMissingAndEmptyVideos()
        {
            using var app = new ClipApp();
            await AssertRejected(await app.Send(null, []), HttpStatusCode.BadRequest, "Video");
            await AssertRejected(await app.Send("video.mp4", []), HttpStatusCode.BadRequest, "empty");
        }

        [Theory]
        [InlineData(1024 * 1024 + 1, HttpStatusCode.BadRequest)]
        [InlineData(3 * 1024 * 1024, HttpStatusCode.RequestEntityTooLarge)]
        public async Task RejectsLargeVideos(int size, HttpStatusCode expected)
        {
            using var app = new ClipApp(("MaxFileSizeMb", "1"));
            await AssertRejected(await app.Send("video.mp4", new byte[size]), expected, "up to 1 MB");
        }

        [Fact]
        public async Task LimitsRequestsPerVisitor()
        {
            using var app = new ClipApp(("ClipsPerVisitor", "2"));
            await app.Send("video.txt", SomeBytes);
            await app.Send("video.txt", SomeBytes);

            var response = await app.Send("video.txt", SomeBytes);

            await AssertRejected(response, HttpStatusCode.TooManyRequests, "try again");
            Assert.NotNull(response.Headers.RetryAfter);
        }

        [Fact]
        public async Task ExplainsWhenFfmpegIsMissing()
        {
            using var app = new ClipApp(("FfprobePath", "no-such-program"));
            await AssertRejected(await app.Send("video.mp4", SomeBytes), HttpStatusCode.ServiceUnavailable, "not available");
        }

        [Theory]
        [InlineData("not a real video")]
        [InlineData("#EXTM3U\n#EXT-X-TARGETDURATION:10\n#EXTINF:10,\nhttp://127.0.0.1/secret.ts\n#EXT-X-ENDLIST\n")]
        [InlineData("ffconcat version 1.0\nfile '/etc/passwd'\n")]
        public async Task RejectsFilesDisguisedAsVideos(string content)
        {
            Assert.SkipUnless(IsInstalled("ffprobe"), "ffmpeg is not installed");
            using var app = new ClipApp();
            await AssertRejected(await app.Send("video.mp4", Encoding.ASCII.GetBytes(content)), HttpStatusCode.BadRequest, "could not be read as a video");
        }

        private static async Task AssertRejected(HttpResponseMessage response, HttpStatusCode status, string message)
        {
            Assert.Equal(status, response.StatusCode);
            Assert.Contains(message, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        }

        private static async Task<byte[]> CreateVideo(int seconds)
        {
            var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.mp4");
            try
            {
                using var process = Process.Start("ffmpeg", ["-v", "error", "-f", "lavfi", "-i", $"testsrc2=s=320x240:d={seconds}", path]);
                await process.WaitForExitAsync(TestContext.Current.CancellationToken);
                return await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
            }
            finally
            {
                File.Delete(path);
            }
        }

        private static bool IsInstalled(string program) =>
            (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
                .Any(folder => File.Exists(Path.Combine(folder, program)) || File.Exists(Path.Combine(folder, program + ".exe")));

        private sealed class ClipApp(params (string Name, string Value)[] settings) : IDisposable
        {
            private readonly WebApplicationFactory<Program> _app = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
            {
                foreach (var (name, value) in settings) host.UseSetting($"Clips:{name}", value);
            });

            public Task<HttpResponseMessage> Send(string? fileName, byte[] video,             string? start = "0", string? end = "10") =>
                            Send(fileName, video, start is null ? [] : [start], end is null ? [] : [end]);

                        public Task<HttpResponseMessage> Send(string? fileName, byte[] video, string[] starts, string[] ends)
            {
                var form = new MultipartFormDataContent();
                            foreach (var start in starts) form.Add(new StringContent(start), "startTime");
                            foreach (var end in ends) form.Add(new StringContent(end), "endTime");
                if (fileName is not null)
                {
                    var file = new ByteArrayContent(video);
                    file.Headers.ContentType = new MediaTypeHeaderValue("video/mp4");
                    form.Add(file, "video", fileName);
                }
                return _app.CreateClient().PostAsync("/api/clips", form, TestContext.Current.CancellationToken);
            }

            public void Dispose() => _app.Dispose();
        }
    }
}