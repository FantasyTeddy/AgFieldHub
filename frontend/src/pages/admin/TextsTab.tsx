import {
  Button,
  Group,
  Paper,
  Stack,
  Text,
  Textarea,
  Title,
} from "@mantine/core";
import { useSuspenseQuery } from "@tanstack/react-query";
import { lazy, Suspense, useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import {
  siteTextQuery,
  useSaveSiteText,
  type SiteText,
  type SiteTextKind,
} from "../../api/siteTexts.ts";
import { ErrorAlert } from "../../components/ErrorText.tsx";
import { Loading } from "../../components/Loading.tsx";
import { Panel } from "../../components/Panel.tsx";
import classes from "./AdminPage.module.css";

const Markdown = lazy(() => import("../../components/Markdown.tsx"));

const languages = ["en", "de"] as const;

const names = {
  Welcome: "welcome",
  PrivacyPolicy: "privacy",
  LegalNotice: "notice",
} as const;

/** One text in both languages, with a preview of what visitors see. */
function TextForm({
  kind,
  current,
  onDone,
}: {
  kind: SiteTextKind;
  current: SiteText;
  onDone: () => void;
}) {
  const { t } = useTranslation();
  const save = useSaveSiteText(kind);
  const [texts, setTexts] = useState({
    en: current.en ?? "",
    de: current.de ?? "",
  });
  const [preview, setPreview] = useState(false);
  const set = (language: "en" | "de", text: string) =>
    setTexts((before) => ({ ...before, [language]: text }));

  function submit(event: FormEvent) {
    event.preventDefault();
    save.mutate(texts, { onSuccess: onDone });
  }

  /** Loaded only when it is asked for: the templates are long. */
  async function insertTemplate(language: "en" | "de") {
    const { templates } = await import("./privacyTemplate/templates.ts");
    set(language, templates[language]);
  }

  return (
    <form onSubmit={submit} noValidate>
      <Stack gap="sm">
        <ErrorAlert error={save.error} />
        <Text size="sm" c="dimmed">
          {t("admin.texts.markdown")}
        </Text>
        {kind === "PrivacyPolicy" && (
          <Text size="sm" c="dimmed">
            {t("admin.texts.templateHelp")}
          </Text>
        )}
        {languages.map((language) => (
          <Stack key={language} gap="xs">
            <Textarea
              label={t(`languages.${language}`)}
              lang={language}
              autosize
              minRows={kind === "Welcome" ? 3 : 8}
              maxRows={20}
              value={texts[language]}
              onChange={(event) => set(language, event.currentTarget.value)}
            />
            {/* Offered only for an empty text, so that it never replaces what someone wrote. */}
            {kind === "PrivacyPolicy" && texts[language].trim() === "" && (
              <div>
                <Button
                  variant="default"
                  size="xs"
                  onClick={() => void insertTemplate(language)}
                >
                  {t(`admin.texts.template.${language}`)}
                </Button>
              </div>
            )}
            {preview && texts[language].trim() !== "" && (
              <Paper
                withBorder
                p="md"
                component="section"
                aria-label={t("admin.texts.previewOf", {
                  language: t(`languages.${language}`),
                })}
              >
                <Suspense fallback={<Loading />}>
                  <Markdown text={texts[language]} language={language} />
                </Suspense>
              </Paper>
            )}
          </Stack>
        ))}
        <Group gap="sm" className={classes.actions}>
          <Button type="submit" loading={save.isPending}>
            {t("admin.texts.save")}
          </Button>
          <Button
            variant="default"
            aria-pressed={preview}
            onClick={() => setPreview((shown) => !shown)}
          >
            {t("admin.texts.preview")}
          </Button>
          <Button variant="default" onClick={onDone}>
            {t("app.cancel")}
          </Button>
        </Group>
      </Stack>
    </form>
  );
}

function TextSection({ kind }: { kind: SiteTextKind }) {
  const { t } = useTranslation();
  const { data: current } = useSuspenseQuery(siteTextQuery(kind));
  const [editing, setEditing] = useState(false);
  const name = names[kind];
  const filled = languages.filter((language) => current[language]);
  return (
    <Stack gap="sm">
      <Title order={3}>{t(`admin.texts.${name}.title`)}</Title>
      <Text size="sm" c="dimmed">
        {t(`admin.texts.${name}.help`)}
      </Text>
      {editing ? (
        <TextForm
          kind={kind}
          current={current}
          onDone={() => setEditing(false)}
        />
      ) : (
        <>
          <Text size="sm">
            {filled.length === 0
              ? t("admin.texts.empty")
              : t("admin.texts.filled", {
                  languages: filled
                    .map((language) => t(`languages.${language}`))
                    .join(", "),
                })}
          </Text>
          <div>
            <Button
              variant="default"
              aria-label={t("admin.texts.editOf", {
                text: t(`admin.texts.${name}.title`),
              })}
              onClick={() => setEditing(true)}
            >
              {t("admin.texts.edit")}
            </Button>
          </div>
        </>
      )}
    </Stack>
  );
}

/** The operator's texts (ACC-10): the welcome text of the login page and the legal pages. */
export function TextsTab() {
  const { t } = useTranslation();
  return (
    <Panel title={t("admin.texts.title")}>
      {(["Welcome", "PrivacyPolicy", "LegalNotice"] as const).map((kind) => (
        <div key={kind} className={classes.section}>
          <TextSection kind={kind} />
        </div>
      ))}
    </Panel>
  );
}
