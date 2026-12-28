import { describe, expect, it } from "vitest";
import type { FieldConflict } from "../../api/conflicts.ts";
import type { FieldState } from "../../api/fields.ts";
import { conflictResult, onlyParts } from "./comparison.ts";

const line = (name: string, lat: number) => ({
  name,
  type: "AB" as const,
  points: [{ lat, lon: 8 }],
});
const boundary = (lat: number) => ({ outer: [{ lat, lon: 8 }], holes: [] });
const state = (
  lat: number,
  lines: FieldState["guidanceLines"],
): FieldState => ({
  name: `Field ${lat}`,
  origin: { lat, lon: 8 },
  boundary: boundary(lat),
  guidanceLines: lines,
});

function conflict(
  parts: FieldConflict["parts"],
  upload: FieldState,
  other: FieldState,
): FieldConflict {
  const variant = (content: FieldState) => ({
    versionId: "",
    number: 1,
    createdAt: "",
    deviceId: null,
    deviceName: null,
    area: 0,
    state: content,
  });
  return {
    id: "c1",
    createdAt: "",
    currentVersionId: "",
    parts,
    upload: variant(upload),
    other: variant(other),
  };
}

describe("onlyParts", () => {
  it("keeps the named parts, also a line without a name", () => {
    const from = state(1, [line("", 1), line("AB 1", 1), line("AB 2", 1)]);

    expect(
      onlyParts(from, [
        { part: "GuidanceLine", lineName: null },
        { part: "GuidanceLine", lineName: "AB 2" },
      ]),
    ).toEqual({
      ...from,
      boundary: null,
      guidanceLines: [line("", 1), line("AB 2", 1)],
    });
    expect(onlyParts(from, [{ part: "Boundary" }]).guidanceLines).toEqual([]);
  });
});

describe("conflictResult", () => {
  const upload = state(1, [line("AB 1", 1), line("Edge", 9)]);
  // The other device removed the line.
  const other = state(2, [line("Edge", 9)]);

  it("shows the value in use until something else is chosen, for each part", () => {
    const both = conflict(
      [
        { part: "Boundary", lineName: null, inUse: "Upload" },
        { part: "GuidanceLine", lineName: "AB 1", inUse: "Upload" },
      ],
      upload,
      other,
    );

    const before = conflictResult(both, upload, {});
    expect(before.result.boundary).toEqual(boundary(1));
    expect(before.result.guidanceLines).toHaveLength(2);
    expect(before.result.guidanceLines).toEqual(
      expect.arrayContaining(upload.guidanceLines),
    );
    expect(before.leftOut).toEqual([{ ...other, guidanceLines: [] }]);

    // Removing the line is a choice too: it is left out then.
    const after = conflictResult(both, upload, {
      "GuidanceLine:AB 1": "Other",
    });
    expect(after.result.boundary).toEqual(boundary(1));
    expect(after.result.guidanceLines).toEqual([line("Edge", 9)]);
    expect(after.leftOut).toEqual([
      { ...upload, boundary: null, guidanceLines: [line("AB 1", 1)] },
      { ...other, guidanceLines: [] },
    ]);
  });

  it("offers a later value beside both variants", () => {
    const current = state(3, [line("AB 1", 1)]);
    const later = conflict(
      [{ part: "Boundary", lineName: null, inUse: "Current" }],
      upload,
      other,
    );

    const { result, leftOut } = conflictResult(later, current, {});
    expect(result.boundary).toEqual(boundary(3));
    expect(leftOut.map((left) => left.boundary)).toEqual([
      boundary(1),
      boundary(2),
    ]);
  });
});
