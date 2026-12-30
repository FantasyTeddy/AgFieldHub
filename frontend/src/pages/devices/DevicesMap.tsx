import { useQuery } from "@tanstack/react-query";
import { useMemo } from "react";
import { useTranslation } from "react-i18next";
import { useNavigate } from "react-router";
import { deviceActivityQuery, type DeviceInfo } from "../../api/devices.ts";
import { fieldsQuery } from "../../api/fields.ts";
import { StageMapBeside } from "../../layout/Stage.tsx";
import { useOverviewLegend } from "../fields/legend.ts";
import { toMapFields } from "../fields/marker.ts";
import { useFarmId, useFarmPath } from "../../api/farms.ts";

/**
 * The map beside the devices, on windows with room for it (DEV-06): all fields, and while a device is opened, those among
 * its last changes, with the others pale. The list of the changes says the same in words.
 */
export function DevicesMap({
  device,
  locked,
}: {
  device: DeviceInfo | undefined;
  /** A new key is shown: like the list, the map leads nowhere until the user is done with it. */
  locked: boolean;
}) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const farmId = useFarmId();
  const inFarm = useFarmPath();
  // As current as the list of changes. A failure needs no message here: the map only adds to the page.
  const { data: fields } = useQuery({
    ...fieldsQuery(farmId),
    refetchInterval: 30_000,
  });
  const { data: changes } = useQuery({
    ...deviceActivityQuery(farmId, device?.id ?? ""),
    enabled: device !== undefined,
  });
  const mapFields = useMemo(() => {
    const all = toMapFields(fields ?? []);
    // A device that has changed nothing yet has no fields to point out.
    if (device === undefined || !changes?.length) {
      return all;
    }
    const changed = new Set(changes.map((change) => change.fieldId));
    return all.map((field) => ({ ...field, pale: !changed.has(field.id) }));
  }, [fields, device, changes]);
  const legend = useOverviewLegend(mapFields);

  if (mapFields.length === 0) {
    return null;
  }
  return (
    <StageMapBeside
      label={t("fields.mapLabel")}
      fields={mapFields}
      onSelect={
        locked ? undefined : (id) => void navigate(inFarm(`/fields/${id}`))
      }
      legend={legend}
    />
  );
}
