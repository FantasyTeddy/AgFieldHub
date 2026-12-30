import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useLocation } from "react-router";
import { describe, expect, it, vi } from "vitest";
import { App } from "../../App.tsx";
import {
  emptyDashboard,
  fakeServer,
  renderAt,
  testAccount,
  testFarm,
} from "../../test/render.tsx";

// The map itself is Leaflet; the test sees which fields it is given.
vi.mock("../../components/FieldMap.tsx", () => ({
  FieldMap: ({
    label,
    fields = [],
  }: {
    label: string;
    fields?: { name: string }[];
  }) => (
    <ul aria-label={label}>
      {fields.map(({ name }) => (
        <li key={name}>{name}</li>
      ))}
    </ul>
  ),
}));

const baker = { id: "farm-2", name: "Baker & Sons", role: "Owner" as const };
const field = "0195a1b2-0000-7000-8000-00000000000a";
const conflict = {
  conflictId: "c1",
  fieldId: field,
  fieldName: "Mill Field",
  createdAt: "",
};

function fieldNamed(name: string) {
  return {
    id: field,
    name,
    boundary: { outer: [], holes: [] },
    area: 0,
    lastChangedAt: "2026-12-01T10:00:00Z",
    openConflicts: 0,
    possibleDuplicates: [],
    openEntries: 0,
  };
}

/** A server that keeps the farms it is given. Each farm has a field with its id in the name. */
function server(
  farms: (typeof testFarm)[],
  options: Parameters<typeof fakeServer>[1] = {},
  account: object = testAccount,
) {
  return fakeServer(
    ({ method, path, body }) => {
      if (path === "/app/api/session") {
        return { body: { account } };
      }
      const name: unknown = Object(body).name;
      if (path === "/app/api/farms" && method === "POST") {
        if (typeof name !== "string" || name.trim() === "") {
          return { status: 400, body: { code: "InvalidName" } };
        }
        const farm = { id: "farm-new", name, role: "Owner" as const };
        farms.push(farm);
        return { status: 201, body: farm };
      }
      const [, id, page] =
        /^\/app\/api\/farms\/([^/]+)\/(.*)$/.exec(path) ?? [];
      const farm = farms.find((candidate) => candidate.id === id);
      if (farm === undefined) {
        return { status: 404 };
      }
      switch (page) {
        case "name":
          if (typeof name !== "string" || name.trim() === "") {
            return { status: 400, body: { code: "InvalidName" } };
          }
          farm.name = name;
          return { body: farm };
        case "dashboard":
          return { body: { ...emptyDashboard, fieldCount: 1 } };
        case "fields":
          return { body: [fieldNamed(`Field of ${id}`)] };
        case "devices":
        case "trash":
          return { body: [] };
        default:
          return { status: 404 };
      }
    },
    { farms, ...options },
  );
}

