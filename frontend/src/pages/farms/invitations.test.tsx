import { notifications } from "@mantine/notifications";
import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { FarmInvitation } from "../../api/farmInvitations.ts";
import { App } from "../../App.tsx";
import {
  emptyDashboard,
  fakeServer,
  renderAt,
  testAccount,
  testFarm,
} from "../../test/render.tsx";

vi.mock("../../components/FieldMap.tsx", () => ({ FieldMap: () => null }));

// They are kept outside of the page, so they would stay for the next test.
beforeEach(() => notifications.clean());

const jan: FarmInvitation = {
  id: "i1",
  email: "jan@example.com",
  role: "Member",
  expiresAt: "2027-01-06T14:20:00Z",
  linkWorks: true,
};
const link = "http://localhost/invitation#token=abc";

/** A server with a farm that keeps its invitations. */
function server({
  role = "Owner",
  name = "Miller Farm",
  byEmail = false,
  newAccounts = true,
  invitations = [],
  delivery = byEmail ? "Sent" : "Link",
  slowMembers = false,
  slowInvite = false,
  refuse,
}: {
  role?: "Owner" | "Member";
  name?: string | null;
  byEmail?: boolean;
  newAccounts?: boolean;
  invitations?: FarmInvitation[];
  delivery?: "Sent" | "Link" | "Failed" | "TooManyMails";
  /** The members answer later once something was changed, so that the invitations are loaded again first. */
  slowMembers?: boolean;
  slowInvite?: boolean;
  refuse?: { status: number; code: string };
} = {}) {
  const farm = { ...testFarm, name, role };
  let open = invitations;
  let changed = false;
  const later = () => new Promise((resolve) => setTimeout(resolve, 100));
  const made = (invitation: FarmInvitation, how = delivery) => ({
    body: { invitation, link: how === "Sent" ? null : link, delivery: how },
  });
  return fakeServer(
    async ({ method, path, body, query }) => {
      const page = path.replace("/app/api/farms/farm-1/", "");
      if (path === "/app/api/session") {
        return { body: { account: testAccount } };
      }
      if (page === "members") {
        if (slowMembers && changed) {
          await later();
        }
        return {
          body: [
            {
              ...testAccount,
              userId: "u",
              role,
              isYou: true,
              account: "Active",
            },
          ],
        };
      }
      if (page === "dashboard") {
        return { body: { ...emptyDashboard, fieldCount: 1 } };
      }
      if (page === "invitations" && method === "GET") {
        return { body: { invitations: open, byEmail, newAccounts } };
      }
      if (!page.startsWith("invitations")) {
        return undefined;
      }
      if (refuse) {
        return { status: refuse.status, body: { code: refuse.code } };
      }
      changed = true;
      if (method === "DELETE") {
        open = [];
        return { status: 204 };
      }
      if (page.endsWith("/renew")) {
        return made(open[0], query === "?send=false" ? "Link" : delivery);
      }
      if (slowInvite) {
        await later();
      }
      const { farmName, ...entered } = Object(body);
      farm.name ??= farmName;
      open = [{ ...jan, ...entered }];
      return made(open[0]);
    },
    { farms: [farm] },
  );
}

async function openForm() {
  await userEvent.click(
    await screen.findByRole("button", { name: "Invite someone" }),
  );
  return screen.getByRole("form", { name: "Invite someone" });
}

