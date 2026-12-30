/**
 * Fills an AgFieldHub server with demo fields that show every case of the web interface: versions and a restore, possible
 * duplicates, conflicts, notices and attention entries, and a field restored from the trash. It only uses the public APIs:
 * the web API as the web interface uses it, and the AgShare API with the request sequences AgOpenGPS sends (protocol
 * document, sections 11 and 12). Nothing in the server is special for demos.
 *
 * Use it with a fresh data folder:
 *
 *   dotnet AgFieldHub.Host.dll user add demo@example.com
 *   AGFIELDHUB_PASSWORD=... npm run demo-data --workspace tests/e2e -- http://localhost:5080 demo@example.com
 *
 * Each run adds two devices and a new set of fields.
 */

const [server = "http://localhost:5080", email] = process.argv.slice(2);
const password = process.env.AGFIELDHUB_PASSWORD;
if (email === undefined || password === undefined) {
  console.error(
    "Usage: AGFIELDHUB_PASSWORD=<password> npm run demo-data --workspace tests/e2e -- <server> <email>",
  );
  process.exit(2);
}

/** A property of a JSON object from the web API, or undefined. */
function property(value: unknown, name: string): unknown {
  if (typeof value !== "object" || value === null) {
    return undefined;
  }
  const found: unknown = Reflect.get(value, name);
  return found;
}

function list(value: unknown): unknown[] {
  if (!Array.isArray(value)) {
    throw new Error(`Expected a list, got ${JSON.stringify(value)}.`);
  }
  return value;
}

function text(value: unknown): string {
  if (typeof value !== "string") {
    throw new Error(`Expected a text, got ${JSON.stringify(value)}.`);
  }
  return value;
}

/** The web interface: keeps the session cookie and sends the antiforgery token from its cookie (ADR-0018). */
class WebInterface {
  private readonly cookies = new Map<string, string>();
  /** The address of the first farm of the account, which gets the devices and with them the fields. */
  private farm = "";

  async request(
    method: string,
    path: string,
    body?: unknown,
  ): Promise<unknown> {
    const headers: Record<string, string> = {
      Cookie: [...this.cookies]
        .map(([name, value]) => `${name}=${value}`)
        .join("; "),
    };
    const token = this.cookies.get("XSRF-TOKEN");
    if (method !== "GET" && token !== undefined) {
      headers["X-XSRF-TOKEN"] = decodeURIComponent(token);
    }
    if (body !== undefined) {
      headers["Content-Type"] = "application/json";
    }
    const response = await fetch(new URL(path, server), {
      method,
      headers,
      body: body === undefined ? undefined : JSON.stringify(body),
    });
    for (const cookie of response.headers.getSetCookie()) {
      const [pair = ""] = cookie.split(";");
      const separator = pair.indexOf("=");
      this.cookies.set(pair.slice(0, separator), pair.slice(separator + 1));
    }
    if (!response.ok) {
      throw new Error(
        `${method} ${path}: ${response.status} ${await response.text()}`,
      );
    }
    const content = await response.text();
    return content.length > 0 ? (JSON.parse(content) as unknown) : undefined;
  }

  async logIn() {
    await this.request("GET", "/app/api/session");
    const session = await this.request("POST", "/app/api/session", {
      email,
      password,
    });
    // An account from the command has no name yet; everything else waits for it (FRM-07).
    if (property(property(session, "account"), "name") === null) {
      await this.request("PUT", "/app/api/account/name", { name: "Alex Demo" });
    }
    const [first] = list(await this.request("GET", "/app/api/farms"));
    this.farm = `/app/api/farms/${text(property(first, "id"))}`;
  }

  async addDevice(name: string): Promise<Device> {
    const created = await this.request("POST", `${this.farm}/devices`, {
      name,
    });
    return new Device(text(property(created, "apiKey")));
  }

  /** The internal id of the field with the given name. */
  async fieldId(name: string): Promise<string> {
    const fields = list(await this.request("GET", `${this.farm}/fields`));
    const found = fields.find(
      (candidate) => property(candidate, "name") === name,
    );
    if (found === undefined) {
      throw new Error(`No field "${name}".`);
    }
    return text(property(found, "id"));
  }

