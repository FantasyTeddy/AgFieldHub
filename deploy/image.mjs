// Builds the Docker image (OPS-01) from the Linux downloads that deploy/package.mjs left in artifacts/packages, or from
// the programs it left in artifacts/program:
//   node deploy/image.mjs <version> <linux-x64|linux-arm64>
//     leaves the image for one platform in the local Docker, as ghcr.io/fantasyteddy/agfieldhub:<version>
//   node deploy/image.mjs <version> --publish
//     publishes the image for both platforms with the tag <version>. Needs "docker login ghcr.io".
//   node deploy/image.mjs <version> --publish-as-newest
//     also gives it the major version as a tag, for example 1, unless it is a pre-release or older than 1.0.0.
import { spawnSync } from "node:child_process";
import { existsSync, mkdirSync, readFileSync, rmSync } from "node:fs";
import { join } from "node:path";

const repository = join(import.meta.dirname, "..");
const [version, target] = process.argv.slice(2);
if (!/^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$/.test(version ?? "") || !/^(linux-(x64|arm64)|--publish|--publish-as-newest)$/.test(target ?? "")) {
  console.error("Usage: node deploy/image.mjs <version, for example 1.2.3> <linux-x64|linux-arm64|--publish|--publish-as-newest>");
  process.exit(2);
}

const newest = target === "--publish-as-newest";
const publish = target === "--publish" || newest;
const platforms = publish ? ["linux-x64", "linux-arm64"] : [target];
const programs = join(repository, "artifacts", "program");
for (const platform of platforms) {
  const program = join(programs, platform);
  const name = `agfieldhub-${version}-${platform}`;
  const download = join("artifacts", "packages", `${name}.tar.gz`);
  if (existsSync(join(repository, download))) {
    rmSync(program, { recursive: true, force: true });
    mkdirSync(program, { recursive: true });
    // Relative paths: some versions of tar take "C:" for the name of a computer.
    const unpacked = spawnSync("tar", ["-xzf", download, "--strip-components=1", "-C", join("artifacts", "program", platform)], {
      cwd: repository,
      stdio: "inherit",
    });
    if (unpacked.status !== 0) {
      process.exit(1);
    }
  }

  const dependencies = join(program, "AgFieldHub.Host.deps.json");
  if (!existsSync(dependencies) || !readFileSync(dependencies, "utf8").includes(`"AgFieldHub.Host/${version}"`)) {
    console.error(`Build the program first: node deploy/package.mjs ${version} ${platform} --program-only`);
    process.exit(1);
  }
  for (const leftover of ["data", "agfieldhub.json"]) {
    if (existsSync(join(program, leftover))) {
      console.error(`The folder ${program} contains "${leftover}" of a trial. Build the program again.`);
      process.exit(1);
    }
  }
}

const image = "ghcr.io/fantasyteddy/agfieldhub";
const major = version.split(".")[0];
const tags = newest && !version.includes("-") && major !== "0" ? [version, major] : [version];
const label = (name, value) => ["--label", `org.opencontainers.image.${name}=${value}`];
const result = spawnSync(
  "docker",
  [
    "buildx", "build",
    "--platform", platforms.map((platform) => (platform === "linux-x64" ? "linux/amd64" : "linux/arm64")).join(","),
    "--file", join(repository, "deploy", "docker", "Dockerfile"),
    ...tags.flatMap((tag) => ["--tag", `${image}:${tag}`]),
    ...label("title", "AgFieldHub"),
    ...label("version", version),
    ...label("licenses", "MIT"),
    ...label("source", "https://github.com/FantasyTeddy/AgFieldHub"),
    publish ? "--push" : "--load",
    programs,
  ],
  { stdio: "inherit" },
);
if (result.status !== 0) {
  process.exit(1);
}

console.log(`${publish ? "Published" : "Built"}: ${tags.map((tag) => `${image}:${tag}`).join(", ")}`);
