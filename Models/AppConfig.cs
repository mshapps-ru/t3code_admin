namespace T3CodeAdmin.Models;

public class AppConfig
{
    public AuthConfig Auth { get; set; } = new();
    public ServerConfig Server { get; set; } = new();
    public T3ProcessConfig T3Process { get; set; } = new();
}
