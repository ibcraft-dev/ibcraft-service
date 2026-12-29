"use client";

import { useEffect, useState } from "react";
import { isWinter, untilTomorrow } from "../../lib/season";
import style from "./bubble.module.css";

export default function BubbleBackground() {
    const [winter, setWinter] = useState<boolean | null>(null);

    useEffect(() => {
        let timer: number;
        const update = () => {
            window.clearTimeout(timer);
            const now = new Date();
            setWinter(isWinter(now));
            timer = window.setTimeout(update, untilTomorrow(now));
        };
        update();
        document.addEventListener("visibilitychange", update);
        window.addEventListener("pageshow", update);
        return () => {
            window.clearTimeout(timer);
            document.removeEventListener("visibilitychange", update);
            window.removeEventListener("pageshow", update);
        };
    }, []);

    if (winter === null) return null;
    return (
        <div className={style.sky} data-winter={winter} aria-hidden="true">
            {Array.from({ length: 18 }, (_, i) => (
                <span
                    key={i}
                    style={{
                        left: ((i * 37 + 3) % 96) + "%",
                        animationDelay: -(i * 7.23 + 1.6) + "s",
                        animationDuration: 15 + (i % 9) + "s",
                        width: 14 + ((i * 7) % 19) + "px",
                    }}
                >
                    {winter && (
                        <svg viewBox="0 0 32 32" fill="none" stroke="currentColor" strokeWidth="1.8"
                            strokeLinecap="round" strokeLinejoin="round" focusable="false">
                            {[0, 60, 120].map((angle) => (
                                <path key={angle} transform={`rotate(${angle} 16 16)`}
                                    d="M16 2v28 M12 5l4 4 4-4 M12 27l4-4 4 4" />
                            ))}
                        </svg>
                    )}
                </span>
            ))}
        </div>
    );
}
