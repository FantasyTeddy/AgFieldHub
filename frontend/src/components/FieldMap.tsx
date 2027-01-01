import "leaflet/dist/leaflet.css";
import L from "leaflet";
import { useEffect, useRef } from "react";
import { useTranslation } from "react-i18next";
import type { Boundary, FieldState, Point } from "../api/fields.ts";
import classes from "./FieldMap.module.css";

/**
 * What a field needs: a conflict is solid yellow, a possible duplicate and entries to check have a yellow edge. The more
 * yellow, the more urgent.
 */
export type FieldMarker = "conflict" | "duplicate" | "review";

/** A field outline on an overview map. */
export interface MapField {
  id: string;
  name: string;
  boundary: Boundary | null | undefined;
  marker?: FieldMarker;
  /** Steps back behind the others; its name shows only under the mouse. */
  pale?: boolean;
  /** In the trash: drawn dashed, above the others. */
  trashed?: boolean;
  /** Could be selected, but is not: only a dashed outline. */
  unselected?: boolean;
  /** Only for orientation: below the others, and the map does not zoom to it unless there is nothing else. */
  beside?: boolean;
  /** Drawn as the others, but the map does not zoom to it. */
  outside?: boolean;
}

export interface FieldMapProps {
  /** Accessible name of the map. */
  label: string;
  /** Outlines of several fields; each can be selected. */
  fields?: MapField[];
  onSelect?: (id: string) => void;
  /** A click beside all fields. */
  onSelectNone?: () => void;
  /** The field with a white edge, without changing what the map shows. */
  highlighted?: string | null;
  /** Each new object moves the map: to a field that is out of view or too small to see, or to all fields without an id. */
  goTo?: { id: string | null };
  /** The content of one field, drawn solid: boundary, holes and guidance lines. */
  state?: FieldState;
  /** Other states of the same field, drawn dashed: what is not in use, or not chosen. */
  others?: FieldState[];
  /** Solid yellow, for a field in conflict. */
  conflict?: boolean;
  /** How much of the map something covers, from the top, in pixels: the fields are shown below it. */
  covered?: number;
}

const toLatLng = (point: Point): L.LatLngTuple => [point.lat, point.lon];

/**
 * Text for a tooltip. Leaflet inserts tooltip strings as HTML, and names come from devices, so they are passed as text
 * nodes: a name can never become markup or script.
 */
function asText(text: string): HTMLElement {
  const element = document.createElement("span");
  element.textContent = text;
  return element;
}

function polygon(boundary: Boundary, options: L.PolylineOptions) {
  return L.polygon(
    [
      boundary.outer.map(toLatLng),
      ...boundary.holes.map((hole) => hole.map(toLatLng)),
    ],
    options,
  );
}

/** Later ones are drawn on top: a small field in conflict must not be hidden by another field. */
const order = { field: 0, duplicate: 1, review: 1, conflict: 2 };

const orderOf = (field: MapField) =>
  field.trashed
    ? 3
    : field.beside
      ? -2
      : field.unselected
        ? -1
        : order[field.marker ?? "field"];

/** The fields of an overview, each with what to draw below it and the outline that can be selected. */
function fieldLayers(field: MapField & { boundary: Boundary }) {
  if (field.trashed) {
    return {
      below: [],
      outline: polygon(field.boundary, {
        className: classes.trashed,
        weight: 2.5,
        fillOpacity: 0.55,
        dashArray: "7 5",
      }),
    };
  }
  if (field.unselected) {
    return {
      below: [],
      outline: polygon(field.boundary, {
        className: classes.other,
        weight: 1.5,
        fillOpacity: 0.08,
        dashArray: "5 4",
      }),
    };
  }
  const marker = field.marker ?? "field";
  const check = marker === "review" || marker === "duplicate";
  const pale = field.pale ? ` ${classes.pale}` : "";
  return {
    // The yellow edge of a field to check has a dark line around it, so that it shows on any ground.
    below: check
      ? [
          polygon(field.boundary, {
            className: classes.edge + pale,
            weight: 7,
            fill: false,
            interactive: false,
          }),
        ]
      : [],
    outline: polygon(field.boundary, {
      className:
        (marker === "conflict"
          ? classes.conflict
          : check
            ? classes.check
            : classes.field) + pale,
      weight: check ? 3.5 : 2,
      fillOpacity: 0.92,
    }),
  };
}

