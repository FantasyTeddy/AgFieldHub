import {
  Anchor,
  Button,
  Badge,
  Card,
  Group,
  SegmentedControl,
  Stack,
  Text,
} from "@mantine/core";
import { IconAlertTriangle, IconTrash } from "@tabler/icons-react";
import { useQuery, useSuspenseQuery } from "@tanstack/react-query";
import { useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link, useNavigate } from "react-router";
import { fieldsQuery, type FieldListItem } from "../../api/fields.ts";
import { useDismissDuplicate } from "../../api/duplicates.ts";
import { trashQuery } from "../../api/trash.ts";
import { FieldMap } from "../../components/FieldMap.tsx";
import { MapLegend } from "../../components/MapLegend.tsx";
import { mapColors } from "../../components/mapColors.ts";
import { Page } from "../../components/Page.tsx";
import { useFormat } from "../../i18n/format.ts";

function FieldCard({
  field,
  names,
}: {
  field: FieldListItem;
  names: Map<string, string>;
}) {
  const { t } = useTranslation();
  const format = useFormat();
  return (
    <Card component="li" withBorder padding="sm">
      <Stack gap={4}>
        <Group justify="space-between" wrap="wrap" gap="xs">
          <Anchor component={Link} to={`/fields/${field.id}`} fw={600}>
            {field.name}
          </Anchor>
          {field.openConflicts > 0 && (
            <Badge color="red.9">{t("fields.conflict")}</Badge>
          )}
        </Group>
        <Text size="sm" c="dimmed">
          {field.boundary ? format.area(field.area) : t("fields.noBoundary")}
          {" · "}
          {t("fields.lastChanged", {
            time: format.relativeTime(field.lastChangedAt),
          })}
        </Text>
        {field.possibleDuplicates.map((other) => (
          <Group key={other} gap={4} wrap="wrap" align="center">
            <IconAlertTriangle
              size={16}
              aria-hidden
              color="var(--mantine-color-orange-7)"
              style={{ flexShrink: 0 }}
            />
            <Text size="sm">
              {t("fields.duplicate", { names: names.get(other) ?? "?" })}
            </Text>
            <NotTheSame id={field.id} otherId={other} compact />
          </Group>
        ))}
      </Stack>
    </Card>
  );
}

/** Marks two fields as not the same field (VER-07). */
export function NotTheSame({
  id,
  otherId,
  compact = false,
}: {
  id: string;
  otherId: string;
  /** A small text button, for a line of text; otherwise a regular button. */
  compact?: boolean;
}) {
  const { t } = useTranslation();
  const dismiss = useDismissDuplicate();
  return (
    <Button
      variant={compact ? "subtle" : "default"}
      size={compact ? "compact-xs" : "sm"}
      loading={dismiss.isPending}
      onClick={() => dismiss.mutate({ id, otherId })}
    >
      {t("fields.notTheSame")}
    </Button>
  );
}

/** A link to the trash, with the number of fields in it (DEL-01). */
function TrashLink() {
  const { t } = useTranslation();
  const query = useQuery(trashQuery);
  const count = query.data?.length ?? 0;
  return (
    <Anchor
      component={Link}
      to="/fields/trash"
      style={{ alignSelf: "flex-start" }}
    >
      <Group gap={4} component="span">
        <IconTrash size={16} aria-hidden />
        {count > 0 ? t("trash.linkCount", { count }) : t("trash.link")}
      </Group>
    </Anchor>
  );
}

/** The user's fields as a list or on a map, with markers for conflicts and possible duplicates (UI-04, VER-07). */
export function FieldsPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const { data: unsorted } = useSuspenseQuery(fieldsQuery);
  const { i18n } = useTranslation();
  // Sorted in the user's language, for example with Ä next to A in German (LANG-03).
  const fields = useMemo(() => {
    const collator = new Intl.Collator(i18n.language, { sensitivity: "base" });
    return [...unsorted].sort((a, b) => collator.compare(a.name, b.name));
  }, [unsorted, i18n.language]);
  const [view, setView] = useState<"list" | "map">("list");
  const names = new Map(fields.map((field) => [field.id, field.name]));
  // Kept between renders, so that the map keeps the user's zoom until the fields change.
  const mapFields = useMemo(
    () =>
      fields.map((field) => ({
        id: field.id,
        name: field.name,
        boundary: field.boundary,
        // An open conflict matters more than a possible duplicate.
        marker:
          field.openConflicts > 0
            ? ("conflict" as const)
            : field.possibleDuplicates.length > 0
              ? ("duplicate" as const)
              : undefined,
      })),
    [fields],
  );
  const anyDuplicates = fields.some(
    (field) => field.possibleDuplicates.length > 0,
  );

  return (
    <Page title={t("fields.title")}>
      <Text>{t("fields.intro")}</Text>
      <TrashLink />
      {fields.length === 0 ? (
        <Text>{t("fields.empty")}</Text>
      ) : (
        <>
          <SegmentedControl
            aria-label={t("fields.view.label")}
            value={view}
            onChange={(value) => setView(value === "map" ? "map" : "list")}
            data={[
              { value: "list", label: t("fields.view.list") },
              { value: "map", label: t("fields.view.map") },
            ]}
            style={{ alignSelf: "flex-start" }}
          />
          {anyDuplicates && (
            <Text size="sm" c="dimmed">
              {t("fields.duplicateHelp")}
            </Text>
          )}
          {view === "map" ? (
            <Stack gap="xs">
              <FieldMap
                label={t("fields.mapLabel")}
                height={480}
                fields={mapFields}
                onSelect={(id) => void navigate(`/fields/${id}`)}
              />
              <MapLegend
                items={[
                  { color: mapColors.field, label: t("fields.legend.field") },
                  {
                    color: mapColors.conflict,
                    label: t("fields.legend.conflict"),
                  },
                  {
                    color: mapColors.duplicate,
                    label: t("fields.legend.duplicate"),
                  },
                ]}
              />
            </Stack>
          ) : (
            <Stack
              component="ul"
              gap="sm"
              p={0}
              m={0}
              style={{ listStyle: "none" }}
            >
              {fields.map((field) => (
                <FieldCard key={field.id} field={field} names={names} />
              ))}
            </Stack>
          )}
        </>
      )}
    </Page>
  );
}
