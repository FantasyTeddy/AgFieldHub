import {
  Button,
  Card,
  Group,
  Loader,
  Modal,
  Stack,
  Text,
  Title,
} from "@mantine/core";
import { notifications } from "@mantine/notifications";
import { IconAlertCircle, IconInfoCircle } from "@tabler/icons-react";
import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import {
  entriesQuery,
  entryStateQuery,
  useConfirmAll,
  useHandleEntry,
  type Entry,
  type EntryAction,
} from "../../api/entries.ts";
import type { FieldDetail } from "../../api/fields.ts";
import { ConfirmButton } from "../../components/ConfirmButton.tsx";
import { ErrorAlert } from "../../components/ErrorText.tsx";
import { FieldMap } from "../../components/FieldMap.tsx";
import { MapLegend } from "../../components/MapLegend.tsx";
import { mapColors } from "../../components/mapColors.ts";
import { useFormat } from "../../i18n/format.ts";
import { useDescribeDifference } from "./describe.ts";
import { MoveToTrashButton } from "./TrashButtons.tsx";
import { useListFormat, usePartName } from "./parts.ts";

/** The device of an entry: its name, or a placeholder if it was removed. */
function useDevice(): (entry: Entry) => string {
  const { t } = useTranslation();
  return (entry) => entry.deviceName ?? t("fields.detail.unknownDevice");
}

/** The entry's title, as on its card and in its map dialog. */
function useTitle(): (entry: Entry) => string {
  const { t } = useTranslation();
  const device = useDevice();
  return (entry) =>
    entry.linesAdded
      ? t("fields.entries.linesAddedTitle", { device: device(entry) })
      : entry.kind === "Notice"
        ? t("fields.entries.noticeTitle", { device: device(entry) })
        : t("fields.entries.attentionTitle", { device: device(entry) });
}

/** The current field with the entry's other state dashed, in a dialog, so that the page stays short. */
function EntryMap({
  field,
  entry,
  onClose,
}: {
  field: FieldDetail;
  entry: Entry;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const device = useDevice();
  const title = useTitle();
  const query = useQuery(entryStateQuery(field.id, entry));
  return (
    <Modal
      opened
      onClose={onClose}
      title={title(entry)}
      size="xl"
      centered
      // The dialog ends with its own "Close" button; a second one in the corner would have the same name (NFR-09).
      withCloseButton={false}
      // As in the confirmation dialogs.
      styles={{
        title: { fontWeight: 700, fontSize: "var(--mantine-font-size-lg)" },
      }}
    >
      <Stack>
        {query.isPending && <Loader size="sm" />}
        <ErrorAlert error={query.error} />
        {query.isSuccess && (
          <>
            <FieldMap
              label={title(entry)}
              state={field.state}
              compare={query.data}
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
                  dashed: true,
                  label:
                    entry.kind === "Notice"
                      ? t("fields.entries.legendReplaced", {
                          number: entry.otherVersionNumber,
                        })
                      : t("fields.entries.legendUpload", {
                          device: device(entry),
                        }),
                },
              ]}
            />
          </>
        )}
        <Group justify="flex-end">
          <Button variant="default" onClick={onClose}>
            {t("fields.entries.closeMap")}
          </Button>
        </Group>
      </Stack>
    </Modal>
  );
}

