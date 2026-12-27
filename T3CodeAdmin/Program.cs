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

// Приложение оконное (WinExe): консоли нет — логи всегда пишем в файл рядом с exe,
// в консоль только если она реально существует (например, запуск из отладчика).
FileLog.Init();
ConsoleLog.Sink = FileLog.Write;
if (ConsoleLog.HasConsole) builder.Logging.AddConsole();
builder.Logging.AddProvider(new FileLoggerProvider());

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
// Автозапуск t3 при старте админки (T3.AutoStart в config.json).
builder.Services.AddHostedService<T3AutoStartService>();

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
ConsoleLog.Write($"T3CodeAdmin запущен. Порт админки: {port}.");

// При любом выходе из хоста (Exit из трея, Ctrl+C, закрытие консоли) останавливаем t3,
// чтобы не оставлять сироту, занимающую порт.
var lifetime = sp.GetRequiredService<IHostApplicationLifetime>();
lifetime.ApplicationStopping.Register(() =>
{
    // StopT3Async — асинхронный; колбэк может выполняться на STA-потоке с WinForms-циклом сообщений,
    // где прямой GetResult() вешает навсегда (отложенные продолжения уйдут в непрокачиваемый цикл сообщений).
    // Поэтому исполняем остановку в пуле потоков и ждём её по событию с таймаутом.
    using var done = new ManualResetEventSlim(false);
    ConsoleLog.Write("[shutdown] hook start");
    ThreadPool.QueueUserWorkItem(_ =>
    {
        try
        {
            sp.GetRequiredService<IProcessManager>().StopT3Async().GetAwaiter().GetResult();
        }
        catch (Exception)
        {
            // best effort: не мешаем завершению приложения
        }
        finally
        {
            ConsoleLog.Write("[shutdown] hook: t3 stopped");
            done.Set();
        }
    });
    done.Wait(TimeSpan.FromSeconds(5));
    ConsoleLog.Write("[shutdown] hook done");
});

// Значок в системном трее (возле часов): меню «Настройки» / «Выход».
SystemTrayManager.Start(lifetime, sp.GetRequiredService<IConfigService>());

// --tray-settings — сразу открыть окно настроек трея (пригодится, если значок спрятан в overflow).
if (Array.Exists(args, a => a == "--tray-settings"))
    SystemTrayManager.RequestOpenSettings();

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
