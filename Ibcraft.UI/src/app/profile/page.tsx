"use client";

import { ChangeEvent, FormEvent, ReactNode, useEffect, useMemo, useState } from "react";
import Image from "next/image";
import Link from "next/link";
import { useRouter } from "next/navigation";
import {
    Camera,
    CheckCircle2,
    Clock3,
    Crown,
    LogOut,
    PenLine,
    ShieldAlert,
    UserRound,
    XCircle,
} from "lucide-react";

import Loader from "@components/Loader";
import PrivacyNotice from "@components/PrivacyNotice";
import Modal from "@components/Modal";
import {
    fetchLogout,
    fetchUpdateNikname,
    fetchUpdateUserAvatar,
    fetchUser,
    needsMinecraftNickname,
} from "@hooks/hookUser";
import { User } from "@hooks/IUser";
import { useStatus } from "@hooks/useStatus";
import PlayerAvatar from "@components/PlayerAvatar";
import { usePublicSiteSettings } from "@hooks/useMinecraftVersion";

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
    const [isNameModalOpen, setIsNameModalOpen] = useState(false);
    const [isAvatarModalOpen, setIsAvatarModalOpen] = useState(false);
    const [avatarMessage, setAvatarMessage] = useState<string | null>(null);
    const [isSaving, setIsSaving] = useState(false);
    const [nickname, setNickname] = useState(user.name ?? "");
    const [preview, setPreview] = useState<string | null>(null);
    const [file, setFile] = useState<File | null>(null);
    const [message, setMessage] = useState<string | null>(null);
    const mustSetNickname = needsMinecraftNickname(user);
    const displayName = mustSetNickname ? "Нужно задать никнейм" : user.name;

    const { useSkinHeads, refreshSettings } = usePublicSiteSettings();
    const canUpload = useSkinHeads === false;
    const isAdmin = user.roles?.includes("Admin") ?? false;
    const isModerator = user.roles?.includes("Moderator") ?? false;
    const userRoleLabel = isAdmin ? "Админ" : isModerator ? "Модератор" : "Обычный пользователь";

    useEffect(() => {
        return () => {
            if (preview) {
                URL.revokeObjectURL(preview);
            }
        };
    }, [preview]);

    useEffect(() => {
        if (!canUpload || !isAvatarModalOpen) {
            setIsAvatarModalOpen(false);
            setFile(null);
            setPreview(null);
        }
    }, [canUpload, isAvatarModalOpen]);

    useEffect(() => {
        if (mustSetNickname) {
            setIsNameModalOpen(true);
            setNickname("");
        }
    }, [mustSetNickname]);

    const refreshUser = async () => {
        const freshUser = await fetchUser();
        onUserChange(freshUser);
    };

    const handleLogout = async () => {
        await fetchLogout();
        onUserChange(null);
        router.replace("/");
    };

    const handleFileChange = (event: ChangeEvent<HTMLInputElement>) => {
        const selectedFile = event.target.files?.[0] ?? null;
        if (selectedFile && (selectedFile.size === 0 || selectedFile.size > 5 * 1024 * 1024 ||
            !["image/jpeg", "image/png", "image/gif", "image/webp"].includes(selectedFile.type))) {
            event.target.value = "";
            setFile(null);
            setPreview(null);
            setAvatarMessage("Выберите JPEG, PNG, GIF или WebP размером до 5 МБ.");
            return;
        }
        setFile(selectedFile);
        setAvatarMessage(null);

        setPreview(selectedFile ? URL.createObjectURL(selectedFile) : null);
    };

    const handleAvatarUpload = async (event: FormEvent<HTMLFormElement>) => {
        event.preventDefault();
        if (!canUpload || isSaving) return;
        if (!file) {
            setAvatarMessage("Выберите изображение для загрузки.");
            return;
        }

        setIsSaving(true);
        setAvatarMessage(null);

        const formData = new FormData();
        formData.append("file", file);

        const response = await fetchUpdateUserAvatar({ file: formData });

        if (response.status === 200) {
            await refreshUser();
            setIsAvatarModalOpen(false);
            setFile(null);
            setPreview(null);
        } else {
            if (response.status === 403) {
                refreshSettings();
                setAvatarMessage("Загрузка аватарок отключена.");
            } else {
                setAvatarMessage("Не получилось обновить аватар.");
            }
        }

        setIsSaving(false);
    };

    const handleNicknameUpdate = async (event: FormEvent<HTMLFormElement>) => {
        event.preventDefault();
        const nextNickname = nickname.trim();

        if (!nextNickname) {
            setMessage("Введите новый никнейм.");
            return;
        }

        setIsSaving(true);
        setMessage(null);

        const response = await fetchUpdateNikname({ newNikname: nextNickname });

        if (response.status === 200) {
            await refreshUser();
            setIsNameModalOpen(false);
            setMessage(null);
        } else {
            setMessage("Не получилось обновить никнейм.");
        }

        setIsSaving(false);
    };

    return (
        <main className={style.page}>
            <div className="container">
                <section className={style.profileShell}>
                    <div className={style.heroPanel}>
                        <div className={style.avatarWrap}>
                            <PlayerAvatar minecraftUsername={user.minecraftUsername} avatarIco={user.avatarIco} size={140} />
                            {canUpload && (
                                <button
                                    className={style.avatarEdit}
                                    type="button"
                                    onClick={() => {
                                        setAvatarMessage(null);
                                        setIsAvatarModalOpen(true);
                                    }}
                                    aria-label="Сменить аватар"
                                >
                                    <Camera size={18} />
                                </button>
                            )}
                        </div>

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
                            <p>{user.id ? `ID: ${user.id}` : "Профиль привязан к Google-аккаунту"}</p>
                        </div>

                        <div className={style.actions}>
                            {(isAdmin || isModerator) && (
                                <Link href="/admin/home" className={style.secondaryButton}>
                                    <ShieldAlert size={18} />
                                    Панель управления
                                </Link>
                            )}
                            <button
                                type="button"
                                className={style.secondaryButton}
                                onClick={() => setIsNameModalOpen(true)}
                            >
                                <PenLine size={18} />
                                Никнейм
                            </button>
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

            <Modal
                label="Никнейм"
                isOpen={isNameModalOpen}
                onClose={() => setIsNameModalOpen(false)}
                canClose={!mustSetNickname}
            >
                <form className={style.modalForm} onSubmit={handleNicknameUpdate}>
                    <h2>{mustSetNickname ? "Задайте никнейм" : "Смена никнейма"}</h2>
                    <PrivacyNotice />
                    {mustSetNickname ? (
                        <p className={style.formHint}>
                            После входа через внешний сервис нужно выбрать никнейм для профиля.
                        </p>
                    ) : null}
                    <input
                        aria-label="Новый никнейм"
                        value={nickname}
                        type="text"
                        placeholder="Новый никнейм"
                        onChange={(event) => setNickname(event.target.value)}
                    />
                    {message ? (
                        <p role="alert" className={style.formMessage}>
                            {message}
                        </p>
                    ) : null}
                    <button type="submit" className={style.primaryButton} disabled={isSaving}>
                        {isSaving ? "Сохраняю..." : "Сохранить"}
                    </button>
                </form>
            </Modal>

            <Modal label="Аватар" isOpen={canUpload && isAvatarModalOpen} onClose={() => setIsAvatarModalOpen(false)}>
                <form className={style.modalForm} onSubmit={handleAvatarUpload}>
                    <h2>Смена аватара</h2>
                    <PrivacyNotice>Аватар может быть доступен по ссылке. Используйте игровое изображение вместо личной фотографии.</PrivacyNotice>
                    <label className={style.filePicker}>
                        <Camera size={18} />
                        Выбрать изображение
                        <input type="file" accept="image/jpeg,image/png,image/gif,image/webp" onChange={handleFileChange} />
                    </label>
                    {preview ? (
                        <Image
                            unoptimized
                            width={160}
                            height={160}
                            src={preview}
                            alt="Предпросмотр аватара"
                            className={style.preview}
                        />
                    ) : null}
                    {avatarMessage ? (
                        <p role="alert" className={style.formMessage}>
                            {avatarMessage}
                        </p>
                    ) : null}
                    <button type="submit" className={style.primaryButton} disabled={isSaving}>
                        {isSaving ? "Загружаю..." : "Загрузить"}
                    </button>
                </form>
            </Modal>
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

            if (needsMinecraftNickname(currentUser)) {
                router.replace(`/profile/nickname?returnUrl=${encodeURIComponent("/profile")}`);
                return;
            }

            setUser(currentUser);
            setIsLoading(false);
        };

        loadUser();
    }, [router]);

    if (isLoading || !user) {
        return <Loader />;
    }

    return <Profile user={user} onUserChange={setUser} />;
}