/** A notice or an attention entry: what happened, and what the user can do (CON-06, UI-08). */
function EntryCard({
  field,
  entry,
  currentVersionId,
}: {
  field: FieldDetail;
  entry: Entry;
  currentVersionId: string;
}) {
  const { t } = useTranslation();
  const format = useFormat();
  const device = useDevice();
  const title = useTitle();
  const partName = usePartName();
  const describe = useDescribeDifference();
  const list = useListFormat();
  const handle = useHandleEntry(field.id);
  const titleId = `entry-${entry.receiptId}-${entry.kind}`;
  const [map, setMap] = useState(false);

  const open = entry.parts.filter(
    (part) => !part.outdated && part.part !== "Field",
  );
  const outdated = entry.parts.filter((part) => part.outdated);
  const restoredFromTrash = entry.parts.some((part) => part.part === "Field");
  // What the upload did to each part, for example "Guidance line “AB 1” removed".
  const parts = list(
    open.map((part) =>
      // Added lines are described by the text itself; "changed" would contradict it.
      part.change && !entry.linesAdded
        ? describe({ ...part, change: part.change })
        : partName(part),
    ),
  );
  const actionable = entry.canRestoreVariant || entry.canApply;
  const notice = entry.kind === "Notice";

  const act = (action: EntryAction) =>
    handle.mutateAsync({ entry, action, currentVersionId }).then((result) => {
      if (action === "MovedToTrash") {
        // The move-to-trash button shows its own message.
        return;
      }
      const number = result.number;
      notifications.show({
        color: "green",
        message:
          action === "Confirmed"
            ? t("fields.entries.confirmed")
            : action === "Dismissed"
              ? t("fields.entries.dismissed")
              : number === null || number === undefined
                ? t("fields.entries.unchanged")
                : action === "VariantRestored"
                  ? t("fields.entries.restored", { number })
                  : t("fields.entries.applied", { number }),
      });
    });
  // Confirming and dismissing change nothing, so they need no confirmation dialog; a failure is shown below.
  const simple = (action: EntryAction, label: string) => (
    <Button
      variant="default"
      size="xs"
      aria-describedby={titleId}
      loading={handle.isPending && handle.variables.action === action}
      onClick={() => {
        act(action).catch(() => undefined);
      }}
    >
      {label}
    </Button>
  );

  return (
    <Card component="li" withBorder padding="sm">
      <Stack gap="xs">
        <Group gap="xs" wrap="nowrap" align="flex-start">
          {notice ? (
            <IconInfoCircle
              aria-hidden
              color="var(--mantine-color-blue-filled)"
            />
          ) : (
            <IconAlertCircle
              aria-hidden
              color="var(--mantine-color-orange-filled)"
            />
          )}
          <div>
            <Text fw={600} id={titleId}>
              {title(entry)}
            </Text>
            <Text size="sm" c="dimmed">
              {format.dateTime(entry.receivedAt)}
            </Text>
          </div>
        </Group>
        {restoredFromTrash && (
          <Text size="sm">
            {t("fields.entries.trashText", { device: device(entry) })}
          </Text>
        )}
        {open.length > 0 && (
          <>
            <Text size="sm">
              {entry.linesAdded
                ? t("fields.entries.linesAddedText", { device: device(entry) })
                : notice
                  ? t("fields.entries.noticeText", {
                      device: device(entry),
                      number: entry.versionNumber,
                      other: entry.otherVersionNumber,
                    })
                  : t("fields.entries.attentionText", {
                      device: device(entry),
                    })}
            </Text>
            <Text size="sm" fw={600}>
              {t("fields.entries.concerns", { parts })}
            </Text>
          </>
        )}
        {outdated.length > 0 && actionable && (
          <Text size="sm" c="dimmed">
            {t("fields.entries.outdated", {
              parts: list(outdated.map(partName)),
            })}
          </Text>
        )}
        <ErrorAlert error={handle.error} />
        <Group gap="xs">
          {notice
            ? simple("Confirmed", t("fields.entries.confirm"))
            : simple("Dismissed", t("fields.entries.dismiss"))}
          {entry.canMoveToTrash && !field.trashedAt && (
            <MoveToTrashButton
              field={field}
              label={t("fields.entries.moveToTrashAgain")}
              onConfirm={() => act("MovedToTrash")}
            />
          )}
          {actionable && !field.trashedAt && (
            <ConfirmButton
              size="xs"
              describedBy={titleId}
              label={
                notice ? t("fields.entries.restore") : t("fields.entries.apply")
              }
              title={
                notice
                  ? t("fields.entries.restoreTitle")
                  : t("fields.entries.applyTitle")
              }
              // The parts follow a colon, so they need no article.
              summary={
                notice
                  ? t("fields.entries.restoreSummary", {
                      parts,
                      other: entry.otherVersionNumber,
                    })
                  : t("fields.entries.applySummary", {
                      parts,
                      device: device(entry),
                    })
              }
              highlight={{
                title: t("fields.detail.restoreAction"),
                text: t("fields.detail.restoreActionText"),
              }}
              onConfirm={() => act(notice ? "VariantRestored" : "Applied")}
            />
          )}
          {actionable && (
            <Button
              variant="subtle"
              size="xs"
              aria-describedby={titleId}
              onClick={() => setMap(true)}
            >
              {t("fields.entries.showMap")}
            </Button>
          )}
        </Group>
      </Stack>
      {map && (
        <EntryMap field={field} entry={entry} onClose={() => setMap(false)} />
      )}
    </Card>
  );
}

/** The open notices and attention entries of a field, newest first (CON-06). Nothing is shown if there are none. */
export function EntriesSection({ field }: { field: FieldDetail }) {
  const { t } = useTranslation();
  const query = useQuery(entriesQuery(field.id));
  const confirmAll = useConfirmAll(field.id);
  if (query.isPending) {
    return null;
  }
  if (query.isError) {
    return <ErrorAlert error={query.error} />;
  }
  const { entries, currentVersionId } = query.data;
  if (entries.length === 0) {
    return null;
  }
  return (
    <Stack gap="xs" component="section" aria-labelledby="entries-title">
      <Group justify="space-between" wrap="wrap">
        <Title order={2} id="entries-title">
          {t("fields.entries.title")}
        </Title>
        {entries.length > 1 && (
          <ConfirmButton
            size="xs"
            label={t("fields.entries.confirmAll")}
            title={t("fields.entries.confirmAllTitle", {
              count: entries.length,
            })}
            summary={t("fields.entries.confirmAllSummary")}
            onConfirm={() =>
              confirmAll.mutateAsync(entries).then((result) =>
                notifications.show({
                  color: "green",
                  message: t("fields.entries.confirmedAll", {
                    count: result.handled,
                  }),
                }),
              )
            }
          />
        )}
      </Group>
      <Text size="sm" c="dimmed">
        {t("fields.entries.intro")}
      </Text>
      <ErrorAlert error={confirmAll.error} />
      <Stack component="ul" gap="xs" p={0} m={0} style={{ listStyle: "none" }}>
        {entries.map((entry) => (
          <EntryCard
            key={`${entry.receiptId}:${entry.kind}`}
            field={field}
            entry={entry}
            currentVersionId={currentVersionId}
          />
        ))}
      </Stack>
    </Stack>
  );
}
