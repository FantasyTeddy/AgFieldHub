import { Badge, Button, Checkbox, Text, TextInput } from "@mantine/core";
import { useMediaQuery } from "@mantine/hooks";
import {
  IconChevronLeft,
  IconChevronRight,
  IconSearch,
} from "@tabler/icons-react";
import { useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import type { ImportArea } from "../../api/import.ts";
import { AppWindow } from "../../layout/AppWindow.tsx";
import { useFocusAfterChange } from "../../layout/focus.ts";
import classes from "./ImportPage.module.css";
import { compareValues, toggleValue, type ColumnFilter } from "./narrowing.ts";
import { useGradual } from "./useGradual.ts";

/** With more values than this, they can be searched. */
const fewValues = 8;

interface Column {
  index: number;
  name: string;
  values: string[];
}

function Columns({
  columns,
  filter,
  chosen,
  onChoose,
}: {
  columns: Column[];
  filter: ColumnFilter;
  chosen: number | null;
  onChoose: (column: number) => void;
}) {
  const { t } = useTranslation();
  return (
    <ul className={classes.choices} aria-label={t("import.filter.columns")}>
      {columns.map(({ index, name, values }) => {
        const examples = values.filter(Boolean).slice(0, 4).join(", ");
        const active = filter.get(index)?.size ?? 0;
        return (
          <li key={index}>
            <button
              type="button"
              className={classes.choice}
              aria-current={chosen === index || undefined}
              onClick={() => onChoose(index)}
            >
              <span className={classes.grow}>
                <b>{name}</b>
                <Text
                  component="span"
                  size="sm"
                  c="dimmed"
                  truncate="end"
                  display="block"
                >
                  {examples}
                  {values.length > 4 && " …"}
                </Text>
              </span>
              {active > 0 ? (
                <Badge color="green" variant="light" size="lg">
                  {t("import.filter.active", { count: active })}
                </Badge>
              ) : (
                <Text component="span" size="sm" c="dimmed">
                  {t("import.filter.values", { count: values.length })}
                </Text>
              )}
              <IconChevronRight size={18} aria-hidden />
            </button>
          </li>
        );
      })}
    </ul>
  );
}

function Values({
  name,
  counts,
  chosen,
  onToggle,
}: {
  name: string;
  counts: [value: string, count: number][];
  chosen: ReadonlySet<string> | undefined;
  onToggle: (value: string) => void;
}) {
  const { t } = useTranslation();
  const [search, setSearch] = useState("");
  const term = search.trim().toLowerCase();
  const found = useMemo(
    () => counts.filter(([value]) => value.toLowerCase().includes(term)),
    [counts, term],
  );
  const { shown, end } = useGradual(found);
  return (
    <>
      {(counts.length > fewValues || search !== "") && (
        <TextInput
          my={8}
          placeholder={t("import.filter.search")}
          aria-label={t("import.filter.search")}
          leftSection={<IconSearch size={18} aria-hidden />}
          value={search}
          onChange={(event) => setSearch(event.currentTarget.value)}
        />
      )}
      {found.length === 0 && (
        <Text c="dimmed" component="output" display="block">
          {t("import.filter.noValues")}
        </Text>
      )}
      <ul className={classes.choices} aria-label={name}>
        {shown.map(([value, count]) => (
          <li key={value}>
            <label className={classes.choice}>
              <Checkbox
                checked={chosen?.has(value) ?? false}
                onChange={() => onToggle(value)}
              />
              <span className={classes.grow}>
                {value === "" ? t("import.filter.empty") : value}
              </span>{" "}
              <Text component="span" size="sm" c="dimmed">
                {t("import.fields", { count })}
              </Text>
            </label>
          </li>
        ))}
        <li ref={end} aria-hidden />
      </ul>
    </>
  );
}

/** Chooses which values of the file's columns are shown: columns at the left, their values beside them. */
export function FilterWindow({
  columns: names,
  areas,
  candidates,
  filter,
  found,
  startWith,
  onChange,
  onClose,
}: {
  columns: string[];
  areas: ImportArea[];
  /** The areas that fit the search and the filter of all columns but the given one. */
  candidates: (column: number) => ImportArea[];
  filter: ColumnFilter;
  /** How many fields are shown with this filter. */
  found: number;
  startWith: number | null;
  onChange: (filter: ColumnFilter) => void;
  onClose: () => void;
}) {
  const { t, i18n } = useTranslation();
  const [chosen, setChosen] = useState(startWith);
  // On phones, the values take the place of the columns.
  useFocusAfterChange(chosen);
  const phone = useMediaQuery("(max-width: 48em)", undefined, {
    getInitialValueInEffect: false,
  });
  // Columns without any value say nothing.
  const columns = useMemo(
    () =>
      names
        .map((name, index) => ({
          index,
          name,
          values: [
            ...new Set(areas.map((area) => area.values[index] ?? "")),
          ].toSorted(compareValues(i18n.language)),
        }))
        .filter(({ values }) => values.some(Boolean)),
    [names, areas, i18n.language],
  );
  const counts = useMemo(() => {
    if (chosen === null) {
      return [];
    }
    const result = new Map<string, number>();
    for (const area of candidates(chosen)) {
      const value = area.values[chosen] ?? "";
      result.set(value, (result.get(value) ?? 0) + 1);
    }
    // What is chosen stays in the list, also if nothing has it any more.
    for (const value of filter.get(chosen) ?? []) {
      result.set(value, result.get(value) ?? 0);
    }
    const compare = compareValues(i18n.language);
    return [...result].toSorted(([a], [b]) => compare(a, b));
  }, [chosen, candidates, filter, i18n.language]);
  const list = (
    <Columns
      columns={columns}
      filter={filter}
      chosen={chosen}
      onChoose={setChosen}
    />
  );
  const values = chosen !== null && (
    <Values
      key={chosen}
      name={names[chosen] ?? ""}
      counts={counts}
      chosen={filter.get(chosen)}
      onToggle={(value) => onChange(toggleValue(filter, chosen, value))}
    />
  );
  return (
    <AppWindow
      title={t("import.filter.title")}
      size="54rem"
      closeButton={false}
      onClose={onClose}
    >
      {phone ? (
        <div className={classes.windowBody}>
          {values ? (
            <>
              <Button
                variant="subtle"
                px={0}
                className={classes.back}
                leftSection={<IconChevronLeft size={18} aria-hidden />}
                onClick={() => setChosen(null)}
              >
                {t("import.filter.backTo", { column: names[chosen] ?? "" })}
              </Button>
              {values}
            </>
          ) : (
            list
          )}
        </div>
      ) : (
        <div className={`${classes.windowBody} ${classes.two}`}>
          <div>
            <h2 className={classes.columnTitle}>{t("import.filter.column")}</h2>
            {list}
          </div>
          <div>
            {values ? (
              <>
                <h2 className={classes.columnTitle}>{names[chosen]}</h2>
                {values}
              </>
            ) : (
              <Text c="dimmed" pt="xl">
                {t("import.filter.choose")}
              </Text>
            )}
          </div>
        </div>
      )}
      <div className={classes.windowFooter}>
        <Button
          variant="default"
          disabled={filter.size === 0}
          onClick={() => onChange(new Map())}
        >
          {t("import.filter.remove")}
        </Button>
        <Button onClick={onClose}>
          {filter.size === 0
            ? t("app.close")
            : t("import.filter.show", { count: found })}
        </Button>
      </div>
    </AppWindow>
  );
}
