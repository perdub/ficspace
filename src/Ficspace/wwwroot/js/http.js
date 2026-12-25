(function () {
    if (typeof axios === 'undefined') return;

    const api = axios.create({
        withCredentials: true,
        headers: { 'X-Requested-With': 'XMLHttpRequest' }
    });

    async function sha256Hex(text) {
        const bytes = new TextEncoder().encode(text);
        const digest = await crypto.subtle.digest('SHA-256', bytes);
        return Array.from(new Uint8Array(digest))
            .map(b => b.toString(16).padStart(2, '0'))
            .join('');
    }

    api.interceptors.request.use(async (config) => {
        const csrf = document.querySelector('meta[name="csrf-token"]')?.content;
        if (csrf) {
            config.headers = config.headers || {};
            config.headers['RequestVerificationToken'] = csrf;
        }

        const method = (config.method || 'get').toLowerCase();
        if (['post', 'put', 'patch'].includes(method) && config.data != null && !(config.data instanceof FormData)) {
            const payload = typeof config.data === 'string' ? config.data : JSON.stringify(config.data);
            config.data = payload;
            config.headers['Content-Type'] = 'application/json';
            config.headers['X-Body-Sha256'] = await sha256Hex(payload);
        }

        return config;
    });

    window.fsHttp = api;
})();
