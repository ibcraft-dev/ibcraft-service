"use client";

import { FormEvent, useEffect, useState } from "react";
import { fetchSocialSettings, updateSocialSettings } from "@hooks/hookAdmin";
import { DEFAULT_MINECRAFT_VERSION, MINECRAFT_VERSION_PATTERN, DEFAULT_MODPACK_URL, isSafeModpackUrl, usePublicSiteSettings } from "@hooks/useMinecraftVersion";
import style from "./adminSettings.module.css";

function settingsError(status: number) {
    if (status === 400) return "Проверьте формат ссылок, URL сборки и версии Minecraft.";
    if (status === 401) return "Сессия истекла. Войдите в админку снова.";
    if (status === 403) return "Недостаточно прав для управления настройками.";
    return "Сервер недоступен или вернул ошибку. Повторите попытку позже.";
}

export default function AdminSettingsPanel() {
    const { applySettings } = usePublicSiteSettings();
    const [useSkinHeads, setUseSkinHeads] = useState(true);
    const [telegramUrl, setTelegramUrl] = useState("/telegram");
    const [discordUrl, setDiscordUrl] = useState("/discord");
    const [minecraftVersion, setMinecraftVersion] = useState(DEFAULT_MINECRAFT_VERSION);
    const [modpackUrl, setModpackUrl] = useState(DEFAULT_MODPACK_URL);
    const [isLoaded, setIsLoaded] = useState(false);
    const [error, setError] = useState("");
    const [message, setMessage] = useState("");
    const [isSaving, setIsSaving] = useState(false);

    useEffect(() => {
        const loadSettings = async () => {
            const response = await fetchSocialSettings();
            if (response.status === 200 && response.data) {
                setTelegramUrl(response.data.telegramUrl);
                setDiscordUrl(response.data.discordUrl);
                setMinecraftVersion(response.data.minecraftVersion || DEFAULT_MINECRAFT_VERSION);
                setModpackUrl(response.data.modpackUrl || DEFAULT_MODPACK_URL);
                setUseSkinHeads(response.data.useSkinHeads !== false);
                setIsLoaded(true);
            } else {
                setError(settingsError(response.status));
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

        if (!MINECRAFT_VERSION_PATTERN.test(minecraftVersion.trim())) {
            setError("Укажите корректную версию Minecraft, например 26.2 или 1.21.11.");
            return;
        }

        if (!isSafeModpackUrl(modpackUrl.trim())) {
            setError("Укажите полный HTTP или HTTPS URL сборки без учётных данных.");
            return;
        }

        setIsSaving(true);
        const response = await updateSocialSettings({
            telegramUrl: telegramUrl.trim(),
            discordUrl: discordUrl.trim(),
            minecraftVersion: minecraftVersion.trim(),
            modpackUrl: modpackUrl.trim(),
            useSkinHeads,
        });
        setIsSaving(false);

        if (response.status !== 200 || !response.data) {
            setError(settingsError(response.status));
            return;
        }

        setMinecraftVersion(response.data.minecraftVersion || minecraftVersion.trim());
        setModpackUrl(response.data.modpackUrl || modpackUrl.trim());
        setUseSkinHeads(response.data.useSkinHeads !== false);
        applySettings(response.data);
        setMessage("Настройки сохранены.");
    };

    return (
        <section className={style.page}>
            <header className={style.header}>
                <span className={style.kicker}>Админ-панель</span>
                <h1>Настройки</h1>
                <p>Сообщества, версия Minecraft, сборка и аватарки.</p>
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
                        disabled={!isLoaded || isSaving}
                        value={telegramUrl}
                        onChange={(event) => setTelegramUrl(event.target.value)}
                        placeholder="https://t.me/ibcraft"
                        type="text"
                    />
                    <small>Укажите полный адрес или внутренний путь сайта.</small>
                </label>

                <label className={style.field}>
                    <span>Ссылка на Discord</span>
                    <input
                        disabled={!isLoaded || isSaving}
                        value={discordUrl}
                        onChange={(event) => setDiscordUrl(event.target.value)}
                        placeholder="https://discord.gg/example"
                        type="text"
                    />
                    <small>Эта ссылка появится на кнопке Discord в шапке сайта.</small>
                </label>

                <label className={style.field}>
                    <span>Версия Minecraft</span>
                    <input
                        disabled={!isLoaded || isSaving}
                        value={minecraftVersion}
                        onChange={(event) => setMinecraftVersion(event.target.value)}
                        placeholder="26.2"
                        maxLength={32}
                        type="text"
                        required
                    />
                    <small>Эта версия будет отображаться на главной странице и в ответах на частые вопросы.</small>
                </label>

                <label className={style.field}>
                    <span>URL сборки</span>
                    <input
                        disabled={!isLoaded || isSaving}
                        value={modpackUrl}
                        onChange={(event) => setModpackUrl(event.target.value)}
                        placeholder={DEFAULT_MODPACK_URL}
                        maxLength={2048}
                        type="url"
                        required
                    />
                    <small>Адрес загрузки клиентской сборки. Используется в кнопках скачивания на сайте.</small>
                </label>

                <div className={style.avatarMode}>
                    <label className={style.switchRow}>
                        <span>Использовать головы скина вместо аватарок</span>
                        <input
                            type="checkbox"
                            role="switch"
                            aria-describedby="avatar-mode-help"
                            checked={useSkinHeads}
                            disabled={!isLoaded || isSaving}
                            onChange={event => {
                                setUseSkinHeads(event.target.checked);
                                setMessage("");
                            }}
                        />
                    </label>
                    <p id="avatar-mode-help">
                        {useSkinHeads
                            ? "На сайте и в админке показываются головы по игровому нику. Загруженные аватарки сохранятся."
                            : "Игроки могут менять аватарки в личном кабинете. Эти же картинки видны в админке и заявках."}
                    </p>
                </div>

                {error && (
                    <p role="alert" className={style.error}>
                        {error}
                    </p>
                )}
                {message && (
                    <p role="status" className={style.success}>
                        {message}
                    </p>
                )}

                <button className={style.submit} type="submit" disabled={isSaving || !isLoaded}>
                    {isSaving ? "Сохранение..." : "Сохранить изменения"}
                </button>
            </form>
        </section>
    );
}
