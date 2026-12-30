using YouTubeClipDownloaderAPI.Services;

namespace YouTubeClipDownloaderAPI.Tests
{
    public class CaptionTests
    {
        [Fact]
        public void StartsANewCaptionAfterPausesSentencesAndLongText()
        {
            SpokenWord[] words =
            [
                new("Hello", 0, 0.4), new("world.", 0.5, 1), new("Next", 1.1, 1.5), new("one", null, null),
                new("pause", 3, 3.4), new("abcdefghij", 3.5, 4), new("klmnopqrst", 4.1, 4.5)
            ];

            var captions = CaptionText.Group(words, maxCharacters: 20);

            Assert.Equal(["Hello world.", "Next one", "pause abcdefghij", "klmnopqrst"], captions.Select(caption => caption.Text));
            Assert.All(captions.Zip(captions.Skip(1)), pair => Assert.True(pair.First.End <= pair.Second.Start));
        }

        [Fact]
        public void CountsVisibleLettersInTelugu()
        {
            // 12 characters each, but only 4 visible letters
            var captions = CaptionText.Group([new("స్త్రీకికికి", 0, 1), new("స్త్రీకికికి", 1, 2)], maxCharacters: 14);
            Assert.Single(captions);
        }

        [Fact]
        public void WritesSrtWithoutTags()
        {
            var captions = CaptionText.Group([new("<b>నమస్తే</b>", 3661.5, 3663), new("{\\an8}friends", 3663.1, 3664)], maxCharacters: 40);
            Assert.Equal("1\n01:01:01,500 --> 01:01:04,200\nbనమస్తే/b an8friends\n\n", CaptionText.ToSrt(captions));
        }

        [Fact]
        public void SplitsLongSoundWhereItIsQuiet()
        {
            var samples = new short[40 * SpeechAudio.SampleRate];
            Array.Fill(samples, (short)5000);
            samples.AsSpan(24 * SpeechAudio.SampleRate, SpeechAudio.SampleRate / 2).Clear();

            var chunks = SpeechAudio.Split(samples);

            Assert.Equal(2, chunks.Count);
            Assert.InRange(chunks[0].End.Value / (double)SpeechAudio.SampleRate, 24, 24.5);
            Assert.Equal(chunks[0].End, chunks[1].Start);
            Assert.Equal(samples.Length, chunks[1].End.Value);
        }
    }
}