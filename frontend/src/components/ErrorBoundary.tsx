import { Button, Center, Stack } from "@mantine/core";
import { QueryErrorResetBoundary } from "@tanstack/react-query";
import { Component, type ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { ErrorAlert } from "./ErrorText.tsx";

function ErrorView({ error, retry }: { error: unknown; retry: () => void }) {
  const { t } = useTranslation();
  return (
    <Center p="md">
      <Stack maw={480}>
        <ErrorAlert error={error} />
        <Button onClick={retry}>{t("app.retry")}</Button>
      </Stack>
    </Center>
  );
}

interface State {
  error: unknown;
}

class Boundary extends Component<
  { onReset: () => void; children: ReactNode },
  State
> {
  override state: State = { error: null };

  static getDerivedStateFromError(error: unknown): State {
    return { error };
  }

  override render() {
    if (this.state.error !== null) {
      return (
        <ErrorView
          error={this.state.error}
          retry={() => {
            this.props.onReset();
            this.setState({ error: null });
          }}
        />
      );
    }
    return this.props.children;
  }
}

/** Shows a failed load, for example when the server cannot be reached, with a button to try again. */
export function ErrorBoundary({ children }: { children: ReactNode }) {
  return (
    <QueryErrorResetBoundary>
      {({ reset }) => <Boundary onReset={reset}>{children}</Boundary>}
    </QueryErrorResetBoundary>
  );
}
