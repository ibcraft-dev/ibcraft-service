import style from "./auth.module.css";

export default function AuthContainer({ children }: { children: React.ReactNode }) {
    return (
        <main className={"container " + style.page}>
            <section className={style.panel}>{children}</section>
        </main>
    );
}
