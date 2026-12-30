import { notifications } from "@mantine/notifications";
import { act, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useLocation } from "react-router";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { attentionQuery } from "../../api/attention.ts";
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

type Role = "Owner" | "Member";

const you = {
  userId: testAccount.id,
  name: testAccount.name,
  email: testAccount.email,
  isYou: true,
  account: "Active" as const,
};
const anna = {
  userId: "anna",
  name: "Anna Miller",
  email: "anna@example.com",
  isYou: false,
  account: "Active" as const,
};
// An account from version 0.9 that has no name yet.
const jan = {
  userId: "jan",
  name: null,
  email: "jan@example.com",
  isYou: false,
  account: "Active" as const,
};

const device = {
  id: "d1",
  name: "Fendt 724",
  createdAt: "2026-12-01T10:00:00Z",
  lastSeenAt: null,
  revokedAt: null,
  canDelete: true,
};
const trashed = {
  id: "f1",
  name: "North",
  boundary: null,
  area: 0,
  trashedAt: "2026-12-28T10:00:00Z",
  trashedByDeviceId: null,
  trashedByDeviceName: null,
  trashedBy: { name: "Anna Miller", isYou: false },
};

/** A server with a farm that keeps its members. */
function server(
  roles: { you: Role; anna?: Role; jan?: Role },
  {
    refuse,
    devices = [],
    others = [],
    fieldCount = 1,
    anna: annasAccount = "Active",
  }: {
    refuse?: { status: number; code: string };
    devices?: object[];
    others?: (typeof testFarm)[];
    fieldCount?: number;
    /** Whether Anna can log in. */
    anna?: "Active" | "Disabled" | "DeletionScheduled";
  } = {},
) {
  let account = testAccount;
  const farm = { ...testFarm, name: "Miller Farm", role: roles.you };
  const farms = [farm, ...others];
  let members = [
    ...(roles.anna
      ? [{ ...anna, role: roles.anna, account: annasAccount }]
      : []),
    { ...you, role: roles.you },
    ...(roles.jan ? [{ ...jan, role: roles.jan }] : []),
  ];
  const requests = fakeServer(
    ({ method, path, body }) => {
      if (path === "/app/api/session") {
        return { body: { account } };
      }
      const [, id, page] =
        /^\/app\/api\/farms\/([^/]+)\/(.*)$/.exec(path) ?? [];
      if (!farms.some((each) => each.id === id)) {
        return { status: 404 };
      }
      const [, userId] = /^members\/([^/]+)/.exec(page) ?? [];
      if (userId && refuse) {
        return { status: refuse.status, body: { code: refuse.code } };
      }
      if (userId && method === "DELETE") {
        members = members.filter((member) => member.userId !== userId);
        if (userId === you.userId) {
          farms.splice(farms.indexOf(farm), 1);
        }
        return { status: 204 };
      }
      if (userId) {
        const role: Role = Object(body).role === "Owner" ? "Owner" : "Member";
        members = members.map((member) =>
          member.userId === userId ? { ...member, role } : member,
        );
        if (userId === you.userId) {
          farm.role = role;
        }
        return { status: 204 };
      }
      switch (page) {
        case "members":
          return { body: members };
        case "invitations":
          return {
            body: { invitations: [], byEmail: false, newAccounts: true },
          };
        case "dashboard":
          return { body: { ...emptyDashboard, fieldCount } };
        case "fields":
          return { body: [] };
        case "devices":
          return { body: devices };
        case "trash":
          return { body: [trashed] };
        case "devices/d1/activity":
          return { body: [] };
        default:
          return { status: 404 };
      }
    },
    { farms },
  );
  return {
    requests,
    farms,
    farm,
    /** Anna leaves, so that the server refuses that the last owner leaves too. */
    leaveFirst: () => {
      members = members.filter(({ userId }) => userId !== "anna");
      refuse = { status: 409, code: "LastOwner" };
    },
    /** Someone else logs in, in another tab. */
    logInAsOther: () => {
      account = { ...testAccount, id: "someone-else" };
      farms.shift();
    },
  };
}

function open(path: string) {
  function Address() {
    return <output data-testid="address">{useLocation().pathname}</output>;
  }
  return renderAt(
    path,
    <>
      <App />
      <Address />
    </>,
  );
}

const window = () => screen.findByRole("dialog", { name: "Miller Farm" });
const rowOf = async (name: string) =>
  within(
    within(await screen.findByRole("list", { name: "Members" }))
      .getByText(name)
      .closest("li")!,
  );
