using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http.Features;
using YouTubeClipDownloaderAPI.Models;
using YouTubeClipDownloaderAPI.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllers()
    .AddJsonOptions(json => json.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var clipSettings = builder.Configuration.GetSection("Clips");
builder.Services.Configure<ClipOptions>(clipSettings);
builder.Services.AddSingleton<FfmpegService>();

builder.Services.Configure<CaptionOptions>(builder.Configuration.GetSection("Captions"));
builder.Services.AddHttpClient(nameof(SpeechService), client => client.Timeout = TimeSpan.FromSeconds(60));
builder.Services.AddSingleton<SpeechService>();

// Stop oversized uploads early, leaving 1 MB for the other form fields
var limits = clipSettings.Get<ClipOptions>() ?? new ClipOptions();
var maxRequestBytes = limits.MaxFileSizeBytes + 1024 * 1024;
builder.WebHost.ConfigureKestrel(kestrel => kestrel.Limits.MaxRequestBodySize = maxRequestBytes);
builder.Services.Configure<FormOptions>(form => form.MultipartBodyLengthLimit = maxRequestBytes);

builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks();
builder.Services.AddRateLimiter(limiter => ClipLimits.Configure(limiter, limits));

// CORS configuration for both local and deployed frontend
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowReactApp", policy =>
    {
        policy.WithOrigins(
                "http://localhost:5173",             // Local dev frontend
                "https://youclipx.netlify.app" ,      // Deployed frontend on Netlify
                "https://youclipxdev.netlify.app"
            )
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

var app = builder.Build();

WorkFolder.DeleteLeftovers(app.Logger);

app.UseExceptionHandler();

// Use Swagger only in development
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// Use CORS globally
app.UseCors("AllowReactApp");

app.UseHttpsRedirection();

app.Use(async (context, next) =>
{
    if (ClipLimits.IsClipRequest(context) && context.Request.ContentLength > maxRequestBytes)
        await Results.Problem($"The video can be up to {limits.MaxFileSizeMb} MB.",
            statusCode: StatusCodes.Status413PayloadTooLarge).ExecuteAsync(context);
    else
        await next();
});
app.UseRateLimiter();
app.UseAuthorization();

app.MapControllers();
app.MapHealthChecks("/health");

app.Run();
