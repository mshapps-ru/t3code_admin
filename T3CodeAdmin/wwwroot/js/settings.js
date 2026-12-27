// Вкладка Settings — настройки авторизации и порта.
document.addEventListener('DOMContentLoaded', async () => {
  const usernameInput = document.getElementById('usernameInput');
  const passwordInput = document.getElementById('passwordInput');
  const portInput = document.getElementById('portInput');

  // Загрузка текущих значений (если доступны).
  try {
    const res = await api.get('/api/config');
    if (res.ok && res.json) {
      const data = await res.json();
      usernameInput.value = data.username || '';
      portInput.value = data.port > 0 ? data.port : '';
    }
  } catch { /* значения оставим пустыми */ }

  async function saveAuth() {
    const username = usernameInput.value.trim();
    const password = passwordInput.value; // пусто => не менять пароль
    try {
      const res = await api.post('/api/settings/save', { username, password });
      if (res.ok && res.json) {
        alert('Настройки сохранены');
        passwordInput.value = '';
      } else {
        alert('Ошибка сохранения: ' + (await safeJson(res).catch(() => '') || res.status));
      }
    } catch (e) {
      alert('Ошибка подключения к серверу');
    }
  }

  async function savePort() {
    const port = parseInt(portInput.value, 10);
    if (!port || port < 1 || port > 65535) {
      alert('Порт должен быть от 1 до 65535');
      return;
    }
    try {
      const res = await api.post('/api/server/port', { port });
      if (res.ok && res.json) {
        const data = await res.json();
        alert(`Порт изменён на ${data.port}. Перезагрузка...`);
        // Сервер перезапускается на новом порту — переходим по новому адресу.
        window.location.href = `http://localhost:${port}/`;
      } else {
        alert('Ошибка сохранения порта: ' + (await safeJson(res).catch(() => '') || res.status));
      }
    } catch (e) {
      alert('Ошибка подключения к серверу');
    }
  }

  document.getElementById('saveAuthBtn').addEventListener('click', saveAuth);
  document.getElementById('savePortBtn').addEventListener('click', savePort);
});

// Безопасное извлечение JSON из ответа.
async function safeJson(res) {
  try { return await res.json(); } catch { return null; }
}
