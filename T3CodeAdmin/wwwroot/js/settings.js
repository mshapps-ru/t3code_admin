// Вкладка Settings — редактор config.json, настройки авторизации и порта.
document.addEventListener('DOMContentLoaded', async () => {
  const usernameInput = document.getElementById('usernameInput');
  const currentPasswordInput = document.getElementById('currentPasswordInput');
  const passwordInput = document.getElementById('passwordInput');
  const confirmPasswordInput = document.getElementById('confirmPasswordInput');
  const portInput = document.getElementById('portInput');
  const configEditor = document.getElementById('configEditor');

  // ---- Редактор config.json ----

  async function loadConfigFile() {
    try {
      const res = await api.get('/api/config/file');
      if (res.ok && res.json) {
        const data = await res.json();
        configEditor.value = data.content ?? '';
      } else {
        alert('Не удалось загрузить config.json: ' + res.status);
      }
    } catch {
      alert('Ошибка подключения к серверу');
    }
  }

  async function saveConfigFile() {
    const content = configEditor.value;
    if (!content.trim()) {
      alert('Файл конфигурации не может быть пустым');
      return;
    }
    try {
      const res = await api.post('/api/config/file', { content });
      const data = await safeJson(res);
      if (res.ok && data && data.ok) {
        // Синхронизируем устаревшие формы на этой же вкладке.
        if (typeof data.username === 'string') usernameInput.value = data.username;
        if (data.port > 0) portInput.value = data.port;
        if (data.restarted) {
          alert(`config.json сохранён. Сервер перезапущен на порту ${data.port}. Перехожу...`);
          window.location.href = `http://localhost:${data.port}/`;
        } else {
          alert('config.json сохранён');
        }
      } else {
        alert('Ошибка сохранения config.json: ' + ((data && data.error) || res.status));
      }
    } catch {
      alert('Ошибка подключения к серверу');
    }
  }

  document.getElementById('saveConfigBtn').addEventListener('click', saveConfigFile);
  document.getElementById('reloadConfigBtn').addEventListener('click', loadConfigFile);
  loadConfigFile();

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
    const currentPassword = currentPasswordInput.value;
    const newPassword = passwordInput.value; // пусто => пароль не меняем
    const confirmPassword = confirmPasswordInput.value;

    // Валидация перед отправкой.
    if (newPassword || confirmPassword) {
      if (!newPassword) {
        alert('Введите новый пароль');
        return;
      }
      if (newPassword !== confirmPassword) {
        alert('Новый пароль и повтор не совпадают');
        return;
      }
    }

    try {
      const res = await api.post('/api/settings/save', { username, currentPassword, newPassword });
      const data = await safeJson(res);
      if (res.ok && data && data.ok) {
        alert('Настройки сохранены');
        currentPasswordInput.value = '';
        passwordInput.value = '';
        confirmPasswordInput.value = '';
        // Файл config.json изменился — обновим редактор.
        loadConfigFile();
      } else {
        alert('Ошибка сохранения: ' + ((data && data.error) || res.status));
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
