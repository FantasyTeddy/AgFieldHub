import {
  Alert,
  Button,
  Checkbox,
  CloseButton,
  FileButton,
  Group,
  Text,
  TextInput,
  Title,
} from "@mantine/core";
import { notifications } from "@mantine/notifications";
import {
  IconChevronDown,
  IconFilter,
  IconSearch,
  IconUpload,
} from "@tabler/icons-react";
import { useSuspenseQuery } from "@tanstack/react-query";
import {
  memo,
  useCallback,
  useDeferredValue,
  useEffect,
  useMemo,
  useRef,
  useState,
  type DragEvent,
} from "react";
import { Trans, useTranslation } from "react-i18next";
import { useNavigate } from "react-router";
import { useFarmId, useFarmPath } from "../../api/farms.ts";
import { fieldsQuery, type FieldListItem } from "../../api/fields.ts";
import {
  useImport,
  useReadFile,
  type ImportArea,
  type ImportFault,
  type ImportPreview,
} from "../../api/import.ts";
import { ErrorAlert } from "../../components/ErrorText.tsx";
import type { FieldMapProps, MapField } from "../../components/FieldMap.tsx";
import { FieldShape } from "../../components/FieldShape.tsx";
import type { LegendItem } from "../../components/MapLegend.tsx";
import { Page } from "../../components/Page.tsx";
import list from "../../components/PanelList.module.css";
import { useErrorText } from "../../components/useErrorText.ts";
import { useFormat } from "../../i18n/format.ts";
import { useFocusAfterChange } from "../../layout/focus.ts";
import { StageMap } from "../../layout/Stage.tsx";
import { useOverviewLegend } from "../fields/legend.ts";
import { toMapFields } from "../fields/marker.ts";
import { FilterPills } from "./FilterPills.tsx";
import { FilterWindow } from "./FilterWindow.tsx";
import classes from "./ImportPage.module.css";
import {
  cleanName,
  emptyPattern,
  isEmptyPattern,
  nameKey,
  numberNames,
  patternName,
  type NamePattern,
} from "./names.ts";
import { Names } from "./Names.tsx";
import {
  firstOfEach,
  fitsFilter,
  fitsSearch,
  foundIn,
  wordsOf,
  type ColumnFilter,
} from "./narrowing.ts";
import { useGradual } from "./useGradual.ts";

/** A file, chosen or dropped. */
function ChooseFile({
  fields,
  reading,
  onChoose,
}: {
  fields: FieldListItem[];
  reading: ReturnType<typeof useReadFile>;
  onChoose: (file: File | null | undefined) => void;
}) {
  const { t } = useTranslation();
  const inFarm = useFarmPath();
  const navigate = useNavigate();
  const [over, setOver] = useState(false);
  const resetInput = useRef<() => void>(null);
  const mapFields = useMemo(() => toMapFields(fields), [fields]);
  const legend = useOverviewLegend(mapFields);
  const drag = (event: DragEvent, isOver: boolean) => {
    event.preventDefault();
    setOver(isOver);
  };
  return (
    <>
      <StageMap
        label={t("fields.mapLabel")}
        fields={mapFields}
        onSelect={(id) => void navigate(inFarm(`/fields/${id}`))}
        legend={legend}
      />
      <div
        className={classes.drop}
        data-over={over || undefined}
        onDragOver={(event) => drag(event, true)}
        onDragLeave={(event) => drag(event, false)}
        onDrop={(event) => {
          drag(event, false);
          onChoose(event.dataTransfer.files[0]);
        }}
      >
        <IconUpload size={30} aria-hidden />
        <FileButton
          accept=".zip,application/zip"
          resetRef={resetInput}
          onChange={(file) => {
            onChoose(file);
            // Otherwise the browser ignores the same file, for example after it was repaired.
            resetInput.current?.();
          }}
        >
          {(props) => (
            <Button {...props} loading={reading.isPending}>
              {t("import.choose")}
            </Button>
          )}
        </FileButton>
        <Text size="sm" c="dimmed">
          {t("import.drop")}
        </Text>
      </div>
      <ErrorAlert error={reading.error} />
      <Text size="sm" c="dimmed">
        {t("import.shapefileHelp")}
      </Text>
      <Text size="sm" c="dimmed">
        {t("import.help")}
      </Text>
    </>
  );
}

