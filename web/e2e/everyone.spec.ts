import AxeBuilder from "@axe-core/playwright";
import type { Locator, Page } from "@playwright/test";
import { currentMonth } from "../src/dates";
import { expect, heading, newEmail, password, test, type Person } from "./person";
import { compose } from "./server";

const code = `<img src=x onerror="window.hacked=1"><script>window.hacked=1</script>`;

/** Someone with something on every page, including the longest texts and amounts. */
async function fill(person: Person): Promise<void> {
  const account = await person.createAccount(`${code} ${"W".repeat(30)}`);
  const day = `${currentMonth()}-01`;
  await person.addTransaction(account, day, -999999999999.99, "W".repeat(200), await person.category("Subscriptions"));
  await person.addTransaction(account, day, 999999999999.99, code, await person.category("Income"));
  await person.addTransaction(account, "2027-01-01", -10, code);
  await person.addTransaction(account, "2027-01-02", -10, code);
  await Promise.all(Array.from({ length: 48 }, (_, i) => person.addTransaction(account, "2020-01-01", -1 - i, `Old ${i}`)));
  await expect
    .poll(async () => (await person.send<{ alerts: unknown[] }>("GET", "/alerts")).alerts.length, { timeout: 20_000 })
    .toBe(1);
}

const pages: [address: string, ready: (page: Page) => Locator][] = [
  ["/accounts", (page) => page.getByRole("button", { name: /^Delete/ })],
  ["/import", (page) => page.getByRole("button", { name: "Import" })],
  ["/transactions", (page) => page.getByRole("button", { name: "Next" })],
  ["/reports", (page) => page.getByRole("region", { name: "By month in EUR" })],
  ["/alerts", (page) => page.getByRole("button", { name: "Dismiss" })],
  ["/alerts?status=dismissed", (page) => page.getByText("There are no dismissed alerts.")],
  ["/nothing", (page) => heading(page, "Page not found")],
];

async function check(page: Page, where: string): Promise<void> {
  const { violations } = await new AxeBuilder({ page }).analyze();
  expect.soft(violations.map(({ id, nodes }) => `${id}: ${nodes.map((node) => node.html).join(" ")}`), where).toEqual([]);
  const [content, screen] = await page.evaluate(() => [document.documentElement.scrollWidth, document.documentElement.clientWidth]);
  expect.soft(content, `${where} is wider than the screen`).toBeLessThanOrEqual(screen);
}

for (const width of [1280, 360]) {
  test(`every page is accessible and fits in ${width} pixels, with code shown as text`, async ({ page, alice }) => {
    test.setTimeout(60_000);
    const problems: string[] = [];
    page.on("console", (message) => message.type() === "error" && problems.push(message.text()));
    await page.setViewportSize({ width, height: 740 });
    for (const address of ["/app/login", "/app/register"]) {
      await page.goto(address);
      await expect(page.getByLabel("Password")).toBeVisible();
      await check(page, address);
    }

    await fill(alice);
    await alice.open(page, "/accounts");
    for (const [address, ready] of pages) {
      await page.goto(`/app${address}`);
      await expect(ready(page)).toBeVisible();
      await check(page, address);
    }

    await page.goto("/app/transactions");
    await expect(page.getByText(code, { exact: true }).first()).toBeVisible();

    await page.goto("/app/accounts");
    await page.getByRole("button", { name: /^Delete/ }).click();
    await expect(page.getByRole("dialog")).toBeVisible();
    await check(page, "the dialog to delete");
    await page.keyboard.press("Escape");
    await expect(page.getByRole("button", { name: /^Delete/ })).toBeFocused();

    await page.goto("/app/import");
    await page
      .getByLabel("File", { exact: true })
      .setInputFiles({ name: "s.csv", mimeType: "text/csv", buffer: Buffer.from(`Date,Text,Amount\n${code.replaceAll('"', "")}${"W".repeat(300)},Gym,x\n`) });
    await page.getByRole("button", { name: "Import" }).click();
    await expect(page.getByRole("alert")).toBeVisible();
    await check(page, "an import with missing data");
    await page.getByLabel("Date column").fill("Date");
    await page.getByLabel("Description column").fill("Text");
    await page.getByLabel("Amount column").fill("Amount");
    await page.getByLabel("Date format").selectOption("YYYY-MM-DD");
    await page.getByLabel("Delimiter").selectOption("comma");
    await page.getByLabel("Decimal separator").selectOption("dot");
    await page.getByRole("button", { name: "Import" }).click();
    await expect(page.getByRole("region", { name: "Result" }).getByRole("row")).toHaveCount(3);
    await check(page, "an import with errors");

    expect(await page.evaluate(() => "hacked" in window)).toBe(false);
    // Only the one of the address that is rejected on purpose: the import without data.
    expect(problems.filter((problem) => !problem.includes("status of 400"))).toEqual([]);
  });
}

