/** Checks that every link and picture of the built website that stays on it leads to a page, a heading or a file. */
import { existsSync, globSync, readFileSync } from "node:fs";
import { base } from "../src/site.mjs";

const site = "https://fantasyteddy.github.io";

const pages = new Map(
  globSync("dist/**/*.html").map((file) => [
    file
      .replaceAll("\\", "/")
      .replace(/^dist/, base)
      .replace(/index\.html$/, ""),
    readFileSync(file, "utf8"),
  ]),
);
const ids = new Map(
  [...pages].map(([page, html]) => [
    page,
    new Set([...html.matchAll(/\sid="?([^\s">]+)/g)].map((match) => match[1])),
  ]),
);

const broken = [];
let checked = 0;
for (const [page, html] of pages) {
  const links = [
    ...[...html.matchAll(/\s(?:href|src)="([^"]*)"/g)].map((match) => match[1]),
    ...[...html.matchAll(/\ssrcset="([^"]*)"/g)].flatMap((match) =>
      match[1].split(",").map((source) => source.trim().split(" ")[0]),
    ),
    ...[...html.matchAll(/\scontent="(https:[^"]*)"/g)].map(
      (match) => match[1],
    ),
  ];
  for (const link of links) {
    const target = new URL(link.replaceAll("&amp;", "&"), `${site}${page}`);
    // The page for missing pages names an address of its own that does not exist.
    if (target.origin !== site || link === `${site}${base}/404/`) {
      continue;
    }
    checked++;
    const path = decodeURIComponent(target.pathname);
    const anchor = decodeURIComponent(target.hash.slice(1));
    const found = pages.has(path)
      ? anchor === "" || ids.get(path).has(anchor)
      : path.startsWith(`${base}/`) &&
        !path.endsWith("/") &&
        existsSync(`dist${path.slice(base.length)}`);
    if (!found) {
      broken.push(`${page}: ${link}`);
    }
  }
}

if (checked === 0 || broken.length > 0) {
  console.error(`Broken links:\n${broken.join("\n") || "No links found."}`);
  process.exit(1);
}
console.log(`${checked} links in ${pages.size} pages checked.`);
