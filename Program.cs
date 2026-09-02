using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using T3CodeAdmin.HostedServices;
using T3CodeAdmin.Services;

var builder = Host.CreateDefaultBuilder(args);

// Windows Service support
builder.UseWindowsService();

// Register services and configure logging
builder.ConfigureServices((hostContext, services) =>
{
    services.AddSingleton<ConfigService>();
    services.AddSingleton<IAuthService, AuthService>();
    services.AddSingleton<IProcessManager, ProcessManager>();
    services.AddHostedService<WebHostService>();
});

builder.ConfigureLogging(logging =>
{
    logging.ClearProviders();
    logging.AddConsole();
    logging.AddDebug();
});

var app = builder.Build();

// Ensure config.json exists on startup
var configService = app.Services.GetRequiredService<ConfigService>();
var config = configService.Load();

// Generate default password hash if empty
if (string.IsNullOrEmpty(config.Auth.PasswordHash))
{
    var authService = app.Services.GetRequiredService<IAuthService>();
    config.Auth.PasswordHash = authService.HashPassword("admin");
    configService.Save(config);
}

await app.RunAsync();
