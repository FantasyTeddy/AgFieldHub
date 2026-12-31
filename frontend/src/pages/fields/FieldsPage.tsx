import { Button, Group, Menu, Text, TextInput } from "@mantine/core";
import {
  IconFilter,
  IconSearch,
  IconTrash,
  IconUpload,
} from "@tabler/icons-react";
import { useQuery, useSuspenseQuery } from "@tanstack/react-query";
import { useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link, useNavigate, useSearchParams } from "react-router";
import { fieldsQuery, type FieldListItem } from "../../api/fields.ts";
import { trashQuery } from "../../api/trash.ts";
import { AgShareGuide } from "../../components/AgShareGuide.tsx";
import { FieldShape } from "../../components/FieldShape.tsx";
import { Page } from "../../components/Page.tsx";
import list from "../../components/PanelList.module.css";
import { StatusBadge } from "../../components/StatusBadge.tsx";
import { useFormat } from "../../i18n/format.ts";
import { Sheet, StageMap } from "../../layout/Stage.tsx";
import { useOverviewLegend } from "./legend.ts";
import { markerOf, toMapFields } from "./marker.ts";
import { useFarmId, useFarmPath } from "../../api/farms.ts";

/** Leads to the trash, with the number of fields in it (DEL-01). */
function TrashLink() {
  const { t } = useTranslation();
  const inFarm = useFarmPath();
  const count = useQuery(trashQuery(useFarmId())).data?.length ?? 0;
  return (
    <Button
      component={Link}
      to={inFarm("/fields/trash")}
      variant="default"
      leftSection={<IconTrash size={18} aria-hidden />}
    >
      {count > 0 ? t("trash.linkCount", { count }) : t("trash.link")}
    </Button>
  );
}

/** Leads to the import and to the trash. */
function Footer() {
  const { t } = useTranslation();
  const inFarm = useFarmPath();
  return (
    <Group gap="xs">
      <Button
        component={Link}
        to={inFarm("/fields/import")}
        variant="default"
        leftSection={<IconUpload size={18} aria-hidden />}
      >
        {t("import.link")}
      </Button>
      <TrashLink />
    </Group>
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

/** Narrows the list by what the fields need. The button says which fields are shown. */
function FilterMenu({
  fields,
  filter,
  onChange,
}: {
  fields: FieldListItem[];
  filter: Filter;
  onChange: (filter: Filter) => void;
}) {
  const { t } = useTranslation();
  return (
    <Menu position="bottom-end" withinPortal={false}>
      <Menu.Target>
        <Button
          variant={filter === "all" ? "default" : "light"}
          color={filter === "all" ? undefined : "green"}
          leftSection={<IconFilter size={18} aria-hidden />}
          aria-label={
            filter === "all"
              ? undefined
              : t("fields.filter.active", {
                  filter: t(`fields.filter.${filter}`),
                })
          }
        >
          {filter === "all"
            ? t("fields.filter.label")
            : t(`fields.filter.${filter}`)}
        </Button>
      </Menu.Target>
      <Menu.Dropdown>
        <Menu.RadioGroup
          value={filter}
          onChange={(value) =>
            onChange(filters.find((f) => f === value) ?? "all")
          }
        >
          {filters.map((f) => (
            <Menu.RadioItem key={f} value={f} closeMenuOnClick>
              {t(`fields.filter.${f}`)} (
              {fields.filter((field) => matches(field, f)).length})
            </Menu.RadioItem>
          ))}
        </Menu.RadioGroup>
      </Menu.Dropdown>
    </Menu>
  );
}

/** What needs to be done about a field: a conflict, entries to check, a possible duplicate (UI-04). */
function StatusBadges({ field }: { field: FieldListItem }) {
  const { t } = useTranslation();
  return (
    <Group gap={6} mt={markerOf(field) ? 3 : 0}>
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

function FieldRow({ field }: { field: FieldListItem }) {
  const { t } = useTranslation();
  const inFarm = useFarmPath();
  const format = useFormat();
  return (
    <li className={list.row}>
      <FieldShape boundary={field.boundary} marker={markerOf(field)} />
      <div>
        <Link
          to={inFarm(`/fields/${field.id}`)}
          className={`${list.link} ${list.name}`}
        >
          {field.name}
        </Link>
        <StatusBadges field={field} />
      </div>
      <Text component="span">
        {field.boundary ? format.area(field.area) : t("fields.noBoundary")}
      </Text>
    </li>
  );
}

/**
 * The user's fields as a list beside the map, with markers for conflicts, entries to check and possible duplicates (UI-04,
 * VER-07). Fields in conflict come first; a search and a filter narrow the list and the map.
 */
export function FieldsPage() {
  const { t, i18n } = useTranslation();
  const inFarm = useFarmPath();
  const navigate = useNavigate();
  const format = useFormat();
  const { data: unsorted } = useSuspenseQuery(fieldsQuery(useFarmId()));
  // Sorted in the user's language, with Ä next to A in German, and numbers by value: "Demo 2" before "Demo 10" (LANG-03).
  const fields = useMemo(() => {
    const collator = new Intl.Collator(i18n.language, {
      sensitivity: "base",
      numeric: true,
    });
    return unsorted.toSorted(
      (a, b) =>
        Number(b.openConflicts > 0) - Number(a.openConflicts > 0) ||
        collator.compare(a.name, b.name),
    );
  }, [unsorted, i18n.language]);
  const [params, setParams] = useSearchParams();
  const requested = params.get("filter");
  const filter: Filter = filters.find((f) => f === requested) ?? "all";
  const [search, setSearch] = useState("");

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
  const mapFields = useMemo(() => toMapFields(shown), [shown]);
  const legend = useOverviewLegend(mapFields);

  if (fields.length === 0) {
    return (
      <Page title={t("fields.title")} footer={<Footer />}>
        <Text>{t("fields.empty")}</Text>
        <Sheet label={t("agShare.title")}>
          <AgShareGuide />
        </Sheet>
      </Page>
    );
  }
  return (
    <Page
      title={t("fields.summary", {
        count: fields.length,
        area: format.area(fields.reduce((sum, field) => sum + field.area, 0)),
      })}
      tabTitle={t("fields.title")}
      footer={<Footer />}
    >
      <StageMap
        label={t("fields.mapLabel")}
        fields={mapFields}
        onSelect={(id) => void navigate(inFarm(`/fields/${id}`))}
        legend={legend}
      />
      <div>
        <Group gap="xs" wrap="nowrap" mb="md">
          <TextInput
            style={{ flex: 1, minWidth: 0 }}
            placeholder={t("fields.search")}
            aria-label={t("fields.search")}
            leftSection={<IconSearch size={18} aria-hidden />}
            value={search}
            onChange={(event) => setSearch(event.currentTarget.value)}
          />
          <FilterMenu
            fields={fields}
            filter={filter}
            onChange={(value) => {
              const next = new URLSearchParams(params);
              if (value === "all") {
                next.delete("filter");
              } else {
                next.set("filter", value);
              }
              setParams(next, { replace: true });
            }}
          />
        </Group>
        {shown.length === 0 ? (
          <Text>{t("fields.noMatch")}</Text>
        ) : (
          <ul className={list.list} aria-label={t("fields.title")}>
            {shown.map((field) => (
              <FieldRow key={field.id} field={field} />
            ))}
          </ul>
        )}
      </div>
    </Page>
  );
}
