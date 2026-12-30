"use client";

import { ArrowLeft, Check, Copy } from "lucide-react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { useEffect, useState } from "react";
import Loader from "@components/Loader";
import { User } from "@hooks/IUser";
import { fetchUser } from "@hooks/hookUser";
import { useStatus } from "@hooks/useStatus";
import ProfileAvatar from "../ProfileAvatar";
import NicknameEditor from "../NicknameEditor";
import Connections from "./Connections";
import style from "./settings.module.css";

const statuses: Record<string, string> = {
    Approved: "Одобрена", Pending: "На рассмотрении", Reject: "Отклонена",
    Rejected: "Отклонена", Unfiled: "Не подана",
};

function Details({ user, update }: { user: User; update: (user: User) => void }) {
    const status = useStatus(user.id ?? "");
    const [copy, setCopy] = useState("");
    const date = user.createdAt ? new Date(user.createdAt) : null;
    const created = date && Number.isFinite(date.getTime()) && date.getUTCFullYear() > 1
        ? date.toLocaleString("ru-RU", { dateStyle: "long", timeStyle: "short" }) : "Неизвестно";

    const copyId = async () => {
        if (!user.id) return;
        try {
            await navigator.clipboard.writeText(user.id);
            setCopy("ID скопирован");
        } catch {
            setCopy("Выделите и скопируйте ID вручную");
        }
    };

    return (
        <section className={style.details} aria-label="Данные аккаунта">
            <div className={style.identity}>
                <ProfileAvatar user={user} onUserChange={update} />
                <h2>{user.name || "Игрок IB-Craft"}</h2>
            </div>
            <dl>
                <dt>Проходка</dt>
                <dd>{status === null ? "Проверяем…" : statuses[status] ?? "Статус недоступен"}</dd>
                <dt>Дата регистрации</dt>
                <dd>{created}</dd>
                {user.id && <>
                    <dt>ID аккаунта</dt>
                    <dd className={style.id}>
                        <code>{user.id}</code>
                        <button type="button" onClick={copyId} aria-label="Скопировать ID аккаунта">
                            {copy === "ID скопирован" ? <Check size={18} /> : <Copy size={18} />}
                        </button>
                    </dd>
                </>}
            </dl>
            <span role="status">{copy}</span>
        </section>
    );
}

export default function ProfileSettings() {
    const router = useRouter();
    const [user, setUser] = useState<User | null>(null);
    const [saved, setSaved] = useState(false);
    useEffect(() => {
        let active = true;
        void fetchUser().then((current: User | null) => {
            if (!active) return;
            if (current) setUser(current);
            else router.replace("/auth/login");
        });
        return () => { active = false; };
    }, [router]);

    if (!user) return <Loader />;
    return (
        <main className={style.page}>
            <Link className={style.back} href="/profile"><ArrowLeft size={18} /> Личный кабинет</Link>
            <h1>Настройки профиля</h1>
            <div className={style.layout}>
                <Details user={user} update={setUser} />
                <div className={style.controls}>
                    <section className={style.nickname}>
                        <h2>Никнейм в Minecraft</h2>
                        {user.canEditNickname ? <>
                            <p>До одобрения заявки ник можно менять. От 3 до 16 символов, латиница, цифры и знак подчёркивания.</p>
                            <NicknameEditor initial={user.name ?? ""} onSaved={(name) => {
                                setUser({ ...user, name, minecraftUsername: name, requiresNickname: false });
                                setSaved(true);
                            }} />
                            {saved && <span role="status">Никнейм сохранён</span>}
                        </> : <p>Заявка одобрена. Чтобы изменить никнейм, обратитесь к администрации.</p>}
                    </section>
                    <Connections />
                </div>
            </div>
        </main>
    );
}
