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
      if (request.path === "/app/api/fields") {
        return { body: [] };
      }
      if (request.path === "/app/api/dashboard") {
        return { body: emptyDashboard };
      }
      return { body: { account } };
    });
    renderAt("/", <App />);

    await submitLogin();

    expect(
      await screen.findByRole("heading", { level: 1, name: "Dashboard" }),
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
