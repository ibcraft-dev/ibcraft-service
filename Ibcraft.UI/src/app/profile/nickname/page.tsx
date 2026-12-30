"use client";

import { Suspense, useEffect, useState } from "react";
import { useRouter, useSearchParams } from "next/navigation";
import { PenLine } from "lucide-react";

import Loader from "@components/Loader";
import PrivacyNotice from "@components/PrivacyNotice";
import NicknameEditor from "../NicknameEditor";
import { fetchUser, needsMinecraftNickname } from "@hooks/hookUser";

import style from "../profile.module.css";

function NicknameForm() {
    const router = useRouter();
    const searchParams = useSearchParams();
    const [isLoading, setIsLoading] = useState(true);
    const returnUrl = searchParams.get("returnUrl") === "/profile/get-pass" ? "/profile/get-pass" : "/profile";

    useEffect(() => {
        const loadUser = async () => {
            const currentUser = await fetchUser();

            if (!currentUser) {
                router.replace("/auth/login?returnUrl=" + encodeURIComponent(returnUrl));
                return;
            }

            if (!needsMinecraftNickname(currentUser) || currentUser.canEditNickname === false) {
                router.replace(returnUrl);
                return;
            }

            setIsLoading(false);
        };

        loadUser();
    }, [router, returnUrl]);

    if (isLoading) {
        return <Loader />;
    }

    return (
        <main className={style.page}>
            <div className="container">
                <section className={style.nicknameShell}>
                    <span className={style.statusIcon}>
                        <PenLine size={30} />
                    </span>
                    <div className={style.modalForm}>
                        <div>
                            <span className={style.kicker}>Minecraft никнейм</span>
                            <h1>Введите ваш никнейм</h1>
                            <p className={style.formHint}>
                                Он будет отображаться в профиле и в заявке на проходку. Без ника профиль и анкета
                                закрыты.
                            </p>
                            <PrivacyNotice />
                        </div>

                        <NicknameEditor focus onSaved={() => router.replace(returnUrl)} />
                    </div>
                </section>
            </div>
        </main>
    );
}

export default function NicknamePage() {
    return (
        <Suspense fallback={<Loader />}>
            <NicknameForm />
        </Suspense>
    );
}
