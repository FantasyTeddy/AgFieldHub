# ADR-0023: Licence policy for dependencies

- Status: Accepted. The checks are superseded by [ADR-0026](0026-licence-checks.md).
- Date: 2026-11-15

## Context

[ADR-0009](0009-mit-licence.md) leaves the licence policy for third-party dependencies open. AgFieldHub is distributed as self-contained downloads and as a Docker image ([ADR-0011](0011-single-self-contained-application.md)), which include the dependencies of the backend and the bundled frontend. Some licences impose conditions on the whole program (for example GPL and AGPL), and some packages are not open source at all. Dependencies that are only used for development and testing are not distributed.

## Decision

- **Shipped dependencies** (NuGet packages of the program, npm packages bundled into the frontend, fonts and icons) may use only these licences:
  - MIT
  - Apache-2.0
  - BSD-2-Clause, BSD-3-Clause
  - ISC, 0BSD
  - Zlib
  - Unlicense, CC0-1.0
  - OFL-1.1, for fonts only

  Any other licence, including LGPL and MPL-2.0, requires an explicit exception.
- **Development-only dependencies** may use any licence except commercial, source-available or unknown licences.
- **Exceptions** are listed in a configuration file in the repository, each with a reason.
- **Checks:** CI checks the licences of NuGet and npm dependencies with Trivy.
- **Notices:** each release includes a generated `THIRD-PARTY-NOTICES.txt` with the licences and notices of all shipped dependencies, in the downloads and in the Docker image.

## Consequences

- A dependency with an unsuitable licence, including a transitive one, fails the build.
- Unusual licences are noticed and decided case by case.
- The release workflow must generate the third-party notices.
- Trivy's detection of NuGet licences and its separation of development-only npm packages are verified during project setup.
