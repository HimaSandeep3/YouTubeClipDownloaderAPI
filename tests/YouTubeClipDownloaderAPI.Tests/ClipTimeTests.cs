using YouTubeClipDownloaderAPI.Models;

namespace YouTubeClipDownloaderAPI.Tests
{
    public class ClipTimeTests
    {
        [Theory]
        [InlineData("90", 90)]
        [InlineData("1:30", 90)]
        [InlineData("0:01:30", 90)]
        [InlineData("1:02:03.5", 3723.5)]
        [InlineData(" 5 ", 5)]
        public void ReadsValidTimes(string text, double seconds)
        {
            Assert.True(ClipTime.TryParse(text, out var time));
            Assert.Equal(seconds, time.TotalSeconds);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("abc")]
        [InlineData("-5")]
        [InlineData("1:75")]
        [InlineData("1:60:00")]
        [InlineData("1:2:3:4")]
        [InlineData("1e3")]
        [InlineData("5 & calc")]
        [InlineData("5 -i other.mp4")]
        public void RejectsInvalidTimes(string? text) => Assert.False(ClipTime.TryParse(text, out _));
    }
}