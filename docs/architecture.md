# Architecture Overview

T3CodeAdmin is structured as a classic *hosted service* pattern in .NET 8.

## Key Components

| Component | Responsibility |
|-----------|----------------|
| **Program.cs** | Builds the host, registers services and starts the Windows service. It also ensures `config.json` exists and generates an initial password hash if missing.
| **HostedServices/WebHostService.cs** | Implements `IHostedService`. On start it spins up a secondary `IHost` that runs an ASP.NET Core Web API on the configured port. The web host is disposed when the service stops.
| **Models/** | POCO classes representing the application configuration (`AppConfig`, `AuthConfig`, `ServerConfig`, `T3ProcessConfig`).
| **Services/** | *AuthService* – handles password hashing, session tokens and validation.
| | *ConfigService* – loads/saves `config.json`.
| | *ProcessManager* – orchestrates the external T3 process (start/stop/update).
| **wwwroot** | Static files served by the web host: CSS, JavaScript and HTML pages for login and dashboard.

## Flow of Requests

1. The Windows service starts `WebHostService` which creates an ASP.NET Core pipeline.
2. Incoming HTTP requests hit the custom middleware chain defined in `Startup.Configure`. This includes:
   * Authentication guard for protected routes.
   * Static file serving.
   * Route handlers for `/api/*` endpoints.
3. Each handler calls into the relevant service (`AuthService`, `ConfigService`, or `ProcessManager`).
4. Responses are returned as JSON (except static files which return HTML/CSS/JS).

## Configuration Persistence

- The configuration file is located at the application root: `config.json`.
- It contains three sections:
  * **auth** – username, password hash.
  * **server** – listening port.
  * **t3Process** – PID and running flag.
- On first run a default admin account (`admin`) with the password hash is generated if `PasswordHash` is empty.

## Security Considerations

- Session tokens are stored in memory per service instance. They expire after 30 minutes of inactivity.
- The API requires an `X‑Session‑Token` header for all protected routes.
- Passwords are hashed using SHA‑256; the hash is stored in plain text (no salt) which is acceptable for a local service but not recommended for public deployments.
