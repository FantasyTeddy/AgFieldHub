import "@testing-library/jest-dom/vitest";
import { notifications } from "@mantine/notifications";
import { cleanup, configure } from "@testing-library/react";
import { afterEach, beforeAll, vi } from "vitest";
import { initI18n } from "../i18n/i18n.ts";

// jsdom lacks APIs that Mantine uses.
Object.defineProperty(window, "matchMedia", {
  writable: true,
  value: (query: string) => ({
    matches: false,
    media: query,
    onchange: null,
    addEventListener: () => {},
    removeEventListener: () => {},
    addListener: () => {},
    removeListener: () => {},
    dispatchEvent: () => false,
  }),
});

Element.prototype.scrollIntoView = () => {};
Element.prototype.scrollTo = () => {};
window.scrollTo = () => {};

class ResizeObserverStub {
  observe() {}
  unobserve() {}
  disconnect() {}
}
window.ResizeObserver = ResizeObserverStub;

// Mantine measures a growing text area again once the fonts are loaded.
Object.defineProperty(document, "fonts", { value: new EventTarget() });

// React shows content up to 300 ms after a loading placeholder, twice on some pages. The default limit of one second leaves
// too little for a busy machine.
configure({ asyncUtilTimeout: 5000 });

beforeAll(async () => {
  await initI18n("en");
});

afterEach(() => {
  cleanup();
  // Notifications live in a global store; without this, one test's messages show up in the next.
  notifications.clean();
  notifications.cleanQueue();
  vi.unstubAllGlobals();
  sessionStorage.clear();
  localStorage.clear();
  document.cookie
    .split("; ")
    .filter((cookie) => cookie.length > 0)
    .forEach((cookie) => {
      document.cookie = `${cookie.split("=")[0]}=; expires=Thu, 01 Jan 1970 00:00:00 GMT; path=/`;
    });
});