const address = (path: string) =>
  waitFor(() =>
    expect(screen.getByTestId("address")).toHaveTextContent(
      new RegExp(`^${path}$`),
    ),
  );
const changes = (requests: { method: string; path: string; body: unknown }[]) =>
  requests
    .filter(({ method }) => method !== "GET")
    .map(({ method, path, body }) => [
      method,
      path.replace("/app/api/farms/farm-1/", ""),
      body,
    ]);

describe("members of a farm (FRM-02)", () => {
  it("shows an owner everyone with the role, and the email address of someone without a name", async () => {
    server({ you: "Owner", anna: "Owner", jan: "Member" });
    open("/farms/farm-1/manage");
    await window();

    const own = await rowOf("Alex Farmer");
    expect(own.getByText("(you)")).toBeInTheDocument();
    expect(
      own.getByRole("combobox", { name: "Role of Alex Farmer" }),
    ).toHaveValue("Owner");
    expect(own.queryByRole("button")).not.toBeInTheDocument();
    expect(
      (await rowOf("Anna Miller")).getByText("anna@example.com"),
    ).toBeInTheDocument();
    expect(
      (await rowOf("jan@example.com")).getByRole("combobox", {
        name: "Role of jan@example.com",
      }),
    ).toHaveValue("Member");
  });

  it("asks before it changes a role, and keeps the role when cancelled", async () => {
    const { requests } = server({ you: "Owner", jan: "Member", anna: "Owner" });
    open("/farms/farm-1/manage");
    const select = await screen.findByRole("combobox", {
      name: "Role of jan@example.com",
    });

    await userEvent.selectOptions(select, "Owner");
    let dialog = await screen.findByRole("dialog", {
      name: "Make jan@example.com an owner?",
    });
    expect(dialog).toHaveTextContent(
      "Owners can also remove other owners, including you.",
    );
    expect(select).toHaveValue("Member");
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Cancel" }),
    );
    await waitFor(() => expect(dialog).not.toBeInTheDocument());
    expect(select).toHaveValue("Member");
    expect(changes(requests)).toEqual([]);

    await userEvent.selectOptions(select, "Owner");
    dialog = await screen.findByRole("dialog", {
      name: "Make jan@example.com an owner?",
    });
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Make owner" }),
    );
    await waitFor(() => expect(select).toHaveValue("Owner"));
    // While it closes, the dialog does not turn to the opposite question.
    expect(screen.queryByText(/a member\?$/)).not.toBeInTheDocument();
    expect(changes(requests)).toEqual([
      ["PUT", "members/jan/role", { role: "Owner" }],
    ]);
  });

  it("removes a member after asking, and leaves the focus in the window", async () => {
    const { requests } = server({ you: "Owner", anna: "Member" });
    open("/farms/farm-1/manage");
    await userEvent.click(
      (await rowOf("Anna Miller")).getByRole("button", { name: "Remove" }),
    );
    const dialog = await screen.findByRole("dialog", {
      name: "Remove Anna Miller?",
    });
    expect(dialog).toHaveTextContent(
      "A device that Anna Miller uses still synchronizes until you revoke its key",
    );
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Remove from farm" }),
    );

    await waitFor(() =>
      expect(screen.queryByText("Anna Miller")).not.toBeInTheDocument(),
    );
    expect(changes(requests)).toEqual([["DELETE", "members/anna", undefined]]);
    await waitFor(() =>
      expect(screen.getByRole("heading", { name: "Members" })).toHaveFocus(),
    );
  });

  it("does not let the only owner leave or give up the role", async () => {
    server({ you: "Owner", anna: "Member" });
    open("/farms/farm-1/manage");
    const own = await rowOf("Alex Farmer");
    expect(own.queryByRole("combobox")).not.toBeInTheDocument();
    expect(own.getByText("Owner")).toBeInTheDocument();
    expect(screen.getByText(/^You are the only owner/)).toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: "Leave farm" }),
    ).not.toBeInTheDocument();
  });

  it("says nothing about an only owner to someone who is alone", async () => {
    server({ you: "Owner" });
    open("/farms/farm-1/manage");
    await rowOf("Alex Farmer");
    expect(
      screen.queryByText(/^You are the only owner/),
    ).not.toBeInTheDocument();
  });

  it("shows what only owners can do no longer after giving up the role", async () => {
    server({ you: "Owner", anna: "Owner" });
    open("/farms/farm-1/manage");
    await userEvent.selectOptions(
      await screen.findByRole("combobox", { name: "Role of Alex Farmer" }),
      "Member",
    );
    await userEvent.click(
      await screen.findByRole("button", { name: "Give up owner role" }),
    );
    await waitFor(() =>
      expect(screen.queryByRole("combobox")).not.toBeInTheDocument(),
    );
    expect(
      screen.queryByRole("textbox", { name: "Name of the farm" }),
    ).not.toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: "Leave farm" }),
    ).toBeInTheDocument();
    await waitFor(() =>
      expect(screen.getByRole("heading", { name: "Members" })).toHaveFocus(),
    );
  });

  it("explains why the last owner cannot leave when the other one left just before", async () => {
    const { leaveFirst } = server({ you: "Owner", anna: "Owner" });
    open("/farms/farm-1/manage");
    await userEvent.click(
      await screen.findByRole("button", { name: "Leave farm" }),
    );
    leaveFirst();
    const dialog = await screen.findByRole("dialog", {
      name: "Leave Miller Farm?",
    });
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Leave farm" }),
    );
    expect(await screen.findByRole("alert")).toHaveTextContent(
      "A farm needs at least one owner who can log in.",
    );
    expect(screen.queryByText("Anna Miller")).not.toBeInTheDocument();
  });

  it.each([
    ["Disabled" as const, "Disabled"],
    ["DeletionScheduled" as const, "Account will be deleted"],
  ])(
    "does not count another owner whose account is locked (%s)",
    async (account, badge) => {
      server({ you: "Owner", anna: "Owner", jan: "Member" }, { anna: account });
      renderAt("/farms/farm-1/manage", <App />);
      const row = (await screen.findByText("Anna Miller")).closest("li")!;
      expect(row).toHaveTextContent(badge);
      expect(
        screen.getByText(/^The other owner cannot log in at the moment\./),
      ).toBeInTheDocument();
      expect(
        screen.queryByRole("button", { name: "Leave farm" }),
      ).not.toBeInTheDocument();
      expect(
        screen.queryByRole("combobox", { name: `Role of ${you.name}` }),
      ).not.toBeInTheDocument();
    },
  );

  it("explains a refusal and shows the members as they are now", async () => {
    const { requests } = server(
      { you: "Owner", anna: "Owner" },
      { refuse: { status: 409, code: "LastOwner" } },
    );
    open("/farms/farm-1/manage");
    await userEvent.selectOptions(
      await screen.findByRole("combobox", { name: "Role of Anna Miller" }),
      "Member",
    );
    requests.length = 0;
    await userEvent.click(
      await screen.findByRole("button", { name: "Make member" }),
    );
    expect(await screen.findByRole("alert")).toHaveTextContent(
      "A farm needs at least one owner who can log in.",
    );
    expect(
      requests.some(({ path }) => path === "/app/api/farms/farm-1/members"),
    ).toBe(true);
  });
});

