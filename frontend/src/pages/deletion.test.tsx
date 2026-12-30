import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { App } from "../App.tsx";
import {
  emptyDashboard,
  fakeServer,
  renderAt,
  testAccount,
} from "../test/render.tsx";

const dueAt = "2026-11-29T10:00:00+00:00";

describe("deleting an account (ACC-09)", () => {
  it("is asked for in the settings with the password, and the login page then says when it happens", async () => {
    let account: typeof testAccount | null = testAccount;
    const requests = fakeServer((request) => {
      if (request.path === "/app/api/account/deletion") {
        account = null;
        return { body: { dueAt } };
      }
      return { body: { account } };
    });
    renderAt("/settings", <App />);

    const form = await screen.findByRole("group", { name: "Delete account" });
    await userEvent.type(
      within(form).getByLabelText(/Current password/),
      "the password of the farmer",
    );
    await userEvent.click(
      within(form).getByRole("button", { name: "Delete account" }),
    );

    expect(
      await screen.findByRole("button", { name: "Log in" }),
    ).toBeInTheDocument();
    expect(
      await screen.findByText(
        "Your account will be deleted on Nov 29, 2026. Until then you can cancel the deletion by logging in.",
      ),
    ).toBeInTheDocument();
    expect(
      requests.find((request) => request.path === "/app/api/account/deletion")
        ?.body,
    ).toEqual({ currentPassword: "the password of the farmer" });
  });

  it("shows the date at login and cancels the deletion on request", async () => {
    let account: typeof testAccount | null = null;
    const requests = fakeServer((request) => {
      if (request.path === "/app/api/session" && request.method === "POST") {
        const body = request.body;
        if (
          typeof body === "object" &&
          body !== null &&
          "cancelDeletion" in body &&
          body.cancelDeletion === true
        ) {
          account = testAccount;
          return { body: { account } };
        }
        return {
          status: 403,
          body: { code: "DeletionScheduled", detail: dueAt },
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
    renderAt("/", <App />);

    await userEvent.type(
      await screen.findByLabelText(/Email address/),
      testAccount.email,
    );
    await userEvent.type(screen.getByLabelText(/Password/), "a long password");
    await userEvent.click(screen.getByRole("button", { name: "Log in" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "This account will be deleted on Nov 29, 2026, with all its fields, versions and devices. To keep it, cancel the deletion.",
    );
    await userEvent.click(
      screen.getByRole("button", { name: "Cancel the deletion and log in" }),
    );

    expect(
      await screen.findByRole("heading", {
        level: 1,
        name: "Connect your first tractor",
      }),
    ).toBeInTheDocument();
    expect(
      requests.filter(
        (request) =>
          request.path === "/app/api/session" && request.method === "POST",
      )[1]?.body,
    ).toEqual({
      email: testAccount.email,
      password: "a long password",
      cancelDeletion: true,
    });
  });

  it("is asked for and cancelled by an admin in the user list", async () => {
    const users = [
      {
        id: "0195a1b2-0000-7000-8000-000000000002",
        email: "beat@example.com",
        isAdmin: false,
        disabledAt: null,
        createdAt: "2026-04-02T10:00:00Z",
        devices: 2,
        fields: 14,
        isYou: false,
        confirmationPending: false,
        deletionDueAt: null,
      },
      {
        id: "0195a1b2-0000-7000-8000-000000000003",
        email: "carla@example.com",
        isAdmin: false,
        disabledAt: null,
        createdAt: "2026-04-03T10:00:00Z",
        devices: 0,
        fields: 1,
        isYou: false,
        confirmationPending: false,
        deletionDueAt: dueAt,
      },
    ];
    const requests = fakeServer((request) => {
      if (request.path === "/app/api/admin/users") {
        return { body: { users, page: 1, pageSize: 25, total: users.length } };
      }
      const one = users.find(
        ({ id }) => request.path === `/app/api/admin/users/${id}`,
      );
      if (one) {
        return { body: one };
      }
      if (request.path === "/app/api/admin/invitations") {
        return { body: [] };
      }
      if (request.path.endsWith("/deletion")) {
        return request.method === "POST"
          ? { body: { dueAt } }
          : { status: 204 };
      }
      if (request.path === "/app/api/admin/backups") {
        return { body: { problem: "None" } };
      }
      return { body: { account: { ...testAccount, isAdmin: true } } };
    });
    renderAt("/admin", <App />);

    const list = await screen.findByRole("list", { name: "Users" });
    const rows = await within(list).findAllByRole("listitem");
    const carla = rows.find((row) => row.textContent?.includes("carla@"))!;
    expect(carla).toHaveTextContent("Deleted on Nov 29, 2026");

    await userEvent.click(within(carla).getByRole("link"));
    await userEvent.click(
      await screen.findByRole("button", { name: "Cancel deletion" }),
    );
    expect(
      requests.find(
        (request) =>
          request.method === "DELETE" &&
          request.path === `/app/api/admin/users/${users[1].id}/deletion`,
      ),
    ).toBeDefined();

    await userEvent.click(screen.getByRole("link", { name: "All users" }));
    await userEvent.click(
      await screen.findByRole("link", { name: "Manage: beat@example.com" }),
    );
    await userEvent.click(
      await screen.findByRole("button", { name: "Delete account" }),
    );
    const dialog = await screen.findByRole("dialog", {
      name: "Delete beat@example.com?",
    });
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Delete account" }),
    );
    await waitFor(() => expect(dialog).not.toBeInTheDocument());
    expect(
      requests.find(
        (request) =>
          request.method === "POST" &&
          request.path === `/app/api/admin/users/${users[0].id}/deletion`,
      ),
    ).toBeDefined();
  });
});
