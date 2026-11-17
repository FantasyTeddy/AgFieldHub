import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { App } from "../App.tsx";
import { fakeServer, renderAt, testAccount } from "../test/render.tsx";

describe("settings", () => {
  it("keeps a language the user has not chosen unchosen when other settings change (LANG-01)", async () => {
    const account = { ...testAccount, language: null };
    const requests = fakeServer((request) =>
      request.method === "PUT"
        ? {
            body: {
              ...account,
              unitSystem: "Imperial",
            },
          }
        : { body: { account } },
    );
    renderAt("/settings", <App />);

    await userEvent.click(await screen.findByLabelText(/Imperial/));

    await waitFor(() =>
      expect(requests.find((r) => r.method === "PUT")?.body).toEqual({
        language: null,
        unitSystem: "Imperial",
        colorScheme: "Auto",
      }),
    );
  });

  it("stays logged in and shows the problem when logging out fails", async () => {
    fakeServer((request) =>
      request.method === "DELETE"
        ? { status: 500 }
        : { body: { account: testAccount } },
    );
    renderAt("/settings", <App />);

    await userEvent.click(
      await screen.findByRole("button", { name: "Log out" }),
    );

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Something went wrong.",
    );
    expect(
      screen.getByRole("heading", { level: 1, name: "Settings" }),
    ).toBeInTheDocument();
  });
});
