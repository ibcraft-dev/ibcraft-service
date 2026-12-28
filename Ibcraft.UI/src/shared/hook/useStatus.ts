import { useEffect, useState } from "react";
import { fetchStatus } from "./HookQuestionnaire";

export function useStatus(userId: string) {
    const [status, setStatus] = useState<string | null>(null);
    useEffect(() => {
        if (!userId) return;
        let active = true;
        setStatus(null);
        void fetchStatus(userId).then(response => {
            if (active) setStatus(response.status === 200 && typeof response.data === "string" ? response.data : "error");
        });
        return () => { active = false; };
    }, [userId]);
    return status;
}
