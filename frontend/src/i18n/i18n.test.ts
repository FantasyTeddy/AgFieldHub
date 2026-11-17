import { describe, expect, it } from "vitest";
import de from "./locales/de.json";
import en from "./locales/en.json";

/** The keys of all texts, for example "nav.fields". */
function keys(texts: object, prefix = ""): string[] {
  return Object.entries(texts).flatMap(([key, value]: [string, unknown]) =>
    typeof value === "object" && value !== null
      ? keys(value, `${prefix}${key}.`)
      : [`${prefix}${key}`],
  );
}

function values(texts: object): unknown[] {
  return Object.values(texts).flatMap((value: unknown) =>
    typeof value === "object" && value !== null ? values(value) : [value],
  );
}

// LANG-02: every user-facing text exists in both languages.
describe("translations (LANG-02)", () => {
  const translations = { de };

  it.each(Object.entries(translations))(
    "%s has exactly the texts of English",
    (_language, texts) => {
      expect(keys(texts).sort()).toEqual(keys(en).sort());
    },
  );

  it.each(Object.entries({ en, ...translations }))(
    "%s has no empty texts",
    (_language, texts) => {
      for (const value of values(texts)) {
        expect(typeof value === "string" && value.trim() !== "").toBe(true);
      }
    },
  );
});
