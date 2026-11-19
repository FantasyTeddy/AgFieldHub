import type { Boundary } from "../api/fields.ts";
import { box, shapePath } from "./shapePath.ts";
import classes from "./FieldShape.module.css";

/**
 * A small drawing of a field's boundary, as a recognisable picture next to its name. It is decoration: the name says which
 * field it is. A field without a boundary shows an empty frame.
 */
export function FieldShape({
  boundary,
  conflict = false,
  size = 40,
}: {
  boundary: Boundary | null | undefined;
  conflict?: boolean;
  size?: number;
}) {
  const path = boundary ? shapePath(boundary) : "";
  return (
    <span
      className={classes.frame}
      data-conflict={conflict || undefined}
      style={{ width: size, height: size }}
      aria-hidden
    >
      {path && (
        <svg viewBox={`0 0 ${box} ${box}`} className={classes.svg}>
          <path d={path} fillRule="evenodd" className={classes.path} />
        </svg>
      )}
    </span>
  );
}
