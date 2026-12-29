"use client";

import Image from "next/image";
import Link from "next/link";
import { useState } from "react";
import styles from "./page.module.css";
import heroCharacter from "@static/one_block-2.svg";
import gamepadIcon from "@static/gamepad.svg";
import pcIcon from "@static/pc.svg";
import serverIcon from "@static/server.svg";
import ownerSkin from "@static/ib_craft_owner.svg";
import moderatorSkin from "@static/ib_craft_moderader.svg";
import userIcon from "@static/user_ico.svg";
import downloadIcon from "@static/download_ico.svg";
import BubbleBackground from "@components/EffectComponents/BubbleContainer";
import { usePublicSiteSettings } from "@hooks/useMinecraftVersion";
import { getMinecraftFaq } from "@lib/minecraftFaq";

const SERVER_IP = "mc.ibcraft.ru";

const features = [
    {
        icon: gamepadIcon,
        eyebrow: "Игровой процесс",
        title: "Ванильное выживание",
        text: "Наш сервер - ванильный, т.е. без серверных модов. Сборка клиентских модов улучшает и украшает игру, но никак не меняет сам геймплей, вы можете играть и без нашей сборки модов.",
        items: undefined,
    },
    {
        icon: pcIcon,
        eyebrow: "Всё необходимое",
        title: "Современные технологии",
        items: [
            "Оптимизированное ядро Paper",
            "Оптимизированная клиентская сборка Fabric с Sodium и поддержкой шейдеров Iris",
            "Кастомные модели персонажей (CPM)",
            "Свой ресурс-пак сервера с кастомным контентом",
            "Голосовой чат",
            "CoreProtect: история изменений и откат последствий гриферства",
        ],
    },
    {
        icon: serverIcon,
        eyebrow: "Стабильная игра",
        title: "Мощный сервер",
        text: "Мощностей нашего сервера хватает для комфортной игры 24 игроков с прорисовкой в 12 чанков. Сервер находится в Донецке",
        items: undefined,
    },
];

