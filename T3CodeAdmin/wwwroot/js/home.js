// Вкладка Home — управление процессом t3.
document.addEventListener('DOMContentLoaded', async () => {
  const startBtn = document.getElementById('startBtn');
  const stopBtn = document.getElementById('stopBtn');
  const updateBtn = document.getElementById('updateBtn');
  const statusText = document.getElementById('statusText');
  const pidText = document.getElementById('pidText');
  const logArea = document.getElementById('logArea');

  const buttons = [startBtn, stopBtn, updateBtn];

  async function refreshStatus() {
    try {
      const res = await api.get('/api/status');
      if (res.ok && res.json) {
        const data = await res.json();
        statusText.textContent = data.running ? 'Running' : 'Stopped';
        statusText.className = 'badge ' + (data.running ? 'running' : 'stopped');
        pidText.textContent = 'PID: ' + (data.pid > 0 ? data.pid : '—');
      }
    } catch { /* ignore */ }
  }

  async function refreshLogs() {
    try {
      const res = await api.get('/api/log');
      if (res.ok && res.json) {
        const lines = await res.json();
        logArea.textContent = Array.isArray(lines) ? lines.join('\n') : '';
      }
    } catch { /* ignore */ }
  }

  function setBusy(busy) {
    buttons.forEach(b => b.disabled = busy);
  }

  async function runAction(label, action) {
    setBusy(true);
    try {
      const res = await action();
      if (res.ok && res.json) {
        const data = await res.json();
        addLog(data.error ? `[ERROR] ${data.error}` : `[OK] ${label} выполнен`);
      } else {
        addLog(`[ERROR] ${label}: ${res.status}`);
      }
    } catch (e) {
      addLog(`[ERROR] ${label}: ${e.message}`);
    } finally {
      setBusy(false);
      await refreshStatus();
      await refreshLogs();
    }
  }

  function addLog(text) {
    const ts = new Date().toLocaleTimeString('ru-RU');
    logArea.textContent += `[${ts}] ${text}\n`;
    logArea.scrollTop = logArea.scrollHeight;
  }

  startBtn.addEventListener('click', () => runAction('Старт', () => api.post('/api/start')));
  stopBtn.addEventListener('click', () => runAction('Стоп', () => api.post('/api/stop')));
  updateBtn.addEventListener('click', () => runAction('Обновить', () => api.post('/api/update')));

  // Автообновление статуса и логов.
  refreshStatus();
  refreshLogs();
  setInterval(refreshStatus, 3000);
  setInterval(refreshLogs, 5000);
});
