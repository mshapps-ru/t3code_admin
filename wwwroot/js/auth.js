var authApi = {
    _tokenKey: 'sessionToken',

    getSessionToken: function() {
        return sessionStorage.getItem(this._tokenKey);
    },

    setSessionToken: function(token) {
        sessionStorage.setItem(this._tokenKey, token);
    },

    clearSession: function() {
        sessionStorage.removeItem(this._tokenKey);
    },

    getHeaders: function() {
        var headers = { 'Content-Type': 'application/x-www-form-urlencoded' };
        var token = this.getSessionToken();
        if (token) {
            headers['X-Session-Token'] = token;
        }
        return headers;
    },

    login: async function(username, password) {
        var body = 'username=' + encodeURIComponent(username) + '&password=' + encodeURIComponent(password);
        var response = await fetch('/api/auth/login', {
            method: 'POST',
            headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
            body: body
        });
        return await response.json();
    },

    logout: async function() {
        var token = this.getSessionToken();
        if (!token) return;
        try {
            await fetch('/api/auth/logout', {
                method: 'POST',
                headers: { 'X-Session-Token': token }
            });
        } catch (e) {
            // Ignore errors on logout
        }
        this.clearSession();
    },

    checkAuth: async function() {
        var token = this.getSessionToken();
        if (!token) {
            window.location.href = '/login';
            return false;
        }
        // Validate token by making a simple request
        try {
            var response = await fetch('/api/config', {
                method: 'GET',
                headers: { 'X-Session-Token': token }
            });
            if (response.status === 401) {
                this.clearSession();
                window.location.href = '/login';
                return false;
            }
            return true;
        } catch (e) {
            this.clearSession();
            window.location.href = '/login';
            return false;
        }
    }
};
