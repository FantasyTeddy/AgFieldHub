import { Text, ThemeIcon } from "@mantine/core";
import type { Icon } from "@tabler/icons-react";
import type { ReactNode } from "react";
import classes from "./Callout.module.css";

/**
 * A calm box at the top of a page about the state of what it shows, with what can be done: a field in conflict (red), a
 * field in the trash (amber). It stays as long as the state does, so it is not announced as an alert.
 */
export function Callout({
  tone,
  icon: Glyph,
  title,
  children,
  actions,
}: {
  tone: "conflict" | "trash";
  icon: Icon;
  title: ReactNode;
  children?: ReactNode;
  actions?: ReactNode;
}) {
  return (
    <div className={classes.callout} data-tone={tone}>
      <ThemeIcon
        variant="default"
        size={40}
        radius="sm"
        className={classes.icon}
        aria-hidden
      >
        <Glyph size={22} />
      </ThemeIcon>
      <div className={classes.text}>
        <Text fw={700}>{title}</Text>
        {children}
      </div>
      {actions && <div className={classes.actions}>{actions}</div>}
    </div>
  );
}
