import { describe, expect, it } from "vitest";
import {
  addColumn,
  cleanName,
  emptyPattern,
  numberNames,
  patternName,
  removeColumn,
} from "./names.ts";

const all = () => true;
const none = new Set<string>();

describe("cleanName", () => {
  it.each([
    ["  North  ", "North"],
    ["12/3: a\\b", "12-3- a-b"],
    ["Old field. .", "Old field"],
    ["a\tb", "a-b"],
    [" . ", ""],
    ["x".repeat(120), "x".repeat(100)],
  ])("%j becomes %j", (text, name) => {
    expect(cleanName(text)).toBe(name);
  });
});

describe("patterns", () => {
  it("separates columns by a hyphen, and keeps typed text", () => {
    const one = addColumn(emptyPattern, 0, { text: 0, position: 0 });
    expect(one.pattern).toEqual({ texts: ["", ""], columns: [0] });
    const two = addColumn(one.pattern, 2, one.cursor);
    expect(two.pattern).toEqual({ texts: ["", "-", ""], columns: [0, 2] });
    expect(patternName(two.pattern, ["Hill", "x", "12"])).toBe("Hill-12");

    const typed = { texts: ["", " no. "], columns: [0] };
    const { pattern } = addColumn(typed, 2, { text: 1, position: 5 });
    expect(patternName(pattern, ["Hill", "x", "12"])).toBe("Hill no. 12");
  });

  it("puts a column between two others where the cursor is", () => {
    const { pattern, cursor } = addColumn(
      { texts: ["", " / ", ""], columns: [0, 1] },
      2,
      { text: 1, position: 3 },
    );
    expect(pattern).toEqual({
      texts: ["", " / ", "-", ""],
      columns: [0, 2, 1],
    });
    expect(cursor).toEqual({ text: 2, position: 1 });
  });

  it("removes the hyphen with the column", () => {
    const three = { texts: ["", "-", "-", ""], columns: [0, 1, 2] };
    expect(removeColumn(three, 0).pattern.texts).toEqual(["", "-", ""]);
    expect(removeColumn(three, 1).pattern).toEqual({
      texts: ["", "-", ""],
      columns: [0, 2],
    });
    expect(removeColumn(three, 2).pattern.texts).toEqual(["", "-", ""]);
    expect(
      removeColumn({ texts: ["a ", " b"], columns: [0] }, 0).pattern,
    ).toEqual({ texts: ["a  b"], columns: [] });
  });

  it("gives no name when the columns are empty", () => {
    expect(patternName({ texts: ["", ""], columns: [0] }, [""])).toBe("");
  });
});

describe("patternName", () => {
  const pattern = { texts: ["", "-", "-", ""], columns: [0, 1, 2] };

  it.each([
    [["A", "B", "C"], "A-B-C"],
    [["A", "", "C"], "A-C"],
    [["", "", "C"], "C"],
    [["A", "", ""], "A"],
    [["", " ", ""], ""],
  ])("leaves out the hyphen beside empty values: %j", (values, name) => {
    expect(patternName(pattern, values)).toBe(name);
  });

  it("keeps typed text, but does not make a name of it alone", () => {
    const typed = { texts: ["No. ", " / ", ""], columns: [0, 1] };
    expect(patternName(typed, ["1", ""])).toBe("No. 1 -");
    expect(patternName(typed, ["", ""])).toBe("");
  });

  it("does not cut an emoji in half", () => {
    expect(cleanName("x".repeat(99) + "\u{1F33E}")).toBe("x".repeat(99));
  });
});

describe("numberNames", () => {
  it("numbers all equal names, also those that differ only in case", () => {
    expect(numberNames(["North", "NORTH", "South"], all, none)).toEqual([
      "North (1)",
      "NORTH (2)",
      "South",
    ]);
  });

  it("does not count areas that are not selected", () => {
    expect(numberNames(["A", "A"], (index) => index === 1, none)).toEqual([
      "A",
      "A",
    ]);
  });

  it("skips numbers that are in use in the file or in the farm", () => {
    expect(numberNames(["A", "A", "a (1)"], all, new Set(["A (3)"]))).toEqual([
      "A (2)",
      "A (4)",
      "a (1)",
    ]);
  });

  it("keeps numbered names within 100 characters", () => {
    const names = numberNames(["x".repeat(100), "x".repeat(100)], all, none);
    expect(names.map((name) => name.length)).toEqual([100, 100]);
    expect(names[1]).toMatch(/x \(2\)$/);
  });
});
