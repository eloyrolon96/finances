import { useSearchParams } from "react-router";
import { request, type Account, type Amount, type CategoryAmount, type Report, type Summary } from "../api";
import { SelectField, TextField } from "../components/Form";
import { Filters } from "../components/Filters";
import { Empty, Load } from "../components/Messages";
import { Title } from "../components/Title";
import { currentMonth, formatDate, formatMonth, monthPeriod, monthsBefore } from "../dates";
import { useLoad } from "../hooks";
import { formatAmount, largestOf, share } from "../money";

export function ReportsPage() {
  const accounts = useLoad("accounts", (signal) => request<Account[]>("GET", "/accounts", undefined, { signal }));
  return (
    <>
      <Title>Reports</Title>
      <Load from={accounts}>
        {(list) => (
          <>
            <SummaryReport accounts={list} />
            <EvolutionReport />
          </>
        )}
      </Load>
    </>
  );
}

/** The period and the account of a report, from the address. */
function useReport<T>(name: string, from: string, to: string) {
  const account = useSearchParams()[0].get("account");
  const query = new URLSearchParams({ from, to, ...(account && { account }) }).toString();
  return useLoad(query, (signal) => request<T>("GET", `/reports/${name}?${query}`, undefined, { signal }));
}

function SummaryReport({ accounts }: { accounts: Account[] }) {
  const [params] = useSearchParams();
  const month = monthPeriod(currentMonth());
  const [from, to] = [params.get("from") ?? month.from, params.get("to") ?? month.to];
  const report = useReport<Report>("summary", from, to);
  const errors = report.error?.fields;
  return (
    <section aria-labelledby="summary">
      <h2 id="summary">Summary</h2>
      <Filters label="Period of the summary" defaults={{ account: "", from: month.from, to: month.to }}>
        <SelectField label="Account" name="account" error={errors?.account}>
          <option value="">All</option>
          {accounts.map((account) => (
            <option key={account.id} value={account.id}>
              {account.name}
            </option>
          ))}
        </SelectField>
        <TextField label="From" name="from" type="date" error={errors?.from} />
        <TextField label="To" name="to" type="date" error={errors?.to} />
      </Filters>
      <Load from={report}>
        {(data) => (
          <>
            <p className="muted">
              From {formatDate(data.from)} to {formatDate(data.to)}
            </p>
            {data.currencies.length === 0 ? (
              <Empty>
                <p>There are no transactions in this period. Choose another one, or import a statement.</p>
              </Empty>
            ) : (
              data.currencies.map((summary) => <CurrencySummary key={summary.currency} summary={summary} />)
            )}
          </>
        )}
      </Load>
    </section>
  );
}

function CurrencySummary({ summary }: { summary: Summary }) {
  const { currency, excludedTransactions: excluded } = summary;
  return (
    <section className="card" aria-label={`Summary in ${currency}`}>
      <div className="figures">
        <Figure label="Spending" amount={summary.spending} currency={currency} />
        <Figure label="Income" amount={summary.income} currency={currency} />
        <Figure label="Difference" amount={summary.difference} currency={currency} />
      </div>
      <Categories title="Spending by category" kind="spending" amounts={summary.spendingByCategory} currency={currency} />
      <Categories title="Income by category" kind="income" amounts={summary.incomeByCategory} currency={currency} />
      {excluded > 0 && (
        <p className="hint">
          {excluded === 1 ? "1 transaction in excluded categories was" : `${excluded} transactions in excluded categories were`} left out,
          such as transfers between your accounts.
        </p>
      )}
    </section>
  );
}

const Figure = ({ label, amount, currency }: { label: string; amount: Amount; currency: string }) => (
  <div role="group" aria-label={label}>
    <span className="muted">{label}</span>
    <strong>{formatAmount(amount, currency)}</strong>
  </div>
);

interface CategoriesProps {
  title: string;
  kind: "spending" | "income";
  amounts: CategoryAmount[];
  currency: string;
}

