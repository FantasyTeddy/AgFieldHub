import { readFileSync } from "node:fs";
import { join } from "node:path";
import type { Page } from "@playwright/test";
import { expect, test, type Texts } from "./fixtures.ts";
import { startFreshServer, type FreshServer } from "./freshServer.ts";

const adminPassword = "a long and uncommon admin password";

async function fillAdmin(page: Page, texts: Texts) {
  await page.getByRole("textbox", { name: texts.name.label }).fill("Ann Admin");
  await page
    .getByRole("textbox", { name: texts.setup.email, exact: true })
    .fill("admin@example.com");
  await page
    .getByRole("textbox", { name: texts.setup.password, exact: true })
    .fill(adminPassword);
}

test.describe("first start (ACC-01)", () => {
  let server: FreshServer;

  test.beforeEach(async () => {
    server = await startFreshServer();
  });

  test.afterEach(() => {
    server.process.kill();
  });

  test.describe("on the server itself", () => {
    // No forwarding header: the browser is on the same computer as the server.
    test.use({ extraHTTPHeaders: {} });

    test("the code is needed here too, and the admin can log in later", async ({
      page,
      texts,
    }) => {
      await page.goto(server.url);

      await expect(
        page.getByRole("heading", { level: 1, name: texts.setup.title }),
      ).toBeVisible();
      await fillAdmin(page, texts);
      await page.getByRole("button", { name: texts.setup.submit }).click();
      await expect(page.getByRole("alert")).toHaveText(
        texts.errors.WrongSetupCode,
      );
      await page
        .getByRole("textbox", { name: texts.setup.code })
        .fill(
          readFileSync(
            join(server.dataFolder, "setup-code.txt"),
            "utf8",
          ).trim(),
        );
      await page.getByRole("button", { name: texts.setup.submit }).click();

      await expect(
        page.getByRole("heading", {
          level: 1,
          name: texts.dashboard.welcome.title,
        }),
      ).toBeVisible();

      // After a reload, the server is set up: the login page, no set-up page.
      await page.context().clearCookies();
      await page.goto(server.url);
      await expect(
        page.getByRole("heading", { level: 1, name: texts.login.title }),
      ).toBeVisible();
    });
  });

  test("from another computer, the set-up code from the data folder is needed", async ({
    page,
    texts,
  }) => {
    // The fixture sends a forwarding header with another client address, as a reverse proxy would.
    await page.goto(server.url);
    await fillAdmin(page, texts);
    const code = page.getByRole("textbox", { name: texts.setup.code });
    await expect(code).toBeVisible();

    await code.fill("AAAA-AAAA-AAAA-AAAA");
    await page.getByRole("button", { name: texts.setup.submit }).click();
    await expect(page.getByRole("alert")).toHaveText(
      texts.errors.WrongSetupCode,
    );

    await code.fill(
      readFileSync(join(server.dataFolder, "setup-code.txt"), "utf8").trim(),
    );
    await page.getByRole("button", { name: texts.setup.submit }).click();
    await expect(
      page.getByRole("heading", {
        level: 1,
        name: texts.dashboard.welcome.title,
      }),
    ).toBeVisible();
  });
});
