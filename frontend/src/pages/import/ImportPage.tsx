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
  IconPencil,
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
import type { MapField } from "../../components/FieldMap.tsx";
import { FieldShape } from "../../components/FieldShape.tsx";
import type { LegendItem } from "../../components/MapLegend.tsx";
import { Page } from "../../components/Page.tsx";
import list from "../../components/PanelList.module.css";
import { useFormat } from "../../i18n/format.ts";
import { useFocusAfterChange } from "../../layout/focus.ts";
import { StageMap } from "../../layout/Stage.tsx";
import { useOverviewLegend } from "../fields/legend.ts";
import { toMapFields } from "../fields/marker.ts";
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
import { NamesWindow } from "./NamesWindow.tsx";
import {
  fitsFilter,
  fitsSearch,
  foundIn,
  wordsOf,
  type ColumnFilter,
} from "./narrowing.ts";
import { useGradual } from "./useGradual.ts";

/** The first step: a file, chosen or dropped. */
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
        <FileButton accept=".zip,application/zip" onChange={onChoose}>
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
  /** The farm has a field with this name. */
  nameExists: boolean;
  /** The name of the area with the same boundary that comes before in the file. */
  repeats: string | undefined;
  /** The values a search found it by. */
  found: string;
}

/** The user asked to change the name: the input gets the focus as soon as it is there. */
const focusOnce = (input: HTMLInputElement | null) => input?.focus();

const AreaRow = memo(function AreaRow({
  index,
  area,
  name,
  base,
  insteadOf,
  selected,
  nameExists,
  repeats,
  found,
  onSelect,
  onRename,
}: Row & {
  onSelect: (index: number, selected: boolean) => void;
  onRename: (index: number, name: string) => void;
}) {
  const { t } = useTranslation();
  const format = useFormat();
  const [editing, setEditing] = useState(false);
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
  return (
    <li className={classes.area}>
      <label className={classes.select} htmlFor={selectId}>
        <Checkbox
          id={selectId}
          color="var(--app-main)"
          iconColor="var(--app-on-main)"
          aria-label={name}
          checked={selected}
          onChange={(event) => onSelect(index, event.currentTarget.checked)}
        />
        <FieldShape boundary={area.boundary} size={36} />
      </label>
      {editing ? (
        <TextInput
          ref={focusOnce}
          defaultValue={base}
          maxLength={100}
          aria-label={t("import.name")}
          onFocus={(event) => event.currentTarget.select()}
          onBlur={(event) => save(event.currentTarget.value)}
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
      ) : (
        <button
          ref={button}
          type="button"
          className={classes.name}
          title={t("import.rename")}
          onClick={() => setEditing(true)}
        >
          <span>
            <b>{name}</b> <IconPencil size={16} aria-hidden />
          </span>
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
        </button>
      )}
      <Text component="span" className={classes.size}>
        {format.area(area.area)}
      </Text>
    </li>
  );
});

/** Which areas are imported and how they are called; everything else follows from that. */
function useAreas(preview: ImportPreview, fields: FieldListItem[]) {
  const { t } = useTranslation();
  const { areas } = preview;
  const [pattern, setPattern] = useState<NamePattern>(emptyPattern);
  const [typed, setTyped] = useState<ReadonlyMap<number, string>>(new Map());
  // What the user selected or left out; the rest follows the rules.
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

  const namesFor = useCallback(
    (from: NamePattern) => {
      const fromColumns = areas.map(
        (area, index) =>
          (isEmptyPattern(from) ? "" : patternName(from, area.values)) ||
          (numbered[index] ?? ""),
      );
      const base = fromColumns.map((name, index) => typed.get(index) ?? name);
      const selected = areas.map(
        (area, index) =>
          chosen.get(index) ??
          !(
            area.existing !== null ||
            area.sameAs !== null ||
            area.tiny ||
            existing.has(nameKey(base[index] ?? ""))
          ),
      );
      const names = numberNames(
        base,
        (index) => selected[index] ?? false,
        existing,
      );
      return { fromColumns, base, selected, names };
    },
    [areas, numbered, typed, chosen, existing],
  );
  const current = useMemo(() => namesFor(pattern), [namesFor, pattern]);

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
    existing,
    pattern,
    setPattern,
    typed,
    namesFor,
    select,
    rename,
  };
}

