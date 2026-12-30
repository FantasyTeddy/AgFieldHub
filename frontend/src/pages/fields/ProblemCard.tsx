import {
  ActionIcon,
  Anchor,
  Button,
  Text,
  VisuallyHidden,
} from "@mantine/core";
import { notifications } from "@mantine/notifications";
import {
  IconAlertCircle,
  IconAlertTriangle,
  IconChevronLeft,
  IconChevronRight,
  IconCopy,
  IconInfoCircle,
} from "@tabler/icons-react";
import { useEffect, useRef, useState, type ReactNode, type Ref } from "react";
import { Trans, useTranslation } from "react-i18next";
import { Link } from "react-router";
import type { FieldConflict } from "../../api/conflicts.ts";
import { useDismissDuplicate } from "../../api/duplicates.ts";
import {
  useConfirmAll,
  useHandleEntry,
  type Entry,
  type EntryAction,
} from "../../api/entries.ts";
import type { FieldDetail, FieldListItem } from "../../api/fields.ts";
import { ConfirmButton } from "../../components/ConfirmButton.tsx";
import { ErrorAlert } from "../../components/ErrorText.tsx";
import type { LegendItem } from "../../components/MapLegend.tsx";
import { useFormat } from "../../i18n/format.ts";
import { StageCard } from "../../layout/StageCard.tsx";
import { focusHeading, isFocusLost } from "../../layout/focus.ts";
import { useDescribeDifference } from "./describe.ts";
import { useListFormat, usePartName, useSource } from "./parts.ts";
import { problemKey, useReplacedSource, type Problem } from "./problems.ts";
import classes from "./ProblemCard.module.css";
import { MoveToTrashButton } from "./TrashButtons.tsx";
import { useFarmPath } from "../../api/farms.ts";

interface CardProps {
  legend: LegendItem[];
  footer: ReactNode;
  card: Ref<HTMLElement>;
}

/** What is in conflict. */
function useConflictTitle(): (conflict: FieldConflict) => string {
  const { t } = useTranslation();
  const partName = usePartName();
  const listOf = useListFormat();
  return ({ parts }) => {
    const [first, ...more] = parts;
    return first === undefined || more.length > 0
      ? t("fields.conflicts.parts", {
          parts: listOf(parts.map(partName), true),
        })
      : first.part === "Boundary" ||
          first.part === "Name" ||
          first.part === "Origin"
        ? t(`fields.conflicts.onePart.${first.part}`)
        : t("fields.conflicts.onePart.other", { part: partName(first) });
  };
}

/** An open conflict: what is in conflict, and the way to its resolution (UI-05). */
function ConflictCard({
  field,
  conflict,
  legend,
  footer,
  card,
}: CardProps & {
  field: FieldDetail;
  conflict: FieldConflict;
}) {
  const { t } = useTranslation();
  const inFarm = useFarmPath();
  const title = useConflictTitle();
  return (
    <StageCard
      ref={card}
      tone="conflict"
      icon={IconAlertTriangle}
      title={title(conflict)}
      legend={legend}
      actions={
        <Button
          component={Link}
          to={inFarm(`/fields/${field.id}/conflicts/${conflict.id}`)}
        >
          {t("fields.conflicts.open")}
        </Button>
      }
      footer={footer}
    />
  );
}

/** The entry's title: who did what. */
function useEntryTitle(): (field: FieldDetail, entry: Entry) => string {
  const { t } = useTranslation();
  const source = useSource();
  const replacedSource = useReplacedSource();
  return (field, entry) => {
    const device = source(entry);
    if (entry.linesAdded) {
      return t("fields.entries.linesAddedTitle", { device });
    }
    if (entry.kind === "Attention") {
      return t("fields.entries.attentionTitle", { device });
    }
    if (entry.parts.some((part) => part.part === "Field")) {
      return t("fields.entries.trashTitle", { device });
    }
    const replaced = replacedSource(field, entry);
    return replaced === null
      ? t("fields.entries.noticeTitle", { device })
      : replaced.web
        ? t("fields.entries.noticeTitleWeb", { device })
        : t("fields.entries.noticeTitleOf", { device, other: replaced.name });
  };
}

