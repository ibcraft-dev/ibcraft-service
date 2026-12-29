import { getPostBySlug } from "@/shared/lib/mdpost";
import { remark } from "remark";
import html from "remark-html";
import styles from "@/app/rule/rule.module.css";
import RuleClient, { type RuleSection } from "@/app/rule/RuleClient";

type HeadingNode = { type: string; value?: string; alt?: string | null; children?: HeadingNode[] };

function headingText(node: HeadingNode): string {
    if (typeof node.value === "string") return node.value;
    if (node.type === "image" || node.type === "imageReference") return node.alt ?? "";
    return node.children?.map(headingText).join("") ?? "";
}

export default async function LegalPage({ slug, title, lead }: { slug: string; title: string; lead: string }) {
    const { content } = getPostBySlug(slug);
    const processor = remark().use(html);
    const sections: RuleSection[] = processor.parse(content).children
        .filter((node) => node.type === "heading" && node.depth === 2)
        .map((node, index) => ({
            id: "rule-section-" + index,
            title: headingText(node).replace(/^\s*\d+[.)]\s*/, ""),
        }));

    const processedContent = await processor.process(content);
    let sectionIndex = 0;
    const contentHtml = processedContent.toString()
        .replace(/<h1>[\s\S]*?<\/h1>/, "")
        .replace(/<h2>/g, () => '<h2 id="' + sections[sectionIndex++].id + '">');

    return (
        <main className={styles.page}>
            <section className={styles.hero} aria-labelledby="rules-title">
                <div className="container">
                    <p className={styles.eyebrow}>IB-CRAFT · ДОКУМЕНТАЦИЯ</p>
                    <h1 id="rules-title">{title}</h1>
                    <p className={styles.heroLead}>{lead}</p>
                </div>
            </section>
            <div className="container">
                <RuleClient contentHtml={contentHtml} sections={sections} />
            </div>
        </main>
    );
}
