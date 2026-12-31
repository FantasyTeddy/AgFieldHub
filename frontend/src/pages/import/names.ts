/**
 * How names are put together: texts with a column between each two of them. There is always one text more than there are
 * columns, and texts can be empty.
 */
export interface NamePattern {
  texts: string[];
  columns: number[];
}

export const emptyPattern: NamePattern = { texts: [""], columns: [] };

export const isEmptyPattern = (pattern: NamePattern) =>
  pattern.columns.length === 0 && pattern.texts.every((text) => !text.trim());

/** Where the cursor is: in which text, and before which character. */
export interface Cursor {
  text: number;
  position: number;
}

/** As on the server (ImportedField.cs). */
export const maximumNameLength = 100;

/** AgOpenGPS uses the name as the name of a folder. */
const notInNames = /[\\/:*?"<>|\p{Cc}]/gu;

export const hasReplacedCharacters = (text: string) =>
  text.search(notInNames) >= 0;

/** Shortens a text, but not within a character that takes two units, such as an emoji. */
const cut = (text: string, length: number) =>
  text.slice(0, length).replace(/[\uD800-\uDBFF]$/, "");

const withoutEnd = (text: string) => text.trim().replace(/[. ]+$/, "");

/** The name as the server stores it; empty if nothing is left. */
export function cleanName(text: string): string {
  return withoutEnd(
    cut(withoutEnd(text.replace(notInNames, "-")), maximumNameLength),
  );
}

/**
 * The name of an area before equal names get a number; empty if its columns are. A hyphen that only separates two columns is left
 * out beside an empty one.
 */
export function patternName(
  { texts, columns }: NamePattern,
  values: string[],
): string {
  const used = columns.map((column) => values[column] ?? "");
  if (columns.length > 0 && used.every((value) => !value.trim())) {
    return "";
  }
  let name = texts[0] ?? "";
  let separator = "";
  let hasValue = false;
  used.forEach((value, index) => {
    if (value.trim()) {
      name += (hasValue ? separator : "") + value;
      hasValue = true;
      separator = "";
    }
    const text = texts[index + 1] ?? "";
    if (text.trim() === "-" && index < used.length - 1) {
      separator = text;
    } else {
      name += text;
    }
  });
  return cleanName(name);
}

/** Puts a column where the cursor is. A hyphen separates it from a column it would touch. */
export function addColumn(
  { texts, columns }: NamePattern,
  column: number,
  { text, position }: Cursor,
): { pattern: NamePattern; cursor: Cursor } {
  const old = texts[text] ?? "";
  const before = old.slice(0, position) || (text > 0 ? "-" : "");
  const isLast = text === texts.length - 1;
  const rest = old.slice(position);
  const after = rest || (isLast ? "" : "-");
  return {
    pattern: {
      texts: texts.toSpliced(text, 1, before, after),
      columns: columns.toSpliced(text, 0, column),
    },
    cursor: { text: text + 1, position: rest ? 0 : after.length },
  };
}

/** Takes out the column at an index, and the hyphen that separated it. */
export function removeColumn(
  { texts, columns }: NamePattern,
  index: number,
): { pattern: NamePattern; cursor: Cursor } {
  let before = texts[index] ?? "";
  let after = texts[index + 1] ?? "";
  const isFirst = index === 0;
  const isLast = index === columns.length - 1;
  if (after === "-" && (before === "-" || (isFirst && !before))) {
    after = "";
  } else if (before === "-" && isLast && !after) {
    before = "";
  }
  return {
    pattern: {
      texts: texts.toSpliced(index, 2, before + after),
      columns: columns.toSpliced(index, 1),
    },
    cursor: { text: index, position: before.length },
  };
}

/** Equal for names that differ only in case: Windows takes them for the same folder. */
export const nameKey = (name: string) => name.toUpperCase();

/**
 * Adds a number to the names that occur more than once among the selected areas. The others keep theirs, as nothing is made of
 * them.
 */
export function numberNames(
  names: string[],
  isSelected: (index: number) => boolean,
  existing: ReadonlySet<string>,
): string[] {
  const counts = new Map<string, number>();
  names.forEach((name, index) => {
    if (isSelected(index)) {
      counts.set(nameKey(name), (counts.get(nameKey(name)) ?? 0) + 1);
    }
  });
  const used = new Set([...counts.keys(), ...existing]);
  const last = new Map<string, number>();
  return names.map((name, index) => {
    const key = nameKey(name);
    if (!isSelected(index) || (counts.get(key) ?? 0) < 2) {
      return name;
    }
    for (let number = (last.get(key) ?? 0) + 1; ; number++) {
      const suffix = ` (${number})`;
      const numbered =
        cut(name, maximumNameLength - suffix.length).trimEnd() + suffix;
      if (!used.has(nameKey(numbered))) {
        used.add(nameKey(numbered));
        last.set(key, number);
        return numbered;
      }
    }
  });
}
