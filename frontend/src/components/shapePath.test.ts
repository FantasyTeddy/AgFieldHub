import { describe, expect, it } from "vitest";
import type { Boundary } from "../api/fields.ts";
import { shapePaths } from "./shapePath.ts";

const shapePath = (boundary: Boundary) => shapePaths([boundary])[0];

/** The points of a path as [x, y] pairs. */
function points(path: string): number[][] {
  return [...path.matchAll(/[ML](-?[\d.]+) (-?[\d.]+)/g)].map((match) => [
    Number(match[1]),
    Number(match[2]),
  ]);
}

describe("field shape", () => {
  it("draws a boundary north up, fitted into the box with its proportions", () => {
    // About 150 m east to west and 111 m south to north at 47° north: wider than high.
    const path = shapePath({
      outer: [
        { lat: 47, lon: 8 },
        { lat: 47, lon: 8.002 },
        { lat: 47.001, lon: 8.002 },
        { lat: 47.001, lon: 8 },
      ],
      holes: [],
    });
    const [southWest, southEast, northEast] = points(path);
    // The longer side fills the box less the margins.
    expect(southEast[0] - southWest[0]).toBeCloseTo(26, 0);
    // North is up: the northern points have the smaller y.
    expect(northEast[1]).toBeLessThan(southEast[1]);
    // Longitudes are scaled by the cosine of the latitude: 152 m by 111 m.
    expect(
      (southEast[0] - southWest[0]) / (southEast[1] - northEast[1]),
    ).toBeCloseTo(1.37, 1);
    expect(path.endsWith("Z")).toBe(true);
  });

  it("draws holes as rings of their own and skips rings that are no area", () => {
    const path = shapePath({
      outer: [
        { lat: 47, lon: 8 },
        { lat: 47, lon: 8.001 },
        { lat: 47.001, lon: 8.001 },
      ],
      holes: [
        [
          { lat: 47.0002, lon: 8.0005 },
          { lat: 47.0002, lon: 8.0006 },
          { lat: 47.0003, lon: 8.0006 },
        ],
        [{ lat: 47, lon: 8 }],
      ],
    });
    expect(path.match(/M/g)).toHaveLength(2);
  });

  it("draws two fields as they lie on the ground", () => {
    const square = (lon: number) => ({
      outer: [
        { lat: 47, lon },
        { lat: 47, lon: lon + 0.002 },
        { lat: 47.001, lon: lon + 0.002 },
        { lat: 47.001, lon },
      ],
      holes: [],
    });
    const [first, second] = shapePaths([square(8), square(8.001)]).map(points);
    const width = first[1][0] - first[0][0];

    // Equally large, the second one half its width further east, and both in the box.
    expect(second[1][0] - second[0][0]).toBeCloseTo(width, 0);
    expect(second[0][0] - first[0][0]).toBeCloseTo(width / 2, 0);
    expect(second[0][1]).toBe(first[0][1]);
    expect(second[1][0] - first[0][0]).toBeCloseTo(26, 0);
  });
});
