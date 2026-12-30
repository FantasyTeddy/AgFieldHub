import {
  Alert,
  Anchor,
  Button,
  PasswordInput,
  Stack,
  Text,
  TextInput,
} from "@mantine/core";
import { IconMailCheck } from "@tabler/icons-react";
import { useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { Link, useNavigate } from "react-router";
import { useRegistrationOpen, useSignUp } from "../api/session.ts";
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

/** Signing up without an invitation, while the admin allows it (ACC-02). */
export function SignUpPage() {
  const { t, i18n } = useTranslation();
  const navigate = useNavigate();
  const open = useRegistrationOpen();
  const signUp = useSignUp();
  const errors = useFormErrors(signUp.error, {
    name: nameProblems,
    email: emailProblems,
    password: newPasswordProblems,
  });
  const [name, setName] = useState("");
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const title = t("signUp.title");

  function submit(event: FormEvent) {
    event.preventDefault();
    signUp.mutate(
      { name, email, password, language: i18n.language },
      {
        onSuccess: (result) => {
          if (result.session) {
            void navigate("/", { replace: true });
          }
        },
      },
    );
  }

  return (
    <PublicPage title={title}>
      <form onSubmit={submit} noValidate>
        <Stack>
          {signUp.data?.confirmationSent ? (
            <Alert
              variant="light"
              color="green"
              icon={<IconMailCheck aria-hidden />}
            >
              {t("signUp.checkMail", { email })}
            </Alert>
          ) : open ? (
            <>
              <ErrorAlert error={errors.form} />
              <NameInput
                value={name}
                onChange={setName}
                problem={errors.at("name")}
              />
              <TextInput
                label={t("signUp.email")}
                {...errors.at("email")}
                type="email"
                autoComplete="username"
                required
                value={email}
                onChange={(event) => setEmail(event.currentTarget.value)}
              />
              <PasswordInput
                label={t("signUp.password")}
                {...errors.at("password")}
                description={t("signUp.rules")}
                autoComplete="new-password"
                required
                value={password}
                onChange={(event) => setPassword(event.currentTarget.value)}
              />
              <UnencryptedNote place="password" />
              <Button type="submit" loading={signUp.isPending}>
                {t("signUp.submit")}
              </Button>
            </>
          ) : (
            <Text role="alert">{t("signUp.closed")}</Text>
          )}
          <Anchor component={Link} to="/" size="sm">
            {t("signUp.haveAccount")}
          </Anchor>
        </Stack>
      </form>
    </PublicPage>
  );
}
