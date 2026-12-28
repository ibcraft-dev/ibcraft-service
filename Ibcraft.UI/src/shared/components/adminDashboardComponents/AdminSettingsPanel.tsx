"use client";

import { FormEvent, useEffect, useState } from "react";
import { fetchSocialSettings, updateSocialSettings } from "@hooks/hookAdmin";
import style from "./adminSettings.module.css";

export default function AdminSettingsPanel() {
    const [telegramUrl, setTelegramUrl] = useState("/telegram");
    const [discordUrl, setDiscordUrl] = useState("/discord");
    const [error, setError] = useState("");
    const [message, setMessage] = useState("");
    const [isSaving, setIsSaving] = useState(false);

    useEffect(() => {
        const loadSettings = async () => {
            const response = await fetchSocialSettings();
            if (response.status === 200 && response.data) {
                setTelegramUrl(response.data.telegramUrl);
                setDiscordUrl(response.data.discordUrl);
            } else {
                setError("Не удалось загрузить настройки.");
            }
        };

        loadSettings();
    }, []);

    const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
        event.preventDefault();
        setError("");
        setMessage("");

        if (!telegramUrl.trim() || !discordUrl.trim()) {
            setError("Заполните обе ссылки.");
            return;
        }

        setIsSaving(true);
        const response = await updateSocialSettings({
            telegramUrl: telegramUrl.trim(),
            discordUrl: discordUrl.trim(),
        });
        setIsSaving(false);

        if (response.status !== 200) {
            setError("Ссылка должна начинаться с http://, https:// или /.");
            return;
        }

        setMessage("Ссылки сохранены.");
    };

    return (
        <section className={style.page}>
            <header className={style.header}>
                <span className={style.kicker}>Админ-панель</span>
                <h1>Настройки</h1>
                <p>Общие ссылки, которые используются в кнопках социальных сетей в шапке сайта.</p>
            </header>

            <form className={style.card} onSubmit={handleSubmit}>
                <div className={style.cardHeader}>
                    <div>
                        <h2>Общие</h2>
                        <p>Изменения применятся после сохранения и будут видны всем посетителям.</p>
                    </div>
                </div>

                <label className={style.field}>
                    <span>Ссылка на Telegram</span>
                    <input
                        value={telegramUrl}
                        onChange={(event) => setTelegramUrl(event.target.value)}
                        placeholder="https://t.me/ibcraft"
                        type="text"
                    />
                    <small>Можно указать полный https:// адрес или внутренний путь сайта.</small>
                </label>

                <label className={style.field}>
                    <span>Ссылка на Discord</span>
                    <input
                        value={discordUrl}
                        onChange={(event) => setDiscordUrl(event.target.value)}
                        placeholder="https://discord.gg/example"
                        type="text"
                    />
                    <small>Эта ссылка появится на кнопке Discord в шапке сайта.</small>
                </label>

                {error && <p className={style.error}>{error}</p>}
                {message && <p className={style.success}>{message}</p>}

                <button className={style.submit} type="submit" disabled={isSaving}>
                    {isSaving ? "Сохранение..." : "Сохранить изменения"}
                </button>
            </form>
        </section>
    );
}
