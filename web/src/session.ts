import { useSyncExternalStore } from "react";

const key = "finances.token";

let closing = false;
let ended: "expired" | "closed" | null = null;
const listeners = new Set<() => void>();
const notify = () => listeners.forEach((listener) => listener());

/** The session of the person, shared by all the tabs of the browser. */
export const session = {
  token: (): string | null => localStorage.getItem(key),
  /** How the last one of this tab ended. */
  howItEnded: () => ended,
  start(token: string) {
    ended = null;
    localStorage.setItem(key, token);
    notify();
  },
  end(reason: "expired" | "closed") {
    ended = closing ? "closed" : reason;
    localStorage.removeItem(key);
    notify();
  },
  /** Logs out. Meanwhile, if the API rejects something, it is not because the session had expired. */
  async close(endInApi: () => Promise<unknown>) {
    closing = true;
    try {
      await endInApi();
      session.end("closed");
    } finally {
      closing = false;
    }
  },
};

function subscribe(listener: () => void) {
  listeners.add(listener);
  // Another tab, or a page that the browser had kept and shows again when going back.
  window.addEventListener("storage", listener);
  window.addEventListener("pageshow", listener);
  return () => {
    listeners.delete(listener);
    window.removeEventListener("storage", listener);
    window.removeEventListener("pageshow", listener);
  };
}

export const useToken = () => useSyncExternalStore(subscribe, session.token);
