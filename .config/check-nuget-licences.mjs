// Checks the licences of the NuGet packages that ship with the host (ADR-0026).
// Run with `npm run licences:nuget` after `dotnet restore` and `dotnet tool restore`.
import { spawnSync } from "node:child_process";
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";

const exceptions = JSON.parse(readFileSync(new URL("./licence-exceptions.json", import.meta.url), "utf-8"));
const folder = mkdtempSync(join(tmpdir(), "agfieldhub-licences-"));
const ignoredPackages = join(folder, "ignored-packages.json");
writeFileSync(ignoredPackages, JSON.stringify(exceptions.nuget.map((exception) => exception.package)));

try {
  const result = spawnSync(
    "dotnet",
    [
      "tool",
      "run",
      "nuget-license",
      "--input",
      "src/AgFieldHub.Host/AgFieldHub.Host.csproj",
      "--include-transitive",
      "--allowed-license-types",
      ".config/allowed-licences.json",
      "--ignored-packages",
      ignoredPackages,
    ],
    { stdio: "inherit" },
  );
  process.exitCode = result.status ?? 1;
} finally {
  rmSync(folder, { recursive: true, force: true });
}
