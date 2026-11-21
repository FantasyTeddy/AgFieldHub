import { Card, Title } from "@mantine/core";
import type { ReactNode } from "react";
import classes from "./Panel.module.css";

/**
 * A white panel on the grey ground, with an optional heading and an action at its right (design pass, M3). With a title it
 * is a region named by it.
 */
export function Panel({
  title,
  action,
  id,
  children,
}: {
  title?: string;
  action?: ReactNode;
  /** For a link that leads to the panel: the panel can then be focused, and is not hidden under the header. */
  id?: string;
  children: ReactNode;
}) {
  return (
    <Card
      withBorder
      padding={0}
      component={title ? "section" : "div"}
      aria-label={title}
      id={id}
      tabIndex={id ? -1 : undefined}
      className={id ? classes.anchor : undefined}
    >
      {title && (
        <div className={classes.header}>
          <Title order={2}>{title}</Title>
          {action}
        </div>
      )}
      {children}
    </Card>
  );
}

/** The rows of a panel, one per item, separated by lines. */
export function PanelList({
  label,
  children,
}: {
  label?: string;
  children: ReactNode;
}) {
  return (
    <ul className={classes.list} aria-label={label}>
      {children}
    </ul>
  );
}

/**
 * One row: a picture, the text, and actions at the right. On narrow screens the actions go below the text.
 */
export function PanelItem({
  picture,
  actions,
  children,
}: {
  picture?: ReactNode;
  actions?: ReactNode;
  children: ReactNode;
}) {
  return (
    <li className={classes.item}>
      {picture}
      <div className={classes.text}>{children}</div>
      {actions && <div className={classes.actions}>{actions}</div>}
    </li>
  );
}
