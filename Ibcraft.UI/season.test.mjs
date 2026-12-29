import test from "node:test";
import assert from "node:assert/strict";
import { isWinter, untilTomorrow } from "./.next/tests/season.js";

for (const [day, snowy, next] of [
    ["2026-11-30", false, true],
    ["2026-12-01", true, true],
    ["2026-12-31", true, true],
    ["2027-01-01", true, true],
    ["2027-02-28", true, false],
    ["2028-02-28", true, true],
    ["2028-02-29", true, false],
    ["2028-03-01", false, false],
]) {
    test(`Local midnight after ${day}`, () => {
        const now = new Date(day + "T23:59:59.999");
        assert.equal(isWinter(now), snowy);
        assert.equal(untilTomorrow(now), 1);
        assert.equal(isWinter(new Date(now.getTime() + untilTomorrow(now))), next);
    });
}
