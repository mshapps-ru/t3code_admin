using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Security.Principal;
using System.Windows.Forms;
using Microsoft.Extensions.Hosting;
using Microsoft.Win32;

namespace T3CodeAdmin.Services;

/// <summary>
/// Значок в системном трее (возле часов Windows) с меню «Настройки» / «Выход».
/// Живёт на отдельном STA-потоке со своим циклом сообщений, приложение не блокирует.
/// </summary>
public static class SystemTrayManager
{
    private static Thread? _thread;
    private static IConfigService? _config;
    private static TraySettingsForm? _settingsForm;

    /// <summary>Скрытое окно-хост на STA-потоке: нужен, чтобы открывать форму из других потоков.</summary>
    private static Form? _host;
    private static bool _pendingOpen;

    /// <summary>Запускает поток трея (безопасно повторять — второй вызов игнорируется).</summary>
    public static void Start(IHostApplicationLifetime lifetime, IConfigService config)
    {
        if (_thread != null) return;
        _config = config;
        _thread = new Thread(() => Run(lifetime))
        {
            IsBackground = true,
            Name = "TrayThread",
        };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    /// <summary>
    /// Просит открыть окно настроек (можно вызывать из любого потока, например из консольного аргумента).
    /// </summary>
    public static void RequestOpenSettings()
    {
        if (_host == null || _host.IsDisposed)
        {
            _pendingOpen = true; // поток трея ещё не поднялся — откроет при старте цикла
            return;
        }
        _host.BeginInvoke(OpenSettings);
    }

    private static void Run(IHostApplicationLifetime lifetime)
    {
        try
        {
            ConsoleLog.Write("[tray] создание значка...");
            using var menu = new ContextMenuStrip();
            menu.Items.Add("Настройки", null, (_, _) => OpenSettings());
            menu.Items.Add("Открыть T3Code Admin", null, (_, _) => OpenUrlInBrowser(_config!.Current.Server.Port));
            menu.Items.Add("Открыть T3Code", null, (_, _) => OpenUrlInBrowser(_config!.Current.T3.Port));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Выход", null, (_, _) => Exit(lifetime));
            menu.Opening += (_, _) => ConsoleLog.Write("[tray] меню открыто");

            using var tray = new NotifyIcon
            {
                Icon = BuildIcon(),
                Text = "T3Code Admin",
                Visible = true,
                ContextMenuStrip = menu,
            };
            // Двойной клик — тоже открыть настройки.
            tray.DoubleClick += (_, _) => OpenSettings();
            tray.MouseClick += (_, e) =>
            {
                // Левый клик в этой версии WinForms сам меню не открывает — показываем явно.
                if (e.Button == MouseButtons.Left && !menu.Visible)
                    menu.Show(Cursor.Position);
            };

            // Скрытое окно-хост: точка входа для BeginInvoke из других потоков.
            _host = new Form
            {
                ShowInTaskbar = false,
                FormBorderStyle = FormBorderStyle.None,
                Size = Size.Empty,
                Opacity = 0,
            };
            _ = _host.Handle; // создаём дескриптор до Application.Run
            if (_pendingOpen)
            {
                _pendingOpen = false;
                _host.BeginInvoke(OpenSettings);
            }

            ConsoleLog.Write("[tray] значок создан, запускаю цикл сообщений");
            Application.Run(); // цикл сообщений потока; выходит после Application.Exit()
        }
        catch (Exception ex)
        {
            // Трей не должен ронять приложение — при сбое просто завершаемся.
            ConsoleLog.Write($"[tray] ОШИБКА: {ex}");
        }
        finally
        {
            Application.ExitThread();
        }
    }

    private static void OpenSettings()
    {
        if (_settingsForm != null && !_settingsForm.IsDisposed)
        {
            _settingsForm.Activate();
            return;
        }

        var form = new TraySettingsForm(_config!);
        form.FormClosed += (_, _) =>
        {
            _settingsForm = null;
            form.Dispose();
        };
        _settingsForm = form;
        form.Show();
    }

    /// <summary>
    /// Открывает адрес http://localhost:{порт} в дефолтном браузере.
    /// Порт читается из текущей конфигурации в момент клика (учитывает её изменения).
    /// </summary>
    private static void OpenUrlInBrowser(int port)
    {
        var url = $"http://localhost:{port}";
        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
            ConsoleLog.Write($"[tray] открытие браузера: {url}");
        }
        catch (Exception ex)
        {
            ConsoleLog.Write($"[tray] не удалось открыть браузер ({url}): {ex.Message}");
        }
    }

