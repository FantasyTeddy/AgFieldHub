import { Alert, Button, Radio, Stack, Text } from "@mantine/core";
import { notifications } from "@mantine/notifications";
import { IconAlertTriangle } from "@tabler/icons-react";
import { useQuery } from "@tanstack/react-query";
import { useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link, useNavigate, useParams } from "react-router";
import { ApiProblem } from "../../api/client.ts";
import {
  fieldConflictsQuery,
  partKey,
  useResolveConflict,
  type ConflictChoice,
  type ConflictPart,
  type FieldConflict,
} from "../../api/conflicts.ts";
import {
  fieldQuery,
  type FieldDetail,
  type FieldState,
  type VersionInfo,
} from "../../api/fields.ts";
import { Callout } from "../../components/Callout.tsx";
import { ConfirmButton } from "../../components/ConfirmButton.tsx";
import { isRefused } from "../../api/reachability.ts";
import { ErrorAlert, LoadError } from "../../components/ErrorText.tsx";
import { FieldShape } from "../../components/FieldShape.tsx";
import { Loading } from "../../components/Loading.tsx";
import { Page } from "../../components/Page.tsx";
import list from "../../components/PanelList.module.css";
import { useFormat } from "../../i18n/format.ts";
import { StageMap } from "../../layout/Stage.tsx";
import { conflictResult } from "./comparison.ts";
import { useListFormat, usePartName, useSource } from "./parts.ts";
import classes from "./ConflictPage.module.css";

/** The version that changed the part last. The history has the newest version first. */
function lastChange(
  field: FieldDetail,
  part: ConflictPart,
): VersionInfo | undefined {
  return field.history
    .flatMap((group) => group.versions)
    .find((version) =>
      version.changes.some((change) => partKey(change) === partKey(part)),
    );
}

/** The choice for one conflicting part: one of the two variants, or the current value if it was changed again. */
function PartChoice({
  field,
  conflict,
  part,
  value,
  onChange,
}: {
  field: FieldDetail;
  conflict: FieldConflict;
  part: ConflictPart;
  value: ConflictChoice | undefined;
  onChange: (choice: ConflictChoice) => void;
}) {
  const { t } = useTranslation();
  const format = useFormat();
  const source = useSource();
  const partName = usePartName();

  /** The value in words, where there are some: the area, the name, the reference point, or that a line was removed. */
  const valueText = (state: FieldState, area: number): string | undefined => {
    switch (part.part) {
      case "Boundary":
        return state.boundary ? format.area(area) : t("fields.noBoundary");
      case "Name":
        return t("fields.conflicts.nameValue", { name: state.name });
      case "Origin":
        return `${state.origin.lat.toFixed(6)}, ${state.origin.lon.toFixed(6)}`;
      default:
        return state.guidanceLines.some(
          (line) => line.name === (part.lineName ?? ""),
        )
          ? undefined
          : t("fields.conflicts.removed");
    }
  };
  const option = (
    choice: ConflictChoice,
    label: string,
    state: FieldState,
    area: number,
    time: string | undefined,
  ) => {
    const text = valueText(state, area);
    return (
      <Radio.Card value={choice} className={classes.option} p="sm">
        <Radio.Indicator className={classes.indicator} />
        <span>
          <span className={classes.value}>
            {text ? `${label}, ${text}` : label}
          </span>{" "}
          <span className={classes.time}>
            {[
              ...(time ? [format.moment(time)] : []),
              ...(part.inUse === choice ? [t("fields.conflicts.inUse")] : []),
            ].join(", ")}
          </span>
        </span>
        {part.part === "Boundary" && (
          <FieldShape boundary={state.boundary} marker="conflict" />
        )}
      </Radio.Card>
    );
  };
  const later = part.inUse === "Current" ? lastChange(field, part) : undefined;
  return (
    <Radio.Group
      label={partName(part)}
      value={value ?? null}
      onChange={onChange}
      classNames={{ label: classes.label }}
    >
      <Stack gap="xs" mt="xs">
        {option(
          "Upload",
          source(conflict.upload),
          conflict.upload.state,
          conflict.upload.area,
          conflict.upload.createdAt,
        )}
        {option(
          "Other",
          source(conflict.other),
          conflict.other.state,
          conflict.other.area,
          conflict.other.createdAt,
        )}
        {part.inUse === "Current" &&
          option(
            "Current",
            later
              ? t("fields.conflicts.changedAgainBy", { source: source(later) })
              : t("fields.conflicts.changedAgain"),
            field.state,
            field.area,
            later?.createdAt,
          )}
      </Stack>
    </Radio.Group>
  );
}

/**
 * An open conflict (CON-04): a choice for each conflicting part (CON-05), beside the map that shows the field as it becomes
 * with these choices. Explains what a conflict is and what resolving it means (UI-08).
 */
