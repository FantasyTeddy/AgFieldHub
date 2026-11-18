import { agOpenGpsDevice, createDevice, fieldUpload } from "./agshare.ts";
import { expect, test } from "./fixtures.ts";

test("the dashboard guides a new account and then shows what needs attention and what happened (UI-02)", async ({
  loggedIn: page,
  texts,
  playwright,
  baseURL,
  clientAddress,
}) => {
  // A new account: the device set-up and the guide for moving from AgShare.
  await expect(
    page.getByRole("heading", { name: texts.dashboard.welcome.connectTitle }),
  ).toBeVisible();
  await expect(
    page.getByRole("heading", { name: texts.dashboard.welcome.agShareTitle }),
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
  await expect(attention.getByRole("link", { name: "North" })).toBeVisible();
  await expect(
    page.getByRole("region", { name: texts.dashboard.activity.title }),
  ).toContainText("Fendt 724");
  await expect(
    page.getByRole("region", { name: texts.dashboard.devices.title }),
  ).toContainText("Second tractor");

  // The conflict leads to its resolution.
  await attention.getByRole("link", { name: "North" }).click();
  await expect(
    page.getByRole("heading", {
      level: 1,
      name: texts.fields.conflicts.pageTitle,
    }),
  ).toBeVisible();
  await agOpenGps.dispose();
});
