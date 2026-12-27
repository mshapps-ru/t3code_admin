# REST API

All endpoints are relative to the configured host URL (`http://localhost:{port}`). The service expects JSON bodies for POST/PUT and returns JSON responses.

| Method | Path | Description | Auth |
|--------|------|-------------|-------|
| **GET** | `/api/config` | Retrieve current configuration (auth username, server port, PID & running flag). | **Yes** |
| **POST** | `/api/config` | Update configuration. Body may contain `authUsername`, `newPassword`, and/or `serverPort`. | **Yes** |
| **POST** | `/api/auth/login` | Authenticate user. Body is form‑urlencoded with `username` & `password`. Returns JSON `{success:true, token}` on success.| No (public) |
| **POST** | `/api/auth/logout` | Invalidate session token. | **Yes** |
| **POST** | `/api/process/start` | Start T3 process. | **Yes** |
| **POST** | `/api/process/stop` | Stop T3 process. | **Yes** |
| **POST** | `/api/process/update` | Run an update command against the running T3 instance and return its stdout. | **Yes** |
| **GET** | `/api/process/status` | Return `{isRunning, pid}` of T3. | **Yes** |

### Authentication Header
For protected routes you must include: `X-Session-Token: <token>`.

### Error Responses
On failure the service returns a JSON payload `{success:false, error:"message"}` with appropriate HTTP status codes (400‑500). For unauthorized access, 401 is returned.
