import {
  Alert,
  Anchor,
  Badge,
  Button,
  Card,
  Group,
  List,
  Loader,
  SimpleGrid,
  Stack,
  Text,
  Title,
} from "@mantine/core";
import { notifications } from "@mantine/notifications";
import { IconArrowLeft, IconTrash } from "@tabler/icons-react";
import { useQuery } from "@tanstack/react-query";
import { useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link, useNavigate, useParams } from "react-router";
import { ApiProblem } from "../../api/client.ts";
import {
  useDeletePermanently,
  useMoveToTrash,
  useRestoreFromTrash,
} from "../../api/trash.ts";
import { fieldConflictsQuery } from "../../api/conflicts.ts";
import {
  fieldQuery,
  useRestoreVersion,
  versionQuery,
  type FieldDetail,
  type VersionInfo,
} from "../../api/fields.ts";
import { ConfirmButton } from "../../components/ConfirmButton.tsx";
import { ErrorAlert } from "../../components/ErrorText.tsx";
import { FieldMap } from "../../components/FieldMap.tsx";
import { MapLegend } from "../../components/MapLegend.tsx";
import { mapColors } from "../../components/mapColors.ts";
import { Loading } from "../../components/Loading.tsx";
import { Page } from "../../components/Page.tsx";
import { useFormat } from "../../i18n/format.ts";
import { ConflictNotice } from "./ConflictPage.tsx";
import { useDescribeDifference } from "./describe.ts";
import { useDeletion } from "./parts.ts";
import { MoveToTrashButton, RemoveButton } from "./TrashButtons.tsx";
import { EntriesSection } from "./EntriesSection.tsx";

function Fact({ label, value }: { label: string; value: string }) {
  return (
    <div>
      <Text size="sm" c="dimmed">
        {label}
      </Text>
      <Text fw={600}>{value}</Text>
    </div>
  );
}

/** A version in the history: what it changed, and a button to compare it with the current one. */
function VersionItem({
  version,
  isCurrent,
  onCompare,
}: {
  version: VersionInfo;
  isCurrent: boolean;
  onCompare: (opener: HTMLButtonElement) => void;
}) {
  const { t } = useTranslation();
  const deletion = useDeletion();
  const format = useFormat();
  const describe = useDescribeDifference();
  return (
    <Stack component="li" gap={4}>
      <Group gap="xs" wrap="wrap">
        <Text fw={600}>
          {t("fields.detail.version", { number: version.number })}
        </Text>
        <Text size="sm" c="dimmed">
          {format.dateTime(version.createdAt)}
        </Text>
        {isCurrent && <Badge>{t("fields.detail.current")}</Badge>}
      </Group>
      <Text size="sm">
        {version.number === 1
          ? t("fields.detail.firstVersion")
          : [
              ...(version.kind === "Restore" && version.restoredVersionNumber
                ? [
                    t("fields.detail.restoredVersion", {
                      number: version.restoredVersionNumber,
                    }),
                  ]
                : []),
              ...(version.kind === "Resolution"
                ? [t("fields.detail.resolution")]
                : []),
              ...(version.restoredFromTrash
                ? [
                    version.restoredFromTrash.deletedAt
                      ? deletion(
                          version.restoredFromTrash,
                          {
                            device: "fields.detail.restoredFromTrash",
                            web: "fields.detail.restoredFromTrashWeb",
                          },
                          {
                            time: format.dateTime(
                              version.restoredFromTrash.deletedAt,
                            ),
                          },
                        )
                      : t("fields.detail.restoredFromTrashUnknown"),
                  ]
                : []),
              ...(version.kind === "VariantRestored"
                ? [t("fields.detail.variantRestored")]
                : []),
              ...(version.kind === "AttentionApplied"
                ? [t("fields.detail.attentionApplied")]
                : []),
              ...(version.changes.length === 0
                ? [t("fields.detail.noChanges")]
                : version.changes.map(describe)),
            ].join(", ")}
      </Text>
      {!isCurrent && (
        <div>
          <Button
            variant="default"
            size="xs"
            onClick={(event) => onCompare(event.currentTarget)}
          >
            {t("fields.detail.compare")}
          </Button>
        </div>
      )}
    </Stack>
  );
}

