import type { ImportArea } from "../../api/import.ts";

/** The values that are imported for each column that is filtered. A column without values is not filtered. */
export type ColumnFilter = ReadonlyMap<number, ReadonlySet<string>>;

/** The words of a search. Every one of them has to occur. */
export const wordsOf = (search: string) =>
  search.toLowerCase().split(/\s+/).filter(Boolean);

/** Whether an area has one of the values of each column that is filtered. */
export const fitsFilter = (
  area: ImportArea,
  filter: ColumnFilter,
  except?: number,
) =>
  [...filter].every(
    ([column, values]) =>
      column === except || values.has(area.values[column] ?? ""),
  );

/**
 * For each area the first one with the same boundary, of those that fit the filter. With one year of a file that has the same
 * fields for several, they do not count as repeated.
 */
export function firstOfEach(areas: ImportArea[], filter: ColumnFilter) {
  const firsts = new Map<number, number>();
  return areas.map((area, index) => {
    if (!fitsFilter(area, filter)) {
      return index;
    }
    const group = area.sameAs ?? index;
    const first = firsts.get(group) ?? index;
    firsts.set(group, first);
    return first;
  });
}

/** Whether every word occurs in the name or in a value of the file. */
export const fitsSearch = (area: ImportArea, name: string, words: string[]) =>
  words.every(
    (word) =>
      name.toLowerCase().includes(word) ||
      area.values.some((value) => value.toLowerCase().includes(word)),
  );

/** The columns that a search found an area by, for words that its name does not have. */
export function foundIn(area: ImportArea, name: string, words: string[]) {
  const columns = words
    .filter((word) => !name.toLowerCase().includes(word))
    .map((word) =>
      area.values.findIndex((value) => value.toLowerCase().includes(word)),
    );
  return [...new Set(columns)].filter((column) => column >= 0);
}

/** The other values of a column, or without any, the column is not filtered any more. */
export function toggleValue(
  filter: ColumnFilter,
  column: number,
  value: string,
): ColumnFilter {
  const values = new Set(filter.get(column));
  if (!values.delete(value)) {
    values.add(value);
  }
  const next = new Map(filter);
  if (values.size > 0) {
    next.set(column, values);
  } else {
    next.delete(column);
  }
  return next;
}

/** Sorts values by number where they have one, and an empty value last. */
export function compareValues(language: string) {
  const { compare } = new Intl.Collator(language, { numeric: true });
  return (a: string, b: string) =>
    Number(a === "") - Number(b === "") || compare(a, b);
}