/** A notice or an attention entry: what happened, and what the user can do (CON-06, UI-08). */
function EntryCard({
  field,
  entry,
  currentVersionId,
  mapError,
  legend,
  footer,
  card,
}: CardProps & {
  field: FieldDetail;
  entry: Entry;
  currentVersionId: string;
  mapError: unknown;
}) {
  const { t } = useTranslation();
  const format = useFormat();
  const device = useSource()(entry);
  const title = useEntryTitle();
  const partName = usePartName();
  const describe = useDescribeDifference();
  const listOf = useListFormat();
  const handle = useHandleEntry(field.id);
  const titleId = `entry-${entry.receiptId}-${entry.kind}`;

  const open = entry.parts.filter(
    (part) => !part.outdated && part.part !== "Field",
  );
  const outdated = entry.parts.filter((part) => part.outdated);
  // What the upload did to each part, for example "Guidance line “AB 1” removed".
  const parts = listOf(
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
  // Confirming and dismissing change nothing, so they need no confirmation dialog; a failure is shown in the card.
  const simple = (action: EntryAction, label: string) => (
    <Button
      variant="default"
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
    <StageCard
      ref={card}
      tone="check"
      icon={notice ? IconInfoCircle : IconAlertCircle}
      title={title(field, entry)}
      titleId={titleId}
      legend={legend}
      actions={
        <>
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
                  : t("fields.entries.applySummary", { parts, device })
              }
              highlight={{
                title: t("fields.detail.restoreAction"),
                text: t("fields.detail.restoreActionText"),
              }}
              onConfirm={() => act(notice ? "VariantRestored" : "Applied")}
            />
          )}
        </>
      }
      footer={footer}
    >
      {open.length > 0 && (
        <>
          {entry.linesAdded && (
            <p>{t("fields.entries.linesAddedText", { device })}</p>
          )}
          {!notice && <p>{t("fields.entries.attentionText")}</p>}
          <p>
            {t("fields.entries.concerns", {
              time: format.moment(entry.receivedAt),
              parts,
            })}
          </p>
        </>
      )}
      {outdated.length > 0 && actionable && (
        <Text size="sm" c="dimmed">
          {t("fields.entries.outdated", {
            parts: listOf(outdated.map(partName)),
          })}
        </Text>
      )}
      <ErrorAlert error={handle.error ?? mapError} />
    </StageCard>
  );
}

/** A field that may be the same as this one, with the way to say it is not (VER-07). */
function DuplicateCard({
  field,
  other,
  legend,
  footer,
  card,
}: CardProps & {
  field: FieldDetail;
  other: FieldListItem;
}) {
  const { t } = useTranslation();
  const inFarm = useFarmPath();
  const dismiss = useDismissDuplicate();
  return (
    <StageCard
      ref={card}
      tone="check"
      icon={IconCopy}
      title={
        <Trans
          i18nKey="fields.duplicate.title"
          values={{ other: other.name }}
          components={{
            field: (
              <Anchor
                component={Link}
                to={inFarm(`/fields/${other.id}`)}
                inherit
              />
            ),
          }}
        />
      }
      legend={legend}
      actions={
        <Button
          variant="default"
          loading={dismiss.isPending}
          onClick={() => dismiss.mutate({ id: field.id, otherId: other.id })}
        >
          {t("fields.notTheSame")}
        </Button>
      }
      footer={footer}
    >
      <p>{t("fields.duplicate.help")}</p>
      <ErrorAlert error={dismiss.error} />
    </StageCard>
  );
}

/** Marks all uploads to check as checked (CON-06). */
function ConfirmAllButton({
  field,
  entries,
}: {
  field: FieldDetail;
  entries: Entry[];
}) {
  const { t } = useTranslation();
  const confirmAll = useConfirmAll(field.id);
  return (
    <>
      <ConfirmButton
        size="xs"
        label={t("fields.entries.confirmAll")}
        title={t("fields.entries.confirmAllTitle", { count: entries.length })}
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
      <ErrorAlert error={confirmAll.error} />
    </>
  );
}

