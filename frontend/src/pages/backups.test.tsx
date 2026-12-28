import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { App } from "../App.tsx";
import {
  fakeServer,
  renderAt,
  serverTabAnswer,
  testAccount,
} from "../test/render.tsx";

const admin = { ...testAccount, isAdmin: true };

const ok = {
  lastBackupAt: "2026-11-22T02:00:00Z",
  kept: 11,
  totalBytes: 2_400_000_000,
  folder: "/var/lib/agfieldhub/backups",
  running: false,
  failedAt: null,
  failureReason: null,
  failuresInARow: 0,
  problem: "None",
  oldAfterDays: 2,
};

function server(backups: () => object) {
  return fakeServer((request) => {
    if (request.path === "/app/api/admin/backups") {
      return request.method === "POST" ? { status: 204 } : { body: backups() };
    }
    if (request.path === "/app/api/admin/about") {
      return {
        body: { version: "1.0.0+abc1234", dataFolder: "/var/lib/agfieldhub" },
      };
    }
    if (request.path === "/app/api/admin/updates") {
      return {
        body: {
          enabled: false,
          checkedAt: null,
          latestVersion: null,
          updateAvailable: false,
          failed: false,
        },
      };
    }
    if (request.path === "/app/api/admin/users") {
      return { body: { users: [], page: 1, pageSize: 25, total: 0 } };
    }
    if (request.path === "/app/api/admin/invitations") {
      return { body: [] };
    }
    return serverTabAnswer(request) ?? { body: { account: admin } };
  });
}

describe("backups in the admin area (OPS-03)", () => {
  it("shows the last backup, what is kept and where", async () => {
    server(() => ok);
    renderAt("/admin", <App />);

    await userEvent.click(await screen.findByRole("tab", { name: "Backups" }));

    expect(await screen.findByText(/^Last backup /)).toBeInTheDocument();
    expect(
      screen.getByText(
        "Daily at 03:00, server time. 11 backups kept, 2.4 GB in total.",
      ),
    ).toBeInTheDocument();
    expect(screen.getByText("/var/lib/agfieldhub/backups")).toBeInTheDocument();
    expect(screen.getByRole("tab", { name: "Backups" })).not.toHaveTextContent(
      "needs attention",
    );
  });

  it("counts a single backup in the singular", async () => {
    server(() => ({ ...ok, kept: 1 }));
    renderAt("/admin", <App />);

    await userEvent.click(await screen.findByRole("tab", { name: "Backups" }));

    expect(await screen.findByText(/ 1 backup kept, /)).toBeInTheDocument();
  });

  it("marks the tab and gives the reason when backups failed", async () => {
    server(() => ({
      ...ok,
      failedAt: "2026-11-22T03:00:00Z",
      failureReason: "No space left on device.",
      failuresInARow: 2,
      problem: "Failed",
    }));
    renderAt("/admin", <App />);

    const tab = await screen.findByRole("tab", {
      name: "Backups, needs attention",
    });
    await userEvent.click(tab);

    expect(
      await screen.findByText("The last 2 backups failed"),
    ).toBeInTheDocument();
    expect(
      screen.getByText(/Reason: No space left on device\.$/),
    ).toBeInTheDocument();
  });

  it("says when the last backup is too old", async () => {
    server(() => ({ ...ok, problem: "Old" }));
    renderAt("/admin", <App />);

    await userEvent.click(
      await screen.findByRole("tab", { name: "Backups, needs attention" }),
    );

    expect(
      await screen.findByText("The last backup is older than 2 days"),
    ).toBeInTheDocument();
  });

  it("backs up now and shows the backup in progress", async () => {
    let running = false;
    const requests = server(() => ({ ...ok, running }));
    renderAt("/admin", <App />);
    await userEvent.click(await screen.findByRole("tab", { name: "Backups" }));

    running = true;
    await userEvent.click(
      await screen.findByRole("button", { name: "Back up now" }),
    );

    expect(await screen.findByText("Backing up…")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Back up now" })).toBeDisabled();
    expect(
      requests.filter(
        (request) =>
          request.method === "POST" &&
          request.path === "/app/api/admin/backups",
      ),
    ).toHaveLength(1);
  });

  it("shows the version and the data folder on the Server tab", async () => {
    server(() => ok);
    renderAt("/admin", <App />);

    await userEvent.click(await screen.findByRole("tab", { name: "Server" }));

    const about = await screen.findByRole("tabpanel", { name: "Server" });
    expect(
      within(about).getByText("AgFieldHub 1.0.0+abc1234"),
    ).toBeInTheDocument();
    expect(within(about).getByText("/var/lib/agfieldhub")).toBeInTheDocument();
  });
});
