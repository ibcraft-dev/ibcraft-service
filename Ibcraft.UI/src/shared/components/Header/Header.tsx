"use client";

import { useEffect, useState } from "react";
import { BookOpen, CircleHelp, Compass, LogIn, LogOut, Menu, UserRound } from "lucide-react";
import { usePathname } from "next/navigation";
import Image from "next/image";
import Link from "next/link";
import Cookies from "js-cookie";
import logo from "@static/logo.svg";
import { AUTH_STATE_CHANGED_EVENT, fetchLogout, fetchUser } from "@hooks/hookUser";
import { fetchPublicSiteSettings } from "@hooks/hookAdmin";
import type { User } from "@hooks/IUser";
import Modal from "../Modal";
import style from "./header.module.css";

const links = [
    { href: "/how-play", title: "Как начать играть", Icon: Compass },
    { href: "/rule", title: "Правила", Icon: BookOpen },
    { href: "/#faq", title: "FAQ", Icon: CircleHelp },
];

export default function Header() {
    const [open, setOpen] = useState(false);
    const [hidden, setHidden] = useState(false);
    const [user, setUser] = useState<User | null>(null);
    const [social, setSocial] = useState({ telegramUrl: "/telegram", discordUrl: "/discord" });
    const path = usePathname();
    const close = () => setOpen(false);

    useEffect(close, [path]);
    useEffect(() => {
        let active = true;
        const media = matchMedia("(min-width: 960px)");
        const loadUser = async () => {
            const current = await fetchUser();
            if (active) setUser(current);
        };
        setHidden(Cookies.get("hidden") === "true");
        void loadUser();
        void fetchPublicSiteSettings().then(({ status, data }) => {
            if (active && status === 200 && data) setSocial(data);
        });
        media.addEventListener("change", close);
        window.addEventListener("pageshow", close);
        window.addEventListener("popstate", close);
        window.addEventListener(AUTH_STATE_CHANGED_EVENT, loadUser);
        window.addEventListener("focus", loadUser);
        return () => {
            active = false;
            media.removeEventListener("change", close);
            window.removeEventListener("pageshow", close);
            window.removeEventListener("popstate", close);
            window.removeEventListener(AUTH_STATE_CHANGED_EVENT, loadUser);
            window.removeEventListener("focus", loadUser);
        };
    }, []);

    const logout = async () => {
        await fetchLogout();
        window.location.reload();
    };

    const navigation = (
        <nav className={style.navigation} aria-label="Основное меню">
            {links.map(({ href, title, Icon }) => (
                <Link href={href} key={href} onClick={close} aria-current={path === href ? "page" : undefined}>
                    <Icon size={18} />
                    {title}
                </Link>
            ))}
            <div className={style.social}>
                <a href={social.telegramUrl} aria-label="Telegram">
                    <i aria-hidden="true" className="bx bxl-telegram" />
                    <span>Telegram</span>
                </a>
                <a href={social.discordUrl} aria-label="Discord">
                    <i aria-hidden="true" className="bx bxl-discord-alt" />
                    <span>Discord</span>
                </a>
            </div>
            {!hidden &&
                (user ? (
                    <>
                        <Link
                            className={style.account}
                            href="/profile"
                            onClick={close}
                            aria-label={"Профиль " + (user.name || "игрока")}
                        >
                            {user.avatarIco ? (
                                <Image
                                    unoptimized
                                    width={26}
                                    height={26}
                                    src={(process.env.NEXT_PUBLIC_SERVER_URL_HTTP || "") + user.avatarIco}
                                    alt=""
                                />
                            ) : (
                                <UserRound size={18} />
                            )}
                            <span>{user.name || "Профиль"}</span>
                        </Link>
                        <button
                            type="button"
                            onClick={logout}
                            className={style.logout}
                            aria-label="Выйти"
                            title="Выйти"
                        >
                            <LogOut size={18} />
                            <span>Выйти</span>
                        </button>
                    </>
                ) : (
                    <Link className={style.account} href="/auth" onClick={close}>
                        <LogIn size={18} />
                        Войти
                    </Link>
                ))}
        </nav>
    );
    return (
        <header className={style.header}>
            <div className={"container " + style.row}>
                <Link href="/" className={style.brand}>
                    <Image priority src={logo} alt="IB-Craft, главная" />
                </Link>
                <div className={style.desktop}>{navigation}</div>
                <button
                    type="button"
                    className={style.burger}
                    aria-label="Открыть меню"
                    aria-haspopup="dialog"
                    aria-expanded={open}
                    onClick={() => setOpen(true)}
                >
                    <Menu />
                </button>
            </div>
            <Modal isOpen={open} onClose={close} label="Меню сайта" side="right" className={style.drawer}>
                <h2>Меню</h2>
                {navigation}
            </Modal>
        </header>
    );
}
