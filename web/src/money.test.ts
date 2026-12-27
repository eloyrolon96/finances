import { expect, test } from "vitest";
import { formatAmount, share } from "./money";

test.each([
  ["-12.3", "EUR", "-12.30 EUR"],
  ["0", "EUR", "0.00 EUR"],
  ["999.99", "USD", "999.99 USD"],
  ["-1000.00", "DKK", "-1,000.00 DKK"],
  // As a number, JavaScript rounds these ones.
  ["9999999999999999.99", "EUR", "9,999,999,999,999,999.99 EUR"],
  ["-123456789012345678901.25", "EUR", "-123,456,789,012,345,678,901.25 EUR"],
])("shows %s %s as %s", (amount, currency, expected) => {
  expect(formatAmount(amount, currency).replaceAll("\u00a0", " ")).toBe(expected);
});

test("the length of a bar is a part of the largest amount", () => {
  expect(share("50.00", "200.00")).toBe(25);
  expect(share("200.00", "200.00")).toBe(100);
  expect(share("0", "0")).toBe(0);
  expect(share("0.01", "1000000.00")).toBeGreaterThan(0);
});