describe("leaving a farm (FRM-04)", () => {
  const baker = { id: "farm-2", name: "Baker & Sons", role: "Owner" as const };

  it("leads to another farm, says so once, and closes the window", async () => {
    const { requests } = server(
      { you: "Member", anna: "Owner" },
      { others: [baker] },
    );
    open("/farms/farm-1/manage");
    await userEvent.click(
      await screen.findByRole("button", { name: "Leave farm" }),
    );
    const dialog = await screen.findByRole("dialog", {
      name: "Leave Miller Farm?",
    });
    const asked = requests.filter(
      ({ path }) => path === "/app/api/attention",
    ).length;
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Leave farm" }),
    );

    await address("/farms/farm-2");
    // The bell no longer counts the farm.
    await waitFor(() =>
      expect(
        requests.filter(({ path }) => path === "/app/api/attention").length,
      ).toBeGreaterThan(asked),
    );
    expect(
      await screen.findAllByText("You are no longer a member of Miller Farm."),
    ).toHaveLength(1);
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
  });

  it("leads someone without another farm to creating one", async () => {
    server({ you: "Member", anna: "Owner" });
    open("/farms/farm-1/manage");
    await userEvent.click(
      await screen.findByRole("button", { name: "Leave farm" }),
    );
    const dialog = await screen.findByRole("dialog", {
      name: "Leave Miller Farm?",
    });
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Leave farm" }),
    );
    expect(
      await screen.findByRole("heading", { name: "No farm yet" }),
    ).toBeInTheDocument();
  });

  it("notices that an owner removed the user while a page is open", async () => {
    const { farms } = server(
      { you: "Member", anna: "Owner" },
      { others: [baker] },
    );
    open("/farms/farm-1/fields");
    await screen.findByRole("heading", { level: 1 });
    farms.shift();
    // The next page finds nothing at the address of the farm.
    await userEvent.click(screen.getByRole("link", { name: "Devices" }));

    await address("/farms/farm-2");
    expect(
      await screen.findByText("You are no longer a member of Miller Farm."),
    ).toBeInTheDocument();
  });

  it("does not tell the next person about the farms of the one before", async () => {
    const { logInAsOther } = server(
      { you: "Member", anna: "Owner" },
      { others: [baker] },
    );
    const { queryClient } = open("/farms/farm-1/fields");
    await screen.findByRole("heading", { level: 1 });
    logInAsOther();
    await act(() =>
      queryClient.invalidateQueries({ queryKey: attentionQuery.queryKey }),
    );
    await address("/farms/farm-2");
    await waitFor(() =>
      expect(queryClient.getQueryData(["session"])).toMatchObject({
        account: { id: "someone-else" },
      }),
    );
    expect(screen.queryByText(/^You are no longer/)).not.toBeInTheDocument();
  });
});

