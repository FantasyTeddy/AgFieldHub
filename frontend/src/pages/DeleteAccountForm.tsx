import {
  Button,
  NativeSelect,
  PasswordInput,
  Stack,
  Text,
} from "@mantine/core";
import { notifications } from "@mantine/notifications";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useRef, useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { ApiProblem } from "../api/client.ts";
import { useFarmName } from "../api/farms.ts";
import {
  farmsAtDeletionQuery,
  useDeleteAccount,
  useRequiredAccount,
  type FarmAtDeletion,
} from "../api/session.ts";
import { ConfirmDialog } from "../components/ConfirmButton.tsx";
import { ErrorAlert, LoadError } from "../components/ErrorText.tsx";
import { stayOpen } from "../components/stayOpen.ts";
import { useFormErrors } from "../components/useFormErrors.ts";
import { useFormat } from "../i18n/format.ts";
import { WindowSection } from "../layout/AppWindow.tsx";
import classes from "./DeleteAccountForm.module.css";

/** Stands for "delete the farm too" in the list of members who can become its owner. */
const deleteToo = "delete";

/** One farm in the dialog: what happens to it, and the choice for one that would be without an owner (FRM-05). */
function FarmRow({
  farm,
  choice,
  missing,
  onChoose,
}: {
  farm: FarmAtDeletion;
  choice: string;
  missing: boolean;
  onChoose: (choice: string) => void;
}) {
  const { t } = useTranslation();
  const format = useFormat();
  const name = useFarmName()(farm.name);
  return (
    <li className={classes.farm}>
      <Text fw={650}>{name}</Text>
      <Text size="sm" c="dimmed">
        {farm.outcome === "DeletionScheduled"
          ? t("settings.delete.farms.DeletionScheduled", {
              date: farm.deletionDueAt && format.date(farm.deletionDueAt),
            })
          : t(
              farm.outcome === "NeedsChoice" && farm.candidates.length === 0
                ? "settings.delete.farms.NoCandidates"
                : `settings.delete.farms.${farm.outcome}`,
            )}
      </Text>
      {farm.outcome === "NeedsChoice" && (
        <NativeSelect
          mt="xs"
          aria-label={t("settings.delete.farms.choiceOf", { farm: name })}
          value={choice}
          onChange={(event) => onChoose(event.currentTarget.value)}
          error={missing && t("settings.delete.farms.missing")}
          description={
            choice !== "" && choice !== deleteToo
              ? t("settings.delete.farms.atOnce")
              : undefined
          }
          inputWrapperOrder={["label", "input", "description", "error"]}
          data={[
            { value: "", label: t("settings.delete.farms.choose") },
            ...farm.candidates.map((person) => ({
              value: person.userId,
              label: t("settings.delete.farms.newOwner", { name: person.name }),
            })),
            { value: deleteToo, label: t("settings.delete.farms.deleteToo") },
          ]}
        />
      )}
    </li>
  );
}

/**
 * Deleting the own account (ACC-09), confirmed with the password. A dialog lists what happens to the farms (FRM-05). It is left
 * out for someone with one farm and no other members: nothing has to be chosen, and the text says that the farm goes too.
 */
