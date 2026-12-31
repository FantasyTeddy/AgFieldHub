import { Button, Modal, Title } from "@mantine/core";
import { useMediaQuery, useWindowEvent } from "@mantine/hooks";
import {
  Suspense,
  useEffect,
  useId,
  useLayoutEffect,
  useRef,
  type ReactNode,
} from "react";
import { useTranslation } from "react-i18next";
import { useLocation } from "react-router";
import { ErrorBoundary } from "../components/ErrorBoundary.tsx";
import { Loading } from "../components/Loading.tsx";
import { UnreachableNote } from "./UnreachableNote.tsx";
import classes from "./AppWindow.module.css";

/**
 * A window over the page: a dialog with its name and a button to close it. On phones it fills the screen. Escape and a
 * click beside it close it too, but not while a form in it has input that would be lost by accident.
 */
export function AppWindow({
  title,
  size = "62rem",
  closeButton = true,
  changed = false,
  onClose,
  children,
}: {
  title: string;
  /** Its content fills the width, so a window with short fields is narrower. */
  size?: string;
  /** False if the window has its own buttons to leave it. */
  closeButton?: boolean;
  /** There are changes that no input shows and that would be lost. */
  changed?: boolean;
  onClose: () => void;
  children: ReactNode;
}) {
  const { t } = useTranslation();
  const heading = useRef<HTMLHeadingElement>(null);
  const dialog = useRef<HTMLDivElement>(null);
  const phone = useMediaQuery("(max-width: 48em)", undefined, {
    getInitialValueInEffect: false,
  });
  // What was in each input of a form when the user first came to it.
  const before = useRef(new Map<HTMLInputElement, string>());
  const sent = useRef(new Map<HTMLInputElement, string>());
  function hasInput() {
    return (
      changed ||
      [...before.current].some(
        ([input, value]) =>
          input.isConnected && input.value !== value && !isSaved(input),
      )
    );
  }
  /** What was sent is saved, unless the form says otherwise. */
  function isSaved(input: HTMLInputElement) {
    return (
      sent.current.get(input) === input.value &&
      !input.form?.querySelector('[role="alert"], [aria-invalid="true"]')
    );
  }
  // Mantine would close it together with a dialog that asks something on top of it, so this window looks itself.
  useWindowEvent(
    "keydown",
    (event) => {
      if (event.key !== "Escape" || event.isComposing) {
        return;
      }
      const target = event.target instanceof Element ? event.target : null;
      const layer = target?.closest(
        '[aria-modal="true"], [data-mantine-escape-popover]',
      );
      const listOpen =
        target?.getAttribute("data-mantine-stop-propagation") === "true" ||
        target?.closest('[aria-haspopup][aria-expanded="true"]');
      if (
        !listOpen &&
        (layer === dialog.current || target === document.body) &&
        !hasInput()
      ) {
        onClose();
      }
    },
    { capture: true },
  );
  // A link inside the window replaces what had the focus; without this it would be lost (NFR-09).
  const { key } = useLocation();
  useEffect(() => {
    if (!dialog.current?.contains(document.activeElement)) {
      heading.current?.focus();
    }
  }, [key]);
  return (
    <Modal.Root
      opened
      onClose={onClose}
      closeOnEscape={false}
      closeOnClickOutside={false}
      returnFocus={false}
      fullScreen={phone}
      size={size}
      classNames={{ content: classes.window }}
      centered
    >
      <Modal.Overlay
        className={classes.overlay}
        onClick={() => {
          if (!hasInput()) {
            onClose();
          }
        }}
      />
      <Modal.Content
        ref={dialog}
        onSubmitCapture={({ target }) => {
          for (const input of before.current.keys()) {
            if (input.form === target) {
              sent.current.set(input, input.value);
            }
          }
        }}
        onFocusCapture={({ target }) => {
          if (
            target instanceof HTMLInputElement &&
            target.form &&
            !before.current.has(target)
          ) {
            before.current.set(target, target.value);
          }
        }}
      >
        <div className={classes.header}>
          <Modal.Title
            component="h1"
            ref={heading}
            tabIndex={-1}
            data-autofocus
            className={classes.title}
          >
            {title}
          </Modal.Title>
          {closeButton && (
            <Button variant="default" onClick={onClose}>
              {t("app.close")}
            </Button>
          )}
        </div>
        <UnreachableNote />
        {children}
      </Modal.Content>
    </Modal.Root>
  );
}

/** The content of a window. It scrolls below the heading, and starts at its top for each address. */
export function WindowBody({ children }: { children: ReactNode }) {
  const { pathname, search } = useLocation();
  const body = useRef<HTMLDivElement>(null);
  useLayoutEffect(() => {
    body.current?.scrollTo({ top: 0 });
  }, [pathname, search]);
  return (
    <div ref={body} className={classes.body}>
      <ErrorBoundary place={pathname + search} belowNote>
        <Suspense fallback={<Loading />}>{children}</Suspense>
      </ErrorBoundary>
    </div>
  );
}

/** One subject in a window: its name and what it is about at the left, the controls beside it; below it on phones. */
export function WindowSection({
  title,
  level = 2,
  help,
  children,
}: {
  title: string;
  /** 3 below the heading of an account. */
  level?: 2 | 3;
  help?: ReactNode;
  children: ReactNode;
}) {
  const titleId = useId();
  return (
    <fieldset aria-labelledby={titleId} className={classes.section}>
      <div className={classes.about}>
        <Title order={level} id={titleId} fz="md" lh={1.4}>
          {title}
        </Title>
        {help && <div className={classes.help}>{help}</div>}
      </div>
      <div className={classes.controls}>{children}</div>
    </fieldset>
  );
}
