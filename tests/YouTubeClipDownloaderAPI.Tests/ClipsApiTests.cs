using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using YouTubeClipDownloaderAPI.Services;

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
        [InlineData("tall")]
        [InlineData("99")]
        public async Task RejectsUnknownFormats(string format)
        {
            using var app = new ClipApp();
            await AssertRejected(await app.Send("video.mp4", SomeBytes, ["0"], ["1"], format), HttpStatusCode.BadRequest, "Format");
        }

        [Theory]
        [InlineData("ShortsBlur")]
        [InlineData("ShortsCrop")]
        public async Task RejectsLongShorts(string format)
        {
            using var app = new ClipApp();
            await AssertRejected(await app.Send("video.mp4", SomeBytes, ["0"], ["3:01"], format), HttpStatusCode.BadRequest, "A Short can be up to 3 minutes");
        }

        [Theory]
        [InlineData("Original", "321x241", "320x240")]
        [InlineData("ShortsBlur", "321x241", "1080x1920")]
        [InlineData("ShortsCrop", "321x241", "1080x1920")]
        [InlineData("ShortsBlur", "240x640", "1080x1920")]
        [InlineData("ShortsCrop", "240x640", "1080x1920")]
        public async Task MakesTheChosenShape(string format, string inputSize, string expectedSize)
        {
            Assert.SkipUnless(IsInstalled("ffmpeg"), "ffmpeg is not installed");
            using var app = new ClipApp();

            var response = await app.Send("video.mp4", await CreateVideo(seconds: 2, inputSize), ["0"], ["1"], format);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(expectedSize, await ReadSize(await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken)));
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

        [Fact]
        public async Task ExplainsWhenCaptionsAreNotSetUp()
        {
            using var app = new ClipApp();
            await AssertRejected(await app.Send("video.mp4", SomeBytes, ["0"], ["1"], captions: "OnVideo"),
                HttpStatusCode.ServiceUnavailable, "Captions are not available");
        }

        [Fact]
        public async Task MakesCaptionsForEveryClip()
        {
            Assert.SkipUnless(IsInstalled("ffmpeg"), "ffmpeg is not installed");
            using var app = new ClipApp { CaptionKey = "test-key" };

            // Sarvam accepts 30 seconds at a time, so the first clip is sent in two parts, split at the silence
            var response = await app.Send("video.mp4", await CreateVideo(seconds: 40, sound: "0.3*sin(2000*t)*(1-between(t,24,25))"),
                ["0", "36"], ["35", "39"], captions: "Both");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var zip = new ZipArchive(await response.Content.ReadAsStreamAsync(TestContext.Current.CancellationToken));
            Assert.Equal(["clip-01_00-00-00_to_00-00-35.mp4", "clip-01_00-00-00_to_00-00-35.srt",
                "clip-02_00-00-36_to_00-00-39.mp4", "clip-02_00-00-36_to_00-00-39.srt"], zip.Entries.Select(entry => entry.FullName).Order());
            Assert.Equal(3, app.SpeechRequests);

            using var reader = new StreamReader(zip.GetEntry("clip-01_00-00-00_to_00-00-35.srt")!.Open());
            var srt = await reader.ReadToEndAsync(TestContext.Current.CancellationToken);
            Assert.StartsWith("1\n00:00:01,000 --> 00:00:02,", srt);
            Assert.Contains("2\n00:00:25,", srt);
        }

        [Theory]
        [InlineData("0.3*sin(2000*t)", HttpStatusCode.Forbidden, HttpStatusCode.ServiceUnavailable, "Captions are not available", 1)]
        [InlineData("0.3*sin(2000*t)", HttpStatusCode.TooManyRequests, HttpStatusCode.ServiceUnavailable, "Captions are not available", 2)]
        [InlineData("0", HttpStatusCode.OK, HttpStatusCode.UnprocessableEntity, "No speech was found", 0)]
        [InlineData(null, HttpStatusCode.OK, HttpStatusCode.UnprocessableEntity, "need a video with sound", 0)]
        public async Task ExplainsWhenCaptionsFail(string? sound, HttpStatusCode speechStatus, HttpStatusCode expected, string message, int speechRequests)
        {
            Assert.SkipUnless(IsInstalled("ffmpeg"), "ffmpeg is not installed");
            using var app = new ClipApp { CaptionKey = "test-key", SpeechStatus = speechStatus };

            var response = await app.Send("video.mp4", await CreateVideo(seconds: 2, sound: sound), ["0"], ["1"], captions: "SrtFile");

            await AssertRejected(response, expected, message);
            Assert.Equal(speechRequests, app.SpeechRequests);
        }

        [Fact]
        public async Task LimitsCaptionMinutesPerDay()
        {
            Assert.SkipUnless(IsInstalled("ffmpeg"), "ffmpeg is not installed");
            using var app = new ClipApp { CaptionKey = "test-key", CaptionMinutesPerDay = 1 };
            var video = await CreateVideo(seconds: 41, sound: "0.3*sin(2000*t)");

            Assert.Equal(HttpStatusCode.OK, (await app.Send("video.mp4", video, ["0"], ["40"], captions: "SrtFile")).StatusCode);
            await AssertRejected(await app.Send("video.mp4", video, ["0"], ["40"], captions: "SrtFile"),
                HttpStatusCode.ServiceUnavailable, "Not enough caption minutes");
        }

        private static async Task AssertRejected(HttpResponseMessage response, HttpStatusCode status, string message)
        {
            Assert.Equal(status, response.StatusCode);
            Assert.Contains(message, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        }

        private static async Task<byte[]> CreateVideo(int seconds, string size = "320x240", string? sound = null)
        {
            var path = TempVideoPath();
            try
            {
                string[] soundInput = sound is null ? [] : ["-f", "lavfi", "-i", $"aevalsrc='{sound}':d={seconds}"];
                await Run("ffmpeg", ["-v", "error", "-f", "lavfi", "-i", $"testsrc2=s={size}:d={seconds}", .. soundInput, "-pix_fmt", "yuv444p", path]);
                return await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
            }
            finally
            {
                File.Delete(path);
            }
        }

        private static async Task<string> ReadSize(byte[] video)
        {
            var path = TempVideoPath();
            try
            {
                await File.WriteAllBytesAsync(path, video, TestContext.Current.CancellationToken);
                return await Run("ffprobe", "-v", "error", "-select_streams", "v:0", "-show_entries", "stream=width,height", "-of", "csv=p=0:s=x", path);
            }
            finally
            {
                File.Delete(path);
            }
        }

        private static string TempVideoPath() => Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.mp4");

        private static async Task<string> Run(string program, params string[] arguments)
        {
            using var process = Process.Start(new ProcessStartInfo(program, arguments) { RedirectStandardOutput = true })!;
            var output = await process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            await process.WaitForExitAsync(TestContext.Current.CancellationToken);
            return output.Trim();
        }

        private static bool IsInstalled(string program) =>
            (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
                .Any(folder => File.Exists(Path.Combine(folder, program)) || File.Exists(Path.Combine(folder, program + ".exe")));

        private sealed class ClipApp : IDisposable
        {
            private readonly WebApplicationFactory<Program> _app;
            private int _speechRequests;

            // Empty by default, so that a real key saved on this computer is never used by the tests
            public string CaptionKey { get; init; } = "";
            public int CaptionMinutesPerDay { get; init; } = 60;
            public HttpStatusCode SpeechStatus { get; init; } = HttpStatusCode.OK;
            public int SpeechRequests => _speechRequests;

            public ClipApp(params (string Name, string Value)[] settings)
            {
                _app = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
                {
                    foreach (var (name, value) in settings) host.UseSetting($"Clips:{name}", value);
                    host.UseSetting("Captions:ApiKey", CaptionKey);
                    host.UseSetting("Captions:MaxMinutesPerDay", $"{CaptionMinutesPerDay}");
                    host.ConfigureTestServices(services => services.AddHttpClient(nameof(SpeechService))
                        .ConfigurePrimaryHttpMessageHandler(() => new FakeSpeechServer(this)));
                });
            }

            public Task<HttpResponseMessage> Send(string? fileName, byte[] video, string? start = "0", string? end = "10") =>
                Send(fileName, video, start is null ? [] : [start], end is null ? [] : [end]);

            public Task<HttpResponseMessage> Send(string? fileName, byte[] video, string[] starts, string[] ends, string? format = null, string? captions = null)
            {
                var form = new MultipartFormDataContent();
                foreach (var start in starts) form.Add(new StringContent(start), "startTime");
                foreach (var end in ends) form.Add(new StringContent(end), "endTime");
                if (format is not null) form.Add(new StringContent(format), "format");
                if (captions is not null) form.Add(new StringContent(captions), "captions");
                if (fileName is not null)
                {
                    var file = new ByteArrayContent(video);
                    file.Headers.ContentType = new MediaTypeHeaderValue("video/mp4");
                    form.Add(file, "video", fileName);
                }
                return _app.CreateClient().PostAsync("/api/clips", form, TestContext.Current.CancellationToken);
            }

            public void Dispose() => _app.Dispose();

            private sealed class FakeSpeechServer(ClipApp app) : HttpMessageHandler
            {
                protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
                {
                    Interlocked.Increment(ref app._speechRequests);
                    Assert.Equal([app.CaptionKey], request.Headers.GetValues("api-subscription-key"));
                    return Task.FromResult(new HttpResponseMessage(app.SpeechStatus)
                    {
                        Content = new StringContent("""{"transcript":"Hello","words":[{"text":"Hello","start":1.0,"end":1.5},{"text":"friends","start":null,"end":null}]}""")
                    });
                }
            }
        }
    }
}