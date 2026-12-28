import { Button, Center, Stack } from "@mantine/core";
import { QueryErrorResetBoundary } from "@tanstack/react-query";
import { Component, useEffect, useEffectEvent, type ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { isUnreachable, useReachability } from "../api/reachability.ts";
import { ErrorAlert } from "./ErrorText.tsx";

function ErrorView({
  error,
  belowNote,
  retry,
}: {
  error: unknown;
  belowNote: boolean;
  retry: () => void;
}) {
  const { t } = useTranslation();
  const { reachable } = useReachability();
  const noAnswer = isUnreachable(error);
  const onBack = useEffectEvent(retry);
  // As soon as the server is back.
  useEffect(() => {
    if (reachable && noAnswer) {
      onBack();
    }
  }, [reachable, noAnswer]);
  if (belowNote && noAnswer && !reachable) {
    return null;
  }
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
  {
    place?: string;
    belowNote: boolean;
    onReset: () => void;
    children: ReactNode;
  },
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
          belowNote={this.props.belowNote}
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
  belowNote = false,
  children,
}: {
  /** Which page is inside: the error goes away with the page that had it. */
  place?: string;
  /** Whether a note above already says that the server cannot be reached. */
  belowNote?: boolean;
  children: ReactNode;
}) {
  return (
    <QueryErrorResetBoundary>
      {({ reset }) => (
        <Boundary place={place} belowNote={belowNote} onReset={reset}>
          {children}
        </Boundary>
      )}
    </QueryErrorResetBoundary>
  );
}
