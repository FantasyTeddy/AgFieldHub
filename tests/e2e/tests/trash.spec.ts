import { agOpenGpsDevice, createDevice, fieldUpload } from "./agshare.ts";
import { expect, test } from "./fixtures.ts";

test("a field goes to the trash, comes back by an upload, and is deleted permanently (DEL-01, DEL-02, DEL-03)", async ({
  loggedIn: page,
  texts,
  playwright,
  baseURL,
  clientAddress,
}) => {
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

  // Moved to the trash in the web interface, and restored from there.
  await page.goto("/fields");
  await page.getByRole("link", { name: "North", exact: true }).click();
  await page.getByRole("button", { name: texts.trash.moveToTrash }).click();
  await page
    .getByRole("dialog")
    .getByRole("button", { name: texts.trash.moveToTrash })
    .click();
  await expect(
    page.getByText(texts.trash.moved.replace("{{name}}", "North")),
  ).toBeVisible();
  await page.goto("/fields");
  await page
    .getByRole("link", {
      name: texts.trash.linkCount.replace("{{count}}", "1"),
    })
    .click();
  await expect(
    page.getByRole("heading", { level: 1, name: texts.trash.title }),
  ).toBeVisible();
  await page.getByRole("button", { name: texts.trash.restore }).click();
  await expect(page.getByText(texts.trash.empty)).toBeVisible();

  // A device deletes it; the other device, which still has it, uploads it again: it is back, with a notice.
  await first.delete(id);
  await second.fullUpload(id, fieldUpload("North", { side: 130 }));
  await page.goto("/fields");
  await page.getByRole("link", { name: "North", exact: true }).click();
  // The history says that the upload restored it from the trash, and who had deleted it.
  await expect(
    page.getByText(`${texts.fields.detail.restoredFromTrash.split("(")[0]}(`, {
      exact: false,
    }),
  ).toBeVisible();

  // From the notice back to the trash, and from there deleted permanently.
  await page
    .getByRole("button", { name: texts.fields.entries.moveToTrashAgain })
    .click();
  await page
    .getByRole("dialog")
    .getByRole("button", { name: texts.fields.entries.moveToTrashAgain })
    .click();
  await expect(
    page.getByText(texts.trash.moved.replace("{{name}}", "North")),
  ).toBeVisible();
  await page.goto("/fields/trash");
  await page.getByRole("button", { name: texts.trash.remove }).click();
  await page
    .getByRole("dialog")
    .getByRole("button", { name: texts.trash.remove })
    .click();
  await expect(page.getByText(texts.trash.empty)).toBeVisible();

  // A device that still has the field creates it anew.
  await second.fullUpload(id, fieldUpload("North"));
  await page.goto("/fields");
  await page.getByRole("link", { name: "North", exact: true }).click();
  await expect(page.getByText(texts.fields.detail.firstVersion)).toBeVisible();
  await agOpenGps.dispose();
});
