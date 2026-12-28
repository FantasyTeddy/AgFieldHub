import "@fontsource-variable/atkinson-hyperlegible-next/index.css";
import "@mantine/core/styles.css";
import "@mantine/notifications/styles.css";
import "./surfaces.css";
import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { BrowserRouter } from "react-router";
import { App } from "./App.tsx";
import { browserLanguage, initI18n } from "./i18n/i18n.ts";
import { createQueryClient } from "./api/queryClient.ts";
import { Providers } from "./Providers.tsx";

await initI18n(browserLanguage());

createRoot(document.getElementById("root")!).render(
  <StrictMode>
    <Providers queryClient={createQueryClient()}>
      <BrowserRouter>
        <App />
      </BrowserRouter>
    </Providers>
  </StrictMode>,
);
