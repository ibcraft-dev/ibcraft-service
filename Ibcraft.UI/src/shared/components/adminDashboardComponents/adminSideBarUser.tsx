"use client";

import { type FormEvent, useState } from "react";
import { KeyRound, Save, UserRound } from "lucide-react";
import { type AdminManagedUser, updateAdminUser, updateAdminUserPassword } from "@hooks/hookAdmin";
import Modal from "../Modal";
import PlayerAvatar from "../PlayerAvatar";
import { adminDate } from "./adminDate";
import styles from "./UserSidebar.module.css";

type Props = {
    onClose: () => void;
    user: AdminManagedUser;
    onUserUpdate: (user: AdminManagedUser) => void;
};

function errorFor(status: number) {
    if (status === 401) return "Сессия истекла. Войдите снова.";
    if (status === 403) return "Недостаточно прав для этого изменения. Обновите список пользователей.";
    if (status === 404) return "Пользователь не найден.";
    if (status === 400) return "Проверьте введённые данные. Возможно, значение уже используется.";
    return "Изменения не сохранены. Повторите попытку позже.";
}

export default function AdminSideBarUser({ onClose, user, onUserUpdate }: Props) {
    const [nickname, setNickname] = useState(user.minecraftUsername ?? "");
    const [email, setEmail] = useState(user.email);
    const [role, setRole] = useState(user.role);
    const [password, setPassword] = useState("");
    const [confirmPassword, setConfirmPassword] = useState("");
    const [isSaving, setIsSaving] = useState(false);
    const [isPasswordSaving, setIsPasswordSaving] = useState(false);
    const [message, setMessage] = useState("");
    const [passwordMessage, setPasswordMessage] = useState("");
    const { canEdit, canChangeRole } = user.permissions;
    const canEditEmail = user.permissions.canEditEmail ?? canChangeRole;
    const canResetPassword = user.permissions.canResetPassword ?? canChangeRole;
    const canEditNickname = user.canEditNickname ?? (canEdit && canChangeRole);

    async function handleSubmit(event: FormEvent<HTMLFormElement>) {
        event.preventDefault();
        if (!canEdit || !(canEditNickname || canEditEmail || canChangeRole) || isSaving) return;
        setIsSaving(true);
        setMessage("");
        const response = await updateAdminUser(user.id, {
            nickname,
            email,
            ...(canChangeRole && role !== user.role ? { role } : {}),
        });
        if (response.data) {
            onUserUpdate(response.data);
            setNickname(response.data.minecraftUsername ?? "");
            setEmail(response.data.email);
            setRole(response.data.role);
            setMessage("Изменения сохранены.");
        } else {
            setMessage(errorFor(response.status));
        }
        setIsSaving(false);
    }

    async function handlePasswordSubmit(event: FormEvent<HTMLFormElement>) {
        event.preventDefault();
        if (!canResetPassword || isPasswordSaving) return;
        if (!password || password !== confirmPassword) {
            setPasswordMessage("Пароли должны совпадать.");
            return;
        }
        setPasswordMessage("");
        setIsPasswordSaving(true);
        const response = await updateAdminUserPassword(user.id, password, confirmPassword);
        if (response.status >= 200 && response.status < 300) {
            setPassword("");
            setConfirmPassword("");
            setPasswordMessage("Пароль обновлён.");
        } else {
            setPasswordMessage(
                response.status === 400 ? "Пароль не соответствует требованиям." : errorFor(response.status),
            );
        }
        setIsPasswordSaving(false);
    }

    return (
        <Modal isOpen onClose={onClose} label="Карточка пользователя" className={styles.sidebar} side="right">
            <header className={styles.header}>
                <PlayerAvatar minecraftUsername={user.minecraftUsername} avatarIco={user.avatarIco} size={52} />
                <div>
                    <h2>{user.username}</h2>
                    <p>ID {user.id}</p>
                </div>
            </header>
            <form className={styles.section} onSubmit={handleSubmit}>
                <h3>
                    <UserRound size={18} />
                    Основные данные
                </h3>
                <label>
                    Ник игрока
                    <input
                        value={nickname}
                        maxLength={16}
                        required={!!user.minecraftUsername}
                        disabled={!canEditNickname}
                        onChange={(event) => setNickname(event.target.value)}
                    />
                    {user.nicknameIdentityLinked ? <small>Ник связан с игровым UUID; изменение требует отдельного безопасного переноса.</small> :
                        canEdit && !canEditNickname && <small>Свой ник можно изменить в настройках профиля до одобрения заявки.</small>}
                </label>
                <label>
                    Email
                    <input
                        value={email}
                        required={canEditEmail}
                        disabled={!canEditEmail}
                        onChange={(event) => setEmail(event.target.value)}
                        type="email"
                    />
                </label>
                <div className={styles.created}>
                    Дата создания <strong>{adminDate(user.createdAt)}</strong>
                </div>
                <label>
                    Роль
                    <select
                        value={role}
                        disabled={!canChangeRole}
                        onChange={(event) => setRole(event.target.value)}
                    >
                        <option value="User">Пользователь</option>
                        <option value="Moderator">Модератор</option>
                        <option value="SeniorModerator">Старший модератор</option>
                        <option value="Admin">Администратор</option>
                    </select>
                </label>
                {!canEditEmail && canEdit && <small>Email относится к данным входа; изменить его может только администратор.</small>}
                {!canChangeRole && (
                    <p>
                        {canEdit
                            ? "Для этого аккаунта смена роли недоступна."
                            : "Аккаунт доступен только для просмотра."}
                    </p>
                )}
                {message && <p role="status">{message}</p>}
                {canEdit && (canEditNickname || canEditEmail || canChangeRole) && (
                    <button className={styles.apply} type="submit" disabled={isSaving}>
                        <Save size={17} />
                        {isSaving ? "Сохранение…" : "Применить"}
                    </button>
                )}
            </form>
            {canResetPassword && (
                <form className={styles.section} onSubmit={handlePasswordSubmit}>
                    <h3>
                        <KeyRound size={18} />
                        Обновление пароля
                    </h3>
                    <label>
                        Новый пароль
                        <input
                            value={password}
                            required
                            autoComplete="new-password"
                            onChange={(event) => setPassword(event.target.value)}
                            type="password"
                        />
                    </label>
                    <label>
                        Повтор пароля
                        <input
                            value={confirmPassword}
                            required
                            autoComplete="new-password"
                            onChange={(event) => setConfirmPassword(event.target.value)}
                            type="password"
                        />
                    </label>
                    {passwordMessage && <p role="status">{passwordMessage}</p>}
                    <button type="submit" disabled={isPasswordSaving} className={styles.apply}>
                        <KeyRound size={17} />
                        {isPasswordSaving ? "Обновление…" : "Обновить"}
                    </button>
                </form>
            )}
        </Modal>
    );
}
