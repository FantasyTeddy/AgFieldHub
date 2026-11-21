import {
  Anchor,
  Button,
  Card,
  Chip,
  Group,
  SegmentedControl,
  Stack,
  Table,
  Text,
  TextInput,
} from "@mantine/core";
import { useMediaQuery } from "@mantine/hooks";
import { IconSearch, IconTrash } from "@tabler/icons-react";
import { useQuery, useSuspenseQuery } from "@tanstack/react-query";
import { Fragment, useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link, useNavigate, useSearchParams } from "react-router";
import { fieldsQuery, type FieldListItem } from "../../api/fields.ts";
import { useDismissDuplicate } from "../../api/duplicates.ts";
import { trashQuery } from "../../api/trash.ts";
import { FieldMap } from "../../components/FieldMap.tsx";
import { FieldShape } from "../../components/FieldShape.tsx";
import { StatusBadge } from "../../components/StatusBadge.tsx";
import { MapLegend } from "../../components/MapLegend.tsx";
import { mapColors } from "../../components/mapColors.ts";
import { Page } from "../../components/Page.tsx";
import { useFormat } from "../../i18n/format.ts";
import classes from "./FieldsPage.module.css";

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
    <Anchor component={Link} to="/fields/trash" fw={600}>
      <Group gap={4} component="span" wrap="nowrap">
        <IconTrash size={18} aria-hidden />
        {count > 0 ? t("trash.linkCount", { count }) : t("trash.link")}
      </Group>
    </Anchor>
  );
}

/** Which fields the list shows; kept in the address, so that other pages can link to a filtered list. */
const filters = ["all", "conflicts", "review", "duplicates"] as const;
type Filter = (typeof filters)[number];

function matches(field: FieldListItem, filter: Filter): boolean {
  switch (filter) {
    case "conflicts":
      return field.openConflicts > 0;
    case "review":
      return field.openEntries > 0;
    case "duplicates":
      return field.possibleDuplicates.length > 0;
    default:
      return true;
  }
}

/** What needs to be done about a field: a conflict, entries to review, a possible duplicate (UI-04). */
function StatusBadges({ field }: { field: FieldListItem }) {
  const { t } = useTranslation();
  return (
    <Group gap={6}>
      {field.openConflicts > 0 && (
        <StatusBadge status="conflict">{t("fields.conflict")}</StatusBadge>
      )}
      {field.openEntries > 0 && (
        <StatusBadge status="review">{t("fields.status.review")}</StatusBadge>
      )}
      {field.possibleDuplicates.length > 0 && (
        <StatusBadge status="duplicate">
          {t("fields.status.duplicate")}
        </StatusBadge>
      )}
    </Group>
  );
}

/** The fields a field may be the same as, each with the way to say it is not (VER-07). */
function Duplicates({
  field,
  names,
}: {
  field: FieldListItem;
  names: Map<string, string>;
}) {
  const { t } = useTranslation();
  return field.possibleDuplicates.map((other) => (
    <Group key={other} gap={4} wrap="wrap" align="center">
      <Text size="sm" c="dimmed">
        {t("fields.duplicate", { names: names.get(other) ?? "?" })}
      </Text>
      <NotTheSame id={field.id} otherId={other} compact />
    </Group>
  ));
}

function NameLink({ field }: { field: FieldListItem }) {
  return (
    <Anchor
      component={Link}
      to={`/fields/${field.id}`}
      c="inherit"
      fw={650}
      className={classes.name}
    >
      {field.name}
    </Anchor>
  );
}

interface ListProps {
  groups: { label?: string; fields: FieldListItem[] }[];
  names: Map<string, string>;
}

