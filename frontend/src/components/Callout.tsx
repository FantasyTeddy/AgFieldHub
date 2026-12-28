import { Text } from "@mantine/core";
import type { Icon } from "@tabler/icons-react";
import type { ReactNode } from "react";
import classes from "./Callout.module.css";

/**
 * A calm box at the top of a page about the state of what it shows, with what can be done: a field in conflict or
 * with something to check (yellow), a field in the trash. It stays as long as the state does, so it is not announced as an alert.
 */
export function Callout({
  tone,
  icon: Glyph,
  title,
  children,
  actions,
}: {
  tone: "conflict" | "check" | "trash";
  icon: Icon;
  title: ReactNode;
  children?: ReactNode;
  actions?: ReactNode;
}) {
  return (
    <div className={classes.callout} data-tone={tone}>
      <Glyph size={24} className={classes.icon} aria-hidden />
      <div className={classes.text}>
        <Text fw={700}>{title}</Text>
        {children}
      </div>
      {actions && <div className={classes.actions}>{actions}</div>}
    </div>
  );
}
