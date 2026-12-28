import {
  Badge,
  Button,
  Group,
  NativeSelect,
  NumberInput,
  Stack,
  Text,
  TextInput,
} from "@mantine/core";
import { useSuspenseQueries, useSuspenseQuery } from "@tanstack/react-query";
import { useEffect, useId, useRef, useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import { Link, useLocation } from "react-router";
import {
  aboutQuery,
  settingsQuery,
  useSetLogRetention,
  useSetServerAddress,
  useSetServerLanguage,
} from "../../api/admin.ts";
import { siteTextQuery, writtenLanguages } from "../../api/siteTexts.ts";
import { useErrorText } from "../../components/useErrorText.ts";
import { languages } from "../../i18n/i18n.ts";
import { WindowSection } from "../../layout/AppWindow.tsx";
import { useTabTitle } from "../../layout/windows.ts";
import classes from "./Admin.module.css";
import { EmailSettingsSection } from "./EmailSettings.tsx";
import { operatorTexts } from "./operatorTexts.ts";
import { VersionSection } from "./VersionSection.tsx";

/** How long log files are kept (NFR-12): they contain IP addresses. */
function LogRetentionSection({ current }: { current: number }) {
  const { t } = useTranslation();
  const [days, setDays] = useState<number | string>(current);
  const save = useSetLogRetention();
  const errorText = useErrorText();
  function submit(event: FormEvent) {
    event.preventDefault();
    save.mutate(typeof days === "number" ? days : Number.NaN);
  }
  return (
    <WindowSection title={t("admin.server.logs.title")}>
      <form onSubmit={submit} noValidate>
        <Stack gap="sm">
          <NumberInput
            label={t("admin.server.logs.label")}
            description={t("admin.server.logs.help")}
            suffix={` ${t("admin.server.logs.days")}`}
            min={1}
            max={30}
            allowDecimal={false}
            allowNegative={false}
            clampBehavior="none"
            value={days}
            onChange={(value) => {
              setDays(value);
              save.reset();
            }}
            error={save.error ? errorText(save.error) : undefined}
            maw={480}
          />
          <Group gap="sm">
            <Button
              type="submit"
              variant="default"
              loading={save.isPending}
              disabled={days === current}
            >
              {t("admin.server.logs.save")}
            </Button>
            {save.isSuccess && (
              <Text size="sm" component="output">
                {t("admin.server.logs.saved")}
              </Text>
            )}
          </Group>
        </Stack>
      </form>
    </WindowSection>
  );
}

/** The address links in mails lead to (ACC-05): taken from the admin's browser, and changeable here. */
function ServerAddressSection({ current }: { current: string }) {
  const { t } = useTranslation();
  const [address, setAddress] = useState(current);
  const save = useSetServerAddress();
  const errorText = useErrorText();
  const id = useId();
  function submit(event: FormEvent) {
    event.preventDefault();
    save.mutate(address);
  }
  return (
    <WindowSection title={t("admin.server.address.title")}>
      <form onSubmit={submit} noValidate>
        <Stack gap="sm">
          <TextInput
            label={t("admin.server.address.label")}
            description={t("admin.server.address.help")}
            value={address}
            onChange={(event) => {
              setAddress(event.currentTarget.value);
              save.reset();
            }}
            error={save.error ? errorText(save.error) : undefined}
            type="url"
            autoComplete="url"
            id={id}
            maw={480}
          />
          <Group gap="sm">
            <Button
              type="submit"
              variant="default"
              loading={save.isPending}
              disabled={address.trim() === current}
            >
              {t("admin.server.address.save")}
            </Button>
            {save.isSuccess && (
              <Text size="sm" component="output">
                {t("admin.server.address.saved")}
              </Text>
            )}
          </Group>
        </Stack>
      </form>
    </WindowSection>
  );
}

/** The main language of the server: for texts and mails when the reader's language is not written or not known. */
function ServerLanguageSection({ current }: { current: string }) {
  const { t } = useTranslation();
  const save = useSetServerLanguage();
  const errorText = useErrorText();
  return (
    <WindowSection title={t("admin.server.language.title")}>
      <Stack gap="sm">
        <NativeSelect
          label={t("admin.server.language.label")}
          description={t("admin.server.language.help")}
          // Not disabled while saving: that would lose the focus. The choice shows at once.
          value={save.isPending ? save.variables : current}
          onChange={(event) => save.mutate(event.currentTarget.value)}
          error={save.error ? errorText(save.error) : undefined}
          data={languages.map((language) => ({
            value: language,
            label: t(`languages.${language}`),
          }))}
          maw={480}
        />
        {save.isSuccess && (
          <Text size="sm" component="output">
            {t("admin.server.language.saved")}
          </Text>
        )}
      </Stack>
    </WindowSection>
  );
}

/** The texts the operator writes (ACC-10), each with a page of its own to edit it. */
function TextsSection() {
  const { t } = useTranslation();
  const texts = useSuspenseQueries({
    queries: operatorTexts.map(({ kind }) => siteTextQuery(kind)),
  });
  // Back from the page that edits a text: to its row, with the focus on its button.
  const { hash } = useLocation();
  const list = useRef<HTMLUListElement>(null);
  useEffect(() => {
    const row = operatorTexts.find(({ name }) => hash === `#text-${name}`);
    if (row) {
      list.current
        ?.querySelector<HTMLAnchorElement>(`#text-${row.name} a`)
        ?.focus();
    }
  }, [hash]);
  return (
    <WindowSection title={t("admin.texts.title")}>
      <Stack gap="sm">
        <ul ref={list} className={classes.texts}>
          {operatorTexts.map(({ kind, name, path }, index) => {
            const written = writtenLanguages(texts[index]?.data);
            return (
              <li key={kind} id={`text-${name}`}>
                <div className={classes.textsLabel}>
                  <Group gap="xs">
                    <Text fw={600}>{t(`admin.texts.${name}.title`)}</Text>
                    <Group gap={6}>
                      {written.length === 0 ? (
                        <Badge variant="default">
                          {t("admin.texts.empty")}
                        </Badge>
                      ) : (
                        written.map((language) => (
                          <Badge key={language} variant="light">
                            {t(`languages.${language}`)}
                          </Badge>
                        ))
                      )}
                    </Group>
                  </Group>
                  <Text size="sm" c="dimmed">
                    {t(`admin.texts.${name}.help`)}
                  </Text>
                </div>
                <Button
                  variant="default"
                  component={Link}
                  to={path}
                  aria-label={t("admin.texts.editOf", {
                    text: t(`admin.texts.${name}.title`),
                  })}
                >
                  {t("admin.texts.edit")}
                </Button>
              </li>
            );
          })}
        </ul>
      </Stack>
    </WindowSection>
  );
}

/** Everything about the server itself (ACC-07, ADR-0019). */
export function ServerTab() {
  const { t } = useTranslation();
  const { data: settings } = useSuspenseQuery(settingsQuery);
  const { data: about } = useSuspenseQuery(aboutQuery);
  useTabTitle(t("admin.title"));
  return (
    <>
      <VersionSection />
      <ServerAddressSection current={settings.serverAddress ?? ""} />
      <ServerLanguageSection current={settings.serverLanguage} />
      <TextsSection />
      <EmailSettingsSection current={settings.email ?? null} />
      <LogRetentionSection current={settings.logRetentionDays} />
      <WindowSection
        title={t("admin.server.dataFolder.title")}
        help={t("admin.server.dataFolder.help")}
      >
        <Text size="sm" className={classes.wrap}>
          {about.dataFolder}
        </Text>
      </WindowSection>
    </>
  );
}
