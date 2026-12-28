import {
  lazy,
  Suspense,
  use,
  useCallback,
  useLayoutEffect,
  useMemo,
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
  const [sheet, setSheet] = useState<HTMLElement | null>(null);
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
  const actions = useMemo(
    () => ({ showMap, addSheet, sheet }),
    [addSheet, sheet],
  );
  const content = useMemo(
    () => ({ map, sheets, mainSheets, setSheet }),
    [map, sheets, mainSheets],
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

/** The place of the stage in the frame. */
export function Stage() {
  const content = use(ContentContext);
  if (content === null) {
    return null;
  }
  const { map, sheets, setSheet } = content;
  const kind = sheets > 0 ? "sheet" : map ? "map" : "empty";
  return (
    <div
      className={classes.stage}
      data-stage={kind}
      data-comparing={(kind === "map" && map?.comparing) || undefined}
    >
      {map && (
        <div className={classes.map}>
          <Suspense fallback={null}>
            <FieldMap {...map} />
            <div
              className={`${classes.legend} deep`}
              data-mantine-color-scheme="dark"
            >
              <MapLegend items={map.legend} />
            </div>
          </Suspense>
        </div>
      )}
      <div ref={setSheet} className={classes.sheet} />
    </div>
  );
}
