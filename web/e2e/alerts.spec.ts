import type { Page } from "@playwright/test";
import { expect, test, type Person } from "./person";

const alerts = (page: Page) => page.getByRole("list", { name: "Alerts" }).locator(":scope > li");

const waitForAlerts = (person: Person, count: number) =>
  expect
    .poll(async () => (await person.send<{ alerts: unknown[] }>("GET", "/alerts")).alerts.length, { timeout: 20_000 })
    .toBe(count);

test("explains each alert, dismisses it and restores it", async ({ page, alice }) => {
  const account = await alice.createAccount();
  await alice.addTransaction(account, "2027-01-01", -10, "Gym");
  await alice.addTransaction(account, "2027-01-02", -10, "Gym");
  await alice.addTransaction(account, "2026-11-01", -9.99, "Stream");
  await alice.addTransaction(account, "2026-12-01", -9.99, "Stream");
  await alice.addTransaction(account, "2027-01-03", -12.99, "Stream");
  await waitForAlerts(alice, 2);
  await alice.open(page, "/accounts");
  await page.getByRole("link", { name: "Alerts 2 active" }).click();

  await expect(alerts(page)).toHaveCount(2);
  await expect(alerts(page).nth(0)).toContainText("Stream went up from 9.99 EUR to 12.99 EUR.");
  await expect(alerts(page).nth(0).getByRole("listitem")).toHaveCount(3);
  await expect(alerts(page).nth(1)).toContainText("Gym may have been charged twice: 10.00 EUR on 1 Jan 2027 and on 2 Jan 2027.");

  await alerts(page).nth(1).getByRole("button", { name: "Dismiss" }).click();
  await expect(alerts(page)).toHaveCount(1);
  await expect(page.getByRole("link", { name: "Alerts 1 active" })).toBeVisible();

  await page.getByRole("link", { name: "Dismissed" }).click();
  await expect(alerts(page)).toHaveCount(1);
  await expect(alerts(page)).toContainText("Gym");
  await page.reload();
  await alerts(page).getByRole("button", { name: "Restore" }).click();
  await expect(page.getByText("There are no dismissed alerts.")).toBeVisible();
  await expect(page.getByRole("link", { name: "Alerts 2 active" })).toBeVisible();
});

test("without alerts it says so, and the menu shows no number", async ({ page, alice }) => {
  await alice.open(page, "/alerts");
  await expect(page.getByText("There are no active alerts.")).toBeVisible();
  await expect(page.getByRole("link", { name: "Alerts", exact: true })).toBeVisible();
});

test("the number of the menu is updated when changing page", async ({ page, alice }) => {
  const account = await alice.createAccount();
  await alice.open(page, "/accounts");
  await expect(page.getByRole("button", { name: "Delete My bank" })).toBeVisible();
  await alice.addTransaction(account, "2027-01-01", -10, "Gym");
  await alice.addTransaction(account, "2027-01-02", -10, "Gym");
  await waitForAlerts(alice, 1);

  await page.getByRole("link", { name: "Reports" }).click();

  await expect(page.getByRole("link", { name: "Alerts 1 active" })).toBeVisible();
});

test("an alert that cannot be dismissed stays and says so", async ({ page, alice }) => {
  const account = await alice.createAccount();
  await alice.addTransaction(account, "2027-01-01", -10, "Gym");
  await alice.addTransaction(account, "2027-01-02", -10, "Gym");
  await waitForAlerts(alice, 1);
  await alice.open(page, "/alerts");
  await page.route("**/dismissal", (route) => route.abort());

  await page.getByRole("button", { name: "Dismiss" }).click();

  await expect(page.getByRole("alert")).toContainText("The app is not responding.");
  await expect(alerts(page)).toHaveCount(1);
});
