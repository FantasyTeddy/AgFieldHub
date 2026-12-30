import { Button, Stack, Text } from "@mantine/core";
import { useSuspenseQuery } from "@tanstack/react-query";
import { useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import {
  membersQuery,
  useDeleteFarm,
  useFarmName,
  useRenameFarm,
  type Farm,
} from "../../api/farms.ts";
import { ConfirmButton } from "../../components/ConfirmButton.tsx";
import { ErrorAlert } from "../../components/ErrorText.tsx";
import { nameProblems, useFormErrors } from "../../components/useFormErrors.ts";
import {
  AppWindow,
  WindowBody,
  WindowSection,
} from "../../layout/AppWindow.tsx";
import { useTabTitle } from "../../layout/windows.ts";
import { FarmNameInput } from "./FarmNameInput.tsx";
import { LeaveSection, MembersSection } from "./MembersSection.tsx";

/** An owner can rename the farm at any time (FRM-01). */
function NameForm({ farm }: { farm: Farm }) {
  const { t } = useTranslation();
  const nameOf = useFarmName();
  const rename = useRenameFarm(farm.id);
  const errors = useFormErrors(rename.error, { name: nameProblems });
  const [name, setName] = useState(farm.name ?? "");
  // The first invitation, or another owner, can name the farm meanwhile. What the user has entered stays.
  const [known, setKnown] = useState(farm.name);
  if (known !== farm.name) {
    setKnown(farm.name);
    if (name === (known ?? "")) {
      setName(farm.name ?? "");
    }
  }
  function submit(event: FormEvent) {
    event.preventDefault();
    rename.mutate(name, { onSuccess: (saved) => setName(saved.name ?? "") });
  }
  return (
    <WindowSection title={t("settings.name.title")}>
      <form onSubmit={submit} noValidate>
        <Stack gap="sm">
          <ErrorAlert error={errors.form} />
          <FarmNameInput
            value={name}
            onChange={(value) => {
              setName(value);
              // The message about the last change goes away once the user enters something new.
              if (rename.isSuccess) {
                rename.reset();
              }
            }}
            problem={errors.at("name")}
            // What it is called until it gets a name.
            placeholder={nameOf(null)}
          />
          <div>
            <Button type="submit" variant="default" loading={rename.isPending}>
              {t("settings.name.save")}
            </Button>
          </div>
          <Text size="sm" c="dimmed" aria-live="polite">
            {rename.isSuccess ? t("settings.name.saved") : ""}
          </Text>
        </Stack>
      </form>
    </WindowSection>
  );
}

/** Deleting the farm, for owners (FRM-08). Once it is locked, the window closes and its page says so. */
function DeleteSection({ farm }: { farm: Farm }) {
  const { t } = useTranslation();
  const nameOf = useFarmName();
  const { data: members } = useSuspenseQuery(membersQuery(farm.id));
  const remove = useDeleteFarm(farm.id);
  return (
    <WindowSection
      title={t("farm.deletion.delete")}
      help={t("farm.deletion.help")}
    >
      <Stack gap="sm" align="flex-start">
        <ErrorAlert error={remove.error} />
        <ConfirmButton
          label={t("farm.deletion.open")}
          action={t("farm.deletion.delete")}
          color="red"
          title={t("farm.deletion.ask", { farm: nameOf(farm.name) })}
          summary={t("farm.deletion.summary", { count: members.length })}
          highlight={{ title: t("farm.deletion.highlight") }}
          details={t("farm.deletion.details")}
          onConfirm={() => remove.mutateAsync()}
        />
      </Stack>
    </WindowSection>
  );
}

/** The window of a farm: its members and, for owners, what they can change (FRM-06). */
export function FarmWindow({
  farm,
  onClose,
}: {
  farm: Farm;
  onClose: () => void;
}) {
  const title = useFarmName()(farm.name);
  useTabTitle(title);
  return (
    <AppWindow title={title} size="54rem" onClose={onClose}>
      <WindowBody>
        <MembersSection farm={farm} />
        {farm.role === "Owner" && <NameForm farm={farm} />}
        <LeaveSection farm={farm} />
        {farm.role === "Owner" && <DeleteSection farm={farm} />}
      </WindowBody>
    </AppWindow>
  );
}
