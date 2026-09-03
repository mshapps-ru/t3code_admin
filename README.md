# T3CodeAdmin

T3CodeAdmin is a lightweight Windows service written in .NET 8 that provides an HTTP API and a small web UI for controlling the **T3** process (a custom code‑generation tool). The application runs as a background service, exposes REST endpoints for configuration and process management, and serves static assets from `wwwroot`.

## Table of Contents
- [Features](#features)
- [Architecture Overview](docs/architecture.md)
- [Installation & Deployment](docs/install.md)
- [Configuration](docs/configuration.md)
- [API Reference](docs/api.md)
- [Authentication Flow](docs/authentication.md)
- [Running the Service](#running-the-service)
- [License](#license)

## Features
- **Windows Service** – runs continuously in the background.
- **HTTP API** – CRUD configuration, start/stop/update T3 process.
- **Session based authentication** – token stored in HTTP headers.
- **Static web UI** – login page and dashboard located under `wwwroot`.
- **Configuration persistence** – JSON config file (`config.json`) is loaded on startup and auto‑created if missing.

## Running the Service
1. Build the project:
   ```bash
   dotnet publish -c Release -o ./publish
   ```
2. Install the published folder as a Windows service using `sc.exe` or the built‑in `InstallUtil`. The service name is *T3CodeAdmin*.
3. Start the service:
   ```powershell
   sc start T3CodeAdmin
   ```
4. Access the web UI at `http://localhost:{port}` where `{port}` comes from `config.json` (default 5000).

## License
MIT – see LICENSE file.
