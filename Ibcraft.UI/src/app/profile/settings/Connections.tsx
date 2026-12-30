"use client";

import { useEffect, useState } from "react";
import Modal from "@components/Modal";
import profile from "../profile.module.css";
import style from "./settings.module.css";

type Provider = { name: "Google" | "Discord" | "Telegram"; linked: boolean; enabled: boolean };
type ConnectionsData = {
    providers: Provider[];
    hasPassword: boolean;
    canSignInWithPassword: boolean;
    csrf: string;
};

const feedback: Record<string, string> = {
    linked: "Способ входа подключён. На других устройствах потребуется войти заново.",
    unlinked: "Способ входа отключён. На других устройствах потребуется войти заново.",
    expired: "Подтверждение истекло или прервалось. Начните заново.",
    proof: "Вход не подтверждён. Используйте способ, уже привязанный к этому профилю.",
    conflict: "Этот аккаунт уже привязан к другому профилю.",
    changed: "Список способов входа изменился. Проверьте его перед повторной попыткой.",
    unavailable: "Сейчас изменить этот способ входа нельзя.",
    no_backup: "Сначала подключите ещё один доступный способ входа.",
};

function proofs(data: ConnectionsData, target: Provider): string[] {
    const methods: string[] = data.providers
        .filter(p => p.enabled && p.linked && p.name !== target.name)
        .map(p => p.name);
    if (target.linked ? data.canSignInWithPassword : data.hasPassword) methods.push("Password");
    return methods;
}

function Confirmation({ data, target, close }: { data: ConnectionsData; target: Provider; close: () => void }) {
    const options = proofs(data, target);
    const [proof, setProof] = useState(options[0]);
    const title = (target.linked ? "Отвязать " : "Привязать ") + target.name;
    const method = (name: string) => name === "Password" ? "Пароль" : name;
    return (
        <Modal isOpen label={title} onClose={close}>
            <form className={profile.modalForm + " " + style.confirm} method="post" action="/api/auth/connections/start">
                <h2>{title}?</h2>
                <p>{target.linked
                    ? "После подтверждения вход через " + target.name + " станет недоступен."
                    : "Подтвердите текущий способ входа, затем выберите свой аккаунт " + target.name + "."}</p>
                <p>На это есть 5 минут. После изменения остальные сеансы завершатся.</p>
                <input type="hidden" name="__RequestVerificationToken" value={data.csrf} />
                <input type="hidden" name="target" value={target.name} />
                <input type="hidden" name="action" value={target.linked ? "unlink" : "link"} />
                {options.length > 1 ? (
                    <label>Подтвердить вход через
                        <select name="proof" value={proof} onChange={e => setProof(e.target.value)}>
                            {options.map(name => <option key={name} value={name}>{method(name)}</option>)}
                        </select>
                    </label>
                ) : <input type="hidden" name="proof" value={proof} />}
                {proof === "Password" && <label>Текущий пароль
                    <input required maxLength={256} type="password" name="password" autoComplete="current-password" />
                </label>}
                <button className={profile.primaryButton} type="submit" name="confirm" value="yes">
                    {proof === "Password" ? title : "Подтвердить через " + proof}
                </button>
                <button type="button" className={profile.ghostButton} onClick={close}>Отмена</button>
            </form>
        </Modal>
    );
}

export default function Connections() {
    const [data, setData] = useState<ConnectionsData | null>(null);
    const [target, setTarget] = useState<Provider | null>(null);
    const [message, setMessage] = useState("");
    const [failed, setFailed] = useState(false);

    useEffect(() => {
        const controller = new AbortController();
        const code = new URLSearchParams(window.location.search).get("connection");
        if (code && Object.hasOwn(feedback, code)) setMessage(feedback[code]);
        void fetch("/api/auth/connections", { cache: "no-store", signal: controller.signal })
            .then(response => response.ok ? response.json() : Promise.reject())
            .then(setData)
            .catch(() => { if (!controller.signal.aborted) setFailed(true); });
        return () => controller.abort();
    }, []);

    return (
        <section>
            <h2>Способы входа</h2>
            <p>Подключите второй аккаунт для входа в этот же профиль. Почта, ник и анкета сохранятся.</p>
            {message && <p className={style.message} role="status">{message}</p>}
            {failed && <p role="alert">Не удалось получить список. Обновите страницу или войдите заново.</p>}
            {!data && !failed && <p role="status">Проверяем подключения…</p>}
            {data?.hasPassword && <p>{data.canSignInWithPassword
                ? "Вход по паролю доступен в панели управления."
                : "Пароль задан. Им можно подтвердить привязку."}</p>}
            {data?.providers.map(provider => {
                const { name, linked, enabled } = provider;
                const reason = !enabled
                    ? (name === "Telegram" ? "Управление привязкой Telegram пока недоступно." : "Вход временно недоступен.")
                    : !proofs(data, provider).length
                        ? (linked ? "Нужен ещё один способ входа." : "Нет доступного способа подтверждения.")
                        : null;
                return (
                    <div key={name} className={style.provider}>
                        <i className={"bx bxl-" + name.toLowerCase()} aria-hidden />
                        <div>
                            <h3>{name}</h3>
                            <span>{linked ? "Подключён" : "Не подключён"}</span>
                            {reason && <small>{reason}</small>}
                        </div>
                        <button type="button" disabled={!!reason} className={linked ? profile.ghostButton : profile.secondaryButton}
                            aria-label={(linked ? "Отвязать " : "Привязать ") + name}
                            onClick={() => setTarget(provider)}>
                            {linked ? "Отвязать" : "Привязать"}
                        </button>
                    </div>
                );
            })}
            {target && data && <Confirmation data={data} target={target} close={() => setTarget(null)} />}
        </section>
    );
}
