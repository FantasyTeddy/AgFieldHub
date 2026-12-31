import { Text, useMantineColorScheme } from "@mantine/core";
import {
  usePrefetchQuery,
  useQueryClient,
  useSuspenseQuery,
} from "@tanstack/react-query";
import {
  Suspense,
  use,
  useCallback,
  useEffect,
  useMemo,
  useRef,
  useState,
} from "react";
import { useTranslation } from "react-i18next";
import type { ColorScheme } from "./api/client.ts";
import {
  createPath,
  matchPath,
  Navigate,
  Outlet,
  Route,
  Routes,
  useLocation,
  useNavigate,
  useNavigationType,
  useParams,
  type Location,
  NavigationType,
} from "react-router";
import { farmPath, farmsQuery, useFarmPlace, type Farm } from "./api/farms.ts";
import { AccountContext, useAccount, useSetupRequired } from "./api/session.ts";
import { siteTextsQuery } from "./api/siteTexts.ts";
import { textDraftsKey } from "./api/textDrafts.ts";
import { ErrorBoundary } from "./components/ErrorBoundary.tsx";
import { browserLanguage, i18n, isLanguage } from "./i18n/i18n.ts";
import { AppLayout } from "./layout/AppLayout.tsx";
import { AppWindow, WindowBody } from "./layout/AppWindow.tsx";
import { FarmPlaceProvider } from "./layout/FarmPlace.tsx";
import { rememberFarm, wasOpenHere } from "./layout/lastFarm.ts";
import { Sheet, SheetPage } from "./layout/Stage.tsx";
import { useClearedStage } from "./layout/useClearedStage.ts";
import {
  adminPaths,
  farmWindowPath,
  isWindowPath,
  PageFrameContext,
  useStepsBack,
  useTabTitle,
} from "./layout/windows.ts";
import { LegalPage } from "./pages/LegalPage.tsx";
import { LoginPage } from "./pages/LoginPage.tsx";
import { NamePage } from "./pages/NamePage.tsx";
import { ConfirmEmailPage } from "./pages/ConfirmEmailPage.tsx";
import { ForgotPasswordPage } from "./pages/ForgotPasswordPage.tsx";
import { InvitationPage } from "./pages/InvitationPage.tsx";
import { ResetPasswordPage } from "./pages/ResetPasswordPage.tsx";
import { SignUpPage } from "./pages/SignUpPage.tsx";
import { SetupPage } from "./pages/SetupPage.tsx";
import { AdminWindow } from "./pages/admin/AdminWindow.tsx";
import { SettingsWindow } from "./pages/SettingsWindow.tsx";
import { DevicePage } from "./pages/devices/DeviceDetails.tsx";
import { ConnectingPage, DevicesPage } from "./pages/devices/DevicesPage.tsx";
import { NewDevicePage } from "./pages/devices/NewDevicePage.tsx";
import { DashboardPage } from "./pages/DashboardPage.tsx";
import { FarmWindow } from "./pages/farms/FarmWindow.tsx";
import { LockedFarmPage } from "./pages/farms/LockedFarmPage.tsx";
import { NewFarmPage } from "./pages/farms/NewFarmPage.tsx";
import { ConflictPage } from "./pages/fields/ConflictPage.tsx";
import { FieldPage } from "./pages/fields/FieldPage.tsx";
import { FieldsPage } from "./pages/fields/FieldsPage.tsx";
import { ImportPage } from "./pages/import/ImportPage.tsx";
import { TrashPage } from "./pages/fields/TrashPage.tsx";
import { NotFoundPage } from "./pages/SimplePages.tsx";

/**
 * Shows the web interface in the user's language, or before login in the browser's language (LANG-01).
 */
function useLanguage(accountLanguage: string | null | undefined) {
  const language =
    typeof accountLanguage === "string" && isLanguage(accountLanguage)
      ? accountLanguage
      : browserLanguage();
  useEffect(() => {
    if (i18n.language !== language) {
      void i18n.changeLanguage(language);
    }
  }, [language]);
}

/** Shows the user's colour scheme. Before login, the last one used in this browser applies. */
function useColorScheme(scheme: ColorScheme | undefined) {
  const { setColorScheme } = useMantineColorScheme();
  useEffect(() => {
    if (scheme !== undefined) {
      setColorScheme(
        scheme === "Dark" ? "dark" : scheme === "Light" ? "light" : "auto",
      );
    }
  }, [scheme, setColorScheme]);
}

