// Writes THIRD-PARTY-NOTICES.txt for a published program (ADR-0023): the licences of everything it contains, which are
// the .NET runtime, the NuGet packages, the list of common passwords and the packages of the web interface.
import { spawnSync } from "node:child_process";
import { existsSync, readdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";

const repository = join(import.meta.dirname, "..");
const read = (...path) => readFileSync(join(...path), "utf8").replaceAll("\r\n", "\n").trim();
const separator = "=".repeat(80);

/** The value of an element of a package description, without XML escapes. */
function element(nuspec, name) {
  const value = new RegExp(`<${name}(?:\\s[^>]*)?>([^<]*)</${name}>`).exec(nuspec)?.[1];
  return value
    ?.replaceAll("&lt;", "<")
    .replaceAll("&gt;", ">")
    .replaceAll("&quot;", '"')
    .replaceAll("&amp;", "&")
    .trim();
}

function packagesFolder() {
  const result = spawnSync("dotnet", ["nuget", "locals", "global-packages", "--list"], {
    encoding: "utf8",
    env: { ...process.env, DOTNET_CLI_UI_LANGUAGE: "en" },
  });
  const folder = /global-packages:\s*(.+)/.exec(result.stdout ?? "")?.[1].trim();
  if (!folder) {
    throw new Error("The folder of the NuGet packages was not found.");
  }
  return folder;
}

function packageNotice(folder, name, version) {
  const path = join(folder, name.toLowerCase(), version.toLowerCase());
  const nuspec = read(path, `${name.toLowerCase()}.nuspec`);
  const files = readdirSync(path);
  const ownText = files.find((file) => /^licen[cs]e(\.(txt|md))?$/i.test(file));
  const licence = /<license type="expression">([^<]+)</.exec(nuspec)?.[1];
  const parts = [`${name} ${version}`, element(nuspec, "projectUrl") ?? ""];
  if (ownText) {
    parts.push("", read(path, ownText));
  } else {
    const standardText = join(repository, "deploy", "licence-texts", `${licence}.txt`);
    if (!licence || !existsSync(standardText)) {
      throw new Error(`${name} ${version} has no licence text, and there is none for "${licence}" in deploy/licence-texts.`);
    }
    parts.push(
      `Licence: ${licence}`,
      "",
      element(nuspec, "copyright") || `Copyright (c) ${element(nuspec, "authors")}`,
      "",
      read(standardText),
    );
  }

  const furtherNotices = files.find((file) => /^third-party-notices\.txt$/i.test(file));
  if (furtherNotices) {
    parts.push("", `Third-party notices of ${name}:`, "", read(path, furtherNotices));
  }
  return parts.join("\n");
}

/** Everything that was published, read from the list the program itself starts with. */
export function publishedPackages(program) {
  const { libraries } = JSON.parse(read(program, "AgFieldHub.Host.deps.json"));
  return Object.entries(libraries)
    .filter(([, library]) => library.type === "package" || library.type === "runtimepack")
    .map(([key]) => {
      const [name, version] = key.split("/");
      return { name: name.replace(/^runtimepack\./, ""), version };
    });
}

export function writeThirdPartyNotices(program) {
  const folder = packagesFolder();
  const notices = [
    "AgFieldHub contains the following third-party software.",
    ...publishedPackages(program).map(({ name, version }) => packageNotice(folder, name, version)),
    [
      "SecLists (list of common passwords)",
      "https://github.com/danielmiessler/SecLists",
      "",
      read(repository, "src/AgFieldHub.Storage/Passwords/common-passwords.LICENSE.txt"),
    ].join("\n"),
    ["Packages of the web interface", "", read(program, "wwwroot", "THIRD-PARTY-NOTICES.txt")].join("\n"),
  ];
  writeFileSync(join(program, "THIRD-PARTY-NOTICES.txt"), `${notices.join(`\n\n${separator}\n\n`)}\n`);
}
