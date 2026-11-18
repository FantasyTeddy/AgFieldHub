import { Alert, Anchor } from "@mantine/core";
import { IconAlertTriangle } from "@tabler/icons-react";
import { useQuery } from "@tanstack/react-query";
import { Fragment, type ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { Link, useMatch } from "react-router";
import { openConflictsQuery, type OpenConflict } from "../api/conflicts.ts";

// The link is in the text colour, underlined: the green of links has too little contrast on the red banner (NFR-09).
const linkStyle = { c: "inherit", fw: 600, underline: "always" } as const;

/** At most this many fields are named; the rest are counted and lead to the field list. */
const named = 3;

/**
 * While a conflict is open, a banner names the fields in conflict, each linking to its conflict (UI-03). The pages of a field
 * show its conflicts themselves, so there the banner names only other fields; the field list marks the fields in conflict,
 * and the dashboard lists them, so there it is not shown.
 */
export function ConflictBanner() {
  const { t, i18n } = useTranslation();
  // The field list and the dashboard show the conflicts themselves.
  const onList = useMatch({ path: "/fields", end: true }) !== null;
  const onDashboard = useMatch({ path: "/", end: true }) !== null;
  // Not asked where it is not shown.
  const query = useQuery({
    ...openConflictsQuery,
    enabled: !onList && !onDashboard,
  });
  // The field page and its resolve pages, for example /fields/123 and /fields/123/conflicts/456.
  const shownField = useMatch({ path: "/fields/:id", end: false })?.params.id;
  const conflicts = (query.data ?? []).filter(
    (conflict) => conflict.fieldId !== shownField,
  );
  // One entry per field, newest conflict first; a field with one conflict links to it, with several to the field.
  const byField = new Map<string, OpenConflict[]>();
  for (const conflict of conflicts) {
    byField.set(conflict.fieldId, [
      ...(byField.get(conflict.fieldId) ?? []),
      conflict,
    ]);
  }
  const fields = [...byField.values()];
  if (onList || onDashboard || fields.length === 0) {
    return null;
  }

  const link = (group: OpenConflict[]) =>
    group.length === 1
      ? `/fields/${group[0].fieldId}/conflicts/${group[0].conflictId}`
      : `/fields/${group[0].fieldId}`;
  const shown = fields.slice(0, named);
  const more = fields.length - shown.length;
  const items: { text: string; to: string }[] = [
    ...shown.map((group) => ({ text: group[0].fieldName, to: link(group) })),
    ...(more > 0
      ? [{ text: t("conflictBanner.more", { count: more }), to: "/fields" }]
      : []),
  ];
  // The names joined as a list in the user's language, each name a link.
  const parts = new Intl.ListFormat(i18n.language, {
    type: "conjunction",
  }).formatToParts(items.map((_, index) => `\u0000${index}`));
  const list: ReactNode = parts.map((part, index) => {
    const item =
      part.type === "element" ? items[Number(part.value.slice(1))] : undefined;
    return item ? (
      <Anchor key={index} component={Link} to={item.to} {...linkStyle}>
        {item.text}
      </Anchor>
    ) : (
      <Fragment key={index}>{part.value}</Fragment>
    );
  });
  const label = t(
    shownField === undefined
      ? "conflictBanner.title"
      : "conflictBanner.otherTitle",
    { count: fields.length },
  );
  const plainList = new Intl.ListFormat(i18n.language, {
    type: "conjunction",
  }).format(items.map((item) => item.text));

  return (
    // A landmark, not an alert: it is shown on every page while the conflict is open, and an alert would be announced on
    // each page load.
    <section aria-label={`${label} ${plainList}`}>
      <Alert
        role="none"
        color="red"
        variant="light"
        icon={<IconAlertTriangle aria-hidden />}
        mb="md"
        // The title is in the text colour: Mantine's red title has too little contrast on its light background (NFR-09).
        styles={{ title: { color: "var(--mantine-color-text)" } }}
        title={
          <>
            {label} {list}
          </>
        }
      >
        {t("conflictBanner.text")}
      </Alert>
    </section>
  );
}
