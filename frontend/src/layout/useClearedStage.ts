import { useEffectEvent, useLayoutEffect } from "react";
import { useTranslation } from "react-i18next";
import { useStage } from "./stageContext.ts";

/** Empties the map when the farm it belongs to is left. A page of the next farm may still be loading, or not load. */
export function useClearedStage() {
  const { t } = useTranslation();
  const { showMap } = useStage();
  const clear = useEffectEvent(() =>
    showMap({ label: t("fields.mapLabel"), legend: [] }),
  );
  useLayoutEffect(() => () => clear(), []);
}
