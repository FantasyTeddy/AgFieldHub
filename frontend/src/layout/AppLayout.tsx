import { useMediaQuery } from "@mantine/hooks";
import { Suspense, use, useEffect, useRef, type RefObject } from "react";
import { useTranslation } from "react-i18next";
import {
  Link,
  NavigationType,
  Outlet,
  useLocation,
  useMatch,
} from "react-router";
import { Brand } from "../components/Brand.tsx";
import { ErrorBoundary } from "../components/ErrorBoundary.tsx";
import { Loading } from "../components/Loading.tsx";
import { AccountMenu } from "./AccountMenu.tsx";
import classes from "./AppLayout.module.css";
import { AttentionBell } from "./AttentionBell.tsx";
import { Stage, StageProvider } from "./Stage.tsx";
import { mainId, useMainInPanel } from "./stageContext.ts";
import { UnreachableNote } from "./UnreachableNote.tsx";
import { PageFrameContext } from "./windows.ts";

interface NavigationItem {
  path: string;
  label: "nav.dashboard" | "nav.fields" | "nav.devices";
}

// The main navigation (UI-01). The settings are personal and are reached through the account menu.
const navigation: NavigationItem[] = [
  { path: "/", label: "nav.dashboard" },
  { path: "/fields", label: "nav.fields" },
  { path: "/devices", label: "nav.devices" },
];

/** Whether the current page belongs to the navigation item. */
function useIsActive(path: string): boolean {
  return useMatch({ path, end: path === "/" }) !== null;
}

function NavigationLink({ item }: { item: NavigationItem }) {
  const { t } = useTranslation();
  const active = useIsActive(pattern(item));
  return (
    <Link
      to={item.path}
      className={classes.navItem}
      aria-current={active ? "page" : undefined}
    >
      {t(item.label)}
    </Link>
  );
}

/** Pages below a navigation item are part of it, for example /fields/123. */
function pattern(item: NavigationItem): string {
  return item.path === "/" ? "/" : `${item.path}/*`;
}

/**
 * Starts each page at its top. Going back leaves the position alone, so that the user finds their place in a list again.
 */
function useScrollToTop(main: RefObject<HTMLElement | null>) {
  const { pathname } = useLocation();
  const { navigationType } = use(PageFrameContext);
  const shown = useRef(pathname);
  useEffect(() => {
    if (shown.current !== pathname && navigationType !== NavigationType.Pop) {
      main.current?.scrollTo({ top: 0 });
      window.scrollTo({ top: 0 });
    }
    shown.current = pathname;
  }, [pathname, navigationType, main]);
}

/** The page in the panel. It is the main content, unless the page is a light one on the stage. */
function Content() {
  const element = useRef<HTMLDivElement>(null);
  const { pathname } = useLocation();
  useScrollToTop(element);
  const main = useMainInPanel();
  return (
    // A div in both cases: another element would start the page anew.
    <div
      role={main ? "main" : undefined}
      id={main ? mainId : undefined}
      ref={element}
      tabIndex={-1}
      className={classes.main}
    >
      <ErrorBoundary place={pathname} belowNote>
        <Suspense fallback={<Loading />}>
          <Outlet />
        </Suspense>
      </ErrorBoundary>
    </div>
  );
}

/**
 * The frame of every page: the dark green side panel with the navigation and the page, and beside it the stage with the
 * map or a light page. On phones, the map is at the top, the panel below it, and the navigation a bar at the bottom
 * (UI-01).
 */
export function AppLayout() {
  const { t } = useTranslation();
  const { behindWindow } = use(PageFrameContext);
  // Mantine's "sm" breakpoint. Read synchronously, so that the first render already has the right navigation.
  const phone = useMediaQuery("(max-width: 48em)", undefined, {
    getInitialValueInEffect: false,
  });

  return (
    <StageProvider>
      <div className={classes.shell} inert={behindWindow}>
        <a href={`#${mainId}`} className={classes.skipLink}>
          {t("app.skipToContent")}
        </a>
        {/* Dark in both colour schemes. */}
        <div
          className={`${classes.panel} deep`}
          data-mantine-color-scheme="dark"
        >
          <header className={classes.header}>
            <Brand />
            <div className={classes.account}>
              <AttentionBell />
              <AccountMenu phone={phone} />
            </div>
          </header>
          {!phone && (
            <nav aria-label={t("nav.label")} className={classes.topNav}>
              {navigation.map((item) => (
                <NavigationLink key={item.path} item={item} />
              ))}
            </nav>
          )}
          {/* An open window has its own. */}
          {!behindWindow && <UnreachableNote />}
          <Content />
        </div>
        <Stage />
        {phone && (
          <nav
            aria-label={t("nav.label")}
            className={`${classes.bottomNav} deep`}
            data-mantine-color-scheme="dark"
          >
            {navigation.map((item) => (
              <NavigationLink key={item.path} item={item} />
            ))}
          </nav>
        )}
      </div>
    </StageProvider>
  );
}
