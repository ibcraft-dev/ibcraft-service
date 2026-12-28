"use client";

import { useEffect, useMemo, useState } from "react";
import { CalendarDays, ChartNoAxesColumn, Check, Clock3, Inbox, RefreshCw, X } from "lucide-react";
import { fetchAdminStats, type AdminStats } from "@hooks/hookAdmin";
import { aggregateStats, monthAt, statsRange, type Period } from "@lib/requestStats";
import RequestChart from "./RequestChart";
import style from "./adminStatus.module.css";

const months = [
    "Январь",
    "Февраль",
    "Март",
    "Апрель",
    "Май",
    "Июнь",
    "Июль",
    "Август",
    "Сентябрь",
    "Октябрь",
    "Ноябрь",
    "Декабрь",
];
const metrics = [
    { key: "newRequests", label: "Всего заявок", Icon: Inbox },
    { key: "pending", label: "В ожидании", Icon: Clock3 },
    { key: "approved", label: "Одобрено", Icon: Check },
    { key: "rejected", label: "Отклонено", Icon: X },
] as const;
const dateFormat = new Intl.DateTimeFormat("ru-RU", {
    timeZone: "UTC",
    day: "numeric",
    month: "short",
    year: "numeric",
});
const percentFormat = new Intl.NumberFormat("ru-RU", { style: "percent", maximumFractionDigits: 1 });
const percent = (n: number | null) => (n === null ? "—" : percentFormat.format(n));

export default function AdminMain() {
    const [period, setPeriod] = useState<Period>("month");
    const [today, setToday] = useState(Date.now);
    const [selection, setSelection] = useState(() => monthAt(today));
    const [retry, setRetry] = useState(0);
    const range = useMemo(() => statsRange(period, selection, today), [period, selection, today]);
    const [result, setResult] = useState<{ range: typeof range; data: ReturnType<typeof aggregateStats> }>();
    const currentYear = monthAt(today).year;
    const label =
        period === "week"
            ? dateFormat.formatRange(range.dates[0], range.dates[6])
            : months[selection.month - 1] + " " + selection.year;
    const data = result?.range === range ? result.data : undefined;

    useEffect(() => {
        const refreshDate = () => {
            const now = Date.now();
            if (Math.floor(now / 86400000) !== Math.floor(today / 86400000)) setToday(now);
        };
        const timer = window.setInterval(refreshDate, 60000);
        window.addEventListener("focus", refreshDate);
        return () => {
            window.clearInterval(timer);
            window.removeEventListener("focus", refreshDate);
        };
    }, [today]);

    useEffect(() => {
        let active = true;
        setResult(undefined);
        const load = async () => {
            const requests = range.months.map(({ year, month }) => fetchAdminStats(year, month));
            const responses = await Promise.all(requests);
            if (!active) return;
            const valid = responses
                .map((r) => r.data)
                .filter((r): r is AdminStats => !!r && Array.isArray(r.days));
            setResult({ range, data: aggregateStats(range.dates, valid) });
        };
        void load();
        return () => {
            active = false;
        };
    }, [range, retry]);

    return (
        <section className={style.dashboard}>
            <header className={style.title}>
                <div>
                    <span className={style.kicker}>Обзор сервера</span>
                    <h1>Статистика заявок</h1>
                </div>
                <span className={style.date}>
                    <CalendarDays size={17} />
                    {label} · UTC
                </span>
            </header>
            <div className={style.metrics} aria-live="polite">
                {metrics.map(({ key, label, Icon }) => (
                    <article key={key} className={style.metric} data-tone={key}>
                        <span>
                            <Icon size={18} />
                            {label}
                        </span>
                        <strong>{data ? data.totals[key].toLocaleString("ru-RU") : "—"}</strong>
                    </article>
                ))}
            </div>
            <div className={style.content}>
                <section className={style.chartPanel} aria-busy={data === undefined}>
                    <header className={style.chartHeader}>
                        <h2>Заявки по дням</h2>
                        <div className={style.switcher} role="group" aria-label="Период графика">
                            <button
                                type="button"
                                aria-pressed={period === "week"}
                                onClick={() => setPeriod("week")}
                            >
                                7 дней
                            </button>
                            <button
                                type="button"
                                aria-pressed={period === "month"}
                                onClick={() => setPeriod("month")}
                            >
                                Месяц
                            </button>
                        </div>
                    </header>
                    {period === "month" && (
                        <div className={style.pickers}>
                            <select
                                aria-label="Месяц"
                                value={selection.month}
                                onChange={(e) => setSelection({ ...selection, month: Number(e.target.value) })}
                            >
                                {months.map((month, i) => (
                                    <option key={month} value={i + 1}>
                                        {month}
                                    </option>
                                ))}
                            </select>
                            <select
                                aria-label="Год"
                                value={selection.year}
                                onChange={(e) => setSelection({ ...selection, year: Number(e.target.value) })}
                            >
                                {Array.from({ length: 5 }, (_, i) => currentYear - 2 + i).map((year) => (
                                    <option key={year}>{year}</option>
                                ))}
                            </select>
                        </div>
                    )}
                    {data === undefined ? (
                        <p className={style.empty} role="status">
                            Загрузка статистики…
                        </p>
                    ) : data === null ? (
                        <div className={style.empty} role="alert">
                            Не удалось загрузить статистику за весь период.
                            <button className={style.retry} type="button" onClick={() => setRetry((n) => n + 1)}>
                                <RefreshCw size={17} />
                                Повторить
                            </button>
                        </div>
                    ) : data.totals.newRequests === 0 ? (
                        <div className={style.empty} role="status">
                            <ChartNoAxesColumn size={34} />
                            За этот период заявок нет
                        </div>
                    ) : (
                        <RequestChart key={label} days={data.days} />
                    )}
                </section>
                <aside className={style.summary}>
                    <h2>Сводка</h2>
                    <p>{label}</p>
                    <dl>
                        <div>
                            <dt>В среднем за день</dt>
                            <dd>
                                {data ? data.average.toLocaleString("ru-RU", { maximumFractionDigits: 2 }) : "—"}
                            </dd>
                        </div>
                        <div>
                            <dt>Доля одобрений</dt>
                            <dd>{data ? percent(data.approvalRate) : "—"}</dd>
                        </div>
                        <div>
                            <dt>Доля отказов</dt>
                            <dd>{data ? percent(data.rejectionRate) : "—"}</dd>
                        </div>
                    </dl>
                    <p>По дате подачи заявки в UTC. Доли рассчитаны от всех заявок за период.</p>
                </aside>
            </div>
        </section>
    );
}
