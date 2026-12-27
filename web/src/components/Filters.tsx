import { useEffect, useRef, type ReactNode, type SubmitEvent } from "react";
import { useSearchParams } from "react-router";

interface Props {
  label: string;
  /** What each field shows if it is not in the address. */
  defaults: Record<string, string>;
  children: ReactNode;
}

/** Filters kept in the address, so that they stay when reloading and going back. Only dates and identifiers go there. */
export function Filters({ label, defaults, children }: Props) {
  const [params, setParams] = useSearchParams();
  const form = useRef<HTMLFormElement>(null);
  const values = JSON.stringify(Object.entries(defaults).map(([name, value]) => [name, params.get(name) ?? value]));
  useEffect(() => {
    for (const [name, value] of JSON.parse(values) as [string, string][]) {
      (form.current!.elements.namedItem(name) as HTMLInputElement | HTMLSelectElement).value = value;
    }
  }, [values]);

  const submit = (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault();
    // A date without the year arrives empty, as if there were no filter. The browser explains it.
    if (!event.currentTarget.reportValidity()) {
      return;
    }

    const next = new URLSearchParams(params);
    next.delete("page");
    for (const [name, value] of new FormData(event.currentTarget)) {
      if (value === "") {
        next.delete(name);
        (event.currentTarget.elements.namedItem(name) as HTMLInputElement | HTMLSelectElement).value = defaults[name] ?? "";
      } else {
        next.set(name, value as string);
      }
    }
    setParams(next);
  };
  return (
    <form ref={form} className="filters" onSubmit={submit} noValidate aria-label={label}>
      {children}
      <button>Apply</button>
    </form>
  );
}