/** On wider screens: a table with the field, its status, area and last change. */
function FieldTable({ groups, names }: ListProps) {
  const { t } = useTranslation();
  const format = useFormat();
  return (
    <Card withBorder padding={0}>
      <Table className={classes.table} verticalSpacing="sm">
        <Table.Thead>
          <Table.Tr>
            <Table.Th>{t("fields.column.field")}</Table.Th>
            <Table.Th>{t("fields.column.status")}</Table.Th>
            <Table.Th className={classes.number}>
              {t("fields.column.area")}
            </Table.Th>
            <Table.Th>{t("fields.column.changed")}</Table.Th>
          </Table.Tr>
        </Table.Thead>
        {/* Each group is a row group, with its name as the header of its rows. */}
        {groups.map((group) => (
          <Table.Tbody key={group.label ?? "all"}>
            {group.label && (
              <Table.Tr className={classes.groupRow}>
                <Table.Th colSpan={4} scope="rowgroup">
                  {group.label}
                </Table.Th>
              </Table.Tr>
            )}
            {group.fields.map((field) => (
              <Table.Tr
                key={field.id}
                data-conflict={field.openConflicts > 0 || undefined}
              >
                <Table.Td>
                  <Group gap="sm" wrap="nowrap" align="center">
                    <FieldShape
                      boundary={field.boundary}
                      conflict={field.openConflicts > 0}
                    />
                    <div>
                      <NameLink field={field} />
                      <Duplicates field={field} names={names} />
                    </div>
                  </Group>
                </Table.Td>
                <Table.Td>
                  <StatusBadges field={field} />
                </Table.Td>
                <Table.Td className={classes.number}>
                  {field.boundary
                    ? format.area(field.area)
                    : t("fields.noBoundary")}
                </Table.Td>
                <Table.Td>
                  <Text size="sm" c="dimmed">
                    {format.relativeTime(field.lastChangedAt)}
                  </Text>
                </Table.Td>
              </Table.Tr>
            ))}
          </Table.Tbody>
        ))}
      </Table>
    </Card>
  );
}

/** On phones: one row per field, with the details below the name. */
function FieldRows({ groups, names }: ListProps) {
  const { t } = useTranslation();
  const format = useFormat();
  return (
    <Card withBorder padding={0}>
      {groups.map((group) => (
        <Fragment key={group.label ?? "all"}>
          {group.label && (
            <Text component="h2" className={classes.groupLabel}>
              {group.label}
            </Text>
          )}
          <ul className={classes.rows}>
            {group.fields.map((field) => (
              <li
                key={field.id}
                className={classes.row}
                data-conflict={field.openConflicts > 0 || undefined}
              >
                <FieldShape
                  boundary={field.boundary}
                  conflict={field.openConflicts > 0}
                />
                <Stack gap={2} className={classes.rowText}>
                  <NameLink field={field} />
                  <Text size="sm" c="dimmed">
                    {field.boundary
                      ? format.area(field.area)
                      : t("fields.noBoundary")}
                    {" · "}
                    {t("fields.lastChanged", {
                      time: format.relativeTime(field.lastChangedAt),
                    })}
                  </Text>
                  <StatusBadges field={field} />
                  <Duplicates field={field} names={names} />
                </Stack>
              </li>
            ))}
          </ul>
        </Fragment>
      ))}
    </Card>
  );
}

/**
 * The user's fields as a list or on a map, with markers for conflicts, entries to review and possible duplicates (UI-04,
 * VER-07). Fields in conflict come first; a search and filters narrow the list.
 */
