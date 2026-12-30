"use client";

import { FormEvent, useEffect, useState } from "react";
import { useRouter } from "next/navigation";
import Loader from "@components/Loader";
import TelegramLogin from "@components/Auth/TelegramLogin";
import PrivacyNotice from "@components/PrivacyNotice";
import { fetchAdminLogin, fetchAdminMe } from "@hooks/hookAdmin";
import { discordAuth, googleAuth } from "@hooks/hookUser";
import style from "./adminLogin.module.css";

const getAdminReturnUrl = () => window.location.origin + "/admin/home";

export default function AdminLoginPage() {
    const router = useRouter();
    const [email, setEmail] = useState("");
    const [password, setPassword] = useState("");
    const [message, setMessage] = useState<string | null>(null);
    const [isLoading, setIsLoading] = useState(true);
    const [isSubmitting, setIsSubmitting] = useState(false);

    useEffect(() => {
        const checkAdmin = async () => {
            const response = await fetchAdminMe();

            if (response.status === 200) {
                router.replace("/admin/home");
                return;
            }

            setIsLoading(false);
        };

        checkAdmin();
    }, [router]);


    const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
        event.preventDefault();
        setMessage(null);
        setIsSubmitting(true);

        const response = await fetchAdminLogin({ email, password });

        if (response.status === 200) {
            router.replace("/admin/home");
            return;
        }

        if (response.status === 403) {
            setMessage("У этого аккаунта нет прав администратора или модератора.");
        } else {
            setMessage("Неверный email или пароль.");
        }

        setIsSubmitting(false);
    };

    if (isLoading) {
        return <Loader />;
    }

    return (
        <main className={style.page}>
            <section className={style.panel}>
                <div className={style.header}>
                    <span>IB-Craft Admin</span>
                    <h1>Вход в админку</h1>
                </div>

                <PrivacyNotice />
                <form className={style.form} onSubmit={handleSubmit}>
                    <div className={style.field}>
                        <label htmlFor="admin-email">Email</label>
                        <input
                            id="admin-email"
                            type="email"
                            value={email}
                            autoComplete="email"
                            onChange={(event) => setEmail(event.target.value)}
                            required
                        />
                    </div>

                    <div className={style.field}>
                        <label htmlFor="admin-password">Пароль</label>
                        <input
                            id="admin-password"
                            type="password"
                            value={password}
                            autoComplete="current-password"
                            onChange={(event) => setPassword(event.target.value)}
                            required
                        />
                    </div>

                    {message ? (
                        <p role="alert" className={style.message}>
                            {message}
                        </p>
                    ) : null}

                    <button className={style.button} type="submit" disabled={isSubmitting}>
                        {isSubmitting ? "Проверяю..." : "Войти"}
                    </button>
                </form>

                <div className={style.oauthBlock}>
                    <span>Войти через сервис</span>
                    <button
                        type="button"
                        className={style.oauthButton}
                        onClick={() => googleAuth(getAdminReturnUrl())}
                    >
                        Google
                    </button>
                    <button
                        type="button"
                        className={style.oauthButton}
                        onClick={() => discordAuth(getAdminReturnUrl())}
                    >
                        Discord
                    </button>
                    <TelegramLogin className={style.telegramWidget} returnUrl={getAdminReturnUrl} radius={8} />
                </div>
            </section>
        </main>
    );
}
