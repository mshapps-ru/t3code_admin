using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using T3CodeAdmin.Models;
using T3CodeAdmin.Services;

namespace T3CodeAdmin.Server;

/// <summary>Обработчик маршрутов админки (аутентификация, API, static-файлы).</summary>
public sealed class AdminRouter
{
    /// <summary>Десериализация без учёта регистра (фронт шлёт camelCase-ключи).</summary>
    private static readonly JsonSerializerOptions CaseInsensitiveJson = new(JsonSerializerDefaults.Web);

    private readonly ILogger<AdminRouter> _log;
    private readonly IAuthService _auth;
    private readonly IConfigService _config;
    private readonly IProcessManager _process;
    private readonly string _wwwrootPath;

    /// <summary>Вызывается при смене порта, чтобы пересобрать HTTP-сервер.</summary>
    public Action<int>? OnPortChanged { get; set; }

    public AdminRouter(ILogger<AdminRouter> log, IAuthService auth, IConfigService config, IProcessManager process)
    {
        _log = log;
        _auth = auth;
        _config = config;
        _process = process;
        _wwwrootPath = Path.Combine(AppContext.BaseDirectory, "wwwroot");
    }

    /// <summary>Обработка одного запроса -> ответ.</summary>
    public async Task<HttpResponse> Handle(HttpRequest request)
    {
        var path = NormalizePath(request.Path);

        // Статические файлы (CSS/JS/index.html).
        if ((path == "/index.html" || path.StartsWith("/css/") || path.StartsWith("/js/")) &&
            request.Method == "GET")
        {
            return ServeStatic(path);
        }

        // Публичный вход.
        if (path == "/login")
        {
            if (request.Method == "POST") return HandleLogin(request);
            return ServeStatic("/login.html");
        }

        // Все остальные маршруты требуют авторизации.
        if (!IsAuthenticated(request))
        {
            _log.LogWarning("Неавторизованный доступ к {Path}", request.Path);
            return HttpResponse.Redirect("/login");
        }

        // Авторизованный пользователь в корне видит дашборд.
        if (path == "/" && request.Method == "GET")
            return ServeStatic("/index.html");

        switch (request.Method + " " + path)
        {
            // Имена свойств в нижнем регистре — JS на фронте читает data.running/data.pid.
            case "GET /api/status":   return HttpResponse.Json(200, new { running = _process.CurrentStatus().Running, pid = _process.CurrentStatus().Pid });
            case "POST /api/logout":  _auth.InvalidateToken(GetCookieToken(request)); return HttpResponse.Redirect("/login");
            case "POST /api/start":   return HttpResponse.Json(200, Run(() => _process.StartT3Async()));
            case "POST /api/stop":    return HttpResponse.Json(200, Run(() => _process.StopT3Async()));
            case "POST /api/update":  return HttpResponse.Json(200, Run(() => _process.RunNpmUpdateAsync()));
            // Имена свойств в нижнем регистре — JS на фронте читает data.username/data.port.
            case "GET /api/config":   return HttpResponse.Json(200, new { username = _config.Current.Auth.Username, port = _config.Current.Server.Port });
            case "GET /api/config/file":  return HttpResponse.Json(200, new { content = await _config.ReadRawAsync() });
            case "POST /api/config/file": return await HandleSaveConfigFile(request);
            case "GET /api/log":      return HttpResponse.Json(200, _process.GetRecentLogs());
            case "POST /api/settings/save": return await HandleSaveSettings(request);
            case "POST /api/server/port":  return await HandleSetPort(request);
            default:
                return HttpResponse.Json(404, new { error = "not found" });
        }
    }

    private bool IsAuthenticated(HttpRequest request)
    {
        var token = GetCookieToken(request);
        return _auth.IsValidToken(token);
    }

    // ---- Авторизация / вход ----

    private HttpResponse HandleLogin(HttpRequest request)
    {
        string username, password;
        try
        {
            using var doc = JsonDocument.Parse(request.Body);
            var root = doc.RootElement;
            username = root.TryGetProperty("username", out var u) ? u.GetString() ?? "" : "";
            password = root.TryGetProperty("password", out var p) ? p.GetString() ?? "" : "";
        }
        catch (Exception)
        {
            return HttpResponse.Json(400, new { error = "invalid request body" });
        }

        if (!_auth.VerifyHash(password, _config.Current.Auth.PasswordHash))
        {
            _log.LogWarning("Неверный логин/пароль");
            return HttpResponse.Json(401, new { error = "invalid username or password" });
        }

        var token = _auth.CreateSessionToken();
        _log.LogInformation("Пользователь {User} вошёл (токен выдан)", username);
        return SetCookie(token);
    }

    private async Task<HttpResponse> HandleSaveSettings(HttpRequest request)
    {
        SaveSettings? settings;
        try
        {
            using var doc = JsonDocument.Parse(request.Body);
            // Варианты с учётом регистра: фронт отправляет username/currentPassword/newPassword,
            // а в записи свойства с заглавной буквы — без этого привязка молча не срабатывает.
            settings = doc.RootElement.Deserialize<SaveSettings>(CaseInsensitiveJson);
        }
        catch (Exception)
        {
            return HttpResponse.Json(400, new { error = "invalid request body" });
        }

        if (settings == null)
            return HttpResponse.Json(400, new { error = "invalid request body" });

        if (!string.IsNullOrEmpty(settings.Username))
            _config.Current.Auth.Username = settings.Username;

        // Пароль меняем только если задан новый И верный текущий
        // (если пароль не задан, текущий — пустая строка).
        if (!string.IsNullOrEmpty(settings.NewPassword))
        {
            if (!_auth.VerifyHash(settings.CurrentPassword ?? "", _config.Current.Auth.PasswordHash))
            {
                _log.LogWarning("Попытка смены пароля с неверным текущим паролем");
                return HttpResponse.Json(403, new { error = "Неверный текущий пароль" });
            }

            _config.Current.Auth.PasswordHash = _auth.HashPassword(settings.NewPassword);
            _log.LogInformation("Пароль администратора изменён и захеширован (SHA256)");
        }

        try
        {
            await _config.SaveAsync();
            return HttpResponse.Json(200, new { ok = true, username = _config.Current.Auth.Username });
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Ошибка сохранения настроек");
            return HttpResponse.Json(500, new { error = ex.Message });
        }
    }

