import { Alert, Button, Stack, Text } from "@mantine/core";
import { IconAlertCircle } from "@tabler/icons-react";
import { useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { useReachability } from "../api/reachability.ts";
import { useFormat } from "../i18n/format.ts";
import classes from "./UnreachableNote.module.css";

/** Says that the server does not answer, and since when: what the page shows may be old. It goes away by itself. */
export function UnreachableNote() {
  const { t } = useTranslation();
  const { reachable, lastAnswerAt } = useReachability();
  const queryClient = useQueryClient();
  const format = useFormat();
  const [trying, setTrying] = useState(false);
  if (reachable) {
    return null;
  }
  function tryAgain() {
    setTrying(true);
    void queryClient
      .refetchQueries({ type: "active" })
      .finally(() => setTrying(false));
  }
  return (
    <Alert
      role="alert"
      color="red"
      className={classes.note}
      icon={<IconAlertCircle aria-hidden />}
      title={t("unreachable.title")}
    >
      <Stack gap="sm" align="flex-start">
        <Text size="sm">
          {lastAnswerAt === null
            ? t("unreachable.check")
            : t("unreachable.lastAnswer", {
                time: format.moment(new Date(lastAnswerAt)),
              })}
        </Text>
        <Button variant="default" size="xs" loading={trying} onClick={tryAgain}>
          {t("unreachable.tryAgain")}
        </Button>
      </Stack>
    </Alert>
  );
}
