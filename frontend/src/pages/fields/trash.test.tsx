import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { App } from "../../App.tsx";
import {
  fakeServer,
  renderAt,
  testAccount,
  type ReceivedRequest,
} from "../../test/render.tsx";

// Leaflet needs a real layout; the end-to-end tests cover the map.
vi.mock("../../components/FieldMap.tsx", () => ({
  FieldMap: ({
    label,
    fields = [],
  }: {
    label: string;
    fields?: {
      id: string;
      name: string;
      boundary: unknown;
      pale?: boolean;
      trashed?: boolean;
    }[];
  }) => (
    <section aria-label={label}>
      {fields
        .filter((field) => field.boundary)
        .map((field) => (
          <span key={field.id} data-testid="on-map">
            {`${field.name}${field.pale ? " (pale)" : ""}${field.trashed ? " (trashed)" : ""}`}
          </span>
        ))}
    </section>
  ),
}));

const north = "0195a1b2-0000-7000-8000-0000000000f1";
const south = "0195a1b2-0000-7000-8000-0000000000f2";

const trash = [
  {
    id: north,
    name: "North",
    boundary: null,
    area: 0,
    trashedAt: "2026-11-17T10:00:00+00:00",
    trashedByDeviceId: "d1",
    trashedByDeviceName: "Fendt 724",
  },
  {
    id: south,
    name: "South",
    boundary: null,
    area: 0,
    trashedAt: "2026-11-17T09:00:00+00:00",
    trashedByDeviceId: null,
    trashedByDeviceName: null,
  },
];

const state = {
  name: "North",
  origin: { lat: 47, lon: 8 },
  boundary: null,
  guidanceLines: [],
};

function detail(trashed: boolean) {
  return {
    id: north,
    state,
    area: 0,
    currentVersionId: "v3",
    createdAt: "2026-11-17T08:00:00+00:00",
    trashedAt: trashed ? "2026-11-17T10:00:00+00:00" : null,
    trashedByDeviceId: trashed ? "d1" : null,
    trashedByDeviceName: trashed ? "Fendt 724" : null,
    openConflicts: 0,
    history: [
      {
        deviceId: "d2",
        deviceName: "John Deere 6R",
        versions: [
          {
            id: "v3",
            number: 3,
            createdAt: "2026-11-17T11:00:00+00:00",
            deviceId: "d2",
            deviceName: "John Deere 6R",
            kind: "Upload",
            restoredVersionNumber: null,
            changes: [{ part: "Boundary", lineName: null, change: "Changed" }],
            restoredFromTrash: {
              deletedAt: "2026-11-17T10:00:00+00:00",
              deviceId: "d1",
              deviceName: "Fendt 724",
            },
          },
        ],
      },
    ],
  };
}

/** A server with the trash above and the field North. Changes are answered by the given function. */
function server(
  {
    trashed = true,
    entries = [] as unknown[],
  }: { trashed?: boolean; entries?: unknown[] } = {},
  answer: (request: ReceivedRequest) => {
    status?: number;
    body?: unknown;
  } = () => ({
    status: 204,
  }),
) {
  return fakeServer((request) => {
    if (request.method !== "GET") {
      return answer(request);
    }
    if (request.path === "/app/api/farms/farm-1/trash") {
      return { body: trash };
    }
    if (request.path === "/app/api/farms/farm-1/fields") {
      return { body: [] };
    }
    if (request.path === `/app/api/farms/farm-1/fields/${north}/entries`) {
      return { body: { currentVersionId: "v3", entries } };
    }
    if (request.path === `/app/api/farms/farm-1/fields/${north}`) {
      return { body: detail(trashed) };
    }
    return { body: { account: testAccount } };
  });
}

