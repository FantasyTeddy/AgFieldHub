import { spawn, type ChildProcess } from "node:child_process";
import { mkdtempSync, readFileSync } from "node:fs";
import { createServer } from "node:net";
import { tmpdir } from "node:os";
import { join } from "node:path";
import type { Page } from "@playwright/test";
import { expect, test, type Texts } from "./fixtures.ts";

/** A server of its own with an empty data folder: the first start happens only once per data folder. */
interface FreshServer {
  url: string;
  dataFolder: string;
  process: ChildProcess;
}

async function freePort(): Promise<number> {
  return new Promise((resolve, reject) => {
    const server = createServer();
    server.once("error", reject);
    server.listen(0, "127.0.0.1", () => {
      const address = server.address();
      server.close(() =>
        typeof address === "object" && address !== null
          ? resolve(address.port)
          : reject(new Error("No port")),
      );
    });
  });
}

async function startFreshServer(): Promise<FreshServer> {
  const url = `http://127.0.0.1:${await freePort()}`;
  const dataFolder = mkdtempSync(join(tmpdir(), "agfieldhub-e2e-setup-"));
  const child = spawn("dotnet", ["../../artifacts/host/AgFieldHub.Host.dll"], {
    env: {
      ...process.env,
      ASPNETCORE_URLS: url,
      AgFieldHub__DataFolder: dataFolder,
    },
    stdio: "ignore",
  });
  for (let attempt = 0; attempt < 120; attempt++) {
    try {
      if ((await fetch(`${url}/app/api/session`)).ok) {
        return { url, dataFolder, process: child };
      }
    } catch {
      // Not listening yet.
    }
    await new Promise((resolve) => setTimeout(resolve, 250));
  }
  child.kill();
  throw new Error(`The server at ${url} did not start.`);
}

const adminPassword = "a long and uncommon admin password";

async function fillAdmin(page: Page, texts: Texts) {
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

    test("the admin account is created without a code and can log in later", async ({
      page,
      texts,
    }) => {
      await page.goto(server.url);

      await expect(
        page.getByRole("heading", { level: 1, name: texts.setup.title }),
      ).toBeVisible();
      await expect(
        page.getByRole("textbox", { name: texts.setup.code }),
      ).toHaveCount(0);
      await fillAdmin(page, texts);
      await page.getByRole("button", { name: texts.setup.submit }).click();

      await expect(
        page.getByRole("heading", { level: 1, name: texts.dashboard.title }),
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
      page.getByRole("heading", { level: 1, name: texts.dashboard.title }),
    ).toBeVisible();
  });
});
