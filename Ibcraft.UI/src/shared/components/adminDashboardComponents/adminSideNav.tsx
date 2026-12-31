"use client";

import { useEffect, useState } from "react";
import {
    ArrowUpRight,
    Bell,
    ClipboardList,
    LayoutDashboard,
    LogOut,
    Menu,
    PanelLeftClose,
    PanelLeftOpen,
    Settings2,
    Server,
    UsersRound,
} from "lucide-react";
import { usePathname, useRouter } from "next/navigation";
import Image from "next/image";
import Link from "next/link";
import { fetchAdminLogout, fetchAdminUnreadNotificationCount } from "@hooks/hookAdmin";
import Modal from "../Modal";
import style from "./adminSideNav.module.css";

const routes = [
    { href: "/admin/home", title: "Обзор", Icon: LayoutDashboard },
    { href: "/admin/request", title: "Заявки", Icon: ClipboardList },
    { href: "/admin/user", title: "Пользователи", Icon: UsersRound },
    { href: "/admin/notifications", title: "Оповещения", Icon: Bell },
    { href: "/admin/minecraft", title: "Minecraft-сервер", Icon: Server, gameOnly: true },
    { href: "/admin/settings", title: "Настройки", Icon: Settings2, adminOnly: true },
];

export default function AdminSideNav({ canManageSettings, canManageGame }: { canManageSettings: boolean; canManageGame: boolean }) {
    const [collapsed, setCollapsed] = useState(false);
    const [open, setOpen] = useState(false);
    const [unread, setUnread] = useState(0);
    const pathname = usePathname();
    const router = useRouter();
    const close = () => setOpen(false);
    useEffect(close, [pathname]);
    useEffect(() => {
        setCollapsed(localStorage.getItem("sidebarClosed") === "true");
        const media = matchMedia("(min-width: 961px)");
        media.addEventListener("change", close);
        return () => media.removeEventListener("change", close);
    }, []);

    useEffect(() => {
        let active = true;
        const refresh = async () => {
            const response = await fetchAdminUnreadNotificationCount();
            if (active && response.status === 200 && response.data) setUnread(response.data.count);
        };
        void refresh();
        const interval = window.setInterval(refresh, 30000);
        window.addEventListener("admin-notifications-updated", refresh);
        return () => {
            active = false;
            window.clearInterval(interval);
            window.removeEventListener("admin-notifications-updated", refresh);
        };
    }, []);

    function toggle() {
        localStorage.setItem("sidebarClosed", String(!collapsed));
        setCollapsed(!collapsed);
    }
    async function logout() {
        await fetchAdminLogout();
        router.replace("/admin/login");
    }

    const brand = (
        <Link onClick={close} className={style.brand} href="/admin/home" aria-label="IB-Craft, обзор">
            <Image src="/ib-craft-icon.png" alt="" width={40} height={40} />
            <span>
                IB-Craft <small>Управление</small>
            </span>
        </Link>
    );

    const navigation = (
        <nav aria-label="Администрирование" className={style.nav}>
            {routes.filter(route => (!route.adminOnly || canManageSettings) && (!route.gameOnly || canManageGame)).map(({ href, title, Icon }) => {
                const count = href === "/admin/notifications" ? unread : 0;
                return (
                    <Link
                        key={href}
                        href={href}
                        title={title}
                        aria-label={title + (count ? ", непрочитанных " + count : "")}
                        aria-current={pathname === href ? "page" : undefined}
                        onClick={close}
                    >
                        <Icon size={20} />
                        <span>{title}</span>
                        {count > 0 && <b>{count > 99 ? "99+" : count}</b>}
                    </Link>
                );
            })}
            <div className={style.spacer} />
            <Link href="/" title="На сайт" aria-label="На сайт" onClick={close}>
                <ArrowUpRight size={20} />
                <span>На сайт</span>
            </Link>
            <button type="button" onClick={logout} title="Выйти" aria-label="Выйти">
                <LogOut size={20} />
                <span>Выйти</span>
            </button>
        </nav>
    );

    return (
        <>
            <aside className={style.sidebar} data-collapsed={collapsed}>
                {brand}
                {navigation}
                <button
                    type="button"
                    className={style.toggle}
                    aria-label={collapsed ? "Развернуть меню" : "Свернуть меню"}
                    aria-expanded={!collapsed}
                    onClick={toggle}
                >
                    {collapsed ? (
                        <PanelLeftOpen size={19} />
                    ) : (
                        <>
                            <PanelLeftClose size={19} />
                            Свернуть
                        </>
                    )}
                </button>
            </aside>
            <header className={style.mobile}>
                <button
                    type="button"
                    aria-label="Открыть меню админки"
                    aria-haspopup="dialog"
                    aria-expanded={open}
                    onClick={() => setOpen(true)}
                >
                    <Menu size={23} />
                </button>
                {brand}
                <Link href="/admin/notifications" aria-label={"Оповещения, непрочитанных " + unread}>
                    <Bell size={20} />
                    {unread > 0 && <b />}
                </Link>
            </header>
            <Modal isOpen={open} onClose={close} label="Меню админки" side="left" className={style.drawer}>
                {brand}
                {navigation}
            </Modal>
        </>
    );
}
