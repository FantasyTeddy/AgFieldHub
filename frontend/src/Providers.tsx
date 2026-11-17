import { MantineProvider } from "@mantine/core";
import { Notifications } from "@mantine/notifications";
import { QueryClientProvider, type QueryClient } from "@tanstack/react-query";
import { Suspense, type ReactNode } from "react";
import { I18nextProvider } from "react-i18next";
import { ErrorBoundary } from "./components/ErrorBoundary.tsx";
import { Loading } from "./components/Loading.tsx";
import { i18n } from "./i18n/i18n.ts";
import { cssVariablesResolver, theme } from "./theme.ts";

/** Everything the pages need: theme, data, translations. The router is added by the caller. */
export function Providers({
  queryClient,
  children,
  env = "default",
}: {
  queryClient: QueryClient;
  children: ReactNode;
  /** "test" turns off transitions and portals, as Mantine recommends for tests. */
  env?: "default" | "test";
}) {
  return (
    <MantineProvider
      theme={theme}
      cssVariablesResolver={cssVariablesResolver}
      defaultColorScheme="auto"
      env={env}
    >
      <Notifications position="top-center" />
      <QueryClientProvider client={queryClient}>
        <I18nextProvider i18n={i18n}>
          <ErrorBoundary>
            <Suspense fallback={<Loading />}>{children}</Suspense>
          </ErrorBoundary>
        </I18nextProvider>
      </QueryClientProvider>
    </MantineProvider>
  );
}
