# ADR-0021: Development tooling

- Status: Accepted. The TypeScript linter is superseded by [ADR-0024](0024-oxlint-instead-of-eslint.md), the continuous integration section by [ADR-0025](0025-revised-ci-and-tooling.md).
- Date: 2026-11-15

## Context

[ADR-0013](0013-technology-stack.md) leaves build tools, test frameworks, continuous integration and code style to project setup. [ADR-0020](0020-test-strategy.md) defines the test levels, and requirement NFR-06 requires an automated check of project dependencies. The GitHub repository is private until version 1.0, and GitHub Actions minutes for private repositories are limited. Windows and ARM runners use them faster than Linux x64 runners.

## Decision

### Backend tests

- C# tests use xUnit v3 with its built-in assertions.
- No assertion library is used. FluentAssertions is avoided because of its commercial licence since version 8.
- No mocking library is used. Tests use hand-written fakes of the ports.

### Frontend build

- The frontend is built with Vite.
- npm is the package manager. `package-lock.json` is committed, and CI installs with `npm ci`.
- The newest Node.js LTS release is used (currently Node 26). The version is pinned in `.nvmrc` and in `engines` in `package.json`.
- During development, the Vite dev server forwards `/api` and `/app/api` to the backend.
- For a release, the frontend build output is copied into the host's `wwwroot` by an MSBuild step. A build property skips the frontend, so the backend can be built without Node.js.
- The generator for the web API client ([ADR-0017](0017-web-api.md)) is chosen when the web API is implemented.

### Frontend tests

- Unit and component tests use Vitest with React Testing Library and jsdom, in `frontend/`.
- End-to-end tests of the web interface use Playwright for TypeScript, in `tests/e2e/`.
  - They run against the built host, started with an empty data folder.
  - Browsers, languages and phone width are defined as Playwright projects.
  - Where a workflow needs a device, the test sends the AgShare requests itself.

### Code style

- C#:
  - `.editorconfig`;
  - the built-in .NET analyzers at `latest-recommended`;
  - nullable reference types;
  - `dotnet format --verify-no-changes` in CI;
  - warnings are treated as errors in CI only.
- TypeScript:
  - strict mode;
  - ESLint with typescript-eslint, react-hooks and jsx-a11y;
  - Prettier.
- No git hooks are used. CI enforces the checks.

### Architecture check

- The dependency rules of [ADR-0014](0014-component-structure.md) are checked with ArchUnitNET, in `tests/AgFieldHub.ArchitectureTests`. The tests carry requirement id NFR-06.
- The rules:
  - `Core` depends on no other AgFieldHub project, and not on ASP.NET Core, Entity Framework Core or the ISOXML library.
  - Formats, connectors, `WebApi` and `Storage` depend only on `Core`.
  - The ISOXML library is used only in `Formats.IsoXml`.
  - Entity Framework Core is used only in `Storage` and `Host`.
  - `Host` may depend on all projects.

### Continuous integration

- CI runs on GitHub Actions.
- The main workflow runs on every push to `main` and on every pull request, in one Linux x64 job:
  - build and format check;
  - all C# tests, including the architecture check;
  - frontend type check, linting, formatting check, tests and build;
  - the dependency licence check ([ADR-0023](0023-dependency-licence-policy.md));
  - end-to-end tests in Chromium, at desktop and phone width, in both languages.
- A newer run for the same branch cancels an older one. Changes that only touch documentation or Markdown files do not start the main workflow.
- An extended workflow runs weekly, on demand and before each release:
  - build and tests on Windows x64 and Linux ARM64;
  - end-to-end tests in Chromium, Firefox and WebKit.
- Dependabot proposes updates weekly, grouped per ecosystem (NuGet, npm, GitHub Actions). Third-party actions are pinned to commit hashes.
- The release workflow is set up together with the distribution packages.
- Changes are committed directly to `main` until there are outside contributors.

## Consequences

- Most tools are the common choice for their ecosystem, which keeps the project familiar to contributors.
- Problems specific to Windows or ARM64 are found within a week, not on every change.
- Safari is covered through WebKit on Linux. No macOS runner is needed.
- After the repository becomes public, the extended workflow can run more often at no cost.
- Whether ArchUnitNET integrates with xUnit v3 is verified during project setup.
