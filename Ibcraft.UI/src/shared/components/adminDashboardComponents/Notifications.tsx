"use client";

import Link from "next/link";
import { AlertTriangle, Bell, CheckCircle2, ChevronLeft, ChevronRight, Inbox, Search, UserPlus } from "lucide-react";
import { useEffect, useMemo, useState } from "react";
import style from "./Notifcations.module.css";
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

    useEffect(() => {
        const loadNotifications = async () => {
            const response = await fetchAdminNotifications();
            if (response.status === 200 && response.data) {
                setNotifications(response.data);
            }
            setIsLoading(false);
        };

        loadNotifications();
    }, []);

    const filteredNotifications = useMemo(() => {
        const normalizedSearch = search.trim().toLowerCase();

        if (!normalizedSearch) {
            return notifications;
        }

        return notifications.filter((notification) =>
            `${notification.title} ${notification.message}`.toLowerCase().includes(normalizedSearch)
        );
    }, [notifications, search]);

    const unreadCount = notifications.filter((notification) => notification.unread).length;
    const pageCount = Math.max(1, Math.ceil(filteredNotifications.length / pageSize));
    const visibleNotifications = filteredNotifications.slice((page - 1) * pageSize, page * pageSize);
    const firstVisible = filteredNotifications.length ? (page - 1) * pageSize + 1 : 0;
    const lastVisible = Math.min(page * pageSize, filteredNotifications.length);

    const handleClear = async () => {
        await markAllAdminNotificationsRead();
        setNotifications((current) => current.map((notification) => ({ ...notification, isRead: true })));
        window.dispatchEvent(new Event("admin-notifications-updated"));
    };

    const handleNotificationClick = async (notification: AdminNotification) => {
        if (!notification.isRead) {
            await markAdminNotificationRead(notification.id);
            setNotifications((current) => current.map((item) =>
                item.id === notification.id ? { ...item, isRead: true } : item
            ));
            window.dispatchEvent(new Event("admin-notifications-updated"));
        }
    };

    const handleSearch = (value: string) => {
        setSearch(value);
        setPage(1);
    };

    return (
        <section className={style.notificationsPage}>
            <header className={style.notificationsHeader}>
                <div>
                    <span className={style.kicker}>Админ-панель</span>
                    <h1>Оповещения</h1>
                <p>События по заявкам, пользователям и системным действиям.</p>
                </div>

                <div className={style.notificationsStats}>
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

            <div className={style.notificationsToolbar}>
                <label className={style.searchBox}>
                    <Search size={19} />
                    <input
                        value={search}
                        onChange={(event) => handleSearch(event.target.value)}
                        placeholder="Поиск по уведомлениям"
                        type="search"
                    />
                </label>

                <button className={style.clearButton} type="button" onClick={handleClear} disabled={!unreadCount}>
                    Отметить всё прочитанным
                </button>
            </div>

            <div className={style.notificationsList}>
                {visibleNotifications.map((notification) => (
                    <Link href={notification.link || "/admin/notifications"} className={style.notificationRow} key={notification.id} onClick={() => handleNotificationClick(notification)}>
                        <span className={`${style.iconBadge} ${!notification.isRead ? style.unreadIcon : ""}`}>
                            {getIcon(notification.type)}
                        </span>
                        <span className={style.notificationText}>
                            <span>
                                {notification.title}
                                {!notification.isRead && <em>Новое</em>}
                            </span>
                            <small>{notification.message}</small>
                        </span>
                        <span className={style.notificationMeta}>{new Date(notification.createdAt).toLocaleString("ru-RU")}</span>
                    </Link>
                ))}

                {!filteredNotifications.length && !isLoading && (
                    <div className={style.emptyState}>
                        <Inbox size={34} />
                        <p>Оповещений пока нет.</p>
                    </div>
                )}

                {isLoading && <div className={style.emptyState}><p>Загрузка оповещений...</p></div>}

                {!!filteredNotifications.length && (
                    <footer className={style.notificationsFooter}>
                        <span>
                            {firstVisible}-{lastVisible} из {filteredNotifications.length}
                        </span>

                        <label className={style.pageSizeSelect}>
                            На странице
                            <select value={pageSize} onChange={(event) => setPageSize(Number(event.target.value))}>
                                <option value={10}>10</option>
                                <option value={20}>20</option>
                                <option value={30}>30</option>
                            </select>
                        </label>

                        <div className={style.paginationControls}>
                            <button
                                type="button"
                                onClick={() => setPage((currentPage) => Math.max(1, currentPage - 1))}
                                disabled={page === 1}
                                aria-label="Предыдущая страница"
                            >
                                <ChevronLeft size={18} />
                            </button>
                            <strong>{page} из {pageCount}</strong>
                            <button
                                type="button"
                                onClick={() => setPage((currentPage) => Math.min(pageCount, currentPage + 1))}
                                disabled={page === pageCount}
                                aria-label="Следующая страница"
                            >
                                <ChevronRight size={18} />
                            </button>
                        </div>
                    </footer>
                )}
            </div>
        </section>
    );
}
