import type { Boundary } from "../api/fields.ts";
import type { FieldMarker } from "./FieldMap.tsx";
import { box, shapePaths } from "./shapePath.ts";
import classes from "./FieldShape.module.css";

/**
 * A small drawing of a field's boundary, in the colours of the map, as a recognisable picture next to its name. It is
 * decoration: the name says which field it is. A field without a boundary shows an empty frame. With another boundary,
 * both are drawn as they lie on the ground.
 */
export function FieldShape({
  boundary,
  other,
  marker,
  trashed = false,
  size = 40,
}: {
  boundary: Boundary | null | undefined;
  other?: Boundary | null;
  marker?: FieldMarker;
  /** Dashed, as on the map of the trash. */
  trashed?: boolean;
  size?: number;
}) {
  const paths = shapePaths(
    [boundary, other].filter((each) => each !== null && each !== undefined),
  ).filter((path) => path !== "");
  return (
    <span
      className={classes.shape}
      data-marker={marker}
      data-trashed={trashed || undefined}
      data-empty={paths.length === 0 || undefined}
      style={{ width: size, height: size }}
      aria-hidden
    >
      {paths.length > 0 && (
        <svg viewBox={`0 0 ${box} ${box}`} width="100%" height="100%">
          {paths.map((path, index) => (
            <path
              key={index}
              d={path}
              fillRule="evenodd"
              className={classes.path}
              data-over={index > 0 || undefined}
            />
          ))}
        </svg>
      )}
    </span>
  );
}
