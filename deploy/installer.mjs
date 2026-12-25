// Builds the Windows installer (ADR-0035) from the program that deploy/package.mjs left in artifacts/program:
//   node deploy/installer.mjs <version> <win-x64|win-arm64>
// Needs Inno Setup 6.7 or later (https://jrsoftware.org/isinfo.php). Its compiler is looked for in the usual folders;
// the environment variable ISCC can name another one.
import { spawnSync } from "node:child_process";
import { existsSync } from "node:fs";
import { join } from "node:path";

const repository = join(import.meta.dirname, "..");
const [version, platform] = process.argv.slice(2);
if (!/^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$/.test(version ?? "") || !/^win-(x64|arm64)$/.test(platform ?? "")) {
  console.error("Usage: node deploy/installer.mjs <version, for example 1.2.3> <win-x64|win-arm64>");
  process.exit(2);
}

const executable = join(repository, "artifacts", "program", platform, "AgFieldHub.Host.exe");
// The program knows its own version, so an installer never carries another one than it says. ARM programs do not run on
// x64 computers; there, only their presence is checked.
const packaged = existsSync(executable) && (platform === "win-arm64" && process.arch !== "arm64"
  ? version
  : spawnSync(executable, ["--version"], { encoding: "utf8", timeout: 60_000 }).stdout?.trim().split("+")[0]);
if (packaged !== version) {
  console.error(`Build the program first: node deploy/package.mjs ${version} ${platform}`);
  process.exit(1);
}

const compiler = [
  process.env.ISCC,
  join(process.env["ProgramFiles(x86)"] ?? "", "Inno Setup 6", "ISCC.exe"),
  join(process.env.LOCALAPPDATA ?? "", "Programs", "Inno Setup 6", "ISCC.exe"),
].find((path) => path && existsSync(path));
if (!compiler) {
  console.error("Inno Setup was not found. Install it, or set ISCC to the path of ISCC.exe.");
  process.exit(1);
}

const output = join(repository, "artifacts", "packages");
const result = spawnSync(
  compiler,
  [
    "/Qp",
    `/DVersion=${version}`,
    `/DNumericVersion=${version.split("-")[0]}`,
    `/DPlatform=${platform.slice("win-".length)}`,
    `/DProgram=${join(repository, "artifacts", "program", platform)}`,
    `/DOutput=${output}`,
    join(repository, "deploy", "windows", "agfieldhub.iss"),
  ],
  { stdio: "inherit" },
);
if (result.status !== 0) {
  process.exit(1);
}

console.log(`Written: ${join(output, `agfieldhub-${version}-setup-${platform.slice("win-".length)}.exe`)}`);
