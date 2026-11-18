import { Alert, Anchor } from "@mantine/core";
import { IconAlertTriangle } from "@tabler/icons-react";
import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { Link, useMatch } from "react-router";
import { openConflictsQuery } from "../api/conflicts.ts";

// The link is in the text colour, underlined: the green of links has too little contrast on the red banner (NFR-09).
const linkStyle = { c: "inherit", fw: 600, underline: "always" } as const;

/**
 * While a conflict is open, a banner on every page links to it (UI-03): to the field, or to the field list if several
 * fields have conflicts. The pages of a field show its conflicts themselves, so there the banner leaves that field out.
 */
export function ConflictBanner() {
  const { t } = useTranslation();
  const query = useQuery(openConflictsQuery);
  // The field page and its resolve pages, for example /fields/123 and /fields/123/conflicts/456.
  const shownField = useMatch({ path: "/fields/:id", end: false })?.params.id;
  const conflicts = (query.data ?? []).filter(
    (conflict) => conflict.fieldId !== shownField,
  );
  const fields = [...new Map(conflicts.map((c) => [c.fieldId, c])).values()];
  const first = fields[0];
  if (first === undefined) {
    return null;
  }
  const title =
    fields.length === 1
      ? t("conflictBanner.one", { name: first.fieldName })
      : t("conflictBanner.several", { count: fields.length });
  return (
    // A landmark, not an alert: it is shown on every page while the conflict is open, and an alert would be announced on
    // each page load.
    <section aria-label={title}>
      <Alert
        role="none"
        color="red"
        variant="light"
        icon={<IconAlertTriangle aria-hidden />}
        mb="md"
        // The title is in the text colour: Mantine's red title has too little contrast on its light background (NFR-09).
        styles={{ title: { color: "var(--mantine-color-text)" } }}
        title={title}
      >
        {t("conflictBanner.text")}{" "}
        {conflicts.length === 1 ? (
          <Anchor
            component={Link}
            to={`/fields/${first.fieldId}/conflicts/${first.conflictId}`}
            {...linkStyle}
          >
            {t("conflictBanner.resolve")}
          </Anchor>
        ) : fields.length === 1 ? (
          <Anchor
            component={Link}
            to={`/fields/${first.fieldId}`}
            {...linkStyle}
          >
            {t("conflictBanner.open")}
          </Anchor>
        ) : (
          <Anchor component={Link} to="/fields" {...linkStyle}>
            {t("conflictBanner.list")}
          </Anchor>
        )}
      </Alert>
    </section>
  );
}
