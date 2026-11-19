import { Anchor, Button, Text } from "@mantine/core";
import { notifications } from "@mantine/notifications";
import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import {
  trashQuery,
  useDeletePermanently,
  useEmptyTrash,
  useRestoreFromTrash,
  type TrashItem,
} from "../../api/trash.ts";
import { ConfirmButton } from "../../components/ConfirmButton.tsx";
import { ErrorAlert } from "../../components/ErrorText.tsx";
import { Loading } from "../../components/Loading.tsx";
import { Page } from "../../components/Page.tsx";
import { useFormat } from "../../i18n/format.ts";
import { useDeletion } from "./parts.ts";
import { RemoveButton } from "./TrashButtons.tsx";
import { FieldShape } from "../../components/FieldShape.tsx";
import { Panel, PanelItem, PanelList } from "../../components/Panel.tsx";

/** A field in the trash: restore it, or remove it permanently after a confirmation (DEL-01, DEL-03). */
function TrashCard({ item }: { item: TrashItem }) {
  const { t } = useTranslation();
  const format = useFormat();
  const deletion = useDeletion();
  const restore = useRestoreFromTrash(item.id);
  const remove = useDeletePermanently(item.id);
  const titleId = `trash-${item.id}`;
  return (
    <PanelItem
      picture={<FieldShape boundary={item.boundary} />}
      actions={
        <>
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
        </>
      }
    >
      <Anchor
        component={Link}
        to={`/fields/${item.id}`}
        c="inherit"
        fw={650}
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
    </PanelItem>
  );
}

/** The fields in the trash (DEL-01). Fields are removed permanently only here (DEL-03). */
export function TrashPage() {
  const { t } = useTranslation();
  const query = useQuery(trashQuery);
  const empty = useEmptyTrash();

  if (query.isPending) {
    return <Loading />;
  }
  if (query.isError) {
    return <ErrorAlert error={query.error} />;
  }
  const items = query.data;
  return (
    <Page
      title={t("trash.title")}
      back={{ to: "/fields", label: t("fields.back") }}
      description={t("trash.intro")}
    >
      {items.length === 0 ? (
        <Text>{t("trash.empty")}</Text>
      ) : (
        <>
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
              color="red.9"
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
          <Panel>
            <PanelList>
              {items.map((item) => (
                <TrashCard key={item.id} item={item} />
              ))}
            </PanelList>
          </Panel>
        </>
      )}
    </Page>
  );
}
