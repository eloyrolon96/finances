import type { Page } from "@playwright/test";
import { expect, heading, test } from "./person";

const rows = (page: Page) => page.getByRole("list", { name: "Transactions" }).getByRole("listitem");

test("shows each transaction, and the filters stay when reloading", async ({ page, alice }) => {
  const account = await alice.createAccount();
  const groceries = await alice.category("Groceries");
  await alice.addTransaction(account, "2027-01-01", -1234.5, "Market", groceries);
  await alice.addTransaction(account, "2027-01-15", -10, "Gym");
  await alice.addTransaction(account, "2027-02-01", 2000, "Salary");
  await alice.open(page, "/transactions");

  await expect(rows(page)).toHaveCount(3);
  await expect(rows(page).nth(0)).toContainText("Salary");
  await expect(rows(page).nth(2)).toContainText("Market");
  await expect(rows(page).nth(2)).toContainText("1 Jan 2027");
  await expect(rows(page).nth(2)).toContainText("-1,234.50 EUR");
  await expect(rows(page).nth(2).getByRole("combobox")).toHaveValue(groceries);

  await page.getByLabel("To", { exact: true }).fill("2027-01-31");
  await page.getByLabel("Category", { exact: true }).selectOption("Without a category");
  await page.getByRole("button", { name: "Apply" }).click();
  await expect(rows(page)).toHaveCount(1);
  await expect(rows(page)).toContainText("Gym");

  await page.reload();
  await expect(rows(page)).toHaveCount(1);
  await expect(page.getByLabel("To", { exact: true })).toHaveValue("2027-01-31");
  await expect(page.getByLabel("Category", { exact: true })).toHaveValue("none");
  await page.goBack();
  await expect(rows(page)).toHaveCount(3);
  await expect(page.getByLabel("To", { exact: true })).toHaveValue("");
});

test("goes through all the pages", async ({ page, alice }) => {
  const account = await alice.createAccount();
  await Promise.all(Array.from({ length: 51 }, (_, i) => alice.addTransaction(account, i === 0 ? "2026-12-31" : "2027-01-01", -1 - i, `Item ${i}`)));
  await alice.open(page, "/transactions");
  await expect(rows(page)).toHaveCount(50);
  await expect(page.getByRole("button", { name: "Previous" })).toBeDisabled();

  await page.getByRole("button", { name: "Next" }).click();
  await expect(rows(page)).toHaveCount(1);
  await expect(rows(page)).toContainText("Item 0");
  await expect(page.getByRole("button", { name: "Next" })).toBeDisabled();
  await page.reload();
  await expect(rows(page)).toContainText("Item 0");

  await page.getByRole("button", { name: "Previous" }).click();
  await expect(rows(page)).toHaveCount(50);

  await page.getByRole("button", { name: "Next" }).click();
  await page.getByLabel("From", { exact: true }).fill("2027-01-01");
  await page.getByRole("button", { name: "Apply" }).click();
  await expect(rows(page)).toHaveCount(50);

  await page.goto("/app/transactions?to=2026-12-31&page=99");
  await page.getByRole("link", { name: "Go to the first one" }).click();
  await expect(rows(page)).toHaveCount(1);
  await expect(page).toHaveURL("/app/transactions?to=2026-12-31");
});

test("changes and removes the category", async ({ page, alice }) => {
  const account = await alice.createAccount();
  const id = await alice.addTransaction(account, "2027-01-01", -10, "Gym");
  const groceries = await alice.category("Groceries");
  const saved = async () =>
    (await alice.send<{ categoryId: string | null }>("GET", `/accounts/${account}/transactions/${id}`)).categoryId;
  await alice.open(page, "/transactions");
  const category = page.getByLabel("Category of Gym, 1 Jan 2027");

  await category.selectOption("Groceries");
  await expect.poll(saved).toBe(groceries);
  await category.selectOption("No category");
  await expect.poll(saved).toBeNull();
  await page.reload();
  await expect(category).toHaveValue("");
});

test("choosing several categories quickly saves the last one", async ({ page, alice }) => {
  const account = await alice.createAccount();
  const id = await alice.addTransaction(account, "2027-01-01", -10, "Gym");
  const [groceries, transfers] = [await alice.category("Groceries"), await alice.category("Transfers")];
  await alice.open(page, "/transactions");
  const category = page.getByLabel("Category of Gym, 1 Jan 2027");
  await page.route("**/category", async (route) => {
    await new Promise((resolve) => setTimeout(resolve, 300));
    await route.continue();
  });

  await category.selectOption(groceries);
  await category.selectOption(transfers);

  await expect(category).toHaveValue(transfers);
  await expect
    .poll(async () => (await alice.send<{ categoryId: string }>("GET", `/accounts/${account}/transactions/${id}`)).categoryId)
    .toBe(transfers);
});

test("a category that cannot be saved goes back to the previous one", async ({ page, alice }) => {
  const account = await alice.createAccount();
  const groceries = await alice.category("Groceries");
  await alice.addTransaction(account, "2027-01-01", -10, "Gym", groceries);
  await alice.open(page, "/transactions");
  await page.route("**/category", (route) => route.fulfill({ status: 500 }));
  const category = page.getByLabel("Category of Gym, 1 Jan 2027");

  await category.selectOption("No category");

  await expect(page.getByRole("alert")).toHaveText("The category was not saved. Something went wrong. Try again in a moment.");
  await expect(category).toHaveValue(groceries);
});

test("leads to import into the same account", async ({ page, alice }) => {
  await alice.createAccount("First");
  const second = await alice.createAccount("Second");
  await alice.open(page, `/transactions?account=${second}`);
  await page.getByRole("link", { name: "Import a statement" }).click();
  await expect(heading(page, "Import")).toBeVisible();
  await expect(page.getByLabel("Account")).toHaveValue(second);
});

test("a date that is not complete is not ignored", async ({ page, alice }) => {
  const account = await alice.createAccount();
  await alice.addTransaction(account, "2027-01-01", -10, "Gym");
  await alice.open(page, "/transactions");
  const from = page.getByLabel("From", { exact: true });
  await from.focus();
  await page.keyboard.type("0102");
  await page.getByLabel("Category", { exact: true }).selectOption("Without a category");
  await page.getByRole("button", { name: "Apply" }).click();

  await expect(from).toBeFocused();
  await expect(page).not.toHaveURL(/category=/);
});

test("explains an empty list and a wrong period", async ({ page, alice }) => {
  await alice.createAccount();
  await alice.open(page, "/transactions");
  await expect(page.getByText("This account has no transactions yet.")).toBeVisible();

  await page.getByLabel("From", { exact: true }).fill("2027-02-01");
  await page.getByLabel("To", { exact: true }).fill("2027-01-01");
  await page.getByRole("button", { name: "Apply" }).click();
  await expect(page.getByLabel("To", { exact: true })).toHaveAccessibleDescription("The period ends before it starts.");

  await page.getByLabel("To", { exact: true }).fill("2027-02-02");
  await page.getByRole("button", { name: "Apply" }).click();
  await expect(page.getByText("No transactions match these filters.")).toBeVisible();
});
