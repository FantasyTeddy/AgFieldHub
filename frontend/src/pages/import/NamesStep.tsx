import { Alert, Button, CloseButton, Text, Title } from "@mantine/core";
import { IconCheck, IconPlus } from "@tabler/icons-react";
import {
  useLayoutEffect,
  useMemo,
  useRef,
  type KeyboardEvent,
  type MouseEvent,
} from "react";
import { useTranslation } from "react-i18next";
import type { ImportArea } from "../../api/import.ts";
import list from "../../components/PanelList.module.css";
import classes from "./ImportPage.module.css";
import {
  addColumn,
  hasReplacedCharacters,
  isEmptyPattern,
  removeColumn,
  type Cursor,
  type NamePattern,
} from "./names.ts";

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
      // On a touch screen, the keyboard would cover the columns.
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
                placeholder={
                  pattern.columns.length === 0
                    ? t("import.names.placeholder")
                    : undefined
                }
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

/** The first step: how all names are put together from columns of the file and text. The map shows the names (IO-08). */
export function NamesStep({
  areas,
  columns,
  used,
  pattern,
  examples,
  equal,
  onChange,
  onContinue,
}: {
  areas: ImportArea[];
  columns: string[];
  /** The columns that have values. */
  used: number[];
  pattern: NamePattern;
  /** Some of the names that the pattern gives. */
  examples: string[];
  /** How many fields would have a name that others have too. */
  equal: number;
  onChange: (pattern: NamePattern) => void;
  onContinue: () => void;
}) {
  const { t } = useTranslation();
  const cursor = useRef<Cursor>({
    text: pattern.texts.length - 1,
    position: pattern.texts.at(-1)?.length ?? 0,
  });
  const values = useMemo(
    () =>
      new Map(
        used.map((column) => {
          const some = new Set<string>();
          for (const area of areas) {
            const value = area.values[column]?.trim();
            if (value) {
              some.add(value);
            }
            if (some.size > 4) {
              break;
            }
          }
          return [
            column,
            [...some].slice(0, 4).join(", ") + (some.size > 4 ? ", …" : ""),
          ];
        }),
      ),
    [areas, used],
  );
  const change = (next: { pattern: NamePattern; cursor: Cursor }) => {
    cursor.current = next.cursor;
    onChange(next.pattern);
  };
  const toggle = (column: number) => {
    const index = pattern.columns.indexOf(column);
    change(
      index < 0
        ? addColumn(pattern, column, cursor.current)
        : removeColumn(pattern, index),
    );
  };
  const isEmpty = isEmptyPattern(pattern);
  return (
    <form
      className={classes.namesStep}
      onSubmit={(event) => {
        event.preventDefault();
        onContinue();
      }}
    >
      <div>
        <Title order={2}>{t("import.names.heading")}</Title>
        <Text size="sm" c="dimmed" mt={4}>
          {t("import.names.intro")}
        </Text>
      </div>
      <div>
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
            onChange({ ...pattern, texts: pattern.texts.with(index, text) })
          }
          onRemove={(index) => change(removeColumn(pattern, index))}
        />
        <Text size="sm" mt={8} className={classes.examples}>
          {isEmpty && (
            <Text component="span" inherit c="dimmed">
              {t("import.names.without")}{" "}
            </Text>
          )}
          {examples.join(", ")}
        </Text>
        <output>
          {pattern.texts.some(hasReplacedCharacters) && (
            <Alert color="gray" mt="sm" py={10}>
              {t("import.names.characters")}
            </Alert>
          )}
        </output>
      </div>
      <div>
        <Text id="name-columns" fw={600} size="sm" mb={4}>
          {t("import.names.columns")}
        </Text>
        <ul className={classes.columns} aria-labelledby="name-columns">
          {used.map((column) => {
            const on = pattern.columns.includes(column);
            return (
              <li key={column}>
                <button
                  type="button"
                  aria-pressed={on}
                  // The text keeps the cursor, which says where the column goes.
                  onMouseDown={(event) => event.preventDefault()}
                  onClick={() => toggle(column)}
                >
                  <span>
                    <b>{columns[column]}</b> <small>{values.get(column)}</small>
                  </span>
                  <span className={classes.add} aria-hidden>
                    {on ? <IconCheck size={14} /> : <IconPlus size={14} />}
                    {t(on ? "import.names.added" : "import.names.add")}
                  </span>
                </button>
              </li>
            );
          })}
        </ul>
      </div>
      <div className={list.actions}>
        <output>
          {equal > 0 && !isEmpty && (
            <Text size="sm" ta="center" mb={8}>
              {t("import.names.equal", { count: equal })}
            </Text>
          )}
        </output>
        <Button type="submit" fullWidth>
          {t(
            isEmpty ? "import.names.continueWithout" : "import.names.continue",
          )}
        </Button>
      </div>
    </form>
  );
}
