import { Button, Stack, Text } from "@mantine/core";
import { useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { useFarmName, useRenameFarm, type Farm } from "../../api/farms.ts";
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
      </WindowBody>
    </AppWindow>
  );
}
