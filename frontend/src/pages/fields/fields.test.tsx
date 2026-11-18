import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { App } from "../../App.tsx";
import { fakeServer, renderAt, testAccount } from "../../test/render.tsx";

// Leaflet needs a real layout; the end-to-end tests cover the map.
vi.mock("../../components/FieldMap.tsx", () => ({
  FieldMap: ({ label }: { label: string }) => (
    <section aria-label={label}>map</section>
  ),
}));

const square = {
  outer: [
    { lat: 47, lon: 8 },
    { lat: 47, lon: 8.001 },
    { lat: 47.001, lon: 8.001 },
    { lat: 47, lon: 8 },
  ],
  holes: [],
};

const north = {
  id: "0195a1b2-0000-7000-8000-0000000000f1",
  name: "North",
  boundary: square,
  area: 12_500,
  lastChangedAt: new Date(Date.now() - 2 * 3_600_000).toISOString(),
  openConflicts: 1,
  possibleDuplicates: ["0195a1b2-0000-7000-8000-0000000000f2"],
};
const northCopy = {
  ...north,
  id: "0195a1b2-0000-7000-8000-0000000000f2",
  name: "North copy",
  openConflicts: 0,
  possibleDuplicates: [north.id],
};

const state = {
  name: "North",
  origin: { lat: 47, lon: 8 },
  boundary: square,
  guidanceLines: [
    {
      name: "AB 1",
      type: "AB",
      points: [
        { lat: 47, lon: 8 },
        { lat: 47, lon: 8.001 },
      ],
    },
  ],
};

const detail = {
  id: north.id,
  state,
  area: 12_500,
  currentVersionId: "v2",
  createdAt: "2026-11-17T08:00:00+00:00",
  trashedAt: null,
  openConflicts: 0,
  history: [
    {
      deviceId: "d1",
      deviceName: "Fendt 724",
      versions: [
        {
          id: "v2",
          number: 2,
          createdAt: "2026-11-17T09:00:00+00:00",
          deviceId: "d1",
          deviceName: "Fendt 724",
          kind: "Upload",
          changes: [
            { part: "GuidanceLine", lineName: "AB 1", change: "Added" },
          ],
        },
      ],
    },
    {
      deviceId: "d2",
      deviceName: null,
      versions: [
        {
          id: "v1",
          number: 1,
          createdAt: "2026-11-17T08:00:00+00:00",
          deviceId: "d2",
          deviceName: null,
          kind: "Upload",
          changes: [{ part: "Name", lineName: null, change: "Added" }],
        },
      ],
    },
  ],
};

