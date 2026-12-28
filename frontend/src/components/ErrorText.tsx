import { Alert } from "@mantine/core";
import { IconAlertCircle } from "@tabler/icons-react";
import { isUnreachable, useReachability } from "../api/reachability.ts";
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

/** What a page shows instead of its content that could not be loaded. Without the server, the note above the page says it. */
export function LoadError({ error }: { error: unknown }) {
  const { reachable } = useReachability();
  return !reachable && isUnreachable(error) ? null : (
    <ErrorAlert error={error} />
  );
}
