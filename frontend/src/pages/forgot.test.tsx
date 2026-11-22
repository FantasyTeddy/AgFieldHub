import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { App } from "../App.tsx";
import { fakeServer, renderAt } from "../test/render.tsx";

describe("forgotten password (ACC-05)", () => {
  it("is offered on the login page only with email set up", async () => {
    fakeServer(() => ({
      body: { account: null, passwordResetByEmail: false },
    }));
    const { unmount } = renderAt("/", <App />);
    await screen.findByRole("button", { name: "Log in" });
    expect(
      screen.queryByRole("link", { name: "Forgot your password?" }),
    ).not.toBeInTheDocument();
    unmount();

    fakeServer(() => ({ body: { account: null, passwordResetByEmail: true } }));
    renderAt("/", <App />);
    expect(
      await screen.findByRole("link", { name: "Forgot your password?" }),
    ).toHaveAttribute("href", "/forgot-password");
  });

  it("asks for the address and says a link is on its way, whatever the address", async () => {
    const requests = fakeServer((request) =>
      request.path === "/app/api/password-reset/request"
        ? { status: 204 }
        : { body: { account: null, passwordResetByEmail: true } },
    );
    renderAt("/forgot-password", <App />);

    await userEvent.type(
      await screen.findByLabelText(/Email address/),
      "farmer@example.com",
    );
    await userEvent.click(screen.getByRole("button", { name: "Send link" }));

    expect(
      await screen.findByText(/If an account with this address exists/),
    ).toBeInTheDocument();
    expect(
      requests.find(
        (request) => request.path === "/app/api/password-reset/request",
      )?.body,
    ).toEqual({ email: "farmer@example.com", language: "en" });
  });
});
