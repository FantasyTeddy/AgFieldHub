import { screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { App } from "../App.tsx";
import {
  emptyDashboard,
  fakeServer,
  renderAt,
  testAccount,
} from "../test/render.tsx";

const userId = "0195a1b2-0000-7000-8000-000000000003";

describe("confirming a signed-up address (ACC-02)", () => {
  it("confirms with the account and token after # and opens the dashboard", async () => {
    let account: typeof testAccount | null = null;
    const requests = fakeServer((request) => {
      if (request.path === "/app/api/registration/confirm") {
        account = testAccount;
        return { body: { account } };
      }
      if (request.path === "/app/api/fields") {
        return { body: [] };
      }
      if (request.path === "/app/api/dashboard") {
        return { body: emptyDashboard };
      }
      return { body: { account } };
    });
    renderAt(`/confirm-email#user=${userId}&token=abc-123`, <App />);

    expect(
      await screen.findByRole("heading", { level: 1, name: "Dashboard" }),
    ).toBeInTheDocument();
    const confirms = requests.filter(
      (request) => request.path === "/app/api/registration/confirm",
    );
    expect(confirms).toHaveLength(1);
    expect(confirms[0].body).toEqual({ userId, token: "abc-123" });
  });

  it("says when the link does not work", async () => {
    fakeServer((request) =>
      request.path === "/app/api/registration/confirm"
        ? { status: 400, body: { code: "InvalidLink" } }
        : { body: { account: null } },
    );
    renderAt(`/confirm-email#user=${userId}&token=used`, <App />);

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "This link has expired or was already used.",
    );
    expect(
      screen.getByRole("link", { name: "Go to the login page" }),
    ).toHaveAttribute("href", "/");
  });

  it("says so for a link without its token, without asking the server", async () => {
    const requests = fakeServer(() => ({ body: { account: null } }));
    renderAt("/confirm-email", <App />);

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "This link has expired or was already used.",
    );
    expect(
      requests.some(
        (request) => request.path === "/app/api/registration/confirm",
      ),
    ).toBe(false);
  });
});
