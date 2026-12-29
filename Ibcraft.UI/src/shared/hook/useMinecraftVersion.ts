"use client";

import { createContext, useContext } from "react";
import type { SocialSettings } from "./hookAdmin";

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

export type PublicSettings = Omit<SocialSettings, "updatedAt">;

export const SiteSettingsContext = createContext<(PublicSettings & {
    applySettings: (settings: PublicSettings) => void;
    refreshSettings: () => void;
}) | null>(null);

export function usePublicSiteSettings() {
    const value = useContext(SiteSettingsContext);
    if (!value) throw new Error("SiteSettingsProvider is missing");
    return value;
}

export function useMinecraftVersion() {
    return usePublicSiteSettings().minecraftVersion;
}
