import { Text, useMantineColorScheme } from "@mantine/core";
import { usePrefetchQuery, useQueryClient } from "@tanstack/react-query";
import {
  Suspense,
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
  Outlet,
  Route,
  Routes,
  useLocation,
  useNavigate,
  useNavigationType,
  type Location,
  type NavigationType,
} from "react-router";
import { AccountContext, useAccount, useSetupRequired } from "./api/session.ts";
import { siteTextsQuery } from "./api/siteTexts.ts";
import { textDraftsKey } from "./api/textDrafts.ts";
import { browserLanguage, i18n, isLanguage } from "./i18n/i18n.ts";
import { AppLayout } from "./layout/AppLayout.tsx";
import { AppWindow, WindowBody } from "./layout/AppWindow.tsx";
import { SheetPage } from "./layout/Stage.tsx";
import {
  adminPaths,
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
import { ConflictPage } from "./pages/fields/ConflictPage.tsx";
import { FieldPage } from "./pages/fields/FieldPage.tsx";
import { FieldsPage } from "./pages/fields/FieldsPage.tsx";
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
 * name (FRM-07), the page alone. It is the
 * same for all these pages: going from one to another must not replace it, which would lose the focus.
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
        <AppLayout />
      </PageFrameContext>
    </AccountContext>
  );
}

/** What someone who is not an admin sees at an address of the administration. */
function NoAdminWindow({ onClose }: { onClose: () => void }) {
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

/** The settings or the administration over the page, for a logged-in user. */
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
          {/* One element for all its pages, so that the window stays while the user goes from one to another. */}
          <Route
            element={
              account.isAdmin ? (
                <AdminWindow onClose={onClose} />
              ) : (
                <NoAdminWindow onClose={onClose} />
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
 * opened directly, for example from a bookmark. Closing the window leads back to it.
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
      void navigate(behind ?? first ?? "/", { replace: true });
    }
  }, [behind, first, navigate, stepsBack]);
  return { page: windowOpen ? (behind ?? first ?? "/") : location, close };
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
  const navigationType = useNavigationType();
  const windowOpen = isWindowPath(pathname);
  const { page, close } = usePageBehind(windowOpen);
  useFocusBack(windowOpen);
  return (
    <>
      <Routes location={page}>
        {/* Reached from a link, without login. */}
        <Route path="reset-password" element={<ResetPasswordPage />} />
        <Route path="invitation" element={<InvitationPage />} />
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
            <Route index element={<DashboardPage />} />
            <Route path="fields" element={<FieldsPage />} />
            <Route path="fields/trash" element={<TrashPage />} />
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
