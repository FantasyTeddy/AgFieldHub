import { useTranslation } from "react-i18next";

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

/** Formatting of dates and times in the user's language (LANG-03). */
export function useFormat() {
  const { i18n } = useTranslation();
  const language = i18n.language;
  return {
    dateTime: (value: string | Date) =>
      new Intl.DateTimeFormat(language, {
        dateStyle: "medium",
        timeStyle: "short",
      }).format(new Date(value)),
    relativeTime: (value: string | Date) =>
      formatRelativeTime(new Date(value), language),
  };
}
