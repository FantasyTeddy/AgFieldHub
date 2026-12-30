import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import { App } from "../App.tsx";
import {
  emptyDashboard,
  fakeServer,
  renderAt,
  testAccount,
} from "../test/render.tsx";

const title = "The server cannot be reached.";

/** A server that answers until it is switched off: then with nothing, or with the answer of a reverse proxy. */
function server(off: "nothing" | 502 = "nothing") {
  const state = { on: true, name: "Tractor" };
  fakeServer(({ path }) => {
    switch (path) {
      case "/app/api/farms/farm-1/dashboard":
        return { body: emptyDashboard };
      case "/app/api/farms/farm-1/devices":
        return {
          body: [
            {
              id: "0195a1b2-0000-7000-8000-00000000000a",
              name: state.name,
              keyPrefix: "abc",
              createdAt: "2026-12-01T08:00:00Z",
              lastSeenAt: null,
              revokedAt: null,
              canDelete: false,
            },
          ],
        };
      case "/app/api/farms/farm-1/trash":
        return { body: [] };
      default:
        return { body: { account: testAccount } };
    }
  });
  const answer = globalThis.fetch;
  vi.stubGlobal("fetch", async (request: Request) => {
    if (state.on) {
      return answer(request);
    }
    if (off === "nothing") {
      throw new TypeError("Failed to fetch");
    }
    return new Response("<html>Bad gateway</html>", { status: off });
  });
  return { state };
}

describe("a server that cannot be reached", () => {
  it.each(["nothing", 502] as const)(
    "is said once above the page, which stays, until it is back (%s)",
    async (off) => {
      const { state } = server(off);
      renderAt("/farms/farm-1/devices", <App />);
      await screen.findByText("Tractor");
      expect(screen.queryByText(title)).not.toBeInTheDocument();

      state.on = false;
      window.dispatchEvent(new Event("visibilitychange"));
      await screen.findByText(title, {}, { timeout: 4000 });
      const note = screen
        .getAllByRole("alert")
        .find((alert) => alert.textContent.includes(title))!;
      expect(note).toHaveTextContent(/Last answer: today, \d/);
      expect(screen.getByText("Tractor")).toBeInTheDocument();

      // Trying without success keeps it.
      const again = within(note).getByRole("button", { name: "Try again" });
      await userEvent.click(again);
      await waitFor(() => expect(again).not.toHaveAttribute("data-loading"), {
        timeout: 4000,
      });
      expect(screen.getByText(title)).toBeInTheDocument();

      state.on = true;
      state.name = "New tractor";
      await userEvent.click(again);
      await waitFor(() =>
        expect(screen.queryByText(title)).not.toBeInTheDocument(),
      );
      // What changed meanwhile is shown.
      expect(await screen.findByText("New tractor")).toBeInTheDocument();
    },
    15_000,
  );

  it("is not said for an error the server itself answers", async () => {
    fakeServer(({ path }) =>
      path === "/app/api/farms/farm-1/dashboard"
        ? { status: 500 }
        : { body: { account: testAccount } },
    );
    renderAt("/", <App />);
    const alert = await screen.findByRole("alert", {}, { timeout: 4000 });
    expect(alert).toHaveTextContent("Something went wrong");
    expect(screen.queryByText(title)).not.toBeInTheDocument();
  });

  it.each(["/", "/farms/farm-1/fields/trash"])(
    "keeps what %s shows",
    async (path) => {
      const { state } = server();
      renderAt(path, <App />);
      const heading = await screen.findByRole("heading", { level: 1 });
      const text = heading.textContent;
      expect(text).not.toBe("");

      state.on = false;
      window.dispatchEvent(new Event("visibilitychange"));
      await screen.findByText(title, {}, { timeout: 4000 });
      // Also once every request of the page has failed.
      await new Promise((resolve) => setTimeout(resolve, 1500));
      expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent(text);
    },
    15_000,
  );

  it("starts a page that could not be loaded once the server is back", async () => {
    const { state } = server();
    renderAt("/", <App />);
    const navigation = await screen.findByRole("navigation");
    await screen.findByRole("heading", { level: 1 });

    state.on = false;
    await userEvent.click(
      within(navigation).getByRole("link", { name: "Devices" }),
    );
    await screen.findByText(title, {}, { timeout: 4000 });
    // Said once, and not again in place of the page.
    await waitFor(() =>
      expect(screen.getAllByText(/cannot be reached/)).toHaveLength(1),
    );
    expect(screen.queryByText("Tractor")).not.toBeInTheDocument();

    state.on = true;
    await userEvent.click(screen.getByRole("button", { name: "Try again" }));
    expect(await screen.findByText("Tractor")).toBeInTheDocument();
    expect(screen.queryByText(title)).not.toBeInTheDocument();
  }, 15_000);

  it("does not make an invitation look expired", async () => {
    fakeServer(({ path }) => {
      if (path.includes("invitation")) {
        throw new TypeError("Failed to fetch");
      }
      return { body: { account: null } };
    });
    renderAt("/invitation#token=abc", <App />);
    const alert = await screen.findByRole("alert", {}, { timeout: 4000 });
    expect(alert).toHaveTextContent(title);
    expect(screen.queryByText(/expired/)).not.toBeInTheDocument();
  });
});