  /** Restores the version with the given number, as the field page does (VER-06). */
  async restore(fieldName: string, number: number) {
    const id = await this.fieldId(fieldName);
    const detail = await this.request("GET", `${this.farm}/fields/${id}`);
    const version = list(property(detail, "history"))
      .flatMap((group) => list(property(group, "versions")))
      .find((candidate) => property(candidate, "number") === number);
    if (version === undefined) {
      throw new Error(`"${fieldName}" has no version ${number}.`);
    }
    await this.request(
      "POST",
      `${this.farm}/fields/${id}/versions/${text(property(version, "id"))}/restore`,
    );
  }
}

/** An AgOpenGPS installation with its key, sending requests in the order the client sends them. */
class Device {
  // A plain field: Node runs this file by stripping the types, which does not support parameter properties.
  private readonly apiKey: string;

  constructor(apiKey: string) {
    this.apiKey = apiKey;
  }

  private async send(
    method: string,
    path: string,
    body?: unknown,
    allowNotFound = false,
  ) {
    const response = await fetch(new URL(path, server), {
      method,
      headers: {
        Authorization: `ApiKey ${this.apiKey}`,
        ...(body === undefined ? {} : { "Content-Type": "application/json" }),
      },
      body: body === undefined ? undefined : JSON.stringify(body),
    });
    if (!response.ok && !(allowNotFound && response.status === 404)) {
      throw new Error(
        `${method} ${path}: ${response.status} ${await response.text()}`,
      );
    }
  }

  /** Opens a field from the download dialog: the field list, a preview, then the download. */
  async download(id: string) {
    await this.send("GET", "/api/fields");
    await this.send("GET", `/api/fields/${id}`);
    await this.send("GET", `/api/fields/${id}`);
  }

  /** A complete upload as release 6.8.6 sends it: the field list, a read for the public flag, then the upload. */
  async fullUpload(id: string, field: AgShareField) {
    await this.send("GET", "/api/fields");
    await this.send("GET", `/api/fields/${id}`, undefined, true);
    await this.send("PUT", `/api/fields/${id}`, field);
  }

  /** A complete upload whose read before it failed: the field list, then the upload. */
  async uploadWithLostRead(id: string, field: AgShareField) {
    await this.send("GET", "/api/fields");
    await this.send("PUT", `/api/fields/${id}`, field);
  }

  /** A changed boundary as the development version sends it, without a read before it. */
  async patchBoundary(id: string, field: AgShareField) {
    await this.send("PATCH", `/api/fields/${id}/boundary`, field.Boundary);
  }

  /** The download dialog shows the field as a preview, without opening it: the field list and a read. */
  async preview(id: string) {
    await this.send("GET", "/api/fields");
    await this.send("GET", `/api/fields/${id}`);
  }

  /** A new or changed guidance line as the development version sends it: the first line of the given field. */
  async putLine(id: string, field: AgShareField) {
    await this.send("PUT", `/api/fields/${id}/ablines`, field.AbLines[0]);
  }

  /** Deleting the field in the field dialog of the development version. */
  async delete(id: string) {
    await this.send("DELETE", `/api/fields/${id}`);
  }
}

const metresPerDegree = 111_320;
const latitude = 47.3;
const metresPerDegreeLongitude =
  metresPerDegree * Math.cos((latitude * Math.PI) / 180);

type AgShareField = ReturnType<typeof agShareField>;

/**
 * A field in the AgShare upload format: a square boundary of the given side whose south-west corner is `east` metres east
 * of a fixed point, and east-west guidance lines of 100 m (name, metres north of the corner).
 */
function agShareField(
  name: string,
  { side = 100, east = 0, lines = [["AB 1", 10]] as [string, number][] } = {},
) {
  const longitude = 8.5 + east / metresPerDegreeLongitude;
  const dLat = side / metresPerDegree;
  const dLon = side / metresPerDegreeLongitude;
  const point = (lat: number, lon: number) => ({
    Latitude: lat,
    Longitude: lon,
  });
  return {
    Name: name,
    IsPublic: false,
    Origin: point(latitude, longitude),
    Boundary: {
      Outer: [
        point(latitude, longitude),
        point(latitude, longitude + dLon),
        point(latitude + dLat, longitude + dLon),
        point(latitude + dLat, longitude),
        point(latitude, longitude),
      ],
      Holes: [],
    },
    AbLines: lines.map(([lineName, north]) => ({
      Name: lineName,
      Type: "AB",
      Coords: [
        point(latitude + north / metresPerDegree, longitude),
        point(
          latitude + north / metresPerDegree,
          longitude + 100 / metresPerDegreeLongitude,
        ),
      ],
    })),
  };
}

