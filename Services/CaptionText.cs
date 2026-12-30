using System.Globalization;
using System.Text;

namespace YouTubeClipDownloaderAPI.Services
{
    /// <summary>A spoken word. The times are in seconds, and missing when the word could not be timed.</summary>
    public record SpokenWord(string Text, double? Start, double? End);

    public record Caption(string Text, double Start, double End);

    /// <summary>Groups words into captions and writes them as SRT or ASS files.</summary>
    public static class CaptionText
    {
        private const double LongPause = 0.7, LongestCaption = 5, ShortestCaption = 1;

        public static List<Caption> Group(IEnumerable<SpokenWord> words, int maxCharacters)
        {
            var captions = new List<Caption>();
            Caption? current = null;

            foreach (var word in words)
            {
                var text = Clean(word.Text);
                if (text.Length == 0) continue;

                var start = word.Start ?? current?.End ?? captions.LastOrDefault()?.End ?? 0;
                var end = Math.Max(start, word.End ?? start);

                if (current is not null && (start - current.End > LongPause
                    || end - current.Start > LongestCaption
                    || Length(current.Text) + 1 + Length(text) > maxCharacters
                    || ".?!।".Contains(current.Text[^1])))
                {
                    captions.Add(current);
                    current = null;
                }
                current = current is null ? new Caption(text, start, end) : new Caption($"{current.Text} {text}", current.Start, Math.Max(current.End, end));
            }
            if (current is not null) captions.Add(current);

            // Very short captions stay a little longer, but never overlap the next one
            for (var i = 0; i < captions.Count; i++)
            {
                var end = Math.Max(captions[i].End + 0.2, captions[i].Start + ShortestCaption);
                if (i + 1 < captions.Count) end = Math.Max(captions[i].Start, Math.Min(end, captions[i + 1].Start));
                captions[i] = captions[i] with { End = end };
            }
            return captions;
        }

        public static string ToSrt(IEnumerable<Caption> captions)
        {
            var srt = new StringBuilder();
            foreach (var (index, caption) in captions.Index())
                srt.Append($"{index + 1}\n{Time(caption.Start, @"hh\:mm\:ss\,fff")} --> {Time(caption.End, @"hh\:mm\:ss\,fff")}\n{caption.Text}\n\n");
            return srt.ToString();
        }

        /// <summary>ASS is used for drawing because, unlike SRT, it sets the size and position of the text.</summary>
        public static string ToAss(IEnumerable<Caption> captions, int width, int height)
        {
            var isVertical = height > width;
            var fontSize = Math.Min(width, height) * 7 / 100;
            var sideMargin = width * 7 / 100;
            // Phone apps cover the bottom of vertical videos with buttons and text
            var bottomMargin = height * (isVertical ? 22 : 6) / 100;

            var ass = new StringBuilder($"""
                [Script Info]
                ScriptType: v4.00+
                PlayResX: {width}
                PlayResY: {height}
                WrapStyle: 0
                ScaledBorderAndShadow: yes

                [V4+ Styles]
                Format: Name, Fontname, Fontsize, PrimaryColour, OutlineColour, BackColour, Bold, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV, Encoding
                Style: Default,Noto Sans,{fontSize},&H00FFFFFF,&H00000000,&H80000000,-1,1,{Math.Max(1, fontSize / 14)},0,2,{sideMargin},{sideMargin},{bottomMargin},1

                [Events]
                Format: Layer, Start, End, Style, Text

                """);
            foreach (var caption in captions)
                ass.Append($"Dialogue: 0,{Time(caption.Start, @"h\:mm\:ss\.ff")},{Time(caption.End, @"h\:mm\:ss\.ff")},Default,{caption.Text}\n");
            return ass.ToString();
        }

        // Braces and backslashes are drawing commands in ASS, and angle brackets are tags in SRT
        private static string Clean(string text) =>
            string.Concat(text.Where(character => !char.IsControl(character) && !@"{}\<>".Contains(character))).Trim();

        // One visible Telugu or Hindi letter is often several characters
        private static int Length(string text) => new StringInfo(text).LengthInTextElements;

        private static string Time(double seconds, string format) =>
            TimeSpan.FromSeconds(seconds).ToString(format, CultureInfo.InvariantCulture);
    }
}