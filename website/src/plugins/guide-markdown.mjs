import { existsSync } from "node:fs";
import { relative, sep } from "node:path";
import { fileURLToPath } from "node:url";
import { base, repository } from "../site.mjs";

const docs = fileURLToPath(new URL("../content/docs/", import.meta.url));
const root = fileURLToPath(new URL("../../../", import.meta.url));

const inside = (folder, file) =>
  file.startsWith(folder)
    ? relative(folder, file).split(sep).join("/")
    : undefined;

/**
 * The address of a relative link to a file: its page on this website, or the file on GitHub if it is not part of the
 * website. So the links work in the files on GitHub too.
 */
function address(link, from) {
  const target = new URL(link, from);
  const { hash } = target;
  target.hash = "";
  const file = fileURLToPath(target);
  if (!existsSync(file)) {
    throw new Error(
      `${fileURLToPath(from)}: the link "${link}" leads nowhere.`,
    );
  }
  const page = inside(docs, file);
  if (page !== undefined) {
    const slug = page
      .replace(/(^|\/)index\.mdx?$/, "$1")
      .replace(/\.mdx?$/, "/");
    return `${base}/${slug}${hash}`;
  }
  return `${repository}/blob/main/${inside(root, file)}${hash}`;
}

export const guideMarkdown = {
  name: "guide-markdown",
  link(node, context) {
    if (/^[^:#]+\.mdx?(#|$)/.test(node.url)) {
      context.setProperty(node, "url", address(node.url, context.fileURL));
    }
  },
};