/** The layers of a field's content: solid, or dashed for what is not in use. */
function stateLayers(state: FieldState, conflict: boolean, dashed: boolean) {
  const layers: L.Layer[] = [];
  if (state.boundary) {
    layers.push(
      polygon(state.boundary, {
        className: dashed
          ? classes.other
          : conflict
            ? classes.conflict
            : classes.field,
        weight: 2.5,
        fillOpacity: dashed ? 0 : 0.92,
        dashArray: dashed ? "7 5" : undefined,
      }),
    );
  }
  const dashArray = dashed ? "7 6" : undefined;
  const weight = dashed ? 2.5 : 4;
  for (const line of state.guidanceLines) {
    const points = line.points.map(toLatLng);
    // Each line has an edge in the opposite colour, so that it shows on the field and beside it.
    layers.push(
      L.polyline(points, {
        className: conflict ? classes.conflictLineEdge : classes.lineEdge,
        weight: weight + 3,
        lineCap: dashed ? "butt" : "round",
        dashArray,
        interactive: false,
      }),
      L.polyline(points, {
        className: conflict ? classes.conflictLine : classes.line,
        weight,
        lineCap: dashed ? "butt" : "round",
        dashArray,
      }).bindTooltip(asText(line.name)),
    );
  }
  return layers;
}

interface Label {
  name: string;
  className: string;
  pale: boolean;
  outline: L.Polygon;
}

/** About as wide as a name is on the map, without measuring each: that would be slow with hundreds of fields. */
const widthOf = (name: string) => name.length * 8 + 6;

/**
 * Writes the names on the fields that have room for them, without overlaps. The other fields show theirs when the mouse is
 * on them.
 */
function drawLabels(map: L.Map, group: L.LayerGroup, labels: Label[]) {
  group.clearLayers();
  const taken: L.Bounds[] = [];
  const view = map.getPixelBounds();
  for (const { name, className, pale, outline } of labels) {
    outline.unbindTooltip();
    const bounds = outline.getBounds();
    const pixels = L.bounds(
      map.project(bounds.getNorthWest()),
      map.project(bounds.getSouthEast()),
    );
    const center = map.project(outline.getCenter());
    const half = L.point(widthOf(name) / 2, 11);
    const box = L.bounds(center.subtract(half), center.add(half));
    const size = pixels.getSize();
    if (
      !pale &&
      size.x * 1.25 > half.x * 2 &&
      size.y > 18 &&
      view.intersects(box) &&
      !taken.some((other) => other.intersects(box))
    ) {
      taken.push(box);
      group.addLayer(
        L.tooltip({
          permanent: true,
          direction: "center",
          className,
          opacity: 1,
        })
          .setLatLng(outline.getCenter())
          .setContent(asText(name)),
      );
    } else {
      outline.bindTooltip(asText(name), { sticky: true });
    }
  }
}

const reducedMotion = () =>
  window.matchMedia("(prefers-reduced-motion: reduce)").matches;

/**
 * A map with OpenStreetMap as background (UI-06). The map images are the only resources loaded from another server
 * (NFR-13); the style sheet turns them grey, so that the fields stand out. Leaflet is used directly, without a React
 * wrapper (ADR-0034). The map fills its container.
 */
