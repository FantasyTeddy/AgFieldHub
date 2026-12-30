import { notifications } from "@mantine/notifications";
import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useLocation } from "react-router";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { App } from "../../App.tsx";
import type { Farm } from "../../api/farms.ts";
import { farmsQuery } from "../../api/farms.ts";
import {
  emptyDashboard,
  fakeServer,
  renderAt,
  testAccount,
  testFarm,
} from "../../test/render.tsx";

vi.mock("../../components/FieldMap.tsx", () => ({ FieldMap: () => null }));

// They are kept outside of the page, so they would stay for the next test.
beforeEach(() => {
  notifications.clean();
  sessionStorage.clear();
  localStorage.clear();
});

const deletion: NonNullable<Farm["deletion"]> = {
  dueAt: "2027-01-06T10:00:00Z",
  deletedAt: "2026-12-30T10:00:00Z",
  deletedBy: { name: "Thomas Miller", isYou: false },
  owners: ["Anna Miller", "Thomas Miller"],
};
const miller: Farm = { ...testFarm, name: "Miller Farm" };
const locked: Farm = { ...miller, deletion };
const baker: Farm = { id: "farm-2", name: "Baker & Sons", role: "Member" };

/** A server that deletes and keeps the first farm. */
function server(farms: Farm[], members = 3) {
  return fakeServer(
    ({ method, path }) => {
      if (path === "/app/api/session") {
        return { body: { account: testAccount } };
      }
      const [, id, page] =
        /^\/app\/api\/farms\/([^/]+)\/(.*)$/.exec(path) ?? [];
      const farm = farms.find((each) => each.id === id);
      if (farm === undefined) {
        return { status: 404 };
      }
      if (page === "deletion") {
        const kept = method === "DELETE";
        farms[0] = { ...farm, deletion: kept ? null : deletion };
        return kept ? { status: 204 } : { body: { dueAt: deletion.dueAt } };
      }
      if (farm.deletion) {
        return { status: 409, body: { code: "FarmLocked" } };
      }
      switch (page) {
        case "members":
          return {
            body: Array.from({ length: members }, (_, index) => ({
              userId: `user-${index}`,
              name: `Person ${index}`,
              email: `${index}@example.com`,
              role: index === 0 ? farm.role : "Member",
              isYou: index === 0,
              account: farm.role === "Owner" ? "Active" : null,
            })),
          };
        case "invitations":
          return {
            body: { invitations: [], byEmail: false, newAccounts: true },
          };
        case "dashboard":
          return { body: { ...emptyDashboard, fieldCount: 1 } };
        case "devices":
          return { body: [] };
        default:
          return { body: [] };
      }
    },
    { farms },
  );
}

function Address() {
  return <output data-testid="address">{useLocation().pathname}</output>;
}

function open(path: string) {
  return renderAt(
    path,
    <>
      <App />
      <Address />
    </>,
  );
}

const title = { name: "Miller Farm will be deleted", level: 1 };