describe("what members see (FRM-06)", () => {
  it("opens the window of the farm with the members, and without what only owners can do", async () => {
    server({ you: "Member", anna: "Owner" });
    open("/");
    await userEvent.click(
      await screen.findByRole("button", { name: /^Account/ }),
    );
    await userEvent.click(
      await screen.findByRole("menuitem", { name: "Members" }),
    );
    const dialog = within(await window());
    expect(await dialog.findByText("Anna Miller")).toBeInTheDocument();
    expect(dialog.queryByRole("combobox")).not.toBeInTheDocument();
    expect(dialog.queryByRole("textbox")).not.toBeInTheDocument();
    expect(
      dialog.queryByRole("button", { name: "Remove" }),
    ).not.toBeInTheDocument();
    expect(
      dialog.getByRole("button", { name: "Leave farm" }),
    ).toBeInTheDocument();
  });

  it.each([
    ["Owner", true],
    ["Member", false],
  ] as const)(
    "shows the trash with who deleted a field; deleting it for good is for owners (%s)",
    async (role, canRemove) => {
      server({ you: role });
      open("/farms/farm-1/fields/trash");
      expect(
        await screen.findByText(/^Deleted on .* by Anna Miller$/),
      ).toBeInTheDocument();
      expect(
        screen.getByRole("button", { name: "Restore" }),
      ).toBeInTheDocument();
      expect(
        screen.queryAllByRole("button", {
          name: /^(Delete permanently|Empty trash)$/,
        }),
      ).toHaveLength(canRemove ? 2 : 0);
      expect(
        screen.queryAllByText(/Only owners of the farm can delete them/),
      ).toHaveLength(canRemove ? 0 : 1);
    },
  );

  it("shows devices without managing them", async () => {
    server({ you: "Member" }, { devices: [device] });
    const first = open("/farms/farm-1/devices");
    expect(
      await screen.findByText(
        "The owners of the farm add devices and manage their keys.",
      ),
    ).toBeInTheDocument();
    expect(
      screen.queryByRole("link", { name: "Add device" }),
    ).not.toBeInTheDocument();
    first.unmount();

    const second = open("/farms/farm-1/devices/d1");
    expect(
      await screen.findByRole("heading", { name: "Last changes" }),
    ).toBeInTheDocument();
    for (const name of [/key$/i, "Delete device", "Save"]) {
      expect(screen.queryByRole("button", { name })).not.toBeInTheDocument();
    }
    second.unmount();

    open("/farms/farm-1/devices/new");
    expect(
      await screen.findByRole("heading", { name: "Devices of the farm" }),
    ).toBeInTheDocument();
    expect(screen.queryByRole("textbox")).not.toBeInTheDocument();
  });

  it("says in a farm without fields why there is nothing yet", async () => {
    server({ you: "Member" }, { fieldCount: 0 });
    open("/farms/farm-1");
    expect(
      await screen.findByRole("heading", { name: "No fields yet" }),
    ).toBeInTheDocument();
    expect(
      screen.queryByRole("link", { name: "Add device" }),
    ).not.toBeInTheDocument();
  });

  it("learns from the bell that an owner changed the role", async () => {
    const { farm } = server({ you: "Member" }, { devices: [device] });
    const { queryClient } = open("/farms/farm-1/devices/d1");
    await screen.findByRole("heading", { name: "Last changes" });
    farm.role = "Owner";
    await act(() =>
      queryClient.invalidateQueries({ queryKey: attentionQuery.queryKey }),
    );
    expect(
      await screen.findByRole("button", { name: "Delete device" }),
    ).toBeInTheDocument();
  });
});