    // ---- Редактор config.json (вкладка Settings) ----

    private async Task<HttpResponse> HandleSaveConfigFile(HttpRequest request)
    {
        string content;
        try
        {
            using var doc = JsonDocument.Parse(request.Body);
            content = doc.RootElement.TryGetProperty("content", out var c) ? c.GetString() ?? "" : "";
        }
        catch (Exception)
        {
            return HttpResponse.Json(400, new { error = "invalid request body" });
        }

        if (string.IsNullOrWhiteSpace(content))
            return HttpResponse.Json(400, new { error = "файл конфигурации не может быть пустым" });

        var oldPort = _config.Current.Server.Port;
        try
        {
            await _config.ReplaceAsync(content);
        }
        catch (ConfigValidationException ex)
        {
            _log.LogWarning("config.json не сохранён, ошибка валидации: {Msg}", ex.Message);
            return HttpResponse.Json(400, new { error = ex.Message });
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Ошибка записи config.json");
            return HttpResponse.Json(500, new { error = ex.Message });
        }

        var newPort = _config.Current.Server.Port;
        if (newPort != oldPort)
        {
            // Порт сервера изменился — пересобрать HTTP-сервер на новом порту.
            OnPortChanged?.Invoke(newPort);
            return HttpResponse.Json(200, new { ok = true, username = _config.Current.Auth.Username, port = newPort, restarted = true });
        }

        return HttpResponse.Json(200, new { ok = true, username = _config.Current.Auth.Username, port = newPort, restarted = false });
    }

    // ---- Порт / перезапуск сервера ----

    private async Task<HttpResponse> HandleSetPort(HttpRequest request)
    {
        int port;
        try
        {
            using var doc = JsonDocument.Parse(request.Body);
            port = doc.RootElement.TryGetProperty("port", out var p) ? p.GetInt32() : 0;
        }
        catch (Exception)
        {
            return HttpResponse.Json(400, new { error = "invalid request body" });
        }

        if (port < 1 || port > 65535)
        {
            return HttpResponse.Json(400, new { error = "port must be between 1 and 65535" });
        }

        _config.Current.Server.Port = port;
        OnPortChanged?.Invoke(port); // пересобрать HTTP-сервер на новом порту
        return HttpResponse.Json(200, new { ok = true, port });
    }

    private HttpResponse Run(Func<Task> action)
    {
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            action().GetAwaiter().GetResult();
            return HttpResponse.Json(200, new { ok = true });
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Ошибка выполнения действия");
            return HttpResponse.Json(500, new { error = ex.Message });
        }
    }

    // ---- Static-файлы ----

    private HttpResponse ServeStatic(string path)
    {
        var rel = path.StartsWith("/") ? path.Substring(1) : path;
        var full = Path.GetFullPath(Path.Combine(_wwwrootPath, rel));

        // Защита от выхода за пределы wwwroot.
        if (!full.StartsWith(_wwwrootPath, StringComparison.Ordinal))
            return HttpResponse.Json(403, new { error = "forbidden" });

        if (!File.Exists(full))
            return HttpResponse.Json(404, new { error = "not found" });

        var bytes = File.ReadAllBytes(full);
        var contentType = GetContentType(rel);
        var resp = new HttpResponse { StatusCode = 200 };
        resp.AddHeader("Content-Type", contentType);
        resp.Body = bytes;
        return resp;
    }

    private static string GetContentType(string rel) =>
        Path.GetExtension(rel).ToLowerInvariant() switch
        {
            ".html" => "text/html; charset=utf-8",
            ".css" => "text/css; charset=utf-8",
            ".js" => "application/javascript; charset=utf-8",
            ".json" => "application/json; charset=utf-8",
            ".ico" => "image/x-icon",
            ".png" => "image/png",
            ".svg" => "image/svg+xml",
            _ => "application/octet-stream",
        };

    private HttpResponse SetCookie(string token)
    {
        var resp = new HttpResponse { StatusCode = 200, ReasonPhrase = "OK" };
        resp.AddHeader("Set-Cookie", $"T3Token={token}; Path=/; HttpOnly; SameSite=Strict");
        return resp;
    }

    private static string? GetCookieToken(HttpRequest request)
    {
        var cookie = request.Headers.TryGetValue("Cookie", out var c) ? c : null;
        if (string.IsNullOrEmpty(cookie)) return null;
        foreach (var part in cookie.Split(';'))
        {
            var kv = part.Trim();
            if (kv.StartsWith("T3Token=", StringComparison.OrdinalIgnoreCase))
                return kv.Substring("T3Token=".Length);
        }
        return null;
    }

    private static string NormalizePath(string path)
    {
        if (string.IsNullOrEmpty(path) || path == "/") return "/";
        var p = "/" + path.TrimStart('/');
        // Убираем query-string.
        var q = p.IndexOf('?');
        return q >= 0 ? p.Substring(0, q) : p;
    }

    private record SaveSettings
    {
        public string? Username { get; init; }
        public string? CurrentPassword { get; init; }
        public string? NewPassword { get; init; }
    }
}
