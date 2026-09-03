# Authentication Flow

1. **Login** – POST `/api/auth/login` with form‑encoded body `username=&password=`.
   * On success a JWT‑style session token is returned in JSON `{success:true, token}`.
   * The token is stored client‑side (e.g., localStorage) and sent on subsequent requests via the header `X-Session-Token`.

2. **Middleware** – Every request to `/api/*` except login/logout goes through an authentication guard in `Startup.Configure`:
   * Reads `X-Session-Token`.
   * Validates it against an in‑memory dictionary (`ConcurrentDictionary<string, DateTime>`).
   * Tokens expire after 30 minutes of inactivity; a new expiry is set on each valid request.

3. **Logout** – POST `/api/auth/logout`. The token is removed from memory and the client should discard it.

The service does not support token refresh or role‑based access; all authenticated users have full privileges.