/** The rows that cannot be imported, with the reasons. */
function Faults({ faults }: { faults: ImportFault[] }) {
  const { t } = useTranslation();
  return (
    <details className={classes.faults}>
      <summary>
        {t("import.faults.title", { count: faults.length })}
        <IconChevronDown size={18} aria-hidden />
      </summary>
      <ul>
        {faults.map((fault) => (
          <li key={fault.row}>
            {t(`import.faults.${fault.kind}`, { row: fault.row })}
          </li>
        ))}
      </ul>
    </details>
  );
}

/** What the positions of a file mean for a tractor, for datums that move with their continent (IO-09). */
function DatumNote({ datum }: { datum: string }) {
  const { t } = useTranslation();
  return (
    <Alert color="gray" py={10} px={14}>
      <b>{t("import.datum.title", { datum })}</b>{" "}
      {t(datum === "ETRS89" ? "import.datum.upTo1" : "import.datum.upTo2", {
        datum,
      })}
    </Alert>
  );
}

interface Row {
  index: number;
  area: ImportArea;
  /** The name of the field, with a number if it occurs more than once. */
  name: string;
  /** The name before the number, which can be changed. */
  base: string;
  /** The name from the columns, if the user typed another one. */
  insteadOf: string | undefined;
  selected: boolean;
  /** Chosen on the map or in the list. */
  highlighted: boolean;
  /** The farm has a field with this name. */
  nameExists: boolean;
  /** The name of the area with the same boundary that comes before in the file. */
  repeats: string | undefined;
  /** The values a search found it by. */
  found: string;
}

/** The user asked to change the name: the input gets the focus as soon as it is there. */
const focusOnce = (input: HTMLInputElement | null) => input?.focus();

const rowId = (index: number) => `area-${index}`;

/**
 * Runs an action when an input is left. Rows that move or a map that is drawn again while the mouse button is down would
 * lose the click, so the action waits for its end if the click is in the list or on the map.
 */
function useAfterClick(active: boolean) {
  const pressed = useRef<EventTarget | null>(null);
  useEffect(() => {
    if (!active) {
      return undefined;
    }
    const down = (event: MouseEvent) => {
      pressed.current = event.target;
    };
    const up = () => {
      pressed.current = null;
    };
    window.addEventListener("mousedown", down, true);
    window.addEventListener("mouseup", up, true);
    return () => {
      window.removeEventListener("mousedown", down, true);
      window.removeEventListener("mouseup", up, true);
      pressed.current = null;
    };
  }, [active]);
  return (action: () => void) => {
    if (
      pressed.current instanceof Element &&
      pressed.current.closest("li, .leaflet-container")
    ) {
      // The click comes directly after the mouse button is released.
      window.addEventListener("mouseup", () => setTimeout(action), {
        capture: true,
        once: true,
      });
    } else {
      action();
    }
  };
}

