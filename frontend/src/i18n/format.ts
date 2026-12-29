import { useEffect, useState } from "react";
import { useContext } from "react";
import { useTranslation } from "react-i18next";
import type { UnitSystem } from "../api/client.ts";
import { AccountContext } from "../api/session.ts";

const units: [Intl.RelativeTimeFormatUnit, number][] = [
  ["year", 365 * 24 * 60 * 60],
  ["month", 30 * 24 * 60 * 60],
  ["week", 7 * 24 * 60 * 60],
  ["day", 24 * 60 * 60],
  ["hour", 60 * 60],
  ["minute", 60],
  ["second", 1],
];

/** A time relative to now, for example "5 minutes ago" or "vor 5 Minuten". */
export function formatRelativeTime(
  time: Date,
  language: string,
  now: Date = new Date(),
): string {
  const seconds = Math.round((time.getTime() - now.getTime()) / 1000);
  const format = new Intl.RelativeTimeFormat(language, { numeric: "auto" });
  for (const [unit, length] of units) {
    if (Math.abs(seconds) >= length || unit === "second") {
      return format.format(Math.round(seconds / length), unit);
    }
  }
  return format.format(0, "second");
}

/**
 * The locale for dates and numbers in a language. English alone would mean the date order and the 12-hour clock of the
 * United States, so the regional English of the browser is used, and British English if it has none.
 */
export function formatLocale(
  language: string,
  preferred: readonly string[] = navigator.languages,
): string {
  if (language !== "en") {
    return language;
  }
  return (
    preferred.find((locale) => locale.toLowerCase().startsWith("en-")) ??
    "en-GB"
  );
}

const squareMetresPerAcre = 4046.8564224;

/** An area in hectares or acres, depending on the unit system (LANG-03). */
export function formatArea(
  squareMetres: number,
  language: string,
  unitSystem: UnitSystem,
): string {
  const [value, unit] =
    unitSystem === "Imperial"
      ? [squareMetres / squareMetresPerAcre, "acre"]
      : [squareMetres / 10_000, "hectare"];
  return new Intl.NumberFormat(language, {
    style: "unit",
    unit,
    minimumFractionDigits: 2,
    maximumFractionDigits: 2,
  }).format(value);
}

/** The number of calendar days from now back to the time, in local time: 0 today, 1 yesterday. */
function daysAgo(time: Date, now: Date): number {
  const day = (value: Date) =>
    Date.UTC(value.getFullYear(), value.getMonth(), value.getDate());
  return Math.round((day(now) - day(time)) / (24 * 60 * 60 * 1000));
}

/** The day of a time as a heading: "Today", "Yesterday", else the date ("Heute", "Gestern" in German). */
export function formatDay(
  time: Date,
  language: string,
  now: Date = new Date(),
): string {
  const days = daysAgo(time, now);
  const text =
    days === 0 || days === 1
      ? new Intl.RelativeTimeFormat(language, { numeric: "auto" }).format(
          -days,
          "day",
        )
      : new Intl.DateTimeFormat(language, { dateStyle: "medium" }).format(time);
  return text.charAt(0).toLocaleUpperCase(language) + text.slice(1);
}

/** A point in time within a sentence: "today, 2:46 PM", "yesterday, 5:20 PM", else the date with the time. */
export function formatMoment(
  time: Date,
  language: string,
  now: Date = new Date(),
): string {
  const days = daysAgo(time, now);
  if (days !== 0 && days !== 1) {
    return new Intl.DateTimeFormat(language, {
      dateStyle: "medium",
      timeStyle: "short",
    }).format(time);
  }
  const day = new Intl.RelativeTimeFormat(language, {
    numeric: "auto",
  }).format(-days, "day");
  return `${day}, ${new Intl.DateTimeFormat(language, { timeStyle: "short" }).format(time)}`;
}

/** Formatting of dates, times and areas in the user's language and unit system (LANG-03). */
export function useFormat() {
  const { i18n } = useTranslation();
  const language = formatLocale(i18n.language);
  // Outside pages that require a login, there is no account; metric is the default.
  const unitSystem = useContext(AccountContext)?.unitSystem ?? "Metric";
  return {
    area: (squareMetres: number) =>
      formatArea(squareMetres, language, unitSystem),
    dateTime: (value: string | Date) =>
      new Intl.DateTimeFormat(language, {
        dateStyle: "medium",
        timeStyle: "short",
      }).format(new Date(value)),
    moment: (value: string | Date) => formatMoment(new Date(value), language),
    date: (value: string | Date) =>
      new Intl.DateTimeFormat(language, { dateStyle: "medium" }).format(
        new Date(value),
      ),
    relativeTime: (value: string | Date) =>
      formatRelativeTime(new Date(value), language),
    time: (value: string | Date) =>
      new Intl.DateTimeFormat(language, { timeStyle: "short" }).format(
        new Date(value),
      ),
    day: (value: string | Date) => formatDay(new Date(value), language),
    bytes: (value: number) => formatBytes(value, language),
  };
}

/**
 * Re-renders the component every minute, so that relative times such as "2 minutes ago" stay true while the data does not
 * change: a poll with unchanged data does not re-render.
 */
export function useMinuteTick() {
  const [, setTick] = useState(0);
  useEffect(() => {
    const timer = setInterval(() => setTick((tick) => tick + 1), 60_000);
    return () => clearInterval(timer);
  }, []);
}

/** A file size in the largest unit that keeps the number at least 1, with one decimal place below 10. */
export function formatBytes(bytes: number, language: string): string {
  const sizeUnits = ["byte", "kilobyte", "megabyte", "gigabyte", "terabyte"];
  let value = bytes;
  let unit = 0;
  while (value >= 1000 && unit < sizeUnits.length - 1) {
    value /= 1000;
    unit++;
  }
  return new Intl.NumberFormat(language, {
    style: "unit",
    unit: sizeUnits[unit],
    unitDisplay: "short",
    maximumFractionDigits: unit > 0 && value < 10 ? 1 : 0,
  }).format(value);
}
