import type { RefObject } from "react";
import { useSearchParams } from "react-router";

interface Props {
  page: number;
  hasMore: boolean;
  /** Where the focus goes: the buttons may disappear with the page. */
  list: RefObject<HTMLElement | null>;
}

export function Pager({ page, hasMore, list }: Props) {
  const [params, setParams] = useSearchParams();
  if (page === 1 && !hasMore) {
    return null;
  }

  const goTo = (next: number) => {
    const changed = new URLSearchParams(params);
    changed.set("page", String(next));
    setParams(changed);
    list.current?.focus();
    list.current?.scrollIntoView();
  };
  return (
    <nav className="pager" aria-label="Pages">
      <button onClick={() => goTo(page - 1)} disabled={page === 1}>
        Previous
      </button>
      <span>Page {page}</span>
      <button onClick={() => goTo(page + 1)} disabled={!hasMore}>
        Next
      </button>
    </nav>
  );
}