/** The title of a problem's card as plain text. */
function useProblemTitle(): (field: FieldDetail, problem: Problem) => string {
  const { t } = useTranslation();
  const conflictTitle = useConflictTitle();
  const entryTitle = useEntryTitle();
  return (field, problem) => {
    switch (problem.kind) {
      case "conflict":
        return conflictTitle(problem.conflict);
      case "entry":
        return entryTitle(field, problem.entry);
      default:
        return t("fields.duplicate.title", {
          other: problem.other.name,
        }).replaceAll(/<\/?field>/g, "");
    }
  };
}

/**
 * Keeps the focus when another card replaces the one that had it: on the same arrow after a step, on the title of the next
 * card after an action, and on the heading of the page after the last one (NFR-09).
 */
function useCardFocus(key: string | null) {
  const card = useRef<HTMLElement>(null);
  const before = useRef(key);
  const stepped = useRef<number | null>(null);
  useEffect(() => {
    const isFirst = before.current === null;
    if (before.current === key) {
      return;
    }
    before.current = key;
    const by = stepped.current;
    stepped.current = null;
    if (isFirst || !isFocusLost()) {
      return;
    }
    if (key === null) {
      focusHeading();
      return;
    }
    card.current
      ?.querySelector<HTMLElement>(by === null ? "h2" : `[data-step="${by}"]`)
      ?.focus({ preventScroll: true });
  }, [key]);
  return {
    card,
    onStep: (by: number) => {
      stepped.current = by;
    },
  };
}

/** One of the problems of a field, with the way to the others. */
export function ProblemCard({
  field,
  problems,
  index,
  onIndex,
  currentVersionId,
  legend,
  mapError,
}: {
  field: FieldDetail;
  problems: Problem[];
  index: number;
  onIndex: (index: number) => void;
  /** The version the entries were loaded with. */
  currentVersionId: string;
  legend: LegendItem[];
  /** Why the map cannot show what is not in use. */
  mapError: unknown;
}) {
  const { t } = useTranslation();
  const title = useProblemTitle();
  const problem = problems[index];
  const { card, onStep } = useCardFocus(problem ? problemKey(problem) : null);
  // Only a step is announced; it stays outside the cards, as a region that is new says nothing.
  const [announced, setAnnounced] = useState(false);
  if (problem === undefined) {
    return null;
  }
  const count = problems.length;
  const entries = problems.flatMap((other) =>
    other.kind === "entry" ? [other.entry] : [],
  );
  const position = t("fields.problems.position", { number: index + 1, count });
  const step = (by: number, label: string, icon: ReactNode) => (
    <ActionIcon
      variant="transparent"
      className={classes.step}
      aria-label={label}
      data-step={by}
      onClick={() => {
        onStep(by);
        setAnnounced(true);
        onIndex((index + by + count) % count);
      }}
    >
      {icon}
    </ActionIcon>
  );
  const footer = count > 1 && (
    <>
      <div className={classes.steps}>
        {step(
          -1,
          t("fields.problems.previous"),
          <IconChevronLeft size={18} aria-hidden />,
        )}
        <span>{position}</span>
        {step(
          1,
          t("fields.problems.next"),
          <IconChevronRight size={18} aria-hidden />,
        )}
      </div>
      {problem.kind === "entry" && entries.length > 1 && (
        <ConfirmAllButton field={field} entries={entries} />
      )}
    </>
  );
  const shared = { field, legend, footer, card };
  return (
    <>
      <VisuallyHidden aria-live="polite">
        {announced && `${position}: ${title(field, problem)}`}
      </VisuallyHidden>
      {problem.kind === "conflict" ? (
        <ConflictCard {...shared} conflict={problem.conflict} />
      ) : problem.kind === "entry" ? (
        <EntryCard
          // The message of a failure belongs to one upload.
          key={problemKey(problem)}
          {...shared}
          entry={problem.entry}
          currentVersionId={currentVersionId}
          mapError={mapError}
        />
      ) : (
        <DuplicateCard
          key={problem.other.id}
          {...shared}
          other={problem.other}
        />
      )}
    </>
  );
}
