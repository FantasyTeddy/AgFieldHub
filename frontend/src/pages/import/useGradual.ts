import { useCallback, useState } from "react";

const step = 100;

/**
 * Shows a long list little by little: a file can have thousands of areas, and drawing them all at once takes seconds on a
 * phone. The element after the list gets the ref; when it comes into view, more is shown.
 */
export function useGradual<T>(items: readonly T[]) {
  const [limit, setLimit] = useState(step);
  const more = items.length > limit;
  const end = useCallback(
    (element: HTMLElement | null) => {
      if (element === null || !more) {
        return undefined;
      }
      const observer = new IntersectionObserver((entries) => {
        if (entries.some((entry) => entry.isIntersecting)) {
          setLimit(limit + step);
        }
      });
      observer.observe(element);
      return () => observer.disconnect();
    },
    [limit, more],
  );
  /** Shows at least this many, to bring one of them into view. */
  const reveal = useCallback(
    (count: number) => setLimit((before) => Math.max(before, count)),
    [],
  );
  return { reveal, shown: more ? items.slice(0, limit) : items, end };
}
