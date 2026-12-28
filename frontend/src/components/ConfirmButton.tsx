import { Alert, Button, Group, Modal, Stack, Text } from "@mantine/core";
import { useMediaQuery } from "@mantine/hooks";
import { IconAlertTriangle, IconInfoCircle } from "@tabler/icons-react";
import { useRef, useState, type ReactNode } from "react";
import { useTranslation } from "react-i18next";

/**
 * A button that asks before it acts. The dialog has a fixed structure, so that what matters stands out:
 * - the title asks the question ("Restore version 1?"),
 * - one sentence says what happens,
 * - one highlighted point says what the user must do or must know,
 * - details follow in smaller text.
 */
export function ConfirmButton({
  label,
  action = label,
  fullWidth,
  title,
  summary,
  highlight,
  details,
  onConfirm,
  disabled = false,
  size,
  describedBy,
  color,
  variant = "default",
}: {
  /** The text of the button and, without another text, of the dialog's action. */
  label: string;
  action?: string;
  fullWidth?: boolean;
  /** The question in the dialog's title. */
  title: string;
  /** What happens, in one sentence. */
  summary: string;
  /** What the user must do or must know; a warning is shown in red. */
  highlight?: { title: string; text?: string; warning?: boolean };
  /** Further details, in smaller text. */
  details?: ReactNode;
  /**
   * The action. The dialog stays open and busy until its promise settles, so that it cannot be confirmed twice and its
   * progress is visible. A failure is shown by the page, not by the dialog.
   */
  onConfirm: () => Promise<unknown>;
  /** The button cannot be used yet, for example until all choices are made. */
  disabled?: boolean;
  /** The size of the button on the page, for example "xs" next to other small buttons. */
  size?: "xs" | "sm";
  /** The id of the text the button belongs to, for screen readers, when several such buttons are on a page. */
  describedBy?: string;
  color?: string;
  variant?: "default" | "filled";
}) {
  const { t } = useTranslation();
  const [open, setOpen] = useState(false);
  // Closing follows the action's promise, not its loading flag: a fast answer can start and end the action before a
  // render shows it as loading. The ref also stops a second click before the next render.
  const [busy, setBusy] = useState(false);
  const running = useRef(false);
  const confirm = () => {
    if (running.current) {
      return;
    }
    running.current = true;
    setBusy(true);
    void onConfirm()
      .catch(() => undefined)
      .finally(() => {
        running.current = false;
        setBusy(false);
        setOpen(false);
      });
  };
  const phone = useMediaQuery("(max-width: 48em)", undefined, {
    getInitialValueInEffect: false,
  });
  const cancel = (
    <Button variant="default" onClick={() => setOpen(false)} fullWidth={phone}>
      {t("app.cancel")}
    </Button>
  );
  const confirmButton = (
    <Button color={color} loading={busy} fullWidth={phone} onClick={confirm}>
      {action}
    </Button>
  );
  return (
    <>
      <Button
        // A red edge announces what deletes or revokes; the dialog asks with a red button.
        variant={variant === "default" && color ? "outline" : variant}
        color={color}
        disabled={disabled}
        fullWidth={fullWidth}
        size={size}
        aria-describedby={describedBy}
        onClick={() => setOpen(true)}
      >
        {label}
      </Button>
      <Modal
        opened={open}
        onClose={() => setOpen(false)}
        title={title}
        centered
        // Mantine's close button has no name of its own (NFR-09).
        closeButtonProps={{ "aria-label": t("app.close") }}
        styles={{
          title: { fontWeight: 700, fontSize: "var(--mantine-font-size-lg)" },
        }}
      >
        <Stack>
          <Text>{summary}</Text>
          {highlight && (
            <Alert
              color={highlight.warning ? "red" : "yellow"}
              variant="light"
              icon={
                highlight.warning ? (
                  <IconAlertTriangle aria-hidden />
                ) : (
                  <IconInfoCircle aria-hidden />
                )
              }
              title={highlight.title}
              // The title is in the text colour: Mantine's yellow and red titles have too little contrast on their light
              // backgrounds (NFR-09). The icon carries the colour.
              styles={{ title: { color: "var(--mantine-color-text)" } }}
            >
              {highlight.text}
            </Alert>
          )}
          {details && (
            <Text size="sm" c="dimmed" component="div">
              {details}
            </Text>
          )}
          {phone ? (
            // On phones, full-width buttons with the action first, so that long labels do not wrap oddly.
            <Stack gap="xs">
              {confirmButton}
              {cancel}
            </Stack>
          ) : (
            <Group justify="flex-end">
              {cancel}
              {confirmButton}
            </Group>
          )}
        </Stack>
      </Modal>
    </>
  );
}
