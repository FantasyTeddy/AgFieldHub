import { Anchor, Button, Card, Group, Stack, Text } from "@mantine/core";
import { notifications } from "@mantine/notifications";
import { IconArrowLeft } from "@tabler/icons-react";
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

/** A field in the trash: restore it, or remove it permanently after a confirmation (DEL-01, DEL-03). */
function TrashCard({ item }: { item: TrashItem }) {
  const { t } = useTranslation();
  const format = useFormat();
  const deletion = useDeletion();
  const restore = useRestoreFromTrash(item.id);
  const remove = useDeletePermanently(item.id);
  const titleId = `trash-${item.id}`;
  return (
    <Card component="li" withBorder padding="sm">
      <Stack gap="xs">
        <div>
          <Anchor
            component={Link}
            to={`/fields/${item.id}`}
            fw={600}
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
        </div>
        <ErrorAlert error={restore.error ?? remove.error} />
        <Group gap="xs">
          <Button
            variant="default"
            size="xs"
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
      </Stack>
    </Card>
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
    <Page title={t("trash.title")}>
      <Anchor component={Link} to="/fields">
        <Group gap={4} component="span">
          <IconArrowLeft size={16} aria-hidden />
          {t("fields.back")}
        </Group>
      </Anchor>
      <Text>{t("trash.intro")}</Text>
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
          <Stack
            component="ul"
            gap="sm"
            p={0}
            m={0}
            style={{ listStyle: "none" }}
          >
            {items.map((item) => (
              <TrashCard key={item.id} item={item} />
            ))}
          </Stack>
        </>
      )}
    </Page>
  );
}
