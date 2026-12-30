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
import { FieldShape } from "../../components/FieldShape.tsx";
import { Loading } from "../../components/Loading.tsx";
import { Page } from "../../components/Page.tsx";
import list from "../../components/PanelList.module.css";
import { useFormat } from "../../i18n/format.ts";
import { StageMap } from "../../layout/Stage.tsx";
import { useTrashLegend } from "./legend.ts";
import { useDeletion } from "./parts.ts";
import { RemoveButton } from "./TrashButtons.tsx";
import classes from "./TrashPage.module.css";
import { useFarmId, useFarmPath, useIsOwner } from "../../api/farms.ts";

/** A field in the trash: restore it, or remove it permanently after a confirmation (DEL-01, DEL-03). */
function TrashEntry({ item }: { item: TrashItem }) {
  const { t } = useTranslation();
  const inFarm = useFarmPath();
  const format = useFormat();
  const deletion = useDeletion();
  const restore = useRestoreFromTrash(item.id);
  const remove = useDeletePermanently(item.id);
  const isOwner = useIsOwner();
  const titleId = `trash-${item.id}`;
  return (
    <li className={`${list.row} ${classes.item}`}>
      <FieldShape boundary={item.boundary} trashed size={30} />
      <Anchor
        component={Link}
        to={inFarm(`/fields/${item.id}`)}
        c="inherit"
        className={list.name}
        id={titleId}
      >
        {item.name}
      </Anchor>
      <Text component="span">
        {item.boundary ? format.area(item.area) : t("fields.noBoundary")}
      </Text>
      <Text size="sm" c="dimmed" className={list.text}>
        {deletion(
          {
            deviceId: item.trashedByDeviceId,
            deviceName: item.trashedByDeviceName,
            person: item.trashedBy,
          },
          { device: "trash.deleted", web: "trash.deletedWeb" },
          { time: format.dateTime(item.trashedAt) },
        )}
      </Text>
      <div className={list.text}>
        <ErrorAlert error={restore.error ?? remove.error} />
      </div>
      <Group gap={8} className={list.text}>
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
        {isOwner && (
          <RemoveButton
            name={item.name}
            describedBy={titleId}
            onConfirm={() => remove.mutateAsync(item.trashedAt)}
          />
        )}
      </Group>
    </li>
  );
}

/** The fields in the trash (DEL-01). Fields are removed permanently only here, by owners of the farm (DEL-03). */
export function TrashPage() {
  const { t } = useTranslation();
  const farmId = useFarmId();
  const inFarm = useFarmPath();
  const isOwner = useIsOwner();
  const query = useQuery(trashQuery(farmId));
  const empty = useEmptyTrash();
  const navigate = useNavigate();
  // The map shows where the deleted fields were, among the others.
  const fields = useQuery(fieldsQuery(farmId)).data;
  const trashed = query.data;
  const mapFields = useMemo(
    () => [
      ...(fields ?? []).map(({ id, name, boundary }) => ({
        id,
        name,
        boundary,
        pale: true,
      })),
      ...(trashed ?? []).map(({ id, name, boundary }) => ({
        id,
        name,
        boundary,
        trashed: true,
      })),
    ],
    [fields, trashed],
  );
  const legend = useTrashLegend(mapFields);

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
      back={{ to: inFarm("/fields"), label: t("fields.back") }}
      description={`${t("trash.intro")} ${t(isOwner ? "trash.introOwner" : "trash.introMember")}`}
    >
      <StageMap
        label={t("fields.mapLabel")}
        fields={mapFields}
        onSelect={(id) => void navigate(inFarm(`/fields/${id}`))}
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
          {isOwner && (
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
          )}
        </>
      )}
    </Page>
  );
}
