import type { Boundary } from "../api/fields.ts";
import type { FieldMarker } from "./FieldMap.tsx";
import { box, shapePath } from "./shapePath.ts";
import classes from "./FieldShape.module.css";

/**
 * A small drawing of a field's boundary, in the colours of the map, as a recognisable picture next to its name. It is
 * decoration: the name says which field it is. A field without a boundary shows an empty frame.
 */
export function FieldShape({
  boundary,
  marker,
  size = 40,
}: {
  boundary: Boundary | null | undefined;
  marker?: FieldMarker;
  size?: number;
}) {
  const path = boundary ? shapePath(boundary) : "";
  return (
    <span
      className={classes.shape}
      data-marker={marker}
      data-empty={path === "" || undefined}
      style={{ width: size, height: size }}
      aria-hidden
    >
      {path && (
        <svg viewBox={`0 0 ${box} ${box}`} width="100%" height="100%">
          <path d={path} fillRule="evenodd" className={classes.path} />
        </svg>
      )}
    </span>
  );
}
