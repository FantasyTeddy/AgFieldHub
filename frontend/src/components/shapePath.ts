import type { Boundary } from "../api/fields.ts";

/** The size of the drawing area; the shape is fitted into it with a margin. */
export const box = 32;
const margin = 3;

/**
 * The outlines of boundaries as SVG paths, north up, fitted into the drawing area together, so that they lie as on the ground.
 * Longitudes are scaled by the cosine of the latitude, so that the shapes keep their proportions.
 */
export function shapePaths(boundaries: Boundary[]): string[] {
  const shapes = boundaries.map((boundary) =>
    [boundary.outer, ...boundary.holes].filter((ring) => ring.length > 2),
  );
  const points = shapes.flat(2);
  if (points.length === 0) {
    return boundaries.map(() => "");
  }
  const latitude =
    points.reduce((sum, point) => sum + point.lat, 0) / points.length;
  const scaleX = Math.cos((latitude * Math.PI) / 180);
  const xs = points.map((point) => point.lon * scaleX);
  const ys = points.map((point) => point.lat);
  const [minX, maxX] = [Math.min(...xs), Math.max(...xs)];
  const [minY, maxY] = [Math.min(...ys), Math.max(...ys)];
  const extent = Math.max(maxX - minX, maxY - minY) || 1;
  const scale = (box - 2 * margin) / extent;
  // Centred in the box.
  const offsetX = margin + (box - 2 * margin - (maxX - minX) * scale) / 2;
  const offsetY = margin + (box - 2 * margin - (maxY - minY) * scale) / 2;
  const coordinate = (value: number) => Math.round(value * 10) / 10;
  return shapes.map((rings) =>
    rings
      .map(
        (ring) =>
          ring
            .map((point, index) => {
              const x = offsetX + (point.lon * scaleX - minX) * scale;
              const y = offsetY + (maxY - point.lat) * scale;
              return `${index === 0 ? "M" : "L"}${coordinate(x)} ${coordinate(y)}`;
            })
            .join(" ") + " Z",
      )
      .join(" "),
  );
}
