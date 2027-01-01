import { Button, Checkbox, Popover, Text, TextInput } from "@mantine/core";
import {
  IconChevronDown,
  IconFilterFilled,
  IconSearch,
} from "@tabler/icons-react";
import { memo, useEffect, useMemo, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import type { ImportArea } from "../../api/import.ts";
import { FieldShape } from "../../components/FieldShape.tsx";
import { AppWindow } from "../../layout/AppWindow.tsx";
import { FilterPills } from "./FilterPills.tsx";
import classes from "./ImportPage.module.css";
import { compareValues, toggleValue, type ColumnFilter } from "./narrowing.ts";
import { useGradual } from "./useGradual.ts";

/** With more values than this, they can be searched. */
const fewValues = 8;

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
          m={8}
          data-autofocus
          placeholder={t("import.filter.search")}
          aria-label={t("import.filter.search")}
          leftSection={<IconSearch size={18} aria-hidden />}
          value={search}
          onChange={(event) => setSearch(event.currentTarget.value)}
        />
      )}
      {found.length === 0 && (
        <Text c="dimmed" component="output" display="block" p={8}>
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

/** The heading of a column. It opens the column's values, to choose those that are imported. */
function ColumnHeading({
  column,
  name,
  candidates,
  filter,
  opened,
  onOpen,
  onChange,
}: {
  column: number;
  name: string;
  candidates: (column: number) => ImportArea[];
  filter: ColumnFilter;
  opened: boolean;
  onOpen: (column: number | null) => void;
  onChange: (filter: ColumnFilter) => void;
}) {
  const { t, i18n } = useTranslation();
  const chosen = filter.get(column);
  const button = useRef<HTMLButtonElement>(null);
  useEffect(() => {
    if (opened) {
      button.current?.scrollIntoView({ block: "nearest", inline: "nearest" });
    }
  }, [opened]);
  const counts = useMemo(() => {
    if (!opened) {
      return [];
    }
    const result = new Map<string, number>();
    for (const area of candidates(column)) {
      const value = area.values[column] ?? "";
      result.set(value, (result.get(value) ?? 0) + 1);
    }
    // What is chosen stays in the list, also if nothing has it any more.
    for (const value of chosen ?? []) {
      result.set(value, result.get(value) ?? 0);
    }
    const compare = compareValues(i18n.language);
    return [...result].toSorted(([a], [b]) => compare(a, b));
  }, [opened, candidates, column, chosen, i18n.language]);
  return (
    <Popover
      opened={opened}
      onChange={(open) => onOpen(open ? column : null)}
      position="bottom-start"
      width={300}
      offset={4}
      shadow="md"
      trapFocus
      returnFocus
    >
      <Popover.Target>
        <button
          ref={button}
          type="button"
          className={classes.heading}
          data-filtered={chosen !== undefined || undefined}
          aria-label={chosen && t("import.filter.filtered", { column: name })}
          onClick={() => onOpen(opened ? null : column)}
        >
          {name}{" "}
          {chosen ? (
            <IconFilterFilled size={15} aria-hidden />
          ) : (
            <IconChevronDown size={15} aria-hidden />
          )}
        </button>
      </Popover.Target>
      <Popover.Dropdown className={classes.values} aria-label={name}>
        <Values
          name={name}
          counts={counts}
          chosen={chosen}
          onToggle={(value) => onChange(toggleValue(filter, column, value))}
        />
      </Popover.Dropdown>
    </Popover>
  );
}

const TableRow = memo(function TableRow({
  area,
  name,
  columns,
  highlighted,
}: {
  area: ImportArea;
  name: string;
  columns: number[];
  highlighted: boolean;
}) {
  return (
    <tr data-highlighted={highlighted || undefined}>
      <th scope="row">
        <span>
          <FieldShape boundary={area.boundary} size={28} />
          <span>{name}</span>
        </span>
      </th>
      {columns.map((column) => (
        <td key={column}>{area.values[column]}</td>
      ))}
    </tr>
  );
});

/**
 * Chooses which fields of the file are imported, by their values. The fields are the rows of a table, as a column is only
 * understood from the fields it belongs to; the headings filter them.
 */
export function FilterWindow({
  columns,
  offered,
  areas,
  names,
  fitting,
  highlighted,
  candidates,
  filter,
  startWith,
  onChange,
  onClose,
}: {
  columns: string[];
  /** The columns that tell fields apart. */
  offered: number[];
  areas: ImportArea[];
  names: string[];
  /** The areas that fit the filter. */
  fitting: number[];
  /** The highlighted area comes first. */
  highlighted: number | null;
  /** The areas that fit the filter of all columns but the given one. */
  candidates: (column: number) => ImportArea[];
  filter: ColumnFilter;
  startWith: number | null;
  onChange: (filter: ColumnFilter) => void;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const [opened, setOpened] = useState(startWith);
  const close = useRef<HTMLButtonElement>(null);
  /** The button that removes a filter disappears, so the focus goes on to the one that stays. */
  const remove = (left: ColumnFilter) => {
    onChange(left);
    close.current?.focus();
  };
  const rows = useMemo(
    () =>
      highlighted === null
        ? fitting
        : [highlighted, ...fitting.filter((index) => index !== highlighted)],
    [fitting, highlighted],
  );
  const { shown, end } = useGradual(rows);
  return (
    <AppWindow
      title={t("import.filter.window")}
      size="80rem"
      closeButton={false}
      onClose={onClose}
    >
      <Text size="sm" c="dimmed" className={classes.windowIntro}>
        {t("import.filter.intro")}{" "}
        {highlighted !== null && t("import.filter.highlighted")}
      </Text>
      <div className={classes.tableBody}>
        <table className={classes.table}>
          <thead>
            <tr>
              <th scope="col">{t("import.filter.field")}</th>
              {offered.map((column) => (
                <th key={column} scope="col">
                  <ColumnHeading
                    column={column}
                    name={columns[column] ?? ""}
                    candidates={candidates}
                    filter={filter}
                    opened={opened === column}
                    onOpen={setOpened}
                    onChange={onChange}
                  />
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {shown.map((index) => {
              const area = areas[index];
              return (
                area && (
                  <TableRow
                    key={index}
                    area={area}
                    name={names[index] ?? ""}
                    columns={offered}
                    highlighted={index === highlighted}
                  />
                )
              );
            })}
          </tbody>
        </table>
        {rows.length === 0 && (
          <Text c="dimmed" component="output" display="block" p="md">
            {t("import.noMatch")}
          </Text>
        )}
        <div ref={end} aria-hidden />
      </div>
      <div className={classes.windowFooter}>
        {filter.size > 0 && (
          <div className={classes.footerPills}>
            <FilterPills
              columns={columns}
              filter={filter}
              onOpen={setOpened}
              onChange={remove}
            />
          </div>
        )}
        {filter.size > 0 && (
          <Button variant="default" onClick={() => remove(new Map())}>
            {t("import.filter.remove")}
          </Button>
        )}
        <Button ref={close} onClick={onClose}>
          {filter.size === 0
            ? t("app.close")
            : t("import.filter.show", { count: fitting.length })}
        </Button>
      </div>
    </AppWindow>
  );
}
