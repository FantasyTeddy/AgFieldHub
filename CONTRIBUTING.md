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
| `website/` | The [website](https://fantasyteddy.github.io/AgFieldHub/) with the operator guide ([ADR-0037](docs/adr/0037-website.md)) |
| `.config/` | .NET tool manifest and the licence policy files |
| `docs/` | Requirements, architecture, roadmap and decisions |

## Building and running

Backend:

```
dotnet build
dotnet run --project src/AgFieldHub.Host
```

The backend listens on `http://localhost:5080`. It stores its data in a folder named `data` next to the program (here `src/AgFieldHub.Host/bin/Debug/net11.0/data`). To use another folder, set `AgFieldHub:DataFolder` in `appsettings.json` or the environment variable `AgFieldHub__DataFolder`.

Accounts and API keys are created with management commands ([ADR-0027](docs/adr/0027-management-commands-and-default-data-folder.md)):

```
dotnet run --project src/AgFieldHub.Host -- user add farmer@example.com
dotnet run --project src/AgFieldHub.Host -- device add farmer@example.com "Tractor 1"
```

The second command prints the device's API key, which goes into the AgShare settings of AgOpenGPS together with the server address. Run `dotnet run --project src/AgFieldHub.Host -- --help` for all commands. Commands use the same data folder as the server; they read it from `appsettings.json` or the environment variable, not from command-line options.

### Recording AgOpenGPS requests

To record the requests of a real AgOpenGPS installation as test data, start the backend with the `http-recording` launch profile:

```
dotnet run --project src/AgFieldHub.Host --launch-profile http-recording
```

Every request to the AgShare-compatible API and its response is then written to `data/recordings/` as a JSON file, without the API key and cookies. Recording only works in the Development environment.

Recorded sequences are kept as test data in `tests/AgFieldHub.Host.Tests/RequestSequences/`, one JSON file per sequence with a description, the device and time of each step, the request, the recorded status and response, and the expected history of each field (versions, conflicts, trash). Every file there is replayed by an automated test, with the server clock following the recorded times.

The npm packages for the web interface and the end-to-end tests are one workspace. Install them once, from the repository root:

```
npm ci
```

Web interface, in a second terminal:

```
cd frontend
npm run dev
```

Open the address that Vite prints. The Vite dev server forwards API requests to the backend.

A published build includes the web interface. To publish without Node.js, for example when working only on the backend:

```
dotnet publish src/AgFieldHub.Host -p:SkipFrontendBuild=true
```

### Website

The website is not part of the npm workspace. In `website/`:

```
npm ci
npm run dev
```

The operator guide is in `website/src/content/docs/guide/`. Link to other pages by their file, for example `backups.md#windows`, so that the links also work on GitHub. A push to `main` that changes the website publishes it.

`npm run build` builds the website and checks its links. `npm run format` formats everything except the guide. CI does both checks for pull requests that change the website.

## Testing

The test levels are described in [ADR-0020](docs/adr/0020-test-strategy.md).

| What | Command |
|---|---|
| .NET tests, including the architecture check | `dotnet test` |
| Web interface unit and component tests | `npm test` |
| End-to-end tests | see below |

End-to-end tests run against the published host:

```
cd tests/e2e
npx playwright install chromium firefox webkit
npm run host:publish
npx playwright test --project "chromium-*"
```

On Linux, use `npx playwright install --with-deps` to also install the system libraries the browsers need. Without `--project`, the tests run in all browsers, at desktop width in English and at phone width in German ([ADR-0040](docs/adr/0040-fewer-combinations-in-end-to-end-tests.md)).

Integration, API and end-to-end tests that verify a requirement carry its id, for example `[Requirement("API-01")]` in .NET tests. Unit tests do not carry requirement ids.

After a small change, the tests of the changed part are usually enough, and all tests can wait until the change is finished:

| Changed | Checks |
|---|---|
| .NET code | `dotnet build`, then one test class: `dotnet test --no-build --filter-class "*ImportTests"` |
| Web interface | `npm run typecheck` and `npm run lint`, then the tests of one folder, in `frontend/`: `npx vitest run src/pages/fields` |
| A workflow in the browser | In `tests/e2e/`: `npm run host:publish`, then one file in one project: `npx playwright test fields.spec.ts --project=chromium-desktop-en` |

## Code style and checks

- C# follows [.editorconfig](.editorconfig) and the .NET analyzers. Run `dotnet format` before committing.
- TypeScript uses strict mode, [oxlint](https://oxc.rs/) with type information, and [Prettier](https://prettier.io/). From the repository root, run `npm run typecheck`, `npm run lint` and `npm run format`.
- A change of what is stored in the database comes with a migration, also if only the content of a stored document or the values of a stored enum change ([ADR-0015](docs/adr/0015-field-data-storage.md)). A test fails if it is missing.
- Warnings, including known vulnerabilities in NuGet packages, are treated as errors in CI.

CI runs on every pull request and on every push to `main`, except for pushes that only touch documentation. It runs in parallel:

- build, format check and all .NET tests, on Linux x64, Windows x64 and Linux ARM64;
- web interface checks, tests and build;
- the licence check of NuGet packages;
- end-to-end tests in Chromium, Firefox and WebKit.

## Dependencies

New dependencies must meet the licence policy in [ADR-0023](docs/adr/0023-dependency-licence-policy.md). The allowed licences are listed in [.config/allowed-licences.json](.config/allowed-licences.json), and approved exceptions with their reasons in [.config/licence-exceptions.json](.config/licence-exceptions.json). The checks are described in [ADR-0026](docs/adr/0026-licence-checks.md):

- npm packages are checked when the web interface is built (`npm run build` in `frontend/`).
- NuGet packages are checked by CI. To run the check locally:

  ```
  dotnet tool restore
  npm run licences:nuget
  ```

Development-only dependencies are not checked automatically. Check their licence when you add one.

## Translations

The web interface is available in English and German ([ADR-0010](docs/adr/0010-english-and-german-user-interface.md)). Every user-facing text must exist in both languages.

## Commits

- Keep commits small, with one logical change each.
- Write the subject line in the imperative mood, for example "Add field export", and explain the reason for the change in the body if it is not obvious.

## AI-assisted contributions

Contributions made with the help of AI tools are welcome. You are responsible for the result as if you had written it yourself: understand it, test it, and make sure it follows this document. Disclose the assistance with a `Co-Authored-By` line naming the tool in the commit message.
