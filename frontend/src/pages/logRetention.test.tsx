import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { App } from "../App.tsx";
import {
  fakeServer,
  renderAt,
  serverTabAnswer,
  testAccount,
} from "../test/render.tsx";

function server(response: { status: number; body?: object }) {
  return fakeServer((request) => {
    if (request.path === "/app/api/admin/settings/log-retention") {
      return response;
    }
    if (request.path === "/app/api/admin/settings") {
      return {
        body: {
          registrationOpen: false,
          emailConfigured: false,
          email: null,
          serverAddress: "https://hub.example.com",
          logRetentionDays: 7,
        },
      };
    }
    if (request.path === "/app/api/admin/backups") {
      return { body: { problem: "None" } };
    }
    return (
      serverTabAnswer(request) ?? {
        body: { account: { ...testAccount, isAdmin: true } },
      }
    );
  });
}

describe("log retention (NFR-12)", () => {
  it("shows the period on the Server tab and saves a new one", async () => {
    const requests = server({ status: 204 });
    renderAt("/admin?tab=server", <App />);

    const input = await screen.findByRole("textbox", {
      name: "Keep log files for",
    });
    expect(input).toHaveValue("7 days");
    expect(screen.getByRole("button", { name: "Save period" })).toBeDisabled();

    await userEvent.clear(input);
    await userEvent.type(input, "14");
    await userEvent.click(screen.getByRole("button", { name: "Save period" }));

    expect(await screen.findByText("Saved.")).toBeInTheDocument();
    expect(
      requests.find(
        (request) => request.path === "/app/api/admin/settings/log-retention",
      )?.body,
    ).toEqual({ days: 14 });
  });

  it("says which periods are possible", async () => {
    server({ status: 400, body: { code: "InvalidLogRetention" } });
    renderAt("/admin?tab=server", <App />);

    const input = await screen.findByRole("textbox", {
      name: "Keep log files for",
    });
    await userEvent.clear(input);
    await userEvent.type(input, "45");
    await userEvent.click(screen.getByRole("button", { name: "Save period" }));

    expect(
      await screen.findByText("Choose from 1 to 30 days."),
    ).toBeInTheDocument();
  });
});
