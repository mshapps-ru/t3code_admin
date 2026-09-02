using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using T3CodeAdmin.Models;
using T3CodeAdmin.Services;

namespace T3CodeAdmin.HostedServices;

public class WebHostService : IHostedService, IDisposable
{
    private IHost? _host;
    private readonly ILogger<WebHostService> _logger;
    private readonly IServiceProvider _serviceProvider;
    private readonly string _wwwRootPath;

    public WebHostService(
        ILogger<WebHostService> logger,
        IServiceProvider serviceProvider)
    {
        _logger = logger;
        _serviceProvider = serviceProvider;
        _wwwRootPath = Path.Combine(AppContext.BaseDirectory, "wwwroot");
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        var configService = _serviceProvider.GetRequiredService<ConfigService>();
        var config = configService.Load();
        var port = config.Server.Port;

        _logger.LogInformation("Starting HTTP server on port {Port}", port);

        _host = Host.CreateDefaultBuilder()
            .ConfigureLogging(logging =>
            {
                logging.ClearProviders();
                logging.AddConsole();
                logging.AddDebug();
            })
            .ConfigureWebHostDefaults(webBuilder =>
            {
                webBuilder.UseUrls($"http://0.0.0.0:{port}");
                webBuilder.UseStartup<Startup>();
                webBuilder.ConfigureServices(services =>
                {
                    services.AddSingleton(_serviceProvider.GetRequiredService<IAuthService>());
                    services.AddSingleton(_serviceProvider.GetRequiredService<IProcessManager>());
                    services.AddSingleton(configService);
                });
            })
            .Build();

        _host.Start();

        _logger.LogInformation("WebHost started on port {Port}", port);

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        if (_host != null)
        {
            _logger.LogInformation("Stopping web host...");
            _host.StopAsync().Wait();
            _logger.LogInformation("WebHost stopped.");
        }
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        _host?.Dispose();
    }
}

public class Startup
{
    private readonly string _wwwRootPath;

    public Startup()
    {
        _wwwRootPath = Path.Combine(AppContext.BaseDirectory, "wwwroot");
    }

    public void ConfigureServices(IServiceCollection services)
    {
        services.AddRouting();
    }

