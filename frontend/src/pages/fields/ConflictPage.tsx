import {
  Alert,
  Anchor,
  Badge,
  Button,
  Group,
  Radio,
  Stack,
  Text,
} from "@mantine/core";
import { notifications } from "@mantine/notifications";
import { IconAlertTriangle, IconArrowLeft } from "@tabler/icons-react";
import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import type { TFunction } from "i18next";
import { useTranslation } from "react-i18next";
import { Link, useNavigate, useParams } from "react-router";
import { ApiProblem } from "../../api/client.ts";
import {
  fieldConflictsQuery,
  partKey,
  useResolveConflict,
  type ConflictChoice,
  type ConflictPart,
  type ConflictVariant,
  type FieldConflict,
} from "../../api/conflicts.ts";
import {
  fieldQuery,
  type FieldDetail,
  type FieldState,
} from "../../api/fields.ts";
import { ConfirmButton } from "../../components/ConfirmButton.tsx";
import { ErrorAlert } from "../../components/ErrorText.tsx";
import { FieldMap } from "../../components/FieldMap.tsx";
import { MapLegend } from "../../components/MapLegend.tsx";
import { Loading } from "../../components/Loading.tsx";
import { mapColors } from "../../components/mapColors.ts";
import { Page } from "../../components/Page.tsx";
import { useFormat } from "../../i18n/format.ts";

/** Who created a variant: a device, the web interface, or a device that was removed. */
function useSource(): (variant: ConflictVariant) => string {
  const { t } = useTranslation();
  return (variant) =>
    variant.deviceId === null
      ? t("fields.detail.webInterface")
      : (variant.deviceName ?? t("fields.detail.unknownDevice"));
}

/** The name of a part, for example "Guidance line “AB 1”". */
function usePartName(): (part: ConflictPart) => string {
  const { t } = useTranslation();
  return (part) =>
    part.part !== "GuidanceLine"
      ? t(`fields.parts.${part.part}`)
      : part.lineName
        ? t("fields.parts.GuidanceLine", { name: part.lineName })
        : t("fields.parts.GuidanceLineUnnamed");
}

/** The value of a part that the map does not show: the name, or the reference point. */
function valueText(
  part: ConflictPart,
  state: FieldState,
  t: TFunction,
): string | undefined {
  if (part.part === "Name") {
    return t("fields.conflicts.nameValue", { name: state.name });
  }
  if (part.part === "Origin") {
    return `${state.origin.lat.toFixed(6)}, ${state.origin.lon.toFixed(6)}`;
  }
  return undefined;
}

/** The choice for one conflicting part: one of the two variants, or the current value if it was changed again. */
function PartChoice({
  conflict,
  part,
  current,
  value,
  onChange,
}: {
  conflict: FieldConflict;
  part: ConflictPart;
  /** The current state of the field, shown on the field's map below. */
  current: FieldState;
  value: ConflictChoice | undefined;
  onChange: (choice: ConflictChoice) => void;
}) {
  const { t } = useTranslation();
  const format = useFormat();
  const source = useSource();
  const partName = usePartName();
  const option = (
    choice: ConflictChoice,
    label: string,
    description: string | undefined,
  ) => (
    <Radio
      value={choice}
      description={description}
      label={
        <Group gap="xs" component="span" wrap="wrap">
          <span>{label}</span>
          {part.inUse === choice && (
            <Badge variant="light" component="span">
              {t("fields.conflicts.inUse")}
            </Badge>
          )}
        </Group>
      }
    />
  );
  const variant = (choice: ConflictChoice, version: ConflictVariant) =>
    option(
      choice,
      t("fields.conflicts.variant", {
        number: version.number,
        source: source(version),
        time: format.dateTime(version.createdAt),
      }),
      valueText(part, version.state, t),
    );
  return (
    <Radio.Group
      label={partName(part)}
      value={value ?? null}
      onChange={onChange}
    >
      <Stack gap="xs" mt="xs">
        {variant("Upload", conflict.upload)}
        {variant("Other", conflict.other)}
        {part.inUse === "Current" &&
          option(
            "Current",
            t("fields.conflicts.current"),
            valueText(part, current, t) ?? t("fields.conflicts.currentOnMap"),
          )}
      </Stack>
    </Radio.Group>
  );
}

/**
 * An open conflict (CON-04): both variants on a map, and a choice for each conflicting part (CON-05). Explains what a
 * conflict is and what resolving it means (UI-08).
 */
