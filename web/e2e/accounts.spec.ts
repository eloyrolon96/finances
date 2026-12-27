import { expect, test } from "./person";

test("creates, renames and deletes an account without reloading", async ({ page, alice }) => {
  await alice.open(page, "/accounts");
  await page.getByLabel("Name", { exact: true }).fill("My bank");
  await page.getByLabel("Type").selectOption("Bank");
  await page.getByLabel("Currency").selectOption("DKK");
  await page.getByRole("button", { name: "Create account" }).click();
  const accounts = page.getByRole("list", { name: "Your accounts" }).getByRole("listitem");
  await expect(accounts).toHaveCount(1);
  await expect(accounts).toContainText("My bank");
  await expect(accounts).toContainText("DKK");
  await expect(page.getByLabel("Name", { exact: true })).toHaveValue("");

  await page.getByRole("button", { name: "Rename My bank" }).click();
  await expect(page.getByLabel("New name")).toBeFocused();
  await page.getByLabel("New name").fill("Other bank");
  await page.keyboard.press("Enter");
  await expect(accounts).toContainText("Other bank");

  await page.getByRole("button", { name: "Delete Other bank" }).click();
  const dialog = page.getByRole("dialog", { name: "Delete Other bank?" });
  await dialog.getByRole("button", { name: "Cancel" }).click();
  await expect(accounts).toHaveCount(1);
  await page.getByRole("button", { name: "Delete Other bank" }).click();
  await dialog.getByRole("button", { name: "Delete" }).click();
  await expect(page.getByText("Start by creating an account")).toBeVisible();
});

test("explains why an account cannot be created, renamed or deleted", async ({ page, alice }) => {
  const account = await alice.createAccount();
  await alice.addTransaction(account, "2027-01-01", -10, "Gym");
  await alice.open(page, "/accounts");

  await page.getByLabel("Name", { exact: true }).fill("n".repeat(101));
  await page.getByLabel("Currency").selectOption("USD");
  await page.getByRole("button", { name: "Create account" }).click();
  await expect(page.getByLabel("Name", { exact: true })).toHaveAccessibleDescription(/between 1 and 100 characters/);
  await expect(page.getByLabel("Name", { exact: true })).toHaveValue("n".repeat(101));
  await expect(page.getByLabel("Currency")).toHaveValue("USD");

  await page.getByRole("button", { name: "Rename My bank" }).click();
  await page.getByLabel("New name").fill("");
  await page.getByRole("button", { name: "Save" }).click();
  await expect(page.getByLabel("New name")).toHaveAccessibleDescription(/between 1 and 100 characters/);
  await page.getByRole("button", { name: "Cancel" }).click();

  await page.getByRole("button", { name: "Delete My bank" }).click();
  await page.getByRole("dialog").getByRole("button", { name: "Delete" }).click();
  await expect(page.getByRole("dialog").getByRole("alert")).toHaveText("The account has transactions.");
});

test("pressing twice creates a single account", async ({ page, alice }) => {
  await alice.open(page, "/accounts");
  await page.getByLabel("Name", { exact: true }).fill("My bank");
  await page.getByRole("button", { name: "Create account" }).evaluate((button: HTMLButtonElement) => {
    button.click();
    button.click();
  });

  await expect(page.getByRole("button", { name: "Delete My bank" })).toBeVisible();
  expect(await alice.send<unknown[]>("GET", "/accounts")).toHaveLength(1);
});

test("a list that cannot be loaded can be retried", async ({ page, alice }) => {
  await alice.createAccount();
  await page.route("**/accounts", (route) => (route.request().resourceType() === "fetch" ? route.fulfill({ status: 500 }) : route.continue()));
  await alice.open(page, "/accounts");
  await expect(page.getByRole("alert")).toContainText("Something went wrong. Try again in a moment.");

  await page.unroute("**/accounts");
  await page.getByRole("button", { name: "Try again" }).click();
  await expect(page.getByText("My bank")).toBeVisible();
});
