import { describe, expect, it } from "vitest";
import { formatArea, formatRelativeTime } from "./format.ts";

// LANG-03: numbers and units follow the language and the unit system.
describe("formatting (LANG-03)", () => {
  it("shows areas in hectares or acres", () => {
    expect(formatArea(12_500, "en", "Metric")).toBe("1.25 ha");
    expect(formatArea(12_500, "de", "Metric")).toBe("1,25 ha");
    expect(formatArea(12_500, "en", "Imperial")).toBe("3.09 ac");
  });

  it("shows times relative to now in the language", () => {
    const now = new Date("2026-11-17T12:00:00Z");
    const fiveMinutesAgo = new Date("2026-11-17T11:55:00Z");
    expect(formatRelativeTime(fiveMinutesAgo, "en", now)).toBe("5 minutes ago");
    expect(formatRelativeTime(fiveMinutesAgo, "de", now)).toBe("vor 5 Minuten");
  });
});
