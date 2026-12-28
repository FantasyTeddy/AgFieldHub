import { Anchor, Button, Group, Text } from "@mantine/core";
import { notifications } from "@mantine/notifications";
import { useQuery } from "@tanstack/react-query";
import { useMemo } from "react";
import { useTranslation } from "react-i18next";
import { Link, useNavigate } from "react-router";
import { fieldsQuery } from "../../api/fields.ts";
import {
  trashQuery,
  useDeletePermanently,
  useEmptyTrash,
  useRestoreFromTrash,
  type TrashItem,
} from "../../api/trash.ts";
import { ConfirmButton } from "../../components/ConfirmButton.tsx";
import { isRefused } from "../../api/reachability.ts";
import { ErrorAlert, LoadError } from "../../components/ErrorText.tsx";
import { Loading } from "../../components/Loading.tsx";
import { Page } from "../../components/Page.tsx";
import list from "../../components/PanelList.module.css";
import { useFormat } from "../../i18n/format.ts";
import { StageMap } from "../../layout/Stage.tsx";
import { useOverviewLegend } from "./legend.ts";
import { toMapFields } from "./marker.ts";
import { useDeletion } from "./parts.ts";
import { RemoveButton } from "./TrashButtons.tsx";
import classes from "./TrashPage.module.css";

/** A field in the trash: restore it, or remove it permanently after a confirmation (DEL-01, DEL-03). */
function TrashEntry({ item }: { item: TrashItem }) {
  const { t } = useTranslation();
  const format = useFormat();
  const deletion = useDeletion();
  const restore = useRestoreFromTrash(item.id);
  const remove = useDeletePermanently(item.id);
  const titleId = `trash-${item.id}`;
  return (
    <li className={`${list.row} ${classes.item}`}>
      <Anchor
        component={Link}
        to={`/fields/${item.id}`}
        c="inherit"
        className={list.name}
        id={titleId}
      >
        {item.name}
      </Anchor>
      <Text size="sm" c="dimmed">
        {deletion(
          {
            deviceId: item.trashedByDeviceId,
            deviceName: item.trashedByDeviceName,
          },
          { device: "trash.deleted", web: "trash.deletedWeb" },
          { time: format.dateTime(item.trashedAt) },
        )}
      </Text>
      <ErrorAlert error={restore.error ?? remove.error} />
      <Group gap="xs">
        <Button
          variant="default"
          aria-describedby={titleId}
          loading={restore.isPending}
          onClick={() => {
            restore
              .mutateAsync()
              .then(() =>
                notifications.show({
                  color: "green",
                  message: t("trash.restored", { name: item.name }),
                }),
              )
              .catch(() => undefined);
          }}
        >
          {t("trash.restore")}
        </Button>
        <RemoveButton
          name={item.name}
          describedBy={titleId}
          onConfirm={() => remove.mutateAsync(item.trashedAt)}
        />
      </Group>
    </li>
  );
}

/** The fields in the trash (DEL-01). Fields are removed permanently only here (DEL-03). */
export function TrashPage() {
  const { t } = useTranslation();
  const query = useQuery(trashQuery);
  const empty = useEmptyTrash();
  const navigate = useNavigate();
  // The map keeps showing the other fields.
  const fields = useQuery(fieldsQuery).data;
  const mapFields = useMemo(() => toMapFields(fields ?? []), [fields]);
  const legend = useOverviewLegend(mapFields);

  if (query.isPending) {
    return <Loading />;
  }
  if (query.isLoadingError || isRefused(query.error)) {
    return <LoadError error={query.error} />;
  }
  const items = query.data;
  return (
    <Page
      title={t("trash.title")}
      back={{ to: "/fields", label: t("fields.back") }}
      description={t("trash.intro")}
    >
      <StageMap
        label={t("fields.mapLabel")}
        fields={mapFields}
        onSelect={(id) => void navigate(`/fields/${id}`)}
        legend={legend}
      />
      {items.length === 0 ? (
        <Text>{t("trash.empty")}</Text>
      ) : (
        <>
          <ul className={list.list} aria-label={t("trash.title")}>
            {items.map((item) => (
              <TrashEntry key={item.id} item={item} />
            ))}
          </ul>
          <ErrorAlert error={empty.error} />
          <div>
            <ConfirmButton
              label={t("trash.emptyTrash")}
              title={t("trash.emptyTitle", { count: items.length })}
              summary={t("trash.emptySummary")}
              highlight={{
                title: t("trash.removeWarning"),
                text: t("trash.removeWarningText"),
                warning: true,
              }}
              color="red"
              onConfirm={() =>
                empty.mutateAsync(items).then((result) =>
                  notifications.show({
                    color: "green",
                    message: t("trash.emptied", { count: result.removed }),
                  }),
                )
              }
            />
          </div>
        </>
      )}
    </Page>
  );
}
