// Builds the self-contained download for one platform (OPS-01):
//   node deploy/package.mjs <version> <win-x64|win-arm64|linux-x64|linux-arm64> [--program-only]
// The program is left in artifacts/program/<platform>, where the installers take it from, and the download in
// artifacts/packages. With --program-only, there is no download.
import { spawnSync } from "node:child_process";
import { copyFileSync, mkdirSync, rmSync } from "node:fs";
import { join } from "node:path";
import { publishedPackages, writeThirdPartyNotices } from "./third-party-notices.mjs";

const repository = join(import.meta.dirname, "..");
const [version, platform, option] = process.argv.slice(2);
if (!/^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$/.test(version ?? "") || !/^(win|linux)-(x64|arm64)$/.test(platform ?? "") || ![undefined, "--program-only"].includes(option)) {
  console.error("Usage: node deploy/package.mjs <version, for example 1.2.3> <win-x64|win-arm64|linux-x64|linux-arm64> [--program-only]");
  process.exit(2);
}

const forWindows = platform.startsWith("win-");
if (!option && forWindows !== (process.platform === "win32")) {
  // Windows does not store which files can be run, and its archives would lack it.
  console.error("Build the Windows downloads on Windows and the Linux downloads on Linux.");
  process.exit(2);
}

function run(command, args) {
  const result = spawnSync(command, args, { cwd: repository, stdio: "inherit" });
  if (result.status !== 0) {
    throw new Error(`${command} ${args[0]} failed.`);
  }
}

/** Whether the first version is older; both without a pre-release part. */
function isOlder(version, other) {
  const [a, b] = [version, other].map((each) => each.split(".").map(Number));
  const difference = a.findIndex((number, index) => number !== b[index]);
  return difference >= 0 && a[difference] < b[difference];
}

const name = `agfieldhub-${version}-${platform}`;
const program = join(repository, "artifacts", "program", platform);
const packages = join(repository, "artifacts", "packages");
rmSync(program, { recursive: true, force: true });
mkdirSync(packages, { recursive: true });
run("dotnet", [
  "publish", "src/AgFieldHub.Host",
  "--configuration", "Release",
  "--runtime", platform,
  "--self-contained",
  "--output", program,
  `-p:Version=${version}`,
  "-p:RestoreLockedMode=true",
]);

// The .NET runtime ships with the program and comes from the SDK, not from the package versions. An older SDK would ship
// known vulnerabilities, although all packages are up to date.
const published = publishedPackages(program);
const expected = published.find((each) => each.name === "Microsoft.AspNetCore.OpenApi").version;
for (const runtime of published.filter((each) => each.name.includes(".App.Runtime."))) {
  if (isOlder(runtime.version, expected)) {
    throw new Error(
      `The program would ship ${runtime.name} ${runtime.version}, older than its packages (${expected}). Update the .NET SDK in global.json.`,
    );
  }
}

copyFileSync(join(repository, "LICENSE"), join(program, "LICENSE.txt"));
writeThirdPartyNotices(program);

if (option) {
  console.log(`Written: ${program}`);
  process.exit(0);
}

const archive = join(packages, forWindows ? `${name}.zip` : `${name}.tar.gz`);
rmSync(archive, { force: true });
if (forWindows) {
  // The tar of Windows also writes zip files. Git brings another tar that does not.
  run(join(process.env.SystemRoot, "System32", "tar.exe"), ["-a", "-c", "-f", archive, "-C", program, "."]);
} else {
  run("tar", ["-czf", archive, "--owner=0", "--group=0", "--transform", `s,^\\.,${name},`, "-C", program, "."]);
}
console.log(`Written: ${archive}`);
