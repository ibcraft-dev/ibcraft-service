import { ChevronLeft, ChevronRight } from "lucide-react";
import style from "./adminNav.module.css";

type Props = {
    count: number;
    page: number;
    pageSize: number;
    setPage: (value: number) => void;
    setPageSize: (value: number) => void;
};

export default function Pagination({ count, page, pageSize, setPage, setPageSize }: Props) {
    if (!count) return null;
    const pages = Math.ceil(count / pageSize);
    return (
        <footer className={style.footer}>
            <span>
                {(page - 1) * pageSize + 1}–{Math.min(page * pageSize, count)} из {count}
            </span>
            <label>
                На странице
                <select
                    value={pageSize}
                    onChange={(event) => {
                        setPageSize(Number(event.target.value));
                        setPage(1);
                    }}
                >
                    {[10, 20, 30].map((size) => (
                        <option key={size}>{size}</option>
                    ))}
                </select>
            </label>
            <div>
                <button
                    type="button"
                    className={style.iconButton}
                    onClick={() => setPage(page - 1)}
                    disabled={page === 1}
                    aria-label="Предыдущая страница"
                >
                    <ChevronLeft size={18} />
                </button>
                <strong>
                    {page} из {pages}
                </strong>
                <button
                    type="button"
                    className={style.iconButton}
                    onClick={() => setPage(page + 1)}
                    disabled={page >= pages}
                    aria-label="Следующая страница"
                >
                    <ChevronRight size={18} />
                </button>
            </div>
        </footer>
    );
}
