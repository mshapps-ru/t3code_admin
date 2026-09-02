var homeApi = {
    getStatus: async function() {
        var response = await fetch('/api/process/status', {
            headers: { 'X-Session-Token': authApi.getSessionToken() }
        });
        return await response.json();
    },

    start: async function() {
        var response = await fetch('/api/process/start', {
            method: 'POST',
            headers: { 'X-Session-Token': authApi.getSessionToken() }
        });
        return await response.json();
    },

    stop: async function() {
        var response = await fetch('/api/process/stop', {
            method: 'POST',
            headers: { 'X-Session-Token': authApi.getSessionToken() }
        });
        return await response.json();
    },

    update: async function() {
        var response = await fetch('/api/process/update', {
            method: 'POST',
            headers: { 'X-Session-Token': authApi.getSessionToken() }
        });
        return await response.json();
    }
};

var homeApp = {
    logArea: null,
    statusText: null,
    pidText: null,
    startBtn: null,
    stopBtn: null,
    updateBtn: null,
    pollInterval: null,

    init: function() {
        this.logArea = document.getElementById('logArea');
        this.statusText = document.getElementById('statusText');
        this.pidText = document.getElementById('pidText');
        this.startBtn = document.getElementById('startBtn');
        this.stopBtn = document.getElementById('stopBtn');
        this.updateBtn = document.getElementById('updateBtn');

        this.bindEvents();
        this.updateStatus();
        this.startPolling();

        // Exit button
        document.getElementById('exitBtn').addEventListener('click', async function() {
            try {
                await authApi.logout();
            } catch (e) {
                // Ignore logout errors
            }
            window.location.href = '/login';
        });
    },

    bindEvents: function() {
        var self = this;
        this.startBtn.addEventListener('click', async function() {
            self.startBtn.disabled = true;
            self.stopBtn.disabled = true;
            self.updateBtn.disabled = true;
            self.addLog('Starting t3 process...', 'info');
            try {
                var result = await homeApi.start();
                if (result.success) {
                    self.addLog('t3 process started successfully', 'out');
                    self.updateStatus();
                } else {
                    self.addLog('Failed to start: ' + (result.error || 'Unknown error'), 'err');
                }
            } catch (e) {
                self.addLog('Error: ' + e.message, 'err');
            }
            self.startBtn.disabled = false;
            self.stopBtn.disabled = false;
            self.updateBtn.disabled = false;
        });

        this.stopBtn.addEventListener('click', async function() {
            self.startBtn.disabled = true;
            self.stopBtn.disabled = true;
            self.updateBtn.disabled = true;
            self.addLog('Stopping t3 process...', 'info');
            try {
                var result = await homeApi.stop();
                if (result.success) {
                    self.addLog('t3 process stopped successfully', 'out');
                    self.updateStatus();
                } else {
                    self.addLog('Failed to stop: ' + (result.error || 'Unknown error'), 'err');
                }
            } catch (e) {
                self.addLog('Error: ' + e.message, 'err');
            }
            self.startBtn.disabled = false;
            self.stopBtn.disabled = false;
            self.updateBtn.disabled = false;
        });

        this.updateBtn.addEventListener('click', async function() {
            self.startBtn.disabled = true;
            self.stopBtn.disabled = true;
            self.updateBtn.disabled = true;
            self.updateBtn.textContent = 'Updating...';
            self.addLog('Updating t3 (npm install -g t3@latest)...', 'info');
            try {
                var result = await homeApi.update();
                if (result.success) {
                    self.addLog('Update completed', 'out');
                    if (result.output) {
                        self.addLog(result.output.substring(0, 500), 'out');
                    }
                } else {
                    self.addLog('Update failed: ' + (result.error || 'Unknown error'), 'err');
                }
            } catch (e) {
                self.addLog('Error: ' + e.message, 'err');
            }
            self.updateBtn.textContent = 'Update';
            self.startBtn.disabled = false;
            self.stopBtn.disabled = false;
            self.updateBtn.disabled = false;
        });
    },

    updateStatus: async function() {
        try {
            var status = await homeApi.getStatus();
            if (status.isRunning) {
                this.statusText.textContent = 'Status: Running';
                this.statusText.className = 'status-running';
                this.pidText.textContent = 'PID: ' + status.pid;
                this.startBtn.disabled = true;
                this.stopBtn.disabled = false;
            } else {
                this.statusText.textContent = 'Status: Stopped';
                this.statusText.className = 'status-stopped';
                this.pidText.textContent = 'PID: --';
                this.startBtn.disabled = false;
                this.stopBtn.disabled = true;
            }
        } catch (e) {
            // Ignore errors during status poll
        }
    },

    startPolling: function() {
        var self = this;
        this.pollInterval = setInterval(function() {
            self.updateStatus();
        }, 3000);
    },

    addLog: function(message, type) {
        var now = new Date();
        var timestamp = now.toLocaleTimeString() + '.' + now.getMilliseconds();
        var entry = document.createElement('div');
        entry.className = 'log-entry';

        var cls = type === 'err' ? 'err' : (type === 'info' ? 'info' : 'out');
        entry.innerHTML = '<span class="timestamp">[' + timestamp + ']</span> <span class="' + cls + '">' + this.escapeHtml(message) + '</span>';

        this.logArea.appendChild(entry);
        this.logArea.scrollTop = this.logArea.scrollHeight;
    },

    escapeHtml: function(text) {
        var div = document.createElement('div');
        div.appendChild(document.createTextNode(text));
        return div.innerHTML;
    }
};
