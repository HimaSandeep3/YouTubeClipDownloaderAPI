using System.Net;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Extensions.Options;
using YouTubeClipDownloaderAPI.Models;

namespace YouTubeClipDownloaderAPI.Services
{
    /// <summary>Turns speech into timed words with Sarvam AI.</summary>
    public class SpeechService(IHttpClientFactory clients, IOptions<CaptionOptions> options, ILogger<SpeechService> logger)
    {
        private const string NotAvailable = "Captions are not available right now. You can still make clips without captions.";
        private const int ParallelRequests = 4;

        private readonly Lock _usageLock = new();
        private DateOnly _day;
        private double _minutesUsed;

        public void CheckIsSetUp()
        {
            if (!string.IsNullOrWhiteSpace(options.Value.ApiKey)) return;
            logger.LogError("Captions need a Sarvam AI key in the Captions:ApiKey setting");
            throw new ClipException(StatusCodes.Status503ServiceUnavailable, NotAvailable);
        }

        /// <summary>Counts the minutes towards today's limit, or refuses when too few are left.</summary>
        public void UseMinutes(double minutes)
        {
            lock (_usageLock)
            {
                var today = DateOnly.FromDateTime(DateTime.UtcNow);
                if (_day != today) (_day, _minutesUsed) = (today, 0);
                if (_minutesUsed + minutes > options.Value.MaxMinutesPerDay)
                    throw new ClipException(StatusCodes.Status503ServiceUnavailable,
                        "Not enough caption minutes are left for today. Try shorter clips, or make clips without captions.");
                _minutesUsed += minutes;
            }
        }

        public async Task<List<SpokenWord>> ReadWordsAsync(string audioPath, CaptionLanguage language, CancellationToken cancellationToken)
        {
            var sound = await File.ReadAllBytesAsync(audioPath, cancellationToken);
            var chunks = SpeechAudio.Split(Samples(sound));
            var words = new List<SpokenWord>[chunks.Count];

            await Parallel.ForAsync(0, chunks.Count,
                new ParallelOptions { MaxDegreeOfParallelism = ParallelRequests, CancellationToken = cancellationToken },
                async (i, token) =>
                {
                    var offset = (double)chunks[i].Start.Value / SpeechAudio.SampleRate;
                    var chunk = SpeechAudio.IsSilent(Samples(sound)[chunks[i]]) ? [] : await SendAsync(SpeechAudio.ToWav(Samples(sound)[chunks[i]]), language, token);
                    words[i] = [.. chunk.Select(word => word with { Start = word.Start + offset, End = word.End + offset })];
                });
            return [.. words.SelectMany(chunk => chunk)];
        }

        private static ReadOnlySpan<short> Samples(byte[] sound) => MemoryMarshal.Cast<byte, short>(sound);

        private async Task<List<SpokenWord>> SendAsync(byte[] wav, CaptionLanguage language, CancellationToken cancellationToken)
        {
            for (var isLastTry = false; ; isLastTry = true)
            {
                try
                {
                    using var response = await PostAsync(wav, language, cancellationToken);
                    var body = await response.Content.ReadAsStringAsync(cancellationToken);
                    if (response.IsSuccessStatusCode)
                        return JsonSerializer.Deserialize<SpeechResult>(body, JsonSerializerOptions.Web)?.Words ?? [];

                    logger.LogWarning("Sarvam AI answered {Status}: {Body}", (int)response.StatusCode, body[..Math.Min(body.Length, 500)]);
                    if (isLastTry || (response.StatusCode != HttpStatusCode.TooManyRequests && (int)response.StatusCode < 500))
                        throw new ClipException(StatusCodes.Status503ServiceUnavailable, NotAvailable);
                }
                catch (Exception ex) when (ex is HttpRequestException or JsonException
                    || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
                {
                    logger.LogWarning(ex, "Sarvam AI could not be used");
                    if (isLastTry) throw new ClipException(StatusCodes.Status503ServiceUnavailable, NotAvailable);
                }
                await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
            }
        }

        private async Task<HttpResponseMessage> PostAsync(byte[] wav, CaptionLanguage language, CancellationToken cancellationToken)
        {
            var file = new ByteArrayContent(wav);
            file.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
            using var request = new HttpRequestMessage(HttpMethod.Post, options.Value.Url)
            {
                Content = new MultipartFormDataContent
                {
                    { new StringContent("saaras:v4"), "model" },
                    // Keeps English words in English letters inside Telugu or Hindi speech
                    { new StringContent("codemix"), "mode" },
                    { new StringContent(LanguageCode(language)), "language_code" },
                    { new StringContent("word"), "timestamp_granularity" },
                    { file, "file", "audio.wav" }
                }
            };
            request.Headers.Add("api-subscription-key", options.Value.ApiKey);
            return await clients.CreateClient(nameof(SpeechService)).SendAsync(request, cancellationToken);
        }

        private static string LanguageCode(CaptionLanguage language) => language switch
        {
            CaptionLanguage.Telugu => "te-IN",
            CaptionLanguage.Hindi => "hi-IN",
            CaptionLanguage.English => "en-IN",
            _ => "unknown"
        };

        private sealed record SpeechResult(List<SpokenWord>? Words);
    }
}