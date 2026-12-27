using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using T3CodeAdmin.Models;

namespace T3CodeAdmin.Services;

public interface IAuthService
{
    /// <summary>SHA256-хеш пароля (hex, без префикса 0x).</summary>
    string HashPassword(string password);

    /// <summary>Сравнение хеша введённого пароля с сохранённым.</summary>
    bool VerifyHash(string password, string storedHash);

    /// <summary>Выдаёт новый сессионный токен (in-memory).</summary>
    string CreateSessionToken();

    /// <summary>Проверка существования токена сессии.</summary>
    bool IsValidToken(string token);

    /// <summary>Уничтожает сессионный токен.</summary>
    void InvalidateToken(string token);
}

public sealed class AuthService : IAuthService
{
    private readonly ILogger<AuthService> _log;
    // In-memory хранилище сессий: токен -> активен.
    private readonly ConcurrentDictionary<string, DateTime> _tokens = new();

    public AuthService(ILogger<AuthService> log) => _log = log;

    public string HashPassword(string password)
    {
        if (string.IsNullOrEmpty(password)) return "";
        using var sha = SHA256.Create();
        var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(password));
        return Convert.ToHexString(hash); // hex без разделителей и префикса 0x
    }

    public bool VerifyHash(string password, string storedHash)
    {
        // Пустой хеш => пароль не задан: разрешаем вход с пустым паролем.
        if (string.IsNullOrEmpty(storedHash)) return password == "";
        var computed = HashPassword(password);
        // Сравнение хешей нечувствительно к регистру для hex.
        return string.Equals(computed, storedHash, StringComparison.OrdinalIgnoreCase);
    }

    public string CreateSessionToken()
    {
        // Токен должен попадать в хранилище сессий, иначе IsValidToken всегда вернёт false.
        var token = NewGuidToken();
        _tokens[token] = DateTime.UtcNow.AddHours(12);
        return token;
    }

    public bool IsValidToken(string token)
    {
        if (string.IsNullOrEmpty(token)) return false;
        return _tokens.TryGetValue(token, out var expiry) && expiry > DateTime.UtcNow;
    }

    public void InvalidateToken(string token)
    {
        if (!string.IsNullOrEmpty(token)) _tokens.TryRemove(token, out _);
    }

    private static string NewGuidToken()
    {
        // 16 случайных байт -> короткое hex-токенное представление.
        var bytes = RandomNumberGenerator.GetBytes(16);
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}
