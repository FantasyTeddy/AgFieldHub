import "leaflet/dist/leaflet.css";
import L from "leaflet";
import { useMediaQuery } from "@mantine/hooks";
import { useEffect, useRef } from "react";
import { useTranslation } from "react-i18next";
import type { Boundary, FieldState, Point } from "../api/fields.ts";
import { mapColors as colors } from "./mapColors.ts";

/** A field outline on an overview map. */
export interface MapField {
  id: string;
  name: string;
  boundary: Boundary | null | undefined;
  /** Drawn in its own colour: yellow for an open conflict, darker yellow for a possible duplicate and for entries to review. */
  marker?: "conflict" | "duplicate" | "review";
}

export interface FieldMapProps {
  /** Accessible name of the map. */
  label: string;
  /** Outlines of several fields; each can be selected. */
  fields?: MapField[];
  onSelect?: (id: string) => void;
  /** The content of one field: boundary, holes and guidance lines. */
  state?: FieldState;
  /** A second state drawn dashed on top, for comparison. */
  compare?: FieldState;
  /** A third state drawn dotted, for example the current value of a conflict's part that was changed again later. */
  later?: FieldState;
  height?: number;
  /**
   * For a map that is passed while scrolling a page, such as the one on the dashboard: the mouse wheel scrolls the page
   * and does not zoom the map. The zoom buttons and the keyboard still do.
   */
  passive?: boolean;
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

/**
 * The layers of a field's content. The current state has its boundary and its guidance lines in their own colours; a
 * compared state is drawn dashed in one colour.
 */
function stateLayers(
  state: FieldState,
  boundaryColor: string,
  lineColor: string,
  dashArray?: string,
) {
  const dashed = dashArray !== undefined;
  const layers: L.Layer[] = [];
  if (state.boundary) {
    layers.push(
      polygon(state.boundary, {
        color: boundaryColor,
        weight: 2,
        fillOpacity: dashed ? 0 : 0.15,
        dashArray,
      }),
    );
  }
  for (const line of state.guidanceLines) {
    layers.push(
      L.polyline(line.points.map(toLatLng), {
        color: lineColor,
        weight: 3,
        dashArray,
      }).bindTooltip(asText(line.name)),
    );
  }
  return layers;
}

/**
 * A map with OpenStreetMap as background (UI-06). The map images are the only resources loaded from another server
 * (NFR-13). Leaflet is used directly, without a React wrapper (ADR-0034).
 */
export function FieldMap({
  label,
  fields,
  onSelect,
  state,
  compare,
  later,
  height = 320,
  passive = false,
}: FieldMapProps) {
  const { t } = useTranslation();
  // On phones, a lower map leaves room to scroll the page past it.
  const phone = useMediaQuery("(max-width: 48em)", undefined, {
    getInitialValueInEffect: false,
  });
  const container = useRef<HTMLDivElement>(null);
  const map = useRef<L.Map | null>(null);
  const content = useRef<L.FeatureGroup | null>(null);
  const select = useRef(onSelect);
  useEffect(() => {
    select.current = onSelect;
  }, [onSelect]);

  // The map is created once; its content follows the props below.
  useEffect(() => {
    if (container.current === null) {
      return undefined;
    }
    const created = L.map(container.current, { zoomSnap: 0.5 });
    L.tileLayer("https://tile.openstreetmap.org/{z}/{x}/{y}.png", {
      maxZoom: 19,
      attribution:
        '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a>',
    }).addTo(created);
    content.current = L.featureGroup().addTo(created);
    map.current = created;
    return () => {
      created.remove();
      map.current = null;
      content.current = null;
    };
  }, []);

  useEffect(() => {
    const group = content.current;
    const current = map.current;
    if (group === null || current === null) {
      return;
    }
    group.clearLayers();
    for (const field of fields ?? []) {
      if (!field.boundary) {
        continue;
      }
      const layer = polygon(field.boundary, {
        color: field.marker ? colors[field.marker] : colors.field,
        weight: 2,
        fillOpacity: 0.2,
      }).bindTooltip(asText(field.name));
      layer.on("click", () => select.current?.(field.id));
      group.addLayer(layer);
    }
    if (state) {
      stateLayers(state, colors.field, colors.line).forEach((layer) =>
        group.addLayer(layer),
      );
    }
    if (compare) {
      stateLayers(compare, colors.compare, colors.compare, "6 6").forEach(
        (layer) => group.addLayer(layer),
      );
    }
    if (later) {
      stateLayers(later, colors.later, colors.later, "2 6").forEach((layer) =>
        group.addLayer(layer),
      );
    }
    const bounds = group.getBounds();
    if (bounds.isValid()) {
      current.fitBounds(bounds, { padding: [16, 16] });
    } else {
      current.setView([47, 8], 6);
    }
  }, [fields, state, compare, later]);

  useEffect(() => {
    if (passive) {
      map.current?.scrollWheelZoom.disable();
    } else {
      map.current?.scrollWheelZoom.enable();
    }
  }, [passive]);

  const mapHeight = phone ? Math.min(height, 260) : height;
  useEffect(() => {
    map.current?.invalidateSize();
  }, [mapHeight]);

  return (
    <section
      ref={container}
      aria-label={label}
      aria-roledescription={t("map.roleDescription")}
      style={{
        height: mapHeight,
        width: "100%",
        borderRadius: 8,
        zIndex: 0,
      }}
    />
  );
}
