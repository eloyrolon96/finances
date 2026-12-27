import { useRef, useState } from "react";
import { Link, useSearchParams } from "react-router";
import { ApiError, request, type Account, type Category, type Transaction, type TransactionPage } from "../api";
import { SelectField, TextField } from "../components/Form";
import { Filters } from "../components/Filters";
import { Empty, Load, reasonOf } from "../components/Messages";
import { NoAccounts } from "../components/NoAccounts";
import { Pager } from "../components/Pager";
import { Title } from "../components/Title";
import { formatDate } from "../dates";
import { useLoad } from "../hooks";
import { formatAmount } from "../money";

export function TransactionsPage() {
  const lists = useLoad("lists", (signal) =>
    Promise.all([
      request<Account[]>("GET", "/accounts", undefined, { signal }),
      request<Category[]>("GET", "/categories", undefined, { signal }),
    ]),
  );
  return (
    <>
      <Title>Transactions</Title>
      <Load from={lists}>
        {([accounts, categories]) =>
          accounts.length === 0 ? <NoAccounts /> : <AccountTransactions accounts={accounts} categories={categories} />
        }
      </Load>
    </>
  );
}

const filters = ["from", "to", "category", "page"];

function AccountTransactions({ accounts, categories }: { accounts: Account[]; categories: Category[] }) {
  const [params] = useSearchParams();
  const account = params.get("account") ?? accounts[0]!.id;
  const query = new URLSearchParams([...params].filter(([name]) => filters.includes(name))).toString();
  const path = `/accounts/${encodeURIComponent(account)}/transactions`;
  const page = useLoad(`${path}?${query}`, (signal) => request<TransactionPage>("GET", `${path}?${query}`, undefined, { signal }));
  const section = useRef<HTMLElement>(null);
  const errors = page.error?.fields;
  return (
    <>
      <Filters label="Filters" defaults={{ account, from: "", to: "", category: "" }}>
        <SelectField label="Account" name="account">
          {accounts.map((one) => (
            <option key={one.id} value={one.id}>
              {one.name}
            </option>
          ))}
        </SelectField>
        <TextField label="From" name="from" type="date" error={errors?.from} />
        <TextField label="To" name="to" type="date" error={errors?.to} />
        <SelectField label="Category" name="category" error={errors?.category}>
          <option value="">All</option>
          <option value="none">Without a category</option>
          <CategoryOptions categories={categories} />
        </SelectField>
      </Filters>
      <section ref={section} tabIndex={-1} aria-label="List of transactions">
        <Load from={page}>
          {({ transactions, page: number, hasMore }) => (
            <>
              {transactions.length === 0 ? (
                <NoTransactions account={account} page={number} first={firstPage(params)} filtered={query !== ""} />
              ) : (
                <ul className="rows" aria-label="Transactions">
                  {transactions.map((transaction) => (
                    <TransactionRow
                      key={transaction.id}
                      path={path}
                      transaction={transaction}
                      categories={categories}
                    />
                  ))}
                </ul>
              )}
              <Pager page={number} hasMore={hasMore} list={section} />
            </>
          )}
        </Load>
      </section>
    </>
  );
}

/** With the same filters. */
function firstPage(params: URLSearchParams): string {
  const first = new URLSearchParams(params);
  first.delete("page");
  return `/transactions?${first.toString()}`;
}

const NoTransactions = ({ account, page, first, filtered }: { account: string; page: number; first: string; filtered: boolean }) => (
  <Empty>
    {page > 1 ? (
      <p>
        There is nothing on this page. <Link to={first}>Go to the first one</Link>
      </p>
    ) : filtered ? (
      <p>No transactions match these filters. Try another period or category.</p>
    ) : (
      <p>
        This account has no transactions yet. <Link to={`/import?account=${account}`}>Import a statement</Link> to see them here.
      </p>
    )}
  </Empty>
);

const CategoryOptions = ({ categories }: { categories: Category[] }) =>
  categories.map((category) => (
    <option key={category.id} value={category.id}>
      {category.name}
    </option>
  ));

function TransactionRow({ path, transaction, categories }: { path: string; transaction: Transaction; categories: Category[] }) {
  const { id, date, description, amount, currency, categoryId } = transaction;
  const category = useSaved(categoryId ?? "", (chosen) =>
    request("PUT", `${path}/${id}/category`, { categoryId: chosen === "" ? null : chosen }),
  );
  return (
    <li className="transaction">
      <span className="muted">{formatDate(date)}</span>
      <span className="description">{description}</span>
      <span className="amount">{formatAmount(amount, currency)}</span>
      <select
        value={category.value}
        onChange={(event) => void category.change(event.target.value)}
        aria-label={`Category of ${description}, ${formatDate(date)}`}
      >
        <option value="">No category</option>
        <CategoryOptions categories={categories} />
      </select>
      <span className="hidden" role="status">
        {category.saved && "Category saved."}
      </span>
      {category.error && (
        <p className="field-error" role="alert">
          The category was not saved. {reasonOf(category.error)}
        </p>
      )}
    </li>
  );
}

/**
 * A value that is saved when it changes. With the keyboard, it can go through several before the first one is saved: only
 * the last one matters, and they are never saved in another order.
 */
function useSaved(initial: string, save: (value: string) => Promise<void>) {
  const [value, setValue] = useState(initial);
  const [error, setError] = useState<ApiError | null>(null);
  const [saved, setSaved] = useState(false);
  const wanted = useRef(initial);
  const confirmed = useRef(initial);
  const saving = useRef(false);

  const change = async (next: string) => {
    wanted.current = next;
    setValue(next);
    setSaved(false);
    setError(null);
    if (saving.current) {
      return;
    }

    saving.current = true;
    try {
      while (wanted.current !== confirmed.current) {
        const sent = wanted.current;
        await save(sent);
        confirmed.current = sent;
      }
      setSaved(true);
    } catch (failure) {
      wanted.current = confirmed.current;
      setValue(confirmed.current);
      setError(failure as ApiError);
    } finally {
      saving.current = false;
    }
  };

  return { value, change, error, saved };
}