export function FieldMap({
  label,
  fields,
  onSelect,
  onSelectNone,
  highlighted,
  goTo,
  state,
  others,
  conflict = false,
  covered = 0,
}: FieldMapProps) {
  const { t } = useTranslation();
  const container = useRef<HTMLDivElement>(null);
  const map = useRef<L.Map | null>(null);
  const content = useRef<L.FeatureGroup | null>(null);
  const labels = useRef<Label[]>([]);
  /** The area to show, until the map has a size to show it in, and the last one shown. */
  const pending = useRef<L.LatLngBounds | null>(null);
  const shown = useRef<L.LatLngBounds | null>(null);
  /** The zoom that shows the whole area, until the user moves the map. */
  const fitted = useRef<number | null>(null);
  /** While the map zooms to an area, Leaflet ignores another one: this shows it afterwards. */
  const zooming = useRef(false);
  const afterZoom = useRef<(() => void) | null>(null);
  const top = useRef(covered);
  /** Refits the map when what covers it changes; during an animation, only after it. */
  const refit = useRef<() => void>(() => {});
  const select = useRef(onSelect);
  useEffect(() => {
    select.current = onSelect;
  }, [onSelect]);
  const selectNone = useRef(onSelectNone);
  useEffect(() => {
    selectNone.current = onSelectNone;
  }, [onSelectNone]);
  const highlight = useRef<L.LayerGroup | null>(null);

  // Before the content is drawn, so that it already keeps clear of the card.
  useEffect(() => {
    if (top.current !== covered) {
      top.current = covered;
      refit.current();
    }
  }, [covered]);

  // The map is created once; its content follows the props below.
  useEffect(() => {
    const element = container.current;
    if (element === null) {
      return undefined;
    }
    const animate = !reducedMotion();
    const created = L.map(element, {
      zoomSnap: 0.5,
      // The observer below does this, also when only the page changes, and has to see the size before.
      trackResize: false,
      zoomAnimation: animate,
      fadeAnimation: animate,
      markerZoomAnimation: animate,
    });
    created.attributionControl.setPrefix(false);
    L.tileLayer("https://tile.openstreetmap.org/{z}/{x}/{y}.png", {
      maxZoom: 19,
      attribution:
        '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a>',
    }).addTo(created);
    content.current = L.featureGroup().addTo(created);
    highlight.current = L.layerGroup().addTo(created);
    created.on("click", () => selectNone.current?.());
    const labelGroup = L.layerGroup().addTo(created);
    created.on("zoomend moveend", () =>
      drawLabels(created, labelGroup, labels.current),
    );
    // The whole world, until there is something to show.
    created.setView([20, 0], 2);
    map.current = created;
    created.on("dragstart keydown", () => {
      fitted.current = null;
    });
    // Leaflet reaches the zoom of an animation only at its end.
    let waiting = false;
    refit.current = () => {
      if (shown.current === null || fitted.current === null) {
        return;
      }
      if (fitted.current === created.getZoom()) {
        waiting = false;
        fitted.current = fitTo(created, shown.current, top.current);
      } else {
        waiting = true;
      }
    };
    created.on("zoomanim", () => {
      zooming.current = true;
    });
    created.on("zoomend", () => {
      zooming.current = false;
      if (afterZoom.current !== null) {
        const show = afterZoom.current;
        afterZoom.current = null;
        waiting = false;
        show();
        return;
      }
      if (waiting) {
        waiting = false;
        refit.current();
        waiting = false;
      }
    });
    const fit = () => {
      const before = created.getSize();
      // Keeps the middle of the map where it is.
      created.invalidateSize();
      if (element.clientWidth === 0) {
        return;
      }
      if (pending.current !== null) {
        fitted.current = fitTo(created, pending.current, top.current);
        pending.current = null;
      } else if (
        // The map got wider or narrower, and still shows what it was fitted to: a user's own view stays.
        shown.current !== null &&
        fitted.current === created.getZoom() &&
        !created.getSize().equals(before)
      ) {
        fitted.current = fitTo(created, shown.current, top.current, false);
      }
    };
    const observer = new ResizeObserver(fit);
    observer.observe(element);
    return () => {
      observer.disconnect();
      created.remove();
      map.current = null;
      content.current = null;
      highlight.current = null;
      labels.current = [];
      shown.current = null;
    };
  }, []);

  useEffect(() => {
    const group = content.current;
    const current = map.current;
    if (group === null || current === null) {
      return;
    }
    group.clearLayers();
    labels.current = [];
    const drawn = (fields ?? [])
      .filter((field): field is MapField & { boundary: Boundary } =>
        Boolean(field.boundary),
      )
      .toSorted((a, b) => orderOf(a) - orderOf(b));
    const bounds = L.latLngBounds([]);
    const onlyBeside = drawn.every((field) => field.beside);
    for (const field of drawn) {
      const { below, outline } = fieldLayers(field);
      if ((!field.beside && !field.outside) || onlyBeside) {
        bounds.extend(outline.getBounds());
      }
      outline.on("click", (event) => {
        // The map would take the same click as one beside the fields.
        L.DomEvent.stopPropagation(event);
        select.current?.(field.id);
      });
      [...below, outline].forEach((layer) => group.addLayer(layer));
      labels.current.push({
        name: field.name,
        className:
          field.trashed || field.unselected
            ? classes.trashedLabel
            : field.marker === "conflict"
              ? classes.conflictLabel
              : classes.label,
        pale: field.pale === true,
        outline,
      });
    }
    // The names of fields that need the user come first where there is not room for all.
    labels.current.reverse();
    for (const layer of [
      ...(state ? stateLayers(state, conflict, false) : []),
      ...(others ?? []).flatMap((other) => stateLayers(other, conflict, true)),
    ]) {
      group.addLayer(layer);
      if (layer instanceof L.Polyline) {
        bounds.extend(layer.getBounds());
      }
    }
    // Choosing another part of a conflict draws the same area again: the map then keeps the user's zoom.
    if (bounds.isValid() && !shown.current?.equals(bounds)) {
      shown.current = bounds;
      if (zooming.current) {
        afterZoom.current = () => {
          fitted.current = fitTo(current, bounds, top.current);
        };
      } else if (current.getContainer().clientWidth > 0) {
        fitted.current = fitTo(current, bounds, top.current);
      } else {
        pending.current = bounds;
      }
    }
    current.fire("moveend");
  }, [fields, state, others, conflict]);

  // After the fields, so that it lies above them.
  useEffect(() => {
    const group = highlight.current;
    if (group === null) {
      return;
    }
    group.clearLayers();
    const boundary =
      highlighted == null
        ? undefined
        : fields?.find(({ id }) => id === highlighted)?.boundary;
    if (boundary) {
      for (const [className, weight] of [
        [classes.lineEdge, 9],
        [classes.line, 5],
      ] as const) {
        group.addLayer(
          polygon(boundary, {
            className,
            weight,
            fill: false,
            interactive: false,
          }),
        );
      }
    }
  }, [fields, highlighted]);

  // Only a new object moves the map, not a change of the fields.
  const gone = useRef<FieldMapProps["goTo"]>(undefined);
  useEffect(() => {
    const current = map.current;
    if (goTo === undefined || goTo === gone.current || current === null) {
      return;
    }
    gone.current = goTo;
    const boundary = fields?.find(({ id }) => id === goTo.id)?.boundary;
    const show = () => {
      if (boundary) {
        if (showField(current, L.latLngBounds(boundary.outer.map(toLatLng)))) {
          // The map stays there when its size changes.
          fitted.current = null;
        }
      } else if (goTo.id === null && shown.current !== null) {
        fitted.current = fitTo(current, shown.current, top.current);
      }
    };
    if (zooming.current) {
      afterZoom.current = show;
    } else if (pending.current === null) {
      show();
    }
  }, [fields, goTo]);

  return (
    <section
      ref={container}
      aria-label={label}
      aria-roledescription={t("map.roleDescription")}
      className={classes.map}
    />
  );
}