function Categories({ title, kind, amounts, currency }: CategoriesProps) {
  if (amounts.length === 0) {
    return null;
  }

  const largest = largestOf(amounts.map((category) => category.amount));
  return (
    <table className="categories">
      <caption>{title}</caption>
      <thead className="hidden">
        <tr>
          <th scope="col">Category</th>
          <th scope="col">Amount</th>
          <th scope="col">Transactions</th>
        </tr>
      </thead>
      <tbody>
        {amounts.map((category) => (
          <tr key={category.categoryId}>
            <th scope="row">
              {category.name ?? "Without a category"}
              <span className={`bar ${kind}`} style={{ width: `${share(category.amount, largest)}%` }} />
            </th>
            <td className="amount">{formatAmount(category.amount, currency)}</td>
            <td className="muted amount">
              {category.transactions}
              <span aria-hidden="true">×</span>
            </td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}

function EvolutionReport() {
  const [params] = useSearchParams();
  const month = currentMonth();
  const [first, last] = [params.get("first") ?? monthsBefore(month, 11), params.get("last") ?? month];
  const report = useReport<Report[]>("evolution", first, last);
  const errors = report.error?.fields;
  return (
    <section aria-labelledby="evolution">
      <h2 id="evolution">By month</h2>
      <p className="hint">Of the account chosen above.</p>
      <Filters label="Months" defaults={{ first: monthsBefore(month, 11), last: month }}>
        {/* Some browsers show it as text: the hint says how to write it. */}
        <TextField label="First month" name="first" type="month" hint="Year and month: YYYY-MM" error={errors?.from} />
        <TextField label="Last month" name="last" type="month" hint="Up to 36 months" error={errors?.to} />
      </Filters>
      <Load from={report}>
        {(months) => {
          const currencies = [...new Set(months.flatMap((one) => one.currencies.map((summary) => summary.currency)))].sort();
          return currencies.length === 0 ? (
            <Empty>
              <p>There are no transactions in these months. Choose other ones, or import a statement.</p>
            </Empty>
          ) : (
            currencies.map((currency) => <CurrencyEvolution key={currency} currency={currency} months={months} />)
          );
        }}
      </Load>
    </section>
  );
}

const nothing = { spending: "0", income: "0", difference: "0" };

function CurrencyEvolution({ currency, months }: { currency: string; months: Report[] }) {
  const rows = months.map((month) => ({
    name: formatMonth(month.from),
    ...(month.currencies.find((summary) => summary.currency === currency) ?? nothing),
  }));
  const largest = largestOf(rows.flatMap((row) => [row.spending, row.income]));
  return (
    <section className="card" aria-label={`By month in ${currency}`}>
      <h3>{currency}</h3>
      {/* The table has the same data for a screen reader. */}
      <figure aria-hidden="true">
        <figcaption>
          <span className="key spending" /> Spending <span className="key income" /> Income
        </figcaption>
        <p className="scale">{formatAmount(largest, currency)}</p>
        <div className="columns">
          {rows.map((row) => (
            <div
              key={row.name}
              title={`${row.name}\nSpending: ${formatAmount(row.spending, currency)}\nIncome: ${formatAmount(row.income, currency)}`}
            >
              <span className="column spending" style={{ height: `${share(row.spending, largest)}%` }} />
              <span className="column income" style={{ height: `${share(row.income, largest)}%` }} />
            </div>
          ))}
        </div>
        <div className="scale ends">
          <span>{rows[0]?.name}</span>
          {rows.length > 1 && <span>{rows.at(-1)?.name}</span>}
        </div>
      </figure>
      <div className="scroll" tabIndex={0} role="group" aria-label={`Numbers by month in ${currency}`}>
        <table>
          <thead>
            <tr>
              <th scope="col">Month</th>
              <th scope="col">Spending</th>
              <th scope="col">Income</th>
              <th scope="col">Difference</th>
            </tr>
          </thead>
          <tbody>
            {rows.map((row) => (
              <tr key={row.name}>
                <th scope="row">{row.name}</th>
                <td className="amount">{formatAmount(row.spending, currency)}</td>
                <td className="amount">{formatAmount(row.income, currency)}</td>
                <td className="amount">{formatAmount(row.difference, currency)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </section>
  );
}