    private static void Exit(IHostApplicationLifetime lifetime)
    {
        // Останов хоста → ApplicationStopping → остановка t3 → Main выходит → процесс завершается.
        lifetime.StopApplication();
        Application.Exit();
    }

    /// <summary>Простая значок-иконка: тёмная плашка со светлой надписью «T3».</summary>
    private static Icon BuildIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            using var path = new GraphicsPath();
            path.AddArc(1, 1, 8, 8, 180, 90);
            path.AddArc(23, 1, 8, 8, 270, 90);
            path.AddArc(23, 23, 8, 8, 0, 90);
            path.AddArc(1, 23, 8, 8, 90, 90);
            path.CloseFigure();

            using (var bg = new SolidBrush(Color.FromArgb(255, 43, 45, 56)))
                g.FillPath(bg, path);
            using (var border = new Pen(Color.FromArgb(255, 76, 139, 245)))
                g.DrawPath(border, path);

            using var font = new Font("Segoe UI", 11, FontStyle.Bold, GraphicsUnit.Pixel);
            using var text = new SolidBrush(Color.FromArgb(255, 230, 231, 238));
            var size = g.MeasureString("T3", font);
            g.DrawString("T3", font, text, (32 - size.Width) / 2, (32 - size.Height) / 2 - 1);
        }
        return Icon.FromHandle(bmp.GetHicon());
    }
}

