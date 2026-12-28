import style from "./Loader.module.css";

export default function Loader({ compact = false }: { compact?: boolean }) {
    return (
        <div role="status" className={compact ? style.compact : style.container}>
            <span className={style.spinner} aria-hidden="true" /> Загрузка…
        </div>
    );
}
