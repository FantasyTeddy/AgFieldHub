import { Alert, Button, Group, Modal, Stack, Text } from "@mantine/core";
import { useMediaQuery } from "@mantine/hooks";
import { IconAlertTriangle, IconInfoCircle } from "@tabler/icons-react";
import { useRef, useState, type ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { stayOpen } from "./stayOpen.ts";

/** What a dialog asks before something happens. */
export interface Question {
  /** The question in the dialog's title. */
  title: string;
  /** What happens, in one sentence. */
  summary: string;
  /** What the user must do or must know; a warning is shown in red. */
  highlight?: { title: string; text?: string; warning?: boolean };
  /** Further details, in smaller text. */
  details?: ReactNode;
  /** Choices to make before confirming. */
  children?: ReactNode;
  /** The button that acts is red for what deletes or revokes. */
  color?: string;
  /**
   * The action. The dialog stays open and busy until its promise settles, so that it cannot be confirmed twice and its
   * progress is visible. A failure is shown by the page, not by the dialog.
   */
  onConfirm: () => Promise<unknown>;
}

/**
 * Asks before something happens. The dialog has a fixed structure, so that what matters stands out:
 * - the title asks the question ("Restore version 1?"),
 * - one sentence says what happens,
 * - one highlighted point says what the user must do or must know,
 * - details follow in smaller text.
 */
export function ConfirmDialog({
  opened,
  onClose,
  action,
  title,
  summary,
  highlight,
  details,
  children,
  color,
  onConfirm,
}: Question & {
  opened: boolean;
  onClose: () => void;
  /** The text of the button that acts. */
  action: string;
}) {
  const { t } = useTranslation();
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
      .then((result) => {
        running.current = false;
        setBusy(false);
        if (result !== stayOpen) {
          onClose();
        }
      });
  };
  const phone = useMediaQuery("(max-width: 48em)", undefined, {
    getInitialValueInEffect: false,
  });
  const cancel = (
    <Button variant="default" onClick={onClose} fullWidth={phone}>
      {t("app.cancel")}
    </Button>
  );
  const confirmButton = (
    <Button color={color} loading={busy} fullWidth={phone} onClick={confirm}>
      {action}
    </Button>
  );
  return (
    <Modal
      opened={opened}
      onClose={onClose}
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
        {children}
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
  );
}

/** A button that asks before it acts. */
export function ConfirmButton({
  label,
  action = label,
  fullWidth,
  disabled = false,
  size,
  describedBy,
  variant = "default",
  ...question
}: Question & {
  /** The text of the button and, without another text, of the dialog's action. */
  label: string;
  action?: string;
  fullWidth?: boolean;
  /** The button cannot be used yet, for example until all choices are made. */
  disabled?: boolean;
  /** The size of the button on the page, for example "xs" next to other small buttons. */
  size?: "xs" | "sm";
  /** The id of the text the button belongs to, for screen readers, when several such buttons are on a page. */
  describedBy?: string;
  variant?: "default" | "filled";
}) {
  const [open, setOpen] = useState(false);
  const { color } = question;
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
      <ConfirmDialog
        opened={open}
        onClose={() => setOpen(false)}
        action={action}
        {...question}
      />
    </>
  );
}
