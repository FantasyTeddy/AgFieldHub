import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import type { FarmAtDeletion } from "../api/session.ts";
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
    expect(
      await within(form).findByText(
        "Your farm is deleted with it, with all fields, versions and devices.",
      ),
    ).toBeInTheDocument();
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
      requests.find(
        ({ path, method }) =>
          path === "/app/api/account/deletion" && method === "POST",
      )?.body,
    ).toEqual({
      currentPassword: "the password of the farmer",
      farms: [{ farmId: "farm-1", newOwner: null, delete: true }],
    });
  });

  describe("with several farms (FRM-05)", () => {
    const farms: FarmAtDeletion[] = [
      {
        id: "farm-1",
        name: "Miller Farm",
        outcome: "NeedsChoice",
        deletionDueAt: null,
        candidates: [
          { userId: "anna", name: "Anna Miller" },
          { userId: "jan", name: "Jan Novak" },
        ],
      },
      {
        id: "farm-2",
        name: "Home Farm",
        outcome: "Deleted",
        deletionDueAt: null,
        candidates: [],
      },
      {
        id: "farm-3",
        name: "Baker & Sons",
        outcome: "Stays",
        deletionDueAt: null,
        candidates: [],
      },
      {
        id: "farm-4",
        name: "Old Farm",
        outcome: "DeletionScheduled",
        deletionDueAt: dueAt,
        candidates: [],
      },
    ];

    /** Opens the settings and asks for the deletion. The first answers of the server can be refusals. */
    async function askedFor(refusals: string[] = []) {
      let account: typeof testAccount | null = testAccount;
      const farmsAtDeletion = [...farms];
      const requests = fakeServer(
        (request) => {
          if (request.path === "/app/api/account/deletion") {
            const code = refusals.shift();
            if (code !== undefined) {
              return {
                status: code === "WrongPassword" ? 400 : 409,
                body: { code },
              };
            }
            account = null;
            return { body: { dueAt } };
          }
          return { body: { account } };
        },
        { farmsAtDeletion },
      );
      renderAt("/settings", <App />);
      const form = await screen.findByRole("group", { name: "Delete account" });
      await userEvent.type(
        within(form).getByLabelText(/Current password/),
        "the password of the farmer",
      );
      await userEvent.click(
        await within(form).findByRole("button", { name: "Delete account…" }),
      );
      const dialog = await screen.findByRole("dialog", {
        name: "Delete your account?",
      });
      const sent = () =>
        requests
          .filter(
            ({ path, method }) =>
              path === "/app/api/account/deletion" && method === "POST",
          )
          .map(({ body }) => body);
      return { form, dialog, sent, farmsAtDeletion };
    }

    const confirm = (dialog: HTMLElement) =>
      userEvent.click(
        within(dialog).getByRole("button", { name: "Delete account" }),
      );

    it("lists what happens to each and asks for a choice", async () => {
      const { dialog, sent } = await askedFor();
      const rows = within(dialog)
        .getAllByRole("listitem")
        .map((row) => row.textContent);
      expect(rows[0]).toContain("You are the only owner who can log in.");
      expect(rows[1]).toContain("No other members.");
      expect(rows[2]).toContain("Stays with its other members.");
      expect(rows[3]).toContain("Will be deleted on Nov 29, 2026.");
      const choice = within(dialog).getByRole("combobox", {
        name: "What happens to Miller Farm",
      });

      await confirm(dialog);
      expect(choice).toBeInvalid();
      await waitFor(() => expect(choice).toHaveFocus());
      expect(dialog).toHaveTextContent("Choose what happens to the farm.");
      expect(sent()).toEqual([]);

      await userEvent.selectOptions(choice, "Anna Miller becomes an owner");
      expect(choice).toBeValid();
      expect(dialog).toHaveTextContent("The new owner has the role at once");
      await confirm(dialog);
      expect(
        await screen.findByRole("button", { name: "Log in" }),
      ).toBeInTheDocument();
      expect(sent()).toEqual([
        {
          currentPassword: "the password of the farmer",
          farms: [
            { farmId: "farm-1", newOwner: "anna", delete: false },
            { farmId: "farm-2", newOwner: null, delete: true },
          ],
        },
      ]);
    });

    it("deletes the farm too on request", async () => {
      const { dialog, sent } = await askedFor();
      await userEvent.selectOptions(
        within(dialog).getByRole("combobox"),
        "Delete the farm too",
      );
      expect(dialog).not.toHaveTextContent("The new owner has the role");
      await confirm(dialog);
      await screen.findByRole("button", { name: "Log in" });
      expect(sent()).toEqual([
        {
          currentPassword: "the password of the farmer",
          farms: [
            { farmId: "farm-1", newOwner: null, delete: true },
            { farmId: "farm-2", newOwner: null, delete: true },
          ],
        },
      ]);
    });

    it("can only delete a farm in which nobody else can log in", async () => {
      const { dialog, farmsAtDeletion } = await askedFor(["FarmsNeedChoice"]);
      farmsAtDeletion[0] = { ...farms[0], candidates: [] };
      await userEvent.selectOptions(
        within(dialog).getByRole("combobox"),
        "Anna Miller becomes an owner",
      );
      await confirm(dialog);
      expect(
        await within(dialog).findByText(/^No other member can log in/),
      ).toBeInTheDocument();
      expect(
        within(dialog)
          .getAllByRole("option")
          .map((option) => option.textContent),
      ).toEqual(["Choose…", "Delete the farm too"]);
    });

    it("says at the password that it is wrong", async () => {
      const { form, dialog } = await askedFor(["WrongPassword"]);
      await userEvent.selectOptions(
        within(dialog).getByRole("combobox"),
        "Delete the farm too",
      );
      await confirm(dialog);
      await waitFor(() => expect(dialog).not.toBeInTheDocument());
      expect(within(form).getByLabelText(/Current password/)).toBeInvalid();
    });

    it("shows the farms again when they have changed", async () => {
      const { dialog, sent, farmsAtDeletion } = await askedFor([
        "FarmsNeedChoice",
      ]);
      const choice = () => within(dialog).getByRole("combobox");
      await userEvent.selectOptions(choice(), "Anna Miller becomes an owner");
      // Anna leaves the farm meanwhile.
      farmsAtDeletion[0] = {
        ...farms[0],
        candidates: [farms[0].candidates[1]],
      };
      await confirm(dialog);
      expect(await within(dialog).findByRole("alert")).toHaveTextContent(
        "Your farms or their members have changed.",
      );
      expect(choice()).toHaveDisplayValue("Choose…");
      await confirm(dialog);
      expect(choice()).toBeInvalid();
      expect(sent()).toHaveLength(1);
      await userEvent.selectOptions(choice(), "Jan Novak becomes an owner");
      await confirm(dialog);
      await screen.findByRole("button", { name: "Log in" });
      expect(sent()).toHaveLength(2);
    });
  });

  it.each([
    [["Miller Farm"], "together with the farm “Miller Farm”. To keep them,"],
    [
      [null, "Home Farm"],
      "together with these farms: My farm, Home Farm. To keep them,",
    ],
  ])("names the farms that go with it at login (%j)", async (farms, text) => {
    fakeServer((request) =>
      request.path === "/app/api/session" && request.method === "POST"
        ? {
            status: 403,
            body: { code: "DeletionScheduled", detail: dueAt, farms },
          }
        : { body: { account: null } },
    );
    renderAt("/", <App />);
    await userEvent.type(
      await screen.findByLabelText(/Email address/),
      testAccount.email,
    );
    await userEvent.type(screen.getByLabelText(/Password/), "a long password");
    await userEvent.click(screen.getByRole("button", { name: "Log in" }));
    expect(await screen.findByRole("alert")).toHaveTextContent(text);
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
      "This account will be deleted on Nov 29, 2026. To keep it, cancel the deletion.",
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
