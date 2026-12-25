import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { App } from "../App.tsx";
import {
  fakeServer,
  renderAt,
  serverTabAnswer,
  testAccount,
} from "../test/render.tsx";

function server(answer: { status: number; body?: object }) {
  let stored = "en";
  return fakeServer((request) => {
    if (request.path === "/app/api/admin/settings/server-language") {
      stored = answer.status === 204 ? "de" : stored;
      return answer;
    }
    if (request.path === "/app/api/admin/settings") {
      return {
        body: { email: null, serverLanguage: stored, logRetentionDays: 7 },
      };
    }
    return (
      serverTabAnswer(request) ?? {
        body: { account: { ...testAccount, isAdmin: true } },
      }
    );
  });
}

const select = () =>
  screen.findByRole("combobox", { name: "Main language of this server" });

describe("the main language of the server (ACC-07)", () => {
  it("is changed on the Server tab", async () => {
    const requests = server({ status: 204 });
    renderAt("/admin?tab=server", <App />);
    expect(await select()).toHaveValue("en");

    await userEvent.selectOptions(await select(), "Deutsch");

    expect(
      await screen.findByText("Server language saved."),
    ).toBeInTheDocument();
    expect(await select()).toHaveFocus();
    await waitFor(async () => expect(await select()).toHaveValue("de"));
    expect(requests.find((request) => request.method === "PUT")?.body).toEqual({
      language: "de",
    });
  });

  it("stays as it was when it could not be saved", async () => {
    server({ status: 500 });
    renderAt("/admin?tab=server", <App />);

    await userEvent.selectOptions(await select(), "Deutsch");

    await waitFor(async () => expect(await select()).toBeInvalid());
    expect(await select()).toHaveValue("en");
  });
});
