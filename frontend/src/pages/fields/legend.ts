import { useTranslation } from "react-i18next";
import type { MapField } from "../../components/FieldMap.tsx";
import type { LegendItem } from "../../components/MapLegend.tsx";

/** The legend of a map with all fields: only what the map shows is explained. */
export function useOverviewLegend(fields: MapField[]): LegendItem[] {
  const { t } = useTranslation();
  const drawn = fields.filter((field) => field.boundary);
  const has = (...markers: MapField["marker"][]) =>
    drawn.some((field) => !field.pale && markers.includes(field.marker));
  return [
    ...(has(undefined)
      ? [{ look: "field" as const, label: t("fields.legend.field") }]
      : []),
    ...(has("conflict")
      ? [{ look: "conflict" as const, label: t("fields.legend.conflict") }]
      : []),
    ...(has("review", "duplicate")
      ? [{ look: "check" as const, label: t("fields.legend.check") }]
      : []),
    ...(drawn.some((field) => field.pale)
      ? [{ look: "pale" as const, label: t("fields.legend.pale") }]
      : []),
  ];
}

/** The legend of the map of the trash: the deleted fields, and the others behind them. */
export function useTrashLegend(fields: MapField[]): LegendItem[] {
  const { t } = useTranslation();
  const drawn = fields.filter((field) => field.boundary);
  return [
    ...(drawn.some((field) => field.trashed)
      ? [{ look: "trashed" as const, label: t("fields.legend.trashed") }]
      : []),
    ...(drawn.some((field) => !field.trashed)
      ? [{ look: "pale" as const, label: t("fields.legend.others") }]
      : []),
  ];
}
