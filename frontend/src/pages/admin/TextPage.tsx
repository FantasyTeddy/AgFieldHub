import {
  Badge,
  Button,
  Group,
  Menu,
  SegmentedControl,
  Stack,
  Tabs,
  Text,
  Textarea,
} from "@mantine/core";
import { IconChevronDown } from "@tabler/icons-react";
import { useQueryClient, useSuspenseQuery } from "@tanstack/react-query";
import { useEffect, useRef, useState, type FormEvent } from "react";
import { flushSync } from "react-dom";
import { useTranslation } from "react-i18next";
import { useNavigate } from "react-router";
import {
  siteTextQuery,
  textDraftKey,
  useSaveSiteText,
  type SiteTextKind,
  type Texts,
} from "../../api/siteTexts.ts";
import { ErrorAlert } from "../../components/ErrorText.tsx";
import { Loading } from "../../components/Loading.tsx";
import { OperatorText } from "../../components/OperatorText.tsx";
import { Page } from "../../components/Page.tsx";
import { Panel } from "../../components/Panel.tsx";
import { isLanguage, languages, type Language } from "../../i18n/i18n.ts";
import type { OperatorTextEntry } from "./operatorTexts.ts";
import classes from "./TextPage.module.css";

/**
 * What was typed and not saved yet. It outlives the page, so that a look at another page does not lose it; saving,
 * cancelling and logging out end it.
 */
function useDraft(kind: SiteTextKind) {
  const queryClient = useQueryClient();
  const [draft, setDraft] = useState(() =>
    queryClient.getQueryData<Texts>(textDraftKey(kind)),
  );
  useEffect(() => {
    if (draft === undefined) {
      return undefined;
    }
    // Reloading or closing the page would lose it: the browser asks first.
    const ask = (event: BeforeUnloadEvent) => event.preventDefault();
    window.addEventListener("beforeunload", ask);
    return () => window.removeEventListener("beforeunload", ask);
  }, [draft]);
  return {
    draft,
    latestDraft: () => queryClient.getQueryData<Texts>(textDraftKey(kind)),
    change: (next: Texts) => {
      queryClient.setQueryDefaults(textDraftKey(kind), { gcTime: Infinity });
      queryClient.setQueryData(textDraftKey(kind), next);
      setDraft(next);
    },
    discard: () => queryClient.removeQueries({ queryKey: textDraftKey(kind) }),
  };
}

/**
 * Editing one of the operator's texts (ACC-10): a tab for each language it is written in, with the text and what visitors
 * see side by side, or one at a time on narrow screens.
 */