describe("inviting to a farm (FRM-03)", () => {
  it("shows the link and lists the invitation at the top", async () => {
    const requests = server();
    renderAt("/farms/farm-1/manage", <App />);
    const form = await openForm();
    const email = within(form).getByLabelText(/^Email address/);
    expect(email).toHaveFocus();
    expect(within(form).getByLabelText("Role")).toHaveValue("Member");
    expect(within(form).queryByLabelText(/Name of the farm/)).toBeNull();
    expect(form).toHaveTextContent("joins with an account or creates one");

    await userEvent.type(email, "jan@example.com");
    await userEvent.selectOptions(within(form).getByLabelText("Role"), "Owner");
    await userEvent.click(within(form).getByRole("button", { name: "Invite" }));

    const card = await screen.findByRole("region", {
      name: "Invitation for jan@example.com",
    });
    expect(form).not.toBeInTheDocument();
    expect(within(card).getByRole("heading")).toHaveFocus();
    expect(within(card).getByRole("textbox")).toHaveValue(link);
    expect(card).toHaveTextContent("Email is not set up on this server");
    expect(requests.find(({ method }) => method === "POST")?.body).toEqual({
      email: "jan@example.com",
      role: "Owner",
      farmName: null,
    });
    const [first] = within(
      screen.getByRole("list", { name: "Members" }),
    ).getAllByRole("listitem");
    expect(first).toHaveTextContent(
      /jan@example\.com Invited.*Owner, link valid until/,
    );
    expect(
      within(first).queryByRole("button", { name: /Send again/ }),
    ).toBeNull();
  });

  it("asks for a name while the farm has none", async () => {
    const requests = server({ name: null });
    renderAt("/farms/farm-1/manage", <App />);
    const form = await openForm();
    const name = within(form).getByLabelText(/^Name of the farm/);
    expect(name).toHaveFocus();
    expect(name).toHaveAccessibleDescription("The invitation names the farm.");
    await userEvent.type(name, "Hill Farm");
    await userEvent.type(
      within(form).getByLabelText(/^Email address/),
      "jan@example.com",
    );
    await userEvent.click(within(form).getByRole("button", { name: "Invite" }));

    // The window, and the form that renames the farm, know the name.
    expect(
      await screen.findByRole("dialog", { name: "Hill Farm" }),
    ).toBeInTheDocument();
    expect(screen.getByLabelText(/^Name of the farm/)).toHaveValue("Hill Farm");
    expect(requests.find(({ method }) => method === "POST")?.body).toEqual({
      email: "jan@example.com",
      role: "Member",
      farmName: "Hill Farm",
    });
  });

  it.each([
    ["InvalidName", 400, /^Name of the farm/, "Enter a name."],
    ["InvalidEmail", 400, /^Email address/, "Enter a valid email address."],
    ["AlreadyMember", 409, /^Email address/, "This person is already a member"],
  ] as const)("says %s at the input", async (code, status, label, text) => {
    server({ name: null, refuse: { status, code } });
    renderAt("/farms/farm-1/manage", <App />);
    const form = await openForm();
    await userEvent.click(within(form).getByRole("button", { name: "Invite" }));
    await waitFor(() =>
      expect(within(form).getByLabelText(label)).toBeInvalid(),
    );
    expect(form).toHaveTextContent(text);
    // Not above the form too.
    expect(within(form).getAllByRole("alert")).toHaveLength(1);
  });

  it("says that too many invitations are open, and closes the form", async () => {
    server({ refuse: { status: 409, code: "TooManyInvitations" } });
    renderAt("/farms/farm-1/manage", <App />);
    const form = await openForm();
    await userEvent.click(within(form).getByRole("button", { name: "Invite" }));
    expect(await within(form).findByRole("alert")).toHaveTextContent(
      "This farm has 20 open invitations.",
    );
    const cancel = screen.getByRole("button", { name: "Cancel" });
    await userEvent.click(cancel);
    expect(form).not.toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: "Invite someone" }),
    ).toHaveFocus();
  });

  it("says when only people with an account can join", async () => {
    server({ newAccounts: false });
    renderAt("/farms/farm-1/manage", <App />);
    expect(await openForm()).toHaveTextContent(
      "The person needs an account on this server.",
    );
  });

  it("sends invitations by email, again too, and shows a new link on request", async () => {
    const requests = server({ byEmail: true, invitations: [jan] });
    renderAt("/farms/farm-1/manage", <App />);
    await userEvent.click(
      await screen.findByRole("button", {
        name: "Send again: jan@example.com",
      }),
    );
    const card = await screen.findByRole("region", {
      name: "Invitation for jan@example.com",
    });
    expect(card).toHaveTextContent("Invitation sent to jan@example.com.");
    await userEvent.click(
      within(card).getByRole("button", { name: "Create new link instead" }),
    );
    expect(await within(card).findByRole("textbox")).toHaveValue(link);
    expect(card).toHaveTextContent(
      "Links created or sent earlier no longer work.",
    );
    expect(
      requests.filter(({ method }) => method === "POST").map((r) => r.query),
    ).toEqual(["?send=true", "?send=false"]);
  });

  it.each([
    ["Failed", "The email could not be sent."],
    ["TooManyMails", "Too many invitations were sent within a day"],
  ] as const)("shows the link after %s", async (delivery, text) => {
    server({ byEmail: true, delivery, invitations: [jan] });
    renderAt("/farms/farm-1/manage", <App />);
    await userEvent.click(
      await screen.findByRole("button", {
        name: "Send again: jan@example.com",
      }),
    );
    const card = await screen.findByRole("region", {
      name: "Invitation for jan@example.com",
    });
    expect(card).toHaveTextContent(text);
    expect(within(card).getByRole("textbox")).toHaveValue(link);
  });

  it("shows the link even when the form was closed meanwhile", async () => {
    server({ slowInvite: true });
    renderAt("/farms/farm-1/manage", <App />);
    const form = await openForm();
    await userEvent.type(
      within(form).getByLabelText(/^Email address/),
      "jan@example.com",
    );
    await userEvent.click(within(form).getByRole("button", { name: "Invite" }));
    await userEvent.click(screen.getByRole("button", { name: "Cancel" }));
    expect(form).not.toBeInTheDocument();
    expect(
      await screen.findByRole("region", {
        name: "Invitation for jan@example.com",
      }),
    ).toBeInTheDocument();
  });

  it.each([false, true])(
    "cancels an invitation together with its link, and keeps the focus (slow members: %s)",
    async (slowMembers) => {
      server({ invitations: [jan], slowMembers });
      renderAt("/farms/farm-1/manage", <App />);
      await userEvent.click(
        await screen.findByRole("button", {
          name: "New link: jan@example.com",
        }),
      );
      await screen.findByRole("region", {
        name: "Invitation for jan@example.com",
      });
      await userEvent.click(
        screen.getByRole("button", {
          name: "Cancel invitation: jan@example.com",
        }),
      );
      await waitFor(() =>
        expect(screen.queryByText("jan@example.com")).toBeNull(),
      );
      expect(
        screen.queryByRole("region", {
          name: "Invitation for jan@example.com",
        }),
      ).toBeNull();
      await waitFor(() =>
        expect(screen.getByRole("heading", { name: "Members" })).toHaveFocus(),
      );
    },
  );

  it("says that a link does not work any more", async () => {
    server({ invitations: [{ ...jan, linkWorks: false }] });
    renderAt("/farms/farm-1/manage", <App />);
    expect(
      await screen.findByText("Member, link no longer valid"),
    ).toBeInTheDocument();
  });

  it("is not there for members", async () => {
    const requests = server({ role: "Member", invitations: [jan] });
    renderAt("/farms/farm-1/manage", <App />);
    await screen.findByText(testAccount.email);
    expect(screen.queryByRole("button", { name: "Invite someone" })).toBeNull();
    expect(screen.queryByText("jan@example.com")).toBeNull();
    expect(requests.some(({ path }) => path.endsWith("invitations"))).toBe(
      false,
    );
  });
});
