"use client";

import { ChangeEvent, FormEvent, useEffect, useState } from "react";
import Image from "next/image";
import { Camera } from "lucide-react";
import PlayerAvatar from "@components/PlayerAvatar";
import PrivacyNotice from "@components/PrivacyNotice";
import Modal from "@components/Modal";
import { fetchUpdateUserAvatar, fetchUser } from "@hooks/hookUser";
import { User } from "@hooks/IUser";
import { usePublicSiteSettings } from "@hooks/useMinecraftVersion";
import style from "./profile.module.css";

export default function ProfileAvatar({ user, onUserChange }: { user: User; onUserChange: (user: User) => void }) {
    const [isAvatarModalOpen, setIsAvatarModalOpen] = useState(false);
    const [avatarMessage, setAvatarMessage] = useState<string | null>(null);
    const [isSaving, setIsSaving] = useState(false);
    const [preview, setPreview] = useState<string | null>(null);
    const [file, setFile] = useState<File | null>(null);
    const { useSkinHeads, refreshSettings } = usePublicSiteSettings();
    const canUpload = useSkinHeads === false;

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

    const refreshUser = async () => {
        const freshUser = await fetchUser();
        if (freshUser) onUserChange(freshUser);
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

    return (
        <>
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
        </>
    );
}
