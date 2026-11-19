import { Badge } from "@mantine/core";
import type { ReactNode } from "react";
import classes from "./StatusBadge.module.css";

/**
 * A short status in a pale box: what needs to be done about a field (a conflict, entries to review, a possible duplicate),
 * or the current version.
 */
export function StatusBadge({
  status,
  children,
}: {
  status: "conflict" | "review" | "duplicate" | "current";
  children: ReactNode;
}) {
  return (
    <Badge className={classes.badge} data-status={status}>
      {children}
    </Badge>
  );
}
