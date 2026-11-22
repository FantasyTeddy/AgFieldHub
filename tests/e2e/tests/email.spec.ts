import type { Page } from "@playwright/test";
import { expect, test, type Texts } from "./fixtures.ts";
import { FakeSmtp } from "./fakeSmtp.ts";
import { startFreshServer, type FreshServer } from "./freshServer.ts";

const admin = {
  email: "admin@example.com",
  password: "the admin password of the email test",
};

/** Logs the admin in on the test's own server; the login helper of the fixtures opens the shared one. */
async function logInAsAdmin(page: Page, server: FreshServer, texts: Texts) {
  await page.goto(server.url);
  await page
    .getByRole("textbox", { name: texts.login.email, exact: true })
    .fill(admin.email);
  await page
    .getByRole("textbox", { name: texts.login.password, exact: true })
    .fill(admin.password);
  await page.getByRole("button", { name: texts.login.submit }).click();
  await expect(
    page.getByRole("heading", { level: 1, name: texts.dashboard.title }),
  ).toBeVisible();
}

// A server of its own: email on the shared server would send the mails of every other test.
test.describe("email (ACC-05)", () => {
  let server: FreshServer;
  let smtp: FakeSmtp;
  let smtpPort: number;

  test.beforeEach(async () => {
    smtp = new FakeSmtp();
    smtpPort = await smtp.start();
    server = await startFreshServer({
      AgFieldHub__Admin__Email: admin.email,
      AgFieldHub__Admin__Password: admin.password,
    });
  });

  test.afterEach(() => {
    server.process.kill();
    smtp.stop();
  });

  test("the admin sets up email and a test mail arrives", async ({
    page,
    texts,
  }) => {
    await logInAsAdmin(page, server, texts);
    await page.goto(`${server.url}/admin`);
    await page.getByRole("tab", { name: texts.admin.tabs.server }).click();
    await page.getByRole("button", { name: texts.admin.email.setUp }).click();

    await page
      .getByRole("textbox", { name: texts.admin.email.host })
      .fill("127.0.0.1");
    await page
      .getByRole("textbox", { name: texts.admin.email.port })
      .fill(String(smtpPort));
    await page
      .getByRole("combobox", { name: texts.admin.email.security })
      .click();
    await page.getByRole("option", { name: texts.admin.email.None }).click();
    await page
      .getByRole("textbox", { name: texts.admin.email.senderAddress })
      .fill("hub@example.com");
    await page.getByRole("button", { name: texts.admin.email.save }).click();

    await page.getByRole("button", { name: texts.admin.email.test }).click();
    await expect(
      page.getByText(
        texts.admin.email.testSent.replace("{{email}}", admin.email),
      ),
    ).toBeVisible();
    const mail = await smtp.mailTo(admin.email);
    expect(mail.raw).toContain(server.url);
  });
});
