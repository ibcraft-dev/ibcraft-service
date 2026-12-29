import type { Metadata } from "next";
import LegalPage from "@components/LegalPage";

export const metadata: Metadata = {
    title: "Правила сервера | IB-Craft",
    description: "Условия использования и правила игры на IB-Craft",
};

export default function Rule() {
    return <LegalPage slug="rules" title="Правила и условия использования" lead="Условия доступа, правила выживания, общения и работы модерации на IB-Craft." />;
}
