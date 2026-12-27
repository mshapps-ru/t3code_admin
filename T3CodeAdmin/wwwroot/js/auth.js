// Единый API-клиент (все запросы с cookie для авторизации).
const api = {
  async request(method, path, body) {
    const opts = { method, credentials: 'include' };
    if (body !== undefined) {
      opts.headers = { 'Content-Type': 'application/json' };
      opts.body = JSON.stringify(body);
    }
    const res = await fetch(path, opts);
    let data = null;
    try { data = await res.json(); } catch { /* без тела */ }
    return { ok: res.ok, status: res.status, json: () => Promise.resolve(data), raw: res };
  },
  get(path) { return this.request('GET', path); },
  post(path, body) { return this.request('POST', path, body); },
};

// Кнопка Exit — выход из админки.
document.addEventListener('DOMContentLoaded', () => {
  const exitBtn = document.getElementById('exitBtn');
  if (exitBtn) {
    exitBtn.addEventListener('click', async () => {
      try { await api.post('/logout'); } catch { /* игнорируем */ }
      window.location.href = '/'; // без токена редиректит на /login
    });
  }
});
