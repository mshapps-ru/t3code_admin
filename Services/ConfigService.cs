using System.Text.Json;
using T3CodeAdmin.Models;

namespace T3CodeAdmin.Services;

public class ConfigService
{
    private readonly string _filePath;
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public ConfigService()
    {
        var baseDir = AppContext.BaseDirectory;
        _filePath = Path.Combine(baseDir, "config.json");
    }

    public AppConfig Load()
    {
        if (!File.Exists(_filePath))
        {
            var defaultConfig = new AppConfig();
            Save(defaultConfig);
            return defaultConfig;
        }

        var json = File.ReadAllText(_filePath);
        return JsonSerializer.Deserialize<AppConfig>(json, _jsonOptions)
               ?? throw new InvalidOperationException("Failed to deserialize config.json");
    }

    public void Save(AppConfig config)
    {
        var json = JsonSerializer.Serialize(config, _jsonOptions);
        File.WriteAllText(_filePath, json);
    }
}
