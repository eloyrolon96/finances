import { expect, test } from "./person";

test("the root address opens the page, which only loads its own files", async ({ page, baseURL }) => {
  const requests: string[] = [];
  const problems: string[] = [];
  page.on("request", (request) => requests.push(request.url()));
  page.on("console", (message) => message.type() === "error" && problems.push(message.text()));

  await page.goto("/");

  await expect(page).toHaveURL(/\/app/);
  await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
  expect(requests.filter((url) => !url.startsWith(baseURL!))).toEqual([]);
  expect(problems).toEqual([]);
});
