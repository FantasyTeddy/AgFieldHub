import { List, Stack, Text } from "@mantine/core";
import { useTranslation } from "react-i18next";

/** How to move from AgShare (UI-08), on the dashboard of a new account and later on the dashboard and the devices page. */
export function AgShareGuide() {
  const { t } = useTranslation();
  return (
    <Stack gap="xs">
      <Text>{t("dashboard.welcome.agShareIntro")}</Text>
      <List type="ordered" spacing="xs">
        <List.Item>{t("dashboard.welcome.agShareStep1")}</List.Item>
        <List.Item>{t("dashboard.welcome.agShareStep2")}</List.Item>
        <List.Item>{t("dashboard.welcome.agShareStep3")}</List.Item>
        <List.Item>{t("dashboard.welcome.agShareStep4")}</List.Item>
      </List>
      <Text size="sm" c="dimmed">
        {t("dashboard.welcome.agShareNote")}
      </Text>
    </Stack>
  );
}

/** The guide folded away, for users who have started already. */
export function AgShareGuideLater() {
  const { t } = useTranslation();
  return (
    <details>
      <summary style={{ cursor: "pointer" }}>
        <Text component="span" fw={600}>
          {t("dashboard.welcome.agShareTitle")}
        </Text>
      </summary>
      <div style={{ marginTop: "var(--mantine-spacing-xs)" }}>
        <AgShareGuide />
      </div>
    </details>
  );
}
