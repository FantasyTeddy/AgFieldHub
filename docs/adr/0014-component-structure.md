# ADR-0014: Component structure

- Status: Accepted. The install and upgrade scripts are superseded by [ADR-0035](0035-installers-and-https-with-docker.md).
- Date: 2026-11-15

## Context

[ADR-0006](0006-separate-protocols-and-formats-from-domain-model.md) separates connectors, format readers and writers, and the domain model. [ADR-0013](0013-technology-stack.md) requires the ISOXML library to be used only inside the ISOXML format reader and writer. These rules should be enforced by the build, not only by review. At the same time, the project is small and should not carry unnecessary structure.

Options considered:

- A single core project for the domain model and the application's operations, or separate domain and application projects.
- One project per format and per connector, or fewer projects with sub-folders and an automated architecture test.

## Decision

AgFieldHub follows the ports-and-adapters style (also known as hexagonal or Clean Architecture). All dependencies point towards the core.

- **Core** (`AgFieldHub.Core`) contains the domain model, the application's operations, and the interfaces (ports) it needs from outside, such as storage and format conversion. It references no other AgFieldHub project.
- **Adapters**, one project each:
  - one project per format (`AgFieldHub.Formats.AgShareJson`, `.IsoXml`, `.GeoJson`, `.Kml`);
  - one project per connector (`AgFieldHub.Connectors.AgShare`);
  - the API for the web interface (`AgFieldHub.WebApi`);
  - storage (`AgFieldHub.Storage`).
- **Host** (`AgFieldHub.Host`) is the program itself. It reads the configuration, connects the adapters to the core, and serves the web interface.
- The web interface is a React and TypeScript application in the same repository (`frontend/`). It is built into static files that the host serves.
- Repository layout:
  - `src/`: one folder per project;
  - `frontend/`;
  - `tests/`: one test project per project in `src/`, plus end-to-end tests;
  - `deploy/`: Docker files and install and upgrade scripts;
  - `docs/`.
- Patterns such as message dispatchers, separate command and query models, or a repository class per entity are not used by default. They are introduced only when a concrete need arises.

## Consequences

- The compiler prevents dependencies that violate ADR-0006. For example, the ISOXML library cannot be used outside the ISOXML project.
- Adding a format or connector means adding a project, without changing the core. (Amended 2026-12-29: as long as it brings no new kind of data. A new part of a field also changes the domain model, the comparison and the display.)
- The solution has around nine projects, plus their test projects.
- Domain model and operations share one project, so their separation relies on folder structure and review.
