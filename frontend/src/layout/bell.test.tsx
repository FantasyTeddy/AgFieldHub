import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { App } from "../App.tsx";
import { fakeServer, renderAt, testAccount } from "../test/render.tsx";

const north = "0195a1b2-0000-7000-8000-00000000000a";
const south = "0195a1b2-0000-7000-8000-00000000000b";
const meadow = "0195a1b2-0000-7000-8000-00000000000c";

const attention = {
  conflicts: [
    { conflictId: "c1", fieldId: north, fieldName: "North", createdAt: "" },
    { conflictId: "c2", fieldId: south, fieldName: "South", createdAt: "" },
    { conflictId: "c3", fieldId: south, fieldName: "South", createdAt: "" },
  ],
  openEntries: [
    { fieldId: meadow, fieldName: "Meadow", notices: 0, attentionEntries: 2 },
  ],
  possibleDuplicates: [
    {
      fieldId: north,
      name: "North",
      otherFieldId: meadow,
      otherName: "Meadow",
    },
  ],
};

const failedBackups = {
  lastBackupAt: "2026-11-19T02:00:00Z",
  kept: 9,
  totalBytes: 1000,
  folder: "/var/lib/agfieldhub/backups",
  running: false,
  failedAt: "2026-11-22T02:00:00Z",
  failureReason: "No space left on device.",
  failuresInARow: 2,
  problem: "Failed",
  oldAfterDays: 2,
};

async function openBell(name: RegExp | string) {
  await userEvent.click(await screen.findByRole("button", { name }));
  return screen.findByRole("dialog", { name: "Needs your attention" });
}

describe("the attention bell (UI-03)", () => {
  it("lists what needs attention in groups, each leading to where it is done", async () => {
    fakeServer(() => ({ body: { account: testAccount } }), { attention });
    renderAt("/settings", <App />);

    // Two fields in conflict, one to review, one pair of possible duplicates.
    const list = await openBell("Needs your attention: 4 things");

    const conflicts = within(list).getByRole("region", { name: "Conflicts" });
    expect(
      within(conflicts).getByRole("link", { name: /North.*Choose/ }),
    ).toHaveAttribute("href", `/fields/${north}/conflicts/c1`);
    expect(
      within(conflicts).getByRole("link", { name: /South.*2 open conflicts/ }),
    ).toHaveAttribute("href", `/fields/${south}`);
    expect(
      within(list).getByRole("link", { name: /Meadow.*2 uploads not applied/ }),
    ).toHaveAttribute("href", `/fields/${meadow}`);
    expect(
      within(list).getByRole("link", { name: /North and Meadow.*Check/ }),
    ).toHaveAttribute("href", `/fields/${north}`);
    expect(
      within(list).getByRole("link", { name: "Show all" }),
    ).toHaveAttribute("href", "/");
    expect(
      within(list).queryByRole("region", { name: "Server" }),
    ).not.toBeInTheDocument();
  });

  it("shows admins a problem of the backups, leading to the Backups tab", async () => {
    fakeServer(
      (request) => {
        if (request.path === "/app/api/admin/backups") {
          return { body: failedBackups };
        }
        if (request.path === "/app/api/admin/users") {
          return { body: { users: [], page: 1, pageSize: 25, total: 0 } };
        }
        if (request.path === "/app/api/admin/invitations") {
          return { body: [] };
        }
        return { body: { account: { ...testAccount, isAdmin: true } } };
      },
      { attention: { backups: failedBackups } },
    );
    renderAt("/settings", <App />);

    const list = await openBell("Needs your attention: 1 thing");
    const server = within(list).getByRole("region", { name: "Server" });
    const link = within(server).getByRole("link", {
      name: /The last 2 backups failed.*Backups/,
    });
    expect(link).toHaveAttribute("href", "/admin?tab=backups");

    await userEvent.click(link);

    expect(
      await screen.findByRole("tab", {
        name: "Backups, needs attention",
        selected: true,
      }),
    ).toBeInTheDocument();
    expect(
      screen.queryByRole("dialog", { name: "Needs your attention" }),
    ).not.toBeInTheDocument();
  });

  it("says when it could not ask the server, rather than that nothing needs attention", async () => {
    fakeServer(
      (request) =>
        request.path === "/app/api/attention"
          ? { status: 500 }
          : { body: { account: testAccount } },
      // The fake server answers the bell itself unless told otherwise.
      { attentionFails: true },
    );
    renderAt("/settings", <App />);

    const list = await openBell("Needs your attention");

    expect(await within(list).findByRole("alert")).toBeInTheDocument();
    expect(
      within(list).queryByText("Nothing needs your attention."),
    ).not.toBeInTheDocument();
  });

  it("says when nothing needs attention", async () => {
    fakeServer(() => ({ body: { account: testAccount } }));
    renderAt("/settings", <App />);

    const list = await openBell("Needs your attention");

    expect(
      within(list).getByText("Nothing needs your attention."),
    ).toBeInTheDocument();
  });
});
