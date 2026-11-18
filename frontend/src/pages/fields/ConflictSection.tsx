import { Badge, Card, Group, Radio, Stack, Text, Title } from "@mantine/core";
import { notifications } from "@mantine/notifications";
import { IconAlertTriangle } from "@tabler/icons-react";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import {
  partKey,
  useResolveConflict,
  type ConflictChoice,
  type ConflictPart,
  type ConflictVariant,
  type FieldConflict,
} from "../../api/conflicts.ts";
import type { FieldDetail } from "../../api/fields.ts";
import { ConfirmButton } from "../../components/ConfirmButton.tsx";
import { ErrorAlert } from "../../components/ErrorText.tsx";
import { FieldMap } from "../../components/FieldMap.tsx";
import { MapLegend } from "../../components/MapLegend.tsx";
import { mapColors } from "../../components/mapColors.ts";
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
    part.part === "GuidanceLine"
      ? t("fields.parts.GuidanceLine", { name: part.lineName ?? "" })
      : t(`fields.parts.${part.part}`);
}

/** The choice for one conflicting part: one of the two variants, or the current value if it was changed again. */
function PartChoice({
  conflict,
  part,
  value,
  onChange,
}: {
  conflict: FieldConflict;
  part: ConflictPart;
  value: ConflictChoice | undefined;
  onChange: (choice: ConflictChoice) => void;
}) {
  const { t } = useTranslation();
  const format = useFormat();
  const source = useSource();
  const partName = usePartName();
  const option = (choice: ConflictChoice, label: string) => (
    <Radio
      value={choice}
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
          option("Current", t("fields.conflicts.current"))}
      </Stack>
    </Radio.Group>
  );
}

/**
 * An open conflict (CON-04): both variants on a map, and a choice for each conflicting part (CON-05). Explains what a
 * conflict is and what resolving it means (UI-08).
 */
export function ConflictSection({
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
  const [choices, setChoices] = useState<Record<string, ConflictChoice>>({});
  const complete = conflict.parts.every(
    (part) => choices[partKey(part)] !== undefined,
  );
  // If every choice is the value in use, nothing changes, and the conflict is only closed.
  const unchanged = conflict.parts.every(
    (part) => choices[partKey(part)] === part.inUse,
  );
  const upload = {
    number: conflict.upload.number,
    source: source(conflict.upload),
  };
  const other = {
    number: conflict.other.number,
    source: source(conflict.other),
  };

  return (
    <Card withBorder padding="md" id={`conflict-${conflict.id}`}>
      <Stack>
        <Group gap="xs" wrap="nowrap">
          <IconAlertTriangle
            aria-hidden
            color="var(--mantine-color-red-filled)"
          />
          <Title order={2} size="h3">
            {t("fields.conflicts.title", {
              time: format.dateTime(conflict.createdAt),
            })}
          </Title>
        </Group>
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
            ]}
          />
        </Stack>
        <Text fw={600}>{t("fields.conflicts.choose")}</Text>
        {conflict.parts.map((part) => (
          <PartChoice
            key={partKey(part)}
            conflict={conflict}
            part={part}
            value={choices[partKey(part)]}
            onChange={(choice) =>
              setChoices((current) => ({
                ...current,
                [partKey(part)]: choice,
              }))
            }
          />
        ))}
        <ErrorAlert error={resolve.error} />
        <div>
          <ConfirmButton
            label={t("fields.conflicts.resolve")}
            variant="filled"
            disabled={!complete}
            loading={resolve.isPending}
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
            onConfirm={() => {
              // The section disappears as soon as the refreshed field has no open conflict, and callbacks passed to
              // mutate() are skipped after that. The promise settles in any case. A failure is shown from resolve.error.
              resolve
                .mutateAsync({
                  conflict,
                  currentVersionId: field.currentVersionId,
                  choices,
                })
                .then(
                  (resolved) =>
                    notifications.show({
                      color: "green",
                      message:
                        resolved.number === null ||
                        resolved.number === undefined
                          ? t("fields.conflicts.closed")
                          : t("fields.conflicts.resolved", {
                              number: resolved.number,
                            }),
                    }),
                  () => undefined,
                );
            }}
          />
        </div>
        {!complete && (
          <Text size="sm" c="dimmed">
            {t("fields.conflicts.chooseAll")}
          </Text>
        )}
      </Stack>
    </Card>
  );
}