const web = new WebInterface();
await web.logIn();
const fendt = await web.addDevice("Fendt 724");
const deere = await web.addDevice("John Deere 6R");

/** The fields lie side by side, 250 m apart, so that only the overlapping pair overlaps. */
let place = 0;

/** Runs one case with a new field id and its own place, and says what it shows. */
async function demo(
  title: string,
  shows: string,
  run: (id: string, east: number) => Promise<void>,
) {
  place += 250;
  await run(crypto.randomUUID(), place);
  console.log(`${title}: ${shows}`);
}

await demo(
  "Demo 1 · Versions",
  "two versions from one device",
  async (id, east) => {
    await fendt.fullUpload(id, agShareField("Demo 1 · Versions", { east }));
    await fendt.fullUpload(
      id,
      agShareField("Demo 1 · Versions", {
        east,
        lines: [
          ["AB 1", 10],
          ["AB 2", 40],
        ],
      }),
    );
  },
);

await demo(
  "Demo 2 · Restored",
  "version 1 restored as version 3 in the web interface",
  async (id, east) => {
    await fendt.fullUpload(id, agShareField("Demo 2 · Restored", { east }));
    await fendt.fullUpload(
      id,
      agShareField("Demo 2 · Restored", { east, side: 130 }),
    );
    await web.restore("Demo 2 · Restored", 1);
  },
);

await demo(
  "Demo 3a/3b · Overlap",
  "two possible duplicates whose boundaries overlap",
  async (id, east) => {
    await fendt.fullUpload(id, agShareField("Demo 3a · Overlap", { east }));
    await deere.fullUpload(
      crypto.randomUUID(),
      agShareField("Demo 3b · Overlap", { east: east + 50 }),
    );
  },
);

await demo(
  "Demo 4 · Conflict",
  "both devices changed the boundary; the development version sent its change without a read",
  async (id, east) => {
    await fendt.fullUpload(id, agShareField("Demo 4 · Conflict", { east }));
    await deere.download(id);
    await fendt.fullUpload(
      id,
      agShareField("Demo 4 · Conflict", { east, side: 120 }),
    );
    await deere.patchBoundary(
      id,
      agShareField("Demo 4 · Conflict", { east, side: 150 }),
    );
  },
);

await demo(
  "Demo 5 · Conflict in three parts",
  "name, boundary and line changed by both; the read before the upload was lost",
  async (id, east) => {
    await fendt.fullUpload(
      id,
      agShareField("Demo 5 · Conflict in three parts", { east }),
    );
    await deere.download(id);
    await fendt.fullUpload(
      id,
      agShareField("Demo 5 · Renamed by Fendt", {
        east,
        side: 120,
        lines: [["AB 1", 20]],
      }),
    );
    await deere.uploadWithLostRead(
      id,
      agShareField("Demo 5 · Renamed by John Deere", {
        east,
        side: 150,
        lines: [["AB 1", 30]],
      }),
    );
  },
);

await demo(
  "Demo 6 · Conflict changed again",
  "a conflict whose boundary was changed once more afterwards",
  async (id, east) => {
    await fendt.fullUpload(
      id,
      agShareField("Demo 6 · Conflict changed again", { east }),
    );
    await deere.download(id);
    await fendt.fullUpload(
      id,
      agShareField("Demo 6 · Conflict changed again", { east, side: 120 }),
    );
    await deere.patchBoundary(
      id,
      agShareField("Demo 6 · Conflict changed again", { east, side: 150 }),
    );
    await fendt.fullUpload(
      id,
      agShareField("Demo 6 · Conflict changed again", { east, side: 80 }),
    );
  },
);

