# ADR-0034: Web interface libraries

- Status: Accepted
- Date: 2026-11-17

## Context

The web interface is built with React and TypeScript, with Leaflet for maps ([ADR-0013](0013-technology-stack.md)). Its types and request functions are generated from the OpenAPI description of the web API ([ADR-0017](0017-web-api.md)); the generator was left open during project setup. The interface must:

- have sufficient contrast and be operable with a keyboard (NFR-09);
- load no fonts, icons or scripts from other servers (NFR-13);
- be usable on a screen 360 pixels wide (UI-07);
- be available in English and German, with a check that no text is missing (LANG-01 to LANG-03). More languages may follow, possibly through a translation platform.

Shipped dependencies must have a licence on the allowlist of [ADR-0023](0023-dependency-licence-policy.md).

Options considered:

- building blocks: Mantine, Radix primitives with own components, React Aria Components;
- translations: typed TypeScript dictionaries with `Intl`, JSON files in the i18next format with an own helper, i18next;
- API client: openapi-typescript with openapi-fetch, Orval, NSwag;
- routing: React Router, TanStack Router;
- maps: react-leaflet, Leaflet directly.

## Decision

- **Building blocks:** Mantine.
- **Translations:** i18next with react-i18next. Texts are kept in one JSON file per language, in the i18next format. English is the reference: a type derived from the English file makes the build fail if a text is missing in another language (LANG-02).
- **API client:**
  - the server produces the OpenAPI description with the OpenAPI support built into ASP.NET Core, written to a file during the build;
  - openapi-typescript generates the TypeScript types from it;
  - requests use openapi-fetch;
  - TanStack Query caches responses and polls pages that need fresh data.
- **Routing:** React Router.
- **Maps:** Leaflet is used directly, through a small component of our own. react-leaflet is not used, because its licence (Hippocratic License) is not on the allowlist.
- **Formatted texts:** react-markdown shows the texts the operator writes in Markdown (ACC-10). HTML in them is never interpreted. (Amended 2026-12-25.)
- **Font:** Atkinson Hyperlegible Next, made for easy reading, from the Fontsource package. AgFieldHub delivers the font files itself (NFR-13). (Amended 2026-12-28; until then, the system fonts were used.)

## Consequences

- Layout, forms, dialogs, tables and keyboard handling come from one maintained library.
- Some of Mantine's default colours, such as dimmed text, must be adjusted in the theme to reach sufficient contrast. The accessibility review checks each page.
- The project follows Mantine's major releases.
- The translation files can be read by common translation platforms. Fallback languages, plurals and loading a language only when it is needed are provided by i18next.
- Only types are generated from the OpenAPI description. Request functions and query hooks are written by hand on top of them and stay small.
- A change to the web API that the web interface does not follow fails the frontend build, as ADR-0017 requires.
