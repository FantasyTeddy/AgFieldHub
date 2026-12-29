import classes from "./MapLegend.module.css";

/** A legend entry: how something looks on the map, and what it means. */
export interface LegendItem {
  look:
    | "field"
    | "conflict"
    | "check"
    | "pale"
    | "trashed"
    | "other"
    | "dashed"
    | "line";
  label: string;
}

/** Explains the map in words, so that its colours are not the only way to tell things apart (NFR-09). */
export function MapLegend({ items }: { items: LegendItem[] }) {
  return (
    <ul className={classes.legend}>
      {items.map((item) => (
        <li key={item.label}>
          <span aria-hidden className={classes.sample} data-look={item.look} />
          {item.label}
        </li>
      ))}
    </ul>
  );
}
