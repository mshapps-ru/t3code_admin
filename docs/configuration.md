# Configuration File (`config.json`)

The service uses a single JSON file for all settings. It is located at the application root (next to `T3CodeAdmin.exe`).

## Structure
```json
{
  "auth": {
    "username": "admin",
    "passwordHash": "<sha256 hex>"
  },
  "server": {
    "port": 5000
  },
  "t3Process": {
    "pid": 0,
    "isRunning": false
  }
}
```
* **auth** – credentials for the web UI.
  * `username` is plain text.
  * `passwordHash` stores a SHA‑256 hash of the password. The service generates this on first run if it is empty.
* **server** – network configuration.
  * `port`: HTTP listener port (1‑65535).
* **t3Process** – state used for UI display.
  * `pid`: process ID of the running T3 instance, or `0` when stopped.
  * `isRunning`: flag derived from whether the PID corresponds to an active process.

## Modifying Settings
The API `/api/config` accepts a JSON body with any subset of fields:
```json
{
  "authUsername": "newuser",          // optional
  "newPassword": "newpass",           // optional – stored as hash
  "serverPort": 8080                   // optional
}
```
Only provided values are updated; the rest remain unchanged.
