import { Text } from "@mantine/core";
import { Component, lazy, Suspense, type ReactNode } from "react";
import type { Language } from "../i18n/i18n.ts";

const Markdown = lazy(() => import("./Markdown.tsx"));

/** Shows something else when its content cannot be shown. */
class Fallback extends Component<
  { instead: ReactNode; children: ReactNode },
  { failed: boolean }
> {
  override state = { failed: false };

  static getDerivedStateFromError() {
    return { failed: true };
  }

  override render() {
    return this.state.failed ? this.props.instead : this.props.children;
  }
}

/**
 * A text the operator wrote (ACC-10). Its formatting is loaded only where a text is shown. If that fails, for example on
 * a bad connection or after an update, the text appears as it was typed, and the page around it stays as it is.
 */
export function OperatorText({
  text,
  language,
  newTab = false,
  loading = null,
}: {
  text: string;
  /** The language the text is written in, which may differ from the page's. */
  language: Language;
  /** Links open in a new tab, where leaving the page would lose something. */
  newTab?: boolean;
  /** Shown until the text is there. */
  loading?: ReactNode;
}) {
  return (
    <Fallback
      instead={
        <Text
          lang={language}
          style={{ whiteSpace: "pre-wrap", overflowWrap: "anywhere" }}
        >
          {text}
        </Text>
      }
    >
      <Suspense fallback={loading}>
        <Markdown text={text} language={language} newTab={newTab} />
      </Suspense>
    </Fallback>
  );
}
