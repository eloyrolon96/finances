import { currentMonth, formatMonth, monthPeriod, monthsBefore } from "../src/dates";
import { expect, test } from "./person";

const month = currentMonth();
const { from } = monthPeriod(month);

test("shows the summary of the current month by currency, as the API gives it", async ({ page, alice }) => {
  const [bank, card] = [await alice.createAccount("My bank"), await alice.createAccount("My card", "USD")];
  const groceries = await alice.category("Groceries");
  await alice.addTransaction(bank, from, -1050.25, "Market", groceries);
  await alice.addTransaction(bank, from, 50, "Refund", groceries);
  await alice.addTransaction(bank, from, -3, "Unknown");
  await alice.addTransaction(bank, from, 2000, "Salary");
  await alice.addTransaction(bank, from, -300, "To savings", await alice.category("Transfers"));
  await alice.addTransaction(bank, `${monthsBefore(month, 1)}-01`, -77, "Previous month");
  await alice.addTransaction(card, from, -8, "Cinema");
  await alice.open(page, "/reports");

  const euros = page.getByRole("region", { name: "Summary in EUR" });
  await expect(euros.getByRole("group", { name: "Spending" })).toHaveText(/1,003\.25\sEUR/);
  await expect(euros.getByRole("group", { name: "Income" })).toHaveText(/2,000\.00\sEUR/);
  await expect(euros.getByRole("group", { name: "Difference" })).toHaveText(/996\.75\sEUR/);
  const spending = euros.getByRole("table", { name: "Spending by category" }).getByRole("row");
  await expect(spending.nth(1)).toContainText(/Groceries.*1,000\.25\sEUR.*2/);
  await expect(spending.nth(2)).toContainText(/Without a category.*3\.00\sEUR.*1/);
  await expect(euros).toContainText("1 transaction in excluded categories was left out");
  await expect(page.getByRole("region", { name: "Summary in USD" })).toContainText("8.00 USD");
  await expect(page.getByRole("region", { name: "By month in EUR" })).toBeVisible();
  const widths = await euros.locator(".bar.spending").evaluateAll((bars) => bars.map((bar) => parseFloat((bar as HTMLElement).style.width)));
  expect(widths[0]).toBe(100);
  expect(widths[1]).toBeCloseTo(0.3, 2);

  await page.getByLabel("Account", { exact: true }).selectOption("My card");
  await page.getByRole("button", { name: "Apply" }).first().click();
  await expect(euros).toHaveCount(0);
  await expect(page.getByRole("region", { name: "Summary in USD" })).toBeVisible();
  await expect(page.getByRole("region", { name: "By month in USD" })).toBeVisible();
  await expect(page.getByRole("region", { name: "By month in EUR" })).toHaveCount(0);

  await page.getByLabel("From", { exact: true }).fill("");
  await page.getByRole("button", { name: "Apply" }).first().click();
  await expect(page.getByLabel("From", { exact: true })).toHaveValue(from);
});

test("shows the last 12 months with the same numbers in a table, and another period", async ({ page, alice }) => {
  const account = await alice.createAccount();
  await alice.addTransaction(account, from, -20, "Gym");
  await alice.addTransaction(account, `${monthsBefore(month, 11)}-01`, 30, "Gift");
  await alice.addTransaction(account, `${monthsBefore(month, 12)}-01`, -500, "Too old");
  await alice.open(page, "/reports");

  const table = page.getByRole("region", { name: "By month in EUR" }).getByRole("table");
  const rows = table.getByRole("row");
  await expect(rows).toHaveCount(13);
  await expect(rows.nth(1)).toContainText(formatMonth(`${monthsBefore(month, 11)}-01`));
  await expect(rows.nth(1)).toContainText(/0\.00\sEUR.*30\.00\sEUR.*30\.00\sEUR/);
  await expect(rows.nth(12)).toContainText(formatMonth(from));
  await expect(rows.nth(12)).toContainText(/20\.00\sEUR.*0\.00\sEUR.*-20\.00\sEUR/);
  // The two first bars are of the first month, and the two last ones of the last month.
  await expect(page.locator(".column")).toHaveCount(24);
  const heights = await page.locator(".column").evaluateAll((bars) => bars.map((bar) => (bar as HTMLElement).style.height));
  expect(heights.map(parseFloat).map(Math.round)).toEqual([0, 100, ...Array<number>(20).fill(0), 67, 0]);

  await page.getByLabel("First month").fill(monthsBefore(month, 12));
  await page.getByLabel("Last month").fill(monthsBefore(month, 12));
  await page.getByRole("button", { name: "Apply" }).last().click();
  await expect(rows).toHaveCount(2);
  await expect(rows.nth(1)).toContainText("500.00 EUR");
});

test("explains a period without transactions and a wrong one", async ({ page, alice }) => {
  await alice.createAccount();
  await alice.open(page, "/reports?from=2027-01-01&to=2027-01-31");
  await expect(page.getByText("There are no transactions in this period.")).toBeVisible();
  await expect(page.getByText("There are no transactions in these months.")).toBeVisible();

  await page.getByLabel("To", { exact: true }).fill("2026-01-01");
  await page.getByRole("button", { name: "Apply" }).first().click();
  await expect(page.getByLabel("To", { exact: true })).toHaveAccessibleDescription("The period ends before it starts.");

  await page.getByLabel("First month").fill("2020-01");
  await page.getByRole("button", { name: "Apply" }).last().click();
  await expect(page.getByLabel("Last month")).toHaveAccessibleDescription(/There can be at most 36 months\./);
});
