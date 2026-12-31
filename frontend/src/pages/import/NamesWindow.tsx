import { Alert, Button, CloseButton, Text } from "@mantine/core";
import { IconPlus } from "@tabler/icons-react";
import {
  useLayoutEffect,
  useMemo,
  useRef,
  useState,
  type KeyboardEvent,
  type MouseEvent,
} from "react";
import { useTranslation } from "react-i18next";
import type { ImportArea } from "../../api/import.ts";
import { FieldShape } from "../../components/FieldShape.tsx";
import { AppWindow } from "../../layout/AppWindow.tsx";
import classes from "./ImportPage.module.css";
import {
  addColumn,
  hasReplacedCharacters,
  isEmptyPattern,
  nameKey,
  removeColumn,
  type Cursor,
  type NamePattern,
} from "./names.ts";
import { useGradual } from "./useGradual.ts";

/** The name as a line of texts and columns. A click between them puts the cursor into the nearest text. */
function PatternInput({
  pattern,
  columns,
  cursor,
  labelledBy,
  onCursor,
  onText,
  onRemove,
}: {
  pattern: NamePattern;
  columns: string[];
  cursor: { current: Cursor };
  labelledBy: string;
  onCursor: (cursor: Cursor) => void;
  onText: (index: number, text: string) => void;
  onRemove: (index: number) => void;
}) {
  const { t } = useTranslation();
  const line = useRef<HTMLFieldSetElement>(null);
  const inputs = () =>
    Array.from(line.current?.querySelectorAll("input") ?? []);
  const place = (text: number, position: number) => {
    const input = inputs()[text];
    input?.focus();
    input?.setSelectionRange(position, position);
    onCursor({ text, position });
  };
  const toNearest = (event: MouseEvent) => {
    const { target, clientX, clientY } = event;
    if (!(target instanceof Element) || target.closest("input, button")) {
      return;
    }
    let nearest = { distance: Infinity, text: 0, atEnd: false };
    inputs().forEach((input, text) => {
      const box = input.getBoundingClientRect();
      const apart = (at: number, from: number, to: number) =>
        Math.max(from - at, at - to, 0);
      const distance =
        apart(clientY, box.top, box.bottom) * 20 +
        apart(clientX, box.left, box.right);
      if (distance < nearest.distance) {
        nearest = {
          distance,
          text,
          atEnd: clientX > (box.left + box.right) / 2,
        };
      }
    });
    place(
      nearest.text,
      nearest.atEnd ? (pattern.texts[nearest.text]?.length ?? 0) : 0,
    );
  };
  const move = (event: KeyboardEvent<HTMLInputElement>, index: number) => {
    const { selectionStart, selectionEnd, value } = event.currentTarget;
    if (selectionStart !== selectionEnd) {
      return;
    }
    if (selectionStart === 0 && index > 0) {
      if (event.key === "Backspace") {
        event.preventDefault();
        onRemove(index - 1);
      } else if (event.key === "ArrowLeft") {
        event.preventDefault();
        place(index - 1, pattern.texts[index - 1]?.length ?? 0);
      }
    }
    if (
      event.key === "ArrowRight" &&
      selectionStart === value.length &&
      index < pattern.texts.length - 1
    ) {
      event.preventDefault();
      place(index + 1, 0);
    }
  };
  // After a column was added or removed, the cursor goes on behind it.
  const count = useRef(pattern.columns.length);
  useLayoutEffect(() => {
    if (count.current !== pattern.columns.length) {
      count.current = pattern.columns.length;
      const { text, position } = cursor.current;
      const input = inputs()[text];
      // On a touch screen, the keyboard would cover the table.
      if (!window.matchMedia("(pointer: coarse)").matches) {
        input?.focus();
      }
      input?.setSelectionRange(position, position);
    }
  });
  return (
    // The keyboard reaches the texts directly.
    // oxlint-disable-next-line jsx-a11y/no-noninteractive-element-interactions, jsx-a11y/click-events-have-key-events
    <fieldset
      ref={line}
      className={classes.pattern}
      aria-labelledby={labelledBy}
      onClick={toNearest}
    >
      {pattern.texts.map((text, index) => {
        const column = pattern.columns[index];
        const isLast = index === pattern.texts.length - 1;
        return (
          <span
            key={index}
            className={isLast ? classes.lastPart : classes.part}
          >
            <span className={classes.textBox} data-value={text}>
              <input
                value={text}
                size={1}
                aria-label={t("import.names.text", { number: index + 1 })}
                autoComplete="off"
                spellCheck={false}
                onChange={({ currentTarget }) => {
                  onText(index, currentTarget.value);
                }}
                onSelect={({ currentTarget }) =>
                  onCursor({
                    text: index,
                    position: currentTarget.selectionStart ?? 0,
                  })
                }
                onKeyDown={(event) => move(event, index)}
              />
            </span>
            {column !== undefined && (
              <span className={classes.pill}>
                {columns[column]}
                <CloseButton
                  size="sm"
                  c="inherit"
                  aria-label={t("import.names.remove", {
                    column: columns[column] ?? "",
                  })}
                  onClick={() => onRemove(index)}
                />
              </span>
            )}
          </span>
        );
      })}
    </fieldset>
  );
}