/** The names: only numbered so far, or how they are put together. */
function Names({
  pattern,
  columns,
  onChange,
  button,
}: {
  pattern: NamePattern;
  columns: string[];
  onChange: () => void;
  button: React.Ref<HTMLButtonElement>;
}) {
  const { t } = useTranslation();
  const isSet = !isEmptyPattern(pattern);
  return (
    <section aria-labelledby="names-title">
      <Title order={2} id="names-title">
        {t("import.names.heading")}
      </Title>
      {!isSet && (
        <Text size="sm" mt={2} mb={10}>
          {t("import.names.fromColumns")}
        </Text>
      )}
      <Group
        wrap="nowrap"
        align="flex-start"
        justify="space-between"
        mt={isSet ? 8 : 0}
      >
        {isSet && (
          <span className={classes.patternLine}>
            {pattern.texts.map((text, index) => {
              const column = pattern.columns[index];
              return (
                <span key={index}>
                  {text}
                  {column !== undefined && (
                    <span className={classes.pill}>{columns[column]}</span>
                  )}
                </span>
              );
            })}
          </span>
        )}
        <Button
          ref={button}
          variant="default"
          onClick={onChange}
          style={{ flex: "none" }}
        >
          {t(isSet ? "import.names.change" : "import.names.title")}
        </Button>
      </Group>
    </section>
  );
}

