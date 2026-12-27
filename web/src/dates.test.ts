import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { currentMonth, formatDate, formatMonth, monthsBefore, monthPeriod } from "./dates";

beforeEach(() => void vi.useFakeTimers());
afterEach(() => void vi.useRealTimers());

test("the current month is the one of the person's calendar", () => {
  vi.setSystemTime(new Date(2027, 1, 28, 23, 59));
  expect(currentMonth()).toBe("2027-02");
  vi.setSystemTime(new Date(2027, 2, 1, 0, 1));
  expect(currentMonth()).toBe("2027-03");
});

test("a month goes from its first day to its last one", () => {
  expect(monthPeriod("2027-02")).toEqual({ from: "2027-02-01", to: "2027-02-28" });
  expect(monthPeriod("2028-02")).toEqual({ from: "2028-02-01", to: "2028-02-29" });
  expect(monthPeriod("2027-12")).toEqual({ from: "2027-12-01", to: "2027-12-31" });
});

test("goes back over the end of the year", () => {
  expect(monthsBefore("2027-03", 11)).toBe("2026-04");
  expect(monthsBefore("2027-12", 11)).toBe("2027-01");
});

test("dates are the same in any time zone", () => {
  expect(formatDate("2027-01-02")).toBe("2 Jan 2027");
  expect(formatMonth("2027-01-01")).toBe("Jan 2027");
});
