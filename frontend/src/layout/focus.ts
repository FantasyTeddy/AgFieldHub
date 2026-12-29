import { useEffect, useRef } from "react";

/** What had the focus is gone. Without a new place for it, keyboard users would start again at the top (NFR-09). */
export function isFocusLost(): boolean {
  return (
    document.activeElement === null || document.activeElement === document.body
  );
}

/** Moves the focus to the heading of the page or the open window, if it is lost. */
export function focusHeading() {
  if (isFocusLost()) {
    document
      .querySelector<HTMLElement>(
        document.querySelector('[aria-modal="true"]')
          ? '[aria-modal="true"] h1'
          : '[role="main"] h1, main h1',
      )
      ?.focus({ preventScroll: true });
  }
}

/** Moves a lost focus to the heading when an action changed the page: the value tells the states of the page apart. */
export function useFocusAfterChange(value: unknown) {
  const before = useRef(value);
  useEffect(() => {
    if (before.current !== value) {
      before.current = value;
      focusHeading();
    }
  }, [value]);
}
