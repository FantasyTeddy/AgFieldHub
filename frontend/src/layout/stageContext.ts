import { useMediaQuery } from "@mantine/hooks";
import { createContext, use } from "react";
import type { FieldMapProps } from "../components/FieldMap.tsx";
import type { LegendItem } from "../components/MapLegend.tsx";

export interface StageMapProps extends Omit<FieldMapProps, "covered"> {
  legend: LegendItem[];
  /** The map belongs to choices, as in a comparison: on phones it stays in view while they are scrolled. */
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
  /** The place of a card at the top of the map. */
  card: HTMLElement | null;
}

export const ActionsContext = createContext<StageActions | null>(null);
export interface StageContent {
  map: StageMapProps | null;
  sheets: number;
  mainSheets: number;
  mapBeside: boolean;
  setSheet: (element: HTMLElement | null) => void;
  setCard: (element: HTMLElement | null) => void;
}

export const ContentContext = createContext<StageContent | null>(null);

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

/** Whether cards are in the page: the map has no room for them on phones and in low windows, such as a phone held sideways. */
export function useCardInPage(): boolean {
  return useMediaQuery("(max-width: 48em), (max-height: 34em)", undefined, {
    getInitialValueInEffect: false,
  });
}
