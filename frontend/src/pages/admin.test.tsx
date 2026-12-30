import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { App } from "../App.tsx";
import {
  emptyDashboard,
  fakeServer,
  renderAt,
  testAccount,
} from "../test/render.tsx";

const admin = { ...testAccount, isAdmin: true };

const users = [
  {
    id: admin.id,
    email: admin.email,
    name: admin.name,
    isAdmin: true,
    disabledAt: null,
    createdAt: "2026-03-01T10:00:00Z",
    devices: 1,
    fields: 3,
    isYou: true,
    confirmationPending: false,
  },
  {
    id: "0195a1b2-0000-7000-8000-000000000002",
    email: "beat@example.com",
    name: "Beat Keller",
    isAdmin: false,
    disabledAt: null,
    createdAt: "2026-04-02T10:00:00Z",
    devices: 2,
    fields: 14,
    isYou: false,
    confirmationPending: false,
  },
  {
    id: "0195a1b2-0000-7000-8000-000000000003",
    email: "carla@example.com",
    name: null,
    isAdmin: false,
    disabledAt: null,
    createdAt: "2026-11-20T10:00:00Z",
    devices: 0,
    fields: 0,
    isYou: false,
    confirmationPending: true,
  },
];

const invitation = {
  id: "0195a1b2-0000-7000-8000-000000000009",
  email: "lea@example.com",
  expiresAt: "2026-11-28T10:00:00Z",
  expired: false,
};

function server(account: typeof testAccount) {
  return fakeServer((request) => {
    if (request.path === "/app/api/admin/users") {
      return { body: { users, page: 1, pageSize: 50, total: users.length } };
    }
    const one = users.find(
      ({ id }) => request.path === `/app/api/admin/users/${id}`,
    );
    if (one) {
      return { body: one };
    }
    if (request.path === "/app/api/admin/invitations") {
      return request.method === "POST"
        ? {
            body: {
              invitation: { ...invitation, email: "new@example.com" },
              link: "http://localhost/invitation#token=new",
            },
          }
        : { body: [invitation] };
    }
    if (request.path.endsWith("/password-reset-link")) {
      return {
        body: {
          link: "http://localhost/reset-password#user=x&token=abc",
          expiresAt: "2026-11-22T10:00:00Z",
        },
      };
    }
    if (request.method === "PUT" || request.method === "DELETE") {
      return { status: 204 };
    }
    if (request.path === "/app/api/farms/farm-1/fields") {
      return { body: [] };
    }
    if (request.path === "/app/api/farms/farm-1/dashboard") {
      return { body: emptyDashboard };
    }
    return { body: { account } };
  });
}

describe("admin area (ACC-07)", () => {
  it("is in the account menu of admins only", async () => {
    server(testAccount);
    renderAt("/", <App />);
    await userEvent.click(
      await screen.findByRole("button", { name: /Account/ }),
    );
    expect(
      screen.queryByRole("menuitem", { name: "Administration" }),
    ).not.toBeInTheDocument();
  });

  it("leads admins from the account menu to the users", async () => {
    server(admin);
    renderAt("/", <App />);
    await userEvent.click(
      await screen.findByRole("button", { name: /Account/ }),
    );
    await userEvent.click(
      screen.getByRole("menuitem", { name: "Administration" }),
    );

    expect(
      await screen.findByRole("heading", { level: 1, name: "Administration" }),
    ).toBeInTheDocument();
    const list = screen.getByRole("list", { name: "Users" });
    expect(within(list).getByText("beat@example.com")).toBeInTheDocument();
    const row = within(list).getByText("beat@example.com").closest("li");
    expect(row).toHaveTextContent("2 devices");
    expect(row).toHaveTextContent("14 fields");
  });

  it("marks accounts whose address is not confirmed yet (ACC-02)", async () => {
    server(admin);
    renderAt("/admin", <App />);
    const list = await screen.findByRole("list", { name: "Users" });
    const rows = await within(list).findAllByRole("listitem");

    const carla = rows.find((row) => row.textContent?.includes("carla@"));
    const beat = rows.find((row) => row.textContent?.includes("beat@"));
    expect(carla).toHaveTextContent("Not confirmed");
    expect(beat).not.toHaveTextContent("Not confirmed");
  });

  it("disables another user after asking", async () => {
    const requests = server(admin);
    renderAt("/admin", <App />);
    await userEvent.click(
      await screen.findByRole("link", { name: "Manage: beat@example.com" }),
    );
    await userEvent.click(
      await screen.findByRole("button", { name: "Disable" }),
    );
    const dialog = await screen.findByRole("dialog", {
      name: "Disable beat@example.com?",
    });
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Disable" }),
    );

    await waitFor(() => expect(dialog).not.toBeInTheDocument());
    const put = requests.find((request) => request.method === "PUT");
    expect(put?.path).toBe(`/app/api/admin/users/${users[1].id}/disabled`);
    expect(put?.body).toEqual({ disabled: true });
  });

  it("shows a reset link with a QR code, as email is not set up (ACC-05)", async () => {
    server(admin);
    renderAt("/admin", <App />);
    await userEvent.click(
      await screen.findByRole("link", { name: "Manage: beat@example.com" }),
    );
    await userEvent.click(
      await screen.findByRole("button", {
        name: "Create password reset link",
      }),
    );

    const card = await screen.findByRole("region", {
      name: "Password reset link for beat@example.com",
    });
    expect(within(card).getByRole("textbox", { name: "Link" })).toHaveValue(
      "http://localhost/reset-password#user=x&token=abc",
    );
    expect(
      within(card).getByRole("img", { name: "QR code of the link" }),
    ).toBeInTheDocument();
  });

  it("offers no actions on the admin's own account", async () => {
    server(admin);
    renderAt("/admin", <App />);
    await userEvent.click(
      within(await screen.findByRole("list", { name: "Users" })).getByRole(
        "link",
        { name: "Manage: farmer@example.com" },
      ),
    );

    expect(
      await screen.findByText(/This is your own account/),
    ).toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: "Disable" }),
    ).not.toBeInTheDocument();
  });
});

