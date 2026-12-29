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
