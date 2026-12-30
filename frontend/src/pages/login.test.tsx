import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { App } from "../App.tsx";
import {
  emptyDashboard,
  fakeServer,
  renderAt,
  testAccount,
} from "../test/render.tsx";

async function submitLogin() {
  await userEvent.type(
    await screen.findByLabelText(/Email address/),
    testAccount.email,
  );
  await userEvent.type(screen.getByLabelText(/Password/), "a long password");
  await userEvent.click(screen.getByRole("button", { name: "Log in" }));
}

describe("login", () => {
  it("says how long to wait after too many failed attempts (NFR-10)", async () => {
    fakeServer((request) =>
      request.method === "POST"
        ? {
            status: 429,
            body: { code: "TooManyAttempts", retryAfterSeconds: 8 },
          }
        : { body: { account: null } },
    );
    renderAt("/", <App />);

    await submitLogin();

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Too many failed attempts. Try again in 8 seconds.",
    );
  });

  it("says that a disabled account is disabled (ACC-07)", async () => {
    fakeServer((request) =>
      request.method === "POST"
        ? { status: 403, body: { code: "AccountDisabled" } }
        : { body: { account: null } },
    );
    renderAt("/", <App />);

    await submitLogin();

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "This account is disabled. Ask the person who runs the server to enable it again.",
    );
  });

  it("says that the address is not confirmed yet and sends the link again (ACC-02)", async () => {
    const requests = fakeServer((request) => {
      if (request.path === "/app/api/session" && request.method === "POST") {
        return { status: 403, body: { code: "EmailNotConfirmed" } };
      }
      if (request.path === "/app/api/registration/confirmation") {
        return { status: 204 };
      }
      return { body: { account: null } };
    });
    renderAt("/", <App />);

    await submitLogin();

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "The address of this account is not confirmed yet. Open the link in the email AgFieldHub sent you.",
    );
    await userEvent.click(
      screen.getByRole("button", { name: "Send the link again" }),
    );
    expect(
      await screen.findByText(
        "If the account still waits for its confirmation, a new link is on its way.",
      ),
    ).toBeInTheDocument();
    expect(
      requests.find(
        (request) => request.path === "/app/api/registration/confirmation",
      )?.body,
    ).toEqual({ email: testAccount.email, language: "en" });
  });

  it("offers to send the link again only for an unconfirmed address", async () => {
    fakeServer((request) =>
      request.method === "POST"
        ? { status: 403, body: { code: "AccountDisabled" } }
        : { body: { account: null } },
    );
    renderAt("/", <App />);

    await submitLogin();

    await screen.findByRole("alert");
    expect(
      screen.queryByRole("button", { name: "Send the link again" }),
    ).not.toBeInTheDocument();
  });

  it("logs in with a new antiforgery token when the old one belonged to an ended session", async () => {
    let posts = 0;
    let account: typeof testAccount | null = null;
    const requests = fakeServer((request) => {
      if (request.method === "POST") {
        posts++;
        if (posts === 1) {
          return { status: 400, body: { code: "Antiforgery" } };
        }
        account = testAccount;
      }
      if (request.path === "/app/api/farms/farm-1/fields") {
        return { body: [] };
      }
      if (request.path === "/app/api/farms/farm-1/dashboard") {
        return { body: emptyDashboard };
      }
      return { body: { account } };
    });
    renderAt("/", <App />);

    await submitLogin();

    expect(
      await screen.findByRole("heading", {
        level: 1,
        name: "Connect your first tractor",
      }),
    ).toBeInTheDocument();
    // Between the two attempts, the session was fetched again for a new token.
    const order = requests.map(
      (request) => `${request.method} ${request.path}`,
    );
    const first = order.indexOf("POST /app/api/session");
    const second = order.lastIndexOf("POST /app/api/session");
    expect(second).toBeGreaterThan(first);
    expect(order.slice(first, second)).toContain("GET /app/api/session");
  });
});
