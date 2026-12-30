import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { App } from "./App.tsx";
import { fakeServer, renderAt, testAccount } from "./test/render.tsx";

describe("App", () => {
  it("shows the login page while nobody is logged in", async () => {
    fakeServer(() => ({ body: { account: null } }));

    renderAt("/farms/farm-1/fields", <App />);

    expect(
      await screen.findByRole("heading", { name: "Log in" }),
    ).toBeInTheDocument();
  });

  it("logs in and shows the page that was requested", async () => {
    let account: typeof testAccount | null = null;
    const requests = fakeServer((request) => {
      if (request.method === "POST" && request.path === "/app/api/session") {
        account = testAccount;
        return { body: { account } };
      }
      if (request.path === "/app/api/farms/farm-1/fields") {
        return { body: [] };
      }
      return { body: { account } };
    });
    document.cookie = "XSRF-TOKEN=token%2Fvalue; path=/";
    renderAt("/farms/farm-1/fields", <App />);

    await userEvent.type(
      await screen.findByLabelText(/Email address/),
      testAccount.email,
    );
    await userEvent.type(screen.getByLabelText(/Password/), "a long password");
    await userEvent.click(screen.getByRole("button", { name: "Log in" }));

    expect(
      await screen.findByRole("heading", { name: "Fields" }),
    ).toBeInTheDocument();
    const login = requests.find((request) => request.method === "POST")!;
    expect(login.body).toEqual({
      email: testAccount.email,
      password: "a long password",
      cancelDeletion: false,
    });
    // The antiforgery token from the cookie is sent in a header (ADR-0018).
    expect(login.headers.get("X-XSRF-TOKEN")).toBe("token/value");
  });

  it("sends the antiforgery token of HTTPS rather than an older one of HTTP", async () => {
    const requests = fakeServer(() => ({ body: { account: null } }));
    vi.spyOn(document, "cookie", "get").mockReturnValue(
      "XSRF-TOKEN=old; __Host-XSRF-TOKEN=token%2Fvalue",
    );
    renderAt("/", <App />);

    await userEvent.click(
      await screen.findByRole("button", { name: "Log in" }),
    );

    await waitFor(() => {
      const login = requests.find((request) => request.method === "POST");
      expect(login?.headers.get("X-XSRF-TOKEN")).toBe("token/value");
    });
    vi.restoreAllMocks();
  });

  it("shows why a login failed", async () => {
    fakeServer((request) =>
      request.method === "POST"
        ? { status: 401, body: { code: "InvalidLogin" } }
        : { body: { account: null } },
    );
    renderAt("/", <App />);

    await userEvent.type(
      await screen.findByLabelText(/Email address/),
      testAccount.email,
    );
    await userEvent.type(screen.getByLabelText(/Password/), "wrong");
    await userEvent.click(screen.getByRole("button", { name: "Log in" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "The email address or password is wrong.",
    );
  });

  it("has the main navigation with the current page marked (UI-01)", async () => {
    fakeServer((request) =>
      request.path === "/app/api/farms/farm-1/devices"
        ? { body: [] }
        : { body: { account: testAccount } },
    );

    renderAt("/farms/farm-1/devices", <App />);

    const navigation = await screen.findByRole("navigation", {
      name: "Main navigation",
    });
    expect(
      within(navigation)
        .getAllByRole("link")
        .map((link) => link.textContent),
    ).toEqual(["Overview", "Fields", "Devices"]);
    expect(screen.getByRole("link", { name: "Devices" })).toHaveAttribute(
      "aria-current",
      "page",
    );
  });

  it("leads to the settings through the account menu, not the navigation", async () => {
    fakeServer((request) =>
      request.path === "/app/api/farms/farm-1/devices"
        ? { body: [] }
        : { body: { account: testAccount } },
    );
    renderAt("/farms/farm-1/devices", <App />);

    await userEvent.click(
      await screen.findByRole("button", {
        name: `Account: ${testAccount.name}`,
      }),
    );

    expect(
      await screen.findByRole("menuitem", { name: "Settings" }),
    ).toHaveAttribute("href", "/settings");
    // The website of the project and GitHub do not learn the address of this server.
    const guide = screen.getByRole("menuitem", { name: "Guide" });
    expect(guide).toHaveAttribute(
      "href",
      "https://fantasyteddy.github.io/AgFieldHub/guide/",
    );
    expect(guide).toHaveAttribute("rel", "noreferrer");
    expect(
      screen.getByRole("menuitem", { name: "Report a problem" }),
    ).toHaveAttribute(
      "href",
      "https://github.com/FantasyTeddy/AgFieldHub/issues/new?template=problem.yml",
    );
  });

  it("shows the login page when the session has ended", async () => {
    let calls = 0;
    fakeServer((request) => {
      if (request.path === "/app/api/account/preferences") {
        return { status: 401 };
      }
      calls++;
      return { body: { account: calls === 1 ? testAccount : null } };
    });
    renderAt("/settings", <App />);

    await userEvent.click(await screen.findByLabelText(/Imperial/));

    await waitFor(() =>
      expect(
        screen.getByRole("heading", { name: "Log in" }),
      ).toBeInTheDocument(),
    );
  });
});
