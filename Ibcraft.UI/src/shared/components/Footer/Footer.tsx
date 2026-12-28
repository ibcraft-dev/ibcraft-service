"use client";

import { useEffect, useState } from "react";
import style from "./footer.module.css"

function Footer() {
    const [year, setYear] = useState<number | null>(null);

    useEffect(() => {
        const refreshYear = () => setYear(new Date().getFullYear());
        refreshYear();
        const timer = window.setInterval(refreshYear, 60 * 60 * 1000);
        return () => window.clearInterval(timer);
    }, []);
    return (
        <footer className={style.footer}>
            <div className="container">
                <div className={style.content}>
                    <p className={style.copyright}>Copyright © IB-Craft{year === null ? "" : " " + year}. Все права защищены. Сервера IB-Craft не относятся к Mojang Studios.</p>
                </div>
            </div>
        </footer>
    )
}

export default Footer;