describe("fields", () => {
  it("lists fields with area, conflicts and possible duplicates (UI-04, VER-07, LANG-03)", async () => {
    fakeServer((request) =>
      request.path === "/app/api/fields"
        ? { body: [north, northCopy] }
        : { body: { account: testAccount } },
    );

    renderAt("/fields", <App />);

    const items = within(await screen.findByRole("list")).getAllByRole(
      "listitem",
    );
    expect(items[0]).toHaveTextContent("North");
    expect(items[0]).toHaveTextContent("1.25 ha");
    expect(items[0]).toHaveTextContent("Changed 2 hours ago");
    expect(items[0]).toHaveTextContent("Conflict");
    expect(items[0]).toHaveTextContent("Possible duplicate of North copy");
    expect(items[1]).not.toHaveTextContent("Conflict");
    expect(
      screen.getByText(/They are never merged automatically/),
    ).toBeInTheDocument();
  });

  it("sorts fields by name in the user's language (LANG-03)", async () => {
    const field = (id: string, name: string) => ({
      ...northCopy,
      id,
      name,
      possibleDuplicates: [],
    });
    fakeServer((request) =>
      request.path === "/app/api/fields"
        ? {
            body: [
              field("0195a1b2-0000-7000-8000-0000000000a1", "Bahn"),
              field("0195a1b2-0000-7000-8000-0000000000a2", "Zelg"),
              field("0195a1b2-0000-7000-8000-0000000000a3", "Äcker"),
              field("0195a1b2-0000-7000-8000-0000000000a4", "ahorn"),
            ],
          }
        : { body: { account: testAccount } },
    );

    renderAt("/fields", <App />);

    const items = within(await screen.findByRole("list")).getAllByRole("link");
    expect(items.map((item) => item.textContent)).toEqual([
      "Äcker",
      "ahorn",
      "Bahn",
      "Zelg",
    ]);
  });

  it("shows areas in the user's unit system (LANG-03)", async () => {
    fakeServer((request) =>
      request.path === "/app/api/fields"
        ? { body: [north] }
        : { body: { account: { ...testAccount, unitSystem: "Imperial" } } },
    );

    renderAt("/fields", <App />);

    expect(await screen.findByText(/3\.09 ac/)).toBeInTheDocument();
  });

  it("shows the history by upload and compares a version with the current one (UI-05)", async () => {
    const requests = fakeServer((request) => {
      if (request.path === `/app/api/fields/${north.id}/entries`) {
        return { body: { currentVersionId: "v2", entries: [] } };
      }
      if (request.path === `/app/api/fields/${north.id}`) {
        return { body: detail };
      }
      if (request.path === `/app/api/fields/${north.id}/versions/v1`) {
        return {
          body: {
            id: "v1",
            number: 1,
            createdAt: "2026-11-17T08:00:00+00:00",
            deviceName: null,
            isCurrent: false,
            state: { ...state, guidanceLines: [] },
            differencesToCurrent: [
              { part: "GuidanceLine", lineName: "AB 1", change: "Added" },
            ],
          },
        };
      }
      return { body: { account: testAccount } };
    });

    renderAt(`/fields/${north.id}`, <App />);

    expect(
      await screen.findByRole("heading", { level: 1, name: "North" }),
    ).toBeInTheDocument();
    expect(screen.getByText("Fendt 724")).toBeInTheDocument();
    expect(screen.getByText("Unknown device")).toBeInTheDocument();
    expect(screen.getByText("Guidance line “AB 1” added")).toBeInTheDocument();
    // The current version cannot be compared with itself.
    expect(
      screen.getAllByRole("button", {
        name: "Compare with the current version",
      }),
    ).toHaveLength(1);

    await userEvent.click(
      screen.getByRole("button", { name: "Compare with the current version" }),
    );

    // The comparison takes the keyboard focus (NFR-09).
    const heading = await screen.findByRole("heading", {
      name: "Version 1 compared with the current version",
    });
    await waitFor(() => expect(heading).toHaveFocus());
    expect(screen.getByText("In the current version:")).toBeInTheDocument();
    expect(requests.some((r) => r.path.endsWith("/versions/v1"))).toBe(true);
    await userEvent.click(
      screen.getByRole("button", { name: "End comparison" }),
    );
    // The focus returns to the button that opened it.
    await waitFor(() =>
      expect(
        screen.getByRole("button", {
          name: "Compare with the current version",
        }),
      ).toHaveFocus(),
    );
    expect(
      screen.getByRole("region", { name: "Map of North" }),
    ).toBeInTheDocument();
  });
  it("restores a version after explaining what happens to devices (VER-06, UI-08)", async () => {
    const requests = fakeServer((request) => {
      if (request.method === "POST" && request.path.endsWith("/restore")) {
        return { body: { versionId: "v3", number: 3 } };
      }
      if (request.path === `/app/api/fields/${north.id}/entries`) {
        return { body: { currentVersionId: "v2", entries: [] } };
      }
      if (request.path === `/app/api/fields/${north.id}`) {
        return { body: detail };
      }
      if (request.path === `/app/api/fields/${north.id}/versions/v1`) {
        return {
          body: {
            id: "v1",
            number: 1,
            createdAt: "2026-11-17T08:00:00+00:00",
            deviceName: null,
            isCurrent: false,
            state: { ...state, guidanceLines: [] },
            differencesToCurrent: [
              { part: "GuidanceLine", lineName: "AB 1", change: "Added" },
            ],
          },
        };
      }
      return { body: { account: testAccount } };
    });
    renderAt(`/fields/${north.id}`, <App />);

    await userEvent.click(
      await screen.findByRole("button", {
        name: "Compare with the current version",
      }),
    );
    await userEvent.click(
      await screen.findByRole("button", { name: "Restore this version" }),
    );
    const dialog = await screen.findByRole("dialog");
    expect(dialog).toHaveTextContent(
      "Version 1 becomes the current version again. Nothing is deleted.",
    );
    expect(dialog).toHaveTextContent(
      "Download the field again on every device",
    );
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Restore this version" }),
    );

    expect(
      await screen.findByText(
        "Version 1 restored as version 3. Devices receive it with their next download.",
      ),
    ).toBeInTheDocument();
    expect(
      requests.some(
        (r) =>
          r.method === "POST" &&
          r.path === `/app/api/fields/${north.id}/versions/v1/restore`,
      ),
    ).toBe(true);
    // The comparison is closed; the field's map is shown again.
    expect(
      screen.queryByRole("heading", {
        name: "Version 1 compared with the current version",
      }),
    ).not.toBeInTheDocument();
  });
  it("keeps the restore dialog open and busy until the server has answered, so it cannot be confirmed twice", async () => {
    let answer: (response: { body: unknown }) => void = () => {};
    const requests = fakeServer((request) => {
      if (request.method === "POST" && request.path.endsWith("/restore")) {
        return new Promise((resolve) => {
          answer = resolve;
        });
      }
      if (request.path === `/app/api/fields/${north.id}/entries`) {
        return { body: { currentVersionId: "v2", entries: [] } };
      }
      if (request.path === `/app/api/fields/${north.id}`) {
        return { body: detail };
      }
      if (request.path === `/app/api/fields/${north.id}/versions/v1`) {
        return {
          body: {
            id: "v1",
            number: 1,
            createdAt: "2026-11-17T08:00:00+00:00",
            deviceName: null,
            isCurrent: false,
            state: { ...state, guidanceLines: [] },
            differencesToCurrent: [
              { part: "GuidanceLine", lineName: "AB 1", change: "Added" },
            ],
          },
        };
      }
      return { body: { account: testAccount } };
    });
    renderAt(`/fields/${north.id}`, <App />);
    await userEvent.click(
      await screen.findByRole("button", {
        name: "Compare with the current version",
      }),
    );
    await userEvent.click(
      await screen.findByRole("button", { name: "Restore this version" }),
    );
    const dialog = await screen.findByRole("dialog");
    const confirm = within(dialog).getByRole("button", {
      name: "Restore this version",
    });

    await userEvent.click(confirm);
    await userEvent.click(confirm);

    // While the server works, the dialog stays open and its action is busy.
    expect(screen.getByRole("dialog")).toBeInTheDocument();
    await waitFor(() => expect(confirm).toBeDisabled());
    answer({ body: { versionId: "v3", number: 3 } });

    await waitFor(() =>
      expect(screen.queryByRole("dialog")).not.toBeInTheDocument(),
    );
    expect(requests.filter((r) => r.path.endsWith("/restore"))).toHaveLength(1);
  });
});
