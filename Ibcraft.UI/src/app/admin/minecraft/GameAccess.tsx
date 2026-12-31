"use client";

import { useCallback, useEffect, useMemo, useState } from "react";
import api from "@/shared/api/api";
import { isAxiosError } from "axios";
import PlayerAvatar from "@components/PlayerAvatar";
import style from "./server.module.css";

type Player = {
    uuid: string; name: string; userId: string | null; whitelisted: boolean; isOperator: boolean;
    avatarIco?: string | null;
    canManage?: boolean; canBind?: boolean;
    gameRoles?: { name: string; label: string; color: string | null }[] | null;
    gameRolesUpdatedAtUnixMs?: number | null;
    isBanned: boolean; banReason: string | null; banExpiresAtUnixMs: number | null;
};
type Mirror = { state: string; lastSuccess: number | null; players: Player[] };
const endpoint = "/api/admin/minecraft";
const headers = { "X-IBCraft-Panel": "minecraft" };
const config = { headers, timeout: 30000 };

export default function GameAccess({ enabled }: { enabled: boolean }) {
    const [data, setData] = useState<Mirror>();
    const [busy, setBusy] = useState(false);
    const [error, setError] = useState("");
    const [message, setMessage] = useState("");
    const [filter, setFilter] = useState<"whitelist" | "bans" | "all">("whitelist");
    const [search, setSearch] = useState("");
    const [nickname, setNickname] = useState("");
    const [selected, setSelected] = useState<Player>();
    const [temporary, setTemporary] = useState<Player>();
    const [reason, setReason] = useState("");
    const [until, setUntil] = useState("");
    const [userId, setUserId] = useState("");
    const [verified, setVerified] = useState(false);
    const load = useCallback(async () => {
        try {
            const response = await api.get<Mirror>(endpoint + "/players", { timeout: 7000 });
            setData(response.data);
            setError("");
        } catch { setError("Не удалось получить игровой список."); }
    }, []);
    useEffect(() => {
        void load();
        const timer = window.setInterval(() => { if (!document.hidden) void load(); }, 15000);
        return () => window.clearInterval(timer);
    }, [load]);

    async function apply(action: () => Promise<unknown>, success: string) {
        if (busy) return;
        setBusy(true);
        setError("");
        setMessage("");
        try {
            await action();
            await load();
            setMessage(success);
        } catch (e) {
            await load();
            setError(isAxiosError(e) && typeof e.response?.data?.message === "string" ? e.response.data.message :
                "Сервер не подтвердил действие. Список мог измениться; обновите его.");
        } finally { setBusy(false); }
    }

    const rows = useMemo(() => (data?.players ?? []).filter(p =>
        (filter === "all" || (filter === "whitelist" ? p.whitelisted : p.isBanned)) &&
        (!search || p.name.toLowerCase().includes(search.toLowerCase()) || p.uuid.includes(search))), [data, filter, search]);
    const writable = enabled && data?.state === "online" && !busy;
    return <section className={style.list}>
        <div className={style.row}>
            <h2>Игровой доступ</h2>
            <button type="button" className={style.control} disabled={!enabled || busy}
                onClick={() => void apply(() => api.post(endpoint + "/sync", {}, config), "Списки обновлены.")}>Синхронизировать</button>
        </div>
        <p>{!enabled || data?.state === "disabled" ? "RCON отключён." : data?.state === "online" ? "Синхронизация активна." : "Связь с игровыми списками не подтверждена."}
            {data?.lastSuccess != null && <> Последнее успешное обновление: {new Date(data.lastSuccess).toLocaleString("ru-RU")}.</>}
        </p>
        <p>Whitelist и активные баны AdvancedBan. Игровые UUID без аккаунта сайта остаются зарезервированными; права по одному нику не выдаются.</p>
        {message && <p role="status">{message}</p>}
        {error && <p role="alert">{error}</p>}
        <form className={style.actions} onSubmit={e => {
            e.preventDefault();
            if (/^[A-Za-z0-9_]{3,16}$/.test(nickname)) void apply(() => api.post(endpoint + "/whitelist", { name: nickname }, config), "Whitelist обновлён.");
        }}>
            <input className={style.select} value={nickname} onChange={e => setNickname(e.target.value)}
                maxLength={16} aria-label="Игровой ник для whitelist" placeholder="Игровой ник" />
            <button className={style.save} disabled={!writable || !/^[A-Za-z0-9_]{3,16}$/.test(nickname)}>Добавить в whitelist</button>
        </form>
        <div className={style.actions}>
            <button type="button" className={style.control} aria-pressed={filter === "whitelist"} onClick={() => setFilter("whitelist")}>Whitelist ({data?.players.filter(p => p.whitelisted).length ?? "–"})</button>
            <button type="button" className={style.control} aria-pressed={filter === "bans"} onClick={() => setFilter("bans")}>Баны ({data?.players.filter(p => p.isBanned).length ?? "–"})</button>
            <button type="button" className={style.control} aria-pressed={filter === "all"} onClick={() => setFilter("all")}>Все UUID</button>
            <input type="search" className={style.select} value={search} onChange={e => setSearch(e.target.value)} aria-label="Поиск игрового UUID" placeholder="Имя или UUID" />
        </div>
        {rows.some(player => player.gameRoles == null) &&
            <p className={style.roleNotice}>Роли LuckPerms для части игроков ещё не получены.</p>}
        <div className={style.players}>
            {rows.map(player => <article key={player.uuid} className={style.player}>
                <div className={style.playerIdentity}>
                    <PlayerAvatar minecraftUsername={player.name} avatarIco={player.userId ? player.avatarIco : null} size={44} />
                    <div className={style.playerDetails}>
                    <div className={style.playerHeading}>
                        <strong>{player.name}</strong> {player.isOperator && <small>OP</small>}
                        {!!player.gameRoles?.length && <span className={style.gameRoles} aria-label="Роли Minecraft (LuckPerms)">
                            {player.gameRoles.map(role => {
                                const color = role.color && /^#[0-9a-f]{6}$/i.test(role.color) ? role.color : undefined;
                                const title = "LuckPerms: " + role.name + (player.gameRolesUpdatedAtUnixMs != null
                                    ? " · " + new Date(player.gameRolesUpdatedAtUnixMs).toLocaleString("ru-RU") : "");
                                return <span key={role.name.toLowerCase()} className={style.gameRole} title={title}>
                                    {color && <span className={style.roleColor} style={{ backgroundColor: color }} aria-hidden="true" />}
                                    {role.label}
                                </span>;
                            })}
                        </span>}
                    </div>
                    <p className={style.uuid}>{player.uuid}</p>
                    <p>{player.userId ? "Аккаунт связан" : "Резерв (без аккаунта)"} · {player.whitelisted ? "В whitelist" : "Нет в whitelist"}</p>
                    {player.isBanned && <p>Бан: {player.banReason}<br />{player.banExpiresAtUnixMs == null ? "Бессрочно" : "До " + new Date(player.banExpiresAtUnixMs).toLocaleString("ru-RU")}</p>}
                    </div>
                </div>
                <div className={style.actions}>
                    {!player.userId && player.canBind !== false && <button className={style.control} disabled={!writable} onClick={() => {
                        setSelected(player); setUserId(""); setVerified(false);
                    }}>Привязать</button>}
                    {!player.whitelisted && !player.isOperator && player.canManage !== false && <button className={style.control} disabled={!writable}
                        onClick={() => { if (window.confirm("Восстановить " + player.name + " в whitelist?")) void apply(() =>
                            api.post(endpoint + "/whitelist/" + player.uuid + "/restore", {}, config), "Доступ восстановлен."); }}>Вернуть доступ</button>}
                    {player.whitelisted && !player.isOperator && player.canManage !== false && <button className={style.control} disabled={!writable}
                        onClick={() => { if (window.confirm("Убрать " + player.name + " из whitelist?")) void apply(() =>
                            api.delete(endpoint + "/whitelist/" + player.uuid, config), "Удалено из whitelist."); }}>Убрать доступ</button>}
                    {!player.isOperator && player.canManage !== false && player.whitelisted && !player.isBanned && <button className={style.control} disabled={!writable}
                        onClick={() => { setTemporary(player); setReason(""); setUntil(""); }}>Временный бан</button>}
                    {!player.isOperator && player.canManage !== false && (player.whitelisted || player.isBanned) && <button className={style.control} disabled={!writable}
                        onClick={() => {
                            const banned = !player.isBanned;
                            if (window.confirm((banned ? "Забанить бессрочно " : "Разбанить ") + player.name + "?"))
                                void apply(() => api.post(endpoint + "/players/" + player.uuid + "/ban", { banned }, config), "Бан-лист обновлён.");
                        }}>{player.isBanned ? "Разбанить" : "Забанить"}</button>}
                </div>
            </article>)}
            {data && !rows.length && <p>Нет записей в этом списке.</p>}
        </div>
        {temporary && <form className={style.list} onSubmit={e => {
            e.preventDefault();
            const expiresAtUnixMs = Date.parse(until);
            if (!writable || !Number.isFinite(expiresAtUnixMs) || expiresAtUnixMs <= Date.now()) return;
            void apply(async () => {
                await api.post(endpoint + "/players/" + temporary.uuid + "/ban", { banned: true, reason, expiresAtUnixMs }, config);
                setTemporary(undefined);
            }, "Временный бан выдан.");
        }}>
            <h3>Временный бан: {temporary.name}</h3>
            <label>Причина<input className={style.select} value={reason} onChange={e => setReason(e.target.value)} maxLength={100} required /></label>
            <label>До (местное время)<input className={style.select} type="datetime-local" value={until} onChange={e => setUntil(e.target.value)} required /></label>
            <div className={style.actions}>
                <button className={style.save} disabled={!writable || !reason.trim() || reason.includes("'") || !Number.isFinite(Date.parse(until)) || Date.parse(until) <= Date.now()}>Выдать бан</button>
                <button type="button" className={style.control} onClick={() => setTemporary(undefined)}>Отмена</button>
            </div>
        </form>}
        {selected && <form className={style.list} onSubmit={e => {
            e.preventDefault();
            if (!verified || !writable) return;
            void apply(async () => {
                await api.post(endpoint + "/players/" + selected.uuid + "/bind", { userId, ownershipVerified: true }, config);
                setSelected(undefined);
            }, "Игровой UUID привязан.");
        }}>
            <h3>Подтверждённая привязка: {selected.name}</h3>
            <p>Убедитесь независимо, что человек действительно владеет этим игровым аккаунтом. Совпадения ника недостаточно.</p>
            <input className={style.select} value={userId} onChange={e => setUserId(e.target.value)} placeholder="ID аккаунта сайта" aria-label="ID аккаунта сайта"/>
            <label className={style.verify}><input type="checkbox" checked={verified} onChange={e => setVerified(e.target.checked)} /> Владение игровым аккаунтом проверено</label>
            <div className={style.actions}>
                <button className={style.save} disabled={!writable || !verified || !/^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i.test(userId)}>Привязать</button>
                <button type="button" className={style.control} onClick={() => setSelected(undefined)}>Отмена</button>
            </div>
        </form>}
    </section>;
}
