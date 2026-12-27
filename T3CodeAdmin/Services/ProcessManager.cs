using System.Diagnostics;
using Microsoft.Extensions.Logging;
using T3CodeAdmin.Models;

namespace T3CodeAdmin.Services;

public sealed class ProcessControlResult
{
    public bool Running { get; set; }
    public int Pid { get; set; }
    public string Error { get; init; } = "";
}

public interface IProcessManager
{
    Task<ProcessControlResult> StartT3Async(CancellationToken ct = default);
    Task<ProcessControlResult> StopT3Async(CancellationToken ct = default);
    Task<ProcessControlResult> RunNpmUpdateAsync(CancellationToken ct = default);
    ProcessControlResult CurrentStatus();
    IReadOnlyList<string> GetRecentLogs(int max = 500);
}

public sealed class ProcessManager : IProcessManager
{
    private readonly ILogger<ProcessManager> _log;
    private readonly IConfigService _config;
    private readonly object _lock = new();
    private Process? _t3Process;
    private List<string> _logs = new();
    private bool _outEnd = false;
    private bool _errEnd = false;

    public ProcessManager(ILogger<ProcessManager> log, IConfigService config)
    {
        _log = log;
        _config = config;
    }

    public ProcessControlResult CurrentStatus()
    {
        Process? proc;
        lock (_lock) proc = _t3Process;

        var result = new ProcessControlResult();
        if (proc != null)
        {
            try
            {
                result.Running = !proc.HasExited;
                result.Pid = proc.Id;
            }
            catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException)
            {
                // Процесс успели удалить/он уже завершён — считаем не запущенным.
            }
        }
        if (!result.Running) result.Pid = 0; // не показываем устаревший PID остановленного процесса
        return result;
    }

    /// <summary>Запуск: t3 --host 0.0.0.0 --port &lt;T3.Port из config.json&gt; --no-browser</summary>
    public async Task<ProcessControlResult> StartT3Async(CancellationToken ct = default)
    {
        if (_t3Process != null && !_t3Process.HasExited)
            return new ProcessControlResult { Running = true, Pid = _t3Process.Id };

        var cfg = _config.Current;
        var port = cfg.T3.Port;
        // OpenBrowser=false (по умолчанию) => передаём --no-browser:
        // t3 не открывает дефолтный браузер с pairing-URL.
        var noBrowserFlag = cfg.T3.OpenBrowser ? "" : " --no-browser";
        var t3Args = $"--host 0.0.0.0 --port {port}{noBrowserFlag}";
        try
        {
            var psi = CreateShellStartInfo("t3", t3Args);

            _log.LogInformation("Запуск процесса: t3 {Args}", t3Args);
            var proc = Process.Start(psi)!;

            lock (_lock)
            {
                _t3Process = proc;
                // Сбрасываем флаги конца потоков: иначе после предыдущего запуска
                // весь вывод нового процесса помечается как "конец stdout".
                _outEnd = false;
                _errEnd = false;
                proc.OutputDataReceived += OnOutput;
                proc.ErrorDataReceived += OnError;
                proc.Exited += OnExited;
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();
            }

            cfg.T3Process.Pid = proc.Id;
            cfg.T3Process.IsRunning = true;
            await _config.SaveAsync(ct);
            AddLog($"[INFO] Запущено: t3 {t3Args} (PID={proc.Id})");
            return new ProcessControlResult { Running = true, Pid = proc.Id };
        }
        catch (Exception ex)
        {
            var msg = ex.Message;
            _log.LogError(ex, "Не удалось запустить t3: {Msg}", msg);
            AddLog($"[ERROR] Не удалось запустить t3: {msg}");
            return new ProcessControlResult { Error = msg };
        }
    }

    /// <summary>Остановка по PID из config.json</summary>
    public async Task<ProcessControlResult> StopT3Async(CancellationToken ct = default)
    {
        var pid = _t3Process?.Id ?? _config.Current.T3Process.Pid;
        if (pid > 0)
        {
            try
            {
                if (OperatingSystem.IsWindows())
                {
                    // t3 запускается через обёртку cmd.exe: если убить только её,
                    // дочерний t3.exe переживёт остановку. Убиваем всё дерево процессов.
                    using var tk = Process.Start(new ProcessStartInfo("taskkill", $"/F /T /PID {pid}")
                    {
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                    })!;
                    await tk.StandardOutput.ReadToEndAsync(ct);
                    await tk.StandardError.ReadToEndAsync(ct);
                    await tk.WaitForExitAsync(ct);
                    // taskkill возвращает 128, если процесс уже не найден — это не ошибка.
                    if (tk.ExitCode != 0 && tk.ExitCode != 128)
                        _log.LogWarning("taskkill вернул код {Code} для PID={Pid}", tk.ExitCode, pid);
                }
                else
                {
                    using var target = Process.GetProcessById(pid);
                    if (!target.HasExited)
                    {
                        target.Kill();
                        await target.WaitForExitAsync(ct);
                    }
                }
            }
            catch (ArgumentException)
            {
                // Процесс с таким PID уже не существует — ничего делать не нужно.
                _log.LogWarning("Процесс PID={Pid} не найден, пропускаю остановку", pid);
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "Ошибка остановки процесса PID={Pid}", pid);
                AddLog($"[ERROR] Ошибка остановки PID={pid}: {ex.Message}");
                return new ProcessControlResult { Error = ex.Message };
            }
        }

        lock (_lock)
        {
            var proc = _t3Process;
            _t3Process = null;
            if (proc != null)
            {
                proc.OutputDataReceived -= OnOutput;
                proc.ErrorDataReceived -= OnError;
                proc.Exited -= OnExited;
                try { proc.Dispose(); } catch { /* уже освобождён в OnExited */ }
            }
        }

        var cfg = _config.Current;
        cfg.T3Process.Pid = 0;
        cfg.T3Process.IsRunning = false;
        await _config.SaveAsync(ct);
        AddLog("[INFO] t3 остановлен");
        return new ProcessControlResult { Running = false, Pid = 0 };
    }

    /// <summary>Обновление глобальной установки: npm install -g t3@latest</summary>
    public async Task<ProcessControlResult> RunNpmUpdateAsync(CancellationToken ct = default)
    {
        try
        {
            _log.LogInformation("Запуск обновления: npm install -g t3@latest");
            AddLog("[INFO] Запуск: npm install -g t3@latest");

            var psi = CreateShellStartInfo("npm", "install -g t3@latest");

            using var proc = Process.Start(psi)!;
            // Флаги конца потоков — локальные для этого процесса (не общие с t3).
            var npmOutEnd = false;
            var npmErrEnd = false;
            proc.OutputDataReceived += (s, e) =>
            {
                if (e?.Data == null)
                {
                    if (!npmOutEnd) { npmOutEnd = true; AddLog("[NPM-OUT] --- конец stdout ---"); }
                    return;
                }
                AddLog($"[NPM-OUT] {e.Data}");
            };
            proc.ErrorDataReceived += (s, e) =>
            {
                if (e?.Data == null)
                {
                    if (!npmErrEnd) { npmErrEnd = true; AddLog("[NPM-ERR] --- конец stderr ---"); }
                    return;
                }
                AddLog($"[NPM-ERR] {e.Data}");
            };
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();

            await proc.WaitForExitAsync(ct);
            return new ProcessControlResult
            {
                Running = false,
                Pid = 0,
                Error = proc.ExitCode == 0 ? "" : $"npm завершился с кодом {proc.ExitCode}",
            };
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Ошибка запуска npm update: {Msg}", ex.Message);
            AddLog($"[ERROR] Не удалось запустить npm update: {ex.Message}");
            return new ProcessControlResult { Error = ex.Message };
        }
    }

    /// <summary>
    /// На Windows npm/t3 — это .cmd-скрипты, которые нельзя запустить напрямую через
    /// CreateProcess (UseShellExecute=false). Запускаем их через cmd.exe /c, сохраняя
    /// перенаправление вывода.
    /// </summary>
    private static ProcessStartInfo CreateShellStartInfo(string fileName, string arguments)
    {
        var psi = new ProcessStartInfo
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        if (OperatingSystem.IsWindows())
        {
            psi.FileName = "cmd.exe";
            psi.Arguments = $"/d /s /c \"{fileName}\" {arguments}";
        }
        else
        {
            psi.FileName = fileName;
            psi.Arguments = arguments;
        }

        return psi;
    }

    private void OnOutput(object? sender, DataReceivedEventArgs e)
    {
        // e.Data == null — сигнал конца потока (приходит один раз).
        if (e?.Data == null)
        {
            if (!_outEnd) { _outEnd = true; AddLog("[STDOUT] --- конец stdout ---"); }
            return;
        }
        AddLog($"[STDOUT] {e.Data}");
    }

    private void OnError(object? sender, DataReceivedEventArgs e)
    {
        if (e?.Data == null)
        {
            if (!_errEnd) { _errEnd = true; AddLog("[STDERR] --- конец stderr ---"); }
            return;
        }
        AddLog($"[STDERR] {e.Data}");
    }

    private void OnExited(object? sender, EventArgs e)
    {
        var proc = _t3Process;
        int? exitCode = null;
        lock (_lock)
        {
            if (proc != null && ReferenceEquals(proc, _t3Process))
            {
                // ExitCode читаем ДО Dispose: после Dispose чтение свойства бросает исключение.
                try { exitCode = proc.ExitCode; }
                catch (Exception ex) { _log.LogDebug(ex, "Не удалось прочитать ExitCode процесса t3"); }

                proc.OutputDataReceived -= OnOutput;
                proc.ErrorDataReceived -= OnError;
                proc.Exited -= OnExited;
                proc.Dispose();
                _t3Process = null;
            }
        }
        AddLog($"[INFO] t3 завершился (код={exitCode})");

        // Держим состояние в памяти согласованным: процесс больше не запущен.
        _config.Current.T3Process.Pid = 0;
        _config.Current.T3Process.IsRunning = false;
    }

    private void AddLog(string line)
    {
        var ts = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
        lock (_lock) _logs.Add($"{ts}  {line}");
    }

    /// <summary>Последние строки лога (для вывода в UI).</summary>
    public IReadOnlyList<string> GetRecentLogs(int max = 500)
    {
        lock (_lock)
        {
            if (_logs.Count <= max) return _logs.ToArray();
            return _logs.GetRange(_logs.Count - max, max);
        }
    }
}