/** The second step: choosing and naming the fields. */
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
  const {
    names,
    base,
    fromColumns,
    selected,
    existing,
    pattern,
    setPattern,
    typed,
    namesFor,
    select,
    rename,
  } = useAreas(preview, fields);
  const save = useImport(file);

  const [search, setSearch] = useState("");
  const [filter, setFilter] = useState<ColumnFilter>(new Map());
  const [open, setOpen] = useState<"names" | "filter" | null>(null);
  const [startWith, setStartWith] = useState<number | null>(null);
  const filterButton = useRef<HTMLButtonElement>(null);
  const namesButton = useRef<HTMLButtonElement>(null);
  const opened = useRef<"names" | "filter" | null>(null);
  useEffect(() => {
    if (open === null && opened.current !== null) {
      (opened.current === "names"
        ? namesButton
        : filterButton
      ).current?.focus();
    }
    opened.current = open;
  }, [open]);

  // Typing stays quick with thousands of fields: the list and the map follow.
  const words = useDeferredValue(search);
  const shown = useMemo(() => {
    const wanted = wordsOf(words);
    const isKnown = (index: number) =>
      areas[index]?.existing !== null ||
      existing.has(nameKey(base[index] ?? ""));
    const first = (index: number) => areas[index]?.sameAs ?? index;
    return (
      areas
        .map((_, index) => index)
        .filter((index) => {
          const area = areas[index];
          return (
            area !== undefined &&
            fitsFilter(area, filter) &&
            fitsSearch(area, names[index] ?? "", wanted)
          );
        })
        // Those the farm has come first, and a repeated boundary after the area it repeats.
        .toSorted(
          (a, b) =>
            Number(isKnown(first(b))) - Number(isKnown(first(a))) ||
            first(a) - first(b) ||
            a - b,
        )
    );
  }, [areas, base, names, existing, filter, words]);
  const candidates = useCallback(
    (column: number) => {
      const wanted = wordsOf(words);
      return areas.filter(
        (area, index) =>
          fitsFilter(area, filter, column) &&
          fitsSearch(area, names[index] ?? "", wanted),
      );
    },
    [areas, names, filter, words],
  );
  const { shown: listed, end } = useGradual(shown);

  const count = selected.filter(Boolean).length;
  const shownSelected = shown.filter((index) => selected[index]).length;
  const hidden = count - shownSelected;
  const narrowed = words.trim() !== "" || filter.size > 0;
  const allSelected = shown.length > 0 && shownSelected === shown.length;
  const selectedTitle = useRef<HTMLHeadingElement>(null);
  const searchInput = useRef<HTMLInputElement>(null);
  const deselectHidden = () => {
    // The button goes away.
    selectedTitle.current?.focus();
    const visible = new Set(shown);
    select(
      areas.map((_, index) => index).filter((index) => !visible.has(index)),
      false,
    );
  };
  const selectOne = useCallback(
    (index: number, value: boolean) => select([index], value),
    [select],
  );
  const toNames = useMemo(() => {
    const all = areas.map((area, index) => ({ area, index }));
    const chosen = all.filter(({ index }) => selected[index]);
    return chosen.length > 0 ? chosen : all;
  }, [areas, selected]);

  const mapFields = useMemo<MapField[]>(
    () => [
      ...fields.map(({ id, name, boundary }) => ({
        id,
        name,
        boundary,
        pale: true,
        beside: true,
      })),
      ...shown.map((index) => ({
        id: String(index),
        name: names[index] ?? "",
        boundary: areas[index]?.boundary,
        unselected: !selected[index],
      })),
    ],
    [fields, shown, names, areas, selected],
  );
  const legend: LegendItem[] = [
    ...(shownSelected > 0
      ? [{ look: "field" as const, label: t("import.legend.selected") }]
      : []),
    ...(shownSelected < shown.length
      ? [{ look: "other" as const, label: t("import.legend.unselected") }]
      : []),
    ...(fields.some((field) => field.boundary)
      ? [{ look: "pale" as const, label: t("import.legend.existing") }]
      : []),
  ];

  const importFields = () => {
    const choices = areas.flatMap((area, index) =>
      selected[index]
        ? [{ row: area.row, part: area.part, name: names[index] ?? "" }]
        : [],
    );
    save
      .mutateAsync(choices)
      .then(() => {
        notifications.show({
          color: "green",
          message: t("import.done", { count: choices.length }),
        });
        return navigate(inFarm("/fields"));
      })
      .catch(() => undefined);
  };

  return (
    <>
      <StageMap
        label={t("import.mapLabel")}
        fields={mapFields}
        onSelect={(id) => {
          const index = Number(id);
          if (areas[index] !== undefined) {
            select([index], !selected[index]);
          }
        }}
        legend={legend}
      />
      <Group gap="xs" mt={-12}>
        <Text c="dimmed" className={classes.fileName}>
          {file.name}
        </Text>
        <Button variant="subtle" size="compact-sm" onClick={onOther}>
          {t("import.other")}
        </Button>
      </Group>
      {preview.faults.length > 0 && <Faults faults={preview.faults} />}
      {preview.datum && <DatumNote datum={preview.datum} />}
      {areas.length > 0 && (
        <>
          {columns.length > 0 && (
            <Names
              pattern={pattern}
              columns={columns}
              button={namesButton}
              onChange={() => setOpen("names")}
            />
          )}
          <section aria-labelledby="selected-title">
            <Title
              order={2}
              id="selected-title"
              ref={selectedTitle}
              tabIndex={-1}
              style={{ outline: "none" }}
            >
              {t("import.selected", { count: areas.length, selected: count })}
            </Title>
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
              {columns.length > 0 && (
                <Button
                  ref={filterButton}
                  variant={filter.size > 0 ? "light" : "default"}
                  color={filter.size > 0 ? "green" : undefined}
                  leftSection={<IconFilter size={18} aria-hidden />}
                  aria-haspopup="dialog"
                  onClick={() => {
                    setStartWith(null);
                    setOpen("filter");
                  }}
                >
                  {t("import.filter.title")}
                </Button>
              )}
            </Group>
            {filter.size > 0 && (
              <Group gap={6} mt={10}>
                {[...filter].map(([column, values]) => {
                  const name = columns[column] ?? "";
                  return (
                    <span key={column} className={classes.pill}>
                      <button
                        type="button"
                        className={classes.pillButton}
                        onClick={() => {
                          setStartWith(column);
                          setOpen("filter");
                        }}
                      >
                        {name}:{" "}
                        {values.size > 2
                          ? t("import.filter.values", { count: values.size })
                          : [...values]
                              .map((value) => value || t("import.filter.empty"))
                              .join(", ")}
                      </button>
                      <CloseButton
                        size="sm"
                        c="inherit"
                        aria-label={t("import.filter.removeColumn", {
                          column: name,
                        })}
                        onClick={() => {
                          const next = new Map(filter);
                          next.delete(column);
                          setFilter(next);
                          filterButton.current?.focus();
                        }}
                      />
                    </span>
                  );
                })}
              </Group>
            )}
            {narrowed && hidden > 0 && (
              <Alert color="gray" mt={10} py={8}>
                <Group justify="space-between" gap="xs" wrap="nowrap">
                  <Text size="sm">{t("import.hidden", { count: hidden })}</Text>
                  <Button
                    variant="default"
                    onClick={deselectHidden}
                    style={{ flex: "none" }}
                  >
                    {t("import.deselect")}
                  </Button>
                </Group>
              </Alert>
            )}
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
                    narrowed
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
                        nameExists={existing.has(nameKey(base[index] ?? ""))}
                        repeats={
                          area.sameAs === null ? undefined : names[area.sameAs]
                        }
                        found={foundIn(area, name, wordsOf(words))
                          .map(
                            (column) =>
                              `${columns[column]}: ${area.values[column]}`,
                          )
                          .join(", ")}
                        onSelect={selectOne}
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
      {open === "filter" && (
        <FilterWindow
          columns={columns}
          areas={areas}
          candidates={candidates}
          filter={filter}
          found={shown.length}
          startWith={startWith}
          onChange={setFilter}
          onClose={() => setOpen(null)}
        />
      )}
      {open === "names" && (
        <NamesWindow
          columns={columns}
          areas={toNames}
          typed={typed}
          pattern={pattern}
          namesFor={namesFor}
          onUse={(next) => {
            setPattern(isEmptyPattern(next) ? emptyPattern : next);
            setOpen(null);
          }}
          onClose={() => setOpen(null)}
        />
      )}
    </>
  );
}

/**
 * Imports fields from a file (IO-07, ADR-0039). First the file is chosen and read, then the fields are chosen and named.
 * Nothing is stored before the user confirms.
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
