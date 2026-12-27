import { beforeEach, expect, test, vi } from "vitest";
import { ApiError, request } from "./api";
import { session } from "./session";

function respond(status: number, body?: unknown) {
  const text = typeof body === "string" ? body : JSON.stringify(body);
  return vi.spyOn(globalThis, "fetch").mockResolvedValue(new Response(body === undefined ? null : text, { status }));
}

const failure = (promise: Promise<unknown>) =>
  promise.then(
    () => Promise.reject(new Error("It did not fail.")),
    (error: unknown) => error as ApiError,
  );

beforeEach(() => {
  localStorage.clear();
  session.start("token-1");
});

test("sends the session in the header and never keeps the response", async () => {
  const fetch = respond(200, []);

  await request("GET", "/accounts");

  const [address, options] = fetch.mock.calls[0]!;
  expect(address).toBe("/accounts");
  expect(options).toMatchObject({ method: "GET", cache: "no-store", headers: { Authorization: "Bearer token-1" } });
});

test("amounts arrive exactly as the API wrote them, and other numbers are numbers", async () => {
  respond(200, '{"amount":-9999999999999999.90,"spending":0.10,"income":0,"difference":5,"transactions":3}');

  expect(await request("GET", "/x")).toEqual({
    amount: "-9999999999999999.90",
    spending: "0.10",
    income: "0",
    difference: "5",
    transactions: 3,
  });
});

test("a response without content is not an error", async () => {
  respond(204);
  expect(await request("DELETE", "/accounts/1")).toBeUndefined();
});

test("gives the error of each field", async () => {
  respond(400, { title: "One or more validation errors occurred.", errors: { name: ["Too long.", "Other."], type: ["Wrong."] } });

  const error = await failure(request("POST", "/accounts", {}));

  expect(error.fields).toEqual({ name: "Too long.", type: "Wrong." });
});

test.each([
  [409, { title: "Conflict", detail: "The account has transactions." }, "The account has transactions."],
  [429, { detail: "Too many failed attempts. Try again later." }, "Too many failed attempts. Try again later."],
  [404, { title: "Not Found" }, "This no longer exists, or it is not yours."],
  [413, "", "The file is too large."],
  [500, "<html>", "Something went wrong. Try again in a moment."],
  [503, { detail: "internal" }, "Something went wrong. Try again in a moment."],
])("explains a %i", async (status, body, message) => {
  respond(status, body);
  expect((await failure(request("GET", "/x"))).message).toBe(message);
});

test("explains that there is no connection, or that it takes too long", async () => {
  for (const cause of [new TypeError("Failed to fetch"), new DOMException("", "TimeoutError")]) {
    vi.spyOn(globalThis, "fetch").mockRejectedValue(cause);
    const error = await failure(request("GET", "/x"));
    expect(error).toBeInstanceOf(ApiError);
    expect(error.message).toBe("The app is not responding. Check your connection and try again.");
  }
});

test("stops waiting after 30 seconds", async () => {
  const limit = new AbortController();
  const timeout = vi.spyOn(AbortSignal, "timeout").mockReturnValue(limit.signal);
  vi.spyOn(globalThis, "fetch").mockImplementation(
    (_, options) =>
      new Promise((_, reject) => options!.signal!.addEventListener("abort", () => reject(new DOMException("", "TimeoutError")))),
  );
  const waiting = failure(request("GET", "/x"));

  expect(timeout).toHaveBeenCalledWith(30_000);
  limit.abort();
  expect((await waiting).status).toBe(0);
});

test("an empty answer to something that was asked for is an error", async () => {
  respond(204);
  expect((await failure(request("GET", "/x"))).message).toBe("Something went wrong. Try again in a moment.");
});

test("an answer that is not what was expected is an error too", async () => {
  respond(200, "<html>");
  expect((await failure(request("GET", "/x"))).message).toBe("Something went wrong. Try again in a moment.");
});

test("an expired session ends, but wrong credentials do not end anything", async () => {
  respond(401, { detail: "The email or the password is incorrect." });
  const error = await failure(request("POST", "/sessions", {}, { anonymous: true }));
  expect(error.message).toBe("The email or the password is incorrect.");
  expect(session.token()).toBe("token-1");

  respond(401, { title: "Unauthorized" });
  await failure(request("GET", "/accounts"));
  expect(session.token()).toBeNull();
  expect(session.howItEnded()).toBe("expired");
});

test("what is rejected while logging out is not an expired session", async () => {
  respond(401, {});
  await session.close(() => failure(request("GET", "/accounts")));
  expect(session.token()).toBeNull();
  expect(session.howItEnded()).toBe("closed");

  session.start("token-2");
  respond(401, {});
  await failure(request("GET", "/accounts"));
  expect(session.howItEnded()).toBe("expired");
});

test("a session that could not be closed is still open", async () => {
  await expect(session.close(() => Promise.reject(new ApiError(0, "No connection.")))).rejects.toThrow("No connection.");
  expect(session.token()).toBe("token-1");
});

test("a late answer of the previous session does not end the new one", async () => {
  let answer!: (response: Response) => void;
  vi.spyOn(globalThis, "fetch").mockReturnValue(new Promise((resolve) => (answer = resolve)));
  const late = failure(request("GET", "/accounts"));

  session.start("token-2");
  answer(new Response("{}", { status: 401 }));
  await late;

  expect(session.token()).toBe("token-2");
});
