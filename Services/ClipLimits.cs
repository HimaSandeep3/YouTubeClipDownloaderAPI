using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using YouTubeClipDownloaderAPI.Models;

namespace YouTubeClipDownloaderAPI.Services
{
    /// <summary>Turns away extra clip requests before their upload is read.</summary>
    public static class ClipLimits
    {
        public static void Configure(RateLimiterOptions limiter, ClipOptions limits)
        {
            limiter.GlobalLimiter = PartitionedRateLimiter.CreateChained(
                PartitionedRateLimiter.Create<HttpContext, string>(context => IsClipRequest(context)
                    ? RateLimitPartition.GetConcurrencyLimiter("all", _ => new ConcurrencyLimiterOptions
                    {
                        PermitLimit = limits.MaxActiveRequests
                    })
                    : RateLimitPartition.GetNoLimiter("other")),
                PartitionedRateLimiter.Create<HttpContext, string>(context => IsClipRequest(context)
                    ? RateLimitPartition.GetFixedWindowLimiter($"visitor-{context.Connection.RemoteIpAddress}", _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = limits.ClipsPerVisitor,
                        Window = TimeSpan.FromMinutes(limits.VisitorWindowMinutes)
                    })
                    : RateLimitPartition.GetNoLimiter("other")));

            limiter.OnRejected = async (rejected, _) =>
            {
                // Only the per-visitor limit knows when to try again
                if (rejected.Lease.TryGetMetadata(MetadataName.RetryAfter, out var wait))
                {
                    var seconds = (int)Math.Ceiling(wait.TotalSeconds);
                    rejected.HttpContext.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
                    await Results.Problem($"You have made a lot of clips. Please try again in {Math.Max(1, (int)Math.Ceiling(wait.TotalMinutes))} minute(s).",
                        statusCode: StatusCodes.Status429TooManyRequests).ExecuteAsync(rejected.HttpContext);
                }
                else
                {
                    await Results.Problem("The server is busy. Please try again in a few minutes.",
                        statusCode: StatusCodes.Status503ServiceUnavailable).ExecuteAsync(rejected.HttpContext);
                }
            };
        }

        public static bool IsClipRequest(HttpContext context) =>
            HttpMethods.IsPost(context.Request.Method) && context.Request.Path.StartsWithSegments("/api/clips");
    }
}