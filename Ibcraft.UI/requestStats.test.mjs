import { test } from "node:test";
import assert from "node:assert/strict";
import { aggregateStats, monthAt, statsRange } from "./.next/tests/requestStats.js";

const iso = (date) => new Date(date).toISOString().slice(0, 10);
const week = (date) => statsRange("week", monthAt(date), date);
function empty({ year, month }) {
    const days = Array.from({ length: new Date(Date.UTC(year, month, 0)).getUTCDate() }, (_, i) => ({
        day: i + 1,
        newRequests: 0,
        approved: 0,
        rejected: 0,
    }));
    return { year, month, days };
}

for (const [year, month, count] of [
    [2025, 2, 28],
    [2024, 2, 29],
    [2026, 4, 30],
    [2026, 12, 31],
]) {
    test("Full calendar month " + year + "-" + month, () => {
        const { dates, months } = statsRange("month", { year, month }, 0);
        assert.equal(dates.length, count);
        assert.deepEqual(months, [{ year, month }]);
        assert.equal(dates[0], Date.UTC(year, month - 1, 1));
        assert.equal(dates.at(-1), Date.UTC(year, month - 1, count));
    });
}
test("Seven UTC days span two years and include today only once", () => {
    const { dates, months } = week(Date.parse("2026-01-03T23:59:59.999Z"));
    assert.deepEqual(months, [
        { year: 2025, month: 12 },
        { year: 2026, month: 1 },
    ]);
    assert.deepEqual(dates.map(iso), [
        "2025-12-28",
        "2025-12-29",
        "2025-12-30",
        "2025-12-31",
        "2026-01-01",
        "2026-01-02",
        "2026-01-03",
    ]);
    const responses = months.map(empty);
    responses[0].days[26].newRequests = 15;
    responses[1].days[3].newRequests = 23;
    responses[0].days[30].newRequests = 3;
    responses[0].days[30].approved = 2;
    responses[1].days[2].newRequests = 4;
    responses[1].days[2].rejected = 1;
    const result = aggregateStats(dates, responses.reverse());
    assert.deepEqual(result.totals, { newRequests: 7, approved: 2, rejected: 1, pending: 4 });
    assert.equal(result.average, 1);
    assert.equal(result.approvalRate, 2 / 7);
    assert.equal(result.rejectionRate, 1 / 7);
});
test("Leap day and midnight boundary", () => {
    assert.equal(iso(week(Date.UTC(2024, 2, 6)).dates[0]), "2024-02-29");
    assert.equal(week(Date.UTC(2024, 2, 7)).months.length, 1);
    assert.equal(iso(week(Date.UTC(2025, 2, 6)).dates[0]), "2025-02-28");
});
test("Zero, missing and inconsistent responses are distinct", () => {
    const { dates, months } = week(Date.UTC(2024, 2, 6));
    const input = months.map(empty);
    const result = aggregateStats(dates, input);
    assert.equal(result.days.length, 7);
    assert.equal(result.average, 0);
    assert.equal(result.approvalRate, null);
    assert.equal(result.rejectionRate, null);
    assert.equal(
        result.days.every((day) => day.pending === 0 && day.newRequests === 0),
        true,
    );
    assert.equal(aggregateStats(dates, input.slice(1)), null);
    input[1].days[0].approved = 1;
    assert.equal(aggregateStats(dates, input), null);
    input[1].days.splice(0, 1);
    assert.equal(aggregateStats(dates, input), null);
});
