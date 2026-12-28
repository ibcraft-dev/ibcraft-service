"use client";

import { useState } from "react";
import { ChevronDown, List } from "lucide-react";
import styles from "./rule.module.css";

const sections = ["Общие правила общения", "Правила игрового процесса", "Технические и исключительные правила"];

export default function RuleClient({ contentHtml }: { contentHtml: string }) {
    const [expanded, setExpanded] = useState(true);
    return (
        <div className={styles.layout}>
            <aside className={styles.sidebar}>
                <button
                    className={styles.toggle}
                    type="button"
                    aria-expanded={expanded}
                    aria-controls="rule-nav"
                    onClick={() => setExpanded((value) => !value)}
                >
                    <List size={20} /> Оглавление <ChevronDown size={18} />
                </button>
                <nav aria-label="Разделы правил" id="rule-nav" hidden={!expanded}>
                    {sections.map((title, i) => (
                        <a key={title} href={"#rule-section-" + i}>
                            <span>0{i + 1}</span>
                            {title}
                        </a>
                    ))}
                </nav>
            </aside>
            <article className={styles.article} dangerouslySetInnerHTML={{ __html: contentHtml }} />
        </div>
    );
}
