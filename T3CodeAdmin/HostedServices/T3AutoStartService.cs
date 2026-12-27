using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using T3CodeAdmin.Services;

namespace T3CodeAdmin.HostedServices;

/// <summary>
/// Автозапуск t3 при старте T3Code Admin (если в config.json включён T3.AutoStart).
/// Выполняется один раз при старте хоста и больше в работе не участвует.
/// </summary>
public sealed class T3AutoStartService : BackgroundService
{
    private readonly ILogger<T3AutoStartService> _log;
    private readonly IConfigService _config;
    private readonly IProcessManager _processManager;

    public T3AutoStartService(ILogger<T3AutoStartService> log, IConfigService config, IProcessManager processManager)
    {
        _log = log;
        _config = config;
        _processManager = processManager;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Конфиг мог ещё не загрузиться основным сервисом — загружаем сами (идемпотентно).
        await _config.LoadAsync(stoppingToken);

        if (!_config.Current.T3.AutoStart)
        {
            _log.LogInformation("Автозапуск t3 выключен (T3.AutoStart в config.json)");
            return;
        }

        // Если t3 уже жив (PID из config не протух) — второй экземпляр не поднимаем.
        var pid = _config.Current.T3Process.Pid;
        if (pid > 0)
        {
            try
            {
                using var probe = Process.GetProcessById(pid);
                _log.LogInformation("t3 уже запущен (PID={Pid}) — автозапуск пропущен", pid);
                return;
            }
            catch (ArgumentException)
            {
                // Процесса с таким PID больше нет — можно запускать.
            }
        }

        // Если порт уже занят (например, осиротевший t3 после жёсткого убийства админки),
        // второй t3 всё равно умрёт с ошибкой порта — автозапуск пропускаем.
        if (IsPortBusy(_config.Current.T3.Port))
        {
            _log.LogWarning("Порт {Port} занят — автозапуск t3 пропущен (возможен осиротевший процесс)", _config.Current.T3.Port);
            return;
        }

        _log.LogInformation("Автозапуск t3 (T3.AutoStart = true)");
        var result = await _processManager.StartT3Async(stoppingToken);
        if (!string.IsNullOrEmpty(result.Error))
            _log.LogWarning("Автозапуск t3 не удался: {Error}", result.Error);
        else
            _log.LogInformation("t3 запущен при старте админки (PID={Pid})", result.Pid);
    }

    /// <summary>Занят ли TCP-порт локально (кто-то уже слушает).</summary>
    private static bool IsPortBusy(int port)
    {
        try
        {
            using var probe = new TcpClient();
            var connect = probe.ConnectAsync(IPAddress.Loopback, port);
            return connect.Wait(TimeSpan.FromMilliseconds(500)) && probe.Connected;
        }
        catch (Exception)
        {
            return false;
        }
    }
}