namespace T3CodeAdmin.Models;

/// <summary>Настройки авторизации (логин / хеш пароля).</summary>
public sealed class AuthConfig
{
    /// <summary>Имя пользователя администратора.</summary>
    public string Username { get; set; } = "admin";

    /// <summary>SHA256-хеш пароля (hex, без префикса 0x).</summary>
    public string PasswordHash { get; set; } = "";
}