describe("deleting a farm (FRM-08)", () => {
  it("asks an owner, and then shows only that it will be deleted", async () => {
    const requests = server([miller]);
    open("/farms/farm-1/manage");
    const section = await screen.findByRole("group", { name: "Delete farm" });
    await userEvent.click(
      within(section).getByRole("button", { name: "Delete farm…" }),
    );
    const dialog = await screen.findByRole("dialog", {
      name: "Delete Miller Farm?",
    });
    expect(dialog).toHaveTextContent("for all 3 members.");
    expect(dialog).toHaveTextContent(
      "Until then, an owner can cancel the deletion.",
    );
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Delete farm" }),
    );

    expect(await screen.findByRole("heading", title)).toBeInTheDocument();
    expect(
      requests.filter(({ path }) => path.endsWith("/deletion")),
    ).toHaveLength(1);
    await waitFor(() =>
      expect(screen.getByTestId("address")).toHaveTextContent(
        /^\/farms\/farm-1$/,
      ),
    );
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(
      screen.getByText("Deleted by Thomas Miller on Dec 30, 2026."),
    ).toBeInTheDocument();
    expect(screen.queryByRole("navigation")).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: /^Account/ }));
    expect(
      await screen.findByRole("menuitem", { name: "New farm" }),
    ).toBeInTheDocument();
    expect(
      screen.queryByRole("menuitem", { name: "Manage farm" }),
    ).not.toBeInTheDocument();
  });

  it("can be cancelled by an owner", async () => {
    server([locked]);
    // The overview takes a while to load.
    const { fetch } = globalThis;
    globalThis.fetch = async (input, init) => {
      if (
        (input instanceof Request ? input.url : String(input)).endsWith(
          "/dashboard",
        )
      ) {
        await new Promise((resolve) => setTimeout(resolve, 100));
      }
      return fetch(input, init);
    };
    open("/farms/farm-1");
    await userEvent.click(
      await screen.findByRole("button", { name: "Cancel deletion" }),
    );
    expect(
      await screen.findByText(
        "Miller Farm stays. Its devices work again with their keys.",
      ),
    ).toBeInTheDocument();
    expect(screen.queryByRole("heading", title)).not.toBeInTheDocument();
    expect(await screen.findByRole("navigation")).toBeInTheDocument();
    // The button is gone.
    await waitFor(() =>
      expect(screen.getByRole("heading", { level: 1 })).toHaveFocus(),
    );
  });

  it.each([
    [["Anna Miller"], "An owner can cancel the deletion: Anna Miller."],
    [
      ["Anna Miller", "Thomas Miller"],
      "The owners can cancel the deletion: Anna Miller and Thomas Miller.",
    ],
  ])("tells a member who can cancel it (%j)", async (owners, text) => {
    server([{ ...locked, role: "Member", deletion: { ...deletion, owners } }]);
    open("/farms/farm-1");
    expect(await screen.findByText(text)).toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: "Cancel deletion" }),
    ).not.toBeInTheDocument();
  });

  it.each([
    "/",
    "/fields",
    "/farms/farm-1/fields",
    "/farms/farm-1/fields/trash",
    "/farms/farm-1/devices",
    "/farms/farm-1/manage",
  ])("opens nothing else in it (%s)", async (path) => {
    const requests = server([locked]);
    open(path);
    expect(await screen.findByRole("heading", title)).toBeInTheDocument();
    await waitFor(() =>
      expect(screen.queryByRole("dialog")).not.toBeInTheDocument(),
    );
    expect(
      requests.filter(({ path: asked }) =>
        asked.startsWith("/app/api/farms/farm-1"),
      ),
    ).toEqual([]);
  });

  it("lies behind the settings", async () => {
    const requests = server([locked]);
    open("/settings");
    expect(
      await screen.findByRole("dialog", { name: "Settings" }),
    ).toBeInTheDocument();
    expect(
      requests.some(({ path }) => path.startsWith("/app/api/farms/farm-1")),
    ).toBe(false);
  });

  it("stays in the menu, and the other farms can be opened", async () => {
    server([locked, baker]);
    open("/farms/farm-1");
    await userEvent.click(
      await screen.findByRole("button", { name: "Farm: Miller Farm" }),
    );
    expect(
      await screen.findByRole("menuitem", { name: /Miller Farm/ }),
    ).toHaveTextContent("Will be deleted on Jan 6, 2027");
    await userEvent.click(
      screen.getByRole("menuitem", { name: "Baker & Sons" }),
    );
    expect(await screen.findByRole("navigation")).toBeInTheDocument();
    expect(screen.queryByRole("heading", title)).not.toBeInTheDocument();
  });

  it("is noticed when someone else deletes it, and when it is gone", async () => {
    const farms = [miller, baker];
    server(farms);
    const { queryClient } = open("/farms/farm-1/devices");
    await screen.findByRole("navigation");
    // Another owner deletes it; the next request finds out.
    farms[0] = locked;
    await userEvent.click(screen.getByRole("link", { name: "Fields" }));
    expect(await screen.findByRole("heading", title)).toBeInTheDocument();

    farms.shift();
    await queryClient.invalidateQueries({ queryKey: farmsQuery.queryKey });
    expect(
      await screen.findByText("Miller Farm was deleted."),
    ).toBeInTheDocument();
  });

  it("is not offered to members", async () => {
    server([{ ...miller, role: "Member" }]);
    open("/farms/farm-1/manage");
    expect(
      await screen.findByRole("button", { name: "Leave farm" }),
    ).toBeInTheDocument();
    expect(
      screen.queryByRole("group", { name: "Delete farm" }),
    ).not.toBeInTheDocument();
  });
});
