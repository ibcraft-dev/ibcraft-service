import { getPostBySlug, getPostSlugs } from "@/shared/lib/mdpost";
import { remark } from "remark";
import html from "remark-html";
import "github-markdown-css/github-markdown.css";
import styles from "./rule.module.css";
import RuleClient from "./RuleClient";

export async function generateStaticParams() {
  const slugs = getPostSlugs();
  return slugs.map((slug) => ({ slug: slug.replace(/\.md$/, "") }));
}

export default async function Rule() {
  const { content } = getPostBySlug("rules");
  const processedContent = await remark().use(html).process(content);
  let sectionIndex = 0;
  const contentHtml = processedContent
    .toString()
    .replace(/<h1>[\s\S]*?<\/h1>/, "")
    .replace(/<h2>/g, () => `<h2 id="rule-section-${sectionIndex++}">`);

  return (
    <main className={styles.page}>
      <section className={styles.hero} aria-labelledby="rules-title">
        <div className="container">
          <div className={styles.heroInner}>
            <div className={styles.heroCopy}>
              <p className={styles.eyebrow}>IB-CRAFT · ДОКУМЕНТАЦИЯ</p>
              <h1 id="rules-title">Правила сервера</h1>
              <p className={styles.heroLead}>
                Коротко и понятно о том, как сохранить мир IB-Craft комфортным для всех игроков.
              </p>
            </div>
          </div>
        </div>
      </section>

      <div className="container">
        <RuleClient contentHtml={contentHtml} />
      </div>
    </main>
  );
}
