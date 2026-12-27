using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using T3CodeAdmin.HostedServices;
using T3CodeAdmin.Server;
using T3CodeAdmin.Services;

// ---- Минимальный HTTP-сервер: DI + логирование без ASP.NET Core / Kestrel ----
var builder = Host.CreateApplicationBuilder(args);

builder.Logging.AddConsole();

builder.Services.AddSingleton<IConfigService, ConfigService>();
builder.Services.AddSingleton<IAuthService, AuthService>();
builder.Services.AddSingleton<IProcessManager, ProcessManager>();
// Роутер регистрируем как синглтон: и Program.cs создаёт экземпляр для событий,
// и AdminHttpService получает тот же объект через DI.
builder.Services.AddSingleton<AdminRouter>();
// AdminHttpService регистрируем как конкретный синглтон, чтобы его можно было
// резолвить по типу (нужно для RestartOnPortChanged при смене порта).
builder.Services.AddSingleton<AdminHttpService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<AdminHttpService>());

// Собираем хост до создания роутера: так получаем логгер и сервисы из провайдера.
var host = builder.Build();
using var scope = host.Services.CreateScope();
var sp = scope.ServiceProvider;

// Роутер: аутентификация + API-эндпоинты + static-файлы.
// Берём тот же синглтон, что и AdminHttpService, чтобы событие OnPortChanged срабатывало.
var router = sp.GetRequiredService<AdminRouter>();

// При смене порта (вкладка Settings) пересобрать HTTP-сервер на новом порту.
router.OnPortChanged += port =>
    sp.GetRequiredService<AdminHttpService>().RestartOnPortChanged(port);

// Порт из config.json (или дефолт 7779). Читаем вручную, т.к. GetInt32 недоступен в этой среде.
var port = ReadConfigPort();
Console.WriteLine($"T3CodeAdmin запущен. Порт админки: {port}.");

// Живой цикл хоста (консоль + Ctrl+C / SIGINT).
await host.RunAsync();

static int ReadConfigPort()
{
    const string path = "config.json";
    if (!File.Exists(path)) return 7779;
    try
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var root = doc.RootElement;
        if (root.TryGetProperty("Server", out var server) &&
            server.ValueKind == JsonValueKind.Object &&
            server.TryGetProperty("Port", out var p) &&
            p.ValueKind == JsonValueKind.Number)
        {
            return (int)p.GetInt32();
        }
    }
    catch (Exception) { /* повреждённый JSON -> дефолт */ }
    return 7779;
}
