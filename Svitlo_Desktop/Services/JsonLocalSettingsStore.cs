using System.IO;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Svitlo_Core.Helpers;
using Svitlo_Desktop.Dto;
using Svitlo_Desktop.Services.Interfaces;

namespace Svitlo_Desktop.Services
{
    /// <summary>
    /// Keeps the selected queue in <c>settings.json</c> (FR-26). An unreadable or corrupt file is treated as empty.
    /// </summary>
    public sealed class JsonLocalSettingsStore : ILocalSettingsStore
    {
        private readonly AppPaths _paths;
        private readonly ILogger<JsonLocalSettingsStore> _logger;

        public JsonLocalSettingsStore(AppPaths paths, ILogger<JsonLocalSettingsStore> logger)
        {
            _paths = paths;
            _logger = logger;
        }

        public string? ReadQueue()
        {
            if (!File.Exists(_paths.SettingsFile))
            {
                return null;
            }

            try
            {
                LocalSettings? settings = JsonSerializer.Deserialize<LocalSettings>(File.ReadAllText(_paths.SettingsFile));
                string? queue = settings?.SelectedQueue;
                return QueuesHelper.IsValid(queue) ? queue : null;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException)
            {
                _logger.LogWarning(ex, "The local settings file could not be read; it is treated as empty.");
                return null;
            }
        }

        public void WriteQueue(string queue)
        {
            try
            {
                Directory.CreateDirectory(_paths.BaseFolder);
                string json = JsonSerializer.Serialize(new LocalSettings { SelectedQueue = queue });
                File.WriteAllText(_paths.SettingsFile, json);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                _logger.LogWarning(ex, "The local settings file could not be written.");
            }
        }
    }
}