function ConflictResolution({
  field,
  conflict,
}: {
  field: FieldDetail;
  conflict: FieldConflict;
}) {
  const { t } = useTranslation();
  const format = useFormat();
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
  const choices = outdated ? {} : made.choices;
  const complete = conflict.parts.every(
    (part) => choices[partKey(part)] !== undefined,
  );
  // If every choice is the value in use, nothing changes, and the conflict is only closed.
  const unchanged = conflict.parts.every(
    (part) => choices[partKey(part)] === part.inUse,
  );
  // A part changed again after the conflict: its current value is drawn as a third layer.
  const later = conflict.parts.some((part) => part.inUse === "Current");
  const upload = {
    number: conflict.upload.number,
    source: source(conflict.upload),
  };
  const other = {
    number: conflict.other.number,
    source: source(conflict.other),
  };

  return (
    <Stack>
      <Text c="dimmed">
        {t("fields.conflicts.title", {
          time: format.dateTime(conflict.createdAt),
        })}
      </Text>
      <Text>
        {t("fields.conflicts.explanation", {
          upload: upload.source,
          other: other.source,
        })}
      </Text>
      <Stack gap="xs">
        <FieldMap
          label={t("fields.conflicts.mapLabel", {
            upload: upload.number,
            other: other.number,
          })}
          state={conflict.upload.state}
          compare={conflict.other.state}
          later={later ? field.state : undefined}
        />
        <MapLegend
          items={[
            {
              color: mapColors.field,
              label: t("fields.conflicts.legendBoundary", upload),
            },
            {
              color: mapColors.line,
              label: t("fields.conflicts.legendLines", upload),
            },
            {
              color: mapColors.compare,
              label: t("fields.conflicts.legendOther", other),
              dashed: true,
            },
            ...(later
              ? [
                  {
                    color: mapColors.later,
                    label: t("fields.conflicts.legendLater"),
                    dotted: true,
                  },
                ]
              : []),
          ]}
        />
      </Stack>
      {field.trashedAt ? (
        <Text>{t("fields.conflicts.inTrash")}</Text>
      ) : (
        <>
          <Text fw={600}>{t("fields.conflicts.choose")}</Text>
          {conflict.parts.map((part) => (
            <PartChoice
              key={partKey(part)}
              conflict={conflict}
              part={part}
              current={field.state}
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
          <div>
            <ConfirmButton
              label={t("fields.conflicts.resolve")}
              variant="filled"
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
          {!complete && (
            <Text size="sm" c="dimmed">
              {t("fields.conflicts.chooseAll")}
            </Text>
          )}
        </>
      )}
    </Stack>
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
  const { t, i18n } = useTranslation();
  const format = useFormat();
  const partName = usePartName();
  const parts = new Intl.ListFormat(i18n.language, {
    type: "conjunction",
  }).format(conflict.parts.map(partName));
  return (
    <Alert
      // Shown as long as the conflict is open, so not announced as an alert.
      role="none"
      color="red"
      variant="light"
      icon={<IconAlertTriangle aria-hidden />}
      // The title is in the text colour: Mantine's red title has too little contrast on its light background (NFR-09).
      styles={{ title: { color: "var(--mantine-color-text)" } }}
      title={t("fields.conflicts.title", {
        time: format.dateTime(conflict.createdAt),
      })}
    >
      <Stack gap="xs" align="flex-start">
        <Text size="sm">{t("fields.conflicts.parts", { parts })}</Text>
        <Button
          component={Link}
          to={`/fields/${fieldId}/conflicts/${conflict.id}`}
          size="xs"
        >
          {t("fields.conflicts.open")}
        </Button>
      </Stack>
    </Alert>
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
  if (field.isError || conflicts.isError) {
    return <ErrorAlert error={field.error ?? conflicts.error} />;
  }
  const conflict = conflicts.data.find((c) => c.id === conflictId);
  const back = (
    <Anchor component={Link} to={`/fields/${id}`}>
      <Group gap={4} component="span">
        <IconArrowLeft size={16} aria-hidden />
        {field.data.state.name}
      </Group>
    </Anchor>
  );
  if (conflict === undefined) {
    return (
      <Page title={t("fields.conflicts.pageTitle")}>
        {back}
        <Text>{t("fields.conflicts.notOpen")}</Text>
      </Page>
    );
  }
  return (
    <Page title={t("fields.conflicts.pageTitle")}>
      {back}
      <ConflictResolution
        key={conflict.id}
        field={field.data}
        conflict={conflict}
      />
    </Page>
  );
}
