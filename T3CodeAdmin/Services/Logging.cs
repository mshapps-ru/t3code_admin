using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Extensions.Logging;

namespace T3CodeAdmin.Services;

/// <summary>
/// Консольный вывод с защитой: у оконного приложения (WinExe) консоли нет,
/// и запись в несуществующую консоль не должна ничего ломать.
/// </summary>
public static class ConsoleLog
{
    [DllImport("kernel32.dll")]
    private static extern IntPtr GetConsoleWindow();

    /// <summary>True, если у процесса реально есть консоль (окно).</summary>
    public static bool HasConsole => GetConsoleWindow() != IntPtr.Zero;

    /// <summary>Дополнительный приёмник строк (например, файловый лог).</summary>
    public static Action<string>? Sink;

    /// <summary>Пишет в консоль (если она есть) и в приёмник.</summary>
    public static void Write(string message)
    {
        if (HasConsole) Console.WriteLine(message);
        Sink?.Invoke(message);
    }

    /// <summary>Пишет только в консоль — для болтливого debug-вывода без спама в файл.</summary>
    public static void WriteConsoleOnly(string message)
    {
        if (HasConsole) Console.WriteLine(message);
    }
}

/// <summary>
/// Минимальный файловый лог рядом с exe: у приложения нет консольного окна,
/// поэтому диагностика остаётся здесь. Ротация — при 1 МБ в .old.
/// </summary>
public static class FileLog
{
    private const long MaxBytes = 1_000_000;
    private static readonly object Lock = new();
    private static string? _path;

    public static void Init()
    {
        _path = Path.Combine(AppContext.BaseDirectory, "T3CodeAdmin.log");
    }

    public static void Write(string message)
    {
        var path = _path;
        if (path == null) return;
        try
        {
            lock (Lock)
            {
                var info = new FileInfo(path);
                if (info.Exists && info.Length > MaxBytes)
                {
                    try { File.Delete(path + ".old"); } catch { /* ignore */ }
                    try { File.Move(path, path + ".old"); } catch { /* ignore */ }
                }

                File.AppendAllText(
                    path,
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {message}{Environment.NewLine}",
                    Encoding.UTF8);
            }
        }
        catch
        {
            // Логирование не должно ронять приложение.
        }
    }
}

/// <summary>ILogger-провайдер, пишущий в FileLog (уровни Information и выше).</summary>
public sealed class FileLoggerProvider : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new FileLogger(categoryName);

    public void Dispose() { }
}

public sealed class FileLogger : ILogger
{
    private readonly string _category;

    public FileLogger(string category) => _category = category;

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (!IsEnabled(logLevel)) return;

        var message = formatter(state, exception);
        if (exception != null) message += $" | {exception.GetType().Name}: {exception.Message}";
        FileLog.Write($"[{logLevel}] {_category}: {message}");
    }
}