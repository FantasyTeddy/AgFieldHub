import { createContext, use, useCallback, useEffect, useRef } from "react";
import { useTranslation } from "react-i18next";
import {
  matchPath,
  NavigationType,
  useLocation,
  useNavigationType,
} from "react-router";
import { operatorTexts } from "../pages/admin/operatorTexts.ts";

/**
 * The settings, a farm and the administration open as a window over the page the user came from (UI-01). They have addresses
 * like any page, so that links, the back button and reloading work.
 */
export const adminPaths = [
  "/admin",
  "/admin/users/:id",
  ...operatorTexts.map(({ path }) => path),
];

/** The window of a farm (FRM-06). */
export const farmWindowPath = "/farms/:farmId/manage";

export function isWindowPath(pathname: string): boolean {
  return ["/settings", farmWindowPath, ...adminPaths].some(
    (path) => matchPath(path, pathname) !== null,
  );
}

/** What a page needs to know about the navigation while it may lie behind a window. */
export interface PageFrame {
  behindWindow: boolean;
  /** How the current address was reached. The router itself cannot tell a page for which it is given the location. */
  navigationType: NavigationType;
}

export const PageFrameContext = createContext<PageFrame>({
  behindWindow: false,
  navigationType: NavigationType.Pop,
});

/** The title of the browser tab. A page behind a window sets its own again once the window is closed. */
export function useTabTitle(title: string | null) {
  const { t } = useTranslation();
  const { behindWindow } = use(PageFrameContext);
  const name = t("app.name");
  useEffect(() => {
    if (title !== null && !behindWindow) {
      document.title = `${title} – ${name}`;
    }
  }, [title, behindWindow, name]);
}

/**
 * Counts how many steps back in the history an entry is, so that closing a window leads back to the page behind it and
 * leaves nothing of the window in between. Gives null for an entry from before the page was loaded.
 */
export function useStepsBack(): (key: string) => number | null {
  const { key } = useLocation();
  const type = useNavigationType();
  const history = useRef<{ keys: string[]; at: number }>({ keys: [], at: -1 });
  useEffect(() => {
    const { keys, at } = history.current;
    if (keys[at] === key) {
      return;
    }
    if (type === NavigationType.Push) {
      history.current = { keys: [...keys.slice(0, at + 1), key], at: at + 1 };
    } else if (type === NavigationType.Replace) {
      history.current = { keys: keys.with(at, key), at };
    } else {
      const known = keys.indexOf(key);
      history.current =
        known < 0 ? { keys: [key], at: 0 } : { keys, at: known };
    }
  }, [key, type]);
  return useCallback((target: string) => {
    const { keys, at } = history.current;
    const found = keys.lastIndexOf(target, at);
    return found < 0 ? null : at - found;
  }, []);
}
