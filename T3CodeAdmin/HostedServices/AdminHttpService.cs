using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using T3CodeAdmin.Server;
using T3CodeAdmin.Services;

namespace T3CodeAdmin.HostedServices;

/// <summary>
/// Владеет жизненным циклом HTTP-сервера: стартует на порту из config.json и
/// пересобирается при смене порта (вкладка Settings). Работает как BackgroundService.
/// </summary>
public sealed class AdminHttpService : BackgroundService
{
    private readonly ILogger<AdminHttpService> _log;
    private readonly ILoggerFactory _logFactory;
    private readonly IConfigService _config;
    private readonly AdminRouter _router;
    private HttpServer? _server;

    public AdminHttpService(ILoggerFactory logFactory, ILogger<AdminHttpService> log, IConfigService config, AdminRouter router)
    {
        _logFactory = logFactory;
        _log = log;
        _config = config;
        _router = router;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await _config.LoadAsync(stoppingToken);
        _log.LogInformation("[shutdown] ExecuteAsync started");

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var port = _config.Current.Server.Port;
                if (port < 1 || port > 65535)
                {
                    _log.LogWarning("Некорректный порт в конфиге ({Port}), повторю через 2с", port);
                    await Task.Delay(2000, stoppingToken);
                    continue;
                }

                try
                {
                    StopCurrentServer();
                    var srv = new HttpServer(_logFactory.CreateLogger<HttpServer>(), System.Net.IPAddress.Any, port);
                    srv.OnRequest = req => _router.Handle(req).GetAwaiter().GetResult();
                    _server = srv;
                    _log.LogInformation("HTTP-сервер запущен на порту {Port}", port);
                    await srv.StartAsync(stoppingToken); // блокирует до остановки/ошибки привязки
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _log.LogError(ex, "Ошибка запуска HTTP-сервера на порту {Port}", port);
                    await Task.Delay(1000, stoppingToken); // автоповтор при занятом порту
                }
            }
        }
        finally
        {
            _log.LogInformation("[shutdown] ExecuteAsync finally");
            StopCurrentServer();
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        _log.LogInformation("[shutdown] AdminHttpService.StopAsync started");
        await base.StopAsync(cancellationToken);
        _log.LogInformation("[shutdown] AdminHttpService.StopAsync done");
    }

    /// <summary>
    /// Вызывается роутером при смене порта: останавливает текущий сервер.
    /// Основной цикл ExecuteAsync увидит завершение StartAsync и сам поднимет
    /// сервер на новом порту (его читает из config на каждой итерации).
    /// Блокировать поток запроса стартовать новый сервер здесь нельзя.
    /// </summary>
    public void RestartOnPortChanged(int newPort)
    {
        _log.LogInformation("Смена порта: останавливаю сервер, новый порт {Port}", newPort);
        StopCurrentServer();
    }

    private void StopCurrentServer()
    {
        try { _server?.Dispose(); } catch { /* ignore */ }
        _server = null;
    }
}
