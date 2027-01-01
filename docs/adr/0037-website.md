# ADR-0037: Website with the operator guide

- Status: Accepted
- Date: 2026-12-29

## Context

AgFieldHub is announced to AgOpenGPS users with its first public release. Many of them do not use GitHub. They need a page that shows what AgFieldHub is and leads them through the installation. The operator guide (requirement OPS-08) consists of Markdown files in `docs/guide/`, which can only be read on GitHub.

Options considered for building the website:

- **Starlight**, based on Astro: search, navigation, dark colours and translations are included, and the home page can be designed freely. It has not reached version 1.0.
- **VitePress:** similar, but its stable version uses an old version of Vite, and the next one is a preview.
- **Docusaurus:** larger, with features for versioned documentation that are not needed.

## Decision

- The project has a website, built with Starlight and hosted on GitHub Pages at `https://fantasyteddy.github.io/AgFieldHub/`. Its source is in `website/`.
- The operator guide moves from `docs/guide/` to the website and exists only there. It stays in Markdown files in this repository. Requirements, architecture, roadmap, decisions and technical notes stay in `docs/`.
- The guide has one page for each kind of installation, from the download to the first connected AgOpenGPS.
- The guide also covers the use of AgFieldHub, for people who do not run a server: the web interface has a link to it for everyone. These pages describe what the web interface cannot show by itself. (Added 2027-01-01.)
- The website is in English. German can follow.
- The website is published from `main`, with each push that changes it. It does not depend on releases.
- It loads nothing from other servers and sets no cookies.
- `website/` has its own `package.json` and lock file and is not part of the npm workspace, because it shares no code with the web interface.

## Consequences

- Links to the guide in the web interface lead to the website. They are fixed in each release, so the addresses of the pages must stay valid.
- The guide of an older version is only available in the repository, at the tag of that version.
- A correction of the guide appears at once. A description of something that is not released yet does too, so it is added shortly before the release or names the version.
- Updates of Starlight can need changes, because it has not reached version 1.0.
- Pushes to `main` that only change the website do not start CI, as for documentation ([ADR-0036](0036-ci-for-every-pull-request.md)). A workflow of its own builds the website and checks its links.
- The website is not part of what operators install, so the licence checks of [ADR-0026](0026-licence-checks.md) do not cover it. The font and the scripts it delivers have licences that [ADR-0023](0023-dependency-licence-policy.md) allows.
