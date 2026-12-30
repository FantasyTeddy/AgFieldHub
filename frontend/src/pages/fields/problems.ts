import { useQuery } from "@tanstack/react-query";
import { useMemo } from "react";
import { useTranslation } from "react-i18next";
import {
  fieldConflictsQuery,
  partKey,
  type FieldConflict,
} from "../../api/conflicts.ts";
import {
  entriesQuery,
  entryKey,
  entryStateQuery,
  type Entry,
} from "../../api/entries.ts";
import {
  fieldsQuery,
  type FieldDetail,
  type FieldState,
  type FieldListItem,
} from "../../api/fields.ts";
import type { LegendItem } from "../../components/MapLegend.tsx";
import { conflictResult, onlyParts } from "./comparison.ts";
import { useSource } from "./parts.ts";
import { useFarmId } from "../../api/farms.ts";

/** Something about a field that needs the user. */
export type Problem =
  | { kind: "conflict"; conflict: FieldConflict }
  | { kind: "entry"; entry: Entry }
  | { kind: "duplicate"; other: FieldListItem };

export function problemKey(problem: Problem): string {
  switch (problem.kind) {
    case "conflict":
      return problem.conflict.id;
    case "entry":
      return entryKey(problem.entry);
    default:
      return problem.other.id;
  }
}

/** What needs the user about a field, the most urgent first: conflicts, uploads to check, possible duplicates. */
export function useProblems(field: FieldDetail) {
  const farmId = useFarmId();
  const conflicts = useQuery({
    ...fieldConflictsQuery(farmId, field.id),
    enabled: field.openConflicts > 0,
  });
  const entries = useQuery(entriesQuery(farmId, field.id));
  // The fields that may be the same are in the field list only.
  const fields = useQuery(fieldsQuery(farmId)).data;
  const problems = useMemo((): Problem[] => {
    const ids =
      fields?.find((other) => other.id === field.id)?.possibleDuplicates ?? [];
    return [
      ...(field.openConflicts > 0 ? (conflicts.data ?? []) : []).map(
        (conflict) => ({ kind: "conflict" as const, conflict }),
      ),
      ...(entries.data?.entries ?? []).map((entry) => ({
        kind: "entry" as const,
        entry,
      })),
      ...(fields ?? [])
        .filter((other) => ids.includes(other.id))
        .map((other) => ({ kind: "duplicate" as const, other })),
    ];
  }, [field.id, field.openConflicts, conflicts.data, entries.data, fields]);
  // Duplicates are the last, so they can still follow.
  const complete =
    !(field.openConflicts > 0 && conflicts.isPending) && !entries.isPending;
  return { problems, complete, conflicts, entries };
}

/** Who made the change an upload replaced, if it was one source other than the device of the upload. */
export function useReplacedSource(): (
  field: FieldDetail,
  entry: Entry,
) => { name: string; web: boolean } | null {
  const source = useSource();
  return (field, entry) => {
    const last = entry.otherVersionNumber;
    if (entry.kind !== "Notice" || last === null) {
      return null;
    }
    // The history has the newest version first.
    const before = field.history
      .flatMap((group) => group.versions)
      .filter((version) => version.number <= last);
    const changedBy = entry.parts
      .filter((part) => !part.outdated)
      .map((part) =>
        before.find((version) =>
          version.changes.some((change) => partKey(change) === partKey(part)),
        ),
      );
    const [first] = changedBy;
    return first !== undefined &&
      first.deviceId !== entry.deviceId &&
      changedBy.every((version) => version?.deviceId === first.deviceId)
      ? {
          name: source(first),
          web: first.deviceId === null || first.deviceId === undefined,
        }
      : null;
  };
}

/** The map has something to draw of this state. */
const isDrawn = (state: FieldState) =>
  Boolean(state.boundary) || state.guidanceLines.length > 0;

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

/** What the map shows for a problem: what is in use, and dashed what is not, with the words for both. */
export function useProblemOnMap(
  field: FieldDetail,
  problem: Problem | null,
): {
  state: FieldState;
  others: FieldState[];
  legend: LegendItem[];
  /** Why the values that are not in use cannot be shown. */
  error: unknown;
} {
  const { t } = useTranslation();
  const source = useSource();
  const replaced = useReplacedSource();
  const entry = problem?.kind === "entry" ? problem.entry : null;
  const actionable =
    entry !== null && (entry.canRestoreVariant || entry.canApply);
  const { data: entryState, error } = useQuery({
    // The query of an entry needs one; without it, it does not run.
    ...entryStateQuery(useFarmId(), field.id, entry ?? noEntry),
    enabled: actionable,
  });

  // The map is drawn again when these change.
  const drawn = useMemo((): { state: FieldState; others: FieldState[] } => {
    switch (problem?.kind) {
      case "conflict": {
        const { result, leftOut } = conflictResult(
          problem.conflict,
          field.state,
          {},
        );
        return { state: result, others: leftOut };
      }
      case "entry":
        return {
          state: field.state,
          others:
            actionable && entryState
              ? [
                  // Parts that changed again since are neither restored nor used.
                  onlyParts(
                    entryState,
                    problem.entry.parts.filter((part) => !part.outdated),
                  ),
                ]
              : [],
        };
      case "duplicate":
        return {
          state: field.state,
          others: [
            {
              name: problem.other.name,
              origin: field.state.origin,
              boundary: problem.other.boundary,
              guidanceLines: [],
            },
          ],
        };
      default:
        return { state: field.state, others: [] };
    }
  }, [problem, field.state, actionable, entryState]);

  const shown = drawn.others.some(isDrawn);
  const dashed = (label: string): LegendItem[] =>
    shown ? [{ look: "other", label }] : [];
  const legend = (): LegendItem[] => {
    switch (problem?.kind) {
      case "conflict": {
        const { upload, other, parts } = problem.conflict;
        const all = (choice: string) =>
          parts.every((part) => part.inUse === choice);
        const used = all("Upload") ? upload : all("Other") ? other : null;
        const left = [upload, other].filter((variant) => variant !== used);
        return [
          {
            look: "conflict",
            label: used
              ? t("fields.problems.inUseBy", { source: source(used) })
              : t("fields.problems.inUse"),
          },
          ...dashed(left.map(source).join(", ")),
        ];
      }
      case "entry": {
        if (!actionable) {
          return [];
        }
        const device = source(problem.entry);
        return problem.entry.kind === "Notice"
          ? [
              {
                look: "field",
                label: t("fields.problems.inUseBy", { source: device }),
              },
              ...dashed(
                replaced(field, problem.entry)?.name ??
                  t("fields.entries.legendReplaced", {
                    number: problem.entry.otherVersionNumber,
                  }),
              ),
            ]
          : [
              { look: "field", label: t("fields.problems.inUse") },
              ...dashed(t("fields.entries.legendUpload", { device })),
            ];
      }
      case "duplicate":
        return [
          { look: "field", label: field.state.name },
          // Fields with the same name need different words.
          ...dashed(
            problem.other.name === field.state.name
              ? t("fields.duplicate.otherField")
              : problem.other.name,
          ),
        ];
      default:
        return [];
    }
  };
  return { ...drawn, legend: legend(), error: actionable ? error : null };
}