/** A version compared with the current one, on the map and as a list of differences (UI-05). */
function Comparison({
  field,
  versionId,
  onClose,
}: {
  field: FieldDetail;
  versionId: string;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const describe = useDescribeDifference();
  const query = useQuery(versionQuery(field.id, versionId));
  const restore = useRestoreVersion(field.id);
  // Keyboard and screen reader users are taken to the comparison when it opens (NFR-09).
  const heading = useRef<HTMLHeadingElement>(null);
  const loaded = query.isSuccess;
  useEffect(() => {
    if (loaded) {
      heading.current?.focus();
    }
  }, [loaded]);

  if (query.isPending) {
    return <Loader size="sm" />;
  }
  if (query.isError) {
    return <ErrorAlert error={query.error} />;
  }
  const version = query.data;
  return (
    <Card withBorder padding="md">
      <Stack>
        <Title order={2} size="h4" ref={heading} tabIndex={-1}>
          {t("fields.detail.comparing", { number: version.number })}
        </Title>
        <FieldMap
          label={t("fields.detail.comparing", { number: version.number })}
          state={field.state}
          compare={version.state}
        />
        <MapLegend
          items={[
            {
              color: mapColors.field,
              label: t("fields.detail.legendCurrentBoundary"),
            },
            {
              color: mapColors.line,
              label: t("fields.detail.legendCurrentLines"),
            },
            {
              color: mapColors.compare,
              label: t("fields.detail.version", { number: version.number }),
              dashed: true,
            },
          ]}
        />
        {version.differencesToCurrent.length === 0 ? (
          <Text>{t("fields.detail.noDifferences")}</Text>
        ) : (
          <div>
            <Text>{t("fields.detail.differencesIntro")}</Text>
            <List>
              {version.differencesToCurrent.map((difference) => (
                <List.Item key={`${difference.part}:${difference.lineName}`}>
                  {describe(difference)}
                </List.Item>
              ))}
            </List>
          </div>
        )}
        <ErrorAlert error={restore.error} />
        <Group gap="sm">
          {version.differencesToCurrent.length > 0 && !field.trashedAt && (
            <ConfirmButton
              label={t("fields.detail.restore")}
              variant="filled"
              title={t("fields.detail.restoreTitle", {
                number: version.number,
              })}
              summary={t("fields.detail.restoreSummary", {
                number: version.number,
              })}
              highlight={{
                title: t("fields.detail.restoreAction"),
                text: t("fields.detail.restoreActionText"),
              }}
              details={
                <>
                  {t("fields.detail.restoreDetails")}
                  {field.openConflicts > 0 &&
                    ` ${t("fields.detail.restoreConflicts")}`}
                </>
              }
              onConfirm={() =>
                restore.mutateAsync(version.id).then((restored) => {
                  notifications.show({
                    color: "green",
                    message: t("fields.detail.restored", {
                      number: version.number,
                      newNumber: restored.number,
                    }),
                  });
                  onClose();
                })
              }
            />
          )}
          <Button variant="default" onClick={onClose}>
            {t("fields.detail.closeCompare")}
          </Button>
        </Group>
      </Stack>
    </Card>
  );
}

/** The open conflicts of the field, oldest first. */
function Conflicts({ field }: { field: FieldDetail }) {
  const query = useQuery(fieldConflictsQuery(field.id));
  if (query.isPending) {
    return <Loader size="sm" />;
  }
  if (query.isError) {
    return <ErrorAlert error={query.error} />;
  }
  return query.data.map((conflict) => (
    <ConflictNotice key={conflict.id} fieldId={field.id} conflict={conflict} />
  ));
}

/** A field in the trash: who deleted it, and restoring or removing it (DEL-01, DEL-02, DEL-03). */
function InTrash({ field }: { field: FieldDetail }) {
  const { t } = useTranslation();
  const format = useFormat();
  const deletion = useDeletion();
  const navigate = useNavigate();
  const restore = useRestoreFromTrash(field.id);
  const remove = useDeletePermanently(field.id);
  return (
    <Alert
      color="yellow"
      icon={<IconTrash aria-hidden />}
      // The title is in the text colour: Mantine's yellow title has too little contrast on its light background (NFR-09).
      styles={{ title: { color: "var(--mantine-color-text)" } }}
      title={deletion(
        {
          deviceId: field.trashedByDeviceId,
          deviceName: field.trashedByDeviceName,
        },
        { device: "trash.inTrash", web: "trash.inTrashWeb" },
        { time: format.dateTime(field.trashedAt ?? "") },
      )}
    >
      <Stack gap="xs" align="flex-start">
        <Text size="sm">{t("trash.inTrashText")}</Text>
        <ErrorAlert error={restore.error ?? remove.error} />
        <Group gap="xs">
          <Button
            size="xs"
            loading={restore.isPending}
            onClick={() => {
              restore
                .mutateAsync()
                .then(() =>
                  notifications.show({
                    color: "green",
                    message: t("trash.restored", { name: field.state.name }),
                  }),
                )
                .catch(() => undefined);
            }}
          >
            {t("trash.restore")}
          </Button>
          <RemoveButton
            name={field.state.name}
            onConfirm={() =>
              remove
                .mutateAsync(field.trashedAt ?? "")
                .then(() => navigate("/fields/trash"))
            }
          />
        </Group>
      </Stack>
    </Alert>
  );
}

/** The end of the field page: moving the field to the trash. */
function DeleteSection({ field }: { field: FieldDetail }) {
  const { t } = useTranslation();
  const move = useMoveToTrash(field.id);
  return (
    <Stack gap="xs" align="flex-start">
      <Title order={2} size="h3">
        {t("trash.deleteTitle")}
      </Title>
      <Text size="sm" c="dimmed">
        {t("trash.deleteHelp")}
      </Text>
      <ErrorAlert error={move.error} />
      <MoveToTrashButton
        field={field}
        label={t("trash.moveToTrash")}
        onConfirm={() => move.mutateAsync()}
      />
    </Stack>
  );
}

function FieldDetails({ field }: { field: FieldDetail }) {
  const { t } = useTranslation();
  const format = useFormat();
  const [compared, setCompared] = useState<string | null>(null);
  const opener = useRef<HTMLButtonElement | null>(null);
  useEffect(() => {
    if (compared === null) {
      opener.current?.focus();
    }
  }, [compared]);

  return (
    <Page title={field.state.name}>
      <Anchor component={Link} to="/fields">
        <Group gap={4} component="span">
          <IconArrowLeft size={16} aria-hidden />
          {t("fields.back")}
        </Group>
      </Anchor>
      {field.trashedAt && <InTrash field={field} />}
      {field.openConflicts > 0 && <Conflicts field={field} />}
      <EntriesSection field={field} />
      <SimpleGrid cols={{ base: 2, sm: 3 }} maw={640}>
        <Fact
          label={t("fields.detail.area")}
          value={
            field.state.boundary
              ? format.area(field.area)
              : t("fields.noBoundary")
          }
        />
        <Fact
          label={t("fields.detail.lines")}
          value={String(field.state.guidanceLines.length)}
        />
        <Fact
          label={t("fields.detail.created")}
          value={format.dateTime(field.createdAt)}
        />
      </SimpleGrid>

      {compared === null ? (
        <Stack gap="xs">
          <FieldMap
            label={t("fields.detail.mapLabel", { name: field.state.name })}
            state={field.state}
          />
          <MapLegend
            items={[
              { color: mapColors.field, label: t("fields.legend.boundary") },
              { color: mapColors.line, label: t("fields.legend.line") },
            ]}
          />
        </Stack>
      ) : (
        <Comparison
          field={field}
          versionId={compared}
          onClose={() => setCompared(null)}
        />
      )}

      <Stack gap="xs">
        <Title order={2} size="h3">
          {t("fields.detail.historyTitle")}
        </Title>
        <Text size="sm" c="dimmed">
          {t("fields.detail.historyHelp")}
        </Text>
        <Stack
          component="ol"
          gap="sm"
          p={0}
          m={0}
          style={{ listStyle: "none" }}
        >
          {field.history.map((group) => (
            <Card
              component="li"
              key={group.versions[0]?.id}
              withBorder
              padding="sm"
            >
              <Text size="sm" c="dimmed" mb="xs">
                {group.deviceId === null
                  ? t("fields.detail.webInterface")
                  : (group.deviceName ?? t("fields.detail.unknownDevice"))}
              </Text>
              <Stack
                component="ol"
                gap="sm"
                p={0}
                m={0}
                style={{ listStyle: "none" }}
              >
                {group.versions.map((version) => (
                  <VersionItem
                    key={version.id}
                    version={version}
                    isCurrent={version.id === field.currentVersionId}
                    onCompare={(button) => {
                      opener.current = button;
                      setCompared(version.id);
                      window.scrollTo({ top: 0, behavior: "smooth" });
                    }}
                  />
                ))}
              </Stack>
            </Card>
          ))}
        </Stack>
      </Stack>
      {!field.trashedAt && <DeleteSection field={field} />}
    </Page>
  );
}

/** A field with its map and history (UI-05). */
export function FieldPage() {
  const { t } = useTranslation();
  const { id = "" } = useParams();
  const query = useQuery(fieldQuery(id));

  if (query.isPending) {
    return <Loading />;
  }
  if (query.error instanceof ApiProblem && query.error.status === 404) {
    return <Page title={t("fields.notFound")} />;
  }
  if (query.isError) {
    return <ErrorAlert error={query.error} />;
  }
  return <FieldDetails key={query.data.id} field={query.data} />;
}