export function DeleteAccountForm() {
  const { t } = useTranslation();
  const account = useRequiredAccount();
  const queryClient = useQueryClient();
  const format = useFormat();
  const { data: farms, error: farmsError } = useQuery(farmsAtDeletionQuery);
  const remove = useDeleteAccount();
  const errors = useFormErrors(remove.error, {
    current: ["WrongPassword"],
    farms: ["FarmsNeedChoice"],
  });
  const [password, setPassword] = useState("");
  const [open, setOpen] = useState(false);
  const [chosen, setChosen] = useState<Record<string, string>>({});
  const [tried, setTried] = useState(false);
  const list = useRef<HTMLUListElement>(null);

  const alone = farms?.length === 1 && farms[0].outcome === "Deleted";
  const asks = farms !== undefined && farms.length > 0 && !alone;
  /** The choice for a farm. Someone who is no longer a member cannot become its owner. */
  const choiceOf = ({ id, candidates }: FarmAtDeletion) => {
    const choice = chosen[id] ?? "";
    return choice === deleteToo ||
      candidates.some(({ userId }) => userId === choice)
      ? choice
      : "";
  };
  const deletedOrUndecided = (farms ?? []).filter(
    ({ outcome }) => outcome === "NeedsChoice" || outcome === "Deleted",
  );
  const undecided = deletedOrUndecided.filter(
    ({ outcome }) => outcome === "NeedsChoice",
  );

  async function deleteAccount() {
    try {
      const deletion = await remove.mutateAsync({
        currentPassword: password,
        // Also those without other members: the server refuses if the user has not seen that one is deleted.
        farms: deletedOrUndecided.map((farm) => {
          const choice = choiceOf(farm);
          return farm.outcome === "Deleted" || choice === deleteToo
            ? { farmId: farm.id, newOwner: null, delete: true }
            : { farmId: farm.id, newOwner: choice, delete: false };
        }),
      });
      // The login page follows; the date stays in view there until the user closes it.
      notifications.show({
        message: t("settings.delete.done", {
          date: format.date(deletion.dueAt),
        }),
        autoClose: false,
      });
      return undefined;
    } catch (error) {
      // The farms have changed since they were shown: the dialog shows them as they are now.
      if (error instanceof ApiProblem && error.code === "FarmsNeedChoice") {
        await queryClient.invalidateQueries({
          queryKey: farmsAtDeletionQuery.queryKey,
        });
        setTried(false);
        setOpen(true);
        return stayOpen;
      }
      return undefined;
    }
  }

  function submit(event: FormEvent) {
    event.preventDefault();
    if (!asks) {
      void deleteAccount();
      return;
    }
    // Someone may have joined or left since the settings were opened.
    void queryClient.invalidateQueries({
      queryKey: farmsAtDeletionQuery.queryKey,
    });
    remove.reset();
    setTried(false);
    setOpen(true);
  }

  async function confirm() {
    if (undecided.some((farm) => choiceOf(farm) === "")) {
      setTried(true);
      // After the messages are shown.
      requestAnimationFrame(() =>
        list.current
          ?.querySelector<HTMLElement>('select[aria-invalid="true"]')
          ?.focus(),
      );
      return stayOpen;
    }
    return deleteAccount();
  }

  return (
    <WindowSection
      title={t("settings.delete.title")}
      help={t("settings.delete.help")}
    >
      <form onSubmit={submit}>
        <Stack gap="sm">
          <ErrorAlert error={errors.form} />
          <LoadError error={farmsError} />
          {alone && <Text>{t("settings.delete.alone")}</Text>}
          <input
            type="text"
            name="username"
            autoComplete="username"
            value={account.email}
            readOnly
            hidden
          />
          <PasswordInput
            label={t("settings.currentPassword")}
            {...errors.at("current")}
            autoComplete="current-password"
            required
            value={password}
            onChange={(event) => setPassword(event.currentTarget.value)}
          />
          <div>
            <Button
              type="submit"
              variant="outline"
              color="red"
              loading={remove.isPending && !open}
              // Without the farms, nobody can say what is deleted.
              disabled={farms === undefined}
            >
              {t(asks ? "settings.delete.open" : "settings.delete.submit")}
            </Button>
          </div>
        </Stack>
      </form>
      <ConfirmDialog
        opened={open}
        onClose={() => setOpen(false)}
        title={t("settings.delete.ask")}
        summary={t("settings.delete.help")}
        action={t("settings.delete.submit")}
        color="red"
        onConfirm={confirm}
      >
        {errors.at("farms").error && <ErrorAlert error={remove.error} />}
        <section aria-labelledby="farms-at-deletion">
          <Text id="farms-at-deletion" size="sm" fw={600} mb={6}>
            {t("settings.delete.farms.title")}
          </Text>
          <ul
            ref={list}
            className={classes.farms}
            aria-labelledby="farms-at-deletion"
          >
            {farms?.map((farm) => (
              <FarmRow
                key={farm.id}
                farm={farm}
                choice={choiceOf(farm)}
                missing={tried && choiceOf(farm) === ""}
                onChoose={(choice) =>
                  setChosen({ ...chosen, [farm.id]: choice })
                }
              />
            ))}
          </ul>
        </section>
      </ConfirmDialog>
    </WindowSection>
  );
}
