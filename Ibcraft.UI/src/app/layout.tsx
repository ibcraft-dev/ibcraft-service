import type { Metadata } from "next";
import "@styles/reset.css";
import "@styles/globals.css";
import "boxicons/css/boxicons.min.css";
import { AlertProvider } from "@components/alert/alertContext";
import ConditionalHeader from "@components/ConditionalHeader";
import ConditionalFooter from "@components/ConditionalFooter";

export const metadata: Metadata = {
    title: "IB-Craft",
    description: "IB-Craft Web Site",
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
                    <ConditionalHeader />
                    {children}
                    <ConditionalFooter />
                </AlertProvider>
            </body>
        </html>
    );
}
