import { createContext, useContext } from "react";

/** Updates the number of active alerts of the menu. */
export const ActiveAlerts = createContext<() => void>(() => {});

export const useRefreshActiveAlerts = () => useContext(ActiveAlerts);
