import { focusManager } from "@tanstack/react-query";
import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { App } from "../App.tsx";
import {
  emptyDashboard,
  fakeServer,
  renderAt,
  testAccount,
} from "../test/render.tsx";

const unnamed = { ...testAccount, name: null };

/** A server on which the account gets its name. It refuses everything else before, as the real one does. */
function serverAsking(siteTexts = {}) {
  let account: object | null = unnamed;
  return fakeServer(
    ({ method, path, body }) => {
      if (path === "/app/api/session" && method === "GET") {
        return { body: { account } };
      }
      if (path === "/app/api/session") {
        account = null;
        return { status: 204 };
      }
      if (path === "/app/api/account/name") {
        const name: unknown = Object(body).name;
        if (name === "") {
          return { status: 400, body: { code: "InvalidName" } };
        }
        account = { ...testAccount, name };
        return { body: account };
      }
      if (path.startsWith("/app/api/site-texts")) {
        return { body: { texts: { en: "Our policy" }, serverLanguage: "en" } };
      }
      return account === unnamed
        ? { status: 403, body: { code: "NameRequired" } }
        : {
            body:
              path === "/app/api/farms/farm-1/devices" ? [] : emptyDashboard,
          };
    },
    { siteTexts },
  );
}

describe("names of people (FRM-07)", () => {
  it.each(["/farms/farm-1/devices", "/settings", "/admin"])(
    "asks an account without a name for it at %s, and then opens that page",
    async (path) => {
      const requests = serverAsking();
      renderAt(path, <App />);

      expect(
        await screen.findByRole("heading", {
          level: 1,
          name: "What is your name?",
        }),
      ).toBeInTheDocument();
      expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
      expect(screen.queryByRole("navigation")).not.toBeInTheDocument();
      expect(
        requests.filter(
          ({ path: asked }) =>
            asked !== "/app/api/session" && asked !== "/app/api/site-texts",
        ),
      ).toEqual([]);

      await userEvent.click(screen.getByRole("button", { name: "Continue" }));
      const input = screen.getByRole("textbox", { name: /Your name/ });
      expect(await screen.findByText("Enter a name.")).toBeInTheDocument();
      expect(input).toBeInvalid();

      await userEvent.type(input, "Anna Miller");
      await userEvent.click(screen.getByRole("button", { name: "Continue" }));

      expect(
        path === "/farms/farm-1/devices"
          ? await screen.findByRole("heading", { level: 1, name: "Devices" })
          : await screen.findByRole("dialog"),
      ).toBeInTheDocument();
    },
  );

  it("notices on return to the tab that the name was entered in another one", async () => {
    serverAsking();
    renderAt("/farms/farm-1/devices", <App />);
    await screen.findByRole("heading", { name: "What is your name?" });
    await fetch(
      new Request("http://localhost/app/api/account/name", {
        method: "PUT",
        body: JSON.stringify({ name: "Anna Miller" }),
      }),
    );

    focusManager.setFocused(false);
    focusManager.setFocused(true);

    expect(
      await screen.findByRole("heading", { level: 1, name: "Devices" }),
    ).toBeInTheDocument();
    focusManager.setFocused(undefined);
  });

  it("lets the person log out instead", async () => {
    serverAsking();
    renderAt("/", <App />);

    expect(
      await screen.findByText(/Logged in as farmer@example.com/),
    ).toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Log out" }));

    expect(
      await screen.findByRole("heading", { name: "Log in" }),
    ).toBeInTheDocument();
  });

  it("keeps the privacy policy readable before the name is entered", async () => {
    serverAsking({ privacyPolicy: true });
    renderAt("/", <App />);

    await userEvent.click(
      await screen.findByRole("link", { name: "Privacy policy" }),
    );

    expect(
      await screen.findByRole("heading", { level: 1, name: "Privacy policy" }),
    ).toBeInTheDocument();
    expect(await screen.findByText("Our policy")).toBeInTheDocument();
  });

  it("changes the name in the settings, without a password", async () => {
    const requests = fakeServer(({ method, body }) =>
      method === "PUT"
        ? { body: { ...testAccount, ...Object(body) } }
        : { body: { account: testAccount } },
    );
    renderAt("/settings", <App />);

    const section = within(await screen.findByRole("group", { name: "Name" }));
    const input = section.getByRole("textbox", { name: /Your name/ });
    expect(input).toHaveValue("Alex Farmer");
    await userEvent.clear(input);
    await userEvent.type(input, "Alex Field");
    await userEvent.click(section.getByRole("button", { name: "Change name" }));

    expect(await section.findByText("Name changed.")).toBeInTheDocument();
    expect(requests.find(({ method }) => method === "PUT")).toMatchObject({
      path: "/app/api/account/name",
      body: { name: "Alex Field" },
    });
  });

  it("names other members in the activity and says “You” for the user", async () => {
    const entry = (person: object, kind = "VersionRestored") => ({
      time: new Date().toISOString(),
      kind,
      fieldId: "f1",
      fieldName: "North",
      deviceId: null,
      deviceName: null,
      person,
      versionNumber: 4,
    });
    fakeServer(({ path }) =>
      path === "/app/api/farms/farm-1/dashboard"
        ? {
            body: {
              ...emptyDashboard,
              fieldCount: 1,
              activity: [
                entry({ name: "Alex Farmer", isYou: true }),
                entry({ name: "Anna Miller", isYou: false }),
                entry({ name: null, isYou: false }, "Deletion"),
              ],
            },
          }
        : { body: { account: testAccount } },
    );
    renderAt("/", <App />);

    const items = within(
      await screen.findByRole("region", { name: "Activity" }),
    ).getAllByRole("listitem");
    const texts = items.map((item) => item.textContent).join("\n");
    expect(texts).toContain("You restored an earlier version, as version 4");
    expect(texts).toContain(
      "Earlier version restored by Anna Miller, as version 4",
    );
    expect(texts).toContain("Moved to the trash by a deleted account");
  });
});
