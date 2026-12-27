using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System.Text.Json;
using T3CodeAdmin.Models;

namespace T3CodeAdmin.Services;

public interface IConfigService
{
    /// <summary>Загружает конфигурацию из config.json (создаёт файл по умолчанию при отсутствии).</summary>
    Task<AppConfig> LoadAsync(CancellationToken ct = default);

    /// <summary>Сохраняет текущую конфигурацию в config.json.</summary>
    Task SaveAsync(CancellationToken ct = default);

    /// <summary>Текущая (в памяти) конфигурация.</summary>
    AppConfig Current { get; }
}

public sealed class ConfigService : IConfigService
{
    private readonly ILogger<ConfigService> _log;
    private readonly string _configPath;
    private readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web);
    private volatile AppConfig _current = new();

    public ConfigService(ILogger<ConfigService> log)
    {
        _log = log;
        // Путь к config.json — рядом с exe (работает и в консоли, и как служба Windows).
        _configPath = Path.Combine(AppContext.BaseDirectory, "config.json");
    }

    public AppConfig Current => _current;

    public async Task<AppConfig> LoadAsync(CancellationToken ct = default)
    {
        if (!File.Exists(_configPath))
        {
            _log.LogInformation("config.json не найден, создаём файл по умолчанию в {Path}", _configPath);
            await SaveAsync(ct);
            return _current;
        }

        try
        {
            var builder = new ConfigurationBuilder()
                .SetBasePath(AppContext.BaseDirectory)
                .AddJsonFile("config.json", optional: false, reloadOnChange: false);

            var config = builder.Build();
            // Binder связывает корневой JSON в объект AppConfig (Auth/Server/T3Process).
            _current = config.Get<AppConfig>() ?? new AppConfig();
            _log.LogInformation("Конфигурация загружена из {Path}", _configPath);
            return _current;
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Ошибка загрузки config.json ({Path})", _configPath);
            // Возвращаем последнюю известную конфигурацию, не падая.
            return _current;
        }
    }

    public async Task SaveAsync(CancellationToken ct = default)
    {
        try
        {
            var json = JsonSerializer.Serialize(_current, _jsonOptions);
            Directory.CreateDirectory(Path.GetDirectoryName(_configPath)!);
            await File.WriteAllTextAsync(_configPath, json + "\n", ct);
            _log.LogInformation("Конфигурация сохранена в {Path}", _configPath);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Ошибка сохранения config.json ({Path})", _configPath);
            throw;
        }
    }
}
