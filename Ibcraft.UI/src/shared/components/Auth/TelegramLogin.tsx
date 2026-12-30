"use client";

import { useEffect, useRef } from "react";

type TelegramData = Record<string, string | number>;
declare global {
    interface Window {
        ibcraftTelegram?: (user: TelegramData) => void;
    }
}

export default function TelegramLogin({ className, returnUrl, radius = 20 }: {
    className: string;
    returnUrl: () => string;
    radius?: number;
}) {
    const widget = useRef<HTMLDivElement>(null);
    useEffect(() => {
        const bot = process.env.NEXT_PUBLIC_TELEGRAM_BOT_USERNAME;
        const element = widget.current;
        if (!element || !bot) return;

        const controller = new AbortController();
        window.ibcraftTelegram = async (user) => {
            try {
                const response = await fetch("/api/auth/telegram/challenge", {
                    signal: controller.signal, cache: "no-store",
                });
                if (!response.ok) throw new Error();
                const { csrf } = await response.json();
                if (!csrf || controller.signal.aborted) return;
                const form = document.createElement("form");
                form.method = "post";
                form.action = "/api/auth/telegram/callback";
                const fields = { ...user, returnUrl: returnUrl(), __RequestVerificationToken: csrf };
                for (const [name, value] of Object.entries(fields)) {
                    if (value == null) continue;
                    const field = document.createElement("input");
                    field.type = "hidden";
                    field.name = name;
                    field.value = String(value);
                    form.appendChild(field);
                }
                document.body.appendChild(form);
                form.submit();
            } catch {
                if (!controller.signal.aborted) window.location.assign("/auth/login?error=telegram_auth_failed");
            }
        };

        const script = document.createElement("script");
        script.src = "https://telegram.org/js/telegram-widget.js?22";
        script.async = true;
        script.setAttribute("data-telegram-login", bot);
        script.setAttribute("data-size", "large");
        script.setAttribute("data-radius", String(radius));
        script.setAttribute("data-userpic", "false");
        script.setAttribute("data-onauth", "window.ibcraftTelegram(user)");
        element.replaceChildren(script);
        return () => {
            controller.abort();
            delete window.ibcraftTelegram;
            element.replaceChildren();
        };
    }, [radius, returnUrl]);

    return <div className={className} ref={widget} />;
}