describe("user list with many accounts", () => {
  it("searches on the server and has pages", async () => {
    const requests = fakeServer((request) => {
      if (request.path === "/app/api/admin/users") {
        return { body: { users, page: 1, pageSize: 50, total: 120 } };
      }
      if (request.path === "/app/api/admin/invitations") {
        return { body: [] };
      }
      return { body: { account: admin } };
    });
    renderAt("/admin", <App />);

    await userEvent.click(
      await screen.findByRole("button", { name: "Page 2" }),
    );
    await userEvent.type(
      screen.getByRole("searchbox", {
        name: "Search by name or email address",
      }),
      "beat",
    );

    await vi.waitFor(() =>
      expect(
        requests.some(
          (request) =>
            request.path === "/app/api/admin/users" &&
            request.query === "?search=beat&page=1",
        ),
      ).toBe(true),
    );
    expect(
      requests.some((request) => request.query === "?search=&page=2"),
    ).toBe(true);
    expect(screen.getByRole("button", { name: "Page 3" })).toBeInTheDocument();
  });
});

describe("invitations (ACC-05)", () => {
  it("invites an address and shows the link with a QR code", async () => {
    const requests = server(admin);
    renderAt("/admin", <App />);
    await userEvent.click(
      await screen.findByRole("button", { name: "Invite user" }),
    );
    await userEvent.type(
      screen.getByRole("textbox", { name: /Email address/ }),
      "new@example.com",
    );
    await userEvent.click(
      screen.getByRole("button", { name: "Create invitation" }),
    );

    const card = await screen.findByRole("region", {
      name: "Invitation for new@example.com",
    });
    expect(within(card).getByRole("textbox", { name: "Link" })).toHaveValue(
      "http://localhost/invitation#token=new",
    );
    expect(card).toHaveTextContent("the invitation was not sent");
    expect(
      requests.find(
        (request) =>
          request.method === "POST" &&
          request.path === "/app/api/admin/invitations",
      )?.body,
    ).toEqual({ email: "new@example.com" });
  });

  it("lists open invitations first, with a new link and cancelling", async () => {
    const requests = server(admin);
    renderAt("/admin", <App />);
    const list = await screen.findByRole("list", { name: "Users" });
    const rows = await within(list).findAllByRole("listitem");
    expect(rows[0]).toHaveTextContent("lea@example.com");
    expect(rows[0]).toHaveTextContent("Invited");

    await userEvent.click(
      within(list).getByRole("button", {
        name: "Cancel invitation: lea@example.com",
      }),
    );

    await screen.findByRole("list", { name: "Users" });
    expect(
      requests.some(
        (request) =>
          request.method === "DELETE" &&
          request.path === `/app/api/admin/invitations/${invitation.id}`,
      ),
    ).toBe(true);
  });
});

