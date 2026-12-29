import type { Metadata } from "next";
import LegalPage from "@components/LegalPage";

export const metadata: Metadata = {
    title: "Политика обработки персональных данных | IB-Craft",
    description: "Какие данные обрабатывает IB-Craft, зачем они нужны и как обратиться к оператору.",
};

export default function Privacy() {
    return <LegalPage slug="privacy" title="Политика обработки персональных данных" lead="Какие сведения обрабатываются, для каких целей, как защищаются данные и как обратиться к оператору." />;
}
