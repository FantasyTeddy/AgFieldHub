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
import {
  fieldQuery,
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
import { usePersonName } from "../../components/usePersonName.ts";
import { StatusBadge } from "../../components/StatusBadge.tsx";
import { useFormat } from "../../i18n/format.ts";
import { useFocusAfterChange } from "../../layout/focus.ts";
import { StageMap } from "../../layout/Stage.tsx";
import { useCardInPage } from "../../layout/stageContext.ts";
import { onlyParts } from "./comparison.ts";
import { useDescribeDifference, useDescribeVersion } from "./describe.ts";
import { inOneSentence, useDeletion, useSource } from "./parts.ts";
import { ProblemCard } from "./ProblemCard.tsx";
import { problemKey, useProblemOnMap, useProblems } from "./problems.ts";
import { MoveToTrashButton, RemoveButton } from "./TrashButtons.tsx";
import classes from "./FieldPage.module.css";
import { useFarmId, useFarmPath, useIsOwner } from "../../api/farms.ts";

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
  const personName = usePersonName();
  return (version) => {
    /** What a person did in the web interface, with who it was (FRM-07). */
    const by = (
      action:
        | "restoredVersion"
        | "resolution"
        | "variantRestored"
        | "attentionApplied"
        | "importedShapefile"
        | "imported",
      values: { number?: number; file?: string } = {},
    ) =>
      version.person
        ? t(`fields.detail.by.${action}`, {
            ...values,
            person: personName(version.person),
          })
        : t(`fields.detail.${action}`, values);
    const { importedFrom } = version;
    return importedFrom
      ? by(
          importedFrom.format === "shapefile"
            ? "importedShapefile"
            : "imported",
          { file: importedFrom.fileName },
        )
      : version.number === 1
        ? t("fields.detail.firstVersion")
        : inOneSentence(
            [
              ...(version.kind === "Restore" && version.restoredVersionNumber
                ? [
                    by("restoredVersion", {
                      number: version.restoredVersionNumber,
                    }),
                  ]
                : []),
              ...(version.kind === "Resolution" ? [by("resolution")] : []),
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
                ? [by("variantRestored")]
                : []),
              ...(version.kind === "AttentionApplied"
                ? [by("attentionApplied")]
                : []),
              ...(version.changes.length === 0
                ? [t("fields.detail.noChanges")]
                : version.changes.map(describe)),
            ],
            i18n.language,
          ).join(", ");
  };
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
          // The text above says which person it was.
          ...(version.person ? [] : [source(version)]),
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
  const farmId = useFarmId();
  const query = useQuery(versionQuery(farmId, field.id, versionId));
  if (query.isPending) {
    return <Loader size="sm" />;
  }
  if (query.isLoadingError || isRefused(query.error)) {
    return <LoadError error={query.error} />;
  }
  return <Comparison field={field} version={query.data} onClose={onClose} />;
}

