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
  /** The page the error belongs to. */
  place?: string;
}

class Boundary extends Component<
  { place?: string; onReset: () => void; children: ReactNode },
  State
> {
  override state: State = { error: null, place: this.props.place };

  static getDerivedStateFromError(error: unknown): Partial<State> {
    return { error };
  }

  /** Another page starts without the error of the one before. */
  static getDerivedStateFromProps(
    { place }: { place?: string },
    state: State,
  ): State | null {
    return place === state.place ? null : { error: null, place };
  }

  override componentDidUpdate(before: { place?: string }) {
    if (before.place !== this.props.place) {
      this.props.onReset();
    }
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

/**
 * Shows a failed load, for example when the server cannot be reached, with a button to try again. What is around it, such
 * as the navigation or a window over the page, stays usable.
 */
export function ErrorBoundary({
  place,
  children,
}: {
  /** Which page is inside: the error goes away with the page that had it. */
  place?: string;
  children: ReactNode;
}) {
  return (
    <QueryErrorResetBoundary>
      {({ reset }) => (
        <Boundary place={place} onReset={reset}>
          {children}
        </Boundary>
      )}
    </QueryErrorResetBoundary>
  );
}