/** Moves the map to a field that is out of view or too small to see. Returns whether it had to. */
function showField(map: L.Map, bounds: L.LatLngBounds): boolean {
  const edge = 30;
  const zoom = map.getZoom();
  const northWest = bounds.getNorthWest();
  const southEast = bounds.getSouthEast();
  // Not from the points on the map: those are whole pixels, and a field can be smaller than one.
  const size = map
    .project(southEast, zoom)
    .subtract(map.project(northWest, zoom));
  const pixels = Math.max(size.x, size.y, 0.01);
  // Steps of half a zoom level, as the map has them.
  const closer = pixels < 24 ? Math.ceil(Math.log2(48 / pixels) * 2) / 2 : 0;
  const whole = map.getBoundsZoom(bounds, false, L.point(2 * edge, 2 * edge));
  const target = Math.min(18, zoom + closer, whole);
  const view = map.getSize();
  const topLeft = map.latLngToContainerPoint(northWest);
  const bottomRight = map.latLngToContainerPoint(southEast);
  const inView =
    topLeft.x >= edge &&
    topLeft.y >= edge &&
    bottomRight.x <= view.x - edge &&
    bottomRight.y <= view.y - edge;
  if (inView && target === zoom) {
    return false;
  }
  map.setView(bounds.getCenter(), target);
  return true;
}

/** Shows the whole area, with room for the legend or a card above it. Returns the zoom, which an animation reaches only later. */
function fitTo(
  map: L.Map,
  bounds: L.LatLngBounds,
  covered: number,
  animate?: boolean,
): number {
  // The page may have made the map wider or narrower just now.
  map.invalidateSize({ pan: false });
  // On a narrow map, the legend can take two lines.
  const topLeft = L.point(
    24,
    covered > 0
      ? // Some height is left for the fields, however high the card is.
        Math.max(24, Math.min(covered + 24, map.getSize().y - 36 - 100))
      : map.getSize().x < 480
        ? 68
        : 52,
  );
  const bottomRight = L.point(24, 36);
  const maxZoom = 18;
  map.fitBounds(bounds, {
    paddingTopLeft: topLeft,
    paddingBottomRight: bottomRight,
    maxZoom,
    animate,
  });
  return Math.min(
    maxZoom,
    map.getBoundsZoom(bounds, false, topLeft.add(bottomRight)),
  );
}
