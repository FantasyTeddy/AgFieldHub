import { Typography } from "@mantine/core";
import ReactMarkdown, { type Components } from "react-markdown";
import classes from "./Markdown.module.css";

// The page has its own first heading; "#" in a text gives a heading of the second level, as "##" does.
const components: Components = { h1: "h2" };

/**
 * A text the operator wrote (ACC-10), as Markdown. HTML in it is shown as text, never interpreted, and links with other
 * protocols than the usual ones are removed (both react-markdown's defaults). Pictures are left out: they would be loaded
 * from other servers (NFR-13).
 */
export default function Markdown({
  text,
  language,
}: {
  text: string;
  /** The language the text is written in, which may differ from the page's. */
  language: "en" | "de";
}) {
  return (
    <Typography lang={language} className={classes.text}>
      <ReactMarkdown components={components} disallowedElements={["img"]}>
        {text}
      </ReactMarkdown>
    </Typography>
  );
}
