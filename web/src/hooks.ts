import { useCallback, useEffect, useRef, useState } from "react";
import { ApiError } from "./api";

function asApiError(error: unknown): ApiError {
  if (error instanceof ApiError) {
    return error;
  }

  console.error(error);
  return new ApiError(0, "Something went wrong. Try again in a moment.");
}

interface Loaded<T> {
  key: string;
  attempt: number;
  data?: T;
  error: ApiError | null;
}

/**
 * Loads something from the API, and again when the key changes.
 * When reloading the same key, the previous data stays until the new one arrives.
 */
export function useLoad<T>(key: string, load: (signal: AbortSignal) => Promise<T>) {
  const [attempt, setAttempt] = useState(0);
  const [loaded, setLoaded] = useState<Loaded<T> | null>(null);
  const latest = useRef(load);
  useEffect(() => {
    latest.current = load;
  });

  useEffect(() => {
    const controller = new AbortController();
    latest.current(controller.signal).then(
      (data) => !controller.signal.aborted && setLoaded({ key, attempt, data, error: null }),
      (error: unknown) => !controller.signal.aborted && setLoaded({ key, attempt, error: asApiError(error) }),
    );
    return () => controller.abort();
  }, [key, attempt]);

  const current = loaded?.key === key ? loaded : null;
  const setData = useCallback(
    (change: (data: T) => T) =>
      setLoaded((previous) => (previous?.data === undefined ? previous : { ...previous, data: change(previous.data) })),
    [],
  );
  return {
    data: current?.data,
    error: current?.error ?? null,
    loading: current?.attempt !== attempt,
    reload: useCallback(() => setAttempt((previous) => previous + 1), []),
    setData,
  };
}

/** Something the person does. While it is running, pressing the button again does nothing. */
export function useAction<A extends unknown[]>(action: (...args: A) => Promise<void>) {
  const running = useRef(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<ApiError | null>(null);

  const run = (...args: A) => {
    if (running.current) {
      return;
    }

    running.current = true;
    setBusy(true);
    setError(null);
    action(...args)
      .catch((failure: unknown) => setError(asApiError(failure)))
      .finally(() => {
        running.current = false;
        setBusy(false);
      });
  };

  return { run, busy, error };
}
