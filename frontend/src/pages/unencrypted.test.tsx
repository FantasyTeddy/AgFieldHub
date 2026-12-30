import { screen } from "@testing-library/react";
import { afterEach, describe, expect, it } from "vitest";
import { App } from "../App.tsx";
import { fakeServer, renderAt, testAccount } from "../test/render.tsx";

// Provided by vitest's jsdom environment.
declare const jsdom: { reconfigure(options: { url: string }): void };
const original = window.location.href;

function openLogin(address: string) {
  jsdom.reconfigure({ url: address });
  fakeServer(() => ({ body: { account: null } }));
  renderAt("/", <App />);
  return screen.findByRole("button", { name: "Log in" });
}

async function openDevices(address: string) {
  jsdom.reconfigure({ url: address });
  fakeServer((request) =>
    request.path === "/app/api/farms/farm-1/devices"
      ? { body: [] }
      : request.path === "/app/api/farms/farm-1/fields"
        ? { body: [] }
        : { body: { account: testAccount } },
  );
  renderAt("/farms/farm-1/devices", <App />);
  expect(await screen.findByLabelText("Server address")).toHaveValue(
    new URL(address).origin,
  );
}

describe("unencrypted connections (OPS-07)", () => {
  afterEach(() => jsdom.reconfigure({ url: original }));

  it("are a calm note beside the server address in the own network", async () => {
    await openDevices("http://192.168.1.10:5080/");

    expect(screen.getByRole("note")).toHaveTextContent(
      "This connection is not encryptedPasswords and device keys can be read by others in the same network. At home that is usually fine.",
    );
  });

  it("are a warning beside the server address over the internet", async () => {
    await openDevices("http://fields.example.com/");

    expect(screen.getByRole("note")).toHaveTextContent(
      "Anyone between you and the server can read your password and the keys of your devices",
    );
  });

  it("are a warning on the login page over the internet", async () => {
    await openLogin("http://fields.example.com/");

    expect(screen.getByRole("note")).toHaveTextContent(
      "This connection is not encrypted. Others can read your password.",
    );
  });

  it("are not mentioned on the login page in the own network", async () => {
    await openLogin("http://192.168.1.10:5080/");

    expect(screen.queryByRole("note")).not.toBeInTheDocument();
  });

  describe.each([
    ["first start", "/", { setupRequired: true }],
    ["sign-up", "/sign-up", { registrationOpen: true }],
    ["invitation", "/invitation#token=x", {}],
    ["password reset", "/reset-password#user=x&token=y", {}],
    ["confirmation", "/confirm-email#user=x&token=y", {}],
  ])("on the page for the %s", (_, path, session) => {
    async function open(address: string) {
      jsdom.reconfigure({ url: address });
      fakeServer((request) =>
        request.path === "/app/api/session"
          ? { body: { account: null, ...session } }
          : { body: { email: "invited@example.com" } },
      );
      renderAt(path, <App />);
      await screen.findByLabelText(/password/i, { selector: "input" });
    }

    it("are a warning over the internet", async () => {
      await open("http://fields.example.com/");

      expect(screen.getByRole("note")).toHaveTextContent(
        "This connection is not encrypted. Others can read your password.",
      );
    });

    it("are not mentioned in the own network", async () => {
      await open("http://192.168.1.10:5080/");

      expect(screen.queryByRole("note")).not.toBeInTheDocument();
    });
  });

  it("are not mentioned with HTTPS", async () => {
    await openDevices("https://fields.example.com/");

    expect(screen.queryByRole("note")).not.toBeInTheDocument();
  });
});
