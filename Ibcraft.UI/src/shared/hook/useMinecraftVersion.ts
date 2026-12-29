"use client";

import { useEffect, useState } from "react";
import { fetchPublicSiteSettings } from "./hookAdmin";

export const DEFAULT_MINECRAFT_VERSION = "26.2";
export const DEFAULT_MODPACK_URL = "https://ibifs.ddns.net/Игры/IB-Craft/IB-Craft%20IV.zip?dl";
export const MINECRAFT_VERSION_PATTERN = /^[0-9]{1,4}(?:\.[0-9]{1,4}){1,2}(?:[-+][A-Za-z0-9._-]{1,16})?$/;

export function isSafeModpackUrl(value: string) {
    if (!/^https?:\/\//i.test(value) || value.length > 2048 || /[\u0000-\u001f\u007f\\]/.test(value)) return false;
    try {
        const url = new URL(value);
        return (url.protocol === "https:" || url.protocol === "http:") && !!url.hostname && !url.username && !url.password;
    } catch {
        return false;
    }
}

export function usePublicSiteSettings() {
    const [settings, setSettings] = useState({ minecraftVersion: DEFAULT_MINECRAFT_VERSION, modpackUrl: DEFAULT_MODPACK_URL });

    useEffect(() => {
        let active = true;
        const refresh = async () => {
            const response = await fetchPublicSiteSettings();
            if (!active || response.status !== 200 || !response.data) return;
            const { minecraftVersion, modpackUrl } = response.data;
            setSettings(previous => ({
                minecraftVersion: minecraftVersion && MINECRAFT_VERSION_PATTERN.test(minecraftVersion) ? minecraftVersion : previous.minecraftVersion,
                modpackUrl: modpackUrl && isSafeModpackUrl(modpackUrl) ? modpackUrl : previous.modpackUrl,
            }));
        };
        void refresh();
        window.addEventListener("focus", refresh);
        return () => {
            active = false;
            window.removeEventListener("focus", refresh);
        };
    }, []);

    return settings;
}

export function useMinecraftVersion() {
    return usePublicSiteSettings().minecraftVersion;
}
