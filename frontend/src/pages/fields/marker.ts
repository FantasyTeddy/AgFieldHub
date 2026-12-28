import type { FieldListItem } from "../../api/fields.ts";
import type { FieldMarker } from "../../components/FieldMap.tsx";

/** What a field needs, in the order of importance: a conflict, then entries to check, then a possible duplicate. */
export function markerOf(field: FieldListItem): FieldMarker | undefined {
  return field.openConflicts > 0
    ? "conflict"
    : field.openEntries > 0
      ? "review"
      : field.possibleDuplicates.length > 0
        ? "duplicate"
        : undefined;
}

/** The fields for a map that shows all of them, without those that have no boundary to draw. */
export function toMapFields(fields: FieldListItem[]) {
  return fields
    .filter((field) => field.boundary)
    .map((field) => ({
      id: field.id,
      name: field.name,
      boundary: field.boundary,
      marker: markerOf(field),
    }));
}
