import { Anchor, Button, Text } from "@mantine/core";
import { IconCopy } from "@tabler/icons-react";
import { Trans, useTranslation } from "react-i18next";
import { Link } from "react-router";
import { useDismissDuplicate } from "../../api/duplicates.ts";
import { Callout } from "../../components/Callout.tsx";
import { ErrorAlert } from "../../components/ErrorText.tsx";

/** A field that may be the same as this one, with the way to say it is not (VER-07). */
export function DuplicateNotice({
  id,
  other,
}: {
  id: string;
  other: { id: string; name: string };
}) {
  const { t } = useTranslation();
  const dismiss = useDismissDuplicate();
  return (
    <Callout
      tone="check"
      icon={IconCopy}
      title={
        <Trans
          i18nKey="fields.duplicate.title"
          values={{ other: other.name }}
          components={{
            field: (
              <Anchor component={Link} to={`/fields/${other.id}`} inherit />
            ),
          }}
        />
      }
      actions={
        <Button
          variant="default"
          loading={dismiss.isPending}
          onClick={() => dismiss.mutate({ id, otherId: other.id })}
        >
          {t("fields.notTheSame")}
        </Button>
      }
    >
      <Text size="sm">{t("fields.duplicate.help")}</Text>
      <ErrorAlert error={dismiss.error} />
    </Callout>
  );
}
