import { Alert, Button, Group, Stack, Text, Title } from "@mantine/core";
import { IconInfoCircle } from "@tabler/icons-react";
import { useTranslation } from "react-i18next";
import type { LinkInfo } from "../api/admin.ts";
import { useFormat } from "../i18n/format.ts";
import { CopyableValue } from "../pages/devices/KeyDisplay.tsx";
import { QrCode } from "./QrCode.tsx";

/**
 * A link to pass on to someone, with a copy button and a QR code, as made when email is not set up (ACC-05). It is shown
 * once; a new one can be made at any time.
 */
export function LinkCard({
  title,
  notice,
  link,
  onClose,
}: {
  title: string;
  /** Why the link is shown and what to do with it. */
  notice: string;
  link: LinkInfo;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const format = useFormat();
  return (
    <Stack gap="sm" component="section" aria-label={title}>
      <Group justify="space-between" align="flex-start" wrap="nowrap">
        <Title order={3} style={{ minWidth: 0, overflowWrap: "anywhere" }}>
          {title}
        </Title>
        <Button
          variant="subtle"
          size="compact-sm"
          onClick={onClose}
          style={{ flex: "none" }}
        >
          {t("admin.link.close")}
        </Button>
      </Group>
      <Alert variant="light" color="blue" icon={<IconInfoCircle aria-hidden />}>
        {notice}
      </Alert>
      <Group align="flex-start" gap="md">
        <Stack gap={4} style={{ flex: "1 1 240px", minWidth: 0 }}>
          <CopyableValue label={t("admin.link.label")} value={link.link} />
          <Text size="sm" c="dimmed">
            {t("admin.link.valid", { time: format.dateTime(link.expiresAt) })}
          </Text>
        </Stack>
        <QrCode value={link.link} label={t("admin.link.qr")} />
      </Group>
    </Stack>
  );
}