function ConflictResolution({
  field,
  conflict,
}: {
  field: FieldDetail;
  conflict: FieldConflict;
}) {
  const { t } = useTranslation();
  const source = useSource();
  const resolve = useResolveConflict(field.id);
  const navigate = useNavigate();
  const [made, setMade] = useState<{
    versionId: string;
    choices: Record<string, ConflictChoice>;
  }>({ versionId: conflict.currentVersionId, choices: {} });
  const outdated =
    made.versionId !== conflict.currentVersionId &&
    Object.keys(made.choices).length > 0;
  const choices = useMemo(
    () => (outdated ? {} : made.choices),
    [outdated, made.choices],
  );
  const complete = conflict.parts.every(
    (part) => choices[partKey(part)] !== undefined,
  );
  // If every choice is the value in use, nothing changes, and the conflict is only closed.
  const unchanged = conflict.parts.every(
    (part) => choices[partKey(part)] === part.inUse,
  );
  const { result, leftOut } = useMemo(
    () => conflictResult(conflict, field.state, choices),
    [conflict, field.state, choices],
  );

  return (
    <>
      <StageMap
        label={t("fields.conflicts.mapLabel", { name: field.state.name })}
        state={result}
        others={leftOut}
        conflict
        comparing
        legend={
          complete
            ? [
                { look: "conflict", label: t("fields.conflicts.yourChoice") },
                { look: "dashed", label: t("fields.conflicts.leftOut") },
              ]
            : [
                { look: "conflict", label: t("fields.conflicts.shown") },
                { look: "dashed", label: t("fields.conflicts.notShown") },
              ]
        }
      />
      <Text c="dimmed">
        {t("fields.conflicts.explanation", {
          upload: source(conflict.upload),
          other: source(conflict.other),
        })}
      </Text>
      {field.trashedAt ? (
        <Text>{t("fields.conflicts.inTrash")}</Text>
      ) : (
        <>
          {conflict.parts.map((part) => (
            <PartChoice
              key={partKey(part)}
              field={field}
              conflict={conflict}
              part={part}
              value={choices[partKey(part)]}
              onChange={(choice) =>
                setMade({
                  versionId: conflict.currentVersionId,
                  choices: { ...choices, [partKey(part)]: choice },
                })
              }
            />
          ))}
          {outdated && !resolve.isError && (
            <Alert color="yellow" variant="light">
              {t("fields.conflicts.outdated")}
            </Alert>
          )}
          <ErrorAlert error={resolve.error} />
          <div className={list.actions}>
            <ConfirmButton
              label={
                complete
                  ? t("fields.conflicts.resolve")
                  : t("fields.conflicts.chooseFirst", {
                      count: conflict.parts.length,
                    })
              }
              action={t("fields.conflicts.resolve")}
              variant="filled"
              fullWidth
              disabled={!complete}
              title={t("fields.conflicts.resolveTitle")}
              summary={
                unchanged
                  ? t("fields.conflicts.resolveSummaryUnchanged")
                  : t("fields.conflicts.resolveSummary")
              }
              highlight={
                unchanged
                  ? undefined
                  : {
                      title: t("fields.detail.restoreAction"),
                      text: t("fields.conflicts.resolveActionText"),
                    }
              }
              details={t("fields.conflicts.resolveDetails")}
              onConfirm={() =>
                // A failure is shown from resolve.error. After a resolution, the field page shows the result.
                resolve
                  .mutateAsync({
                    conflict,
                    currentVersionId: conflict.currentVersionId,
                    choices,
                  })
                  .then(async (resolved) => {
                    notifications.show({
                      color: "green",
                      message:
                        resolved.number === null ||
                        resolved.number === undefined
                          ? t("fields.conflicts.closed")
                          : t("fields.conflicts.resolved", {
                              number: resolved.number,
                            }),
                    });
                    await navigate(`/fields/${field.id}`);
                  })
              }
            />
          </div>
        </>
      )}
    </>
  );
}

/** An open conflict on the field page: what is in conflict, and a link to its resolution (UI-05). */
export function ConflictNotice({
  fieldId,
  conflict,
}: {
  fieldId: string;
  conflict: FieldConflict;
}) {
  const { t } = useTranslation();
  const format = useFormat();
  const partName = usePartName();
  const parts = useListFormat()(conflict.parts.map(partName), true);
  return (
    <Callout
      tone="conflict"
      icon={IconAlertTriangle}
      title={t("fields.conflicts.title", {
        time: format.dateTime(conflict.createdAt),
      })}
      actions={
        <Button
          component={Link}
          to={`/fields/${fieldId}/conflicts/${conflict.id}`}
        >
          {t("fields.conflicts.open")}
        </Button>
      }
    >
      <Text size="sm">{t("fields.conflicts.parts", { parts })}</Text>
    </Callout>
  );
}

/** The resolution of a conflict, on its own page so that the field page stays clear (CON-05). */
export function ConflictPage() {
  const { t } = useTranslation();
  const { id = "", conflictId = "" } = useParams();
  const field = useQuery(fieldQuery(id));
  const conflicts = useQuery(fieldConflictsQuery(id));

  if (field.isPending || conflicts.isPending) {
    return <Loading />;
  }
  if (field.error instanceof ApiProblem && field.error.status === 404) {
    return <Page title={t("fields.notFound")} />;
  }
  if (
    field.isLoadingError ||
    conflicts.isLoadingError ||
    isRefused(field.error ?? conflicts.error)
  ) {
    return <LoadError error={field.error ?? conflicts.error} />;
  }
  const conflict = conflicts.data.find((c) => c.id === conflictId);
  const name = field.data.state.name;
  const back = { to: `/fields/${id}`, label: name };
  if (conflict === undefined) {
    return (
      <Page title={t("fields.conflicts.pageTitle", { name })} back={back}>
        <Text>{t("fields.conflicts.notOpen")}</Text>
      </Page>
    );
  }
  return (
    <Page title={t("fields.conflicts.pageTitle", { name })} back={back}>
      <ConflictResolution
        key={conflict.id}
        field={field.data}
        conflict={conflict}
      />
    </Page>
  );
}
