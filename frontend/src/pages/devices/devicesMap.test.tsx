import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { App } from "../../App.tsx";
import { fakeServer, renderAt, testAccount } from "../../test/render.tsx";

// Leaflet needs a real layout; the end-to-end tests cover the map. The test sees which fields it is given.
vi.mock("../../components/FieldMap.tsx", () => ({
  FieldMap: ({
    label,
    fields = [],
    onSelect,
  }: {
    label: string;
    fields?: { id: string; name: string; pale?: boolean }[];
    onSelect?: (id: string) => void;
  }) => (
    <section aria-label={label}>
      {fields.map((field) => (
        <button
          key={field.id}
          onClick={() => onSelect?.(field.id)}
        >{`${field.name}${field.pale ? " (pale)" : ""}`}</button>
      ))}
    </section>
  ),
}));

const fendt = {
  id: "0195a1b2-0000-7000-8000-0000000000d1",
  name: "Fendt 724",
  createdAt: "2026-11-17T10:00:00+00:00",
  lastSeenAt: "2026-11-17T11:00:00+00:00",
  revokedAt: null,
  canDelete: false,
};
const office = {
  ...fendt,
  id: "0195a1b2-0000-7000-8000-0000000000d2",
  name: "Office",
};
const field = (id: string, name: string) => ({
  id,
  name,
  boundary: {
    outer: [
      { lat: 47, lon: 8 },
      { lat: 47, lon: 8.001 },
      { lat: 47.001, lon: 8.001 },
    ],
    holes: [],
  },
  area: 12_500,
  lastChangedAt: "2026-11-17T10:00:00+00:00",
  openConflicts: 0,
  possibleDuplicates: [],
  openEntries: 0,
});

function setUp() {
  fakeServer(({ path }) => {
    switch (path) {
      case "/app/api/farms/farm-1/devices":
        return { body: [fendt, office] };
      case "/app/api/farms/farm-1/fields":
        return { body: [field("f1", "North"), field("f2", "South")] };
      case `/app/api/farms/farm-1/devices/${fendt.id}/activity`:
        return {
          body: [
            {
              time: "2026-11-17T10:00:00+00:00",
              kind: "Upload",
              fieldId: "f1",
              fieldName: "North",
              deviceId: fendt.id,
              deviceName: fendt.name,
              versionNumber: 1,
            },
          ],
        };
      case `/app/api/farms/farm-1/devices/${office.id}/activity`:
        return { body: [] };
      case `/app/api/farms/farm-1/devices/${fendt.id}/key`:
        return { body: { device: fendt, apiKey: "AgFieldHub-key" } };
      case `/app/api/farms/farm-1/devices/${fendt.id}`:
        return { body: fendt };
      case "/app/api/site-texts":
        return { body: { privacyPolicy: true, legalNotice: false } };
      default:
        return { body: { account: testAccount } };
    }
  });
}

/** The window is wide enough for the media queries that ask for at least this width. */
function windowOf(em: number) {
  vi.stubGlobal("matchMedia", (query: string) => {
    const least = /min-width: (\d+)em/.exec(query)?.[1];
    return {
      matches: least !== undefined && em >= Number(least),
      media: query,
      addEventListener: () => {},
      removeEventListener: () => {},
    };
  });
}

const names = (map: HTMLElement) =>
  within(map)
    .queryAllByRole("button")
    .map((button) => button.textContent);

describe("the map beside the devices (DEV-06)", () => {
  beforeEach(setUp);

  it("shows all fields, and the others pale beside a device that changed some", async () => {
    windowOf(100);
    renderAt("/farms/farm-1/devices", <App />);

    const map = await screen.findByRole("region", {
      name: "Map of all fields",
    });
    expect(names(map)).toEqual(["North", "South"]);
    expect(
      screen.queryByText("Not among the last changes"),
    ).not.toBeInTheDocument();

    await userEvent.click(screen.getByRole("link", { name: /^Fendt 724/ }));
    await waitFor(() => expect(names(map)).toEqual(["North", "South (pale)"]));
    expect(screen.getByText("Not among the last changes")).toBeInTheDocument();

    // This one has changed nothing, so there is nothing to point out.
    await userEvent.click(screen.getByRole("link", { name: /^Office/ }));
    await waitFor(() => expect(names(map)).toEqual(["North", "South"]));

    await userEvent.click(within(map).getByRole("button", { name: "South" }));
    await waitFor(() =>
      expect(screen.queryByRole("link", { name: /^Office/ })).toBeNull(),
    );
  });

  it("does not lead away from a new key", async () => {
    windowOf(100);
    renderAt(`/farms/farm-1/devices/${fendt.id}`, <App />);
    await userEvent.click(
      await screen.findByRole("button", { name: "Replace key" }),
    );
    await userEvent.click(
      within(await screen.findByRole("dialog")).getByRole("button", {
        name: "Replace key",
      }),
    );
    expect(await screen.findByLabelText("API key")).toBeInTheDocument();

    await userEvent.click(await screen.findByRole("button", { name: "North" }));

    expect(screen.getByLabelText("API key")).toHaveValue("AgFieldHub-key");
  });

  it("is not there on a narrower window", async () => {
    windowOf(99);
    renderAt(`/farms/farm-1/devices/${fendt.id}`, <App />);

    expect(
      await screen.findByRole("region", { name: "Last changes" }),
    ).toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: /North/ }),
    ).not.toBeInTheDocument();
    expect(document.querySelector("[data-map-beside]")).toBeNull();
  });
});
