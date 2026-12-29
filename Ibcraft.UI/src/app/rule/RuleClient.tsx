"use client";

import { useState } from "react";
import { ChevronDown, List } from "lucide-react";
import styles from "./rule.module.css";

export type RuleSection = { id: string; title: string };

export default function RuleClient({ contentHtml, sections }: { contentHtml: string; sections: RuleSection[] }) {
    const [expanded, setExpanded] = useState(false);
    return (
        <div className={styles.layout}>
            <aside className={styles.sidebar}>
                <p className={styles.navTitle}><List size={20} aria-hidden="true" /> Оглавление</p>
                <button
                    className={styles.toggle}
                    type="button"
                    aria-expanded={expanded}
                    aria-controls="rule-nav"
                    onClick={() => setExpanded((value) => !value)}
                >
                    <List size={20} aria-hidden="true" /> Оглавление <ChevronDown size={18} aria-hidden="true" />
                </button>
                <nav aria-label="Разделы правил" id="rule-nav" className={expanded ? undefined : styles.navCollapsed}>
                    {sections.map((section, index) => (
                        <a key={section.id} href={"#" + section.id} onClick={() => setExpanded(false)}>
                            <span>{String(index + 1).padStart(2, "0")}</span>
                            {section.title}
                        </a>
                    ))}
                </nav>
            </aside>
            <article className={styles.article} dangerouslySetInnerHTML={{ __html: contentHtml }} />
        </div>
    );
}
