import type { Amount } from "./api";

/** With thousands separators, two decimals and the currency, without converting the amount into a number. */
export function formatAmount(amount: Amount, currency: string): string {
  const [whole = "", decimals = ""] = amount.split(".");
  return `${whole.replace(/\B(?=(\d{3})+$)/g, ",")}.${decimals.padEnd(2, "0")}\u00a0${currency}`;
}

/** The percentage of the largest amount. Only to draw: it is not exact. */
export function share(amount: Amount, largest: Amount): number {
  return Number(largest) === 0 ? 0 : (Number(amount) / Number(largest)) * 100;
}

/** The largest amount. Only to draw. */
export const largestOf = (amounts: Amount[]): Amount =>
  amounts.reduce((largest, amount) => (Number(amount) > Number(largest) ? amount : largest), "0");
