import { test as base, expect, type APIRequestContext, type Page } from "@playwright/test";
import { randomUUID } from "node:crypto";

export const password = "a nice long password";
export const newEmail = () => `${randomUUID()}@example.com`;

/** Someone registered and logged in, who prepares their data directly in the API. */
export class Person {
  constructor(
    private readonly http: APIRequestContext,
    readonly email: string,
    readonly token: string,
  ) {}

  static async register(http: APIRequestContext): Promise<Person> {
    const data = { email: newEmail(), password };
    expect((await http.post("/users", { data })).status()).toBe(201);
    const session = (await (await http.post("/sessions", { data })).json()) as { token: string };
    return new Person(http, data.email, session.token);
  }

  async send<T>(method: string, path: string, data?: object): Promise<T> {
    const response = await this.http.fetch(path, { method, data, headers: { Authorization: `Bearer ${this.token}` } });
    expect(response.ok(), `${method} ${path}: ${response.status()} ${await response.text()}`).toBe(true);
    const text = await response.text();
    return (text === "" ? undefined : JSON.parse(text)) as T;
  }

  async createAccount(name = "My bank", currency = "EUR"): Promise<string> {
    return (await this.send<{ id: string }>("POST", "/accounts", { name, type: "bank", currency })).id;
  }

  async addTransaction(account: string, date: string, amount: number, description: string, categoryId?: string): Promise<string> {
    const body = { date, amount, description, ...(categoryId && { categoryId }) };
    return (await this.send<{ id: string }>("POST", `/accounts/${account}/transactions`, body)).id;
  }

  async category(name: string): Promise<string> {
    const categories = await this.send<{ id: string; name: string }[]>("GET", "/categories");
    return categories.find((category) => category.name === name)!.id;
  }

  /** Opens an address of the page, already logged in. */
  async open(page: Page, address: string): Promise<void> {
    await page.goto("/app/login");
    await page.evaluate((token) => localStorage.setItem("finances.token", token), this.token);
    await page.goto(`/app${address}`);
  }
}

export const test = base.extend<{ alice: Person }>({
  alice: async ({ request }, provide) => provide(await Person.register(request)),
});

export { expect };

export async function logIn(page: Page, email: string, secret = password): Promise<void> {
  await page.getByLabel("Email").fill(email);
  await page.getByLabel("Password").fill(secret);
  await page.getByRole("button", { name: "Log in" }).click();
}

export const heading = (page: Page, name: string) => page.getByRole("heading", { level: 1, name, exact: true });