/** A field in the trash: who deleted it, and restoring or removing it (DEL-01, DEL-02, DEL-03). */
function InTrash({ field }: { field: FieldDetail }) {
  const { t } = useTranslation();
  const format = useFormat();
  const deletion = useDeletion();
  const navigate = useNavigate();
  const inFarm = useFarmPath();
  const restore = useRestoreFromTrash(field.id);
  const remove = useDeletePermanently(field.id);
  const isOwner = useIsOwner();
  return (
    <Callout
      icon={IconTrash}
      title={deletion(
        {
          deviceId: field.trashedByDeviceId,
          deviceName: field.trashedByDeviceName,
          person: field.trashedBy,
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
          {isOwner && (
            <RemoveButton
              name={field.state.name}
              onConfirm={() =>
                remove
                  .mutateAsync(field.trashedAt ?? "")
                  .then(() => navigate(inFarm("/fields/trash")))
              }
            />
          )}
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

/** The map of the field: with what needs the user, or an earlier version compared with the current one (UI-05). */
function FieldOnMap({
  field,
  version,
  drawn,
  carded,
}: {
  field: FieldDetail;
  /** The version to compare with, once it is loaded. */
  version: VersionDetail | null;
  drawn: { state: FieldState; others: FieldState[] };
  /** A card explains the map. */
  carded: boolean;
}) {
  const { t } = useTranslation();
  const compared = useMemo(
    () =>
      version && {
        state: version.state,
        others: [
          onlyParts(
            field.state,
            version.differencesToCurrent.filter(
              (difference) => difference.change !== "Removed",
            ),
          ),
        ],
      },
    [version, field.state],
  );
  const legend: LegendItem[] = version
    ? [
        {
          look: "field",
          label: t("fields.detail.version", { number: version.number }),
        },
        { look: "dashed", label: t("fields.detail.onlyCurrent") },
      ]
    : carded
      ? []
      : [
          field.openConflicts > 0
            ? { look: "conflict", label: t("fields.legend.conflict") }
            : { look: "field", label: t("fields.legend.field") },
          ...(field.state.guidanceLines.length > 0
            ? [{ look: "line" as const, label: t("fields.legend.line") }]
            : []),
        ];
  return (
    <StageMap
      label={t("fields.detail.mapLabel", { name: field.state.name })}
      state={(compared ?? drawn).state}
      others={(compared ?? drawn).others}
      conflict={field.openConflicts > 0 && version === null}
      comparing={version !== null}
      legend={legend}
    />
  );
}

function FieldDetails({ field }: { field: FieldDetail }) {
  const { t } = useTranslation();
  const farmId = useFarmId();
  const inFarm = useFarmPath();
  const format = useFormat();
  /** The version compared with the current one. */
  const [chosen, setChosen] = useState<string | null>(null);
  const close = () => setChosen(null);
  const { problems, complete, conflicts, entries } = useProblems(field);
  // The problem shown stays while more arrive. Once it is dealt with, here or elsewhere, the first of the others follows.
  const [problemShown, setProblemShown] = useState<string | null>(null);
  const index = Math.max(
    problems.findIndex((problem) => problemKey(problem) === problemShown),
    0,
  );
  const problem = (complete && problems[index]) || null;
  const key = problem && problemKey(problem);
  if (complete && key !== problemShown) {
    setProblemShown(key);
  }
  const {
    state: inUse,
    others,
    legend,
    error,
  } = useProblemOnMap(field, problem);
  const drawn = useMemo(() => ({ state: inUse, others }), [inUse, others]);
  const inPage = useCardInPage();
  useFocusAfterChange(field.trashedAt);
  // The figures are those of what the map shows.
  const version =
    useQuery({
      ...versionQuery(farmId, field.id, chosen ?? ""),
      enabled: chosen !== null,
    }).data ?? null;
  const compared = chosen === null ? null : version;
  const { state, area } = compared ?? field;

  return (
    <Page
      title={field.state.name}
      back={{ to: inFarm("/fields"), label: t("fields.back") }}
      badges={
        field.openConflicts > 0 && (
          <StatusBadge status="conflict">{t("fields.conflict")}</StatusBadge>
        )
      }
    >
      <FieldOnMap
        field={field}
        version={compared}
        drawn={drawn}
        carded={problem !== null}
      />
      {field.trashedAt && <InTrash field={field} />}
      {[conflicts, entries]
        .filter((query) => query.isLoadingError || isRefused(query.error))
        .map((query, position) => (
          <LoadError key={position} error={query.error} />
        ))}
      {/* It explains the map, so it makes way for a comparison there, unless it is in the page. */}
      {(inPage || compared === null) && (
        <ProblemCard
          field={field}
          problems={complete ? problems : []}
          index={index}
          onIndex={(next) => {
            const other = problems[next];
            setProblemShown(other === undefined ? null : problemKey(other));
          }}
          currentVersionId={
            entries.data?.currentVersionId ?? field.currentVersionId
          }
          legend={compared === null ? legend : []}
          mapError={error}
        />
      )}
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
                    open={chosen === item.id}
                    onOpen={() => setChosen(item.id)}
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

/** The map without a field, instead of the one of the page before. */
export function EmptyMap() {
  const { t } = useTranslation();
  return <StageMap label={t("fields.notFound")} legend={[]} />;
}

/** A field with its map and history (UI-05). */
export function FieldPage() {
  const { t } = useTranslation();
  const { id = "" } = useParams();
  const query = useQuery(fieldQuery(useFarmId(), id));

  if (query.isPending) {
    return <Loading />;
  }
  if (query.error instanceof ApiProblem && query.error.status === 404) {
    return (
      <Page title={t("fields.notFound")}>
        <EmptyMap />
      </Page>
    );
  }
  if (query.isLoadingError || isRefused(query.error)) {
    return <LoadError error={query.error} />;
  }
  return <FieldDetails key={query.data.id} field={query.data} />;
}