/** Goes forward with the Tab key until reaching something, which must show that it has the focus. */
async function tabTo(page: Page, target: Locator): Promise<void> {
  await expect(target).toBeVisible();
  for (let i = 0; i < 60; i++) {
    await page.keyboard.press("Tab");
    if (await target.evaluate((element) => element === document.activeElement)) {
      expect(await target.evaluate((element) => getComputedStyle(element).outlineStyle)).toBe("solid");
      return;
    }
  }
  throw new Error(`The keyboard does not reach ${String(target)}`);
}

test("the main path can be done with the keyboard", async ({ page }) => {
  await page.goto("/app/register");
  await tabTo(page, page.getByLabel("Email"));
  await page.keyboard.type(newEmail());
  await tabTo(page, page.getByLabel("Password"));
  await page.keyboard.type(password);
  await page.keyboard.press("Enter");

  await tabTo(page, page.getByLabel("Name", { exact: true }));
  await page.keyboard.type("My bank");
  await tabTo(page, page.getByRole("button", { name: "Create account" }));
  await page.keyboard.press("Space");
  await expect(page.getByRole("button", { name: "Delete My bank" })).toBeVisible();

  await page.goto("/app/import");
  await tabTo(page, page.getByLabel("File", { exact: true }));
  // The window to choose the file belongs to the operating system.
  await page.getByLabel("File", { exact: true }).setInputFiles({
    name: "statement.csv",
    mimeType: "text/csv",
    buffer: Buffer.from("Date,Text,Amount\n2027-01-01,Gym,-10.00\n2027-01-02,Gym,-10.00\n"),
  });
  await tabTo(page, page.getByRole("region", { name: "First lines of the file" }));
  for (const [label, text] of [["Date column", "Date"], ["Description column", "Text"], ["Amount column", "Amount"]] as const) {
    await tabTo(page, page.getByLabel(label));
    await page.keyboard.type(text);
  }
  for (const [label, option] of [["Date format", "YYYY"], ["Delimiter", "Comma"], ["Decimal separator", "Dot"]] as const) {
    await tabTo(page, page.getByLabel(label));
    await page.keyboard.type(option);
  }
  await page.keyboard.press("Tab");
  await tabTo(page, page.getByRole("button", { name: "Import" }));
  await page.keyboard.press("Enter");
  await expect(page.getByRole("region", { name: "Result" })).toContainText("2 added");

  await tabTo(page, page.getByRole("link", { name: "See the transactions" }));
  await page.keyboard.press("Enter");
  await expect(heading(page, "Transactions")).toBeFocused();
  const category = page.getByLabel("Category of Gym, 1 Jan 2027");
  await tabTo(page, category);
  await page.keyboard.type("Health");
  await expect(category.locator("option:checked")).toHaveText("Health");

  await expect(async () => {
    await page.goto("/app/alerts");
    await expect(page.getByRole("button", { name: "Dismiss" })).toBeVisible({ timeout: 1000 });
  }).toPass();
  await tabTo(page, page.getByRole("button", { name: "Dismiss" }));
  await page.keyboard.press("Enter");
  await expect(page.getByText("There are no active alerts.")).toBeVisible();
});

test("nothing private is in the logs of the server or in the addresses", async ({ page, alice }) => {
  const secrets = ["Secret bank", "Secret gym", "7654.32", "secret-statement", alice.token, alice.email];
  const addresses: string[] = [];
  page.on("request", (request) => addresses.push(decodeURIComponent(request.url())));
  await alice.createAccount("Secret bank");
  await alice.open(page, "/import");
  await page.getByLabel("File", { exact: true }).setInputFiles({
    name: "secret-statement.csv",
    mimeType: "text/csv",
    buffer: Buffer.from("Date,Text,Amount\n2027-01-01,Secret gym,-7654.32\n"),
  });
  await page.getByLabel("Date column").fill("Date");
  await page.getByLabel("Description column").fill("Text");
  await page.getByLabel("Amount column").fill("Amount");
  await page.getByLabel("Date format").selectOption("YYYY-MM-DD");
  await page.getByLabel("Delimiter").selectOption("comma");
  await page.getByLabel("Decimal separator").selectOption("dot");
  await page.getByRole("button", { name: "Import" }).click();
  await page.getByRole("link", { name: "See the transactions" }).click();
  await page.getByLabel("Category of Secret gym, 1 Jan 2027").selectOption("Health");
  await page.getByLabel("Category", { exact: true }).selectOption("Health");
  await page.getByRole("button", { name: "Apply" }).click();
  await page.getByRole("link", { name: "Accounts" }).click();
  await page.getByRole("link", { name: "Transactions of Secret bank" }).click();
  await expect(page.getByLabel("Category of Secret gym, 1 Jan 2027")).toBeVisible();
  addresses.push(decodeURIComponent(page.url()));
  await page.getByRole("link", { name: "Reports" }).click();
  await expect(page.getByRole("region", { name: "By month in EUR" }).or(page.getByText("There are no transactions in these months."))).toBeVisible();

  const logs = compose("logs", "--no-color");
  expect(logs).toContain("Application started");
  for (const secret of secrets) {
    expect(logs.includes(secret), `${secret} is in the logs`).toBe(false);
    expect(addresses.filter((address) => address.includes(secret))).toEqual([]);
  }
});
