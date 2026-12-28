"use client";

import { useState } from "react";
import Image from "next/image";
import style from "./PlayerAvatar.module.css";

// Only the explicitly registered game name is eligible. Never fall back to an
// Identity username, display name, email or the internal account ID.
export default function PlayerAvatar({
    minecraftUsername,
    size = 44,
}: {
    minecraftUsername?: string | null;
    size?: number;
}) {
    const [failed, setFailed] = useState<string>();
    const name = minecraftUsername && /^[A-Za-z0-9_]{3,16}$/.test(minecraftUsername) ? minecraftUsername : null;
    return (
        <span aria-hidden="true" className={style.avatar} style={{ width: size, height: size }}>
            {name?.slice(0, 2).toUpperCase() ?? "?"}
            {name && failed !== name && (
                <Image
                    key={name}
                    unoptimized
                    alt=""
                    width={size}
                    height={size}
                    crossOrigin="anonymous"
                    referrerPolicy="no-referrer"
                    src={"https://mc-heads.net/avatar/" + name + "/64.png"}
                    onError={() => setFailed(name)}
                />
            )}
        </span>
    );
}