await demo(
  "Demo 7 · Notice",
  "a device replaced a change it had read before its upload",
  async (id, east) => {
    await fendt.fullUpload(id, agShareField("Demo 7 · Notice", { east }));
    await deere.download(id);
    await fendt.fullUpload(
      id,
      agShareField("Demo 7 · Notice", { east, side: 120 }),
    );
    await deere.fullUpload(
      id,
      agShareField("Demo 7 · Notice", { east, side: 150 }),
    );
  },
);

await demo(
  "Demo 8 · Attention entry",
  "a device uploaded its older boundary unchanged; it was not applied",
  async (id, east) => {
    await fendt.fullUpload(
      id,
      agShareField("Demo 8 · Attention entry", { east }),
    );
    await deere.download(id);
    await fendt.fullUpload(
      id,
      agShareField("Demo 8 · Attention entry", { east, side: 120 }),
    );
    await deere.fullUpload(
      id,
      agShareField("Demo 8 · Attention entry", { east }),
    );
  },
);

await demo(
  "Demo 9 · Partly outdated notice",
  "a notice on boundary and line; the boundary was changed again since",
  async (id, east) => {
    await fendt.fullUpload(
      id,
      agShareField("Demo 9 · Partly outdated notice", { east }),
    );
    await deere.download(id);
    await fendt.fullUpload(
      id,
      agShareField("Demo 9 · Partly outdated notice", {
        east,
        side: 120,
        lines: [["AB 1", 20]],
      }),
    );
    await deere.fullUpload(
      id,
      agShareField("Demo 9 · Partly outdated notice", {
        east,
        side: 150,
        lines: [["AB 1", 30]],
      }),
    );
    await deere.fullUpload(
      id,
      agShareField("Demo 9 · Partly outdated notice", {
        east,
        side: 170,
        lines: [["AB 1", 30]],
      }),
    );
  },
);

await demo(
  "Demo 10 · Back from the trash",
  "deleted by one device, uploaded again by the other: restored with a notice",
  async (id, east) => {
    await fendt.fullUpload(
      id,
      agShareField("Demo 10 · Back from the trash", { east }),
    );
    await deere.download(id);
    await fendt.delete(id);
    await deere.fullUpload(
      id,
      agShareField("Demo 10 · Back from the trash", { east, side: 110 }),
    );
  },
);

await demo(
  "Demo 11 · Several entries",
  'a notice and an attention entry on one field, for "Confirm all"',
  async (id, east) => {
    await fendt.fullUpload(
      id,
      agShareField("Demo 11 · Several entries", { east }),
    );
    await deere.download(id);
    await fendt.fullUpload(
      id,
      agShareField("Demo 11 · Several entries", { east, side: 120 }),
    );
    await deere.fullUpload(
      id,
      agShareField("Demo 11 · Several entries", { east, side: 150 }),
    );
    await fendt.fullUpload(
      id,
      agShareField("Demo 11 · Several entries", { east, side: 120 }),
    );
  },
);

await demo(
  "Demo 12 · Lines added",
  "the development version added two lines under a name that already has two lines",
  async (id, east) => {
    await fendt.fullUpload(
      id,
      agShareField("Demo 12 · Lines added", {
        east,
        lines: [
          ["AB", 10],
          ["AB", 20],
        ],
      }),
    );
    await deere.preview(id);
    await deere.putLine(
      id,
      agShareField("Demo 12 · Lines added", { east, lines: [["AB", 60]] }),
    );
    await deere.putLine(
      id,
      agShareField("Demo 12 · Lines added", { east, lines: [["AB", 70]] }),
    );
  },
);

await demo(
  "Demo 13 · Line missing in an upload",
  "a new device that never read the field uploaded it without its line; the line stays",
  async (id, east) => {
    await fendt.fullUpload(
      id,
      agShareField("Demo 13 · Line missing in an upload", { east }),
    );
    const newcomer = await web.addDevice("Claas Arion");
    await newcomer.uploadWithLostRead(
      id,
      agShareField("Demo 13 · Line missing in an upload", { east, lines: [] }),
    );
  },
);

await demo(
  "Demo 14 · In the trash",
  "a field one device deleted; it is in the trash",
  async (id, east) => {
    await fendt.fullUpload(
      id,
      agShareField("Demo 14 · In the trash", { east }),
    );
    await fendt.delete(id);
  },
);
