"use client";

import { useState } from "react";
import Image from "next/image";
import { usePublicSiteSettings } from "@hooks/useMinecraftVersion";
import { resolvePlayerAvatar, type AvatarSource } from "@lib/playerAvatar";
import style from "./PlayerAvatar.module.css";

export default function PlayerAvatar({ size = 44, ...source }: AvatarSource & { size?: number }) {
    const { useSkinHeads } = usePublicSiteSettings();
    const { initials, src } = resolvePlayerAvatar(source, useSkinHeads, process.env.NEXT_PUBLIC_SERVER_URL_HTTP);
    return (
        <span
            aria-hidden="true"
            className={style.avatar}
            data-head={useSkinHeads}
            style={{ width: size, fontSize: Math.round(size * 0.36) }}
        >
            {src ? <AvatarImage key={src} src={src} size={size} initials={initials} head={!!useSkinHeads} /> : initials}
        </span>
    );
}

function AvatarImage({ src, size, initials, head }: { src: string; size: number; initials: string; head: boolean }) {
    const [failed, setFailed] = useState(false);
    if (failed) return <>{initials}</>;
    return (
        <Image
            unoptimized
            alt=""
            width={size}
            height={size}
            crossOrigin={head ? "anonymous" : undefined}
            referrerPolicy="no-referrer"
            src={src}
            onError={() => setFailed(true)}
        />
    );
}
