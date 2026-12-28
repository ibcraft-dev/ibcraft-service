"use client";

import Image from "next/image";
import Link from "next/link";
import { useEffect, useRef, useState } from "react";
import styles from "./page.module.css";
import Alert from "@components/alert/succesAlert";
import { useAlert } from "@components/alert/alertContext";
import heroCharacter from "@static/one_block-2.svg";
import gamepadIcon from "@static/gamepad.svg";
import pcIcon from "@static/pc.svg";
import serverIcon from "@static/server.svg";
import ownerSkin from "@static/ib_craft_owner.svg";
import moderatorSkin from "@static/ib_craft_moderader.svg";
import userIcon from "@static/user_ico.svg";
import downloadIcon from "@static/download_ico.svg";
import BubbleBackground from "@components/EffectComponents/BubbleContainer";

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
      "Онлайн карта мира SquareMap",
      "Ядро Pufferfish последней версии",
      "Синхронизация с Discord Rich Presence",
      "Свой ресурс-пак сервера с кастомным контентом",
      "Голосовой чат",
      "Плагин CoreProtect для защиты от гриферства и как следствие отсутствие приватов",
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

const questions = [
  {
    question: "Вы позиционируете себя как ванильный сервер Minecraft. Можно ли играть на сервере без сборки?",
    answer: "Да. Если вам лень/сложно/нет возможности установить сборку, то можно играть на ванильной версии 1.20.1",
  },
  {
    question: "Обязательно ли нужен ресурспак или сборка сервера?",
    answer: "Нет, но без него вы не будете видеть или слышать то, что видят/слышат другие игроки",
  },
  {
    question: "У вас написано что вы Полу-РП сервер, я не люблю РП, можно я просто буду выживать и проходить Minecraft живя вне города играя \"ванильно\"?",
    answer: "Да. Несмотря на то что мы позиционируем себя в первую очередь как Полу-РП сервер, мы так же являемся SMP сервером (Survival MultiPlayer), поэтому вы можете отказаться жить в городах и участвовать в ролевой составляющей сервера, но тогда вы не сможете в полную насладиться атмосферой сервера. Впрочем, это ваш выбор.",
  },
  {
    question: "Можно ли зайти с версии выше/ниже?",
    answer: "Нет. Только 1.20.1. Мы полностью отказались от плагина ViaVersion и особенно от ViaBackward, т.к. он ломал некоторые механики игры, например, карты клада превращались в обычные карты.",
  },
  {
    question: "Разрешены ли войны?",
    answer: "Да. Обе стороны должны знать о проведении войны, так же, война является крайней мерой решения конфликтов в случае если двум сторонам не удалось договориться.",
  },
];

function ScrollRevealSection({
  children,
  className,
  labelledby,
}: {
  children: React.ReactNode;
  className: string;
  labelledby: string;
}) {
  const sectionRef = useRef<HTMLElement>(null);
  const [visible, setVisible] = useState(false);
  const lastScrollY = useRef(0);

  useEffect(() => {
    lastScrollY.current = window.scrollY;

    const handleScroll = () => {
      const section = sectionRef.current;
      if (!section) return;

      const currentScrollY = window.scrollY;
      const scrollingDown = currentScrollY > lastScrollY.current;
      const rect = section.getBoundingClientRect();
      const enteringViewport = rect.top < window.innerHeight * 0.82 && rect.bottom > 0;
      const leavingViewportUpwards = rect.top > window.innerHeight * 0.18;

      if (scrollingDown && enteringViewport) setVisible(true);
      if (!scrollingDown && leavingViewportUpwards) setVisible(false);

      lastScrollY.current = currentScrollY;
    };

    window.addEventListener("scroll", handleScroll, { passive: true });
    return () => window.removeEventListener("scroll", handleScroll);
  }, []);

  return (
    <section
      ref={sectionRef}
      className={`${className} ${styles.revealSection} ${visible ? styles.revealVisible : ""}`}
      aria-labelledby={labelledby}
    >
      {children}
    </section>
  );
}

