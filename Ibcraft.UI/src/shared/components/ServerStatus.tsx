"use client";

import { useEffect, useState } from "react";
import { X } from "lucide-react";
import api from "@/shared/api/api";
import style from "./ServerStatus.module.css";

export type Snapshot = {
    status: "online" | "offline" | "error";
    online: number | null;
    max: number | null;
    checkedAt: string;
};

export function StatusLine({ value }: { value?: Snapshot }) {
    const valid = (count: number | null) => count != null && Number.isInteger(count) && count >= 0;
    const state = !value ? "pending" : value.status === "offline" ? "offline" :
        value.status === "online" && valid(value.online) && valid(value.max) ? "online" : "error";
    return (
        <span role="status" aria-atomic="true" data-state={state} className={style.line}>
            {state === "error" ? <X aria-hidden="true" size={17} strokeWidth={3} /> : <i aria-hidden="true" />}
            {state === "online" ? `Online · ${value?.online}/${value?.max}` :
                state === "offline" ? "Offline" : state === "error" ? "ERROR" : "Проверяем…"}
        </span>
    );
}

export default function ServerStatus() {
    const [value, setValue] = useState<Snapshot>();
    useEffect(() => {
        const controller = new AbortController();
        let last = 0;
        let busy = false;
        const refresh = async () => {
            if (document.hidden || busy || Date.now() - last < 10000) return;
            busy = true;
            last = Date.now();
            try {
                const response = await api.get<Snapshot>("/api/site/status", {
                    signal: controller.signal, timeout: 6000,
                });
                if (!controller.signal.aborted && response.data) setValue(response.data);
            } catch {
                if (!controller.signal.aborted)
                    setValue({ status: "error", online: null, max: null, checkedAt: "" });
            } finally {
                busy = false;
            }
        };
        void refresh();
        const timer = window.setInterval(refresh, 120000);
        document.addEventListener("visibilitychange", refresh);
        return () => {
            controller.abort();
            window.clearInterval(timer);
            document.removeEventListener("visibilitychange", refresh);
        };
    }, []);
    return <StatusLine value={value} />;
}
