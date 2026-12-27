using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using T3CodeAdmin.Models;

namespace T3CodeAdmin.Services;

public class AuthService : IAuthService
{
    private readonly ConcurrentDictionary<string, DateTime> _sessions = new();
    private const int SessionTimeoutMinutes = 30;

    public string HashPassword(string password)
    {
        using var sha256 = SHA256.Create();
        var hashBytes = sha256.ComputeHash(Encoding.UTF8.GetBytes(password));
        return BitConverter.ToString(hashBytes).ToLowerInvariant().Replace("-", "");
    }

    public bool VerifyPassword(string password, string hash)
    {
        return HashPassword(password) == hash;
    }

    public string GenerateSessionToken()
    {
        return Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    }

    public bool ValidateSession(string token)
    {
        if (_sessions.TryGetValue(token, out var expiresAt) && DateTime.UtcNow < expiresAt)
        {
            _sessions[token] = DateTime.UtcNow.AddMinutes(SessionTimeoutMinutes);
            return true;
        }
        _sessions.TryRemove(token, out _);
        return false;
    }

    public void InvalidateSession(string token)
    {
        _sessions.TryRemove(token, out _);
    }

    public bool TryLogin(string username, string password, AppConfig config, out string? sessionToken)
    {
        sessionToken = null;
        if (username != config.Auth.Username)
            return false;
        if (!VerifyPassword(password, config.Auth.PasswordHash))
            return false;

        sessionToken = GenerateSessionToken();
        _sessions[sessionToken] = DateTime.UtcNow.AddMinutes(SessionTimeoutMinutes);
        return true;
    }

    public void Logout(string sessionToken)
    {
        InvalidateSession(sessionToken);
    }
}
