import { useTranslation } from "react-i18next";
import type { components } from "../../api/schema.ts";
import { usePersonName } from "../../components/usePersonName.ts";

type Person = components["schemas"]["PersonInfo"];
type PartKind = components["schemas"]["PartKind"];

/** The name of a part, for example "Guidance line “AB 1”"; a line without a name gets a readable label. */
export function usePartName(): (part: {
  part: PartKind;
  lineName?: string | null;
}) => string {
  const { t } = useTranslation();
  return (part) =>
    part.part !== "GuidanceLine"
      ? t(`fields.parts.${part.part}`)
      : part.lineName
        ? t("fields.parts.GuidanceLine", { name: part.lineName })
        : t("fields.parts.GuidanceLineUnnamed");
}

/**
 * Prepares phrases that each begin with a capital letter for one sentence: in English, only the first keeps it. German
 * phrases stay as they are, as they begin with nouns.
 */
export function inOneSentence(phrases: string[], language: string): string[] {
  return language === "en"
    ? phrases.map((phrase, index) =>
        index === 0 ? phrase : phrase.charAt(0).toLowerCase() + phrase.slice(1),
      )
    : phrases;
}

/** Joins part names as a list in the user's language, for example "Boundary and guidance line “AB 1”". */
export function useListFormat(): (
  items: string[],
  /** The list continues a sentence, so that its first word is not capitalised either. */
  inside?: boolean,
) => string {
  const { i18n } = useTranslation();
  return (items, inside = false) =>
    new Intl.ListFormat(i18n.language, { type: "conjunction" }).format(
      inside
        ? inOneSentence(["", ...items], i18n.language).slice(1)
        : inOneSentence(items, i18n.language),
    );
}

/** Who created something: a device, the web interface, or a device that was removed. */
export function useSource(): (by: {
  deviceId?: string | null;
  deviceName?: string | null;
}) => string {
  const { t } = useTranslation();
  return (by) =>
    by.deviceId === null || by.deviceId === undefined
      ? t("fields.detail.webInterface")
      : (by.deviceName ?? t("fields.detail.unknownDevice"));
}

/**
 * Says who deleted a field: with the name of a device or person, or with its own sentence for the web interface, as "by Web interface"
 * reads badly (and is wrong in German).
 */
export function useDeletion(): (
  deletion: {
    deviceId?: string | null;
    deviceName?: string | null;
    person?: Person | null;
  },
  keys: { device: DeletionKey; web: DeletionKey },
  values: { time: string },
) => string {
  const { t } = useTranslation();
  const personName = usePersonName();
  return (deletion, keys, values) =>
    deletion.person
      ? t(keys.device, { ...values, source: personName(deletion.person) })
      : deletion.deviceId === null || deletion.deviceId === undefined
        ? t(keys.web, values)
        : t(keys.device, {
            ...values,
            source: deletion.deviceName ?? t("fields.detail.unknownDevice"),
          });
}

type DeletionKey =
  | "trash.deleted"
  | "trash.deletedWeb"
  | "trash.inTrash"
  | "trash.inTrashWeb"
  | "fields.detail.restoredFromTrash"
  | "fields.detail.restoredFromTrashWeb";
