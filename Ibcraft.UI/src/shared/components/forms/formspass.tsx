"use client";

import { useState } from "react";
import style from "./pass.module.css";

import Link from "next/link";
import PrivacyNotice from "@components/PrivacyNotice";
import { fetchSend } from "@hooks/HookQuestionnaire";
import { useRouter } from "next/navigation";
import { useAlert } from "../alert/alertContext";

export default function FormPass() {
    const [rangeBuild, setRangeBuild] = useState(10);
    const [rangeAdequacy, setRangeAdequacy] = useState(10);
    const [age, setAge] = useState<number>();
    const [playtime, setPlaytime] = useState<string>();
    const [rule, setRule] = useState<boolean>();
    const [playingRp, setPlayingRp] = useState<boolean>();
    const [license, setLicense] = useState<boolean>();
    const [discription, setDiscription] = useState<string>();
    const [errors, setErrors] = useState<Record<string, string>>({});
    const { setAlert } = useAlert();
    const [submitting, setSubmitting] = useState(false);
    const router = useRouter();

    const clearError = (field: string) => {
        setErrors((current) => {
            if (!current[field]) return current;
            const next = { ...current };
            delete next[field];
            return next;
        });
    };

    const handleRangeBuildChange = (event: React.ChangeEvent<HTMLInputElement>) => {
        setRangeBuild(Number(event.target.value));
    };

    const handleRangeAdequacyChange = (event: React.ChangeEvent<HTMLInputElement>) => {
        setRangeAdequacy(Number(event.target.value));
    };

    const handleSubmit = async (event: React.FormEvent<HTMLFormElement>) => {
        event.preventDefault();
        if (submitting) return;
        const nextErrors: Record<string, string> = {};

        if (age === undefined || Number.isNaN(age)) {
            nextErrors.age = "Укажите возраст цифрами.";
        } else if (!Number.isInteger(age)) {
            nextErrors.age = "Возраст должен быть целым числом.";
        }

        if (!playtime?.trim()) {
            nextErrors.playtime = "Укажите, сколько лет вы играете в Minecraft.";
        }

        if (rule === undefined) {
            nextErrors.rule = "Выберите, ознакомлены ли вы с правилами.";
        }

        if (playingRp === undefined) {
            nextErrors.playingRp = "Выберите один из вариантов ответа.";
        }

        if (license === undefined) {
            nextErrors.license = "Укажите, есть ли у вас лицензия Minecraft.";
        }

        if (!discription?.trim()) {
            nextErrors.discription = "Напишите, чем вы планируете заниматься на сервере.";
        }

        if (Object.keys(nextErrors).length > 0) {
            setErrors(nextErrors);
            requestAnimationFrame(() =>
                document.querySelector<HTMLElement>("." + style.field_error + " :is(input,textarea)")?.focus(),
            );
            setAlert("Проверьте выделенные поля и исправьте ошибки.", "red");
            return;
        }

        setErrors({});

        const validatedAge = age as number;
        const validatedPlaytime = playtime as string;
        const validatedRule = rule as boolean;
        const validatedPlayingRp = playingRp as boolean;
        const validatedLicense = license as boolean;
        const validatedDescription = discription as string;

        setSubmitting(true);
        const sendPost = await fetchSend({
            age: validatedAge,
            playingTime: validatedPlaytime,
            acceptRule: validatedRule,
            playingServer: validatedPlayingRp,
            licenseMinecraft: validatedLicense,
            buildingLevel: rangeBuild,
            adequacyLevel: rangeAdequacy,
            description: validatedDescription,
        });

        if (sendPost.code !== 200) {
            setSubmitting(false);
            return setAlert(
                typeof sendPost.data === "string"
                    ? sendPost.data
                    : "Не удалось отправить заявку. Повторите попытку.",
                "red",
            );
        }

        const autoRejected =
            typeof sendPost.data === "object" &&
            sendPost.data !== null &&
            "autoRejected" in sendPost.data &&
            sendPost.data.autoRejected === true;
        setAlert(
            autoRejected
                ? "Заявка сохранена и автоматически отклонена по возрастному ограничению."
                : "Ваша заявка на проходку отправлена в обработку.",
            autoRejected ? "red" : "green",
        );
        router.push("/profile");
    };

    return (
        <main className={"container " + style.applicationPage}>
            <div className={style.title}>
                <p className={style.eyebrow}>IB-CRAFT · ПРОХОДКА</p>
                <h1>Анкета на проходку</h1>
                <p className={style.age_notice}>
                    Бесплатная проходка на сервер доступна игрокам <strong>с 13 лет</strong>.
                </p>
                <PrivacyNotice>Ответы анкеты используются для рассмотрения заявки на проходку.</PrivacyNotice>
            </div>
            <form className={style.form_block} onSubmit={handleSubmit}>
                <section className={style.form_section}>
                    <div className={style.section_heading}>
                        <span>01</span>
                        <h2>Основная информация</h2>
                    </div>
                    <div className={style.from_data_age}>
                        <div className={`${style.inputs_age} ${errors.age ? style.field_error : ""}`}>
                            <label htmlFor="age" className={style.placeholder_input}>
                                Ваш возраст
                            </label>
                            <input
                                type="text"
                                inputMode="numeric"
                                className={style.input}
                                name="age"
                                id="age"
                                aria-invalid={Boolean(errors.age)}
                                onChange={(e) => {
                                    const value = e.target.value.trim();
                                    setAge(value === "" ? undefined : Number(value));
                                    clearError("age");
                                }}
                            />
                            <p className={style.discripton}>Укажите число полных лет</p>
                            {errors.age && (
                                <p role="alert" className={style.validation_error}>
                                    {errors.age}
                                </p>
                            )}
                        </div>
                        <div className={`${style.inputs_playing} ${errors.playtime ? style.field_error : ""}`}>
                            <label htmlFor="playtime" className={style.placeholder_input}>
                                Как долго вы играете в Minecraft
                            </label>
                            <input
                                type="text"
                                className={style.input}
                                name="playtime"
                                id="playtime"
                                aria-invalid={Boolean(errors.playtime)}
                                onChange={(e) => {
                                    setPlaytime(e.target.value);
                                    clearError("playtime");
                                }}
                            />
                            <p className={style.discripton}>Например, 2 года или 6 месяцев</p>
                            {errors.playtime && (
                                <p role="alert" className={style.validation_error}>
                                    {errors.playtime}
                                </p>
                            )}
                        </div>
                    </div>
                </section>
                <section className={style.form_section}>
                    <div className={style.section_heading}>
                        <span>02</span>
                        <h2>О сервере</h2>
                    </div>
                    <div className={style.from_checkboxs}>
                        <div className={`${style.context_check} ${errors.rule ? style.field_error : ""}`}>
                            <p className={style.placeholder_input} id="rule-title">
                                Вы ознакомлены с правилами сервера?
                            </p>
                            <div className={style.checkbox_block} role="radiogroup" aria-labelledby="rule-title">
                                <div>
                                    <input
                                        type="radio"
                                        className={style.checkbox_input}
                                        id="rule_accept"
                                        value="true"
                                        name="rule"
                                        checked={rule === true}
                                        onChange={() => {
                                            setRule(true);
                                            clearError("rule");
                                        }}
                                    />
                                    <label htmlFor="rule_accept">Да</label>
                                </div>
                                <div>
                                    <input
                                        type="radio"
                                        className={style.checkbox_input}
                                        id="rule_notaccept"
                                        value="false"
                                        name="rule"
                                        checked={rule === false}
                                        onChange={() => {
                                            setRule(false);
                                            clearError("rule");
                                        }}
                                    />
                                    <label htmlFor="rule_notaccept">Нет</label>
                                </div>
                            </div>
                            <p className={style.discripton}>
                                <Link
                                    href="/rule"
                                    className={style.link_rule}
                                    target="_blank"
                                    rel="noopener noreferrer"
                                >
                                    Правила сервера ↗
                                </Link>
                            </p>
                            {errors.rule && (
                                <p role="alert" className={style.validation_error}>
                                    {errors.rule}
                                </p>
                            )}
                        </div>
                        <div className={`${style.context_check} ${errors.playingRp ? style.field_error : ""}`}>
                            <p className={style.placeholder_input} id="playingRp-title">
                                Вы уже играли на РП-серверах?
                            </p>
                            <div
                                className={style.checkbox_block}
                                role="radiogroup"
                                aria-labelledby="playingRp-title"
                            >
                                <div>
                                    <input
                                        type="radio"

                                        className={style.checkbox_input}
                                        id="playing_accept"
                                        value="true"
                                        name="playing_rp"
                                        checked={playingRp === true}
                                        onChange={() => {
                                            setPlayingRp(true);
                                            clearError("playingRp");
                                        }}
                                    />
                                    <label htmlFor="playing_accept">Да</label>
                                </div>
                                <div>
                                    <input
                                        type="radio"

                                        className={style.checkbox_input}
                                        id="playing_notaccept"
                                        value="false"
                                        name="playing_rp"
                                        checked={playingRp === false}
                                        onChange={() => {
                                            setPlayingRp(false);
                                            clearError("playingRp");
                                        }}
                                    />
                                    <label htmlFor="playing_notaccept">Нет</label>
                                </div>
                            </div>
                            <p className={style.discripton}>
                                Например, на «СП», Starshine Project, «Сабшилд» или Bubostan.
                            </p>
                            {errors.playingRp && (
                                <p role="alert" className={style.validation_error}>
                                    {errors.playingRp}
                                </p>
                            )}
                        </div>
                        <div className={`${style.context_check} ${errors.license ? style.field_error : ""}`}>
                            <p className={style.placeholder_input} id="license-title">
                                У вас есть лицензия Minecraft?
                            </p>
                            <div
                                className={style.checkbox_block}
                                role="radiogroup"
                                aria-labelledby="license-title"
                            >
                                <div>
                                    <input
                                        type="radio"

                                        className={style.checkbox_input}
                                        id="accept"
                                        value="true"
                                        name="license"
                                        checked={license === true}
                                        onChange={() => {
                                            setLicense(true);
                                            clearError("license");
                                        }}
                                    />
                                    <label htmlFor="accept">Да</label>
                                </div>
                                <div>
                                    <input
                                        type="radio"

                                        className={style.checkbox_input}
                                        id="notaccept"
                                        value="false"
                                        name="license"
                                        checked={license === false}
                                        onChange={() => {
                                            setLicense(false);
                                            clearError("license");
                                        }}
                                    />
                                    <label htmlFor="notaccept">Нет</label>
                                </div>
                            </div>
                            {errors.license && (
                                <p role="alert" className={style.validation_error}>
                                    {errors.license}
                                </p>
                            )}
                        </div>
                    </div>
                </section>
                <section className={style.form_section}>
                    <div className={style.section_heading}>
                        <span>03</span>
                        <h2>Ваш игровой опыт</h2>
                    </div>
                    <div className={style.slide_container}>
                        <div className={style.slide_block}>
                            <label className={style.placeholder_input} htmlFor="building">
                                Вы хорошо строите?
                            </label>
                            <input
                                id="building"
                                type="range"
                                min="0"
                                max="10"
                                value={rangeBuild}
                                className={style.slider}
                                onChange={handleRangeBuildChange}
                            />
                            <output>{rangeBuild} из 10</output>
                            <p className={style.discripton}>
                                0 — строю только коробки из земли. 5 — могу построить уютный дом. 10 — создаю
                                масштабные постройки уровня 2B2T.
                            </p>
                        </div>
                        <div className={style.slide_block}>
                            <label className={style.placeholder_input} htmlFor="adequacy">
                                Насколько адекватным вы себя считаете?
                            </label>
                            <input
                                id="adequacy"
                                type="range"
                                min="0"
                                max="10"
                                value={rangeAdequacy}
                                className={style.slider}
                                onChange={handleRangeAdequacyChange}
                            />
                            <output>{rangeAdequacy} из 10</output>
                            <p className={style.discripton}>
                                0 — часто теряю самообладание. 10 — сохраняю спокойствие. Отвечайте честно, это
                                влияет на решение по заявке.
                            </p>
                        </div>
                    </div>
                </section>
                <section className={style.form_section}>
                    <div className={style.section_heading}>
                        <span>04</span>
                        <h2>Ваши планы</h2>
                    </div>
                    <div className={`${style.about_me} ${errors.discription ? style.field_error : ""}`}>
                        <label htmlFor="discription" className={style.placeholder_input}>
                            Чем вы планируете заниматься на нашем сервере?
                        </label>
                        <textarea
                            className={style.textarea}
                            name="discription"
                            id="discription"
                            aria-invalid={Boolean(errors.discription)}
                            onChange={(e) => {
                                setDiscription(e.target.value);
                                clearError("discription");
                            }}
                        />
                        <p className={style.discripton}>Расскажите о своих целях, планах или идеях. Не указывайте паспортные данные, адрес, телефон, медицинские сведения и чужие личные данные.</p>
                        {errors.discription && (
                            <p role="alert" className={style.validation_error}>
                                {errors.discription}
                            </p>
                        )}
                    </div>
                </section>
                <div className={style.buttons}>
                    <button type="submit" disabled={submitting}>
                        {submitting ? "Отправляем…" : "Отправить заявку"}
                    </button>
                </div>
            </form>
        </main>
    );
}
