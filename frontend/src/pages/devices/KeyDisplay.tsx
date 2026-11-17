import {
  Button,
  CopyButton,
  Group,
  Stack,
  Text,
  TextInput,
} from "@mantine/core";
import { IconCheck, IconCopy } from "@tabler/icons-react";
import { useTranslation } from "react-i18next";

/** A value to enter in AgOpenGPS, with a copy button where the browser allows copying. */
export function CopyableValue({
  label,
  value,
}: {
  label: string;
  value: string;
}) {
  const { t } = useTranslation();
  // Browsers allow copying only on HTTPS and on localhost.
  const canCopy = window.isSecureContext && "clipboard" in navigator;
  return (
    <Group align="end" gap="xs" wrap="nowrap">
      <TextInput
        label={label}
        value={value}
        readOnly
        onFocus={(event) => event.currentTarget.select()}
        styles={{
          input: { fontFamily: "var(--mantine-font-family-monospace)" },
        }}
        style={{ flex: 1, minWidth: 0 }}
      />
      {canCopy && (
        <CopyButton value={value}>
          {({ copied, copy }) => (
            <Button
              variant="default"
              onClick={copy}
              leftSection={
                copied ? (
                  <IconCheck size={16} aria-hidden />
                ) : (
                  <IconCopy size={16} aria-hidden />
                )
              }
              aria-label={`${copied ? t("devices.key.copied") : t("devices.key.copy")}: ${label}`}
            >
              {copied ? t("devices.key.copied") : t("devices.key.copy")}
            </Button>
          )}
        </CopyButton>
      )}
    </Group>
  );
}

/** An API key, which is shown only once (DEV-05). */
export function KeyDisplay({ apiKey }: { apiKey: string }) {
  const { t } = useTranslation();
  return (
    <Stack gap={4}>
      <CopyableValue label={t("devices.key.label")} value={apiKey} />
      <Text size="sm" c="dimmed">
        {t("devices.key.once")}
      </Text>
    </Stack>
  );
}
