import { Alert, Button, Group, Stack, Text, Title } from "@mantine/core";
import { IconCheck, IconInfoCircle } from "@tabler/icons-react";
import { useEffect, useRef } from "react";
import { useTranslation } from "react-i18next";
import type { LinkInfo } from "../api/admin.ts";
import { useFormat } from "../i18n/format.ts";
import { focusHeading } from "../layout/focus.ts";
import { CopyableValue } from "../pages/devices/KeyDisplay.tsx";
import { QrCode } from "./QrCode.tsx";

/**
 * An invitation or reset link (ACC-05). With email set up it was sent, and "Create new link instead" makes a new one to pass on;
 * otherwise, or when sending failed, the link is shown once with a copy button and a QR code.
 */
export function LinkCard({
  title,
  what,
  recipient,
  notice,
  warning = false,
  link,
  showingLink,
  onShowLink,
  onClose,
}: {
  title: string;
  /** What was sent, for "… sent to …": an invitation or a reset link. */
  what: string;
  recipient: string;
  /** Why the link is shown without email, and what to do with it. */
  notice: string;
  /** Whether the notice says that sending failed. */
  warning?: boolean;
  link: LinkInfo;
  showingLink: boolean;
  onShowLink: () => void;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const format = useFormat();
  // What was asked for, or a new link in place of the button that made it.
  const heading = useRef<HTMLHeadingElement>(null);
  useEffect(() => heading.current?.focus(), [link.link, link.expiresAt]);
  return (
    <Stack gap="sm" component="section" aria-label={title}>
      <Group justify="space-between" align="flex-start" wrap="nowrap">
        <Title
          order={3}
          ref={heading}
          tabIndex={-1}
          style={{ minWidth: 0, overflowWrap: "anywhere", outline: "none" }}
        >
          {title}
        </Title>
        <Button
          variant="subtle"
          size="compact-sm"
          onClick={() => {
            onClose();
            requestAnimationFrame(focusHeading);
          }}
          style={{ flex: "none" }}
        >
          {t("admin.link.close")}
        </Button>
      </Group>
      {link.sent ? (
        <>
          <Alert variant="light" color="green" icon={<IconCheck aria-hidden />}>
            {t("admin.link.sent", { what, email: recipient })}
          </Alert>
          <Group>
            <Button
              variant="default"
              size="compact-sm"
              loading={showingLink}
              onClick={onShowLink}
            >
              {t("admin.link.showLink")}
            </Button>
          </Group>
        </>
      ) : (
        <>
          <Alert
            variant="light"
            color={link.sendError || warning ? "yellow" : "gray"}
            icon={<IconInfoCircle aria-hidden />}
          >
            {link.sendError
              ? t("admin.link.sendFailed", {
                  reason: link.sendError,
                  email: recipient,
                })
              : notice}
          </Alert>
          {link.link && (
            <Group align="flex-start" gap="md">
              <Stack gap={4} style={{ flex: "1 1 240px", minWidth: 0 }}>
                <CopyableValue
                  label={t("admin.link.label")}
                  value={link.link}
                />
                <Text size="sm" c="dimmed">
                  {t("admin.link.valid", {
                    time: format.dateTime(link.expiresAt),
                  })}
                </Text>
              </Stack>
              <QrCode value={link.link} label={t("admin.link.qr")} />
            </Group>
          )}
        </>
      )}
    </Stack>
  );
}
