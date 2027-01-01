import { CloseButton } from "@mantine/core";
import { useTranslation } from "react-i18next";
import classes from "./ImportPage.module.css";
import type { ColumnFilter } from "./narrowing.ts";

/** The columns that are filtered, each with its values. A click on one opens it, and the cross takes it away. */
export function FilterPills({
  columns,
  filter,
  onOpen,
  onChange,
}: {
  columns: string[];
  filter: ColumnFilter;
  onOpen: (column: number) => void;
  onChange: (filter: ColumnFilter) => void;
}) {
  const { t } = useTranslation();
  return [...filter].map(([column, values]) => {
    const name = columns[column] ?? "";
    return (
      <span key={column} className={classes.pill}>
        <button
          type="button"
          className={classes.pillButton}
          onClick={() => onOpen(column)}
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
          aria-label={t("import.filter.removeColumn", { column: name })}
          onClick={() => {
            const next = new Map(filter);
            next.delete(column);
            onChange(next);
          }}
        />
      </span>
    );
  });
}
