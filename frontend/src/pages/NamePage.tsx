import { Anchor, Button, Stack, Text } from "@mantine/core";
import { useQuery } from "@tanstack/react-query";
import { useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { sessionQuery, useLogout, useSetName } from "../api/session.ts";
import { ErrorAlert } from "../components/ErrorText.tsx";
import { NameInput } from "../components/NameInput.tsx";
import { nameProblems, useFormErrors } from "../components/useFormErrors.ts";
import { PublicPage } from "../layout/PublicPage.tsx";

/**
 * Asks for the name of an account that has none (FRM-07): it is from version 0.9, or was created by configuration or
 * command. Shown at any address until the name is entered; the page of that address follows.
 */
export function NamePage({ email }: { email: string }) {
  const { t } = useTranslation();
  // Back in this tab, someone else may be logged in, or the name entered already: both can happen in another tab.
  useQuery({ ...sessionQuery, refetchOnWindowFocus: "always" });
  const setName = useSetName();
  const logout = useLogout();
  const errors = useFormErrors(setName.error, { name: nameProblems });
  const [name, setNameEntered] = useState("");

  function submit(event: FormEvent) {
    event.preventDefault();
    setName.mutate(name);
  }

  return (
    <PublicPage
      title={t("name.title")}
      end={
        <>
          <ErrorAlert error={logout.error} />
          <Text size="sm" style={{ overflowWrap: "anywhere" }}>
            {t("name.loggedInAs", { email })}{" "}
            <Anchor
              component="button"
              type="button"
              size="sm"
              underline="always"
              disabled={logout.isPending}
              onClick={() => logout.mutate()}
            >
              {t("account.logout")}
            </Anchor>
          </Text>
        </>
      }
    >
      <form onSubmit={submit} noValidate>
        <Stack>
          <Text>{t("name.text")}</Text>
          <ErrorAlert error={errors.form} />
          <NameInput
            value={name}
            onChange={setNameEntered}
            problem={errors.at("name")}
          />
          <Button type="submit" loading={setName.isPending}>
            {t("name.submit")}
          </Button>
        </Stack>
      </form>
    </PublicPage>
  );
}
