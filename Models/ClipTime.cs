using System.Globalization;
using System.Text.RegularExpressions;

namespace YouTubeClipDownloaderAPI.Models
{
    public static partial class ClipTime
    {
        public const string FormatHelp = "Use seconds (90), minutes and seconds (1:30) or hours, minutes and seconds (0:01:30).";

        // TimeSpan.Parse is not used because it reads "90" as 90 days and "1:30" as 1 hour 30 minutes
        public static bool TryParse(string? text, out TimeSpan time)
        {
            time = default;
            var match = Pattern().Match(text?.Trim() ?? "");
            if (!match.Success) return false;

            var hours = Number(match.Groups["h"]);
            var minutes = Number(match.Groups["m"]);
            var seconds = Number(match.Groups["s"]);
            if (match.Groups["m"].Success && seconds >= 60) return false;
            if (match.Groups["h"].Success && minutes >= 60) return false;

            time = TimeSpan.FromSeconds((double)(hours * 3600 + minutes * 60 + seconds));
            return true;
        }

        private static decimal Number(Group group) =>
            group.Success ? decimal.Parse(group.ValueSpan, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture) : 0;

        [GeneratedRegex(@"^(?:(?:(?<h>[0-9]{1,2}):)?(?<m>[0-9]{1,3}):)?(?<s>[0-9]{1,5}(?:\.[0-9]{1,3})?)\z")]
        private static partial Regex Pattern();
    }
}
