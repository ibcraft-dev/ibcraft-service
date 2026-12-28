import { useRouter } from "next/navigation";
import { type ReactNode, useEffect } from "react";
import { useStatus } from "@hooks/useStatus";
import Loader from "../Loader";

export default function ProtectedForm({ children, userId }: { children: ReactNode; userId?: string }) {
    const router = useRouter();
    const status = useStatus(userId ?? "");

    useEffect(() => {
        if (status && status !== "Unfiled" && status !== "error") router.replace("/profile");
    }, [status, router]);

    if (status === "error")
        return (
            <main className="container" style={{ paddingBlock: "2rem" }}>
                <p role="alert">Не удалось проверить статус заявки.</p>
                <button type="button" onClick={() => window.location.reload()} style={{ minHeight: 48 }}>
                    Попробовать снова
                </button>
            </main>
        );
    return status === "Unfiled" ? children : <Loader compact />;
}
