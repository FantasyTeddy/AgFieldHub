import { Alert } from "@mantine/core";
import { IconAlertCircle } from "@tabler/icons-react";
import { useErrorText } from "./useErrorText.ts";

export function ErrorAlert({ error }: { error: unknown }) {
  const errorText = useErrorText();
  if (error === null || error === undefined) {
    return null;
  }
  return (
    <Alert color="red" icon={<IconAlertCircle aria-hidden />} role="alert">
      {errorText(error)}
    </Alert>
  );
}