describe("trash", () => {
  it("shows where the deleted fields were, among the other fields", async () => {
    const boundary = {
      outer: [
        { lat: 10, lon: 10 },
        { lat: 10.001, lon: 10.001 },
        { lat: 10.001, lon: 10 },
      ],
      holes: [],
    };
    fakeServer((request) =>
      request.path === "/app/api/farms/farm-1/trash"
        ? { body: [{ ...trash[0], boundary, area: 12_000 }, trash[1]] }
        : request.path === "/app/api/farms/farm-1/fields"
          ? {
              body: [
                {
                  id: "f3",
                  name: "West",
                  boundary,
                  area: 12_000,
                  openConflicts: 1,
                  openEntries: 0,
                  possibleDuplicates: [],
                },
              ],
            }
          : { body: { account: testAccount } },
    );
    renderAt("/farms/farm-1/fields/trash", <App />);

    const list = await screen.findByRole("list", { name: "Trash" });
    const items = within(list).getAllByRole("listitem");
    expect(items[0]).toHaveTextContent("1.20 ha");
    // Without a boundary, there is nothing to show on the map.
    expect(items[1]).toHaveTextContent("No boundary");
    await waitFor(() =>
      expect(
        screen.getAllByTestId("on-map").map((field) => field.textContent),
      ).toEqual(["West (pale)", "North (trashed)"]),
    );
    expect(screen.getByText("In the trash")).toBeInTheDocument();
    expect(screen.getByText("Other fields")).toBeInTheDocument();
  });

  it("lists deleted fields with who deleted them, and restores one (DEL-01)", async () => {
    const requests = server();
    renderAt("/farms/farm-1/fields/trash", <App />);

    const items = await screen.findAllByRole("listitem");
    expect(items[0]).toHaveTextContent("North");
    expect(items[0]).toHaveTextContent("by Fendt 724");
    expect(items[1]).toHaveTextContent("in the web interface");

    await userEvent.click(
      within(items[0]).getByRole("button", { name: "Restore" }),
    );

    expect(
      await screen.findByText(
        "“North” restored. It is back in the field list with its full history.",
      ),
    ).toBeInTheDocument();
    expect(requests.find((r) => r.method === "POST")?.path).toBe(
      `/app/api/farms/farm-1/fields/${north}/restore-from-trash`,
    );
  });

  it("deletes a field permanently only after a warning (DEL-03)", async () => {
    const requests = server();
    renderAt("/farms/farm-1/fields/trash", <App />);

    const items = await screen.findAllByRole("listitem");
    await userEvent.click(
      within(items[1]).getByRole("button", { name: "Delete permanently" }),
    );
    const dialog = await screen.findByRole("dialog", {
      name: "Delete “South” permanently?",
    });
    expect(dialog).toHaveTextContent("This cannot be undone");
    expect(requests.some((r) => r.method === "DELETE")).toBe(false);
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Delete permanently" }),
    );

    expect(
      await screen.findByText("“South” deleted permanently."),
    ).toBeInTheDocument();
    expect(requests.find((r) => r.method === "DELETE")?.path).toBe(
      `/app/api/farms/farm-1/fields/${south}`,
    );
  });

  it("empties the trash of the fields the user saw (DEL-03)", async () => {
    const requests = server({}, () => ({ body: { removed: 2 } }));
    renderAt("/farms/farm-1/fields/trash", <App />);

    await userEvent.click(
      await screen.findByRole("button", { name: "Empty trash" }),
    );
    const dialog = await screen.findByRole("dialog", {
      name: "Delete all 2 fields permanently?",
    });
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Empty trash" }),
    );

    expect(
      await screen.findByText("2 fields deleted permanently."),
    ).toBeInTheDocument();
    // The trash entries the user saw: each field with when it was deleted.
    expect(requests.find((r) => r.method === "POST")?.body).toEqual({
      fields: [
        { id: north, trashedAt: trash[0].trashedAt },
        { id: south, trashedAt: trash[1].trashedAt },
      ],
    });
  });

  it("links to the trash from the field list, with the number of fields in it", async () => {
    server();
    renderAt("/farms/farm-1/fields", <App />);

    expect(
      await screen.findByRole("link", { name: "Trash (2)" }),
    ).toHaveAttribute("href", "/farms/farm-1/fields/trash");
  });

  it("shows on the page of a field in the trash who deleted it, and no move to the trash (DEL-02)", async () => {
    server();
    renderAt(`/farms/farm-1/fields/${north}`, <App />);

    expect(
      await screen.findByText(/In the trash since .*, deleted by Fendt 724/),
    ).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Restore" })).toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: "Move to trash" }),
    ).not.toBeInTheDocument();
    // The history says which upload restored the field, and who had deleted it.
    expect(
      screen.getByText(/Restored from the trash \(deleted by Fendt 724 on /),
    ).toBeInTheDocument();
  });

  it("moves a field to the trash after explaining what devices see (DEL-01)", async () => {
    const requests = server({ trashed: false });
    renderAt(`/farms/farm-1/fields/${north}`, <App />);

    await userEvent.click(
      await screen.findByRole("button", { name: "Move to trash" }),
    );
    const dialog = await screen.findByRole("dialog", {
      name: "Move “North” to the trash?",
    });
    expect(dialog).toHaveTextContent(
      "Devices no longer see the field in their list.",
    );
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Move to trash" }),
    );

    expect(
      await screen.findByText("“North” moved to the trash."),
    ).toBeInTheDocument();
    expect(requests.find((r) => r.method === "POST")?.path).toBe(
      `/app/api/farms/farm-1/fields/${north}/trash`,
    );
  });

  it("moves a field an upload restored back to the trash from its notice (DEL-02, CON-06)", async () => {
    const requests = server(
      {
        trashed: false,
        entries: [
          {
            receiptId: "r1",
            kind: "Notice",
            receivedAt: "2026-11-17T11:00:00+00:00",
            deviceId: "d2",
            deviceName: "John Deere 6R",
            parts: [
              { part: "Field", lineName: null, outdated: false, change: null },
            ],
            versionNumber: 3,
            otherVersionId: null,
            otherVersionNumber: null,
            canRestoreVariant: false,
            canApply: false,
            linesAdded: false,
            canMoveToTrash: true,
          },
        ],
      },
      () => ({ body: { versionId: null, number: null } }),
    );
    renderAt(`/farms/farm-1/fields/${north}`, <App />);

    await userEvent.click(
      await screen.findByRole("button", { name: "Move to the trash again" }),
    );
    await userEvent.click(
      within(await screen.findByRole("dialog")).getByRole("button", {
        name: "Move to the trash again",
      }),
    );

    expect(
      await screen.findByText("“North” moved to the trash."),
    ).toBeInTheDocument();
    // One message only, the button's own.
    expect(screen.queryByText(/Nothing to change/)).not.toBeInTheDocument();
    const post = requests.find((r) => r.method === "POST");
    expect(post?.path).toBe(
      `/app/api/farms/farm-1/fields/${north}/entries/r1/Notice/handle`,
    );
    expect(post?.body).toEqual({
      action: "MovedToTrash",
      currentVersionId: "v3",
    });
  });

  it("shows the latest state when a deletion is refused because the field came back meanwhile", async () => {
    const requests = server({}, (request) =>
      request.method === "DELETE"
        ? { status: 409, body: { code: "TrashChanged" } }
        : { status: 204 },
    );
    renderAt("/farms/farm-1/fields/trash", <App />);

    const items = await screen.findAllByRole("listitem");
    await userEvent.click(
      within(items[0]).getByRole("button", { name: "Delete permanently" }),
    );
    await userEvent.click(
      within(await screen.findByRole("dialog")).getByRole("button", {
        name: "Delete permanently",
      }),
    );

    expect(
      await screen.findByText(/This field was restored and deleted again/),
    ).toBeInTheDocument();
    const refused = requests.findIndex((r) => r.method === "DELETE");
    await waitFor(() =>
      expect(
        requests
          .slice(refused)
          .some((r) => r.path === "/app/api/farms/farm-1/trash"),
      ).toBe(true),
    );
  });
});
