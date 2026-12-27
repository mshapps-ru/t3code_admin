using T3CodeAdmin.Models;

namespace T3CodeAdmin.Services;

public interface IAuthService
{
    string HashPassword(string password);
    bool VerifyPassword(string password, string hash);
    string GenerateSessionToken();
    bool ValidateSession(string token);
    void InvalidateSession(string token);
    bool TryLogin(string username, string password, AppConfig config, out string? sessionToken);
    void Logout(string sessionToken);
}
