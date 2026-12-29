import type { Metadata } from "next";
import "@styles/reset.css";
import "@styles/globals.css";
import "boxicons/css/boxicons.min.css";
import { AlertProvider } from "@components/alert/alertContext";
import SiteSettingsProvider from "@components/SiteSettingsProvider";
import ConditionalHeader from "@components/ConditionalHeader";
import ConditionalFooter from "@components/ConditionalFooter";

export const metadata: Metadata = {
    title: "IB-Craft",
    description: "IB-Craft Web Site",
    icons: {
        icon: [
            { url: "/favicon.ico", sizes: "any" },
            { url: "/ib-craft-icon.png", type: "image/png", sizes: "512x512" },
        ],
        apple: { url: "/apple-touch-icon.png", type: "image/png", sizes: "180x180" },
    },
};

export default function RootLayout({
    children,
}: Readonly<{
    children: React.ReactNode;
}>) {
    return (
        <html lang="ru">
            <body>
                <AlertProvider>
                    <SiteSettingsProvider>
                        <ConditionalHeader />
                        {children}
                        <ConditionalFooter />
                    </SiteSettingsProvider>
                </AlertProvider>
            </body>
        </html>
    );
}
