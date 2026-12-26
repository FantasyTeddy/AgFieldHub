// Builds the Docker image (OPS-01) from the programs that deploy/package.mjs left in artifacts/program:
//   node deploy/image.mjs <version> <linux-x64|linux-arm64>
// The image is left in the local Docker as ghcr.io/fantasyteddy/agfieldhub:<version>.
import { spawnSync } from "node:child_process";
import { existsSync, readFileSync } from "node:fs";
import { join } from "node:path";

const repository = join(import.meta.dirname, "..");
const [version, platform] = process.argv.slice(2);
if (!/^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$/.test(version ?? "") || !/^linux-(x64|arm64)$/.test(platform ?? "")) {
  console.error("Usage: node deploy/image.mjs <version, for example 1.2.3> <linux-x64|linux-arm64>");
  process.exit(2);
}

const programs = join(repository, "artifacts", "program");
const dependencies = join(programs, platform, "AgFieldHub.Host.deps.json");
if (!existsSync(dependencies) || !readFileSync(dependencies, "utf8").includes(`"AgFieldHub.Host/${version}"`)) {
  console.error(`Build the program first: node deploy/package.mjs ${version} ${platform} --program-only`);
  process.exit(1);
}
for (const leftover of ["data", "agfieldhub.json"]) {
  if (existsSync(join(programs, platform, leftover))) {
    console.error(`The program's folder contains "${leftover}" of a trial. Build the program again.`);
    process.exit(1);
  }
}

const image = `ghcr.io/fantasyteddy/agfieldhub:${version}`;
const label = (name, value) => ["--label", `org.opencontainers.image.${name}=${value}`];
const result = spawnSync(
  "docker",
  [
    "buildx", "build",
    "--platform", platform === "linux-x64" ? "linux/amd64" : "linux/arm64",
    "--file", join(repository, "deploy", "docker", "Dockerfile"),
    "--tag", image,
    ...label("title", "AgFieldHub"),
    ...label("version", version),
    ...label("licenses", "MIT"),
    ...label("source", "https://github.com/FantasyTeddy/AgFieldHub"),
    "--load",
    programs,
  ],
  { stdio: "inherit" },
);
if (result.status !== 0) {
  process.exit(1);
}

console.log(`Built: ${image}`);
