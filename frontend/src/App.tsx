import { useEffect } from "react";
import { Outlet, Route, Routes } from "react-router";
import { AccountContext, useAccount } from "./api/session.ts";
import { browserLanguage, i18n, isLanguage } from "./i18n/i18n.ts";
import { AppLayout } from "./layout/AppLayout.tsx";
import { LoginPage } from "./pages/LoginPage.tsx";
import { SettingsPage } from "./pages/SettingsPage.tsx";
import { DevicePage } from "./pages/devices/DevicePage.tsx";
import { DevicesPage } from "./pages/devices/DevicesPage.tsx";
import { NewDevicePage } from "./pages/devices/NewDevicePage.tsx";
import {
  DashboardPage,
  FieldsPage,
  NotFoundPage,
} from "./pages/SimplePages.tsx";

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

/** Pages below require a login. Without one, the login page is shown at the same address. */
function RequireLogin() {
  const account = useAccount();
  useLanguage(account?.language);
  return account === null ? (
    <LoginPage />
  ) : (
    <AccountContext value={account}>
      <Outlet />
    </AccountContext>
  );
}

export function App() {
  return (
    <Routes>
      <Route element={<RequireLogin />}>
        <Route element={<AppLayout />}>
          <Route index element={<DashboardPage />} />
          <Route path="fields" element={<FieldsPage />} />
          <Route path="devices" element={<DevicesPage />} />
          <Route path="devices/new" element={<NewDevicePage />} />
          <Route path="devices/:id" element={<DevicePage />} />
          <Route path="settings" element={<SettingsPage />} />
          <Route path="*" element={<NotFoundPage />} />
        </Route>
      </Route>
    </Routes>
  );
}
