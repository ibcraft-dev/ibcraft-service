"use client";

import { createContext, useContext, useEffect, useState } from "react";
import Alert from "./succesAlert";

type Notice = { message: string; color: "green" | "red" };
type Alerts = { setAlert: (message: string, color: Notice["color"]) => void };
const AlertContext = createContext<Alerts | undefined>(undefined);

export function AlertProvider({ children }: { children: React.ReactNode }) {
    const [notice, setNotice] = useState<Notice>();
    useEffect(() => {
        if (!notice) return;
        const timer = window.setTimeout(() => setNotice(undefined), 5000);
        return () => window.clearTimeout(timer);
    }, [notice]);

    return (
        <AlertContext.Provider value={{ setAlert: (message, color) => setNotice({ message, color }) }}>
            {children}
            <Alert Success={!!notice} Color={notice?.color}>
                {notice?.message}
            </Alert>
        </AlertContext.Provider>
    );
}

export function useAlert() {
    const context = useContext(AlertContext);
    if (!context) throw new Error("useAlert requires AlertProvider");
    return context;
}
