import Link from "next/link";
import type { ReactNode } from "react";

export default function PrivacyNotice({ children }: { children?: ReactNode }) {
    return (
        <p className="privacy-notice">
            {children ? <>{children}{" "}</> : null}
            Подробнее о порядке обработки данных: <Link href="/privacy">Политика обработки персональных данных</Link>.
        </p>
    );
}
