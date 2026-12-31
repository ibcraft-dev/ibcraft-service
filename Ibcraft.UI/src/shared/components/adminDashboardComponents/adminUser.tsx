"use client";

import { Ban, MoreVertical, Pencil, Search, Trash2 } from "lucide-react";
import { useEffect, useMemo, useRef, useState } from "react";
import { AdminManagedUser, deleteAdminUser, fetchAdminUsers, toggleAdminUserBan } from "@hooks/hookAdmin";
import PlayerAvatar from "../PlayerAvatar";
import Pagination from "./Pagination";
import { adminDate } from "./adminDate";
import AdminSideBarUser from "./adminSideBarUser";
import style from "./adminNav.module.css";

export default function AdminUsers() {
    const [users, setUsers] = useState<AdminManagedUser[]>([]);
    const [selectedUser, setSelectedUser] = useState<AdminManagedUser | null>(null);
    const [openMenuId, setOpenMenuId] = useState<string | null>(null);
    const [search, setSearch] = useState("");
    const [roleFilter, setRoleFilter] = useState("");
    const [page, setPage] = useState(1);
    const [pageSize, setPageSize] = useState(10);
    const [isLoading, setIsLoading] = useState(true);
    const [message, setMessage] = useState("");
    const [retry, setRetry] = useState(0);
    const [failed, setFailed] = useState(false);
    const menuRef = useRef<HTMLDivElement>(null);

    useEffect(() => {
        const handleClickOutside = (event: MouseEvent) => {
            if (menuRef.current && !menuRef.current.contains(event.target as Node)) {
                setOpenMenuId(null);
            }
        };

        document.addEventListener("click", handleClickOutside);
        return () => document.removeEventListener("click", handleClickOutside);
    }, []);

    useEffect(() => {
        setPage(1);
    }, [search, roleFilter, pageSize]);

    useEffect(() => {
        let active = true;
        setIsLoading(true);
        setOpenMenuId(null);
        const timer = window.setTimeout(
            async () => {
                const response = await fetchAdminUsers(search.trim(), roleFilter);
                if (!active) return;
                setFailed(!response.data);
                setUsers(response.data ?? []);
                setMessage(response.data ? "" : "Не удалось загрузить пользователей.");
                setIsLoading(false);
            },
            search ? 280 : 0,
        );
        return () => {
            active = false;
            window.clearTimeout(timer);
        };
    }, [search, roleFilter, retry]);

    const totalAdmins = useMemo(() => users.filter((user) => user.role.toLowerCase() === "admin").length, [users]);

    const pageCount = Math.max(1, Math.ceil(users.length / pageSize));
    const visibleUsers = users.slice((page - 1) * pageSize, page * pageSize);
    useEffect(() => {
        setPage((p) => Math.min(p, pageCount));
    }, [pageCount]);

    const handleUserUpdate = (updatedUser: AdminManagedUser) => {
        setUsers((currentUsers) => currentUsers.map((user) => (user.id === updatedUser.id ? updatedUser : user)));
        setSelectedUser((current) => (current?.id === updatedUser.id ? updatedUser : current));
    };

    const handleBanToggle = async (user: AdminManagedUser) => {
        if (!user.permissions.canModerate) return;
        setOpenMenuId(null);
        const nextBannedState = !user.isBanned;
        const response = await toggleAdminUserBan(user.id, nextBannedState);

        if (response.data) {
            setUsers((currentUsers) =>
                currentUsers.map((currentUser) => (currentUser.id === user.id ? response.data : currentUser)),
            );
            setMessage(nextBannedState ? `${user.username} забанен.` : `${user.username} разбанен.`);
            return;
        }

        setMessage("Не удалось изменить бан. Проверьте права доступа.");
    };

    const handleDelete = async (user: AdminManagedUser) => {
        if (!user.permissions.canDelete) return;
        setOpenMenuId(null);

        if (!window.confirm(`Удалить пользователя ${user.username}?`)) {
            return;
        }

        const response = await deleteAdminUser(user.id);

        if (response.status >= 200 && response.status < 300) {
            setUsers((currentUsers) => currentUsers.filter((currentUser) => currentUser.id !== user.id));
            setMessage(`${user.username} удален.`);
            if (selectedUser?.id === user.id) {
                setSelectedUser(null);
            }
            return;
        }

        setMessage("Не удалось удалить пользователя. Проверьте права доступа.");
    };

    return (
        <>
            <section className={style.page}>
                <header className={style.header}>
                    <div>
                        <span className={style.kicker}>Админ-панель</span>
                        <h1>Пользователи</h1>
                        <p>Поиск, роли и быстрые действия по аккаунтам сервера.</p>
                    </div>

                    <div className={style.stats}>
                        <div>
                            <strong>{users.length}</strong>
                            <span>найдено</span>
                        </div>
                        <div>
                            <strong>{totalAdmins}</strong>
                            <span>админов</span>
                        </div>
                    </div>
                </header>

                <div className={style.toolbar}>
                    <label className={style.searchBox}>
                        <Search size={19} />
                        <input
                            value={search}
                            onChange={(event) => setSearch(event.target.value)}
                            placeholder="Никнейм или email"
                            aria-label="Поиск пользователей"
                            type="search"
                        />
                    </label>
                    <select aria-label="Фильтр по роли" value={roleFilter} onChange={(e) => setRoleFilter(e.target.value)}>
                        <option value="">Все роли</option><option value="User">Пользователь</option>
                        <option value="Moderator">Модератор</option><option value="SeniorModerator">Старший модератор</option>
                        <option value="Admin">Администратор</option>
                    </select>
                    <span role="status" className={style.toolbarStatus}>
                        {isLoading ? "Загрузка..." : message}
                    </span>
                    {failed && (
                        <button type="button" className={style.action} onClick={() => setRetry((n) => n + 1)}>
                            Повторить
                        </button>
                    )}
                </div>

                <div className={style.list} ref={menuRef}>
                    {!isLoading &&
                        visibleUsers.map((user) => (
                            <article className={style.row} key={user.id}>
                                <button
                                    className={style.userMain}
                                    type="button"
                                    onClick={() => setSelectedUser(user)}
                                >
                                    <PlayerAvatar minecraftUsername={user.minecraftUsername} avatarIco={user.avatarIco} />
                                    <span className={style.text}>
                                        <span>
                                            {user.username}
                                            <em
                                                className={
                                                    user.role.toLowerCase() === "admin"
                                                        ? style.roleAdmin
                                                        : style.roleUser
                                                }
                                            >
                                                {user.role === "SeniorModerator" ? "Старший модератор" : user.role}
                                            </em>
                                        </span>
                                        <small>{user.email || "Email не указан"}</small>
                                    </span>
                                </button>

                                <div className={style.userMeta}>
                                    <span>{adminDate(user.createdAt)}</span>
                                    {user.isBanned && <span className={style.banned}>Забанен</span>}
                                </div>

                                <div
                                    className={style.actionCell}
                                    onKeyDown={(e) => {
                                        if (e.key === "Escape") {
                                            setOpenMenuId(null);
                                            e.currentTarget.querySelector("button")?.focus();
                                        }
                                    }}
                                >
                                    <button
                                        type="button"
                                        className={style.iconButton}
                                        aria-expanded={openMenuId === user.id}
                                        aria-label={`Действия для ${user.username}`}
                                        onClick={(event) => {
                                            event.stopPropagation();
                                            setOpenMenuId((currentId) => (currentId === user.id ? null : user.id));
                                        }}
                                    >
                                        <MoreVertical size={21} />
                                    </button>

                                    {openMenuId === user.id && (
                                        <div className={style.actionMenu}>
                                            <button
                                                type="button"
                                                onClick={() => {
                                                    setSelectedUser(user);
                                                    setOpenMenuId(null);
                                                }}
                                            >
                                                <Pencil size={16} />
                                                {user.permissions.canEdit ? "Изменить" : "Посмотреть"}
                                            </button>
                                            {user.permissions.canModerate && (
                                                <button type="button" onClick={() => handleBanToggle(user)}>
                                                    <Ban size={16} />
                                                    {user.isBanned ? "Разбанить" : "Забанить"}
                                                </button>
                                            )}
                                            {user.permissions.canDelete && (
                                                    <button
                                                        type="button"
                                                        className={style.dangerAction}
                                                        onClick={() => handleDelete(user)}
                                                    >
                                                        <Trash2 size={16} />
                                                        Удалить
                                                    </button>
                                            )}
                                        </div>
                                    )}
                                </div>
                            </article>
                        ))}

                    {!isLoading && !failed && !users.length && (
                        <div className={style.emptyState}>
                            <Search size={32} />
                            <p>Пользователи по такому нику не найдены.</p>
                        </div>
                    )}

                    {!isLoading && (
                        <Pagination
                            count={users.length}
                            page={page}
                            pageSize={pageSize}
                            setPage={setPage}
                            setPageSize={setPageSize}
                        />
                    )}
                </div>
            </section>

            {selectedUser && (
                <AdminSideBarUser
                    key={selectedUser.id}
                    onClose={() => setSelectedUser(null)}
                    user={selectedUser}
                    onUserUpdate={handleUserUpdate}
                />
            )}
        </>
    );
}
