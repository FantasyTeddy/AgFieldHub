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
};
const apiKey = "AgFieldHub-3f2b9c1e-8a4d-4f6b-9e2a-7c5d1b0e4a93";

describe("devices", () => {
  it("lists the devices with when they were last seen (DEV-03)", async () => {
    fakeServer((request) =>
      request.path === "/app/api/devices"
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

    renderAt("/devices", <App />);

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
    expect(items[1]).toHaveTextContent("Last seen 5 minutes ago");
  });

  it("folds the guide for moving from AgShare once there are fields (UI-08)", async () => {
    let fields: object[] = [];
    const requests = fakeServer((request) =>
      request.path === "/app/api/devices"
        ? { body: [device] }
        : request.path === "/app/api/fields"
          ? { body: fields }
          : { body: { account: testAccount } },
    );

    // Without fields the move is still ahead: the guide is open.
    const first = renderAt("/devices", <App />);
    const guide = await screen.findByRole("button", {
      name: /^Moving from AgShare/,
    });
    await waitFor(() => expect(guide).toHaveAttribute("aria-expanded", "true"));
    expect(screen.getByText(/^Upload its fields/)).toBeVisible();
    await userEvent.click(guide);
    expect(guide).toHaveAttribute("aria-expanded", "false");
    expect(screen.queryByText(/^Upload its fields/)).not.toBeInTheDocument();
    first.unmount();

    // With fields it is folded, and opens on request.
    fields = [{ id: "f1" }];
    requests.length = 0;
    renderAt("/devices", <App />);
    const folded = await screen.findByRole("button", {
      name: /^Moving from AgShare/,
    });
    // Only once the fields have arrived is it decided.
    await waitFor(() =>
      expect(requests.some((r) => r.path === "/app/api/fields")).toBe(true),
    );
    await new Promise((resolve) => setTimeout(resolve, 50));
    expect(folded).toHaveAttribute("aria-expanded", "false");
    expect(screen.queryByText(/^Upload its fields/)).not.toBeInTheDocument();
    await userEvent.click(folded);
    expect(screen.getByText(/^Upload its fields/)).toBeVisible();
  });

  it("opens a device inside the list, one at a time (DEV-01)", async () => {
    const office = {
      ...device,
      id: "0195a1b2-0000-7000-8000-0000000000d2",
      name: "Office",
      revokedAt: "2026-11-18T10:00:00+00:00",
    };
    fakeServer((request) =>
      request.path === "/app/api/devices"
        ? { body: [device, office] }
        : { body: { account: testAccount } },
    );
    // The address of a device shows the list with that device open.
    renderAt(`/devices/${device.id}`, <App />);

    const fendt = await screen.findByRole("button", { name: /^Fendt 724/ });
    expect(fendt).toHaveAttribute("aria-expanded", "true");
    expect(screen.getByLabelText(/^Name/)).toHaveValue("Fendt 724");
    expect(screen.getByRole("button", { name: "Revoke key" })).toBeVisible();

    const other = screen.getByRole("button", { name: /^Office/ });
    expect(other).toHaveAttribute("aria-expanded", "false");
    await userEvent.click(other);

    expect(other).toHaveAttribute("aria-expanded", "true");
    expect(fendt).toHaveAttribute("aria-expanded", "false");
    expect(screen.getByLabelText(/^Name/)).toHaveValue("Office");
    // A revoked key can be replaced, not revoked again.
    expect(screen.getByRole("button", { name: "Replace key" })).toBeVisible();
    expect(
      screen.queryByRole("button", { name: "Revoke key" }),
    ).not.toBeInTheDocument();

    await userEvent.click(other);
    expect(other).toHaveAttribute("aria-expanded", "false");
    expect(screen.queryByLabelText(/^Name/)).not.toBeInTheDocument();
  });

  it("says when the device of an address does not exist", async () => {
    fakeServer((request) =>
      request.path === "/app/api/devices"
        ? { body: [device] }
        : { body: { account: testAccount } },
    );
    renderAt("/devices/0195a1b2-0000-7000-8000-00000000dead", <App />);

    expect(
      await screen.findByText("This device does not exist."),
    ).toBeInTheDocument();
    expect(screen.getByRole("button", { name: /^Fendt 724/ })).toHaveAttribute(
      "aria-expanded",
      "false",
    );
  });

  it("guides through the set-up and confirms the first contact (DEV-02, DEV-04)", async () => {
    let contacted = false;
    const requests = fakeServer((request) => {
      if (request.method === "POST" && request.path === "/app/api/devices") {
        return { status: 201, body: { device, apiKey } };
      }
      if (request.path === `/app/api/devices/${device.id}`) {
        return {
          body: {
            ...device,
            lastSeenAt: contacted ? new Date().toISOString() : null,
          },
        };
      }
      return { body: { account: testAccount } };
    });
    renderAt("/devices/new", <App />);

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
  });

  it("replaces the key after asking, and shows the new key on its own (DEV-05)", async () => {
    const seen = "2026-11-17T11:00:00+00:00";
    let contacted = false;
    fakeServer((request) => {
      if (request.path === `/app/api/devices/${device.id}/key`) {
        return { body: { device: { ...device, lastSeenAt: seen }, apiKey } };
      }
      if (request.path === "/app/api/devices") {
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
      if (request.path === `/app/api/devices/${device.id}`) {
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
    renderAt(`/devices/${device.id}`, <App />);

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
    // Nothing else is offered next to the new key, for example revoking it, and no row closes it by accident.
    expect(
      screen.queryByRole("button", { name: "Revoke key" }),
    ).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: /^Fendt 724/ })).toBeDisabled();
    expect(screen.getByRole("button", { name: /^Office/ })).toBeDisabled();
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
    expect(screen.queryByLabelText("API key")).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: /^Office/ })).toBeEnabled();
  });
});