export default function Home() {
  const { alertMessage, alertColor, alertSuccess } = useAlert();
  const [copied, setCopied] = useState(false);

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
      {alertMessage && (
        <Alert Success={alertSuccess} Color={alertColor}>
          {alertMessage}
        </Alert>
      )}

      <section className={styles.hero} aria-labelledby="hero-title">
        <div className="container">
          <div className={styles.heroGrid}>
            <div className={styles.heroCopy}>
              <p className={styles.kicker}>IB-CRAFT · MINECRAFT SERVER</p>
              <h1 id="hero-title">
                Minecraft, в который <span>хочется возвращаться</span>
              </h1>
              <p className={styles.heroLead}>
                Ванильный полу-РП сервер для спокойного выживания, живого общения и историй, которые появляются сами.
              </p>

              <div className={styles.serverAddress}>
                <span className={styles.statusDot} aria-hidden="true" />
                <span>Адрес сервера</span>
                <strong>{SERVER_IP}</strong>
              </div>
            </div>

            <div className={styles.heroVisual} aria-hidden="true">
              <div className={styles.visualGlow} />
              <div className={`${styles.visualOrb} ${styles.orbOne}`} />
              <div className={`${styles.visualOrb} ${styles.orbTwo}`} />
              <div className={styles.heroActionPanel}>
                <p className={styles.actionEyebrow}>ГОТОВЫ К ПРИКЛЮЧЕНИЮ?</p>
                <div className={styles.heroActions}>
                  <button className={styles.copyButton} type="button" onClick={copyIp} aria-live="polite">
                    <span className={styles.copyIcon} aria-hidden="true">⧉</span>
                    {copied ? "IP скопирован" : "Скопировать IP"}
                  </button>
                  <Link className={styles.primaryButton} href="/telegram_bot">
                    Получить проходку <Image src={userIcon} width={22} height={22} alt="" />
                  </Link>
                  <Link className={styles.secondaryButton} href="/modpack">
                    Скачать сборку <Image src={downloadIcon} width={22} height={22} alt="" />
                  </Link>
                </div>
              </div>
              <Image className={styles.heroCharacter} src={heroCharacter} alt="" priority />
              <div className={styles.visualLabel}>SURVIVAL<br /><b>1.20.1</b></div>
            </div>
          </div>
        </div>
      </section>

      <ScrollRevealSection className={styles.featuresSection} labelledby="features-title">
        <div className="container">
          <div className={styles.sectionHeading}>
            <p className={styles.kicker}>ПОЧЕМУ IB-CRAFT</p>
            <h2 id="features-title">Простой вход. Свой мир.</h2>
            <p>Мы оставили в Minecraft главное и добавили инструменты, которые делают совместную игру удобнее.</p>
          </div>
          <div className={styles.featureGrid}>
            {features.map((feature) => (
              <article className={styles.featureCard} key={feature.title}>
                <div className={styles.featureIcon}><Image src={feature.icon} alt="" width={42} height={42} /></div>
                <p className={styles.cardEyebrow}>{feature.eyebrow}</p>
                <h3>{feature.title}</h3>
                {feature.items ? (
                  <ul className={styles.featureList}>
                    {feature.items.map((item) => <li key={item}>{item}</li>)}
                  </ul>
                ) : <p>{feature.text}</p>}
              </article>
            ))}
          </div>
        </div>
      </ScrollRevealSection>

      <ScrollRevealSection className={styles.aboutSection} labelledby="about-title">
        <div className="container">
          <div className={styles.aboutPanel}>
            <div className={styles.aboutCopy}>
              <p className={styles.kicker}>МИР, КОТОРЫЙ МЫ СТРОИМ</p>
              <h2 id="about-title">Играйте в своём темпе</h2>
              <p>Стройте город, отправляйтесь в одиночное путешествие или знакомьтесь с соседями. Полу-РП появляется из решений игроков, а не из обязательных сценариев.</p>
              <div className={styles.aboutLinks}>
                <Link href="/rule" className={styles.textLink}>Познакомиться с правилами <span>↗</span></Link>
                <Link href="/how-play" className={styles.textLink}>Подготовиться к игре <span>↗</span></Link>
              </div>
            </div>
            <div className={styles.characters} aria-hidden="true">
              <Image src={moderatorSkin} alt="" className={styles.moderatorSkin} />
              <Image src={ownerSkin} alt="" className={styles.ownerSkin} />
            </div>
          </div>
        </div>
      </ScrollRevealSection>

      <ScrollRevealSection className={styles.faqSection} labelledby="faq-title">
        <div className="container faqLayout">
          <div className={styles.faqIntro}>
            <p className={styles.kicker}>FAQ</p>
            <h2 id="faq-title">Частые вопросы</h2>
            <p>Не нашли ответ? Напишите нам в Discord или Telegram, мы поможем разобраться.</p>
            <Link href="/rule" className={styles.outlineButton}>Все правила <span aria-hidden="true">→</span></Link>
          </div>
          <div className={styles.questions}>
            {questions.map((item, index) => (
              <details className={styles.question} key={item.question} open={index === 0}>
                <summary><span>{item.question}</span><b aria-hidden="true">+</b></summary>
                <p>{item.answer}</p>
              </details>
            ))}
          </div>
        </div>
      </ScrollRevealSection>

      <ScrollRevealSection className={styles.finalCta} labelledby="cta-title">
        <div className="container">
          <div className={styles.ctaCard}>
            <div>
              <p className={styles.kicker}>ПРИСОЕДИНЯЙТЕСЬ</p>
              <h2 id="cta-title">Ваше приключение начинается здесь</h2>
              <p>Скопируйте IP и заходите в игру. Остальное расскажет сам мир.</p>
            </div>
            <button className={styles.ctaButton} type="button" onClick={copyIp}>{copied ? "IP скопирован ✓" : SERVER_IP}</button>
          </div>
        </div>
      </ScrollRevealSection>
    </main>
  );
}