export default function Home() {
    const [copied, setCopied] = useState(false);
    const { minecraftVersion, modpackUrl } = usePublicSiteSettings();

    const copyIp = async () => {
        try {
            if (navigator.clipboard?.writeText) {
                await navigator.clipboard.writeText(SERVER_IP);
            } else {
                const input = document.createElement("textarea");
                input.value = SERVER_IP;
                input.setAttribute("readonly", "");
                input.style.position = "fixed";
                input.style.opacity = "0";
                document.body.appendChild(input);
                input.select();
                document.execCommand("copy");
                input.remove();
            }
            setCopied(true);
            window.setTimeout(() => setCopied(false), 2200);
        } catch {
            setCopied(false);
        }
    };

    return (
        <main className={styles.page}>
            <BubbleBackground />
            <section className={styles.hero} aria-labelledby="hero-title">
                <div className="container">
                    <div className={styles.heroGrid}>
                        <div className={styles.heroCopy}>
                            <p className={styles.kicker}>IB-CRAFT · MINECRAFT SERVER</p>
                            <h1 id="hero-title">
                                Minecraft, в который <span>хочется возвращаться</span>
                            </h1>
                            <p className={styles.heroLead}>
                                Ванильный полу-РП сервер для спокойного выживания, живого общения и историй,
                                которые появляются сами.
                            </p>

                            <div className={styles.serverAddress}>
                                <span className={styles.statusDot} aria-hidden="true" />
                                <span>Адрес сервера</span>
                                <strong>{SERVER_IP}</strong>
                            </div>
                            <div className={styles.heroActions}>
                                <button
                                    className={styles.copyButton}
                                    type="button"
                                    onClick={copyIp}
                                    aria-live="polite"
                                >
                                    <span aria-hidden="true">⧉</span>
                                    {copied ? "IP скопирован" : "Скопировать IP"}
                                </button>
                                <a className={styles.primaryButton} href="/profile/get-pass">
                                    Получить проходку <Image src={userIcon} width={22} height={22} alt="" />
                                </a>
                                <a className={styles.secondaryButton} href={modpackUrl}>
                                    Скачать сборку <Image src={downloadIcon} width={22} height={22} alt="" />
                                </a>
                            </div>
                        </div>
                        <div className={styles.heroVisual}>
                            <div className={styles.visualGlow} />
                            <div className={`${styles.visualOrb} ${styles.orbOne}`} />
                            <div className={`${styles.visualOrb} ${styles.orbTwo}`} />

                            <Image className={styles.heroCharacter} src={heroCharacter} alt="" priority />
                            <div className={styles.visualLabel}>
                                SURVIVAL
                                <br />
                                <b>{minecraftVersion}</b>
                            </div>
                        </div>
                    </div>
                </div>
            </section>

            <section className={styles.featuresSection} aria-labelledby="features-title">
                <div className="container">
                    <div className={styles.sectionHeading}>
                        <p className={styles.kicker}>ПОЧЕМУ IB-CRAFT</p>
                        <h2 id="features-title">Простой вход. Свой мир.</h2>
                        <p>
                            Мы оставили в Minecraft главное и добавили инструменты, которые делают совместную игру
                            удобнее.
                        </p>
                    </div>
                    <div className={styles.featureGrid}>
                        {features.map((feature) => (
                            <article className={styles.featureCard} key={feature.title}>
                                <div className={styles.featureIcon}>
                                    <Image src={feature.icon} alt="" width={42} height={42} />
                                </div>
                                <p className={styles.cardEyebrow}>{feature.eyebrow}</p>
                                <h3>{feature.title}</h3>
                                {feature.items ? (
                                    <ul className={styles.featureList}>
                                        {feature.items.map((item) => (
                                            <li key={item}>{item}</li>
                                        ))}
                                    </ul>
                                ) : (
                                    <p>{feature.text}</p>
                                )}
                            </article>
                        ))}
                    </div>
                </div>
            </section>

            <section className={styles.aboutSection} aria-labelledby="about-title">
                <div className="container">
                    <div className={styles.aboutPanel}>
                        <div className={styles.aboutCopy}>
                            <p className={styles.kicker}>МИР, КОТОРЫЙ МЫ СТРОИМ</p>
                            <h2 id="about-title">Играйте в своём темпе</h2>
                            <p>
                                Стройте город, отправляйтесь в одиночное путешествие или знакомьтесь с соседями.
                                Полу-РП появляется из решений игроков, а не из обязательных сценариев.
                            </p>
                            <div className={styles.aboutLinks}>
                                <Link href="/rule" className={styles.textLink}>
                                    Познакомиться с правилами <span>↗</span>
                                </Link>
                                <Link href="/how-play" className={styles.textLink}>
                                    Подготовиться к игре <span>↗</span>
                                </Link>
                            </div>
                        </div>
                        <div className={styles.characters} aria-hidden="true">
                            <Image src={moderatorSkin} alt="" className={styles.moderatorSkin} />
                            <Image src={ownerSkin} alt="" className={styles.ownerSkin} />
                        </div>
                    </div>
                </div>
            </section>

            <section id="faq" className={styles.faqSection} aria-labelledby="faq-title">
                <div className="container faqLayout">
                    <div className={styles.faqIntro}>
                        <p className={styles.kicker}>FAQ</p>
                        <h2 id="faq-title">Частые вопросы</h2>
                        <p>Не нашли ответ? Напишите нам в Discord или Telegram, мы поможем разобраться.</p>
                        <Link href="/rule" className={styles.outlineButton}>
                            Все правила <span aria-hidden="true">→</span>
                        </Link>
                    </div>
                    <div className={styles.questions}>
                        {getMinecraftFaq(minecraftVersion).map((item, index) => (
                            <details className={styles.question} key={item.question} open={index === 0}>
                                <summary>
                                    <span>{item.question}</span>
                                    <b aria-hidden="true" />
                                </summary>
                                <p>{item.answer}</p>
                            </details>
                        ))}
                    </div>
                </div>
            </section>

            <section className={styles.finalCta} aria-labelledby="cta-title">
                <div className="container">
                    <div className={styles.ctaCard}>
                        <div>
                            <p className={styles.kicker}>ПРИСОЕДИНЯЙТЕСЬ</p>
                            <h2 id="cta-title">Ваше приключение начинается здесь</h2>
                            <p>Скопируйте IP и заходите в игру. Остальное расскажет сам мир.</p>
                        </div>
                        <button className={styles.ctaButton} type="button" onClick={copyIp}>
                            {copied ? "IP скопирован ✓" : SERVER_IP}
                        </button>
                    </div>
                </div>
            </section>
        </main>
    );
}
