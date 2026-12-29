export const base = "/AgFieldHub";
export const repository = "https://github.com/FantasyTeddy/AgFieldHub";

/** The latest release, for example "1.2.3". Empty while there is none, and in local builds. Set by website.yml. */
export const version = (process.env.SITE_VERSION ?? "").replace(/^v/, "");
