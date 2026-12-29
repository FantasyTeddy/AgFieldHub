import { agOpenGpsDevice, createDevice, fieldUpload } from "./agshare.ts";
import { expect, test } from "./fixtures.ts";

test("the overview guides a new account and then shows what needs attention and what happened (UI-02)", async ({
  loggedIn: page,
  texts,
  language,
  playwright,
  baseURL,
  clientAddress,
}) => {
  // A new account: the device set-up and the guide for moving from AgShare.
  await expect(
    page.getByRole("heading", { name: texts.dashboard.welcome.title }),
  ).toBeVisible();
  await expect(
    page.getByRole("heading", { name: texts.agShare.title }),
  ).toBeVisible();

  const agOpenGps = await playwright.request.newContext({
    baseURL,
    extraHTTPHeaders: { "X-Forwarded-For": clientAddress },
  });
  const first = agOpenGpsDevice(
    agOpenGps,
    await createDevice(page, "Fendt 724"),
  );
  const second = agOpenGpsDevice(
    agOpenGps,
    await createDevice(page, "Second tractor"),
  );
  const id = crypto.randomUUID();
  await first.fullUpload(id, fieldUpload("North"));
  await second.download(id);
  await first.fullUpload(id, fieldUpload("North", { side: 120 }));
  await second.patchBoundary(id, fieldUpload("North", { side: 150 }));

  await page.reload();
  const attention = page.getByRole("region", {
    name: texts.dashboard.attention.title,
  });
  const resolve = attention.getByRole("link", {
    name: texts.dashboard.tasks.resolveFor.replace("{{field}}", "North"),
  });
  await expect(resolve).toBeVisible();
  await expect(
    page.getByRole("heading", {
      level: 1,
      name: texts.dashboard.heading.conflicts_one.replace("{{count}}", "1"),
    }),
  ).toBeVisible();
  // Everything happened today: the only day in the activity.
  const activity = page.getByRole("region", {
    name: texts.dashboard.activityTitle,
  });
  await expect(activity.getByRole("heading", { level: 3 })).toHaveText([
    new Intl.RelativeTimeFormat(language, { numeric: "auto" })
      .format(0, "day")
      .replace(/^./, (letter) => letter.toUpperCase()),
  ]);
  await expect(activity).toContainText("Fendt 724");
  await expect(
    page.getByRole("region", { name: texts.devices.title }),
  ).toContainText("Second tractor");

  // The conflict's button leads to its resolution.
  await resolve.click();
  await expect(
    page.getByRole("heading", {
      level: 1,
      name: texts.fields.conflicts.pageTitle.replace("{{name}}", "North"),
    }),
  ).toBeVisible();
  await agOpenGps.dispose();
});
