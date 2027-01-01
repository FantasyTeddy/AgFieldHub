import { Alert, Button, CloseButton, Menu, Text, Title } from "@mantine/core";
import { IconChevronDown, IconPlus } from "@tabler/icons-react";
import {
  useLayoutEffect,
  useMemo,
  useRef,
  type KeyboardEvent,
  type MouseEvent,
  type ReactNode,
} from "react";
import { useTranslation } from "react-i18next";
import type { ImportArea } from "../../api/import.ts";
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
  children,
}: {
  pattern: NamePattern;
  columns: string[];
  cursor: { current: Cursor };
  labelledBy: string;
  onCursor: (cursor: Cursor) => void;
  onText: (index: number, text: string) => void;
  onRemove: (index: number) => void;
  /** The button that adds a column. */
  children: ReactNode;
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
      if (window.matchMedia("(pointer: coarse)").matches) {
        // On a touch screen, the keyboard would cover the list.
        line.current?.querySelector<HTMLElement>("[aria-haspopup]")?.focus();
      } else {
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
      {children}
    </fieldset>
  );
}

/** How all names are put together from columns of the file and text. The list and the map show the names (IO-08). */
export function Names({
  areas,
  columns,
  offered,
  pattern,
  examples,
  equal,
  onChange,
}: {
  /** What the values of a column are shown from. */
  areas: ImportArea[];
  columns: string[];
  /** The columns that tell fields apart. */
  offered: number[];
  pattern: NamePattern;
  /** Some of the names that the pattern gives. */
  examples: string[];
  /** How many fields would have a name that others have too. */
  equal: number;
  onChange: (pattern: NamePattern) => void;
}) {
  const { t } = useTranslation();
  const cursor = useRef<Cursor>({ text: 0, position: 0 });
  const values = useMemo(
    () =>
      new Map(
        offered.map((column) => {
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
    [areas, offered],
  );
  const change = (next: { pattern: NamePattern; cursor: Cursor }) => {
    cursor.current = next.cursor;
    onChange(next.pattern);
  };
  const left = offered.filter((column) => !pattern.columns.includes(column));
  const isEmpty = isEmptyPattern(pattern);
  return (
    <section aria-labelledby="names-title">
      <Title order={2} id="names-title" mb={6}>
        {t("import.names.heading")}
      </Title>
      <PatternInput
        pattern={pattern}
        columns={columns}
        cursor={cursor}
        labelledBy="names-title"
        onCursor={(next) => {
          cursor.current = next;
        }}
        onText={(index, text) =>
          onChange({ ...pattern, texts: pattern.texts.with(index, text) })
        }
        onRemove={(index) => change(removeColumn(pattern, index))}
      >
        {left.length > 0 && (
          <Menu
            position="bottom-end"
            width={330}
            // The cursor goes on behind the new column.
            returnFocus={false}
          >
            <Menu.Target>
              <Button
                variant="default"
                size="compact-sm"
                radius="xl"
                className={classes.addColumn}
                leftSection={<IconPlus size={14} aria-hidden />}
                rightSection={<IconChevronDown size={14} aria-hidden />}
              >
                {t("import.names.add")}
              </Button>
            </Menu.Target>
            <Menu.Dropdown className={classes.columnMenu}>
              {left.map((column) => (
                <Menu.Item
                  key={column}
                  onClick={() =>
                    change(addColumn(pattern, column, cursor.current))
                  }
                >
                  <b>{columns[column]}</b> <small>{values.get(column)}</small>
                </Menu.Item>
              ))}
            </Menu.Dropdown>
          </Menu>
        )}
      </PatternInput>
      <Text
        size="sm"
        mt={8}
        c={isEmpty ? "dimmed" : undefined}
        className={classes.examples}
      >
        {examples.join(", ")}
      </Text>
      <output>
        {equal > 0 && !isEmpty && (
          <Text size="sm" c="dimmed" mt={4}>
            {t("import.names.equal", { count: equal })}
          </Text>
        )}
        {pattern.texts.some(hasReplacedCharacters) && (
          <Alert color="gray" mt="sm" py={10}>
            {t("import.names.characters")}
          </Alert>
        )}
      </output>
    </section>
  );
}
