import { satteri } from "@astrojs/markdown-satteri";
import starlight from "@astrojs/starlight";
import { defineConfig } from "astro/config";
import { guideMarkdown } from "./src/plugins/guide-markdown.mjs";
import { base, repository } from "./src/site.mjs";

export default defineConfig({
  site: "https://fantasyteddy.github.io",
  base,
  trailingSlash: "always",
  markdown: { processor: satteri({ mdastPlugins: [guideMarkdown] }) },
  integrations: [
    starlight({
      title: "AgFieldHub",
      logo: { src: "./src/assets/logo.svg", alt: "" },
      social: [{ icon: "github", label: "GitHub", href: repository }],
      editLink: { baseUrl: `${repository}/edit/main/website/` },
      markdown: { processedDirs: ["./src/partials/"] },
      customCss: ["./src/styles/theme.css", "./src/styles/guide.css"],
      expressiveCode: { styleOverrides: { borderRadius: "0.5rem" } },
      sidebar: [
        { label: "What you need", slug: "guide" },
        {
          label: "Installation",
          items: [
            "guide/windows",
            "guide/linux",
            "guide/docker",
            "guide/without-installing",
          ],
        },
        "guide/network",
        "guide/backups",
        "guide/updates",
        "guide/administration",
        "guide/import",
        "guide/commands",
        "guide/troubleshooting",
      ],
    }),
  ],
});
