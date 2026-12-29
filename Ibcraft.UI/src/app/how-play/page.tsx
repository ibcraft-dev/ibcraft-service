"use client";

import Link from "next/link";
import { usePublicSiteSettings } from "@hooks/useMinecraftVersion";
import style from "./howplay.module.css";

export default function HowPlaying() {
    const { minecraftVersion: version, modpackUrl } = usePublicSiteSettings();
    return (
        <main className={"container " + style.page}>
            <h1>Как начать играть</h1>
            <ol className={style.steps}>
                <li>
                    <h2>Познакомьтесь с сервером</h2>
                    <p>Прочитайте правила общения и игры на IB-Craft до заполнения анкеты.</p>
                    <Link href="/rule">Правила сервера →</Link>
                </li>
                <li>
                    <h2>Получите проходку</h2>
                    <p>
                        Войдите в профиль, укажите никнейм и отправьте анкету. В профиле можно проверить её статус.
                    </p>
                    <Link href="/profile/get-pass">Получить проходку →</Link>
                </li>
                <li>
                    <h2>Подключитесь к игре</h2>
                    <p>
                        После одобрения запустите Minecraft <strong>{version}</strong>. Добавьте сервер по адресу{" "}
                        <strong>mc.ibcraft.ru</strong>. Сборка модов необязательна.
                    </p>
                    <a href={modpackUrl}>Скачать сборку →</a>
                </li>
            </ol>
            <Link href="/#faq">Частые вопросы →</Link>
        </main>
    );
}
