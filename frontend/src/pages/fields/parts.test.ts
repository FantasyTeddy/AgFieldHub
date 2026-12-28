import { describe, expect, it } from "vitest";
import { inOneSentence } from "./parts.ts";

describe("phrases in one sentence", () => {
  const changes = ["Boundary changed", "Guidance line “AB 1” added"];

  it("keeps only the first capital letter in English", () => {
    expect(inOneSentence(changes, "en")).toEqual([
      "Boundary changed",
      "guidance line “AB 1” added",
    ]);
  });

  it("keeps the capital letters of German nouns", () => {
    const german = ["Feldgrenze geändert", "Führungslinie „AB 1“ hinzugefügt"];
    expect(inOneSentence(german, "de")).toEqual(german);
  });
});
