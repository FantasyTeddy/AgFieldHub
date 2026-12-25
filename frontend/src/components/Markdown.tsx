import { Typography } from "@mantine/core";
import ReactMarkdown, {
  defaultUrlTransform,
  type Components,
} from "react-markdown";
import type { Language } from "../i18n/i18n.ts";
import classes from "./Markdown.module.css";

// The page has its own first heading; "#" in a text gives a heading of the second level, as "##" does.
const components: Components = {
  h1: "h2",
  // A link whose address was removed is only text.
  a: ({ href, title, children }) =>
    href ? (
      <a href={href} title={title}>
        {children}
      </a>
    ) : (
      children
    ),
};

const componentsWithNewTab: Components = {
  ...components,
  a: ({ href, title, children }) =>
    href ? (
      <a href={href} title={title} target="_blank" rel="noreferrer">
        {children}
      </a>
    ) : (
      children
    ),
};

/** Phone numbers can be links too, for example in a legal notice. Other unusual protocols are removed. */
function linkAddress(url: string): string {
  return /^tel:/i.test(url) ? url : defaultUrlTransform(url);
}

/**
 * A text the operator wrote (ACC-10), as Markdown. HTML in it is shown as text, never interpreted, and links with other
 * protocols than the usual ones become text. Pictures are left out: they would be loaded from other servers (NFR-13). Line
 * breaks are kept, so that an address stays on its lines.
 */
export default function Markdown({
  text,
  language,
  newTab,
}: {
  text: string;
  /** The language the text is written in, which may differ from the page's. */
  language: Language;
  newTab: boolean;
}) {
  return (
    <Typography lang={language} className={classes.text}>
      <ReactMarkdown
        components={newTab ? componentsWithNewTab : components}
        disallowedElements={["img"]}
        urlTransform={linkAddress}
      >
        {text}
      </ReactMarkdown>
    </Typography>
  );
}
