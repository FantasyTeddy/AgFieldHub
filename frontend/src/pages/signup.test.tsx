import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { App } from "../App.tsx";
import {
  emptyDashboard,
  fakeServer,
  renderAt,
  testAccount,
} from "../test/render.tsx";

describe("sign-up (ACC-02)", () => {
  it("is offered on the login page only while it is open", async () => {
    fakeServer(() => ({ body: { account: null, registrationOpen: false } }));
    const { unmount } = renderAt("/", <App />);
    await screen.findByRole("button", { name: "Log in" });
    expect(
      screen.queryByRole("link", { name: "Create an account" }),
    ).not.toBeInTheDocument();
    unmount();

    fakeServer(() => ({ body: { account: null, registrationOpen: true } }));
    renderAt("/", <App />);
    expect(
      await screen.findByRole("link", { name: "Create an account" }),
    ).toHaveAttribute("href", "/sign-up");
  });

  it("creates the account and opens the dashboard", async () => {
    let session: object = { account: null, registrationOpen: true };
    const requests = fakeServer((request) => {
      if (request.path === "/app/api/registration") {
        session = { account: { ...testAccount, email: "new@example.com" } };
        return { body: { session, confirmationSent: false } };
      }
      if (request.path === "/app/api/farms/farm-1/fields") {
        return { body: [] };
      }
      if (request.path === "/app/api/farms/farm-1/dashboard") {
        return { body: emptyDashboard };
      }
      return { body: session };
    });
    renderAt("/sign-up", <App />);

    await userEvent.type(
      await screen.findByLabelText(/Your name/),
      "Ann Newcomer",
    );
    await userEvent.type(
      await screen.findByLabelText(/Email address/),
      "new@example.com",
    );
    await userEvent.type(
      screen.getByLabelText(/^Password/),
      "a long and uncommon password",
    );
    await userEvent.click(
      screen.getByRole("button", { name: "Create account" }),
    );

    expect(
      await screen.findByRole("heading", {
        level: 1,
        name: "Connect your first tractor",
      }),
    ).toBeInTheDocument();
    expect(
      requests.find((request) => request.path === "/app/api/registration")
        ?.body,
    ).toEqual({
      name: "Ann Newcomer",
      email: "new@example.com",
      password: "a long and uncommon password",
      language: "en",
    });
  });

  it("with email set up, asks to open the link of the mail instead of logging in", async () => {
    fakeServer((request) =>
      request.path === "/app/api/registration"
        ? { body: { session: null, confirmationSent: true } }
        : { body: { account: null, registrationOpen: true } },
    );
    renderAt("/sign-up", <App />);

    await userEvent.type(
      await screen.findByLabelText(/Email address/),
      "new@example.com",
    );
    await userEvent.type(
      screen.getByLabelText(/^Password/),
      "a long and uncommon password",
    );
    await userEvent.click(
      screen.getByRole("button", { name: "Create account" }),
    );

    expect(
      await screen.findByText(
        "Almost done: AgFieldHub sent a link to new@example.com. Open it to confirm the address and use your account.",
      ),
    ).toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: "Create account" }),
    ).not.toBeInTheDocument();
    expect(
      screen.getByRole("heading", { level: 1, name: "Create an account" }),
    ).toBeInTheDocument();
  });

  it("says when accounts are by invitation only", async () => {
    fakeServer(() => ({ body: { account: null, registrationOpen: false } }));
    renderAt("/sign-up", <App />);

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Accounts on this server are created by invitation only.",
    );
    expect(
      screen.queryByRole("button", { name: "Create account" }),
    ).not.toBeInTheDocument();
  });

  it("says so when the admin's choice cannot be loaded", async () => {
    fakeServer((request) => {
      if (request.path === "/app/api/admin/settings") {
        return { status: 500 };
      }
      if (request.path === "/app/api/admin/users") {
        return { body: { users: [], page: 1, pageSize: 25, total: 0 } };
      }
      if (request.path === "/app/api/admin/invitations") {
        return { body: [] };
      }
      return { body: { account: { ...testAccount, isAdmin: true } } };
    });
    renderAt("/admin", <App />);

    // The request is tried once more first.
    expect(
      await screen.findByRole("alert", {}, { timeout: 4000 }),
    ).toBeInTheDocument();
  });

  it("is opened by the admin next to the invitations, with a note that addresses are not checked", async () => {
    let open = false;
    const requests = fakeServer((request) => {
      if (request.path === "/app/api/admin/settings/registration") {
        open = JSON.stringify(request.body) === JSON.stringify({ open: true });
        return { status: 204 };
      }
      if (request.path === "/app/api/admin/settings") {
        return { body: { registrationOpen: open, emailConfigured: false } };
      }
      if (request.path === "/app/api/admin/users") {
        return { body: { users: [], page: 1, pageSize: 25, total: 0 } };
      }
      if (request.path === "/app/api/admin/invitations") {
        return { body: [] };
      }
      return { body: { account: { ...testAccount, isAdmin: true } } };
    });
    renderAt("/admin", <App />);

    await userEvent.click(
      await screen.findByRole("radio", { name: /Anyone can sign up/ }),
    );

    expect(
      await screen.findByText(
        "Email is not set up, so the addresses of new accounts are not checked.",
      ),
    ).toBeInTheDocument();
    expect(
      requests.find(
        (request) => request.path === "/app/api/admin/settings/registration",
      )?.body,
    ).toEqual({ open: true });
  });
});
