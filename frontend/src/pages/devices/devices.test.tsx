import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { App } from "../../App.tsx";
import { fakeServer, renderAt, testAccount } from "../../test/render.tsx";

const device = {
  id: "0195a1b2-0000-7000-8000-0000000000d1",
  name: "Fendt 724",
  createdAt: "2026-11-17T10:00:00+00:00",
  lastSeenAt: null as string | null,
  revokedAt: null as string | null,
  canDelete: false,
};
const apiKey = "AgFieldHub-3f2b9c1e-8a4d-4f6b-9e2a-7c5d1b0e4a93";

describe("devices", () => {
  it("lists the devices with when they were last seen (DEV-03)", async () => {
    fakeServer((request) =>
      request.path === "/app/api/farms/farm-1/devices"
        ? {
            body: [
              device,
              {
                ...device,
                id: "0195a1b2-0000-7000-8000-0000000000d2",
                name: "Office",
                lastSeenAt: new Date(Date.now() - 5 * 60_000).toISOString(),
              },
            ],
          }
        : { body: { account: testAccount } },
    );

    renderAt("/farms/farm-1/devices", <App />);

    const list = await screen.findByRole("list", { name: "Devices" });
    // The guide for moving from AgShare stays reachable here (UI-08), below the address every device needs.
    expect(
      screen.getByRole("heading", { name: /^Moving from AgShare/ }),
    ).toBeInTheDocument();
    expect(screen.getByLabelText("Server address")).toHaveValue(
      window.location.origin,
    );
    const items = within(list).getAllByRole("listitem");
    expect(items[0]).toHaveTextContent("Fendt 724");
    expect(items[0]).toHaveTextContent("Never connected");
    expect(items[1]).toHaveTextContent("5 minutes ago");
  });

  it("shows a device beside the list, and another one when it is chosen there (DEV-01)", async () => {
    const office = {
      ...device,
      id: "0195a1b2-0000-7000-8000-0000000000d2",
      name: "Office",
      revokedAt: "2026-11-18T10:00:00+00:00",
    };
    fakeServer((request) =>
      request.path === "/app/api/farms/farm-1/devices"
        ? { body: [device, office] }
        : request.path.endsWith("/activity")
          ? { body: [] }
          : { body: { account: testAccount } },
    );
    renderAt(`/farms/farm-1/devices/${device.id}`, <App />);

    const fendt = await screen.findByRole("link", { name: /^Fendt 724/ });
    expect(fendt).toHaveAttribute("aria-current", "page");
    expect(await screen.findByLabelText(/^Name/)).toHaveValue("Fendt 724");
    expect(screen.getByRole("button", { name: "Revoke key" })).toBeVisible();
    expect(
      await screen.findByText("This device has not changed anything yet."),
    ).toBeInTheDocument();

    const other = screen.getByRole("link", { name: /^Office/ });
    expect(other).not.toHaveAttribute("aria-current");
    await userEvent.click(other);

    expect(other).toHaveAttribute("aria-current", "page");
    expect(fendt).not.toHaveAttribute("aria-current");
    expect(screen.getByLabelText(/^Name/)).toHaveValue("Office");
    // A revoked key can be replaced, not revoked again.
    expect(screen.getByRole("button", { name: "Replace key" })).toBeVisible();
    expect(
      screen.queryByRole("button", { name: "Revoke key" }),
    ).not.toBeInTheDocument();
  });

  it("lists the fields a device changed last, each with its shape and leading to it (DEV-06)", async () => {
    const boundary = {
      outer: [
        { lat: 47, lon: 8 },
        { lat: 47, lon: 8.001 },
        { lat: 47.001, lon: 8.001 },
      ],
      holes: [],
    };
    const change = (kind: string, id: string, fieldName: string) => ({
      time: "2026-11-17T10:00:00+00:00",
      kind,
      fieldId: id,
      fieldName,
      deviceId: device.id,
      deviceName: device.name,
      versionNumber: kind === "Deletion" ? null : 3,
    });
    const field = {
      id: "f1",
      name: "Mill Field",
      boundary,
      area: 12_500,
      lastChangedAt: "2026-11-17T10:00:00+00:00",
      openConflicts: 0,
      possibleDuplicates: [],
      openEntries: 0,
    };
    fakeServer((request) => {
      switch (request.path) {
        case "/app/api/farms/farm-1/devices":
          return { body: [device] };
        case "/app/api/farms/farm-1/fields":
          return {
            body: [
              field,
              { ...field, id: "f2", name: "Long Acre", openConflicts: 1 },
              { ...field, id: "f3", name: "Brook", boundary: null },
            ],
          };
        case "/app/api/farms/farm-1/trash":
          return {
            body: [
              {
                id: "f4",
                name: "Old Paddock",
                boundary,
                area: 12_500,
                trashedAt: "2026-11-17T10:00:00+00:00",
                trashedByDeviceId: device.id,
                trashedByDeviceName: device.name,
              },
            ],
          };
        case `/app/api/farms/farm-1/devices/${device.id}/activity`:
          return {
            body: [
              change("Restoration", "f3", "Brook"),
              change("Deletion", "f4", "Old Paddock"),
              change("Conflict", "f2", "Long Acre"),
              change("Upload", "f1", "Mill Field"),
            ],
          };
        default:
          return { body: { account: testAccount } };
      }
    });
    renderAt(`/farms/farm-1/devices/${device.id}`, <App />);

    const changes = await screen.findByRole("region", { name: "Last changes" });
    const rows = await within(changes).findAllByRole("listitem");
    expect(rows.map((row) => row.textContent)).toEqual([
      expect.stringMatching(
        /^BrookNov 17, 2026.*Back from the trash by an upload, version 3$/,
      ),
      expect.stringMatching(/^Old Paddock.*Moved to the trash$/),
      expect.stringMatching(/^Long Acre.*Uploaded with a conflict, version 3$/),
      expect.stringMatching(/^Mill Field.*Uploaded, version 3$/),
    ]);
    expect(
      within(rows[3]).getByRole("link", { name: "Mill Field" }),
    ).toHaveAttribute("href", "/farms/farm-1/fields/f1");
    // As in the lists of fields: an empty frame without a boundary, dashed in the trash, yellow in conflict.
    const shapes = rows.map((row) => row.querySelector("[aria-hidden]"));
    expect(shapes[0]).toHaveAttribute("data-empty");
    expect(shapes[1]).toHaveAttribute("data-trashed");
    expect(shapes[1]).not.toHaveAttribute("data-empty");
    expect(shapes[2]).toHaveAttribute("data-marker", "conflict");
    expect(shapes[3]).not.toHaveAttribute("data-marker");
  });

  it("deletes a device that never sent anything, and leads back to the list (DEV-01)", async () => {
    let deleted = false;
    const office = {
      ...device,
      id: "0195a1b2-0000-7000-8000-0000000000d2",
      name: "Office",
    };
    fakeServer((request) => {
      if (request.method === "DELETE") {
        deleted = request.path === `/app/api/farms/farm-1/devices/${device.id}`;
        return { status: 204 };
      }
      return request.path === "/app/api/farms/farm-1/devices"
        ? {
            body: deleted ? [office] : [{ ...device, canDelete: true }, office],
          }
        : request.path.endsWith("/activity")
          ? { body: [] }
          : { body: { account: testAccount } };
    });
    renderAt(`/farms/farm-1/devices/${device.id}`, <App />);

    await userEvent.click(
      await screen.findByRole("button", { name: "Delete device" }),
    );
    const dialog = await screen.findByRole("dialog");
    expect(dialog).toHaveTextContent("Delete Fendt 724?");
    expect(deleted).toBe(false);
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Delete device" }),
    );

    expect(await screen.findByLabelText("Server address")).toBeInTheDocument();
    expect(deleted).toBe(true);
    expect(screen.queryByText(/Fendt 724/)).not.toBeInTheDocument();
    expect(screen.getByRole("link", { name: /^Office/ })).toBeInTheDocument();
  });

  it("says why a device stays, also when it sent something meanwhile (DEV-01)", async () => {
    let sent = false;
    fakeServer((request) => {
      if (request.method === "DELETE") {
        sent = true;
        return { status: 409, body: { code: "DeviceInHistory" } };
      }
      return request.path === "/app/api/farms/farm-1/devices"
        ? { body: [{ ...device, canDelete: !sent }] }
        : request.path.endsWith("/activity")
          ? { body: [] }
          : { body: { account: testAccount } };
    });
    renderAt(`/farms/farm-1/devices/${device.id}`, <App />);

    await userEvent.click(
      await screen.findByRole("button", { name: "Delete device" }),
    );
    await userEvent.click(
      within(await screen.findByRole("dialog")).getByRole("button", {
        name: "Delete device",
      }),
    );

    expect(
      await screen.findByText(/has uploaded or deleted fields by now/),
    ).toBeInTheDocument();
    expect(
      await screen.findByText(/belongs to the history of your fields/),
    ).toBeInTheDocument();
    await waitFor(() =>
      expect(
        screen.queryByRole("button", { name: "Delete device" }),
      ).not.toBeInTheDocument(),
    );
    expect(screen.getByLabelText(/^Name/)).toHaveValue("Fendt 724");
  });

  it("says when the device of an address does not exist", async () => {
    fakeServer((request) =>
      request.path === "/app/api/farms/farm-1/devices"
        ? { body: [device] }
        : { body: { account: testAccount } },
    );
    renderAt(
      "/farms/farm-1/devices/0195a1b2-0000-7000-8000-00000000dead",
      <App />,
    );

    expect(
      await screen.findByText("This device does not exist."),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("link", { name: /^Fendt 724/ }),
    ).not.toHaveAttribute("aria-current");
  });

  it("guides through the set-up and confirms the first contact (DEV-02, DEV-04)", async () => {
    let contacted = false;
    const requests = fakeServer((request) => {
      if (
        request.method === "POST" &&
        request.path === "/app/api/farms/farm-1/devices"
      ) {
        return { status: 201, body: { device, apiKey } };
      }
      if (request.path === `/app/api/farms/farm-1/devices/${device.id}`) {
        return {
          body: {
            ...device,
            lastSeenAt: contacted ? new Date().toISOString() : null,
          },
        };
      }
      if (request.path === "/app/api/farms/farm-1/devices") {
        return {
          body: requests.some((r) => r.method === "POST")
            ? [
                {
                  ...device,
                  lastSeenAt: contacted ? new Date().toISOString() : null,
                },
              ]
            : [],
        };
      }
      return { body: { account: testAccount } };
    });
    renderAt("/farms/farm-1/devices/new", <App />);

    // The recommendation of one key per device is part of the set-up (DEV-04).
    expect(
      await screen.findByText(
        /separate device for each AgOpenGPS installation/,
      ),
    ).toBeInTheDocument();
    await userEvent.type(screen.getByLabelText(/^Name/), "Fendt 724");
    await userEvent.click(
      screen.getByRole("button", { name: "Create device" }),
    );

    expect(await screen.findByLabelText("API key")).toHaveValue(apiKey);
    // The page is a new one: its title says so and has the focus, and the note about the choice made is gone.
    expect(
      screen.getByRole("heading", { name: "Fendt 724 was created" }),
    ).toHaveFocus();
    expect(
      screen.queryByText(/separate device for each AgOpenGPS installation/),
    ).not.toBeInTheDocument();
    expect(screen.getByLabelText("Server address")).toHaveValue(
      window.location.origin,
    );
    expect(requests.find((r) => r.method === "POST")!.body).toEqual({
      name: "Fendt 724",
    });
    expect(
      screen.getByText(/Waiting for the first contact/),
    ).toBeInTheDocument();

    // The device connects; the page confirms it without being reloaded.
    contacted = true;
    await waitFor(
      () =>
        expect(screen.getByText("Fendt 724 is connected.")).toBeInTheDocument(),
      { timeout: 5000 },
    );
    // The list beside it knows too, and does not take the key away before the user is done.
    const listed = await screen.findByRole("link", { name: /^Fendt 724/ });
    await waitFor(() => expect(listed).not.toHaveTextContent(/Never/));
    expect(listed).toHaveAttribute("aria-disabled", "true");
    await userEvent.click(screen.getByRole("link", { name: "Done" }));
    expect(listed).not.toHaveAttribute("aria-disabled");
  });

  it("replaces the key after asking, and shows the new key on its own (DEV-05)", async () => {
    const seen = "2026-11-17T11:00:00+00:00";
    let contacted = false;
    fakeServer((request) => {
      if (request.path.endsWith("/activity")) {
        return { body: [] };
      }
      if (request.path === `/app/api/farms/farm-1/devices/${device.id}/key`) {
        return { body: { device: { ...device, lastSeenAt: seen }, apiKey } };
      }
      if (request.path === "/app/api/farms/farm-1/devices") {
        return {
          body: [
            { ...device, lastSeenAt: seen },
            {
              ...device,
              id: "0195a1b2-0000-7000-8000-0000000000d2",
              name: "Office",
            },
          ],
        };
      }
      if (request.path === `/app/api/farms/farm-1/devices/${device.id}`) {
        // A later contact can only come from the new key, because the old one stops working.
        return {
          body: {
            ...device,
            lastSeenAt: contacted ? new Date().toISOString() : seen,
          },
        };
      }
      return { body: { account: testAccount } };
    });
    renderAt(`/farms/farm-1/devices/${device.id}`, <App />);

    await userEvent.click(
      await screen.findByRole("button", { name: "Replace key" }),
    );
    const dialog = await screen.findByRole("dialog");
    expect(dialog).toHaveTextContent("The current key stops working at once");
    // The dialog's close button has a name (NFR-09).
    expect(
      within(dialog).getByRole("button", { name: "Close" }),
    ).toBeInTheDocument();
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Replace key" }),
    );

    expect(await screen.findByLabelText("API key")).toHaveValue(apiKey);
    // Nothing else is offered next to the new key, for example revoking it, and the list cannot take it away by accident.
    expect(
      screen.queryByRole("button", { name: "Revoke key" }),
    ).not.toBeInTheDocument();
    const office = screen.getByRole("link", { name: /^Office/ });
    expect(office).toHaveAttribute("aria-disabled", "true");
    await userEvent.click(office);
    expect(screen.getByLabelText("API key")).toHaveValue(apiKey);
    // The earlier contact does not count; the next one does.
    expect(
      screen.getByText(/Waiting for the first contact/),
    ).toBeInTheDocument();
    contacted = true;
    await waitFor(
      () =>
        expect(screen.getByText("Fendt 724 is connected.")).toBeInTheDocument(),
      { timeout: 5000 },
    );

    await userEvent.click(screen.getByRole("button", { name: "Done" }));
    expect(
      await screen.findByRole("button", { name: "Revoke key" }),
    ).toBeInTheDocument();
    expect(
      screen.queryByRole("textbox", { name: "API key" }),
    ).not.toBeInTheDocument();
    expect(office).not.toHaveAttribute("aria-disabled");
  });
});
