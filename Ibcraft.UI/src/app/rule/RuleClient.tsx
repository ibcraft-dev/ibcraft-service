"use client";

import { useEffect, useRef, useState } from "react";
import styles from "./rule.module.css";

const sections = [
  { id: "rule-section-0", label: "Общие правила общения" },
  { id: "rule-section-1", label: "Правила игрового процесса" },
  { id: "rule-section-2", label: "Технические и исключительные правила" },
];

export default function RuleClient({ contentHtml }: { contentHtml: string }) {
  const [sidebarOpen, setSidebarOpen] = useState(true);
  const [toggleVisible, setToggleVisible] = useState(false);
  const shellRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    const shell = shellRef.current;
    if (!shell) return;

    const observer = new IntersectionObserver(
      ([entry]) => setToggleVisible(entry.isIntersecting),
      { threshold: 0 },
    );

    observer.observe(shell);
    return () => observer.disconnect();
  }, []);

  return (
    <div ref={shellRef} className={`${styles.rulesShell} ${sidebarOpen ? styles.sidebarShown : styles.sidebarHidden}`}>
      <button
        className={`${styles.sidebarToggle} ${toggleVisible ? styles.toggleVisible : styles.toggleHidden}`}
        type="button"
        aria-label={sidebarOpen ? "Скрыть оглавление" : "Показать оглавление"}
        aria-hidden={!toggleVisible}
        tabIndex={toggleVisible ? 0 : -1}
        onClick={() => setSidebarOpen((open) => !open)}
      >
        <span aria-hidden="true">{sidebarOpen ? "←" : "→"}</span>
      </button>
      <div className={styles.layout}>
        <aside className={`${styles.sidebar} ${sidebarOpen ? styles.sidebarOpen : styles.sidebarClosed}`}>
          <div className={styles.sidebarInner}>
            <p className={styles.sidebarLabel}>НА ЭТОЙ СТРАНИЦЕ</p>
            <nav aria-label="Разделы правил">
              {sections.map((section, index) => (
                <a
                  className={styles.sidebarLink}
                  href={`#${section.id}`}
                  key={section.id}
                >
                  <span>0{index + 1}</span>
                  {section.label}
                </a>
              ))}
            </nav>
          </div>
        </aside>

        <article
          className={`${styles.article} markdown-body`}
          dangerouslySetInnerHTML={{ __html: contentHtml }}
        />
      </div>
    </div>
  );
}
