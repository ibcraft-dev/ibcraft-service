import test from "node:test";
import assert from "node:assert/strict";
import { createRequire } from "node:module";
import { readFileSync } from "node:fs";
import { setTimeout as delay } from "node:timers/promises";
import { AxiosError, isCancel } from "axios";
import ts from "typescript";

// Each invocation loads the real interceptor in its own tab. Only Axios transport,
// Web Locks and the non-secret storage marker are simulated.
const source = readFileSync(new URL("./src/shared/api/api.ts", import.meta.url), "utf8");
const code = ts.transpileModule(source, { compilerOptions: {
    module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2020, esModuleInterop: true,
} }).outputText;
const load = new Function("exports", "require", "window", "navigator", code);
const require = createRequire(import.meta.url);
const renew = "/api/auth/refresh";
const me = "/api/auth/get-me";
const admin = "/api/admin/me";

function browser(adapter, withLocks = true) {
    const markers = new Map();
    let tail = Promise.resolve();
    const locks = { request: (_, run) => {
        const operation = tail.then(run);
        tail = operation.catch(() => {});
        return operation;
    } };
    const window = { localStorage: { getItem: key => markers.get(key), setItem: (k, v) => markers.set(k, v) } };
    return () => {
        const exports = {};
        load(exports, require, window, withLocks ? { locks } : {});
        exports.default.defaults.adapter = async config => {
            const result = await adapter(config);
            const status = typeof result === "number" ? result : result.status;
            const response = { status, config, data: {}, headers: result.headers ?? {} };
            if (status >= 400) throw new AxiosError("Synthetic rejection", "ERR_BAD_REQUEST", config, null, response);
            return response;
        };
        return { api: exports.default, logout: exports.endSession };
    };
}

test("Parallel 401s, late responses and two tabs share one refresh", async () => {
    let renewals = 0;
    const tab = browser(async config => {
        if (config.url === renew) {
            assert.equal(config.headers.get("X-IBCraft-Refresh"), "1");
            renewals++;
            await delay(10);
            return 200;
        }
        if (config.sessionRetried) return 200;
        if (config.url === admin) await delay(35);
        return 401;
    });
    const a = tab().api, b = tab().api;
    await Promise.all([a.get(me), a.get(admin), b.get(me), a.get("/api/auth/connections"),
        b.get("/api/questionnaire/player/status"), b.get("/api/admin/notifications")]);
    assert.equal(renewals, 1);
});

test("Without Web Locks a losing tab observes the winning rotation", async () => {
    let starts = 0;
    const tab = browser(async config => {
        if (config.url !== renew) return config.sessionRetried ? 200 : 401;
        const first = ++starts === 1;
        if (first) await delay(10);
        return first ? 200 : 401;
    }, false);
    await Promise.all([tab().api.get(me), tab().api.get(admin)]);
    assert.equal(starts, 2);
});

test("No retry for public, login, logout, OAuth, refresh or anonymous requests", async () => {
    const urls = ["/api/site/settings", "/api/auth/login", "/api/auth/logout", "/api/admin/login",
        "/api/admin/logout", "/api/auth/register", "/api/auth/google", "/api/auth/discord/callback",
        "/api/auth/connections/start", "/api/auth/telegram/callback", renew, me];
    const calls = [];
    const { api } = browser(config => {
        calls.push(config.url);
        return config.url === me ? { status: 401, headers: { "x-ibcraft-refresh": "none" } } : 401;
    })();
    for (const url of urls) await assert.rejects(api.post(url));
    assert.deepEqual(calls, urls);
});

test("A failed refresh or a second 401 never loops, and 403 never refreshes", async () => {
    for (const status of [200, 401, 403]) {
        const calls = [];
        const { api } = browser(config => {
            calls.push(config.url);
            return config.url === renew || status === 403 ? status : 401;
        })();
        await assert.rejects(api.get(me));
        assert.deepEqual(calls, status === 403 ? [me] : status === 401 ? [me, renew] : [me, renew, me]);
    }
});

test("An aborted waiter does not cancel another request or replay a mutation", async () => {
    const controller = new AbortController();
    const calls = [];
    const { api } = browser(async config => {
        calls.push(config.url);
        if (config.url === renew) {
            controller.abort();
            await delay(5);
            return 200;
        }
        return config.sessionRetried ? 200 : 401;
    })();
    const update = "/api/auth/nikname-update";
    await Promise.all([assert.rejects(api.put(update, {}, { signal: controller.signal }), isCancel), api.get(me)]);
    assert.equal(calls.filter(x => x === update).length, 1);
    assert.equal(calls.filter(x => x === renew).length, 1);
});

test("Logout waits for rotating cookies and prevents a late retry", async () => {
    let started;
    const ready = new Promise(resolve => { started = resolve; });
    const calls = [];
    const { api, logout } = browser(async config => {
        calls.push(config.url);
        if (config.url === renew) {
            started();
            await delay(15);
            return 200;
        }
        return config.url === me ? 401 : 200;
    })();
    const pending = assert.rejects(api.get(me));
    await ready;
    await logout("/api/auth/logout");
    await pending;
    assert.deepEqual(calls, [me, renew, "/api/auth/logout"]);
});
