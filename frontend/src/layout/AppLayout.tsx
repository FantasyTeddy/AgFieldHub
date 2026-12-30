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
import { farmPath, useFarmPlace, type Farm } from "../api/farms.ts";
import { useRequiredAccount } from "../api/session.ts";
import { Brand } from "../components/Brand.tsx";
import { ErrorBoundary } from "../components/ErrorBoundary.tsx";
import { Loading } from "../components/Loading.tsx";
import { AccountMenu } from "./AccountMenu.tsx";
import classes from "./AppLayout.module.css";
import { AttentionBell } from "./AttentionBell.tsx";
import { FarmMenu } from "./FarmMenu.tsx";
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

function NavigationLink({ item, farm }: { item: NavigationItem; farm: Farm }) {
  const { t } = useTranslation();
  // Pages below a navigation item are part of it, for example /farms/1/fields/123.
  const path = farmPath(farm.id, item.path);
  const active = useMatch({ path, end: item.path === "/" }) !== null;
  return (
    <Link
      to={path}
      className={classes.navItem}
      aria-current={active ? "page" : undefined}
    >
      {t(item.label)}
    </Link>
  );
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
  const { farms, farm } = useFarmPlace();
  // A farm that is to be deleted has only the page that says so (FRM-08).
  const openFarm = farm?.deletion ? null : farm;
  const { isAdmin } = useRequiredAccount();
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
            {farm !== null && farms.length > 1 ? (
              <FarmMenu farm={farm} />
            ) : (
              <Brand />
            )}
            <div className={classes.account}>
              {/* Without a farm, it only has something for admins. */}
              {(farm !== null || isAdmin) && <AttentionBell />}
              <AccountMenu />
            </div>
          </header>
          {!phone && openFarm && (
            <nav aria-label={t("nav.label")} className={classes.topNav}>
              {navigation.map((item) => (
                <NavigationLink key={item.path} item={item} farm={openFarm} />
              ))}
            </nav>
          )}
          {/* An open window has its own. */}
          {!behindWindow && <UnreachableNote />}
          <Content />
        </div>
        <Stage />
        {phone && openFarm && (
          <nav
            aria-label={t("nav.label")}
            className={`${classes.bottomNav} deep`}
            data-mantine-color-scheme="dark"
          >
            {navigation.map((item) => (
              <NavigationLink key={item.path} item={item} farm={openFarm} />
            ))}
          </nav>
        )}
      </div>
    </StageProvider>
  );
}
