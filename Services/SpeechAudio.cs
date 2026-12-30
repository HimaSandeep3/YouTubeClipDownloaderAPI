using System.Runtime.InteropServices;

namespace YouTubeClipDownloaderAPI.Services
{
    /// <summary>Works with 16-bit mono sound, as made by FfmpegService.ExtractAudioAsync.</summary>
    public static class SpeechAudio
    {
        public const int SampleRate = 16000;

        // The speech service accepts up to 30 seconds
        private const int MaxChunk = 29 * SampleRate, MinChunk = 20 * SampleRate, Block = SampleRate / 10;
        private const int SilenceLevel = 100;

        /// <summary>Splits long sound at its quietest moments, so that words are not cut in half.</summary>
        public static List<Range> Split(ReadOnlySpan<short> samples)
        {
            var chunks = new List<Range>();
            var start = 0;
            while (samples.Length - start > MaxChunk)
            {
                var end = start + QuietestMoment(samples.Slice(start, MaxChunk));
                chunks.Add(start..end);
                start = end;
            }
            if (start < samples.Length) chunks.Add(start..samples.Length);
            return chunks;
        }

        public static bool IsSilent(ReadOnlySpan<short> samples) =>
            !samples.ContainsAnyExceptInRange((short)-SilenceLevel, (short)SilenceLevel);

        public static byte[] ToWav(ReadOnlySpan<short> samples)
        {
            var sound = MemoryMarshal.AsBytes(samples);
            using var wav = new MemoryStream(44 + sound.Length);
            using var writer = new BinaryWriter(wav);
            writer.Write("RIFF"u8);
            writer.Write(36 + sound.Length);
            writer.Write("WAVEfmt "u8);
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(SampleRate);
            writer.Write(SampleRate * sizeof(short));
            writer.Write((short)sizeof(short));
            writer.Write((short)16);
            writer.Write("data"u8);
            writer.Write(sound.Length);
            writer.Write(sound);
            return wav.ToArray();
        }

        private static int QuietestMoment(ReadOnlySpan<short> samples)
        {
            var quietest = samples.Length;
            var lowest = long.MaxValue;
            for (var position = MinChunk; position + Block <= samples.Length; position += Block / 2)
            {
                long loudness = 0;
                foreach (var sample in samples.Slice(position, Block)) loudness += Math.Abs((int)sample);
                if (loudness >= lowest) continue;
                lowest = loudness;
                quietest = position + Block / 2;
            }
            return quietest;
        }
    }
}