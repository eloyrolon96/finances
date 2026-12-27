import { useEffect, useRef } from "react";
import { useLocation } from "react-router";

/** The title of a page. When arriving from another one it gets the focus, so that a screen reader says where it is. */
export function Title({ children }: { children: string }) {
  const heading = useRef<HTMLHeadingElement>(null);
  const arrived = useLocation().key !== "default";
  const first = useRef(true);
  useEffect(() => {
    document.title = `${children} · Finances`;
    if (first.current && arrived) {
      heading.current?.focus();
    }
    first.current = false;
  }, [children, arrived]);
  return (
    <h1 ref={heading} tabIndex={-1}>
      {children}
    </h1>
  );
}
