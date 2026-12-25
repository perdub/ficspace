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

    async function currentHourParamName() {
        const now = new Date();
        const pad = (n) => String(n).padStart(2, '0');
        const hourKey = `fs-bh|${now.getUTCFullYear()}-${pad(now.getUTCMonth() + 1)}-${pad(now.getUTCDate())}T${pad(now.getUTCHours())}`;
        return (await sha256Hex(hourKey)).slice(0, 8);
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

            const paramName = await currentHourParamName();
            const bodyHash = await sha256Hex(payload);
            config.params = Object.assign({}, config.params, { [paramName]: bodyHash });
        }

        return config;
    });

    window.fsHttp = api;
})();
