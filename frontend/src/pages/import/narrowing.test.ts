import { expect, it } from "vitest";
import type { ImportArea } from "../../api/import.ts";
import {
  compareValues,
  fitsFilter,
  fitsSearch,
  foundIn,
  toggleValue,
  wordsOf,
  type ColumnFilter,
} from "./narrowing.ts";

const area = (...values: string[]): ImportArea => ({
  row: 1,
  part: 1,
  parts: 1,
  values,
  boundary: { outer: [], holes: [] },
  area: 1,
  tiny: false,
  sameAs: null,
  existing: null,
});

it("shows one of several values of a column, and all columns must fit", () => {
  const filter: ColumnFilter = new Map([
    [0, new Set(["Hill", "Lake"])],
    [1, new Set([""])],
  ]);
  expect(fitsFilter(area("Hill", ""), filter)).toBe(true);
  expect(fitsFilter(area("Lake", "Wheat"), filter)).toBe(false);
  expect(fitsFilter(area("Lake", "Wheat"), filter, 1)).toBe(true);
  expect(fitsFilter(area("Moor", ""), filter)).toBe(false);
});

it("finds every word in the name or a value, and says where", () => {
  const field = area("Hill Farm", "Winter wheat");
  const search = (text: string) => fitsSearch(field, "Field 12", wordsOf(text));
  expect(search(" WHEAT  12 ")).toBe(true);
  expect(search("wheat 13")).toBe(false);
  expect(foundIn(field, "Field 12", wordsOf("12 wheat winter"))).toEqual([1]);
});

it("removes a column from the filter with its last value", () => {
  const filter = toggleValue(new Map(), 2, "a");
  expect([...filter.keys()]).toEqual([2]);
  expect(toggleValue(filter, 2, "a").size).toBe(0);
});

it("sorts values by number, and the empty one last", () => {
  expect(["", "10", "9", "b", "A"].toSorted(compareValues("en"))).toEqual([
    "9",
    "10",
    "A",
    "b",
    "",
  ]);
});
