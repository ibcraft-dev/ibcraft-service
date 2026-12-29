"use client";

import { usePathname } from "next/navigation";
import Header from "./Header/Header";
import BubbleBackground from "./EffectComponents/BubbleContainer";

export default function ConditionalHeader() {
    const pathname = usePathname();
    if (pathname?.startsWith("/admin")) return null;

    return (
        <>
            <BubbleBackground />
            <Header />
        </>
    );
}
