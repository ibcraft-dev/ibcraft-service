"use client";
import AdminSideNav from "@components/adminDashboardComponents/adminSideNav";
import styles from "@components/adminDashboardComponents/adminSideNav.module.css";
import Loader from "@components/Loader";
import { fetchAdminMe, type AdminUser } from "@hooks/hookAdmin";
import { usePathname, useRouter } from "next/navigation";
import React, { useEffect, useState } from "react";

export default function AdminLayout({ children }: Readonly<{ children: React.ReactNode }>) {
    const pathname = usePathname();
    const router = useRouter();
    const isLoginPage = pathname === "/admin/login";
    const requiresAdministrator = pathname === "/admin/settings" || pathname === "/admin/minecraft";
    const [staff, setStaff] = useState<AdminUser | null>(null);

    useEffect(() => {
        if (isLoginPage) {
            setStaff(null);
            return;
        }

        let active = true;
        const checkAdmin = async () => {
            const response = await fetchAdminMe();
            if (!active) return;

            if (response.status === 401) {
                router.replace("/admin/login");
                return;
            }

            if (response.status !== 200 || !response.data) {
                router.replace("/");
                return;
            }

            if (requiresAdministrator && !response.data.roles.includes("Admin")) {
                router.replace("/admin/home");
                return;
            }
            setStaff(response.data);
        };

        setStaff(null);
        void checkAdmin();
        return () => {
            active = false;
        };
    }, [isLoginPage, requiresAdministrator, router]);

    if (isLoginPage) {
        return <div className={styles.shell}>{children}</div>;
    }

    if (!staff || (requiresAdministrator && !staff.roles.includes("Admin"))) {
        return <Loader />;
    }

    return (
        <div className={styles.shell + " " + styles.grid}>
            <svg width="0" height="0" aria-hidden="true" focusable="false" style={{ position: "absolute" }}>
                <defs>
                    <filter id="ib-glass-rim" colorInterpolationFilters="sRGB">
                        <feTurbulence
                            type="fractalNoise"
                            baseFrequency="0.012 0.03"
                            numOctaves="1"
                            seed="7"
                            result="map"
                        />
                        <feDisplacementMap
                            in="SourceGraphic"
                            in2="map"
                            scale="9"
                            xChannelSelector="R"
                            yChannelSelector="G"
                        />
                    </filter>
                </defs>
            </svg>
            <AdminSideNav canManageSettings={staff.roles.includes("Admin")} />
            <main className={styles.home}>{children}</main>
        </div>
    );
}
