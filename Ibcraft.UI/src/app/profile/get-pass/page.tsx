"use client";

import { useEffect, useState } from "react";
import { useRouter } from "next/navigation";

import FormPass from "@components/forms/formspass";
import ProtectedForm from "@components/forms/ProtectedForm";
import Loader from "@components/Loader";
import { fetchUser, needsMinecraftNickname } from "@hooks/hookUser";
import { User } from "@hooks/IUser";

export default function GetPenetrationPage() {
    const router = useRouter();
    const [user, setUser] = useState<User | null>(null);
    const [isLoading, setIsLoading] = useState(true);

    useEffect(() => {
        const loadUser = async () => {
            const currentUser = await fetchUser();

            if (!currentUser) {
                router.replace("/auth/login?returnUrl=%2Fprofile%2Fget-pass");
                return;
            }

            if (needsMinecraftNickname(currentUser)) {
                router.replace(`/profile/nickname?returnUrl=${encodeURIComponent("/profile/get-pass")}`);
                return;
            }

            setUser(currentUser);
            setIsLoading(false);
        };

        loadUser();
    }, [router]);

    if (isLoading || !user) {
        return <Loader />;
    }

    return (
        <ProtectedForm userId={user.id}>
            <FormPass />
        </ProtectedForm>
    );
}