const AreaRow = memo(function AreaRow({
  index,
  area,
  name,
  base,
  insteadOf,
  selected,
  highlighted,
  nameExists,
  repeats,
  found,
  onSelect,
  onHighlight,
  onShowValues,
  onRename,
}: Row & {
  onSelect: (index: number, selected: boolean) => void;
  onHighlight: (index: number, highlighted: boolean) => void;
  /** Opens the table of values, if there is one; the button gets the focus back afterwards. */
  onShowValues: ((button: HTMLElement) => void) | undefined;
  onRename: (index: number, name: string) => void;
}) {
  const { t } = useTranslation();
  const format = useFormat();
  const [editing, setEditing] = useState(false);
  const afterClick = useAfterClick(editing);
  const selectId = `select-${index}`;
  const button = useRef<HTMLButtonElement>(null);
  // After changing the name with the keyboard, the focus goes back to its button.
  const refocus = useRef(false);
  useEffect(() => {
    if (!editing && refocus.current) {
      refocus.current = false;
      button.current?.focus();
    }
  }, [editing]);
  const save = (value: string) => {
    setEditing(false);
    if (value !== base) {
      onRename(index, value);
    }
  };
  const shape = <FieldShape boundary={area.boundary} size={36} />;
  const size = (
    <Text component="span" className={classes.size}>
      {format.area(area.area)}
    </Text>
  );
  return (
    <li
      className={classes.area}
      id={rowId(index)}
      aria-current={highlighted || undefined}
    >
      <label className={classes.select} htmlFor={selectId}>
        <Checkbox
          id={selectId}
          color="var(--app-main)"
          iconColor="var(--app-on-main)"
          aria-label={name}
          checked={selected}
          onChange={(event) => onSelect(index, event.currentTarget.checked)}
        />
      </label>
      {editing ? (
        <div className={classes.field}>
          {shape}
          <TextInput
            ref={focusOnce}
            defaultValue={base}
            maxLength={100}
            aria-label={t("import.name")}
            onFocus={(event) => event.currentTarget.select()}
            onBlur={(event) => {
              const { value } = event.currentTarget;
              afterClick(() => save(value));
            }}
            onKeyDown={(event) => {
              if (event.key === "Enter" && !event.nativeEvent.isComposing) {
                // The button that gets the focus would take the same key press as a click.
                event.preventDefault();
                save(event.currentTarget.value);
                refocus.current = true;
              } else if (event.key === "Escape") {
                setEditing(false);
                refocus.current = true;
              }
            }}
          />
          {size}
        </div>
      ) : (
        <button
          type="button"
          className={classes.field}
          aria-pressed={highlighted}
          onClick={() => onHighlight(index, !highlighted)}
        >
          {shape}
          <span className={classes.name}>
            <b>{name}</b>
            {area.existing && (
              <small>
                <Trans
                  i18nKey="import.sameAsExisting"
                  values={{ name: area.existing.name }}
                  components={{ b: <b /> }}
                />
              </small>
            )}
            {repeats !== undefined && (
              <small>
                <Trans
                  i18nKey="import.sameInFile"
                  values={{ name: repeats }}
                  components={{ b: <b /> }}
                />
              </small>
            )}
            {nameExists && <small>{t("import.nameExists")}</small>}
            {area.parts > 1 && (
              <small data-dimmed>
                {t(area.tiny ? "import.tinyPart" : "import.part", {
                  part: area.part,
                  parts: area.parts,
                })}
              </small>
            )}
            {insteadOf !== undefined && (
              <small data-dimmed>
                {t("import.insteadOf", { name: insteadOf })}
              </small>
            )}
            {found && <small data-dimmed>{found}</small>}
          </span>
          {size}
        </button>
      )}
      {highlighted && !editing && (
        <div className={classes.fieldActions}>
          <Button
            ref={button}
            variant="default"
            size="xs"
            onClick={() => setEditing(true)}
          >
            {t("import.rename")}
          </Button>
          {onShowValues && (
            <Button
              variant="default"
              size="xs"
              aria-haspopup="dialog"
              onClick={(event) => onShowValues(event.currentTarget)}
            >
              {t("import.showValues")}
            </Button>
          )}
        </div>
      )}
    </li>
  );
});

