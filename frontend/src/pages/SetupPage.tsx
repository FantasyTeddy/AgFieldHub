import { Button, PasswordInput, Stack, Text, TextInput } from "@mantine/core";
import { useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { useSetUp } from "../api/session.ts";
import { ErrorAlert } from "../components/ErrorText.tsx";
import { NameInput } from "../components/NameInput.tsx";
import {
  emailProblems,
  nameProblems,
  newPasswordProblems,
  useFormErrors,
} from "../components/useFormErrors.ts";
import { UnencryptedNote } from "../components/UnencryptedNote.tsx";
import { PublicPage } from "../layout/PublicPage.tsx";

/**
 * The first start (ACC-01): creates the admin account with the set-up code. Shown at any address until AgFieldHub is set
 * up.
 */
export function SetupPage() {
  const { t } = useTranslation();
  const setUp = useSetUp();
  const errors = useFormErrors(setUp.error, {
    name: nameProblems,
    email: emailProblems,
    password: newPasswordProblems,
    code: ["WrongSetupCode"],
  });
  const [name, setName] = useState("");
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [code, setCode] = useState("");
  const title = t("setup.title");

  function submit(event: FormEvent) {
    event.preventDefault();
    setUp.mutate({ name, email, password, code });
  }

  return (
    <PublicPage title={title}>
      <form onSubmit={submit} noValidate>
        <Stack>
          <Text>{t("setup.intro")}</Text>
          <ErrorAlert error={errors.form} />
          <NameInput
            value={name}
            onChange={setName}
            problem={errors.at("name")}
          />
          <TextInput
            label={t("setup.email")}
            {...errors.at("email")}
            type="email"
            autoComplete="username"
            required
            value={email}
            onChange={(event) => setEmail(event.currentTarget.value)}
          />
          <PasswordInput
            label={t("setup.password")}
            {...errors.at("password")}
            description={t("setup.passwordRules")}
            autoComplete="new-password"
            required
            value={password}
            onChange={(event) => setPassword(event.currentTarget.value)}
          />
          <TextInput
            label={t("setup.code")}
            {...errors.at("code")}
            description={t("setup.codeHelp")}
            autoComplete="off"
            spellCheck={false}
            required
            value={code}
            onChange={(event) => setCode(event.currentTarget.value)}
          />
          <UnencryptedNote place="password" />
          <Button type="submit" loading={setUp.isPending}>
            {t("setup.submit")}
          </Button>
        </Stack>
      </form>
    </PublicPage>
  );
}