/**
 * The frame of the app for a logged-in user, in the user's language and colours; without login, and until the account has a
 * name (FRM-07), the page alone. It is the same for all these pages: going from one to another must not replace it, which
 * would lose the focus.
 */
function Frame({
  windowOpen,
  navigationType,
}: {
  windowOpen: boolean;
  navigationType: NavigationType;
}) {
  const account = useAccount();
  useLanguage(account?.language);
  useColorScheme(account?.colorScheme);
  const inApp = account !== null && account.name !== null;
  // Without login there is no window: the login page is shown at its address, whatever page lies behind.
  const behindWindow = windowOpen && inApp;
  const frame = useMemo(
    () => ({ behindWindow, navigationType }),
    [behindWindow, navigationType],
  );
  if (!inApp) {
    return windowOpen ? <RequireLogin /> : <Outlet />;
  }
  return (
    <AccountContext value={account}>
      <PageFrameContext value={frame}>
        {/* If the farms cannot be loaded, an open window, such as the settings, still works. */}
        <ErrorBoundary>
          <FarmPlaceProvider>
            <AppLayout />
          </FarmPlaceProvider>
        </ErrorBoundary>
      </PageFrameContext>
    </AccountContext>
  );
}

/** The page behind the link of an invitation. Someone who is logged in sees it in their language and colours too. */
function Invitation() {
  const account = useAccount();
  useLanguage(account?.language);
  useColorScheme(account?.colorScheme);
  // Another link opened in the same tab changes only what follows "#".
  const { hash } = useLocation();
  return <InvitationPage key={hash} />;
}

/** What someone sees at the address of a window that is not for them: the administration, or a farm. */
function NotFoundWindow({ onClose }: { onClose: () => void }) {
  const { t } = useTranslation();
  const title = t("notFound.title");
  useTabTitle(title);
  return (
    <AppWindow title={title} onClose={onClose}>
      <WindowBody>
        <Text>{t("notFound.text")}</Text>
      </WindowBody>
    </AppWindow>
  );
}

/** The window of the farm of the address. It closes when the user is no longer a member, or the farm is to be deleted. */
function OwnFarmWindow({ onClose }: { onClose: () => void }) {
  const { farmId } = useParams();
  const { data: farms } = useSuspenseQuery(farmsQuery);
  const farm = farms.find(({ id }) => id === farmId);
  const [shown, setShown] = useState<string | null>(null);
  if (farm && shown !== farm.id) {
    setShown(farm.id);
  }
  const isGone = farm === undefined ? shown === farmId : !!farm.deletion;
  useEffect(() => {
    if (isGone) {
      onClose();
    }
  }, [isGone, onClose]);
  if (isGone) {
    return null;
  }
  return farm ? (
    <FarmWindow farm={farm} onClose={onClose} />
  ) : (
    <NotFoundWindow onClose={onClose} />
  );
}

/** The settings, a farm or the administration over the page, for a logged-in user. */
function Windows({ onClose }: { onClose: () => void }) {
  const account = useAccount();
  return (
    account !== null &&
    account.name !== null && (
      <AccountContext value={account}>
        <Routes>
          <Route
            path="settings"
            element={<SettingsWindow onClose={onClose} />}
          />
          <Route
            path={farmWindowPath}
            element={<OwnFarmWindow onClose={onClose} />}
          />
          {/* One element for all its pages, so that the window stays while the user goes from one to another. */}
          <Route
            element={
              account.isAdmin ? (
                <AdminWindow onClose={onClose} />
              ) : (
                <NotFoundWindow onClose={onClose} />
              )
            }
          >
            {adminPaths.map((path) => (
              <Route key={path} path={path} element={null} />
            ))}
          </Route>
        </Routes>
      </AccountContext>
    )
  );
}

/** Gives the focus back to what opened a window: the button of the menu, or a link. */
function useFocusBack(windowOpen: boolean) {
  const opener = useRef<HTMLElement | null>(null);
  useEffect(() => {
    if (windowOpen) {
      return undefined;
    }
    const element = opener.current;
    opener.current = null;
    if (element?.isConnected) {
      element.focus();
    }
    const remember = ({ target }: FocusEvent) => {
      // What is in a menu is gone once it closes; the focus belongs to its button then.
      if (
        target instanceof HTMLElement &&
        !target.closest('[role="menu"], [role="dialog"]')
      ) {
        opener.current = target;
      }
    };
    document.addEventListener("focusin", remember);
    return () => document.removeEventListener("focusin", remember);
  }, [windowOpen]);
}

