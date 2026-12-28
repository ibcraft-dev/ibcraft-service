"use client";

import Link from "next/link";
import { AlertTriangle, Bell, CheckCircle2, Inbox, Search, UserPlus } from "lucide-react";
import { useEffect, useMemo, useState } from "react";
import style from "./adminNav.module.css";
import Pagination from "./Pagination";
import {
    AdminNotification,
    fetchAdminNotifications,
    markAdminNotificationRead,
    markAllAdminNotificationsRead,
} from "@hooks/hookAdmin";

const getIcon = (type: AdminNotification["type"]) => {
    if (type === "request") return <CheckCircle2 size={20} />;
    if (type === "user") return <UserPlus size={20} />;
    if (type === "warning") return <AlertTriangle size={20} />;

    return <Bell size={20} />;
};

export default function Notifications() {
    const [notifications, setNotifications] = useState<AdminNotification[]>([]);
    const [search, setSearch] = useState("");
    const [page, setPage] = useState(1);
    const [pageSize, setPageSize] = useState(10);
    const [isLoading, setIsLoading] = useState(true);

    const [error, setError] = useState("");
    const [retry, setRetry] = useState(0);
    useEffect(() => {
        setIsLoading(true);
        setError("");
        const loadNotifications = async () => {
            const response = await fetchAdminNotifications();
            if (response.status === 200 && response.data) {
                setNotifications(response.data);
            } else {
                setError("Не удалось загрузить оповещения.");
            }
            setIsLoading(false);
        };

        loadNotifications();
    }, [retry]);

    const filteredNotifications = useMemo(() => {
        const normalizedSearch = search.trim().toLowerCase();

        if (!normalizedSearch) {
            return notifications;
        }

        return notifications.filter((notification) =>
            `${notification.title} ${notification.message}`.toLowerCase().includes(normalizedSearch),
        );
    }, [notifications, search]);

    const unreadCount = notifications.filter((notification) => !notification.isRead).length;
    const visibleNotifications = filteredNotifications.slice((page - 1) * pageSize, page * pageSize);

    const handleClear = async () => {
        const result = await markAllAdminNotificationsRead();
        if (result.status < 200 || result.status >= 300)
            return setError("Не удалось отметить оповещения прочитанными.");
        setNotifications((current) => current.map((notification) => ({ ...notification, isRead: true })));
        window.dispatchEvent(new Event("admin-notifications-updated"));
    };

    const handleNotificationClick = async (notification: AdminNotification) => {
        if (!notification.isRead) {
            const result = await markAdminNotificationRead(notification.id);
            if (result.status < 200 || result.status >= 300) return setError("Не удалось прочитать оповещение.");
            setNotifications((current) =>
                current.map((item) => (item.id === notification.id ? { ...item, isRead: true } : item)),
            );
            window.dispatchEvent(new Event("admin-notifications-updated"));
        }
    };

    const handleSearch = (value: string) => {
        setSearch(value);
        setPage(1);
    };

    return (
        <section className={style.page}>
            <header className={style.header}>
                <div>
                    <span className={style.kicker}>Админ-панель</span>
                    <h1>Оповещения</h1>
                    <p>События по заявкам, пользователям и системным действиям.</p>
                </div>

                <div className={style.stats}>
                    <div>
                        <strong>{notifications.length}</strong>
                        <span>всего</span>
                    </div>
                    <div>
                        <strong>{unreadCount}</strong>
                        <span>новых</span>
                    </div>
                </div>
            </header>

            <div className={style.toolbar}>
                <label className={style.searchBox}>
                    <Search size={19} />
                    <input
                        value={search}
                        onChange={(event) => handleSearch(event.target.value)}
                        placeholder="Поиск по уведомлениям"
                        aria-label="Поиск оповещений"
                        type="search"
                    />
                </label>

                <button className={style.action} type="button" onClick={handleClear} disabled={!unreadCount}>
                    Отметить всё прочитанным
                </button>
            </div>

            <div className={style.list}>
                {error && (
                    <div role="alert" className={style.emptyState}>
                        {error}
                        <button className={style.action} type="button" onClick={() => setRetry((n) => n + 1)}>
                            Повторить
                        </button>
                    </div>
                )}
                {visibleNotifications.map((notification) => (
                    <Link
                        href={notification.link || "/admin/notifications"}
                        className={style.notificationRow}
                        key={notification.id}
                        onClick={() => handleNotificationClick(notification)}
                    >
                        <span className={`${style.iconBadge} ${!notification.isRead ? style.unreadIcon : ""}`}>
                            {getIcon(notification.type)}
                        </span>
                        <span className={style.text}>
                            <span>
                                {notification.title}
                                {!notification.isRead && <em>Новое</em>}
                            </span>
                            <small>{notification.message}</small>
                        </span>
                        <span className={style.notificationMeta}>
                            {new Date(notification.createdAt).toLocaleString("ru-RU")}
                        </span>
                    </Link>
                ))}

                {!error && !filteredNotifications.length && !isLoading && (
                    <div className={style.emptyState}>
                        <Inbox size={34} />
                        <p>Оповещений пока нет.</p>
                    </div>
                )}

                {isLoading && (
                    <div className={style.emptyState}>
                        <p>Загрузка оповещений...</p>
                    </div>
                )}

                <Pagination
                    count={filteredNotifications.length}
                    page={page}
                    pageSize={pageSize}
                    setPage={setPage}
                    setPageSize={setPageSize}
                />
            </div>
        </section>
    );
}
