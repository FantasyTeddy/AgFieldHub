import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { App } from "../App.tsx";
import {
  emptyDashboard,
  fakeServer,
  renderAt,
  serverTabAnswer,
  testAccount,
} from "../test/render.tsx";

const pending = {
  enabled: true,
  checkedAt: null as string | null,
  latestVersion: null as string | null,
  updateAvailable: false,
  failed: false,
};
const checkedAt = "2026-12-25T08:00:00Z";

function server(initial: object, attention: object = {}) {
  let status = { ...pending, ...initial };
  return fakeServer(
    (request) => {
      switch (request.path) {
        case "/app/api/admin/updates":
          return { body: status };
        case "/app/api/admin/settings/update-check":
          status = { ...pending, enabled: false };
          return { status: 204 };
        case "/app/api/admin/about":
          return { body: { version: "1.0.0", dataFolder: "/data" } };
        case "/app/api/admin/backups":
          return { body: { problem: "None" } };
        case "/app/api/farms/farm-1/dashboard":
          return { body: emptyDashboard };
        default:
          return (
            serverTabAnswer(request) ?? {
              body: { account: { ...testAccount, isAdmin: true } },
            }
          );
      }
    },
    { attention },
  );
}

describe("update notice (OPS-06)", () => {
  it.each([
    [{}, "Not checked yet"],
    [{ checkedAt }, "No release published yet"],
    [{ checkedAt, latestVersion: "1.0.0" }, "AgFieldHub is up to date"],
    [{ failed: true }, "The check for updates failed"],
  ])("says what is known: %o", async (status, text) => {
    server(status);
    renderAt("/admin?tab=server", <App />);

    expect(await screen.findByText(text)).toBeInTheDocument();
    expect(
      screen.queryByRole("link", { name: "Show releases on GitHub" }),
    ).not.toBeInTheDocument();
  });

  it("shows a new version, also after a later check failed", async () => {
    server({
      checkedAt,
      latestVersion: "1.2.0",
      updateAvailable: true,
      failed: true,
    });
    renderAt("/admin?tab=server", <App />);

    expect(
      await screen.findByText("Version 1.2.0 is available"),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("link", { name: "Show releases on GitHub" }),
    ).toHaveAttribute(
      "href",
      "https://github.com/FantasyTeddy/AgFieldHub/releases",
    );
  });

  it("can be switched off", async () => {
    const requests = server({ checkedAt, latestVersion: "1.0.0" });
    renderAt("/admin?tab=server", <App />);

    const check = await screen.findByRole("switch", {
      name: "Check for updates once a day",
    });
    expect(check).toBeChecked();
    await userEvent.click(check);

    await screen.findByRole("switch", { checked: false });
    expect(
      screen.queryByText("AgFieldHub is up to date"),
    ).not.toBeInTheDocument();
    expect(requests.find((request) => request.method === "PUT")?.body).toEqual({
      enabled: false,
    });
  });

  it("is in the bell and leads to the Server tab", async () => {
    server({ checkedAt }, { newVersion: "1.2.0" });
    renderAt("/", <App />);

    await userEvent.click(
      await screen.findByRole("button", {
        name: "Needs your attention: 1 thing",
      }),
    );
    const group = await screen.findByRole("region", { name: "Server" });
    expect(within(group).getByRole("link")).toHaveAttribute(
      "href",
      "/admin?tab=server",
    );
    expect(group).toHaveTextContent("Version 1.2.0 is available");
  });
});