const pageBehindKey = "pageBehindWindow";

/** The page behind the window from before the user reloaded; null when the window was opened in another way. */
function pageBeforeReload(): string | null {
  const [entry] = performance.getEntriesByType("navigation");
  return entry && "type" in entry && entry.type === "reload"
    ? sessionStorage.getItem(pageBehindKey)
    : null;
}

/**
 * The page behind an open window: the one the user came from, also after reloading, or the overview when the window was
 * opened directly, for example from a bookmark; for the window of a farm, that of the farm. Closing the window leads back
 * to it.
 */
function usePageBehind(windowOpen: boolean) {
  const location = useLocation();
  const [behind, setBehind] = useState<Location | null>(null);
  if (!windowOpen && behind !== location) {
    setBehind(location);
  }
  const navigate = useNavigate();
  const stepsBack = useStepsBack();
  const [first] = useState(() => (windowOpen ? pageBeforeReload() : null));
  const farmId = matchPath(farmWindowPath, location.pathname)?.params.farmId;
  const direct = first ?? (farmId ? farmPath(farmId, "/") : "/");
  useEffect(() => {
    if (windowOpen && behind) {
      sessionStorage.setItem(pageBehindKey, createPath(behind));
    } else if (!windowOpen) {
      sessionStorage.removeItem(pageBehindKey);
    }
  }, [windowOpen, behind]);
  // Going back takes a moment: a second click on "Close" must not go back again.
  const closing = useRef(false);
  useEffect(() => {
    closing.current = false;
  }, [location]);
  const close = useCallback(() => {
    if (closing.current) {
      return;
    }
    closing.current = true;
    const steps = behind && stepsBack(behind.key);
    if (steps) {
      void navigate(-steps);
    } else {
      void navigate(behind ?? direct, { replace: true });
    }
  }, [behind, direct, navigate, stepsBack]);
  return { page: windowOpen ? (behind ?? direct) : location, close };
}

/**
 * Pages below require a login. Without one, the login page is shown at the same address; before the first start is
 * complete, the set-up page (ACC-01). An account without a name is asked for it first (FRM-07).
 */
function RequireLogin() {
  const account = useAccount();
  const setupRequired = useSetupRequired();
  if (setupRequired) {
    return <SetupPage />;
  }
  if (account === null) {
    return <LoginPage />;
  }
  return account.name === null ? (
    <NamePage email={account.email} />
  ) : (
    <Outlet />
  );
}

/** What a redirect passes on: how the user came to the address that led further. */
interface Redirected {
  cameBy: NavigationType;
}

function isRedirected(state: unknown): state is Redirected {
  return typeof state === "object" && state !== null && "cameBy" in state;
}

/**
 * How the current address was reached. A redirect does not count: after opening the start page, the focus is at the top as
 * on any page that was opened, and not on the title as after a link.
 */
function useCameBy(): NavigationType {
  const type = useNavigationType();
  const state: unknown = useLocation().state;
  // Reloading and going back find the same state again, but are no redirect.
  return type === NavigationType.Replace && isRedirected(state)
    ? state.cameBy
    : type;
}

/** The overview of a farm; all that is left of one that is to be deleted (FRM-08). */
function FarmStart({ farm }: { farm: Farm }) {
  return farm.deletion ? (
    <LockedFarmPage farm={farm} deletion={farm.deletion} />
  ) : (
    <DashboardPage />
  );
}

/**
 * The start page leads to the farm that was open last. Addresses from version 0.9, without a farm, lead to the farm the user
 * joined first if they name a field or a device: it has everything the account had then.
 */
function ToFarm() {
  const { farms, farm } = useFarmPlace();
  const { behindWindow, navigationType } = use(PageFrameContext);
  const { pathname, search } = useLocation();
  if (farm === null) {
    return <NewFarmPage />;
  }
  if (behindWindow) {
    // The address is that of the window, so it stays. Closing the window leads on.
    return <FarmStart farm={farm} />;
  }
  const to = /\/[0-9a-f]{8}-[0-9a-f-]{27}/i.test(pathname) ? farms[0] : farm;
  return (
    <Navigate
      to={farmPath(to.id, pathname) + search}
      replace
      state={{ cameBy: navigationType } satisfies Redirected}
    />
  );
}

