# Installation & Deployment

T3CodeAdmin is a .NET 8 Windows service. The following steps assume you have the .NET SDK installed.

## Build
```bash
# From project root
dotnet publish -c Release -o ./publish
```
The `publish` folder contains all binaries and dependencies.

## Register as a Windows Service
Use either the built‑in `sc.exe` or the legacy `InstallUtil`. Example with `sc`:
```powershell
# Create service pointing to the executable
$exe = "$(Get-Location)\publish\T3CodeAdmin.exe"
sc create T3CodeAdmin binPath= "$exe" start= auto
```
You may also set the working directory by adding `obj=...` if required.

## Start / Stop
```powershell
# Start service
sc start T3CodeAdmin
# Stop service
sc stop T3CodeAdmin
```
The service logs to the Windows Event Log under the source **T3CodeAdmin**.

## Uninstall
```powershell
sc delete T3CodeAdmin
```
