export type AdminStats = {
    year: number;
    month: number;
    days: Array<{ day: number; newRequests: number; approved: number; rejected: number }>;
    totals: { newRequests: number; approved: number; rejected: number; pending: number };
};

export type CalendarMonth = Pick<AdminStats, "month" | "year">;
export type Period = "week" | "month";
export type DailyStats = AdminStats["days"][number] & { date: number; pending: number };

const dayMs = 86_400_000;

export function monthAt(timestamp: number): CalendarMonth {
    const date = new Date(timestamp);
    return { year: date.getUTCFullYear(), month: date.getUTCMonth() + 1 };
}

// The API groups by CreatedAtUtc. The weekly window includes today, even at midnight.
export function statsRange(period: Period, selection: CalendarMonth, today: number) {
    const end =
        period === "week" ? (Math.floor(today / dayMs) + 1) * dayMs : Date.UTC(selection.year, selection.month, 1);
    const start = period === "week" ? end - 7 * dayMs : Date.UTC(selection.year, selection.month - 1, 1);
    const dates = Array.from({ length: (end - start) / dayMs }, (_, i) => start + i * dayMs);
    const first = monthAt(start);
    const last = monthAt(end - 1);
    return { dates, months: first.month === last.month ? [first] : [first, last] };
}

export function aggregateStats(dates: number[], responses: AdminStats[]) {
    const days: DailyStats[] = [];
    const totals = { newRequests: 0, approved: 0, rejected: 0, pending: 0 };

    for (const date of dates) {
        const { year, month } = monthAt(date);
        const day = new Date(date).getUTCDate();
        const entry = responses.find((r) => r.year === year && r.month === month)?.days.find((d) => d.day === day);
        // Missing observations are a failed response, never a zero-filled period.
        if (
            !entry ||
            ![entry.newRequests, entry.approved, entry.rejected].every((n) => Number.isSafeInteger(n) && n >= 0)
        ) {
            return null;
        }
        // Approved and rejected are subsets of the requests received on this date.
        const pending = entry.newRequests - entry.approved - entry.rejected;
        if (pending < 0) return null;
        days.push({ ...entry, date, pending });
        totals.newRequests += entry.newRequests;
        totals.approved += entry.approved;
        totals.rejected += entry.rejected;
        totals.pending += pending;
    }

    return {
        days,
        totals,
        average: days.length ? totals.newRequests / days.length : 0,
        approvalRate: totals.newRequests ? totals.approved / totals.newRequests : null,
        rejectionRate: totals.newRequests ? totals.rejected / totals.newRequests : null,
    };
}
