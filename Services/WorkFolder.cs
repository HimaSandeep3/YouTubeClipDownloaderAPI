namespace YouTubeClipDownloaderAPI.Services
{
    /// <summary>A temporary folder used by one request and deleted when disposed.</summary>
    public sealed class WorkFolder : IDisposable
    {
        private static readonly string Root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "clip-maker");

        private readonly ILogger _logger;

        public string Path { get; } = System.IO.Path.Combine(Root, Guid.NewGuid().ToString("N"));

        public WorkFolder(ILogger logger)
        {
            _logger = logger;
            Directory.CreateDirectory(Path);
        }

        public string File(string name) => System.IO.Path.Combine(Path, name);

        public void Dispose() => Delete(Path, _logger);

        /// <summary>Removes folders left behind if the server stopped in the middle of a request.</summary>
        public static void DeleteLeftovers(ILogger logger)
        {
            if (!Directory.Exists(Root)) return;
            foreach (var folder in Directory.GetDirectories(Root))
                if (Directory.GetLastWriteTimeUtc(folder) < DateTime.UtcNow.AddHours(-6))
                    Delete(folder, logger);
        }

        private static void Delete(string folder, ILogger logger)
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "Could not delete the temporary folder {Folder}", folder);
            }
        }
    }
}