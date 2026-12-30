using Microsoft.AspNetCore.Http.Features;
using YouTubeClipDownloaderAPI.Models;
using YouTubeClipDownloaderAPI.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var clipSettings = builder.Configuration.GetSection("Clips");
builder.Services.Configure<ClipOptions>(clipSettings);
builder.Services.AddSingleton<FfmpegService>();

// Stop oversized uploads early, leaving 1 MB for the other form fields
var maxRequestBytes = (clipSettings.Get<ClipOptions>() ?? new ClipOptions()).MaxFileSizeBytes + 1024 * 1024;
builder.WebHost.ConfigureKestrel(kestrel => kestrel.Limits.MaxRequestBodySize = maxRequestBytes);
builder.Services.Configure<FormOptions>(form => form.MultipartBodyLengthLimit = maxRequestBytes);

// ? CORS configuration for both local and deployed frontend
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

// ? Use Swagger only in development
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// ? Use CORS globally
app.UseCors("AllowReactApp");

app.UseHttpsRedirection();
app.UseAuthorization();

app.MapControllers();

app.Run();
