"use client";

import { useEffect, useState } from "react";
import style from "./adminStatus.module.css";
import { fetchAdminStats } from "@hooks/hookAdmin";

type MonthStats = {
    day: number;
    newRequests: number;
    approved: number;
    rejected: number;
};

const MONTHS = [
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

const CURRENT_YEAR = new Date().getFullYear();
const YEARS = Array.from({ length: 5 }, (_, index) => CURRENT_YEAR - 2 + index);

export default function AdminMain() {
    const now = new Date();
    const [selectedYear, setSelectedYear] = useState(now.getFullYear());
    const [selectedMonth, setSelectedMonth] = useState(now.getMonth());
    const [stats, setStats] = useState<MonthStats[]>([]);
    const [totals, setTotals] = useState({ newRequests: 0, approved: 0, rejected: 0, pending: 0, all: 0 });

    useEffect(() => {
        const loadStats = async () => {
            const response = await fetchAdminStats(selectedYear, selectedMonth + 1);
            if (response.status === 200 && response.data) {
                setStats(response.data.days);
                setTotals({
                    ...response.data.totals,
                    all: response.data.totals.newRequests,
                });
            }
        };

        loadStats();
    }, [selectedYear, selectedMonth]);

    const maxTotal = Math.max(1, ...stats.map((item) => item.newRequests + item.approved + item.rejected));
    const approvalRate = totals.all ? Math.round((totals.approved / totals.all) * 100) : 0;
    const rejectionRate = totals.all ? Math.round((totals.rejected / totals.all) * 100) : 0;
    const averagePerDay = stats.length ? Math.round(totals.all / stats.length) : 0;

    return (
        <section className={style.dashboard}>
            <div className={style.headerPanel}>
                <div>
                    <span className={style.kicker}>Админ-панель</span>
                    <h1 className={style.title}>Статистика заявок</h1>
                    <p className={style.description}>
                        Реальные данные заявок за выбранный месяц.
                    </p>
                </div>

                <div className={style.periodControls} aria-label="Период статистики">
                    <label>
                        <span>Год</span>
                        <select
                            value={selectedYear}
                            onChange={(event) => setSelectedYear(Number(event.target.value))}
                        >
                            {YEARS.map((year) => (
                                <option key={year} value={year}>
                                    {year}
                                </option>
                            ))}
                        </select>
                    </label>

                    <label>
                        <span>Месяц</span>
                        <select
                            value={selectedMonth}
                            onChange={(event) => setSelectedMonth(Number(event.target.value))}
                        >
                            {MONTHS.map((month, index) => (
                                <option key={month} value={index}>
                                    {month}
                                </option>
                            ))}
                        </select>
                    </label>
                </div>
            </div>

            <div className={style.statsGrid}>
                <article className={style.statItem}>
                    <span className={style.statNumber}>{totals.newRequests}</span>
                    <span className={style.statLabel}>Новые заявки</span>
                </article>
                <article className={style.statItem}>
                    <span className={style.statNumber}>{totals.approved}</span>
                    <span className={style.statLabel}>Одобренные заявки</span>
                </article>
                <article className={style.statItem}>
                    <span className={style.statNumber}>{totals.rejected}</span>
                    <span className={style.statLabel}>Отказы</span>
                </article>
                <article className={style.statItem}>
                    <span className={style.statNumber}>{totals.all}</span>
                    <span className={style.statLabel}>Всего за период</span>
                </article>
            </div>

            <div className={style.contentGrid}>
                <section className={style.chartPanel}>
                    <div className={style.panelHeader}>
                        <div>
                            <h2>Динамика за 30 дней</h2>
                            <p>{MONTHS[selectedMonth]} {selectedYear}</p>
                        </div>

                        <div className={style.legend}>
                            <span className={style.legendNew}>Новые</span>
                            <span className={style.legendApproved}>Одобрено</span>
                            <span className={style.legendRejected}>Отказы</span>
                        </div>
                    </div>

                    <div className={style.chartScroll}>
                        <div className={style.chart} aria-label="График заявок по датам">
                            {stats.map((item) => {
                                const total = item.newRequests + item.approved + item.rejected;
                                const height = Math.max(22, Math.round((total / maxTotal) * 100));

                                return (
                                    <div className={style.barColumn} key={item.day}>
                                        <div className={style.barStack} style={{ height: `${height}%` }}>
                                            <span
                                                className={`${style.segment} ${style.segmentNew}`}
                                                style={{ flexGrow: item.newRequests }}
                                                tabIndex={0}
                                            >
                                                <span className={style.tooltip}>
                                                    {item.day} {MONTHS[selectedMonth].toLowerCase()}: новые заявки - {item.newRequests}
                                                </span>
                                            </span>
                                            <span
                                                className={`${style.segment} ${style.segmentApproved}`}
                                                style={{ flexGrow: item.approved }}
                                                tabIndex={0}
                                            >
                                                <span className={style.tooltip}>
                                                    {item.day} {MONTHS[selectedMonth].toLowerCase()}: одобрено - {item.approved}
                                                </span>
                                            </span>
                                            <span
                                                className={`${style.segment} ${style.segmentRejected}`}
                                                style={{ flexGrow: item.rejected }}
                                                tabIndex={0}
                                            >
                                                <span className={style.tooltip}>
                                                    {item.day} {MONTHS[selectedMonth].toLowerCase()}: отказов - {item.rejected}
                                                </span>
                                            </span>
                                        </div>
                                        <span className={style.dayLabel}>{item.day}</span>
                                    </div>
                                );
                            })}
                        </div>
                    </div>
                </section>

                <aside className={style.summaryPanel}>
                    <div className={style.panelHeader}>
                        <div>
                            <h2>Сводка</h2>
                            <p>Данные из базы заявок</p>
                        </div>
                    </div>

                    <div className={style.summaryList}>
                        <div className={style.summaryItem}>
                            <span>Среднее заявок в день</span>
                            <strong>{averagePerDay}</strong>
                        </div>
                        <div className={style.summaryItem}>
                            <span>Доля одобрений</span>
                            <strong>{approvalRate}%</strong>
                        </div>
                        <div className={style.summaryItem}>
                            <span>Доля отказов</span>
                            <strong>{rejectionRate}%</strong>
                        </div>
                    </div>
                </aside>
            </div>
        </section>
    );
}
