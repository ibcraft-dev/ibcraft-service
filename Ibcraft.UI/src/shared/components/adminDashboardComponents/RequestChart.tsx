import { useState, type KeyboardEvent, type PointerEvent } from "react";
import type { DailyStats } from "@lib/requestStats";
import style from "./adminStatus.module.css";

const segments = [
    { key: "approved", label: "Одобрено" },
    { key: "pending", label: "В ожидании" },
    { key: "rejected", label: "Отклонено" },
] as const;
const dayFormat = new Intl.DateTimeFormat("ru-RU", { timeZone: "UTC", day: "numeric", month: "long" });
const shortFormat = new Intl.DateTimeFormat("ru-RU", { timeZone: "UTC", day: "2-digit", month: "2-digit" });

export default function RequestChart({ days }: { days: DailyStats[] }) {
    const [current, setCurrent] = useState<number | null>(null);
    const last = days.length - 1;
    const selected = days[current ?? last];
    const max = Math.max(...days.map((day) => day.newRequests));
    const step = Math.ceil(max / 4);
    const top = step * Math.min(max, 4);
    const dayLabel = dayFormat.format(selected.date);
    const details = segments.map((s) => s.label + " " + selected[s.key]).join(", ");
    const isWeek = days.length === 7;
    const clamp = (n: number) => Math.min(last, Math.max(0, n));

    function inspect(event: PointerEvent<HTMLDivElement>) {
        const { left, width } = event.currentTarget.getBoundingClientRect();
        setCurrent(clamp(Math.floor(((event.clientX - left) / width) * days.length)));
    }
    function onKey(event: KeyboardEvent<HTMLDivElement>) {
        const index = current ?? last;
        const keys: Record<string, number> = {
            ArrowRight: index + 1,
            ArrowUp: index + 1,
            ArrowLeft: index - 1,
            ArrowDown: index - 1,
            Home: 0,
            End: last,
        };
        if (event.key === "Escape") setCurrent(null);
        if (Object.hasOwn(keys, event.key)) {
            event.preventDefault();
            setCurrent(clamp(keys[event.key]));
        }
    }

    return (
        <div className={style.chart}>
            <div className={style.legend}>
                {segments.map((s) => (
                    <span key={s.key} data-tone={s.key}>
                        {s.label}
                    </span>
                ))}
            </div>
            <div className={style.plot}>
                {Array.from({ length: top / step + 1 }, (_, i) => (
                    <span
                        className={style.tick}
                        aria-hidden="true"
                        key={i}
                        style={{ bottom: ((i * step) / top) * 100 + "%" }}
                    >
                        {step * i}
                    </span>
                ))}
                <div
                    role="slider"
                    aria-label="Заявки по датам"
                    aria-valuemin={1}
                    aria-valuemax={days.length}
                    aria-valuenow={(current ?? last) + 1}
                    aria-valuetext={dayLabel + ", всего " + selected.newRequests + ", " + details}
                    tabIndex={0}
                    className={style.series}
                    data-range={isWeek ? "week" : "month"}
                    style={{ gridTemplateColumns: "repeat(" + days.length + ", minmax(0, 1fr))" }}
                    onPointerMove={inspect}
                    onPointerDown={inspect}
                    onPointerLeave={(e) => {
                        if (e.pointerType === "mouse" && !e.currentTarget.matches(":focus-visible"))
                            setCurrent(null);
                    }}
                    onKeyDown={onKey}
                    onFocus={() => setCurrent((n) => n ?? last)}
                    onBlur={() => setCurrent(null)}
                >
                    {days.map((day, i) => (
                        <div
                            key={day.date}
                            aria-hidden="true"
                            className={style.column}
                            data-selected={current === i}
                        >
                            {day.newRequests > 0 && (
                                <span
                                    className={style.stack}
                                    style={{ height: (day.newRequests / top) * 100 + "%" }}
                                >
                                    {segments.map(
                                        (s) =>
                                            day[s.key] > 0 && (
                                                <i key={s.key} data-tone={s.key} style={{ flex: day[s.key] }} />
                                            ),
                                    )}
                                </span>
                            )}
                            <span className={style.day} data-tick={(i % 7 === 0 && last - i > 3) || i === last}>
                                {isWeek ? shortFormat.format(day.date) : day.day}
                            </span>
                        </div>
                    ))}
                </div>
                {current !== null && (
                    <div
                        role="tooltip"
                        className={style.tooltip}
                        style={{
                            left:
                                "clamp(min(50%, 6.25rem), " +
                                ((current + 0.5) / days.length) * 100 +
                                "%, max(50%, 100% - 6.25rem))",
                        }}
                    >
                        <strong>
                            {dayLabel} · {selected.newRequests}
                        </strong>
                        {segments.map((s) => (
                            <span key={s.key}>
                                {s.label}
                                <b>{selected[s.key]}</b>
                            </span>
                        ))}
                    </div>
                )}
            </div>
        </div>
    );
}
