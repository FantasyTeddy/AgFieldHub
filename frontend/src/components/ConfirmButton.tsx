import { Button, Group, Modal, Stack } from "@mantine/core";
import { useMediaQuery } from "@mantine/hooks";
import { useState, type ReactNode } from "react";
import { useTranslation } from "react-i18next";

/** A button that explains what will happen and asks before it acts. */
export function ConfirmButton({
  label,
  question,
  onConfirm,
  loading,
  color,
  variant = "default",
}: {
  label: string;
  /** What will happen, shown in the dialog. */
  question: ReactNode;
  onConfirm: () => void;
  loading: boolean;
  color?: string;
  variant?: "default" | "filled";
}) {
  const { t } = useTranslation();
  const [open, setOpen] = useState(false);
  const phone = useMediaQuery("(max-width: 48em)", undefined, {
    getInitialValueInEffect: false,
  });
  const cancel = (
    <Button variant="default" onClick={() => setOpen(false)} fullWidth={phone}>
      {t("app.cancel")}
    </Button>
  );
  const confirm = (
    <Button
      color={color}
      loading={loading}
      fullWidth={phone}
      onClick={() => {
        onConfirm();
        setOpen(false);
      }}
    >
      {label}
    </Button>
  );
  return (
    <>
      <Button variant={variant} color={color} onClick={() => setOpen(true)}>
        {label}
      </Button>
      <Modal
        opened={open}
        onClose={() => setOpen(false)}
        title={label}
        centered
      >
        <Stack>
          {question}
          {phone ? (
            // On phones, full-width buttons with the action first, so that long labels do not wrap oddly.
            <Stack gap="xs">
              {confirm}
              {cancel}
            </Stack>
          ) : (
            <Group justify="flex-end">
              {cancel}
              {confirm}
            </Group>
          )}
        </Stack>
      </Modal>
    </>
  );
}