function Address() {
  const { pathname, search } = useLocation();
  return <output data-testid="address">{pathname + search}</output>;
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

const address = (path: string) =>
  waitFor(() => expect(screen.getByTestId("address")).toHaveTextContent(path));

const exactly = (path: string) => new RegExp(`^${path.replace("?", "\\?")}$`);

const openMenu = async (name: string | RegExp) => {
  await userEvent.click(await screen.findByRole("button", { name }));
  return screen.findByRole("menu");
};

describe("farms (FRM-06)", () => {
  it("leaves the header as it is for someone with one farm, which is managed in the account menu", async () => {
    server([testFarm]);
    open("/");

    const menu = await openMenu(/^Account/);
    expect(
      within(menu).getByRole("menuitem", { name: "Manage farm" }),
    ).toHaveAttribute("href", "/farms/farm-1/manage");
    expect(
      within(menu).getByRole("menuitem", { name: "New farm" }),
    ).toHaveAttribute("href", "/farms/new");
    const header = screen.getByRole("banner");
    expect(within(header).getByText("AgFieldHub")).toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: /^Farm/ }),
    ).not.toBeInTheDocument();
  });

  it("shows the open farm in the header and changes to the same part of another one", async () => {
    const requests = server([testFarm, baker]);
    open("/farms/farm-1/fields");
    await userEvent.type(
      await screen.findByRole("textbox", { name: "Search fields" }),
      "nothing has this name",
    );

    const menu = await openMenu("Farm: My farm");
    expect(
      within(menu).getByRole("menuitem", { name: "My farm" }),
    ).toHaveAttribute("aria-current", "true");
    requests.length = 0;
    await userEvent.click(
      within(menu).getByRole("menuitem", { name: "Baker & Sons" }),
    );

    await address("/farms/farm-2/fields");
    // The search belonged to the other farm.
    expect(
      await screen.findByRole("link", { name: "Field of farm-2" }),
    ).toHaveAttribute("href", `/farms/farm-2/fields/${field}`);
    expect(
      screen.getByRole("button", { name: "Farm: Baker & Sons" }),
    ).toBeInTheDocument();
    expect(
      requests.filter(({ path }) => path.includes("/farm-1/")),
    ).toHaveLength(0);
    const account = await openMenu(/^Account/);
    expect(
      within(account).queryByRole("menuitem", { name: "New farm" }),
    ).not.toBeInTheDocument();
  });

  it("counts a conflict of a farm that is not open, and leads into that farm", async () => {
    server([baker, testFarm], { conflicts: [conflict] });
    open("/farms/farm-1");

    const menu = await openMenu("Farm: My farm");
    expect(
      await within(menu).findByRole("menuitem", {
        name: /Baker & Sons.*1 conflict/,
      }),
    ).toBeInTheDocument();
    expect(
      within(menu).getByRole("menuitem", { name: "My farm" }),
    ).toBeInTheDocument();
    await userEvent.keyboard("{Escape}");

    await userEvent.click(
      screen.getByRole("button", { name: "Needs your attention: 1 thing" }),
    );
    const bell = await screen.findByRole("dialog", {
      name: "Needs your attention",
    });
    expect(
      within(bell).getByRole("link", {
        name: /Mill Field.*Baker & Sons: 1 open conflict/,
      }),
    ).toHaveAttribute("href", `/farms/farm-2/fields/${field}/conflicts/c1`);
  });

  it("does not name the farm in the bell for someone with one farm", async () => {
    server([testFarm], { conflicts: [conflict] });
    open("/");

    await userEvent.click(
      await screen.findByRole("button", { name: /attention: 1 thing/ }),
    );
    const link = await screen.findByRole("link", { name: /Mill Field/ });
    expect(link).not.toHaveTextContent("My farm");
  });

  it("starts with the farm that was open last, also on pages outside of a farm", async () => {
    server([testFarm, baker]);
    const first = open("/");
    await address("/farms/farm-1");
    const menu = await openMenu("Farm: My farm");
    await userEvent.click(
      within(menu).getByRole("menuitem", { name: "Baker & Sons" }),
    );
    await address("/farms/farm-2");
    first.unmount();

    const second = open("/");
    await address("/farms/farm-2");
    second.unmount();

    open("/settings");
    expect(
      await screen.findByRole("dialog", { name: "Settings" }),
    ).toBeInTheDocument();
    // Behind the window, the start page does not replace its address.
    expect(screen.getByTestId("address")).toHaveTextContent(
      exactly("/settings"),
    );
    expect(
      screen.getByRole("button", { name: "Farm: Baker & Sons", hidden: true }),
    ).toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Close" }));
    await address("/farms/farm-2");
  });

  it.each([
    // A field of version 0.9 is in the farm the account got from it.
    [`/fields/${field}`, `/farms/farm-1/fields/${field}`],
    [`/devices/${field}`, `/farms/farm-1/devices/${field}`],
    ["/fields?filter=conflicts", "/farms/farm-2/fields?filter=conflicts"],
    ["/fields/trash", "/farms/farm-2/fields/trash"],
    ["/devices/new", "/farms/farm-2/devices/new"],
  ])("leads the old address %s to %s", async (old, now) => {
    localStorage.setItem("lastFarm", "farm-2");
    server([testFarm, baker]);
    open(old);
    await waitFor(() =>
      expect(screen.getByTestId("address")).toHaveTextContent(exactly(now)),
    );
  });

  it("leaves the focus at the top after opening the start page", async () => {
    server([testFarm]);
    open("/");
    const title = await screen.findByRole("heading", { level: 1 });
    expect(title).not.toHaveFocus();
  });

  it("ignores a farm that was open last if the user is not in it", async () => {
    localStorage.setItem("lastFarm", "farm-of-others");
    server([testFarm]);
    open("/");
    await waitFor(() =>
      expect(screen.getByTestId("address")).toHaveTextContent(
        exactly("/farms/farm-1"),
      ),
    );
  });

  it.each(["/farms/farm-9", "/farms/farm-9/fields", "/farms/farm-1/other"])(
    "says that %s does not exist, and asks for nothing in the other farm",
    async (path) => {
      const requests = server([testFarm]);
      open(path);
      expect(
        await screen.findByRole("heading", { name: "Page not found" }),
      ).toBeInTheDocument();
      expect(requests.some((request) => request.path.includes("farm-9"))).toBe(
        false,
      );
      expect(
        screen.getByRole("link", { name: "Overview" }),
      ).not.toHaveAttribute("aria-current");
    },
  );

  it("does not show the fields of the farm before while those of the next one load", async () => {
    server([testFarm, baker]);
    const { fetch } = globalThis;
    globalThis.fetch = (input, init) =>
      (input instanceof Request ? input.url : String(input)).includes(
        "/farms/farm-2/",
      )
        ? new Promise(() => {})
        : fetch(input, init);
    open("/farms/farm-1");
    const map = await screen.findByRole("list", { name: "Map of all fields" });
    expect(await within(map).findByText("Field of farm-1")).toBeInTheDocument();

    const menu = await openMenu("Farm: My farm");
    await userEvent.click(
      within(menu).getByRole("menuitem", { name: "Baker & Sons" }),
    );
    await address("/farms/farm-2");
    expect(within(map).queryByRole("listitem")).not.toBeInTheDocument();
  });

  it("leads the next person to their own farm after someone else logged out", async () => {
    sessionStorage.setItem("lastFarm", "farm-9");
    server([testFarm]);
    open("/farms/farm-9/fields");
    await address("/farms/farm-1");
    expect(
      screen.queryByRole("heading", { name: "Page not found" }),
    ).not.toBeInTheDocument();
  });

  it("keeps the address of a window over a farm the next person is not in", async () => {
    sessionStorage.setItem("lastFarm", "farm-9");
    sessionStorage.setItem("pageBehindWindow", "/farms/farm-9");
    const entry = {
      type: "reload",
      name: "",
      entryType: "navigation",
      startTime: 0,
      duration: 0,
      toJSON: () => null,
    };
    const reloaded = vi
      .spyOn(performance, "getEntriesByType")
      .mockReturnValue([entry]);
    server([testFarm]);
    open("/settings");
    await userEvent.click(await screen.findByRole("button", { name: "Close" }));
    await address("/farms/farm-1");
    expect(
      screen.queryByRole("heading", { name: "Page not found" }),
    ).not.toBeInTheDocument();
    reloaded.mockRestore();
  });

  it("keeps the settings usable when the farms cannot be loaded", async () => {
    server([testFarm]);
    const { fetch } = globalThis;
    globalThis.fetch = async (input, init) =>
      (input instanceof Request ? input.url : String(input)).endsWith(
        "/app/api/farms",
      )
        ? Response.json({}, { status: 500 })
        : fetch(input, init);
    open("/settings");
    expect(
      await screen.findByRole("dialog", { name: "Settings" }),
    ).toBeInTheDocument();
    expect(
      await screen.findByRole("button", { name: "Try again", hidden: true }),
    ).toBeInTheDocument();
    expect(screen.getByRole("dialog", { name: "Settings" })).toBeVisible();
  });

  it("learns from the bell that a farm was renamed or joined elsewhere", async () => {
    let asked = 0;
    const now = [{ ...testFarm, name: "Miller Farm" }, baker];
    const requests = server(now);
    const { fetch } = globalThis;
    globalThis.fetch = async (input, init) => {
      const response = await fetch(input, init);
      const isList = requests.at(-1)?.path === "/app/api/farms";
      // The first answer is from before.
      return isList && asked++ === 0 ? Response.json([testFarm]) : response;
    };
    open("/farms/farm-1");
    expect(
      await screen.findByRole("button", { name: "Farm: Miller Farm" }),
    ).toBeInTheDocument();
    expect(asked).toBe(2);
  });
});

