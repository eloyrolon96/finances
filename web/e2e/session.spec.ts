import { expect, heading, logIn, newEmail, password, Person, test } from "./person";

test("a new person registers and sees how to start", async ({ page }) => {
  await page.goto("/");
  await expect(heading(page, "Log in")).toBeVisible();
  await page.getByRole("link", { name: "Register" }).click();
  await page.getByLabel("Email").fill(newEmail());
  await page.getByLabel("Password").fill(password);
  await page.getByRole("button", { name: "Register" }).click();

  await expect(heading(page, "Accounts")).toBeVisible();
  await expect(page.getByText("Start by creating an account")).toBeVisible();
});

test("the session stays when reloading, and its addresses can be opened directly", async ({ page, alice }) => {
  await page.goto("/app/login");
  await logIn(page, alice.email);
  await expect(heading(page, "Accounts")).toBeVisible();

  await page.reload();
  await expect(heading(page, "Accounts")).toBeVisible();
  await page.goto("/app/reports");
  await expect(heading(page, "Reports")).toBeVisible();
});

test("logging out ends the session in the API, and going back shows nothing", async ({ page, alice, request }) => {
  await alice.createAccount("Secret bank");
  await alice.open(page, "/accounts");
  await expect(page.getByText("Secret bank")).toBeVisible();

  await page.getByRole("button", { name: "Log out" }).click();
  await expect(heading(page, "Log in")).toBeVisible();
  const response = await request.get("/users/me", { headers: { Authorization: `Bearer ${alice.token}` } });
  expect(response.status()).toBe(401);

  await page.goBack();
  await expect(heading(page, "Log in")).toBeVisible();
  await expect(page.getByText("Secret bank")).toHaveCount(0);
});

test("after the session expires, logging in returns to the same place", async ({ page, alice }) => {
  const account = await alice.createAccount();
  await alice.open(page, "/accounts");
  await expect(page.getByText("My bank")).toBeVisible();
  await alice.send("DELETE", "/sessions/current");

  await page.goto(`/app/transactions?account=${account}&from=2027-01-01`);
  await expect(page.getByText("Your session has expired")).toBeVisible();
  await logIn(page, alice.email);

  await expect(heading(page, "Transactions")).toBeVisible();
  await expect(page).toHaveURL(`/app/transactions?account=${account}&from=2027-01-01`);
});

test("logging out with a session that had expired does not lead the next person to the same place", async ({ page, alice, request }) => {
  const account = await alice.createAccount();
  await alice.open(page, `/transactions?account=${account}`);
  await expect(page.getByText("This account has no transactions yet.")).toBeVisible();
  await alice.send("DELETE", "/sessions/current");

  await page.getByRole("button", { name: "Log out" }).click();
  await expect(heading(page, "Log in")).toBeVisible();
  await expect(page.getByText("Your session has expired")).toHaveCount(0);
  await logIn(page, (await Person.register(request)).email);

  await expect(page).toHaveURL("/app/accounts");
});

test("logging out in a tab closes the others", async ({ page, context, alice }) => {
  await alice.open(page, "/accounts");
  const other = await context.newPage();
  await other.goto("/app/accounts");

  await other.getByRole("button", { name: "Log out" }).click();

  await expect(heading(page, "Log in")).toBeVisible();
});

test("a second person in the same browser sees nothing of the first one", async ({ page, alice, request }) => {
  const account = await alice.createAccount("Alice bank");
  await alice.addTransaction(account, "2027-01-01", -10, "Alice gym");
  await alice.open(page, `/transactions?account=${account}`);
  await expect(page.getByText("Alice gym")).toBeVisible();
  await page.getByRole("button", { name: "Log out" }).click();
  const bob = await Person.register(request);
  await logIn(page, bob.email);

  await expect(page.getByText("Start by creating an account")).toBeVisible();
  // Even with an address of the first one.
  await page.goto(`/app/transactions?account=${account}`);
  await expect(page.getByText("Create an account first")).toBeVisible();
  await expect(page.getByText("Alice")).toHaveCount(0);
});

test("wrong data appears next to its field, and what was written stays", async ({ page, alice }) => {
  await page.goto("/app/register");
  await page.getByLabel("Email").fill("not an email");
  await page.getByLabel("Password").fill("short");
  await page.getByRole("button", { name: "Register" }).click();
  await expect(page.getByLabel("Email")).toHaveAccessibleDescription("The email is not valid.");
  await expect(page.getByLabel("Email")).toBeFocused();
  await expect(page.getByLabel("Password")).toHaveAccessibleDescription(/between 12 and 128 characters/);
  await expect(page.getByLabel("Email")).toHaveValue("not an email");
  await expect(page.getByLabel("Password")).toHaveValue("short");

  await page.getByLabel("Email").fill(alice.email);
  await page.getByLabel("Password").fill(password);
  await page.getByRole("button", { name: "Register" }).click();
  await expect(page.getByLabel("Email")).toHaveAccessibleDescription("A user with that email already exists.");
  await expect(page.getByLabel("Email")).toBeFocused();
});

test("a wrong password and a blocked login are explained", async ({ page, alice }) => {
  await page.goto("/app/login");
  await logIn(page, alice.email, "another password");
  await expect(page.getByRole("alert")).toHaveText("The email or the password is incorrect.");
  await expect(page.getByLabel("Email")).toHaveValue(alice.email);

  const button = page.getByRole("button", { name: "Log in" });
  for (let i = 0; i < 5; i++) {
    const answer = page.waitForResponse("**/sessions");
    await button.click();
    await answer;
    await expect(button).toBeEnabled();
  }
  await expect(page.getByRole("alert")).toHaveText("Too many failed attempts. Try again later.");
});

test("without an answer from the API it can be retried", async ({ page, alice }) => {
  await page.goto("/app/login");
  await page.route("**/sessions", (route) => route.abort());
  await logIn(page, alice.email);
  await expect(page.getByRole("alert")).toHaveText("The app is not responding. Check your connection and try again.");

  await page.unroute("**/sessions");
  await page.getByRole("button", { name: "Log in" }).click();
  await expect(heading(page, "Accounts")).toBeVisible();
});

test("an address that does not exist says so", async ({ page, alice }) => {
  await alice.open(page, "/nothing");
  await expect(heading(page, "Page not found")).toBeVisible();
  await page.getByRole("link", { name: "Go to your accounts" }).click();
  await expect(heading(page, "Accounts")).toBeVisible();
});
