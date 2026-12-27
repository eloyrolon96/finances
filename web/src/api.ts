import { session } from "./session";

/** An exact amount, as the API writes it. JavaScript numbers round the large ones. */
export type Amount = string;

const amounts = new Set(["amount", "spending", "income", "difference"]);

export class ApiError extends Error {
  /** @param status 0 if there was no answer. */
  constructor(
    readonly status: number,
    message: string,
    readonly fields: Readonly<Record<string, string>> = {},
  ) {
    super(message);
  }
}

const unexpected = "Something went wrong. Try again in a moment.";
const messages: Readonly<Record<number, string>> = {
  400: "Some of the data is not valid.",
  401: "Your session has expired.",
  404: "This no longer exists, or it is not yours.",
  413: "The file is too large.",
};

interface Options {
  signal?: AbortSignal;
  /** Without the session: a 401 is about what was sent. */
  anonymous?: boolean;
  timeout?: number;
}

type Method = "GET" | "POST" | "PUT" | "DELETE";

/** Calls the API. All errors, including not having a connection, are an ApiError with a message for the person. */
export async function request<T = void>(method: Method, path: string, body?: object, options: Options = {}): Promise<T> {
  const token = options.anonymous ? null : session.token();
  const headers: Record<string, string> = {};
  if (token) {
    headers.Authorization = `Bearer ${token}`;
  }
  if (body && !(body instanceof FormData)) {
    headers["Content-Type"] = "application/json";
  }

  const timeout = AbortSignal.timeout(options.timeout ?? 30_000);
  let status: number, text: string;
  try {
    const response = await fetch(path, {
      method,
      headers,
      body: body instanceof FormData ? body : body && JSON.stringify(body),
      signal: options.signal ? AbortSignal.any([options.signal, timeout]) : timeout,
      cache: "no-store",
    });
    status = response.status;
    text = await response.text();
  } catch {
    throw new ApiError(0, "The app is not responding. Check your connection and try again.");
  }

  if (status >= 200 && status < 300) {
    try {
      if (text === "" && method === "GET") {
        throw new ApiError(status, unexpected);
      }
      return (text === "" ? undefined : JSON.parse(text, keepAmounts as Reviver)) as T;
    } catch {
      throw new ApiError(status, unexpected);
    }
  }

  // Not if the person has logged in again in the meantime.
  if (status === 401 && token && token === session.token()) {
    session.end("expired");
  }

  const problem = status < 500 ? readProblem(text) : {};
  const fields = Object.fromEntries(Object.entries(problem.errors ?? {}).map(([field, errors]) => [field, errors[0] ?? ""]));
  throw new ApiError(status, problem.detail ?? messages[status] ?? unexpected, fields);
}

type Reviver = Parameters<typeof JSON.parse>[1];

function keepAmounts(key: string, value: unknown, context: { source?: string }): unknown {
  return typeof value === "number" && amounts.has(key) ? (context.source ?? String(value)) : value;
}

function readProblem(text: string): { detail?: string; errors?: Record<string, string[]> } {
  try {
    return (JSON.parse(text) ?? {}) as ReturnType<typeof readProblem>;
  } catch {
    return {};
  }
}

export interface Account {
  id: string;
  name: string;
  type: "bank" | "card" | "cash";
  currency: string;
}

export interface Category {
  id: string;
  name: string;
}

export interface Transaction {
  id: string;
  date: string;
  amount: Amount;
  currency: string;
  description: string;
  categoryId: string | null;
}

export interface TransactionPage {
  transactions: Transaction[];
  page: number;
  hasMore: boolean;
}

export interface Import {
  id: string;
  status: "pending" | "completed" | "failed";
  rowsRead: number | null;
  added: number | null;
  skipped: number | null;
  reason: string | null;
  totalErrors: number;
  errors: { row: number; field: string; reason: string }[];
}

export interface CategoryAmount {
  categoryId: string | null;
  name: string | null;
  amount: Amount;
  transactions: number;
}

export interface Summary {
  currency: string;
  spending: Amount;
  income: Amount;
  difference: Amount;
  excludedTransactions: number;
  spendingByCategory: CategoryAmount[];
  incomeByCategory: CategoryAmount[];
}

export interface Report {
  from: string;
  to: string;
  currencies: Summary[];
}

export interface Alert {
  id: string;
  type: "duplicate" | "increase";
  accountId: string;
  dismissed: boolean;
  transactions: Omit<Transaction, "categoryId">[];
}

export interface AlertPage {
  alerts: Alert[];
  page: number;
  hasMore: boolean;
}