export function TextPage({ entry }: { entry: OperatorTextEntry }) {
  const { t } = useTranslation();
  const { kind, name } = entry;
  const { data: current } = useSuspenseQuery(siteTextQuery(kind));
  const main = isLanguage(current.serverLanguage)
    ? current.serverLanguage
    : "en";
  const navigate = useNavigate();
  const save = useSaveSiteText(kind);
  const { draft, latestDraft, change, discard } = useDraft(kind);
  const texts: Texts = draft ?? current.texts;
  // The main language is always there, even while its text is not written.
  const shown = languages.filter(
    (language) => language === main || texts[language] !== undefined,
  );
  const missing = languages.filter((language) => !shown.includes(language));
  const [selected, setSelected] = useState<Language>(main);
  const language = shown.includes(selected) ? selected : main;
  const text = texts[language] ?? "";
  const [view, setView] = useState("write");
  const [templateError, setTemplateError] = useState<unknown>(null);
  const field = useRef<HTMLTextAreaElement>(null);
  const list = `/admin?tab=server#text-${name}`;

  /** Changes texts and shows a language, with the focus in its text (NFR-09): the pressed button is gone afterwards. */
  function changeAndShow(next: Texts, shownNext: Language) {
    flushSync(() => {
      change(next);
      setSelected(shownNext);
      setView("write");
    });
    field.current?.focus();
  }

  function submit(event: FormEvent) {
    event.preventDefault();
    save.mutate(texts, {
      onSuccess: () => void navigate(list),
    });
  }

  /** Loaded only when it is asked for: the templates are long. */
  async function insertTemplate() {
    setTemplateError(null);
    try {
      const { templates } = await import("./privacyTemplate/templates.ts");
      // Something may have been typed while it was loading, or the page may be closed.
      const latest = latestDraft() ?? current.texts;
      if (field.current && (latest[language] ?? "").trim() === "") {
        changeAndShow({ ...latest, [language]: templates[language] }, language);
      }
    } catch (error) {
      setTemplateError(error);
    }
  }

  return (
    <Page
      title={t(`admin.texts.${name}.title`)}
      description={t(`admin.texts.${name}.help`)}
      back={{ to: list, label: t("admin.texts.back") }}
    >
      <Panel>
        <form onSubmit={submit} noValidate>
          <Stack p="md" gap="md">
            <ErrorAlert error={save.error ?? templateError} />
            <Tabs
              value={language}
              onChange={(value) =>
                value && isLanguage(value) && setSelected(value)
              }
              keepMounted={false}
            >
              <Group gap="xs" mb="md">
                <Tabs.List aria-label={t("admin.texts.languages")}>
                  {shown.map((each) => (
                    <Tabs.Tab
                      key={each}
                      value={each}
                      rightSection={
                        each === main && (
                          <Badge variant="light" size="sm">
                            {t("admin.texts.main")}
                          </Badge>
                        )
                      }
                    >
                      {t(`languages.${each}`)}
                    </Tabs.Tab>
                  ))}
                </Tabs.List>
                {missing.length > 0 && (
                  <Menu position="bottom-start" returnFocus={false}>
                    <Menu.Target>
                      <Button
                        variant="subtle"
                        rightSection={<IconChevronDown size={16} aria-hidden />}
                      >
                        {t("admin.texts.addLanguage")}
                      </Button>
                    </Menu.Target>
                    <Menu.Dropdown>
                      {missing.map((each) => (
                        <Menu.Item
                          key={each}
                          onClick={() =>
                            changeAndShow({ ...texts, [each]: "" }, each)
                          }
                        >
                          {t(`languages.${each}`)}
                        </Menu.Item>
                      ))}
                    </Menu.Dropdown>
                  </Menu>
                )}
              </Group>
              <Tabs.Panel value={language}>
                <Stack gap="md">
                  <SegmentedControl
                    hiddenFrom="sm"
                    aria-label={t("admin.texts.view")}
                    value={view}
                    onChange={setView}
                    data={[
                      { value: "write", label: t("admin.texts.write") },
                      { value: "preview", label: t("admin.texts.preview") },
                    ]}
                  />
                  <div className={classes.columns} data-view={view}>
                    <Stack gap="xs" className={classes.write}>
                      <Textarea
                        ref={field}
                        label={t("admin.texts.text")}
                        description={t("admin.texts.markdown")}
                        lang={language}
                        autosize
                        minRows={kind === "Welcome" ? 6 : 14}
                        maxRows={28}
                        // What is typed while it is being saved would be lost.
                        readOnly={save.isPending}
                        value={text}
                        onChange={(event) =>
                          change({
                            ...texts,
                            [language]: event.currentTarget.value,
                          })
                        }
                      />
                      {/* Offered only for an empty text, so that it never replaces what someone wrote. */}
                      {kind === "PrivacyPolicy" && text.trim() === "" && (
                        <>
                          <Text size="sm" c="dimmed">
                            {t("admin.texts.templateHelp")}
                          </Text>
                          <div>
                            <Button
                              variant="default"
                              size="xs"
                              onClick={() => void insertTemplate()}
                            >
                              {t(`admin.texts.template.${language}`)}
                            </Button>
                          </div>
                        </>
                      )}
                    </Stack>
                    <div className={classes.preview}>
                      <Text
                        fw={500}
                        size="sm"
                        mb={4}
                        aria-hidden
                        className={classes.previewLabel}
                      >
                        {t("admin.texts.preview")}
                      </Text>
                      {/* Focusable, so that the arrow keys scroll it in every browser. */}
                      <section
                        className={classes.paper}
                        // oxlint-disable-next-line jsx-a11y/no-noninteractive-tabindex
                        tabIndex={0}
                        aria-label={t("admin.texts.preview")}
                      >
                        {text.trim() === "" ? (
                          <Text size="sm" c="dimmed">
                            {t("admin.texts.emptyPreview")}
                          </Text>
                        ) : (
                          // A link in a new tab, so that the page stays open.
                          <OperatorText
                            text={text}
                            language={language}
                            newTab
                            loading={<Loading />}
                          />
                        )}
                      </section>
                    </div>
                  </div>
                </Stack>
              </Tabs.Panel>
            </Tabs>
            {draft !== undefined && (
              <Text size="sm" c="dimmed">
                {t("admin.texts.draft")}
              </Text>
            )}
            <Group gap="sm">
              <Button type="submit" loading={save.isPending}>
                {t("admin.texts.save")}
              </Button>
              <Button
                variant="default"
                onClick={() => {
                  discard();
                  void navigate(list);
                }}
              >
                {t("app.cancel")}
              </Button>
              {language !== main && (
                <Button
                  variant="subtle"
                  color="red"
                  ml="auto"
                  onClick={() => {
                    const { [language]: _, ...others } = texts;
                    changeAndShow(others, main);
                  }}
                >
                  {t("admin.texts.remove", {
                    language: t(`languages.${language}`),
                  })}
                </Button>
              )}
            </Group>
          </Stack>
        </form>
      </Panel>
    </Page>
  );
}
