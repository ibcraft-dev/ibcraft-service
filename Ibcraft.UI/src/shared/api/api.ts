import axios, { CanceledError, type InternalAxiosRequestConfig } from "axios";

const api = axios.create({
    baseURL: process.env.NEXT_PUBLIC_SERVER_URL_HTTP || "",
    withCredentials: true,
    headers: { "Content-Type": "application/json", Accept: "application/json" },
});

type SessionRequest = InternalAxiosRequestConfig & { sessionRevision?: string; sessionRetried?: boolean };
const lockName = "ibcraft-session";
let inFlight: Promise<void> | undefined;
let closing = false;
let revision = "";

// Share only a change marker. Both credentials remain HttpOnly.
function currentRevision() {
    try { return window.localStorage.getItem(lockName) ?? revision; }
    catch { return revision; }
}

function mark(kind: "renew" | "end") {
    revision = kind + "-" + Date.now() + "-" + Math.random();
    try { window.localStorage.setItem(lockName, revision); }
    catch { /* Private browsing may disable storage. */ }
}

async function exclusive<T>(work: () => Promise<T>): Promise<T> {
    if (navigator.locks) return await navigator.locks.request(lockName, work);
    return work();
}

function protectedPath(url: string) {
    const path = url.split(/[?#]/, 1)[0].replace(/\/+$/, "");
    return /^\/api\/auth\/(get-me|connections|nikname-update|update-avatar|delete-user)$/.test(path) ||
        path.startsWith("/api/questionnaire/") ||
        (path.startsWith("/api/admin/") && !/^\/api\/admin\/(login|logout|register|refresh)(\/|$)/.test(path));
}

export function renewSession(observed = currentRevision()): Promise<void> {
    if (closing) return Promise.reject(new CanceledError("Logout"));
    if (inFlight) return inFlight;
    inFlight = exclusive(async () => {
        const latest = currentRevision();
        if (closing || (latest !== observed && latest.startsWith("end-"))) throw new CanceledError("Logout");
        if (latest !== observed) return;
        try {
            await api.post("/api/auth/refresh", null, {
                headers: { "X-IBCraft-Refresh": "1" }, timeout: 10000,
            });
            mark("renew");
        } catch (error) {
            // Without Web Locks a sibling tab may be installing the winning cookies.
            // A losing refresh never clears cookies or automatically replays a token.
            if (navigator.locks || !axios.isAxiosError(error) || error.response?.status !== 401) throw error;
            for (let i = 0; i < 5; i++) {
                await new Promise(resolve => setTimeout(resolve, 100));
                const next = currentRevision();
                if (next !== observed && next.startsWith("renew-")) return;
            }
            throw error;
        }
    }).finally(() => { inFlight = undefined; });
    return inFlight;
}

// Let a pending rotation finish before logout, including one started in another tab.
export async function endSession(path: "/api/auth/logout" | "/api/admin/logout") {
    closing = true;
    try {
        await inFlight?.catch(() => undefined);
        return await exclusive(async () => {
            mark("end");
            return api.post(path);
        });
    } finally {
        closing = false;
    }
}

api.interceptors.request.use((config: SessionRequest) => {
    if (typeof window !== "undefined" && protectedPath(config.url ?? "") && !config.sessionRetried)
        config.sessionRevision = currentRevision();
    return config;
});

api.interceptors.response.use(response => response, async error => {
    const config: SessionRequest | undefined = error.config;
    if (error.response?.status !== 401 || !config || config.sessionRevision === undefined ||
        config.sessionRetried || closing || error.response.headers?.["x-ibcraft-refresh"] === "none") throw error;
    if (config.signal?.aborted) throw new CanceledError();
    config.sessionRetried = true;
    // One cancelled waiter must not cancel a refresh shared with other requests.
    try { await renewSession(config.sessionRevision); }
    catch { throw error; }
    if (config.signal?.aborted || closing) throw new CanceledError();
    return api.request(config);
});

export default api;
