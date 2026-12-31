"use client";

import { useCallback, useEffect, useRef, useState } from "react";
import { StatusLine, type Snapshot } from "@components/ServerStatus";
import api from "@/shared/api/api";
import style from "./server.module.css";
import GameAccess from "./GameAccess";

type Panel = {
    server: Snapshot & { version: string | null; latencyMs: number | null };
    targets: string[];
    target: string | null;
    configured: boolean;
    enabled: boolean;
    canConfigure: boolean;
};

const endpoint = "/api/admin/minecraft";
const headers = { "X-IBCraft-Panel": "minecraft" };
const messages: Record<string, string> = {
    authorized: "Проверка пройдена. Сервер принял пароль.",
    rejected: "Сервер отклонил пароль.",
    wait: "Повторная проверка доступна через 30 секунд.",
    offline: "Сервер не ответил.",
    error: "Ответ не распознан.",
    disabled: "Проверьте настройки подключения на бэкенде.",
};

export default function MinecraftPage() {
    const [data, setData] = useState<Panel>();
    const [busy, setBusy] = useState(false);
    const [message, setMessage] = useState("");
    const [failure, setFailure] = useState("");
    const [choice, setChoice] = useState<string>();
    const request = useRef(0);

    const load = useCallback(async () => {
        const id = ++request.current;
        try {
            const response = await api.get<Panel>(endpoint, { timeout: 7000 });
            if (id !== request.current) return;
            setData(response.data);
            setFailure("");
        } catch {
            if (id === request.current) {
                setFailure("Не удалось получить данные сервера.");
                setData(undefined);
            }
        }
    }, []);

    useEffect(() => {
        void load();
        const timer = window.setInterval(() => { if (!document.hidden) void load(); }, 120000);
        return () => window.clearInterval(timer);
    }, [load]);

    async function submit(test: boolean) {
        if (!data?.canConfigure || busy) return;
        setBusy(true);
        setMessage("");
        try {
            if (test) {
                const response = await api.post(endpoint + "/test", {}, { headers, timeout: 7000 });
                setMessage(messages[response.data.result] ?? messages.error);
            } else {
                await api.put(endpoint, { enabled: !!choice, target: choice || null }, { headers, timeout: 7000 });
                setChoice(undefined);
                setMessage("Настройки сохранены.");
                await load();
            }
        } catch {
            setMessage("Не удалось выполнить действие. Проверьте настройки и права доступа.");
        } finally {
            setBusy(false);
        }
    }

    const server = data?.server;
    const saved = data?.enabled ? data.target ?? "missing" : "";
    const selected = choice ?? saved;
    return (
        <section className={style.page}>
            <h1>Minecraft-сервер</h1>
            {failure && <p role="alert">{failure} <button className={style.control} onClick={load}>Повторить</button></p>}
            <div className={style.list}>
                <div className={style.row}><h2>mc.ibcraft.ru</h2><StatusLine value={server} /></div>
                <dl>
                    <div><dt>Версия сервера</dt><dd>{server?.version || "—"}</dd></div>
                    <div><dt>Время ответа</dt><dd>{server?.latencyMs != null ? server.latencyMs + " мс" : "—"}</dd></div>
                    <div><dt>Проверено</dt><dd>{server ? new Date(server.checkedAt).toLocaleString("ru-RU") : "—"}</dd></div>
                </dl>
                <p>Статус проверяет бэкенд сайта. У игроков из другой сети доступность и задержка могут отличаться.</p>
            </div>
            {data?.canConfigure && <div className={style.list}>
                <div className={style.row}>
                    <h2>RCON</h2>
                    <span>{!data ? "—" : data.enabled ? "Включён" : "Выключен"}</span>
                </div>
                <p>{data && (data.configured ? "Пароль настроен на сервере. " : "Пароль не настроен. ")}
                    Проверка выполняет вход; синхронизация использует только ограниченные команды игрового доступа.</p>
                {data && !data.targets.length && <p>Чтобы активировать RCON, укажите частный адрес и порт в окружении бэкенда.</p>}
                <label>Режим подключения
                    <select className={style.select} disabled={busy || !data} value={selected} onChange={e => { setChoice(e.target.value); setMessage(""); }}>
                        <option value="">Выключен</option>
                        {saved === "missing" && <option disabled value="missing">Адрес больше не разрешён</option>}
                        {data?.targets.map(target => (
                            <option key={target} value={target} disabled={!data.configured}>Включён · {target}</option>
                        ))}
                    </select>
                </label>
                <div className={style.actions}>
                    <button className={style.save} onClick={() => submit(false)}
                        disabled={busy || !data || selected === saved || (!!selected && !data.configured)}>Сохранить</button>
                    <button className={style.control} onClick={() => submit(true)}
                        disabled={busy || !data?.configured || !data.target || !data.enabled || selected !== saved}>Проверить подключение</button>
                </div>
                {message && <p role="status">{message}</p>}
            </div>}
            <GameAccess enabled={data?.enabled === true} />
        </section>
    );
}
