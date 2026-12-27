var settingsApi = {
    getConfig: async function() {
        var response = await fetch('/api/config', {
            headers: { 'X-Session-Token': authApi.getSessionToken() }
        });
        return await response.json();
    },

    saveAuthSettings: async function(username, newPassword) {
        var body = {
            authUsername: username
        };
        if (newPassword && newPassword.length > 0) {
            body.newPassword = newPassword;
        }
        var response = await fetch('/api/config', {
            method: 'POST',
            headers: {
                'Content-Type': 'application/json',
                'X-Session-Token': authApi.getSessionToken()
            },
            body: JSON.stringify(body)
        });
        return await response.json();
    },

    savePort: async function(port) {
        var body = {
            serverPort: parseInt(port)
        };
        var response = await fetch('/api/config', {
            method: 'POST',
            headers: {
                'Content-Type': 'application/json',
                'X-Session-Token': authApi.getSessionToken()
            },
            body: JSON.stringify(body)
        });
        return await response.json();
    }
};

var settingsApp = {
    init: function() {
        this.loadSettings();
        this.bindEvents();
    },

    loadSettings: async function() {
        try {
            var config = await settingsApi.getConfig();
            document.getElementById('usernameInput').value = config.authUsername || '';
            document.getElementById('portInput').value = config.serverPort || 7779;
        } catch (e) {
            // Ignore errors
        }
    },

    bindEvents: function() {
        var self = this;

        document.getElementById('saveAuthBtn').addEventListener('click', async function() {
            var username = document.getElementById('usernameInput').value.trim();
            var password = document.getElementById('passwordInput').value;

            if (!username) {
                alert('Username cannot be empty');
                return;
            }

            try {
                var result = await settingsApi.saveAuthSettings(username, password);
                if (result.success) {
                    alert('Auth settings saved successfully');
                    document.getElementById('passwordInput').value = '';
                } else {
                    alert('Failed to save: ' + (result.error || 'Unknown error'));
                }
            } catch (e) {
                alert('Error: ' + e.message);
            }
        });

        document.getElementById('savePortBtn').addEventListener('click', async function() {
            var port = document.getElementById('portInput').value;
            var portNum = parseInt(port);

            if (isNaN(portNum) || portNum < 1 || portNum > 65535) {
                alert('Port must be a number between 1 and 65535');
                return;
            }

            try {
                var result = await settingsApi.savePort(portNum);
                if (result.success) {
                    alert('Port saved. Application must be restarted for the change to take effect.');
                } else {
                    alert('Failed to save: ' + (result.error || 'Unknown error'));
                }
            } catch (e) {
                alert('Error: ' + e.message);
            }
        });
    }
};
