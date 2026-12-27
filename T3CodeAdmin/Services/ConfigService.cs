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

    /// <summary>Читает «сырой» текст config.json (пустая строка, если файла нет).</summary>
    Task<string> ReadRawAsync(CancellationToken ct = default);

    /// <summary>
    /// Валидирует JSON-текст (синтаксис, известные секции, типы, порты),
    /// записывает его в config.json как есть и подменяет конфигурацию в памяти.
    /// Бросает ConfigValidationException при некорректных данных.
    /// </summary>
    Task ReplaceAsync(string json, CancellationToken ct = default);

    /// <summary>Текущая (в памяти) конфигурация.</summary>
    AppConfig Current { get; }
}

/// <summary>Ошибка валидации конфигурации (некорректный JSON, неизвестные секции, неверные порты).</summary>
public sealed class ConfigValidationException : Exception
{
    public ConfigValidationException(string message) : base(message) { }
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

    /// <summary>Секции верхнего уровня, разрешённые в config.json.</summary>
    private static readonly string[] KnownSections = ["auth", "server", "t3", "t3process"];

    public async Task<string> ReadRawAsync(CancellationToken ct = default)
    {
        if (!File.Exists(_configPath)) return "";
        return await File.ReadAllTextAsync(_configPath, ct);
    }

    public async Task ReplaceAsync(string json, CancellationToken ct = default)
    {
        // 1. Синтаксис JSON.
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            throw new ConfigValidationException($"Некорректный JSON: {ex.Message}");
        }

        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                throw new ConfigValidationException("config.json должен быть JSON-объектом { ... }");

            // 2. Известные секции (защита от опечаток в именах — иначе они молча проглотились бы).
            var unknown = doc.RootElement.EnumerateObject()
                .Select(p => p.Name)
                .Where(n => !KnownSections.Contains(n, StringComparer.OrdinalIgnoreCase))
                .ToArray();
            if (unknown.Length > 0)
                throw new ConfigValidationException(
                    $"Неизвестные секции: {string.Join(", ", unknown)}. Разрешены секции: auth, server, t3, t3Process");
        }

        // 3. Структура и типы (связывание с AppConfig).
        AppConfig parsed;
        try
        {
            parsed = JsonSerializer.Deserialize<AppConfig>(json, _jsonOptions) ?? new AppConfig();
        }
        catch (JsonException ex)
        {
            throw new ConfigValidationException($"Ошибка в структуре конфигурации: {ex.Message}");
        }

        // 4. Диапазоны портов.
        if (parsed.Server.Port < 1 || parsed.Server.Port > 65535)
            throw new ConfigValidationException("server.port должен быть от 1 до 65535");
        if (parsed.T3.Port < 1 || parsed.T3.Port > 65535)
            throw new ConfigValidationException("t3.port должен быть от 1 до 65535");

        // 5. t3Process — состояние времени выполнения (PID/флаг запуска приложения):
        //    сохраняем текущее значение из памяти, чтобы правка файла не рассогласовала учёт процесса.
        parsed.T3Process = _current.T3Process;

        // 6. Пишем файл как есть (форматирование пользователя) и подменяем конфигурацию в памяти.
        await File.WriteAllTextAsync(_configPath, json, ct);
        _current = parsed;
        _log.LogInformation("config.json обновлён из редактора ({Path})", _configPath);
    }
}
