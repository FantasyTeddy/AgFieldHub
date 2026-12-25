import { spawn, type ChildProcess } from "node:child_process";
import { mkdtempSync } from "node:fs";
import { createServer } from "node:net";
import { tmpdir } from "node:os";
import { join } from "node:path";

/** A server of its own with an empty data folder: the first start happens only once per data folder. */
export interface FreshServer {
  url: string;
  dataFolder: string;
  process: ChildProcess;
}

async function freePort(): Promise<number> {
  return new Promise((resolve, reject) => {
    const server = createServer();
    server.once("error", reject);
    server.listen(0, "127.0.0.1", () => {
      const address = server.address();
      server.close(() =>
        typeof address === "object" && address !== null
          ? resolve(address.port)
          : reject(new Error("No port")),
      );
    });
  });
}

/**
 * Starts the published host on a free port with an empty data folder, for tests that need a server of their own: the first
 * start, or a setting that would disturb the tests running in parallel on the shared server.
 */
export async function startFreshServer(
  env: Record<string, string> = {},
): Promise<FreshServer> {
  const url = `http://127.0.0.1:${await freePort()}`;
  const dataFolder = mkdtempSync(join(tmpdir(), "agfieldhub-e2e-fresh-"));
  const child = spawn("dotnet", ["../../artifacts/host/AgFieldHub.Host.dll"], {
    env: {
      ...process.env,
      ASPNETCORE_URLS: url,
      AgFieldHub__DataFolder: dataFolder,
      // Not GitHub: this server itself, which has no release (OPS-06).
      AgFieldHub__ReleaseSource: `${url}/api/no-release`,
      ...env,
    },
    stdio: "ignore",
  });
  for (let attempt = 0; attempt < 120; attempt++) {
    try {
      if ((await fetch(`${url}/app/api/session`)).ok) {
        return { url, dataFolder, process: child };
      }
    } catch {
      // Not listening yet.
    }
    await new Promise((resolve) => setTimeout(resolve, 250));
  }
  child.kill();
  throw new Error(`The server at ${url} did not start.`);
}