    public void Configure(IApplicationBuilder app, IServiceProvider sp)
    {
        var authService = sp.GetRequiredService<IAuthService>();
        var processManager = sp.GetRequiredService<IProcessManager>();
        var configService = sp.GetRequiredService<ConfigService>();

        // 1. Auth middleware (runs first to check session for protected routes)
        app.Use(async (context, next) =>
        {
            var path = context.Request.Path.Value?.ToLowerInvariant() ?? "";

            // Public routes - no auth needed
            var isPublic = path == "/login" ||
                           path == "/index.html" ||
                           path == "/" ||
                           path == string.Empty ||
                           path == "/api/auth/login" ||
                           path == "/api/auth/logout" ||
                           path.StartsWith("/css/") ||
                           path.StartsWith("/js/") ||
                           path.StartsWith("/.well-known/") ||
                           path.EndsWith(".css") ||
                           path.EndsWith(".js");

            if (isPublic)
            {
                await next();
                return;
            }

            // Protected routes - require auth
            var token = context.Request.Headers["X-Session-Token"].ToString();
            if (string.IsNullOrEmpty(token) || !authService.ValidateSession(token))
            {
                // For API requests, return 401
                if (path.StartsWith("/api/"))
                {
                    context.Response.StatusCode = 401;
                    await context.Response.WriteAsync("Unauthorized");
                    return;
                }
            }

            await next();
        });

        // 2. Static files from wwwroot (public - no auth needed)
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(_wwwRootPath),
            RequestPath = ""
        });

        // 3. Route: GET /
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.HasValue &&
                (context.Request.Path.Value == "/" || context.Request.Path.Value == string.Empty))
            {
                var filePath = Path.Combine(_wwwRootPath, "index.html");
                if (File.Exists(filePath))
                {
                    var content = File.ReadAllText(filePath);
                    context.Response.ContentType = "text/html; charset=utf-8";
                    await context.Response.WriteAsync(content);
                    return;
                }
                context.Response.StatusCode = 404;
                return;
            }
            await next();
        });

        // 4. Route: GET /login
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.HasValue &&
                context.Request.Path.Value!.ToLowerInvariant() == "/login")
            {
                var filePath = Path.Combine(_wwwRootPath, "login.html");
                if (File.Exists(filePath))
                {
                    var content = File.ReadAllText(filePath);
                    context.Response.ContentType = "text/html; charset=utf-8";
                    await context.Response.WriteAsync(content);
                    return;
                }
                context.Response.StatusCode = 404;
                return;
            }
            await next();
        });

        // 5. Route: POST /api/auth/login
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.Value?.ToLowerInvariant() == "/api/auth/login" &&
                context.Request.Method == "POST")
            {
                await HandleLogin(context, authService, configService);
                return;
            }
            await next();
        });

        // 6. Route: POST /api/auth/logout
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.Value?.ToLowerInvariant() == "/api/auth/logout" &&
                context.Request.Method == "POST")
            {
                var token = context.Request.Headers["X-Session-Token"].ToString();
                if (!string.IsNullOrEmpty(token))
                    authService.Logout(token);
                await WriteJson(context, new { success = true });
                return;
            }
            await next();
        });

        // 7. Route: GET /api/config
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.Value?.ToLowerInvariant() == "/api/config" &&
                context.Request.Method == "GET")
            {
                var cfg = configService.Load();
                await WriteJson(context, new
                {
                    authUsername = cfg.Auth.Username,
                    serverPort = cfg.Server.Port,
                    t3Pid = cfg.T3Process.Pid,
                    t3IsRunning = cfg.T3Process.IsRunning
                });
                return;
            }
            await next();
        });

        // 8. Route: POST /api/config
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.Value?.ToLowerInvariant() == "/api/config" &&
                context.Request.Method == "POST")
            {
                await HandleConfigUpdate(context, authService, configService);
                return;
            }
            await next();
        });

        // 9. Route: POST /api/process/start
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.Value?.ToLowerInvariant() == "/api/process/start" &&
                context.Request.Method == "POST")
            {
                try
                {
                    await processManager.StartT3Async();
                    var cfg = configService.Load();
                    cfg.T3Process.IsRunning = true;
                    configService.Save(cfg);
                    await WriteJson(context, new { success = true });
                }
                catch (Exception ex)
                {
                    context.Response.StatusCode = 500;
                    await WriteJson(context, new { success = false, error = ex.Message });
                }
                return;
            }
            await next();
        });

        // 10. Route: POST /api/process/stop
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.Value?.ToLowerInvariant() == "/api/process/stop" &&
                context.Request.Method == "POST")
            {
                try
                {
                    await processManager.StopT3Async();
                    var cfg = configService.Load();
                    cfg.T3Process.Pid = 0;
                    cfg.T3Process.IsRunning = false;
                    configService.Save(cfg);
                    await WriteJson(context, new { success = true });
                }
                catch (Exception ex)
                {
                    context.Response.StatusCode = 500;
                    await WriteJson(context, new { success = false, error = ex.Message });
                }
                return;
            }
            await next();
        });

        // 11. Route: POST /api/process/update
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.Value?.ToLowerInvariant() == "/api/process/update" &&
                context.Request.Method == "POST")
            {
                try
                {
                    var output = await processManager.UpdateT3Async();
                    await WriteJson(context, new { success = true, output });
                }
                catch (Exception ex)
                {
                    context.Response.StatusCode = 500;
                    await WriteJson(context, new { success = false, error = ex.Message });
                }
                return;
            }
            await next();
        });

        // 12. Route: GET /api/process/status
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.Value?.ToLowerInvariant() == "/api/process/status" &&
                context.Request.Method == "GET")
            {
                var cfg = configService.Load();
                await WriteJson(context, new
                {
                    isRunning = cfg.T3Process.IsRunning,
                    pid = cfg.T3Process.Pid
                });
                return;
            }
            await next();
        });
    }

    private static async Task HandleLogin(HttpContext context, IAuthService authService, ConfigService configService)
    {
        var body = await new StreamReader(context.Request.Body).ReadToEndAsync();
        var parts = body.Split('&');
        var username = "";
        var password = "";
        foreach (var part in parts)
        {
            var kv = part.Split('=');
            if (kv.Length == 2)
            {
                var key = Uri.UnescapeDataString(kv[0]);
                var val = Uri.UnescapeDataString(kv[1]);
                if (key == "username") username = val;
                if (key == "password") password = val;
            }
        }

        var cfg = configService.Load();
        var inputHash = authService.HashPassword(password);
        var isValid = authService.TryLogin(username, password, cfg, out var token);
        if (!isValid)
        {
            context.Response.StatusCode = 401;
            await WriteJson(context, new { success = false, error = $"Invalid credentials. User: {username}, InputHash: {inputHash}, StoredHash: {cfg.Auth.PasswordHash}" });
            return;
        }
        await WriteJson(context, new { success = true, token });
    }

    private static async Task HandleConfigUpdate(HttpContext context, IAuthService authService, ConfigService configService)
    {
        var body = await new StreamReader(context.Request.Body).ReadToEndAsync();
        var cfg = configService.Load();

        using var doc = System.Text.Json.JsonDocument.Parse(body);
        var root = doc.RootElement;

        if (root.TryGetProperty("authUsername", out var au) && au.ValueKind == System.Text.Json.JsonValueKind.String && au.GetString() is string uname && !string.IsNullOrEmpty(uname))
        {
            cfg.Auth.Username = uname;
        }

        if (root.TryGetProperty("newPassword", out var np) && np.ValueKind == System.Text.Json.JsonValueKind.String && np.GetString() is string pwd && !string.IsNullOrEmpty(pwd))
        {
            cfg.Auth.PasswordHash = authService.HashPassword(pwd);
        }

        if (root.TryGetProperty("serverPort", out var sp) && sp.ValueKind == System.Text.Json.JsonValueKind.Number && sp.GetInt32() is int port && port > 0 && port < 65536)
        {
            cfg.Server.Port = port;
        }

        configService.Save(cfg);

        await WriteJson(context, new { success = true });
    }

    private static async Task WriteJson(HttpContext context, object data)
    {
        var json = System.Text.Json.JsonSerializer.Serialize(data);
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsync(json);
    }
}
