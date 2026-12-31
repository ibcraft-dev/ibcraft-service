"use client";

import { ReactNode, useEffect, useMemo, useState } from "react";
import ProfileAvatar from "./ProfileAvatar";
import Link from "next/link";
import { useRouter } from "next/navigation";
import {
    CheckCircle2,
    Clock3,
    Crown,
    LogOut,
    Settings,
    ShieldAlert,
    UserRound,
    XCircle,
} from "lucide-react";

import Loader from "@components/Loader";
import {
    fetchLogout,
    fetchUser,
    needsMinecraftNickname,
} from "@hooks/hookUser";
import { User } from "@hooks/IUser";
import { useStatus } from "@hooks/useStatus";

import style from "./profile.module.css";

type ProfileStatus = {
    title: string;
    text: string;
    tone: string;
    icon: ReactNode;
    canApply: boolean;
};

function getProfileStatus(status: string | null): ProfileStatus {
    switch (status) {
        case "Approved":
            return {
                title: "Заявка одобрена",
                text: "Доступ к серверу открыт. Можно заходить и играть.",
                tone: style.approved,
                icon: <CheckCircle2 size={28} />,
                canApply: false,
            };
        case "Pending":
            return {
                title: "Заявка на рассмотрении",
                text: "Администрация уже получила анкету. Обычно это занимает немного времени.",
                tone: style.pending,
                icon: <Clock3 size={28} />,
                canApply: false,
            };
        case "Rejected":
        case "Reject":
            return {
                title: "Заявка отклонена",
                text: "Можно уточнить причину и попробовать подать заявку позже.",
                tone: style.rejected,
                icon: <XCircle size={28} />,
                canApply: false,
            };
        case "error":
            return {
                title: "Статус недоступен",
                text: "Не удалось получить статус заявки. Попробуйте обновить страницу.",
                tone: style.rejected,
                icon: <ShieldAlert size={28} />,
                canApply: false,
            };
        case null:
            return {
                title: "Проверяем статус заявки",
                text: "",
                tone: style.pending,
                icon: <Clock3 size={28} />,
                canApply: false,
            };
        case "Unfiled":
        default:
            return {
                title: "Заявка не подана",
                text: "Заполните короткую анкету, чтобы получить проходку на сервер.",
                tone: style.unfiled,
                icon: <UserRound size={28} />,
                canApply: true,
            };
    }
}

function getBannedProfileStatus(): ProfileStatus {
    return {
        title: "Вы забанены",
        text: "Доступ к серверу ограничен администрацией. Если это ошибка, обратитесь к администрации.",
        tone: style.rejected,
        icon: <ShieldAlert size={28} />,
        canApply: false,
    };
}

function Profile({ user, onUserChange }: { user: User; onUserChange: (user: User | null) => void }) {
    const router = useRouter();
    const status = useStatus(user.id ?? "");
    const profileStatus = useMemo(
        () => (user.isBanned ? getBannedProfileStatus() : getProfileStatus(status)),
        [status, user.isBanned],
    );
    const displayName = user.name;
    const isAdmin = user.roles?.includes("Admin") ?? false;
    const isSenior = user.roles?.includes("SeniorModerator") ?? false;
    const isModerator = user.roles?.includes("Moderator") ?? false;
    const userRoleLabel = isAdmin ? "Админ" : isSenior ? "Старший модератор" : isModerator ? "Модератор" : "Обычный пользователь";

    const handleLogout = async () => {
        await fetchLogout();
        onUserChange(null);
        router.replace("/");
    };

    return (
        <main className={style.page}>
            <div className="container">
                <section className={style.profileShell}>
                    <div className={style.heroPanel}>
                        <ProfileAvatar user={user} onUserChange={onUserChange} />

                        <div className={style.identity}>
                            <span className={style.kicker}>Личный кабинет</span>
                            <div className={style.nameRow}>
                                <h1>{displayName || "Игрок IB Craft"}</h1>
                                {isAdmin ? (
                                    <span className={style.adminBadge} title="Администратор">
                                        <Crown size={19} />
                                    </span>
                                ) : null}
                            </div>
                            {user.id && <p>ID {user.id}</p>}
                        </div>

                        <div className={style.actions}>
                            {(isAdmin || isSenior || isModerator) && (
                                <Link href="/admin/home" className={style.secondaryButton}>
                                    <ShieldAlert size={18} />
                                    Панель управления
                                </Link>
                            )}
                            <Link className={style.secondaryButton} href="/profile/settings">
                                <Settings size={18} aria-hidden />
                                Настройки профиля
                            </Link>
                            <button type="button" className={style.ghostButton} onClick={handleLogout}>
                                <LogOut size={18} />
                                Выйти
                            </button>
                        </div>
                    </div>

                    <div className={style.contentGrid}>
                        <section className={`${style.statusPanel} ${profileStatus.tone}`}>
                            <div className={style.statusIcon}>{profileStatus.icon}</div>
                            <div>
                                <h2>{profileStatus.title}</h2>
                                <p>{profileStatus.text}</p>
                                {user.gameBan && <>
                                    <p>Причина: {user.gameBan.reason}</p>
                                    <p>Срок: {user.gameBan.expiresAtUnixMs === null ? "Бессрочно" : new Date(user.gameBan.expiresAtUnixMs).toLocaleString("ru-RU")}</p>
                                    {user.gameBan.expiresAtUnixMs !== null && <p>Осталось: {Math.max(0, Math.ceil((user.gameBan.expiresAtUnixMs - Date.now()) / 60000))} мин.</p>}
                                </>}
                                {!user.isBanned && user.minecraftWhitelisted === false && <p>Игровой UUID сейчас отсутствует в whitelist.</p>}
                            </div>
                            {profileStatus.canApply ? (
                                <Link href="/profile/get-pass" className={style.primaryButton}>
                                    Подать заявку
                                </Link>
                            ) : null}
                        </section>

                        <section className={style.infoPanel}>
                            <h2>Аккаунт</h2>
                            <div className={style.infoRow}>
                                <span>Имя</span>
                                <strong>{displayName || "Не задано"}</strong>
                            </div>
                            <div className={style.infoRow}>
                                <span>Роль</span>
                                <strong>{userRoleLabel}</strong>
                            </div>
                            <div className={style.infoRow}>
                                <span>Статус</span>
                                <strong>{user.isBanned ? "Забанен" : "Активен"}</strong>
                            </div>
                        </section>
                    </div>
                </section>
            </div>
        </main>
    );
}

export default function ProfilePage() {
    const router = useRouter();
    const [user, setUser] = useState<User | null>(null);
    const [isLoading, setIsLoading] = useState(true);

    useEffect(() => {
        const loadUser = async () => {
            const currentUser = await fetchUser();

            if (!currentUser) {
                router.replace("/auth");
                return;
            }

            if (needsMinecraftNickname(currentUser) && currentUser.canEditNickname !== false) {
                router.replace(`/profile/nickname?returnUrl=${encodeURIComponent("/profile")}`);
                return;
            }

            setUser(currentUser);
            setIsLoading(false);
        };

        void loadUser();
        const timer = window.setInterval(async () => {
            if (!document.hidden) {
                const current = await fetchUser();
                if (current) setUser(current);
            }
        }, 30000);
        return () => window.clearInterval(timer);
    }, [router]);

    if (isLoading || !user) {
        return <Loader />;
    }

    return <Profile user={user} onUserChange={setUser} />;
}
