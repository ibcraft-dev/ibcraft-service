"use client";

import { useEffect, useState } from "react";
import { fetchPublicSiteSettings } from "./hookAdmin";

export const DEFAULT_MINECRAFT_VERSION = "26.2";
export const MINECRAFT_VERSION_PATTERN = /^[0-9]{1,4}(?:\.[0-9]{1,4}){1,2}(?:[-+][A-Za-z0-9._-]{1,16})?$/;

export function useMinecraftVersion() {
    const [minecraftVersion, setMinecraftVersion] = useState(DEFAULT_MINECRAFT_VERSION);

    useEffect(() => {
        let active = true;
        const refresh = async () => {
            const response = await fetchPublicSiteSettings();
            const value = response.data?.minecraftVersion;
            if (active && response.status === 200 && value && MINECRAFT_VERSION_PATTERN.test(value)) {
                setMinecraftVersion(value);
            }
        };
        void refresh();
        window.addEventListener("focus", refresh);
        return () => {
            active = false;
            window.removeEventListener("focus", refresh);
        };
    }, []);

    return minecraftVersion;
}
