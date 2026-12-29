import {
  lazy,
  Suspense,
  use,
  useCallback,
  useLayoutEffect,
  useMemo,
  useRef,
  useState,
  type ReactNode,
} from "react";
import { createPortal } from "react-dom";
import { Outlet } from "react-router";
import { Loading } from "../components/Loading.tsx";
import { MapLegend } from "../components/MapLegend.tsx";
import {
  ActionsContext,
  ContentContext,
  mainId,
  useStage,
  type StageContent,
  type StageMapProps,
} from "./stageContext.ts";
import classes from "./Stage.module.css";

// The map library is loaded only when a page has a map: the login page does not wait for it.
const FieldMap = lazy(() =>
  import("../components/FieldMap.tsx").then((module) => ({
    default: module.FieldMap,
  })),
);

/**
 * The stage is the area beside the side panel. It shows the map, or a light page over it. The map belongs to the frame, not
 * to a page: it stays in place, with the images it has loaded, while the user goes from one page to another.
 */
export function StageProvider({ children }: { children: ReactNode }) {
  const [map, showMap] = useState<StageMapProps | null>(null);
  const [sheets, setSheets] = useState(0);
  const [mainSheets, setMainSheets] = useState(0);
  const [besides, setBesides] = useState(0);
  const [sheet, setSheet] = useState<HTMLElement | null>(null);
  const [card, setCard] = useState<HTMLElement | null>(null);
  const addSheet = useCallback((main: boolean) => {
    const add = (by: number) => {
      setSheets((count) => count + by);
      if (main) {
        setMainSheets((count) => count + by);
      }
    };
    add(1);
    return () => add(-1);
  }, []);
  const addMapBeside = useCallback(() => {
    setBesides((count) => count + 1);
    return () => setBesides((count) => count - 1);
  }, []);
  const actions = useMemo(
    () => ({ showMap, addSheet, addMapBeside, sheet, card }),
    [addSheet, addMapBeside, sheet, card],
  );
  const content = useMemo(
    () => ({
      map,
      sheets,
      mainSheets,
      mapBeside: besides > 0,
      setSheet,
      setCard,
    }),
    [map, sheets, mainSheets, besides],
  );
  return (
    <ActionsContext value={actions}>
      <ContentContext value={content}>{children}</ContentContext>
    </ActionsContext>
  );
}

/** Says what the map on the stage shows while this page is open. The next page with a map replaces it. */
export function StageMap(props: StageMapProps) {
  const { showMap } = useStage();
  useLayoutEffect(() => {
    showMap(props);
  });
  return null;
}

/**
 * The map beside a light page, on windows that have room for both. Without this, a light page covers the map, which then
 * still shows what the page before it did.
 */
export function StageMapBeside(props: StageMapProps) {
  const { addMapBeside } = useStage();
  useLayoutEffect(() => addMapBeside(), [addMapBeside]);
  return <StageMap {...props} />;
}

/**
 * A light page on the stage, for example the details of a device. It covers the map. It is a region of the page with the
 * given name; without one, it is the main content, and the panel has only the navigation.
 */
export function Sheet({
  label,
  children,
}: {
  label?: string;
  children: ReactNode;
}) {
  const { addSheet, sheet } = useStage();
  const main = label === undefined;
  useLayoutEffect(() => addSheet(main), [addSheet, main]);
  if (sheet === null) {
    return null;
  }
  return createPortal(
    label === undefined ? (
      <main id={mainId} tabIndex={-1} className={classes.page}>
        {children}
      </main>
    ) : (
      <section aria-label={label} className={classes.page}>
        {children}
      </section>
    ),
    sheet,
  );
}

/** The page of a route as a light page. */
export function SheetPage() {
  return (
    <Sheet>
      <Suspense fallback={<Loading />}>
        <Outlet />
      </Suspense>
    </Sheet>
  );
}

/** How much of the map its card covers, from the top. */
function useCovered(setCard: (element: HTMLElement | null) => void) {
  const [covered, setCovered] = useState(0);
  const observer = useRef<ResizeObserver | null>(null);
  const place = useCallback(
    (element: HTMLElement | null) => {
      setCard(element);
      observer.current?.disconnect();
      observer.current = null;
      if (element !== null) {
        observer.current = new ResizeObserver(() =>
          setCovered(
            element.offsetHeight > 0
              ? element.offsetTop + element.offsetHeight
              : 0,
          ),
        );
        observer.current.observe(element);
      }
    },
    [setCard],
  );
  return { covered, place };
}

/** The place of the stage in the frame. */
export function Stage() {
  const content = use(ContentContext);
  if (content === null) {
    return null;
  }
  return <StageAreas {...content} />;
}

function StageAreas({
  map,
  sheets,
  mapBeside,
  setSheet,
  setCard,
}: StageContent) {
  const { covered, place } = useCovered(setCard);
  const kind = sheets > 0 ? "sheet" : map ? "map" : "empty";
  return (
    <div
      className={classes.stage}
      data-stage={kind}
      data-map-beside={(kind === "sheet" && mapBeside) || undefined}
      data-comparing={(kind === "map" && map?.comparing) || undefined}
    >
      {/* Before the map, so that the keyboard goes from the page to the map beside it. */}
      <div ref={setSheet} className={classes.sheet} />
      {map && (
        <div className={classes.map}>
          <div ref={place} className={classes.card} />
          <Suspense fallback={null}>
            <FieldMap {...map} covered={covered} />
            {map.legend.length > 0 && (
              <div
                className={`${classes.legend} deep`}
                data-mantine-color-scheme="dark"
              >
                <MapLegend items={map.legend} />
              </div>
            )}
          </Suspense>
        </div>
      )}
    </div>
  );
}