/** Which areas are imported and how they are called; everything else follows from that. */
function useAreas(
  preview: ImportPreview,
  fields: FieldListItem[],
  filter: ColumnFilter,
) {
  const { t } = useTranslation();
  const { areas } = preview;
  const [pattern, setPattern] = useState<NamePattern>(emptyPattern);
  const [typed, setTyped] = useState<ReadonlyMap<number, string>>(new Map());
  // What the user selected or left out, also of areas the filter leaves out now; the rest follows the rules.
  const [chosen, setChosen] = useState<ReadonlyMap<number, boolean>>(new Map());
  const existing = useMemo(
    () => new Set(fields.map((field) => nameKey(field.name.trim()))),
    [fields],
  );
  // Numbered names go on after those the farm has from an earlier import. They do not change while the page is open.
  const [offset] = useState(() =>
    Math.max(
      0,
      ...fields.map(({ name }) => {
        const number = Number(/\d{1,6}$/.exec(name)?.[0] ?? 0);
        return nameKey(name) === nameKey(t("import.numbered", { number }))
          ? number
          : 0;
      }),
    ),
  );
  const numbered = useMemo(
    () =>
      areas.map((_, index) =>
        t("import.numbered", { number: offset + index + 1 }),
      ),
    [areas, offset, t],
  );

  const firsts = useMemo(() => firstOfEach(areas, filter), [areas, filter]);
  // Typing stays quick with thousands of areas: their names follow.
  const from = useDeferredValue(pattern);
  const resolve = useCallback(
    (wanted: NamePattern) => {
      const fromColumns = areas.map(
        (area, index) =>
          (isEmptyPattern(wanted) ? "" : patternName(wanted, area.values)) ||
          (numbered[index] ?? ""),
      );
      const base = fromColumns.map((name, index) => typed.get(index) ?? name);
      const selected = areas.map(
        (area, index) =>
          fitsFilter(area, filter) &&
          (chosen.get(index) ??
            !(
              area.existing !== null ||
              firsts[index] !== index ||
              area.tiny ||
              existing.has(nameKey(base[index] ?? ""))
            )),
      );
      const names = numberNames(
        base,
        (index) => selected[index] ?? false,
        existing,
      );
      return { fromColumns, base, selected, names };
    },
    [areas, filter, firsts, numbered, typed, chosen, existing],
  );
  const current = useMemo(() => resolve(from), [resolve, from]);

  const select = useCallback((indexes: number[], value: boolean) => {
    setChosen((before) => {
      const next = new Map(before);
      indexes.forEach((index) => next.set(index, value));
      return next;
    });
  }, []);
  const rename = useCallback((index: number, name: string) => {
    setTyped((before) => {
      const next = new Map(before);
      const clean = cleanName(name);
      if (clean) {
        next.set(index, clean);
      } else {
        // Without a text, the name comes from the columns again.
        next.delete(index);
      }
      return next;
    });
  }, []);
  return {
    ...current,
    /** What to import. The names are those of the last key press, also if the page does not show them yet. */
    choices: () => {
      const { selected, names } = resolve(pattern);
      return areas.flatMap((area, index) =>
        selected[index]
          ? [{ row: area.row, part: area.part, name: names[index] ?? "" }]
          : [],
      );
    },
    firsts,
    existing,
    pattern,
    setPattern,
    typed,
    select,
    rename,
  };
}

