import { expect, type APIRequestContext, type Page } from "@playwright/test";

const metresPerDegree = 111_320;
const latitude = 47;
const metresPerDegreeLongitude =
  metresPerDegree * Math.cos((latitude * Math.PI) / 180);

/**
 * A complete field in the AgShare upload format: a square boundary of the given side whose south-west corner is `east`
 * metres east of a fixed point, and east-west guidance lines of 100 m (name, metres north of the corner).
 */
export function fieldUpload(
  name: string,
  { side = 100, east = 0, lines = [] as [string, number][] } = {},
) {
  const longitude = 8 + east / metresPerDegreeLongitude;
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

/** Creates a device through the web API, in the given farm or the first one of the logged-in user. Returns its key. */
export async function createDevice(
  page: Page,
  name: string,
  farmId?: string,
): Promise<string> {
  const farm = farmId ?? (await firstFarmId(page));
  const cookies = await page.context().cookies();
  const token = cookies.find((cookie) => cookie.name === "XSRF-TOKEN")?.value;
  const response = await page.request.post(`/app/api/farms/${farm}/devices`, {
    data: { name },
    headers: { "X-XSRF-TOKEN": decodeURIComponent(token ?? "") },
  });
  expect(response.status()).toBe(201);
  const body: unknown = await response.json();
  if (
    typeof body !== "object" ||
    body === null ||
    !("apiKey" in body) ||
    typeof body.apiKey !== "string"
  ) {
    throw new Error("The response has no API key.");
  }
  return body.apiKey;
}

async function firstFarmId(page: Page): Promise<string> {
  const farms: unknown = await (
    await page.request.get("/app/api/farms")
  ).json();
  const first: unknown = Array.isArray(farms) ? farms[0] : undefined;
  if (
    typeof first !== "object" ||
    first === null ||
    !("id" in first) ||
    typeof first.id !== "string"
  ) {
    throw new Error("The user has no farm.");
  }
  return first.id;
}

/** Uploads a complete field as AgOpenGPS does. */
export async function uploadField(
  agOpenGps: APIRequestContext,
  apiKey: string,
  fieldId: string,
  field: ReturnType<typeof fieldUpload>,
) {
  const response = await agOpenGps.put(`/api/fields/${fieldId}`, {
    data: field,
    headers: { Authorization: `ApiKey ${apiKey}` },
  });
  expect(response.ok()).toBe(true);
}

/** AgOpenGPS with one device key, sending requests in the order the client sends them. */
export function agOpenGpsDevice(agOpenGps: APIRequestContext, apiKey: string) {
  const headers = { Authorization: `ApiKey ${apiKey}` };
  const ok = (response: { ok(): boolean }) => {
    expect(response.ok()).toBe(true);
  };
  return {
    /** Opens a field from the download dialog: the field list, a preview, then the download. */
    async download(fieldId: string) {
      ok(await agOpenGps.get("/api/fields", { headers }));
      ok(await agOpenGps.get(`/api/fields/${fieldId}`, { headers }));
      ok(await agOpenGps.get(`/api/fields/${fieldId}`, { headers }));
    },
    /** A full upload: the field list, a read for the public flag, then the upload. */
    async fullUpload(fieldId: string, field: ReturnType<typeof fieldUpload>) {
      ok(await agOpenGps.get("/api/fields", { headers }));
      await agOpenGps.get(`/api/fields/${fieldId}`, { headers });
      ok(
        await agOpenGps.put(`/api/fields/${fieldId}`, { data: field, headers }),
      );
    },
    /** A changed boundary as the development version sends it right after the change, without a read before it. */
    async patchBoundary(
      fieldId: string,
      field: ReturnType<typeof fieldUpload>,
    ) {
      ok(
        await agOpenGps.patch(`/api/fields/${fieldId}/boundary`, {
          data: field.Boundary,
          headers,
        }),
      );
    },
    /** Deleting the field in the field dialog of the development version: it moves to the trash. */
    async delete(fieldId: string) {
      ok(await agOpenGps.delete(`/api/fields/${fieldId}`, { headers }));
    },
    /** The eastern edge of the field's boundary in a download. */
    async eastEdge(fieldId: string) {
      const response = await agOpenGps.get(`/api/fields/${fieldId}`, {
        headers,
      });
      const field: unknown = await response.json();
      const rings =
        typeof field === "object" && field !== null && "Boundaries" in field
          ? field.Boundaries
          : undefined;
      if (!Array.isArray(rings) || !Array.isArray(rings[0])) {
        throw new Error("The download has no boundary.");
      }
      return Math.max(
        ...(rings[0] as unknown[]).map((point) =>
          typeof point === "object" && point !== null && "Longitude" in point
            ? Number(point.Longitude)
            : Number.NaN,
        ),
      );
    },
  };
}