export function FieldsPage() {
  const { t, i18n } = useTranslation();
  const navigate = useNavigate();
  const format = useFormat();
  // Mantine's "sm" breakpoint, as in the page frame.
  const phone = useMediaQuery("(max-width: 48em)", undefined, {
    getInitialValueInEffect: false,
  });
  const { data: unsorted } = useSuspenseQuery(fieldsQuery);
  // Sorted in the user's language, with Ä next to A in German, and numbers by value: "Demo 2" before "Demo 10" (LANG-03).
  const fields = useMemo(() => {
    const collator = new Intl.Collator(i18n.language, {
      sensitivity: "base",
      numeric: true,
    });
    return [...unsorted].sort((a, b) => collator.compare(a.name, b.name));
  }, [unsorted, i18n.language]);
  const [params, setParams] = useSearchParams();
  const requested = params.get("filter");
  const filter: Filter = filters.find((f) => f === requested) ?? "all";
  const [search, setSearch] = useState("");
  const [view, setView] = useState<"list" | "map">("list");
  const names = new Map(fields.map((field) => [field.id, field.name]));

  const term = search.trim().toLocaleLowerCase(i18n.language);
  // Kept between renders, so that the map keeps the user's zoom until the shown fields change.
  const shown = useMemo(
    () =>
      fields.filter(
        (field) =>
          matches(field, filter) &&
          field.name.toLocaleLowerCase(i18n.language).includes(term),
      ),
    [fields, filter, term, i18n.language],
  );
  const inConflict = shown.filter((field) => field.openConflicts > 0);
  const others = shown.filter((field) => field.openConflicts === 0);
  // Fields in conflict first, under their own heading, unless the list shows only them.
  const groups =
    inConflict.length > 0 && others.length > 0
      ? [
          { label: t("fields.group.conflicts"), fields: inConflict },
          { label: t("fields.group.others"), fields: others },
        ]
      : [{ fields: shown }];

  const mapFields = useMemo(
    () =>
      shown.map((field) => ({
        id: field.id,
        name: field.name,
        boundary: field.boundary,
        // In the order of "Needs your attention": a conflict, then entries to review, then a possible duplicate.
        marker:
          field.openConflicts > 0
            ? ("conflict" as const)
            : field.openEntries > 0
              ? ("review" as const)
              : field.possibleDuplicates.length > 0
                ? ("duplicate" as const)
                : undefined,
      })),
    [shown],
  );
  const area = fields.reduce((sum, field) => sum + field.area, 0);
  const count = (f: Filter) =>
    fields.filter((field) => matches(field, f)).length;

  return (
    <Page
      title={t("fields.title")}
      description={
        fields.length === 0
          ? undefined
          : t("fields.summary", {
              count: fields.length,
              area: format.area(area),
            })
      }
    >
      <Group justify="space-between" align="center">
        <Text>{t("fields.intro")}</Text>
        <TrashLink />
      </Group>
      {fields.length === 0 ? (
        <Text>{t("fields.empty")}</Text>
      ) : (
        <>
          <div className={classes.toolbar}>
            <TextInput
              className={classes.search}
              placeholder={t("fields.search")}
              aria-label={t("fields.search")}
              leftSection={<IconSearch size={18} aria-hidden />}
              value={search}
              onChange={(event) => setSearch(event.currentTarget.value)}
            />
            <Chip.Group
              multiple={false}
              value={filter}
              onChange={(value) => {
                const next = new URLSearchParams(params);
                if (value === "all") {
                  next.delete("filter");
                } else {
                  next.set("filter", value);
                }
                setParams(next, { replace: true });
              }}
            >
              <Group
                gap={6}
                role="radiogroup"
                aria-label={t("fields.filter.label")}
              >
                {filters.map((f) => (
                  <Chip key={f} value={f} type="radio" variant="outline">
                    {t(`fields.filter.${f}`)} {count(f)}
                  </Chip>
                ))}
              </Group>
            </Chip.Group>
            <SegmentedControl
              aria-label={t("fields.view.label")}
              value={view}
              onChange={(value) => setView(value === "map" ? "map" : "list")}
              data={[
                { value: "list", label: t("fields.view.list") },
                { value: "map", label: t("fields.view.map") },
              ]}
            />
          </div>
          {/* Whenever a shown field is marked, so that the mark is explained (UI-08). */}
          {shown.some((field) => field.possibleDuplicates.length > 0) && (
            <Text size="sm" c="dimmed">
              {t("fields.duplicateHelp")}
            </Text>
          )}
          {shown.length === 0 ? (
            <Text>{t("fields.noMatch")}</Text>
          ) : view === "map" ? (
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
                    color: mapColors.review,
                    label: t("fields.legend.review"),
                  },
                  {
                    color: mapColors.duplicate,
                    label: t("fields.legend.duplicate"),
                  },
                ]}
              />
            </Stack>
          ) : phone ? (
            <FieldRows groups={groups} names={names} />
          ) : (
            <FieldTable groups={groups} names={names} />
          )}
        </>
      )}
    </Page>
  );
}