/** Nothing on a page, such as a search, belongs to another farm: with the farm as key, each starts anew. */
function OneFarm() {
  useClearedStage();
  return <Outlet />;
}

/** The pages of the farm of the address. A farm the user is not a member of does not exist for them. */
function FarmPages() {
  const { farmId } = useParams();
  const { farm } = useFarmPlace();
  const { behindWindow } = use(PageFrameContext);
  const isOpen = farm !== null && farm.id === farmId;
  useEffect(() => {
    if (isOpen) {
      rememberFarm(farm.id);
    }
  }, [isOpen, farm]);
  if (farm === null) {
    return <NewFarmPage />;
  }
  if (!isOpen && wasOpenHere(farmId)) {
    // Someone else has logged in at the address the user before left. Behind a window, the address is not this one.
    return behindWindow ? (
      <FarmStart farm={farm} />
    ) : (
      <Navigate to="/" replace />
    );
  }
  if (!isOpen) {
    return (
      <Sheet>
        <NotFoundPage />
      </Sheet>
    );
  }
  return farm.deletion ? (
    <LockedFarmPage key={farm.id} farm={farm} deletion={farm.deletion} />
  ) : (
    <OneFarm key={farm.id} />
  );
}

/** Reloading or closing the page would lose texts that are not saved yet (ACC-10): the browser asks first. */
function useUnsavedTextsWarning() {
  const queryClient = useQueryClient();
  useEffect(() => {
    const ask = (event: BeforeUnloadEvent) => {
      if (
        queryClient.getQueryCache().findAll({ queryKey: [textDraftsKey] })
          .length > 0
      ) {
        event.preventDefault();
      }
    };
    window.addEventListener("beforeunload", ask);
    return () => window.removeEventListener("beforeunload", ask);
  }, [queryClient]);
}

export function App() {
  // Together with the session: the login page then has its welcome text sooner, and moves less.
  usePrefetchQuery(siteTextsQuery);
  useUnsavedTextsWarning();
  const { pathname } = useLocation();
  const navigationType = useCameBy();
  const windowOpen = isWindowPath(pathname);
  const { page, close } = usePageBehind(windowOpen);
  useFocusBack(windowOpen);
  return (
    <>
      <Routes location={page}>
        {/* Reached from a link, without login. */}
        <Route path="reset-password" element={<ResetPasswordPage />} />
        <Route path="invitation" element={<Invitation />} />
        <Route path="sign-up" element={<SignUpPage />} />
        <Route path="forgot-password" element={<ForgotPasswordPage />} />
        <Route path="confirm-email" element={<ConfirmEmailPage />} />
        <Route
          element={
            <Frame windowOpen={windowOpen} navigationType={navigationType} />
          }
        >
          <Route path="privacy" element={<LegalPage kind="PrivacyPolicy" />} />
          <Route
            path="legal-notice"
            element={<LegalPage kind="LegalNotice" />}
          />
          <Route element={<RequireLogin />}>
            <Route index element={<ToFarm />} />
            <Route path="fields/*" element={<ToFarm />} />
            <Route path="devices/*" element={<ToFarm />} />
            <Route path="farms/new" element={<NewFarmPage />} />
            <Route path="farms/:farmId" element={<FarmPages />}>
              <Route index element={<DashboardPage />} />
              <Route path="fields" element={<FieldsPage />} />
              <Route path="fields/trash" element={<TrashPage />} />
              <Route path="fields/import" element={<ImportPage />} />
              <Route path="fields/:id" element={<FieldPage />} />
              <Route
                path="fields/:id/conflicts/:conflictId"
                element={<ConflictPage />}
              />
              <Route path="devices" element={<DevicesPage />}>
                <Route index element={<ConnectingPage />} />
                <Route path="new" element={<NewDevicePage />} />
                <Route path=":id" element={<DevicePage />} />
              </Route>
            </Route>
            <Route element={<SheetPage />}>
              <Route path="*" element={<NotFoundPage />} />
            </Route>
          </Route>
        </Route>
      </Routes>
      {windowOpen && (
        <Suspense fallback={null}>
          <Windows onClose={close} />
        </Suspense>
      )}
    </>
  );
}
