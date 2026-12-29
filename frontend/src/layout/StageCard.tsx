import { useMediaQuery } from "@mantine/hooks";
import type { Icon } from "@tabler/icons-react";
import { useId, type ReactNode } from "react";
import { createPortal } from "react-dom";
import { MapLegend, type LegendItem } from "../components/MapLegend.tsx";
import { useStage } from "./stageContext.ts";
import classes from "./StageCard.module.css";

/**
 * A card about what the map shows, with what can be done: at the top of the map, or on phones at its place in the page. As
 * on the map, a conflict is solid yellow, and something to check has a yellow edge.
 */
export function StageCard({
  tone,
  icon: Glyph,
  title,
  titleId,
  legend,
  children,
  actions,
  footer,
}: {
  tone: "conflict" | "check";
  icon: Icon;
  title: ReactNode;
  /** The id of the title, for buttons that refer to it. */
  titleId?: string;
  /** Explains what is drawn on the map; none while the map shows something else. */
  legend: LegendItem[];
  children?: ReactNode;
  actions?: ReactNode;
  footer?: ReactNode;
}) {
  const { card } = useStage();
  const ownId = useId();
  const id = titleId ?? ownId;
  const phone = useMediaQuery("(max-width: 48em)", undefined, {
    getInitialValueInEffect: false,
  });
  const content = (
    <section
      aria-labelledby={id}
      className={`${classes.card} deep`}
      data-mantine-color-scheme="dark"
      data-tone={tone}
    >
      <Glyph size={26} className={classes.icon} aria-hidden />
      <div className={classes.text}>
        <h2 id={id} className={classes.title}>
          {title}
        </h2>
        {children}
        {legend.length > 0 && <MapLegend items={legend} />}
      </div>
      {actions && <div className={classes.actions}>{actions}</div>}
      {footer && <div className={classes.footer}>{footer}</div>}
    </section>
  );
  if (phone) {
    return content;
  }
  return card && createPortal(content, card);
}
