import { describe, expect, it } from "vitest";
import {
  formatArea,
  formatDay,
  formatLocale,
  formatMoment,
  formatRelativeTime,
} from "./format.ts";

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

  it("uses the regional English of the browser, else British English", () => {
    expect(formatLocale("en", ["de-CH", "en-US", "en"])).toBe("en-US");
    expect(formatLocale("en", ["en-AU"])).toBe("en-AU");
    expect(formatLocale("en", ["en", "de-CH"])).toBe("en-GB");
    expect(formatLocale("de", ["en-US"])).toBe("de");
  });

  it("names the day of a time: today, yesterday, else the date", () => {
    // Local times, so that the calendar day is the same in every time zone.
    const now = new Date(2026, 10, 19, 0, 30);
    expect(formatDay(new Date(2026, 10, 19, 0, 5), "en", now)).toBe("Today");
    expect(formatDay(new Date(2026, 10, 18, 23, 55), "en", now)).toBe(
      "Yesterday",
    );
    expect(formatDay(new Date(2026, 10, 18, 23, 55), "de", now)).toBe(
      "Gestern",
    );
    expect(formatDay(new Date(2026, 10, 17, 12, 0), "en", now)).toBe(
      "Nov 17, 2026",
    );
  });

  it("writes a time within a sentence: today and yesterday in words, else the date", () => {
    const now = new Date(2026, 10, 19, 15, 0);
    expect(formatMoment(new Date(2026, 10, 19, 14, 46), "en-GB", now)).toBe(
      "today, 14:46",
    );
    expect(formatMoment(new Date(2026, 10, 18, 23, 55), "de", now)).toBe(
      "gestern, 23:55",
    );
    expect(formatMoment(new Date(2026, 10, 17, 9, 5), "de", now)).toBe(
      "17.11.2026, 09:05",
    );
  });
});
