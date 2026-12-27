import type { ReactNode } from "react";
import type { ApiError } from "../api";

/** In one text, for what does not come from a form. */
export function reasonOf(error: ApiError): string {
  const reasons = Object.values(error.fields);
  return reasons.length > 0 ? reasons.join(" ") : error.message;
}

/** Fields say their own error, so here it is only said that there are some. */
export function ErrorMessage({ error, retry }: { error: ApiError | null; retry?: () => void }) {
  if (!error) {
    return null;
  }

  return (
    <div className="message error" role="alert">
      <p>{Object.keys(error.fields).length > 0 ? "Check the marked fields." : error.message}</p>
      {retry && <button onClick={retry}>Try again</button>}
    </div>
  );
}

export const Loading = () => (
  <p className="muted" role="status">
    Loading…
  </p>
);

export const Empty = ({ children }: { children: ReactNode }) => <div className="empty">{children}</div>;

interface Loaded<T> {
  data: T | undefined;
  error: ApiError | null;
  reload: () => void;
}

/** What was loaded, or why it is not there yet. */
export function Load<T>({ from, children }: { from: Loaded<T>; children: (data: T) => ReactNode }) {
  if (from.error) {
    const { status } = from.error;
    return (
      <div className="message error" role="alert">
        <p>{reasonOf(from.error)}</p>
        {![400, 401, 404].includes(status) && <button onClick={from.reload}>Try again</button>}
      </div>
    );
  }

  return from.data === undefined ? <Loading /> : children(from.data);
}
