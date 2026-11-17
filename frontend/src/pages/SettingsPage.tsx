import { Button, Fieldset, Radio, Select, Stack, Text } from "@mantine/core";
import { IconLogout } from "@tabler/icons-react";
import { useTranslation } from "react-i18next";
import type { ColorScheme, UnitSystem } from "../api/client.ts";
import {
  useLogout,
  useRequiredAccount,
  useSetPreferences,
} from "../api/session.ts";
import { ErrorAlert } from "../components/ErrorText.tsx";
import { Page } from "../components/Page.tsx";
import { languages } from "../i18n/i18n.ts";

/** Account settings (UI-09). */
export function SettingsPage() {
  // Until the user chooses a language, the shown one is the browser's (LANG-01).
  const { t, i18n } = useTranslation();
  const account = useRequiredAccount();
  const preferences = useSetPreferences();
  const logout = useLogout();

  function save(change: {
    language?: string;
    unitSystem?: UnitSystem;
    colorScheme?: ColorScheme;
  }) {
    preferences.mutate({
      // A language the user has not chosen stays unchosen, so that the browser's language keeps being used (LANG-01).
      language: change.language ?? account.language ?? null,
      unitSystem: change.unitSystem ?? account.unitSystem,
      colorScheme: change.colorScheme ?? account.colorScheme,
    });
  }

  return (
    <Page title={t("settings.title")}>
      <Fieldset legend={t("settings.display")} maw={480}>
        <Stack>
          <ErrorAlert error={preferences.error} />
          <Select
            label={t("settings.language")}
            data={languages.map((language) => ({
              value: language,
              label: t(`languages.${language}`),
            }))}
            value={i18n.language}
            onChange={(language) => language && save({ language })}
            allowDeselect={false}
            disabled={preferences.isPending}
          />
          <Radio.Group
            label={t("settings.unitSystem")}
            disabled={preferences.isPending}
            value={account.unitSystem}
            onChange={(value) =>
              save({ unitSystem: value === "Imperial" ? "Imperial" : "Metric" })
            }
          >
            <Stack gap="xs" mt="xs">
              <Radio value="Metric" label={t("settings.metric")} />
              <Radio value="Imperial" label={t("settings.imperial")} />
            </Stack>
          </Radio.Group>
          <Radio.Group
            label={t("settings.colorScheme")}
            disabled={preferences.isPending}
            value={account.colorScheme}
            onChange={(value) =>
              save({
                colorScheme:
                  value === "Dark"
                    ? "Dark"
                    : value === "Light"
                      ? "Light"
                      : "Auto",
              })
            }
          >
            <Stack gap="xs" mt="xs">
              <Radio value="Auto" label={t("settings.colorAuto")} />
              <Radio value="Light" label={t("settings.colorLight")} />
              <Radio value="Dark" label={t("settings.colorDark")} />
            </Stack>
          </Radio.Group>
          <Text size="sm" c="dimmed" aria-live="polite">
            {preferences.isSuccess ? t("settings.saved") : ""}
          </Text>
        </Stack>
      </Fieldset>
      <ErrorAlert error={logout.error} />
      <div>
        <Button
          variant="default"
          leftSection={<IconLogout size={18} aria-hidden />}
          onClick={() => logout.mutate()}
          loading={logout.isPending}
        >
          {t("settings.logout")}
        </Button>
      </div>
    </Page>
  );
}
