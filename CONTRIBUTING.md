# Contributing to AgFieldHub

Thank you for your interest in AgFieldHub. This document explains how to build, test and change the project.

## Before you start

- Read the [documentation](docs/README.md), in particular the [requirements](docs/requirements.md), the [architecture](docs/architecture.md) and the [Architecture Decision Records](docs/adr/).
- Significant changes, such as a new dependency, a new component or a change to an existing decision, need an Architecture Decision Record. Discuss it in an issue before you start.

## Prerequisites

- [.NET SDK](https://dotnet.microsoft.com/download), the version in [global.json](global.json) (currently .NET 11)
- [Node.js](https://nodejs.org/), the LTS version in [.nvmrc](.nvmrc) (currently Node 26), only needed for the web interface and the end-to-end tests

## Repository layout

| Folder | Contents |
|---|---|
| `src/` | The .NET projects, one per component ([ADR-0014](docs/adr/0014-component-structure.md)) |
| `frontend/` | The web interface (React and TypeScript, built with Vite) |
| `tests/` | One test project per project in `src/`, the architecture tests, and the end-to-end tests in `tests/e2e/` |
| `docs/` | Requirements, architecture, roadmap and decisions |

## Building and running

Backend:

```
dotnet build
dotnet run --project src/AgFieldHub.Host
```

The backend listens on `http://localhost:5080`.

Web interface, in a second terminal:

```
cd frontend
npm ci
npm run dev
```

Open the address that Vite prints. The Vite dev server forwards API requests to the backend.

A published build includes the web interface. To publish without Node.js, for example when working only on the backend:

```
dotnet publish src/AgFieldHub.Host -p:SkipFrontendBuild=true
```

## Testing

The test levels are described in [ADR-0020](docs/adr/0020-test-strategy.md).

| What | Command |
|---|---|
| .NET tests, including the architecture check | `dotnet test` |
| Web interface unit and component tests | `npm test` in `frontend/` |
| End-to-end tests | see below |

End-to-end tests run against the published host:

```
cd tests/e2e
npm ci
npx playwright install chromium firefox webkit
npm run host:publish
npx playwright test --project "chromium-*"
```

Without `--project`, the tests run in all browsers, at desktop and phone width, in both languages.

Integration, API and end-to-end tests that verify a requirement carry its id, for example `[Requirement("API-01")]` in .NET tests. Unit tests do not carry requirement ids.

## Code style and checks

- C# follows [.editorconfig](.editorconfig) and the .NET analyzers. Run `dotnet format` before committing.
- TypeScript uses strict mode, [oxlint](https://oxc.rs/) and [Prettier](https://prettier.io/). In `frontend/` and `tests/e2e/`, run `npm run lint`, `npm run typecheck` and `npm run format`.
- Warnings are treated as errors in CI.

CI runs on every push and pull request:

- build, format check and all .NET tests;
- web interface checks and tests;
- the dependency licence check;
- end-to-end tests in Chromium.

A weekly workflow also tests on Windows and Linux ARM64, and in all browsers.

## Dependencies

New dependencies must meet the licence policy in [ADR-0023](docs/adr/0023-dependency-licence-policy.md). CI checks it with `.github/licence-check/check.sh`.

## Translations

The web interface is available in English and German ([ADR-0010](docs/adr/0010-english-and-german-user-interface.md)). Every user-facing text must exist in both languages.

## Commits

- Keep commits small, with one logical change each.
- Write the subject line in the imperative mood, for example "Add field export", and explain the reason for the change in the body if it is not obvious.

## AI-assisted contributions

Contributions made with the help of AI tools are welcome. You are responsible for the result as if you had written it yourself: understand it, test it, and make sure it follows this document. Disclose the assistance with a `Co-Authored-By` line naming the tool in the commit message.