/// <summary>
/// Окно «Настройки»: автозапуск при входе в Windows и правила брандмауэра
/// для доступа к админке и к самому t3.
/// </summary>
internal sealed class TraySettingsForm : Form
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "T3CodeAdmin";

    private static readonly string[] RuleNames = { "T3Code Admin", "T3 Code" };

    private readonly IConfigService _config;
    private bool _loading;

    private readonly CheckBox _autoStartCheck = new()
    {
        AutoSize = true,
        Text = "Автозапуск при входе в Windows",
        Location = new Point(15, 24),
    };

    private readonly CheckBox _autoStartT3Check = new()
    {
        AutoSize = true,
        Text = "Запускать t3 при старте T3Code Admin",
        Location = new Point(15, 50),
    };

    private readonly Label _portsLabel = new() { AutoSize = true, Location = new Point(15, 26) };
    private readonly Label _hintLabel = new()
    {
        AutoSize = true,
        Location = new Point(15, 48),
        ForeColor = SystemColors.GrayText,
        Text = "Правила добавляются через netsh advfirewall — нужны права администратора.",
    };

    private readonly Label _statusLabel = new()
    {
        AutoSize = false,
        Location = new Point(15, 112),
        Size = new Size(390, 38),
        ForeColor = SystemColors.GrayText,
    };

    public TraySettingsForm(IConfigService config)
    {
        _config = config;

        Text = "Настройки T3Code Admin";
        Font = new Font("Segoe UI", 9F);
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(444, 310);

        // ---- Автозапуск ----
        var groupAuto = new GroupBox
        {
            Text = "Автозапуск",
            Location = new Point(12, 12),
            Size = new Size(420, 84),
        };
        _autoStartCheck.CheckedChanged += OnAutoStartChanged;
        _autoStartT3Check.CheckedChanged += OnAutoStartT3Changed;
        groupAuto.Controls.Add(_autoStartCheck);
        groupAuto.Controls.Add(_autoStartT3Check);

        // ---- Брандмауэр ----
        var groupFw = new GroupBox
        {
            Text = "Брандмауэр Windows",
            Location = new Point(12, 104),
            Size = new Size(420, 158),
        };

        var addBtn = new Button
        {
            Text = "Добавить правила",
            Location = new Point(15, 74),
            Size = new Size(150, 30),
        };
        addBtn.Click += (_, _) => ApplyFirewallRules(add: true);

        var delBtn = new Button
        {
            Text = "Удалить правила",
            Location = new Point(175, 74),
            Size = new Size(150, 30),
        };
        delBtn.Click += (_, _) => ApplyFirewallRules(add: false);

        groupFw.Controls.AddRange([_portsLabel, _hintLabel, addBtn, delBtn, _statusLabel]);

        var closeBtn = new Button
        {
            Text = "Закрыть",
            Location = new Point(344, 270),
            Size = new Size(88, 30),
        };
        closeBtn.Click += (_, _) => Close();
        CancelButton = closeBtn;

        Controls.AddRange([groupAuto, groupFw, closeBtn]);

        Load += (_, _) =>
        {
            RefreshAutoStartState();
            RefreshPortsLabel();
        };
    }

    // ---------- Автозапуск ----------

    private void RefreshAutoStartState()
    {
        _loading = true;
        try
        {
            _autoStartCheck.Checked = GetAutoStartValue() != null;
            _autoStartT3Check.Checked = _config.Current.T3.AutoStart;
        }
        finally
        {
            _loading = false;
        }
    }

    private void OnAutoStartT3Changed(object? sender, EventArgs e)
    {
        if (_loading) return;
        _config.Current.T3.AutoStart = _autoStartT3Check.Checked;
        // STA-поток с циклом сообщений не блокируем await-ом — сохраняем асинхронно.
        _ = SaveT3AutoStartAsync();
    }

    private async Task SaveT3AutoStartAsync()
    {
        try
        {
            await _config.SaveAsync();
            ShowStatus("Сохранено: автозапуск t3 " + (_autoStartT3Check.Checked ? "включён" : "выключён") + ".");
        }
        catch (Exception ex)
        {
            ShowStatus("Ошибка сохранения настроек: " + ex.Message);
        }
    }

    private void OnAutoStartChanged(object? sender, EventArgs e)
    {
        if (_loading) return;
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath);
            if (_autoStartCheck.Checked)
            {
                var exePath = Environment.ProcessPath;
                if (string.IsNullOrEmpty(exePath))
                {
                    ShowStatus("Не удалось определить путь к исполняемому файлу.");
                    return;
                }
                key!.SetValue(RunValueName, $"\"{exePath}\"");
                ShowStatus("Автозапуск включён: приложение будет стартовать при входе в Windows.");
            }
            else
            {
                key!.DeleteValue(RunValueName, throwOnMissingValue: false);
                ShowStatus("Автозапуск выключен.");
            }
        }
        catch (Exception ex)
        {
            ShowStatus("Ошибка записи реестра: " + ex.Message);
        }
    }

    private static string? GetAutoStartValue()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
        return key?.GetValue(RunValueName) as string;
    }

    // ---------- Фаервол ----------

    private void RefreshPortsLabel()
    {
        _portsLabel.Text =
            $"Правила для портов: T3Code Admin — {_config.Current.Server.Port}, t3 — {_config.Current.T3.Port}.";
    }

    private void ApplyFirewallRules(bool add)
    {
        if (!IsRunAsAdmin())
        {
            ShowStatus("Не хватает прав администратора: запустите T3CodeAdmin от администратора и повторите.");
            return;
        }

        RefreshPortsLabel();
        var ports = new[] { _config.Current.Server.Port, _config.Current.T3.Port };
        var results = new List<string>();

        for (var i = 0; i < RuleNames.Length; i++)
        {
            if (add)
            {
                // Idempotent: сначала снимаем старое правило с тем же именем, потом ставим новое
                // (иначе при смене порта накопятся дубликаты).
                RunNetsh($"advfirewall firewall delete rule name=\"{RuleNames[i]}\"");
                var (code, output) = RunNetsh(
                    $"advfirewall firewall add rule name=\"{RuleNames[i]}\" dir=in action=allow protocol=TCP localport={ports[i]}");
                results.Add(code == 0
                    ? $"«{RuleNames[i]}»: добавлено (порт {ports[i]})"
                    : $"«{RuleNames[i]}»: {FirstLine(output)}");
            }
            else
            {
                var (code, output) = RunNetsh($"advfirewall firewall delete rule name=\"{RuleNames[i]}\"");
                results.Add(code == 0
                    ? $"«{RuleNames[i]}»: удалено"
                    : $"«{RuleNames[i]}»: {FirstLine(output)}");
            }
        }

        ShowStatus(string.Join("  •  ", results));
    }

    private static bool IsRunAsAdmin()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Запускает netsh и возвращает (код выхода, stdout+stderr).</summary>
    private static (int Code, string Output) RunNetsh(string args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("netsh", args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            })!;
            var stdout = p.StandardOutput.ReadToEnd();
            var stderr = p.StandardError.ReadToEnd();
            p.WaitForExit();
            return (p.ExitCode, (stdout + stderr).Trim());
        }
        catch (Exception ex)
        {
            return (-1, ex.Message);
        }
    }

    private static string FirstLine(string text)
    {
        var line = text.Split('\n', '\r').FirstOrDefault(l => !string.IsNullOrWhiteSpace(l)) ?? text;
        return line.Trim();
    }

    private void ShowStatus(string message) => _statusLabel.Text = message;
}