/** After the file: how the fields are called, and which of them are imported. */
function CheckAreas({
  file,
  preview,
  fields,
  onOther,
}: {
  file: File;
  preview: ImportPreview;
  fields: FieldListItem[];
  onOther: () => void;
}) {
  const { t } = useTranslation();
  const inFarm = useFarmPath();
  const navigate = useNavigate();
  const { areas, columns } = preview;
  const [filter, setFilter] = useState<ColumnFilter>(new Map());
  const {
    names,
    base,
    fromColumns,
    selected,
    choices,
    firsts,
    existing,
    pattern,
    setPattern,
    typed,
    select,
    rename,
  } = useAreas(preview, fields, filter);
  const save = useImport(file);
  const errorText = useErrorText();
  const open = useRef(false);
  useEffect(() => {
    open.current = true;
    return () => {
      open.current = false;
    };
  }, []);

  const [search, setSearch] = useState("");
  // A column with the same value for all fields tells nothing about any of them.
  const offered = useMemo(
    () =>
      columns
        .map((_, column) => column)
        .filter((column) => {
          const values = new Set(
            areas.map((area) => area.values[column]?.trim() ?? ""),
          );
          return areas.length === 1 ? !values.has("") : values.size > 1;
        }),
    [columns, areas],
  );

  const [filtering, setFiltering] = useState(false);
  const [startWith, setStartWith] = useState<number | null>(null);
  const filterButton = useRef<HTMLButtonElement>(null);
  /** What opened the window, if it was not the filter button. */
  const opener = useRef<HTMLElement | null>(null);
  const wasFiltering = useRef(false);
  useEffect(() => {
    if (wasFiltering.current && !filtering) {
      // The row may be gone: the filter can leave its field out.
      const back = opener.current?.isConnected
        ? opener.current
        : filterButton.current;
      back?.focus();
      opener.current = null;
    }
    wasFiltering.current = filtering;
  }, [filtering]);
  const hasTable = offered.length > 0 && areas.length > 1;
  const showValues = useCallback((button: HTMLElement) => {
    opener.current = button;
    setStartWith(null);
    setFiltering(true);
  }, []);

  // The filter decides what can be imported: the list, the map, the names and the button show only that.
  const filtered = useMemo(() => {
    const isKnown = (index: number) =>
      areas[index]?.existing !== null ||
      existing.has(nameKey(base[index] ?? ""));
    const first = (index: number) => firsts[index] ?? index;
    return (
      areas
        .flatMap((area, index) => (fitsFilter(area, filter) ? [index] : []))
        // Those the farm has come first, and a repeated boundary after the area it repeats.
        .toSorted(
          (a, b) =>
            Number(isKnown(first(b))) - Number(isKnown(first(a))) ||
            first(a) - first(b) ||
            a - b,
        )
    );
  }, [areas, base, existing, filter, firsts]);
  // The search only finds areas in the list. Typing stays quick with thousands of them: the list and the map follow.
  const words = useDeferredValue(search);
  const searching = words.trim() !== "";
  const shown = useMemo(() => {
    const wanted = wordsOf(words);
    return wanted.length === 0
      ? filtered
      : filtered.filter((index) => {
          const area = areas[index];
          return (
            area !== undefined && fitsSearch(area, names[index] ?? "", wanted)
          );
        });
  }, [areas, names, filtered, words]);
  const candidates = useCallback(
    (column: number) =>
      areas.filter((area) => fitsFilter(area, filter, column)),
    [areas, filter],
  );
  const { shown: listed, end, reveal } = useGradual(shown);

  // A click on a field highlights it on the map and in the list. Only the ticks select, so that no click on the map leaves
  // one out.
  const [clicked, setClicked] = useState<number | null>(null);
  const highlighted =
    clicked !== null && filtered.includes(clicked) ? clicked : null;
  useEffect(() => {
    if (highlighted !== null) {
      document
        .getElementById(rowId(highlighted))
        ?.scrollIntoView({ block: "nearest" });
    }
  }, [highlighted]);

  // From the list, the map goes to the field, and back to all of them. A click on the map does not move it.
  const [goTo, setGoTo] = useState<FieldMapProps["goTo"]>();
  const highlight = useCallback((index: number, value: boolean) => {
    setClicked(value ? index : null);
    setGoTo({ id: value ? String(index) : null });
  }, []);

  const count = selected.filter(Boolean).length;
  const shownSelected = shown.filter((index) => selected[index]).length;
  const allSelected = shown.length > 0 && shownSelected === shown.length;
  const searchInput = useRef<HTMLInputElement>(null);
  const selectOne = useCallback(
    (index: number, value: boolean) => select([index], value),
    [select],
  );
  const toImport = useMemo(
    () => filtered.filter((index) => selected[index]),
    [filtered, selected],
  );
  const equal = useMemo(() => {
    const counts = new Map<string, number>();
    const keys = toImport.map((index) => nameKey(base[index] ?? ""));
    keys.forEach((key) => counts.set(key, (counts.get(key) ?? 0) + 1));
    return keys.filter((key) => (counts.get(key) ?? 0) > 1).length;
  }, [toImport, base]);
  const fittingAreas = useMemo(
    () => areas.filter((area) => fitsFilter(area, filter)),
    [areas, filter],
  );
  const examples = (toImport.length > 0 ? toImport : filtered)
    .slice(0, 3)
    .map((index) => names[index] ?? "");

  const mapFields = useMemo<MapField[]>(() => {
    const found = new Set(shown);
    return [
      ...fields.map(({ id, name, boundary }) => ({
        id,
        name,
        boundary,
        pale: true,
        beside: true,
      })),
      ...filtered.map((index) => ({
        id: String(index),
        name: names[index] ?? "",
        boundary: areas[index]?.boundary,
        unselected: !selected[index],
        // The map zooms to what the search finds.
        outside: found.size > 0 && !found.has(index),
      })),
    ];
  }, [fields, filtered, shown, names, areas, selected]);
  const legend: LegendItem[] = [
    ...(count > 0
      ? [{ look: "field" as const, label: t("import.legend.selected") }]
      : []),
    ...(count < filtered.length
      ? [{ look: "other" as const, label: t("import.legend.unselected") }]
      : []),
    ...(fields.some((field) => field.boundary)
      ? [{ look: "pale" as const, label: t("import.legend.existing") }]
      : []),
  ];

  const importFields = () => {
    save
      .mutateAsync(choices())
      .then((imported) => {
        notifications.show({
          color: "green",
          message: t("import.done", { count: imported }),
        });
        // Who left the page meanwhile stays where they are.
        return open.current ? navigate(inFarm("/fields")) : undefined;
      })
      .catch((error: unknown) => {
        if (!open.current) {
          notifications.show({ color: "red", message: errorText(error) });
        }
      });
  };

  return (
    <>
      <StageMap
        label={t("import.mapLabel")}
        fields={mapFields}
        onSelect={(id) => {
          const index = Number(id);
          if (areas[index] !== undefined) {
            setClicked(index === highlighted ? null : index);
            reveal(shown.indexOf(index) + 1);
          }
        }}
        onSelectNone={() => setClicked(null)}
        highlighted={highlighted === null ? null : String(highlighted)}
        goTo={goTo}
        comparing
        legend={legend}
      />
      <Group gap="xs" mt={-12}>
        <Text c="dimmed" className={classes.fileName}>
          {file.name}
        </Text>
        <Button
          variant="subtle"
          size="compact-sm"
          disabled={save.isPending}
          onClick={onOther}
        >
          {t("import.other")}
        </Button>
      </Group>
      {preview.faults.length > 0 && <Faults faults={preview.faults} />}
      {preview.datum && <DatumNote datum={preview.datum} />}
      {areas.length > 0 && (
        <>
          {offered.length > 0 && (
            <Names
              areas={fittingAreas}
              columns={columns}
              offered={offered}
              pattern={pattern}
              examples={
                filtered.length > examples.length
                  ? [...examples, "…"]
                  : examples
              }
              equal={equal}
              onChange={setPattern}
            />
          )}
          <section aria-labelledby="selected-title">
            <Group justify="space-between" wrap="nowrap" gap="sm">
              <Title order={2} id="selected-title">
                {t("import.selected", {
                  count: filtered.length,
                  selected: count,
                })}
              </Title>
              {hasTable && (
                <Button
                  ref={filterButton}
                  style={{ flex: "none" }}
                  variant={filter.size > 0 ? "light" : "default"}
                  color={filter.size > 0 ? "green" : undefined}
                  leftSection={<IconFilter size={18} aria-hidden />}
                  aria-haspopup="dialog"
                  onClick={() => {
                    setStartWith(null);
                    setFiltering(true);
                  }}
                >
                  {t("import.filter.title")}
                </Button>
              )}
            </Group>
            {filter.size > 0 && (
              <Group gap={8} mt={10}>
                <FilterPills
                  columns={columns}
                  filter={filter}
                  onOpen={(column) => {
                    setStartWith(column);
                    setFiltering(true);
                  }}
                  onChange={(next) => {
                    setFilter(next);
                    filterButton.current?.focus();
                  }}
                />
              </Group>
            )}
            <Group gap="xs" wrap="nowrap" mt={10}>
              <TextInput
                className={classes.grow}
                ref={searchInput}
                placeholder={t("import.search")}
                aria-label={t("import.search")}
                leftSection={<IconSearch size={18} aria-hidden />}
                rightSection={
                  search !== "" && (
                    <CloseButton
                      aria-label={t("import.clearSearch")}
                      onClick={() => {
                        setSearch("");
                        searchInput.current?.focus();
                      }}
                    />
                  )
                }
                value={search}
                onChange={(event) => setSearch(event.currentTarget.value)}
              />
            </Group>
            {shown.length === 0 ? (
              <Text c="dimmed" mt="md" component="output" display="block">
                {t("import.noMatch")}
              </Text>
            ) : (
              <>
                <Checkbox
                  className={classes.all}
                  color="var(--app-main)"
                  iconColor="var(--app-on-main)"
                  label={
                    searching
                      ? t("import.allFound", { count: shown.length })
                      : t("import.all")
                  }
                  checked={allSelected}
                  indeterminate={shownSelected > 0 && !allSelected}
                  onChange={() => select(shown, !allSelected)}
                />
                <ul className={list.list} aria-label={t("import.list")}>
                  {listed.map((index) => {
                    const area = areas[index];
                    const name = names[index];
                    if (area === undefined || name === undefined) {
                      return null;
                    }
                    return (
                      <AreaRow
                        key={index}
                        index={index}
                        area={area}
                        name={name}
                        base={base[index] ?? ""}
                        insteadOf={
                          typed.has(index) ? fromColumns[index] : undefined
                        }
                        selected={selected[index] ?? false}
                        highlighted={index === highlighted}
                        nameExists={existing.has(nameKey(base[index] ?? ""))}
                        repeats={
                          firsts[index] === index
                            ? undefined
                            : names[firsts[index] ?? index]
                        }
                        found={foundIn(area, name, wordsOf(words))
                          .map(
                            (column) =>
                              `${columns[column]}: ${area.values[column]}`,
                          )
                          .join(", ")}
                        onSelect={selectOne}
                        onHighlight={highlight}
                        onShowValues={hasTable ? showValues : undefined}
                        onRename={rename}
                      />
                    );
                  })}
                  <li ref={end} aria-hidden />
                </ul>
              </>
            )}
          </section>
          <div className={list.actions}>
            <ErrorAlert error={save.error} />
            <Text size="sm" ta="center" mb={8}>
              {t("import.names.final")}
            </Text>
            <Button
              fullWidth
              disabled={count === 0}
              loading={save.isPending}
              onClick={importFields}
            >
              {count === 0
                ? t("import.action")
                : t("import.actionCount", { count })}
            </Button>
          </div>
        </>
      )}
      {filtering && (
        <FilterWindow
          columns={columns}
          offered={offered}
          areas={areas}
          names={names}
          fitting={filtered}
          highlighted={highlighted}
          candidates={candidates}
          filter={filter}
          startWith={startWith}
          onChange={setFilter}
          onClose={() => setFiltering(false)}
        />
      )}
    </>
  );
}

/**
 * Imports fields from a file (IO-07, ADR-0039). First the file is chosen and read, then the names and the fields are
 * chosen on one page. Nothing is stored before the user confirms.
 */
export function ImportPage() {
  const { t } = useTranslation();
  const inFarm = useFarmPath();
  const { data: fields } = useSuspenseQuery(fieldsQuery(useFarmId()));
  const reading = useReadFile();
  const { data } = reading;
  useFocusAfterChange(data);
  return (
    <Page
      title={t("import.title")}
      back={{ to: inFarm("/fields"), label: t("fields.back") }}
    >
      {data ? (
        <CheckAreas
          file={data.file}
          preview={data.preview}
          fields={fields}
          onOther={() => reading.reset()}
        />
      ) : (
        <ChooseFile
          fields={fields}
          reading={reading}
          onChoose={(file) => {
            if (file && !reading.isPending) {
              reading.mutate(file);
            }
          }}
        />
      )}
    </Page>
  );
}
