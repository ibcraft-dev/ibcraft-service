"use client";

import { FormEvent, useState } from "react";
import { fetchUpdateNikname } from "@hooks/hookUser";
import style from "./profile.module.css";

export default function NicknameEditor({ initial = "", onSaved, focus = false }: {
    initial?: string;
    onSaved: (name: string) => void;
    focus?: boolean;
}) {
    const [nickname, setNickname] = useState(initial);
    const [message, setMessage] = useState<string | null>(null);
    const [isSaving, setIsSaving] = useState(false);
    const [locked, setLocked] = useState(false);

    const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
        event.preventDefault();
        const nextNickname = nickname.trim();

        if (!/^[A-Za-z0-9_]{3,16}$/.test(nextNickname)) {
            setMessage("Ник Minecraft: 3–16 символов, латиница, цифры и нижнее подчеркивание.");
            return;
        }

        setIsSaving(true);
        setMessage(null);

        const response = await fetchUpdateNikname({ newNikname: nextNickname });

        if (response.status === 200) {
            onSaved(nextNickname);
            setIsSaving(false);
            return;
        }

        if (response.status === 403) {
            setLocked(true);
            setMessage("Заявка уже одобрена. Чтобы сменить ник, обратитесь к администрации.");
        } else if (response.status === 409) {
            setMessage("Такой никнейм уже занят.");
        } else {
            setMessage(response.status === 401 ? "Войдите в аккаунт заново." : "Не удалось сохранить никнейм.");
        }

        setIsSaving(false);
    };

    return (
        <form className={style.modalForm} onSubmit={handleSubmit}>
            <input
                value={nickname}
                type="text"
                aria-label="Никнейм в Minecraft"
                placeholder="Например, Dragofox"
                maxLength={16}
                autoFocus={focus}
                autoCapitalize="none"
                spellCheck={false}
                autoComplete="off"
                disabled={isSaving || locked}
                onChange={(event) => setNickname(event.target.value)}
            />
            {message && <p role="alert" className={style.formMessage}>{message}</p>}
            <button type="submit" className={style.primaryButton}
                disabled={isSaving || locked || nickname.trim() === initial}>
                {isSaving ? "Сохраняю…" : "Сохранить никнейм"}
            </button>
        </form>
    );
}
