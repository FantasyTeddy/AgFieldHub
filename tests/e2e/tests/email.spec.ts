import type { Page } from "@playwright/test";
import { enter, enterName, expect, test, type Texts } from "./fixtures.ts";
import { FakeSmtp } from "./fakeSmtp.ts";
import { startFreshServer, type FreshServer } from "./freshServer.ts";

const admin = {
  email: "admin@example.com",
  password: "the admin password of the email test",
  name: "Admin",
};

/** Logs the admin in on the test's own server; the login helper of the fixtures opens the shared one. */
async function logInAsAdmin(page: Page, server: FreshServer, texts: Texts) {
  await enterName(server.url, admin);
  await page.goto(server.url);
  await enter(
    page.getByRole("textbox", { name: texts.login.email, exact: true }),
    admin.email,
  );
  await enter(
    page.getByRole("textbox", { name: texts.login.password, exact: true }),
    admin.password,
  );
  await page.getByRole("button", { name: texts.login.submit }).click();
  await expect(
    page.getByRole("heading", {
      level: 1,
      name: texts.dashboard.welcome.title,
    }),
  ).toBeVisible();
}

/** Sets up email on the Server tab, pointing at the fake mail server. */
async function setUpEmail(
  page: Page,
  server: FreshServer,
  texts: Texts,
  port: number,
) {
  await page.goto(`${server.url}/admin`);
  await page.getByRole("tab", { name: texts.admin.tabs.server }).click();
  await page.getByRole("button", { name: texts.admin.email.setUp }).click();
  await enter(
    page.getByRole("textbox", { name: texts.admin.email.host }),
    "127.0.0.1",
  );
  await enter(
    page.getByRole("textbox", { name: texts.admin.email.port }),
    String(port),
  );
  await page
    .getByRole("combobox", { name: texts.admin.email.security })
    .click();
  await page.getByRole("option", { name: texts.admin.email.None }).click();
  await enter(
    page.getByRole("textbox", { name: texts.admin.email.senderAddress }),
    "hub@example.com",
  );
  await page
    .getByRole("button", { name: texts.admin.email.save, exact: true })
    .click();
  await expect(
    page.getByRole("button", { name: texts.admin.email.test }),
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

    await enter(
      page.getByRole("textbox", { name: texts.admin.email.host }),
      "127.0.0.1",
    );
    await enter(
      page.getByRole("textbox", { name: texts.admin.email.port }),
      String(smtpPort),
    );
    await page
      .getByRole("combobox", { name: texts.admin.email.security })
      .click();
    await page.getByRole("option", { name: texts.admin.email.None }).click();
    await enter(
      page.getByRole("textbox", { name: texts.admin.email.senderAddress }),
      "hub@example.com",
    );
    await page
      .getByRole("button", { name: texts.admin.email.save, exact: true })
      .click();

    await page.getByRole("button", { name: texts.admin.email.test }).click();
    await expect(
      page.getByText(
        texts.admin.email.testSent.replace("{{email}}", admin.email),
      ),
    ).toBeVisible();
    const mail = await smtp.mailTo(admin.email);
    expect(mail.raw).toContain(server.url);
  });

  test("an invitation goes out by email, and its link creates the account", async ({
    page,
    browser,
    texts,
    locale,
  }) => {
    await logInAsAdmin(page, server, texts);
    await page.goto(`${server.url}/admin`);
    await page.getByRole("tab", { name: texts.admin.tabs.server }).click();
    await page.getByRole("button", { name: texts.admin.email.setUp }).click();
    await enter(
      page.getByRole("textbox", { name: texts.admin.email.host }),
      "127.0.0.1",
    );
    await enter(
      page.getByRole("textbox", { name: texts.admin.email.port }),
      String(smtpPort),
    );
    await page
      .getByRole("combobox", { name: texts.admin.email.security })
      .click();
    await page.getByRole("option", { name: texts.admin.email.None }).click();
    await enter(
      page.getByRole("textbox", { name: texts.admin.email.senderAddress }),
      "hub@example.com",
    );
    await page
      .getByRole("button", { name: texts.admin.email.save, exact: true })
      .click();
    await expect(
      page.getByRole("button", { name: texts.admin.email.test }),
    ).toBeVisible();

    await page.getByRole("tab", { name: texts.admin.tabs.users }).click();
    await page
      .getByRole("button", { name: texts.admin.invitations.invite })
      .click();
    await enter(
      page.getByRole("textbox", { name: texts.admin.invitations.email }),
      "lea@example.com",
    );
    await page
      .getByRole("button", { name: texts.admin.invitations.create })
      .click();
    await expect(
      page.getByText(
        texts.admin.link.sent
          .replace("{{what}}", texts.admin.link.invitationSent)
          .replace("{{email}}", "lea@example.com"),
      ),
    ).toBeVisible();

    // Mails with umlauts are quoted-printable: long lines are wrapped with "=" at the end, and "=" is "=3D".
    const raw = (await smtp.mailTo("lea@example.com")).raw
      .replace(/=\n/g, "")
      .replace(/=3D/g, "=");
    const link = raw.match(/http:\/\/[^\s]+\/invitation#token=[\w-]+/)?.[0];
    expect(link).toBeDefined();

    const context = await browser.newContext({ locale });
    const invited = await context.newPage();
    await invited.goto(link!);
    await enter(
      invited.getByRole("textbox", { name: texts.name.label }),
      "Lea Frei",
    );
    await enter(
      invited.getByRole("textbox", {
        name: texts.invitation.password,
        exact: true,
      }),
      "the password of the invited farmer",
    );
    await invited
      .getByRole("button", { name: texts.invitation.submit })
      .click();
    await expect(
      invited.getByRole("heading", {
        level: 1,
        name: texts.dashboard.welcome.title,
      }),
    ).toBeVisible();
    await context.close();
  });

  test("a forgotten password is reset with a link by email", async ({
    page,
    browser,
    texts,
    locale,
  }) => {
    await logInAsAdmin(page, server, texts);
    await setUpEmail(page, server, texts, smtpPort);

    const context = await browser.newContext({ locale });
    const visitor = await context.newPage();
    await visitor.goto(server.url);
    await visitor.getByRole("link", { name: texts.login.forgot }).click();
    await expect(
      visitor.getByRole("heading", { level: 1, name: texts.forgot.title }),
    ).toBeVisible();
    await enter(
      visitor.getByRole("textbox", { name: texts.forgot.email }),
      admin.email,
    );
    await visitor.getByRole("button", { name: texts.forgot.submit }).click();
    await expect(visitor.getByText(texts.forgot.sent)).toBeVisible();

    const raw = (await smtp.mailTo(admin.email)).raw.replace(/=\n/g, "");
    const link = raw
      .match(/http:\/\/\S+\/reset-password#\S+/)?.[0]
      ?.replace(/=3D/g, "=");
    expect(link).toBeDefined();
    await visitor.goto(link!);
    await enter(
      visitor.getByRole("textbox", { name: texts.reset.password }),
      "a new password for the admin",
    );
    await visitor.getByRole("button", { name: texts.reset.submit }).click();
    await expect(
      visitor.getByRole("heading", {
        level: 1,
        name: texts.dashboard.welcome.title,
      }),
    ).toBeVisible();
    await context.close();
  });

  test("a signed-up address is confirmed with a link by email (ACC-02)", async ({
    page,
    browser,
    texts,
    locale,
  }) => {
    await logInAsAdmin(page, server, texts);
    await setUpEmail(page, server, texts, smtpPort);
    await page.getByRole("tab", { name: texts.admin.tabs.users }).click();
    const open = page.getByRole("radio", {
      name: texts.admin.registration.open,
    });
    await open.click();
    await expect(open).toBeChecked();

    const email = "new.farmer@example.com";
    const password = "the password of the new farmer";
    const context = await browser.newContext({ locale });
    const visitor = await context.newPage();
    await visitor.goto(`${server.url}/sign-up`);
    await expect(
      visitor.getByRole("heading", { level: 1, name: texts.signUp.title }),
    ).toBeVisible();
    await enter(
      visitor.getByRole("textbox", { name: texts.name.label }),
      "Ann Newcomer",
    );
    await enter(
      visitor.getByRole("textbox", { name: texts.signUp.email }),
      email,
    );
    await enter(
      visitor.getByRole("textbox", {
        name: texts.signUp.password,
        exact: true,
      }),
      password,
    );
    await visitor.getByRole("button", { name: texts.signUp.submit }).click();
    await expect(
      visitor.getByText(texts.signUp.checkMail.replace("{{email}}", email)),
    ).toBeVisible();

    // Before the confirmation, the right password is refused with the reason, and the link can be sent again.
    await visitor.goto(server.url);
    await enter(
      visitor.getByRole("textbox", { name: texts.login.email, exact: true }),
      email,
    );
    await enter(
      visitor.getByRole("textbox", { name: texts.login.password, exact: true }),
      password,
    );
    await visitor.getByRole("button", { name: texts.login.submit }).click();
    await expect(visitor.getByRole("alert")).toHaveText(
      texts.errors.EmailNotConfirmed,
    );
    await visitor.getByRole("button", { name: texts.login.resend }).click();
    await expect(visitor.getByText(texts.login.resent)).toBeVisible();

    const raw = (await smtp.mailTo(email)).raw.replace(/=\n/g, "");
    const link = raw
      .match(/http:\/\/\S+\/confirm-email#\S+/)?.[0]
      ?.replace(/=3D/g, "=");
    expect(link).toBeDefined();
    await visitor.goto(link!);
    await enter(
      visitor.getByRole("textbox", {
        name: texts.confirm.password,
        exact: true,
      }),
      password,
    );
    await visitor.getByRole("button", { name: texts.confirm.submit }).click();
    await expect(
      visitor.getByRole("heading", {
        level: 1,
        name: texts.dashboard.welcome.title,
      }),
    ).toBeVisible();
    await context.close();
  });

  test("a new address of an account is confirmed with a link sent to it (UI-09)", async ({
    page,
    browser,
    texts,
    locale,
  }) => {
    await logInAsAdmin(page, server, texts);
    await setUpEmail(page, server, texts, smtpPort);
    await page.goto(`${server.url}/settings`);
    const email = "changed+address@example.com";
    const form = page.getByRole("group", { name: texts.settings.email.title });
    await enter(
      form.getByRole("textbox", { name: texts.settings.email.new }),
      email,
    );
    await enter(
      form.getByRole("textbox", { name: texts.settings.currentPassword }),
      admin.password,
    );
    await form.getByRole("button", { name: texts.settings.email.save }).click();
    await expect(
      form.getByText(texts.settings.email.sent.replace("{{email}}", email)),
    ).toBeVisible();

    const raw = (await smtp.mailTo(email)).raw.replace(/=\n/g, "");
    const link = raw
      .match(/http:\/\/\S+\/confirm-email#\S+/)?.[0]
      ?.replace(/=3D/g, "=");
    expect(link).toBeDefined();
    // On a device without a login.
    const context = await browser.newContext({ locale });
    const visitor = await context.newPage();
    await visitor.goto(link!);
    await enter(
      visitor.getByRole("textbox", {
        name: texts.confirm.password,
        exact: true,
      }),
      admin.password,
    );
    await visitor.getByRole("button", { name: texts.confirm.submit }).click();
    await visitor.waitForURL(`${server.url}/farms/*`);
    await visitor.goto(`${server.url}/settings`);
    await expect(
      visitor.getByText(
        texts.settings.email.current.replace("{{email}}", email),
      ),
    ).toBeVisible();
    // The old address is told.
    await expect
      .poll(() =>
        smtp.mails.some(
          (mail) =>
            mail.to.includes(admin.email) &&
            mail.raw.replace(/=\n/g, "").includes(email),
        ),
      )
      .toBe(true);
    await context.close();
  });
});
