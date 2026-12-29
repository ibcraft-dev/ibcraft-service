import { getPostBySlug, getPostSlugs } from "@/shared/lib/mdpost";
import { remark } from "remark";
import html from "remark-html";
import styles from "./rule.module.css";
import RuleClient, { type RuleSection } from "./RuleClient";

type HeadingNode = { type: string; value?: string; alt?: string | null; children?: HeadingNode[] };

function headingText(node: HeadingNode): string {
    if (typeof node.value === "string") return node.value;
    if (node.type === "image" || node.type === "imageReference") return node.alt ?? "";
    return node.children?.map(headingText).join("") ?? "";
}

export async function generateStaticParams() {
    const slugs = getPostSlugs();
    return slugs.map((slug) => ({ slug: slug.replace(/\.md$/, "") }));
}

export default async function Rule() {
    const { content } = getPostBySlug("rules");
    const processor = remark().use(html);
    const sections: RuleSection[] = processor.parse(content).children
        .filter((node) => node.type === "heading" && node.depth === 2)
        .map((node, index) => ({
            id: "rule-section-" + index,
            title: headingText(node).replace(/^\s*\d+[.)]\s*/, ""),
        }));

    const processedContent = await processor.process(content);
    let sectionIndex = 0;
    const contentHtml = processedContent
        .toString()
        .replace(/<h1>[\s\S]*?<\/h1>/, "")
        .replace(/<h2>/g, () => '<h2 id="' + sections[sectionIndex++].id + '">');

    return (
        <main className={styles.page}>
            <section className={styles.hero} aria-labelledby="rules-title">
                <div className="container">
                    <p className={styles.eyebrow}>IB-CRAFT · ДОКУМЕНТАЦИЯ</p>
                    <h1 id="rules-title">Правила и условия использования</h1>
                    <p className={styles.heroLead}>
                        Условия доступа, правила выживания, общения и работы модерации на IB-Craft.
                    </p>
                </div>
            </section>

            <div className="container">
                <RuleClient contentHtml={contentHtml} sections={sections} />
            </div>
        </main>
    );
}
