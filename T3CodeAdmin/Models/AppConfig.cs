namespace T3CodeAdmin.Models;

/// <summary>
/// Корневой класс конфигурации приложения. Соответствует структуре config.json.
/// </summary>
public sealed class AppConfig
{
    public AuthConfig Auth { get; set; } = new();
    public ServerConfig Server { get; set; } = new();
    public T3Config T3 { get; set; } = new();
    public T3ProcessConfig T3Process { get; set; } = new();
}

/// <summary>Настройки процесса t3.</summary>
public sealed class T3Config
{
    /// <summary>Порт, на котором запускается t3. По умолчанию 65110.</summary>
    public int Port { get; set; } = 65110;

    /// <summary>
    /// Разрешать ли t3 автоматически открывать дефолтный браузер с pairing-URL при старте.
    /// По умолчанию false — браузер не открывается (передаётся флаг --no-browser).
    /// </summary>
    public bool OpenBrowser { get; set; } = false;

    /// <summary>
    /// Запускать ли t3 автоматически при старте T3Code Admin.
    /// По умолчанию false — t3 запускается вручную (кнопка «Старт» на вкладке Home).
    /// </summary>
    public bool AutoStart { get; set; } = false;
}

/// <summary>Настройки HTTP-сервера админки.</summary>
public sealed class ServerConfig
{
    /// <summary>Порт, на котором слушает Kestrel/KHTTP сервер. По умолчанию 7779.</summary>
    public int Port { get; set; } = 7779;
}

/// <summary>Состояние процесса t3 (PID / IsRunning).</summary>
public sealed class T3ProcessConfig
{
    /// <summary>PID запущенного процесса t3. 0 — не запущен.</summary>
    public int Pid { get; set; } = 0;

    /// <summary>Флаг "процесс запущен".</summary>
    public bool IsRunning { get; set; } = false;
}
