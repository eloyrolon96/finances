import { useEffect } from "react";
import { NavLink, Outlet, useLocation } from "react-router";
import { ActiveAlerts } from "./ActiveAlerts";
import { request, type AlertPage } from "./api";
import { ErrorMessage } from "./components/Messages";
import { useAction, useLoad } from "./hooks";
import { session } from "./session";

const pages = [
  ["accounts", "Accounts"],
  ["import", "Import"],
  ["transactions", "Transactions"],
  ["reports", "Reports"],
  ["alerts", "Alerts"],
] as const;

const maxCount = 10;

export function Layout() {
  const { pathname } = useLocation();
  // If it fails, the menu says nothing: the alerts page explains it.
  const { data: active, reload } = useLoad("active alerts", (signal) =>
    request<AlertPage>("GET", `/alerts?pageSize=${maxCount}`, undefined, { signal }),
  );
  // They are calculated in the background, so they may have changed since the previous page.
  useEffect(reload, [pathname, reload]);

  const logOut = useAction(() => session.close(() => request("DELETE", "/sessions/current")));

  const count = active?.alerts.length ?? 0;
  return (
    <ActiveAlerts value={reload}>
      <a className="skip" href="#content">
        Skip to the content
      </a>
      <header>
        <strong className="brand">Finances</strong>
        <nav aria-label="Main">
          {pages.map(([path, name]) => (
            <NavLink key={path} to={`/${path}`}>
              {name}{" "}
              {path === "alerts" && count > 0 && (
                <span className="badge">
                  {active?.hasMore ? `${count}+` : count}
                  <span className="hidden"> active</span>
                </span>
              )}
            </NavLink>
          ))}
        </nav>
        <button className="quiet" onClick={logOut.run} disabled={logOut.busy}>
          Log out
        </button>
      </header>
      <main id="content" tabIndex={-1}>
        <ErrorMessage error={logOut.error} />
        <Outlet />
      </main>
    </ActiveAlerts>
  );
}
