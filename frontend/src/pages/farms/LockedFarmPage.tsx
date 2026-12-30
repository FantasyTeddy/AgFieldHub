import { Button, Stack, Text } from "@mantine/core";
import { notifications } from "@mantine/notifications";
import { useTranslation } from "react-i18next";
import { useNavigate } from "react-router";
import {
  farmPath,
  useCancelFarmDeletion,
  useFarmName,
  type Farm,
} from "../../api/farms.ts";
import { ErrorAlert } from "../../components/ErrorText.tsx";
import { Page } from "../../components/Page.tsx";
import { usePersonName } from "../../components/usePersonName.ts";
import { useFormat } from "../../i18n/format.ts";
import { StageMap } from "../../layout/Stage.tsx";

/**
 * All that is left of a farm that is to be deleted (FRM-08): when that happens and who asked for it. Owners cancel it here;
 * members see who can.
 */
export function LockedFarmPage({
  farm,
  deletion,
}: {
  farm: Farm;
  deletion: NonNullable<Farm["deletion"]>;
}) {
  const { t, i18n } = useTranslation();
  const format = useFormat();
  const navigate = useNavigate();
  const personName = usePersonName();
  const name = useFarmName()(farm.name);
  const cancel = useCancelFarmDeletion(farm.id);
  const { owners } = deletion;
  return (
    <Page title={t("farm.deletion.title", { farm: name })} focus>
      <StageMap label={t("fields.mapLabel")} legend={[]} />
      <Stack>
        <Text>
          {t("farm.deletion.text", { date: format.date(deletion.dueAt) })}
        </Text>
        <Text size="sm" c="dimmed">
          {t("farm.deletion.by", {
            name: personName(deletion.deletedBy),
            date: format.date(deletion.deletedAt),
          })}
        </Text>
        <ErrorAlert error={cancel.error} />
        {farm.role === "Owner" ? (
          <div>
            <Button
              loading={cancel.isPending}
              onClick={() => {
                cancel
                  .mutateAsync()
                  .then(() => {
                    notifications.show({
                      message: t("farm.deletion.kept", { farm: name }),
                    });
                    // Opened as by a link, so that its heading gets the focus as soon as it is there: this button is gone.
                    void navigate(farmPath(farm.id, "/"), { replace: true });
                  })
                  // Shown above the button.
                  .catch(() => {});
              }}
            >
              {t("farm.deletion.cancel")}
            </Button>
          </div>
        ) : (
          owners.length > 0 && (
            <Text>
              {t("farm.deletion.owners", {
                count: owners.length,
                names: new Intl.ListFormat(i18n.language).format(owners),
              })}
            </Text>
          )
        )}
      </Stack>
    </Page>
  );
}
