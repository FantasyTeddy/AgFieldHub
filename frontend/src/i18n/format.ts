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
    maximumFractionDigits: 2,
  }).format(value);
}

/** Formatting of dates, times and areas in the user's language and unit system (LANG-03). */
export function useFormat() {
  const { i18n } = useTranslation();
  const language = i18n.language;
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
    relativeTime: (value: string | Date) =>
      formatRelativeTime(new Date(value), language),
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