describe("creating and renaming a farm (FRM-01)", () => {
  it("creates a farm and opens it", async () => {
    server([testFarm]);
    open("/farms/new");
    expect(
      await screen.findByRole("heading", { name: "New farm" }),
    ).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Cancel" })).toHaveAttribute(
      "href",
      "/farms/farm-1",
    );

    await userEvent.click(screen.getByRole("button", { name: "Create farm" }));
    const input = screen.getByRole("textbox", { name: "Name of the farm" });
    await waitFor(() => expect(input).toBeInvalid());
    await userEvent.type(input, "Baker & Sons");
    await userEvent.click(screen.getByRole("button", { name: "Create farm" }));

    await address("/farms/farm-new");
    expect(
      await screen.findByRole("button", { name: "Farm: Baker & Sons" }),
    ).toBeInTheDocument();
  });

  it.each(["/", "/farms/farm-1/fields", "/devices"])(
    "asks someone without a farm at %s to create one",
    async (path) => {
      server([]);
      open(path);
      expect(
        await screen.findByRole("heading", { name: "No farm yet" }),
      ).toBeInTheDocument();
      expect(screen.queryByRole("navigation")).not.toBeInTheDocument();
      expect(
        screen.queryByRole("button", { name: /attention/ }),
      ).not.toBeInTheDocument();
      expect(
        screen.queryByRole("link", { name: "Cancel" }),
      ).not.toBeInTheDocument();

      await userEvent.type(
        screen.getByRole("textbox", { name: "Name of the farm" }),
        "New start",
      );
      await userEvent.click(
        screen.getByRole("button", { name: "Create farm" }),
      );

      await address("/farms/farm-new");
      expect(await screen.findByRole("navigation")).toBeInTheDocument();
    },
  );

  it("shows an admin without a farm the problems of the server", async () => {
    server(
      [],
      { attention: { newVersion: "99.0.0" } },
      { ...testAccount, isAdmin: true },
    );
    open("/");
    expect(
      await screen.findByRole("button", { name: /attention: 1 thing/ }),
    ).toBeInTheDocument();
  });

  it("renames a farm in its window, which closes to that farm", async () => {
    server([{ ...testFarm }, baker]);
    open("/farms/farm-1/manage");
    const dialog = await screen.findByRole("dialog", { name: "My farm" });
    const input = within(dialog).getByRole("textbox", {
      name: "Name of the farm",
    });
    // "My farm" is not its name, so it is not offered as one.
    expect(input).toHaveValue("");

    await userEvent.type(input, "Miller Farm");
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Change name" }),
    );

    expect(
      await screen.findByRole("dialog", { name: "Miller Farm" }),
    ).toHaveTextContent("Name changed.");
    await userEvent.click(screen.getByRole("button", { name: "Close" }));
    await address("/farms/farm-1");
    expect(
      screen.getByRole("button", { name: "Farm: Miller Farm" }),
    ).toBeInTheDocument();
  });

  it("offers a member no window of the farm", async () => {
    server([{ ...testFarm, role: "Member" }]);
    const first = open("/");
    const menu = await openMenu(/^Account/);
    expect(
      within(menu).queryByRole("menuitem", { name: "Manage farm" }),
    ).not.toBeInTheDocument();
    first.unmount();

    open("/farms/farm-1/manage");
    expect(
      await screen.findByRole("dialog", { name: "Page not found" }),
    ).toBeInTheDocument();
  });
});
