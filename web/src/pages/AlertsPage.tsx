import { useRef, useState, type RefObject } from "react";
import { Link, useSearchParams } from "react-router";
import { useRefreshActiveAlerts } from "../ActiveAlerts";
import { request, type Alert, type AlertPage } from "../api";
import { Empty, ErrorMessage, Load } from "../components/Messages";
import { Pager } from "../components/Pager";
import { Title } from "../components/Title";
import { formatDate } from "../dates";
import { useAction, useLoad } from "../hooks";
import { formatAmount } from "../money";

export function AlertsPage() {
  const [params] = useSearchParams();
  const dismissed = params.get("status") === "dismissed";
  const query = new URLSearchParams({ status: dismissed ? "dismissed" : "active", page: params.get("page") ?? "1" }).toString();
  const page = useLoad(query, (signal) => request<AlertPage>("GET", `/alerts?${query}`, undefined, { signal }));
  const refreshMenu = useRefreshActiveAlerts();
  const section = useRef<HTMLElement>(null);
  const [status, setStatus] = useState("");

  const remove = (alert: Alert) => {
    page.setData((data) => ({ ...data, alerts: data.alerts.filter((one) => one.id !== alert.id) }));
    setStatus(alert.dismissed ? "Alert restored." : "Alert dismissed.");
    // Its button has just disappeared.
    section.current?.focus();
    refreshMenu();
  };
  return (
    <>
      <Title>Alerts</Title>
      <p className="muted">Charges that may be wrong. They are hints: two equal charges can be two real purchases.</p>
      <p className="hidden" role="status">
        {status}
      </p>
      <nav className="tabs" aria-label="Kinds of alerts">
        <Link to="/alerts" aria-current={dismissed ? undefined : "page"}>
          Active
        </Link>
        <Link to="/alerts?status=dismissed" aria-current={dismissed ? "page" : undefined}>
          Dismissed
        </Link>
      </nav>
      <section ref={section} tabIndex={-1} aria-label={dismissed ? "Dismissed alerts" : "Active alerts"}>
        <Load from={page}>
          {(data) => <List data={data} dismissed={dismissed} onChanged={remove} section={section} />}
        </Load>
      </section>
    </>
  );
}

interface ListProps {
  data: AlertPage;
  dismissed: boolean;
  onChanged: (alert: Alert) => void;
  section: RefObject<HTMLElement | null>;
}

const List = ({ data, dismissed, onChanged, section }: ListProps) => (
  <>
    {data.alerts.length > 0 ? (
      <ul className="rows" aria-label="Alerts">
        {data.alerts.map((alert) => (
          <AlertRow key={alert.id} alert={alert} onChanged={() => onChanged(alert)} />
        ))}
      </ul>
    ) : (
      <Empty>
        {data.page > 1 || data.hasMore ? (
          <p>
            There is nothing left on this page. <Link to={dismissed ? "/alerts?status=dismissed" : "/alerts"}>Go to the first one</Link>
          </p>
        ) : (
          <p>
            {dismissed
              ? "There are no dismissed alerts."
              : "There are no active alerts. After importing a statement, it takes a few seconds to review it."}
          </p>
        )}
      </Empty>
    )}
    <Pager page={data.page} hasMore={data.hasMore} list={section} />
  </>
);

function AlertRow({ alert, onChanged }: { alert: Alert; onChanged: () => void }) {
  const { run, busy, error } = useAction(async () => {
    await request(alert.dismissed ? "DELETE" : "PUT", `/alerts/${alert.id}/dismissal`);
    onChanged();
  });
  return (
    <li>
      <p>
        <strong>{explain(alert)}</strong>
      </p>
      <ul className="charges" aria-label="Transactions">
        {alert.transactions.map((transaction) => (
          <li key={transaction.id}>
            <span className="muted">{formatDate(transaction.date)}</span>
            <span className="description">{transaction.description}</span>
            <span className="amount">{formatAmount(transaction.amount, transaction.currency)}</span>
          </li>
        ))}
      </ul>
      <ErrorMessage error={error} />
      <button onClick={run} disabled={busy}>
        {alert.dismissed ? "Restore" : "Dismiss"}
      </button>
    </li>
  );
}

/** The last transaction is the strange one, and the one before is the one it is compared with. */
function explain({ type, transactions }: Alert): string {
  const [charge, previous] = [transactions.at(-1)!, transactions.at(-2)!];
  const amountOf = ({ amount, currency }: typeof charge) => formatAmount(amount.replace("-", ""), currency);
  return type === "duplicate"
    ? `${charge.description} may have been charged twice: ${amountOf(charge)} on ${formatDate(previous.date)} and on ${formatDate(charge.date)}.`
    : `${charge.description} went up from ${amountOf(previous)} to ${amountOf(charge)}.`;
}