describe("invitations by email (ACC-05)", () => {
  it("says an invitation was sent, and shows a link only on request", async () => {
    const requests = fakeServer((request) => {
      if (
        request.path === "/app/api/admin/invitations" &&
        request.method === "POST"
      ) {
        return {
          body: {
            invitation: { ...invitation, email: "new@example.com" },
            link: null,
            sent: true,
            sendError: null,
          },
        };
      }
      if (request.path.endsWith("/renew")) {
        return {
          body: {
            invitation: { ...invitation, email: "new@example.com" },
            link: "http://localhost/invitation#token=shown",
            sent: false,
            sendError: null,
          },
        };
      }
      if (request.path === "/app/api/admin/invitations") {
        return { body: [] };
      }
      if (request.path === "/app/api/admin/users") {
        return { body: { users, page: 1, pageSize: 25, total: users.length } };
      }
      if (request.path === "/app/api/admin/settings") {
        return {
          body: { registrationOpen: false, emailConfigured: true, email: null },
        };
      }
      return { body: { account: admin } };
    });
    renderAt("/admin", <App />);
    await userEvent.click(
      await screen.findByRole("button", { name: "Invite user" }),
    );
    await userEvent.type(
      screen.getByRole("textbox", { name: /Email address/ }),
      "new@example.com",
    );
    await userEvent.click(
      screen.getByRole("button", { name: "Create invitation" }),
    );

    const card = await screen.findByRole("region", {
      name: "Invitation for new@example.com",
    });
    expect(card).toHaveTextContent("Invitation sent to new@example.com.");
    expect(within(card).queryByRole("textbox")).not.toBeInTheDocument();

    await userEvent.click(
      within(card).getByRole("button", { name: "Create new link instead" }),
    );
    expect(
      await within(card).findByRole("textbox", { name: "Link" }),
    ).toHaveValue("http://localhost/invitation#token=shown");
    // Email is set up; the link is shown because the admin asked for it.
    expect(card).toHaveTextContent(/Give this link to new@example\.com/);
    expect(card).not.toHaveTextContent(/not set up/);
    expect(requests.some((request) => request.query === "?send=false")).toBe(
      true,
    );
  });
});

describe("invitation page (ACC-02)", () => {
  it("shows the invited address and creates the account", async () => {
    let account: object | null = null;
    const requests = fakeServer((request) => {
      if (request.path === "/app/api/invitation/lookup") {
        return {
          body: {
            email: "lea@example.com",
            expiresAt: "2026-11-28T10:00:00Z",
            farm: null,
          },
        };
      }
      if (request.path === "/app/api/invitation/accept") {
        account = { ...testAccount, email: "lea@example.com" };
        return {
          body: { account, setupRequired: false },
        };
      }
      if (request.path === "/app/api/farms/farm-1/fields") {
        return { body: [] };
      }
      if (request.path === "/app/api/farms/farm-1/dashboard") {
        return { body: emptyDashboard };
      }
      return { body: { account } };
    });
    renderAt("/invitation#token=abc", <App />);

    expect(await screen.findByText("lea@example.com")).toBeInTheDocument();
    await userEvent.type(screen.getByLabelText(/Your name/), "Lea Frei");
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
      requests.find((request) => request.path === "/app/api/invitation/accept")
        ?.body,
    ).toEqual({
      token: "abc",
      name: "Lea Frei",
      password: "a long and uncommon password",
    });
    // The session was fetched before the lookup, for the antiforgery token.
    const order = requests.map((request) => request.path);
    expect(order.indexOf("/app/api/session")).toBeLessThan(
      order.indexOf("/app/api/invitation/lookup"),
    );
  });

  it("says when the link does not work", async () => {
    fakeServer((request) =>
      request.path === "/app/api/invitation/lookup"
        ? { status: 400, body: { code: "InvalidLink" } }
        : { body: { account: null } },
    );
    renderAt("/invitation#token=old", <App />);

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "This link has expired or was already used.",
    );
  });
});

describe("password reset page (ACC-05)", () => {
  it("sets the new password and opens the dashboard", async () => {
    let account: object | null = null;
    const requests = fakeServer((request) => {
      if (request.path === "/app/api/password-reset") {
        account = testAccount;
        return {
          body: { account, setupRequired: false },
        };
      }
      if (request.path === "/app/api/farms/farm-1/fields") {
        return { body: [] };
      }
      if (request.path === "/app/api/farms/farm-1/dashboard") {
        return { body: emptyDashboard };
      }
      return { body: { account } };
    });
    renderAt("/reset-password#user=u1&token=t1", <App />);

    await userEvent.type(
      await screen.findByLabelText(/New password/),
      "a new and uncommon password",
    );
    await userEvent.click(screen.getByRole("button", { name: "Set password" }));

    expect(
      await screen.findByRole("heading", {
        level: 1,
        name: "Connect your first tractor",
      }),
    ).toBeInTheDocument();
    expect(
      requests.find((request) => request.path === "/app/api/password-reset")
        ?.body,
    ).toEqual({
      userId: "u1",
      token: "t1",
      password: "a new and uncommon password",
    });
  });

  it("says when the link is incomplete", async () => {
    fakeServer(() => ({ body: { account: null } }));
    renderAt("/reset-password#user=u1", <App />);

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "This link is incomplete. Ask for a new one.",
    );
    expect(
      screen.getByRole("link", { name: "Go to the login page" }),
    ).toHaveAttribute("href", "/");
  });
});
