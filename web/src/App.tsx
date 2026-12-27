import { Navigate, Route, Routes, useLocation } from "react-router";
import { Layout } from "./Layout";
import { AccountsPage } from "./pages/AccountsPage";
import { AlertsPage } from "./pages/AlertsPage";
import { ImportPage } from "./pages/ImportPage";
import { LoginPage, RegisterPage } from "./pages/LoginPage";
import { NotFoundPage } from "./pages/NotFoundPage";
import { ReportsPage } from "./pages/ReportsPage";
import { TransactionsPage } from "./pages/TransactionsPage";
import { session, useToken } from "./session";

/** What the login page receives when someone is sent to it. */
export interface LoginState {
  from?: string;
  expired?: boolean;
}

export function App() {
  const token = useToken();
  const location = useLocation();
  if (token === null) {
    // After logging out, another person may log in: they do not return to where the first one was.
    const state: LoginState =
      session.howItEnded() === "closed"
        ? {}
        : { from: location.pathname + location.search, expired: session.howItEnded() === "expired" };
    return (
      <Routes>
        <Route path="login" element={<LoginPage />} />
        <Route path="register" element={<RegisterPage />} />
        <Route path="*" element={<Navigate to="/login" replace state={state} />} />
      </Routes>
    );
  }

  const start = (location.state as LoginState | null)?.from ?? "/accounts";
  return (
    // With another session everything starts again: nothing of the previous one is left in memory.
    <Routes key={token}>
      <Route path="login" element={<Navigate to={start} replace />} />
      <Route path="register" element={<Navigate to="/accounts" replace />} />
      <Route element={<Layout />}>
        <Route index element={<Navigate to="/accounts" replace />} />
        <Route path="accounts" element={<AccountsPage />} />
        <Route path="import" element={<ImportPage />} />
        <Route path="transactions" element={<TransactionsPage />} />
        <Route path="reports" element={<ReportsPage />} />
        <Route path="alerts" element={<AlertsPage />} />
        <Route path="*" element={<NotFoundPage />} />
      </Route>
    </Routes>
  );
}
