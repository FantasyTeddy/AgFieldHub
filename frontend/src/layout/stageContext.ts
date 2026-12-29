import { createContext, use } from "react";
import type { FieldMapProps } from "../components/FieldMap.tsx";
import type { LegendItem } from "../components/MapLegend.tsx";

export interface StageMapProps extends FieldMapProps {
  legend: LegendItem[];
  /** The map belongs to a comparison: on phones it stays in view while the choices are scrolled. */
  comparing?: boolean;
}

/** Where the link that skips the navigation leads. */
export const mainId = "main";

interface StageActions {
  showMap: (map: StageMapProps) => void;
  /** Counts the light pages on the stage; returns how to remove this one. */
  addSheet: (main: boolean) => () => void;
  /** Shows the map beside the light page instead of behind it; returns how to stop that. */
  addMapBeside: () => () => void;
  sheet: HTMLElement | null;
}

export const ActionsContext = createContext<StageActions | null>(null);
export const ContentContext = createContext<{
  map: StageMapProps | null;
  sheets: number;
  mainSheets: number;
  mapBeside: boolean;
  setSheet: (element: HTMLElement | null) => void;
} | null>(null);

export function useStage(): StageActions {
  const stage = use(ActionsContext);
  if (stage === null) {
    throw new Error("The stage is only available inside the frame of the app.");
  }
  return stage;
}

/** The panel has the main content, unless a light page is it. */
export function useMainInPanel(): boolean {
  return use(ContentContext)?.mainSheets === 0;
}
