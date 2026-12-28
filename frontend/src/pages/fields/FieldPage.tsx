import { Button, Group, Loader, Stack, Text, Title } from "@mantine/core";
import { notifications } from "@mantine/notifications";
import { IconTrash } from "@tabler/icons-react";
import { useQuery } from "@tanstack/react-query";
import { useEffect, useMemo, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { useNavigate, useParams } from "react-router";
import { ApiProblem } from "../../api/client.ts";
import {
  useDeletePermanently,
  useMoveToTrash,
  useRestoreFromTrash,
} from "../../api/trash.ts";
import { fieldConflictsQuery } from "../../api/conflicts.ts";
import {
  entriesQuery,
  entryKey,
  entryStateQuery,
  type Entry,
} from "../../api/entries.ts";
import {
  fieldQuery,
  fieldsQuery,
  useRestoreVersion,
  versionQuery,
  type FieldDetail,
  type FieldState,
  type VersionDetail,
  type VersionInfo,
} from "../../api/fields.ts";
import { Callout } from "../../components/Callout.tsx";
import { ConfirmButton } from "../../components/ConfirmButton.tsx";
import { isRefused } from "../../api/reachability.ts";
import { ErrorAlert, LoadError } from "../../components/ErrorText.tsx";
import { Loading } from "../../components/Loading.tsx";
import type { LegendItem } from "../../components/MapLegend.tsx";
import { Page } from "../../components/Page.tsx";
import list from "../../components/PanelList.module.css";
import { StatusBadge } from "../../components/StatusBadge.tsx";
import { useFormat } from "../../i18n/format.ts";
import { StageMap } from "../../layout/Stage.tsx";
import { onlyParts } from "./comparison.ts";
import { ConflictNotice } from "./ConflictPage.tsx";
import { useDescribeDifference, useDescribeVersion } from "./describe.ts";
import { DuplicateNotice } from "./DuplicateNotice.tsx";
import { EntriesSection } from "./EntriesSection.tsx";
import { inOneSentence, useDeletion, useSource } from "./parts.ts";
import { MoveToTrashButton, RemoveButton } from "./TrashButtons.tsx";
import classes from "./FieldPage.module.css";

function Fact({ label, value }: { label: string; value: string }) {
  return (
    <div>
      <dt>{label}</dt>
      <dd>{value}</dd>
    </div>
  );
}

/** What a version changed, in words, for example "Boundary changed, guidance line “AB 2” added". */
function useVersionText(): (version: VersionInfo) => string {
  const { t, i18n } = useTranslation();
  const deletion = useDeletion();
  const format = useFormat();
  const describe = useDescribeDifference();
  return (version) =>
    version.number === 1
      ? t("fields.detail.firstVersion")
      : inOneSentence(
          [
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
          ],
          i18n.language,
        ).join(", ");
}

/**
 * How an earlier version differs from the current one, in words, and restoring it (UI-05, VER-06). The map shows it at the
 * same time.
 */
function Comparison({
  field,
  version,
  onClose,
}: {
  field: FieldDetail;
  version: VersionDetail;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const describe = useDescribeVersion(field, version);
  const restore = useRestoreVersion(field.id);
  // Keyboard and screen reader users are taken to the comparison when it opens (NFR-09).
  const heading = useRef<HTMLHeadingElement>(null);
  const element = useRef<HTMLDivElement>(null);
  useEffect(() => {
    heading.current?.focus({ preventScroll: true });
    // With its buttons, not only the heading.
    element.current?.scrollIntoView({ block: "nearest" });
  }, []);
  return (
    <Stack gap="xs" mt="xs" ref={element} className={classes.comparison}>
      <Title order={3} ref={heading} tabIndex={-1} className={classes.compared}>
        {t("fields.detail.comparing", { number: version.number })}
      </Title>
      {version.differencesToCurrent.length === 0 ? (
        <Text>{t("fields.detail.noDifferences")}</Text>
      ) : (
        <ul className={classes.differences}>
          {version.differencesToCurrent.map((difference) => (
            <li key={`${difference.part}:${difference.lineName}`}>
              {describe(difference)}
            </li>
          ))}
        </ul>
      )}
      <ErrorAlert error={restore.error} />
      <Group gap="xs">
        {version.differencesToCurrent.length > 0 && !field.trashedAt && (
          <ConfirmButton
            label={t("fields.detail.restore", { number: version.number })}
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
  );
}

/** A version in the history. An earlier one can be opened, which compares it with the current one on the map. */
function VersionItem({
  field,
  version,
  open,
  onOpen,
  onClose,
}: {
  field: FieldDetail;
  version: VersionInfo;
  open: boolean;
  onOpen: () => void;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const format = useFormat();
  const source = useSource();
  const text = useVersionText()(version);
  const isCurrent = version.id === field.currentVersionId;
  const button = useRef<HTMLButtonElement>(null);
  const content = (
    <>
      <span className={classes.change}>{text}</span>{" "}
      <span className={classes.when}>
        {[
          t("fields.detail.version", { number: version.number }),
          format.moment(version.createdAt),
          source(version),
          ...(isCurrent ? [t("fields.conflicts.inUse")] : []),
        ].join(", ")}
      </span>
    </>
  );
  return (
    <li
      className={classes.version}
      data-current={isCurrent || undefined}
      data-open={open || undefined}
    >
      {isCurrent ? (
        content
      ) : (
        <button
          type="button"
          ref={button}
          className={classes.open}
          aria-expanded={open}
          onClick={open ? onClose : onOpen}
        >
          {content}
        </button>
      )}
      {open && (
        <OpenVersion
          field={field}
          versionId={version.id}
          onClose={() => {
            onClose();
            button.current?.focus();
          }}
        />
      )}
    </li>
  );
}

function OpenVersion({
  field,
  versionId,
  onClose,
}: {
  field: FieldDetail;
  versionId: string;
  onClose: () => void;
}) {
  const query = useQuery(versionQuery(field.id, versionId));
  if (query.isPending) {
    return <Loader size="sm" />;
  }
  if (query.isLoadingError || isRefused(query.error)) {
    return <LoadError error={query.error} />;
  }
  return <Comparison field={field} version={query.data} onClose={onClose} />;
}

/** The open conflicts of the field, oldest first. */
function Conflicts({ field }: { field: FieldDetail }) {
  const query = useQuery(fieldConflictsQuery(field.id));
  if (query.isPending) {
    return <Loader size="sm" />;
  }
  if (query.isLoadingError || isRefused(query.error)) {
    return <LoadError error={query.error} />;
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
    <Callout
      tone="trash"
      icon={IconTrash}
      title={deletion(
        {
          deviceId: field.trashedByDeviceId,
          deviceName: field.trashedByDeviceName,
        },
        { device: "trash.inTrash", web: "trash.inTrashWeb" },
        { time: format.dateTime(field.trashedAt ?? "") },
      )}
      actions={
        <>
          <Button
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
        </>
      }
    >
      <Text size="sm">{t("trash.inTrashText")}</Text>
      <ErrorAlert error={restore.error ?? remove.error} />
    </Callout>
  );
}

/** Moving the field to the trash. */
function DeleteSection({ field }: { field: FieldDetail }) {
  const { t } = useTranslation();
  const move = useMoveToTrash(field.id);
  return (
    <div>
      <ErrorAlert error={move.error} />
      <MoveToTrashButton
        field={field}
        label={t("trash.moveToTrash")}
        onConfirm={() => move.mutateAsync()}
      />
    </div>
  );
}

/** What the page compares the field with, on the map: an earlier version, or what an entry replaced or did not apply. */
type Compared =
  { kind: "version"; id: string } | { kind: "entry"; entry: Entry };

/** The map of the field: alone, beside possible duplicates, or compared with another state (UI-05). */
function FieldOnMap({
  field,
  compared,
  duplicates,
}: {
  field: FieldDetail;
  compared: Compared | null;
  duplicates: FieldState[];
}) {
  const { t } = useTranslation();
  const version = useQuery({
    ...versionQuery(field.id, compared?.kind === "version" ? compared.id : ""),
    enabled: compared?.kind === "version",
  }).data;
  const entry = compared?.kind === "entry" ? compared.entry : null;
  const entryState = useQuery({
    // The query of an entry needs one; without it, it does not run.
    ...entryStateQuery(field.id, entry ?? noEntry),
    enabled: entry !== null,
  }).data;
  const line: LegendItem = { look: "line", label: t("fields.legend.line") };

  const shown = useMemo(() => {
    if (compared?.kind === "version" && version) {
      return {
        state: version.state,
        others: [
          onlyParts(
            field.state,
            version.differencesToCurrent.filter(
              (difference) => difference.change !== "Removed",
            ),
          ),
        ],
      };
    }
    if (entry && entryState) {
      return {
        state: field.state,
        others: [onlyParts(entryState, entry.parts)],
      };
    }
    return { state: field.state, others: duplicates };
  }, [compared, version, entry, entryState, field.state, duplicates]);

  const legend = (): LegendItem[] => {
    if (compared?.kind === "version" && version) {
      return [
        {
          look: "field",
          label: t("fields.detail.version", { number: version.number }),
        },
        { look: "dashed", label: t("fields.detail.onlyCurrent") },
      ];
    }
    if (entry && entryState) {
      return [
        { look: "field", label: t("fields.detail.current") },
        {
          look: "dashed",
          label:
            entry.kind === "Notice"
              ? t("fields.entries.legendReplaced", {
                  number: entry.otherVersionNumber,
                })
              : t("fields.entries.legendUpload"),
        },
      ];
    }
    return [
      field.openConflicts > 0
        ? { look: "conflict", label: t("fields.legend.conflict") }
        : { look: "field", label: t("fields.legend.field") },
      ...(field.state.guidanceLines.length > 0 ? [line] : []),
      ...duplicates.map((other): LegendItem => ({
        look: "dashed",
        label: other.name,
      })),
    ];
  };
  return (
    <StageMap
      label={t("fields.detail.mapLabel", { name: field.state.name })}
      {...shown}
      conflict={field.openConflicts > 0 && compared === null}
      comparing={compared !== null}
      legend={legend()}
    />
  );
}

const noEntry: Entry = {
  receiptId: "",
  kind: "Notice",
  receivedAt: "",
  deviceId: "",
  deviceName: null,
  parts: [],
  versionNumber: 0,
  otherVersionId: null,
  otherVersionNumber: null,
  canRestoreVariant: false,
  canApply: false,
  linesAdded: false,
  canMoveToTrash: false,
};

function FieldDetails({ field }: { field: FieldDetail }) {
  const { t } = useTranslation();
  const format = useFormat();
  const [chosen, setChosen] = useState<Compared | null>(null);
  const close = () => setChosen(null);
  // The comparison with an entry ends with the entry: once it is handled, here or elsewhere, its button is gone too.
  const entries = useQuery({
    ...entriesQuery(field.id),
    enabled: chosen?.kind === "entry",
  }).data?.entries;
  const compared = useMemo(() => {
    if (chosen?.kind !== "entry") {
      return chosen;
    }
    const entry = entries?.find(
      (item) => entryKey(item) === entryKey(chosen.entry),
    );
    return entry ? { kind: "entry" as const, entry } : null;
  }, [chosen, entries]);
  // The fields that may be the same are in the field list only.
  const fields = useQuery(fieldsQuery).data;
  const duplicates = useMemo(() => {
    const ids =
      fields?.find((other) => other.id === field.id)?.possibleDuplicates ?? [];
    return (fields ?? []).filter((other) => ids.includes(other.id));
  }, [fields, field.id]);
  const duplicateStates = useMemo(
    () =>
      duplicates.map((other): FieldState => ({
        name: other.name,
        origin: field.state.origin,
        boundary: other.boundary,
        guidanceLines: [],
      })),
    [duplicates, field.state.origin],
  );
  // The figures are those of what the map shows.
  const version = useQuery({
    ...versionQuery(field.id, compared?.kind === "version" ? compared.id : ""),
    enabled: compared?.kind === "version",
  }).data;
  const { state, area } =
    compared?.kind === "version" && version ? version : field;

  return (
    <Page
      title={field.state.name}
      back={{ to: "/fields", label: t("fields.back") }}
      badges={
        field.openConflicts > 0 && (
          <StatusBadge status="conflict">{t("fields.conflict")}</StatusBadge>
        )
      }
    >
      <FieldOnMap
        field={field}
        compared={compared}
        duplicates={duplicateStates}
      />
      {field.trashedAt && <InTrash field={field} />}
      {field.openConflicts > 0 && <Conflicts field={field} />}
      {duplicates.map((other) => (
        <DuplicateNotice key={other.id} id={field.id} other={other} />
      ))}
      <EntriesSection
        field={field}
        shown={compared?.kind === "entry" ? entryKey(compared.entry) : null}
        onShow={(entry) =>
          setChosen(entry === null ? null : { kind: "entry", entry })
        }
      />
      <dl className={classes.facts}>
        <Fact
          label={t("fields.detail.area")}
          value={state.boundary ? format.area(area) : t("fields.noBoundary")}
        />
        <Fact
          label={t("fields.detail.lines")}
          value={String(state.guidanceLines.length)}
        />
      </dl>
      <section aria-labelledby="history-title">
        <Title order={2} id="history-title" className={list.heading}>
          {t("fields.detail.historyTitle")}
        </Title>
        <Text size="sm" c="dimmed" mb="sm">
          {t("fields.detail.historyHelp")}
        </Text>
        {/* Consecutive versions of the same device form one upload; a line joins them (UI-05). */}
        <ol className={list.list}>
          {field.history.map((group) => (
            <li key={group.versions[0]?.id}>
              <ol className={list.list}>
                {group.versions.map((item) => (
                  <VersionItem
                    key={item.id}
                    field={field}
                    version={item}
                    open={
                      compared?.kind === "version" && compared.id === item.id
                    }
                    onOpen={() => setChosen({ kind: "version", id: item.id })}
                    onClose={close}
                  />
                ))}
              </ol>
            </li>
          ))}
        </ol>
      </section>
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
  if (query.isLoadingError || isRefused(query.error)) {
    return <LoadError error={query.error} />;
  }
  return <FieldDetails key={query.data.id} field={query.data} />;
}
