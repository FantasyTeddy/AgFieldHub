import {
  Card,
  Group,
  List,
  Stack,
  Text,
  ThemeIcon,
  Title,
} from "@mantine/core";
import { IconArrowsExchange } from "@tabler/icons-react";
import { useTranslation } from "react-i18next";

/** How to move from AgShare (UI-08): the steps, in the order a farmer does them. */
function AgShareGuide() {
  const { t } = useTranslation();
  return (
    <Stack gap="xs">
      <Text size="sm">{t("dashboard.welcome.agShareIntro")}</Text>
      <List type="ordered" spacing="xs" size="sm">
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

/**
 * The guide for moving from AgShare as a help card (UI-08). It is on the dashboard of an account without fields and
 * always on the devices page.
 */
export function AgShareCard() {
  const { t } = useTranslation();
  return (
    <Card withBorder padding="md">
      <Stack gap="sm">
        <Group gap="sm" wrap="nowrap">
          <ThemeIcon variant="light" size={40} radius="sm" aria-hidden>
            <IconArrowsExchange size={22} />
          </ThemeIcon>
          <Title order={2}>{t("dashboard.welcome.agShareTitle")}</Title>
        </Group>
        <AgShareGuide />
      </Stack>
    </Card>
  );
}