/** Puts the names together from columns of the file and text. The table shows what comes of it (IO-08). */
export function NamesWindow({
  columns,
  areas,
  typed,
  pattern: before,
  namesFor,
  onUse,
  onClose,
}: {
  columns: string[];
  /** The areas to name, with their index in the file. */
  areas: { area: ImportArea; index: number }[];
  typed: ReadonlyMap<number, string>;
  pattern: NamePattern;
  /** The names a pattern gives: with the numbers of equal ones, and without. */
  namesFor: (pattern: NamePattern) => { names: string[]; base: string[] };
  onUse: (pattern: NamePattern) => void;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const [pattern, setPattern] = useState(before);
  const cursor = useRef<Cursor>({
    text: before.texts.length - 1,
    position: before.texts.at(-1)?.length ?? 0,
  });
  const { names, base } = useMemo(() => namesFor(pattern), [namesFor, pattern]);
  // Columns without any value have nothing for a name.
  const used = useMemo(
    () =>
      columns
        .map((_, column) => column)
        .filter((column) => areas.some(({ area }) => area.values[column])),
    [columns, areas],
  );
  const equal = useMemo(() => {
    const counts = new Map<string, number>();
    const keys = areas.map(({ index }) => nameKey(base[index] ?? ""));
    keys.forEach((key) => counts.set(key, (counts.get(key) ?? 0) + 1));
    return keys.filter((key) => (counts.get(key) ?? 0) > 1).length;
  }, [areas, base]);
  const { shown, end } = useGradual(areas);

  const change = (next: { pattern: NamePattern; cursor: Cursor }) => {
    cursor.current = next.cursor;
    setPattern(next.pattern);
  };
  const toggle = (column: number) => {
    const index = pattern.columns.indexOf(column);
    change(
      index < 0
        ? addColumn(pattern, column, cursor.current)
        : removeColumn(pattern, index),
    );
  };
  return (
    <AppWindow
      title={t("import.names.title")}
      size="68rem"
      closeButton={false}
      changed={pattern !== before}
      onClose={onClose}
    >
      <form
        className={classes.namesForm}
        onSubmit={(event) => {
          event.preventDefault();
          onUse(pattern);
        }}
      >
        <div className={`${classes.windowBody} ${classes.namesBody}`}>
          <Text id="name-pattern" fw={600} size="sm" mb={4}>
            {t("import.names.label")}
          </Text>
          <PatternInput
            pattern={pattern}
            columns={columns}
            cursor={cursor}
            labelledBy="name-pattern"
            onCursor={(next) => {
              cursor.current = next;
            }}
            onText={(index, text) =>
              setPattern({
                ...pattern,
                texts: pattern.texts.with(index, text),
              })
            }
            onRemove={(index) => change(removeColumn(pattern, index))}
          />
          <Text size="sm" c="dimmed" mt={8}>
            {t("import.names.help")}
          </Text>
          {/* It scrolls, also with the keyboard. */}
          <section
            className={classes.table}
            // oxlint-disable-next-line jsx-a11y/no-noninteractive-tabindex
            tabIndex={0}
            aria-label={t("import.names.table")}
          >
            <table>
              <thead>
                <tr>
                  <th scope="col">{t("import.names.name")}</th>
                  {used.map((column) => {
                    const on = pattern.columns.includes(column);
                    return (
                      <th key={column} scope="col" data-used={on || undefined}>
                        <button
                          type="button"
                          className={classes.columnButton}
                          aria-pressed={on}
                          // The text keeps the cursor, which says where the column goes.
                          onMouseDown={(event) => event.preventDefault()}
                          onClick={() => toggle(column)}
                        >
                          {!on && <IconPlus size={14} aria-hidden />}
                          {columns[column]}
                        </button>
                      </th>
                    );
                  })}
                </tr>
              </thead>
              <tbody>
                {shown.map(({ area, index }) => (
                  <tr key={index}>
                    <th scope="row">
                      <span className={classes.namedShape}>
                        <FieldShape boundary={area.boundary} size={32} />
                        <span>
                          {names[index]}
                          {typed.has(index) && (
                            <Text
                              component="span"
                              size="sm"
                              c="dimmed"
                              display="block"
                            >
                              {t("import.names.typed")}
                            </Text>
                          )}
                        </span>
                      </span>
                    </th>
                    {used.map((column) => (
                      // For the mouse and touch only: the button above does the same for the keyboard.
                      <td
                        key={column}
                        data-used={
                          pattern.columns.includes(column) || undefined
                        }
                        onMouseDown={(event) => event.preventDefault()}
                        onClick={() => toggle(column)}
                      >
                        {area.values[column]}
                      </td>
                    ))}
                  </tr>
                ))}
                <tr ref={end} aria-hidden />
              </tbody>
            </table>
          </section>
          <output>
            {equal > 0 && !isEmptyPattern(pattern) && (
              <Alert color="gray" mt="sm" py={10}>
                {t("import.names.equal", { count: equal })}
              </Alert>
            )}
            {pattern.texts.some(hasReplacedCharacters) && (
              <Alert color="gray" mt="sm" py={10}>
                {t("import.names.characters")}
              </Alert>
            )}
          </output>
        </div>
        <div className={classes.windowFooter}>
          <Button variant="default" onClick={onClose}>
            {t("app.cancel")}
          </Button>
          <Button type="submit">{t("import.names.use")}</Button>
        </div>
      </form>
    </AppWindow>
  );
}
