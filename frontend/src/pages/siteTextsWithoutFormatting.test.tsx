import { screen } from "@testing-library/react";
import { expect, it, vi } from "vitest";
import { App } from "../App.tsx";
import { fakeServer, renderAt } from "../test/render.tsx";

// As when the file cannot be loaded: a bad connection, or a page opened before an update of the server.
vi.mock("../components/Markdown.tsx", () => {
  throw new Error("Failed to fetch dynamically imported module");
});

it("shows the login form and the plain welcome text when the formatting cannot be loaded (ACC-10)", async () => {
  // React reports the caught error.
  const reported = vi.spyOn(console, "error").mockImplementation(() => {});
  fakeServer(
    () => ({
      body: {
        account: null,
        setupRequired: false,
        registrationOpen: false,
        passwordResetByEmail: true,
      },
    }),
    {
      siteTexts: {
        welcome: {
          texts: { en: "This is **our** server." },
          serverLanguage: "en",
        },
      },
    },
  );
  renderAt("/", <App />);

  expect(await screen.findByText("This is **our** server.")).toBeVisible();
  expect(screen.getByRole("button", { name: "Log in" })).toBeInTheDocument();
  reported.mockRestore();
});
