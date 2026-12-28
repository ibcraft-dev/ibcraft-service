import Link from "next/link";

export default function NotFoundPage() {
    return (
        <main className="container" style={{ paddingBlock: "10vh", textAlign: "center" }}>
            <h1>Страница не найдена</h1>
            <p style={{ marginBlock: "1.25rem" }}>Ошибка 404</p>
            <Link href="/" style={{ textDecoration: "underline" }}>
                На главную
            </Link>
        </main>
    );
}
