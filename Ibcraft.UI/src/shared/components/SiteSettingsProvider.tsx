"use client";

import { useCallback, useEffect, useRef, useState, type ReactNode } from "react";
import { usePathname } from "next/navigation";
import { fetchPublicSiteSettings } from "@hooks/hookAdmin";
import {
    DEFAULT_MINECRAFT_VERSION,
    DEFAULT_MODPACK_URL,
    isSafeModpackUrl,
    MINECRAFT_VERSION_PATTERN,
    SiteSettingsContext,
    type PublicSettings,
} from "@hooks/useMinecraftVersion";

// One request per refresh for the whole site, including large admin tables.
export default function SiteSettingsProvider({ children }: { children: ReactNode }) {
    const path = usePathname();
    const request = useRef(0);
    const channel = useRef<BroadcastChannel | null>(null);
    const [settings, setSettings] = useState<PublicSettings>({
        minecraftVersion: DEFAULT_MINECRAFT_VERSION,
        modpackUrl: DEFAULT_MODPACK_URL,
        telegramUrl: "/telegram",
        discordUrl: "/discord",
        // Avoid requesting a skin or offering an upload before the mode is known.
        useSkinHeads: undefined,
    });

    const acceptSettings = useCallback((next: PublicSettings) => {
        // Ignore earlier GET responses that arrive after a successful admin PUT.
        request.current++;
        setSettings(previous => ({
            telegramUrl: next.telegramUrl || previous.telegramUrl,
            discordUrl: next.discordUrl || previous.discordUrl,
            minecraftVersion: MINECRAFT_VERSION_PATTERN.test(next.minecraftVersion)
                ? next.minecraftVersion : previous.minecraftVersion,
            modpackUrl: isSafeModpackUrl(next.modpackUrl) ? next.modpackUrl : previous.modpackUrl,
            useSkinHeads: next.useSkinHeads !== false,
        }));
    }, []);

    const refreshSettings = useCallback(async () => {
        const id = ++request.current;
        const { status, data } = await fetchPublicSiteSettings();
        if (id === request.current && status === 200 && data) acceptSettings(data);
    }, [acceptSettings]);

    const applySettings = useCallback((next: PublicSettings) => {
        acceptSettings(next);
        channel.current?.postMessage("refresh");
    }, [acceptSettings]);

    useEffect(() => {
        if (typeof BroadcastChannel === "undefined") return;
        const updates = new BroadcastChannel("ibcraft-site-settings");
        channel.current = updates;
        updates.onmessage = () => void refreshSettings();
        return () => {
            channel.current = null;
            updates.close();
        };
    }, [refreshSettings]);

    useEffect(() => {
        void refreshSettings();
        window.addEventListener("focus", refreshSettings);
        window.addEventListener("online", refreshSettings);
        return () => {
            window.removeEventListener("focus", refreshSettings);
            window.removeEventListener("online", refreshSettings);
        };
    }, [path, refreshSettings]);

    return (
        <SiteSettingsContext.Provider value={{ ...settings, applySettings, refreshSettings }}>
            {children}
        </SiteSettingsContext.Provider>
    );
}
