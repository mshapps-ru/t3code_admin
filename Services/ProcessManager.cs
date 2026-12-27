using System.Diagnostics;
using System.Text;

namespace T3CodeAdmin.Services;

public class ProcessManager : IProcessManager
{
    private Process? _t3Process;
    private readonly object _lock = new();

    public event EventHandler<string>? OutputReceived;
    public event EventHandler<string>? ErrorReceived;

    public bool IsT3Running()
    {
        lock (_lock)
        {
            if (_t3Process == null || _t3Process.HasExited)
                return false;
            try { _t3Process.Refresh(); }
            catch { return false; }
            return true;
        }
    }

    public async Task StartT3Async()
    {
        lock (_lock)
        {
            if (_t3Process != null && !_t3Process.HasExited)
                return;
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = "C:\\Users\\dimm-\\AppData\\Local\\pi-node\\current\\t3.cmd",
            Arguments = "--host 0.0.0.0 --port 65111",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        var process = new Process { StartInfo = startInfo };

        process.OutputDataReceived += (s, e) =>
        {
            if (!string.IsNullOrEmpty(e.Data))
                OutputReceived?.Invoke(this, $"[t3 OUT] {e.Data}");
        };

        process.ErrorDataReceived += (s, e) =>
        {
            if (!string.IsNullOrEmpty(e.Data))
                ErrorReceived?.Invoke(this, $"[t3 ERR] {e.Data}");
        };

        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        lock (_lock)
        {
            _t3Process = process;
        }

        await Task.CompletedTask;
    }

    public async Task StopT3Async()
    {
        Process? processToKill;
        lock (_lock)
        {
            processToKill = _t3Process;
            _t3Process = null;
        }

        if (processToKill != null && !processToKill.HasExited)
        {
            try
            {
                processToKill.Kill(true);
                processToKill.WaitForExit();
            }
            catch
            {
                // Process may have already exited
            }
        }

        await Task.CompletedTask;
    }

    public async Task<string> UpdateT3Async()
    {
        var output = new StringBuilder();
        var error = new StringBuilder();

        var startInfo = new ProcessStartInfo
        {
            FileName = "C:\\Users\\dimm-\\AppData\\Local\\pi-node\\current\\npm.cmd",
            Arguments = "install -g t3@latest",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var process = new Process { StartInfo = startInfo };
        process.OutputDataReceived += (s, e) =>
        {
            if (!string.IsNullOrEmpty(e.Data))
                output.AppendLine(e.Data);
        };
        process.ErrorDataReceived += (s, e) =>
        {
            if (!string.IsNullOrEmpty(e.Data))
                error.AppendLine(e.Data);
        };

        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        await process.WaitForExitAsync();

        var result = output.ToString();
        if (!string.IsNullOrEmpty(error.ToString()))
            result += "\n[stderr]\n" + error.ToString();

        return result;
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_t3Process != null && !_t3Process.HasExited)
            {
                try { _t3Process.Kill(true); }
                catch { }
            }
            _t3Process = null;
        }
    }
}
