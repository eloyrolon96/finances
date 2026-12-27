import type { Page } from "@playwright/test";
import { readFileSync } from "node:fs";
import { expect, test } from "./person";

const sample = readFileSync(new URL("../../docs/examples/sample-statement.csv", import.meta.url));

const choose = (page: Page, buffer: Buffer) =>
  page.getByLabel("File", { exact: true }).setInputFiles({ name: "statement.csv", mimeType: "text/csv", buffer });

async function describe(page: Page, amounts = () => page.getByLabel("Amount column").fill("Amount")): Promise<void> {
  await page.getByLabel("Date column").fill("Date");
  await page.getByLabel("Description column").fill("Details");
  await amounts();
  await page.getByLabel("Date format").selectOption("DD/MM/YYYY");
  await page.getByLabel("Delimiter").selectOption("semicolon");
  await page.getByLabel("Decimal separator").selectOption("comma");
  await page.getByLabel("Row with the column names").fill("2");
}

test("shows the first 10 lines in both encodings, without sending anything", async ({ page, alice }) => {
  await alice.createAccount();
  await alice.open(page, "/import");
  const sent: string[] = [];
  page.on("request", (request) => request.method() === "POST" && sent.push(request.url()));
  const text = ["Fecha;Descripción", ...Array.from({ length: 12 }, (_, i) => `row ${i + 2};Café`)].join("\r\n");
  const lines = page.getByRole("region", { name: "First lines of the file" }).getByRole("listitem");

  for (const encoding of ["utf8", "latin1"] as const) {
    await choose(page, Buffer.from(text, encoding));
    await expect(lines).toHaveCount(10);
    await expect(lines.first()).toHaveText("Fecha;Descripción");
    await expect(lines.last()).toHaveText("row 10;Café");
  }
  expect(sent).toEqual([]);
});

test("imports a statement and shows the result, also the second time", async ({ page, alice }) => {
  await alice.createAccount();
  await alice.open(page, "/import");
  await choose(page, sample);
  await describe(page);
  await page.getByRole("button", { name: "Import" }).click();

  const result = page.getByRole("region", { name: "Result" });
  await expect(result).toContainText("4 rows read");
  await expect(result).toContainText("4 added");
  await expect(result).toContainText("0 skipped");
  await page.reload();
  await expect(result).toContainText("4 added");

  await choose(page, sample);
  await describe(page);
  await page.getByRole("button", { name: "Import" }).click();
  await expect(result).toContainText("0 added");
  await expect(result).toContainText("4 skipped");

  await result.getByRole("link", { name: "See the transactions" }).click();
  await expect(page.getByText("January rent")).toBeVisible();
});

test("imports two columns of amounts, and a card that shows purchases as positive", async ({ page, alice }) => {
  await alice.createAccount();
  await alice.open(page, "/import");
  await choose(page, Buffer.from("\nDate;Details;Out;In\n01/02/2027;Gym;10,00;\n02/02/2027;Salary;;20,00\n"));
  await page.getByLabel("Two columns").check();
  await describe(page, async () => {
    await page.getByLabel("Money out column").fill("Out");
    await page.getByLabel("Money in column").fill("In");
  });
  await page.getByRole("button", { name: "Import" }).click();
  const result = page.getByRole("region", { name: "Result" });
  await expect(result).toContainText("2 added");

  await choose(page, Buffer.from("\nDate;Details;Amount\n03/02/2027;Shoes;30,00\n"));
  await page.getByLabel("One column").check();
  await page.getByLabel("Amount column").fill("Amount");
  await page.getByLabel("Purchases are positive").check();
  await page.getByRole("button", { name: "Import" }).click();
  await expect(result).toContainText("1 added");

  await result.getByRole("link", { name: "See the transactions" }).click();
  await expect(page.locator(".transaction .amount")).toHaveText([/^-30\.00/, /^20\.00/, /^-10\.00/]);
});

test("says when there are more errors than the ones it shows", async ({ page, alice }) => {
  await alice.createAccount();
  await alice.open(page, "/import");
  await choose(page, Buffer.from("\nDate;Details;Amount\n" + "01/02/2027;Gym;x\n".repeat(120)));
  await describe(page);
  await page.getByRole("button", { name: "Import" }).click();
  await expect(page.getByText("These are the first 100 of 120 errors.")).toBeVisible();
});

test("explains each wrong row, and the form is still there to try again", async ({ page, alice }) => {
  await alice.createAccount();
  await alice.open(page, "/import");
  await choose(page, Buffer.from("Bank\nDate;Details;Amount\n31/02/2027;Gym;-10,00\n01/02/2027;Gym;ten\n"));
  await describe(page);
  await page.getByRole("button", { name: "Import" }).click();

  const result = page.getByRole("region", { name: "Result" });
  await expect(result).toContainText("The file has invalid rows. Nothing was imported.");
  const rows = result.getByRole("row");
  await expect(rows).toHaveCount(3);
  await expect(rows.nth(1)).toContainText(/3.*date.*The date is missing, does not exist/);
  await expect(rows.nth(2)).toContainText(/4.*amount.*The amount is not valid/);
  await expect(page.getByLabel("Date column")).toHaveValue("Date");

  await page.getByLabel("Date column").fill("Day");
  await page.getByRole("button", { name: "Import" }).click();
  await expect(result).toContainText("The file does not have the column given in “Date column”.");
});

test("what is missing appears next to its field, and what was written stays", async ({ page, alice }) => {
  await alice.createAccount();
  await alice.open(page, "/import");
  await page.getByLabel("Description column").fill("Details");
  await page.getByLabel("Two columns").check();
  await page.getByRole("button", { name: "Import" }).click();

  await expect(page.getByLabel("File", { exact: true })).toHaveAccessibleDescription(/The file is missing/);
  await expect(page.getByLabel("Date column")).toHaveAccessibleDescription("The column name is missing.");
  await expect(page.getByLabel("Money out column")).toHaveAccessibleDescription("The column name is missing.");
  await expect(page.getByLabel("Date format")).toHaveAccessibleDescription(/It must be one of these options: YYYY-MM-DD/);
  await expect(page.getByLabel("Description column")).toHaveValue("Details");
});

test("a file that is too large is not sent", async ({ page, alice }) => {
  await alice.createAccount();
  await alice.open(page, "/import");
  await choose(page, Buffer.alloc(5 * 1024 * 1024 + 1, "a"));
  await page.getByRole("button", { name: "Import" }).click();
  await expect(page.getByLabel("File", { exact: true })).toHaveAccessibleDescription(/The file is over 5 MB/);
});

test("without accounts it says what to do first", async ({ page, alice }) => {
  await alice.open(page, "/import");
  await page.getByRole("link", { name: "Create an account first" }).click();
  await expect(page).toHaveURL("/app/accounts");
});
