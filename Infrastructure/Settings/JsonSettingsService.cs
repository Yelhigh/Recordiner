using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Recordiner.Core.Abstractions;
using Recordiner.Core.Models;

namespace Recordiner.Infrastructure.Settings;

/// <summary>
/// Persists <see cref="AppSettings"/> as JSON under %APPDATA%\Recordiner\settings.json.
/// Lazily creates a new file on first run with sensible defaults.
/// </summary>
public sealed class JsonSettingsService : ISettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly ILogger<JsonSettingsService> _logger;
    private readonly string _filePath;
    private AppSettings _current;

    public JsonSettingsService(ILogger<JsonSettingsService> logger)
    {
        _logger = logger;
        var folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Recordiner");
        Directory.CreateDirectory(folder);
        _filePath = Path.Combine(folder, "settings.json");
        _current = LoadOrCreate();
    }

    public AppSettings Current => _current;

    public void Save()
    {
        try
        {
            File.WriteAllText(_filePath, JsonSerializer.Serialize(_current, JsonOptions));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save settings to {Path}", _filePath);
        }
    }

    public void Reload() => _current = LoadOrCreate();

    private AppSettings LoadOrCreate()
    {
        try
        {
            if (File.Exists(_filePath))
            {
                var json = File.ReadAllText(_filePath);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (loaded is not null) return loaded;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Settings file at {Path} was unreadable; falling back to defaults", _filePath);
        }

        var defaults = new AppSettings();
        try
        {
            File.WriteAllText(_filePath, JsonSerializer.Serialize(defaults, JsonOptions));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to write default settings to {Path}", _filePath);
        }
        return defaults;
    }
}
