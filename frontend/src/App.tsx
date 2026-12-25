import { useMantineColorScheme } from "@mantine/core";
import { usePrefetchQuery, useQueryClient } from "@tanstack/react-query";
import { lazy, useEffect } from "react";
import type { ColorScheme } from "./api/client.ts";
import { Outlet, Route, Routes } from "react-router";
import { AccountContext, useAccount, useSetupRequired } from "./api/session.ts";
import { siteTextsQuery } from "./api/siteTexts.ts";
import { textDraftsKey } from "./api/textDrafts.ts";
import { browserLanguage, i18n, isLanguage } from "./i18n/i18n.ts";
import { AppLayout } from "./layout/AppLayout.tsx";
import { LegalPage } from "./pages/LegalPage.tsx";
import { LoginPage } from "./pages/LoginPage.tsx";
import { ConfirmEmailPage } from "./pages/ConfirmEmailPage.tsx";
import { ForgotPasswordPage } from "./pages/ForgotPasswordPage.tsx";
import { InvitationPage } from "./pages/InvitationPage.tsx";
import { ResetPasswordPage } from "./pages/ResetPasswordPage.tsx";
import { SignUpPage } from "./pages/SignUpPage.tsx";
import { SetupPage } from "./pages/SetupPage.tsx";
import { AdminPage } from "./pages/admin/AdminPage.tsx";
import { operatorTexts } from "./pages/admin/operatorTexts.ts";
import { TextPage } from "./pages/admin/TextPage.tsx";
import { SettingsPage } from "./pages/SettingsPage.tsx";
import { DevicesPage } from "./pages/devices/DevicesPage.tsx";
import { NewDevicePage } from "./pages/devices/NewDevicePage.tsx";
import { NotFoundPage } from "./pages/SimplePages.tsx";

// The dashboard and the field pages bring the map library, so they are loaded only when they are opened: the login page
// does not wait for it.
const DashboardPage = lazy(() =>
  import("./pages/DashboardPage.tsx").then((module) => ({
    default: module.DashboardPage,
  })),
);
const FieldsPage = lazy(() =>
  import("./pages/fields/FieldsPage.tsx").then((module) => ({
    default: module.FieldsPage,
  })),
);
const ConflictPage = lazy(() =>
  import("./pages/fields/ConflictPage.tsx").then((module) => ({
    default: module.ConflictPage,
  })),
);
const TrashPage = lazy(() =>
  import("./pages/fields/TrashPage.tsx").then((module) => ({
    default: module.TrashPage,
  })),
);
const FieldPage = lazy(() =>
  import("./pages/fields/FieldPage.tsx").then((module) => ({
    default: module.FieldPage,
  })),
);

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
 * The frame of the app for a logged-in user, in the user's language and colours; without login, the page alone. It is the
 * same for all these pages: going from one to another must not replace it, which would lose the focus.
 */
function Frame() {
  const account = useAccount();
  useLanguage(account?.language);
  useColorScheme(account?.colorScheme);
  return account === null ? (
    <Outlet />
  ) : (
    <AccountContext value={account}>
      <AppLayout />
    </AccountContext>
  );
}

/**
 * Pages below require a login. Without one, the login page is shown at the same address; before the first start is
 * complete, the set-up page (ACC-01).
 */
function RequireLogin() {
  const account = useAccount();
  const setupRequired = useSetupRequired();
  if (setupRequired) {
    return <SetupPage />;
  }
  return account === null ? <LoginPage /> : <Outlet />;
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
  return (
    <Routes>
      {/* Reached from a link, without login. */}
      <Route path="reset-password" element={<ResetPasswordPage />} />
      <Route path="invitation" element={<InvitationPage />} />
      <Route path="sign-up" element={<SignUpPage />} />
      <Route path="forgot-password" element={<ForgotPasswordPage />} />
      <Route path="confirm-email" element={<ConfirmEmailPage />} />
      <Route element={<Frame />}>
        <Route path="privacy" element={<LegalPage kind="PrivacyPolicy" />} />
        <Route path="legal-notice" element={<LegalPage kind="LegalNotice" />} />
        <Route element={<RequireLogin />}>
          <Route index element={<DashboardPage />} />
          <Route path="fields" element={<FieldsPage />} />
          <Route path="fields/trash" element={<TrashPage />} />
          <Route path="fields/:id" element={<FieldPage />} />
          <Route
            path="fields/:id/conflicts/:conflictId"
            element={<ConflictPage />}
          />
          <Route path="devices" element={<DevicesPage />} />
          <Route path="devices/new" element={<NewDevicePage />} />
          <Route path="devices/:id" element={<DevicesPage />} />
          <Route path="settings" element={<SettingsPage />} />
          <Route path="admin" element={<AdminPage />} />
          {operatorTexts.map((entry) => (
            <Route
              key={entry.kind}
              path={entry.path}
              element={<TextPage key={entry.kind} entry={entry} />}
            />
          ))}
          <Route path="*" element={<NotFoundPage />} />
        </Route>
      </Route>
    </Routes>
  );
}
