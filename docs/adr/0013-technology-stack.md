# ADR-0013: Technology stack

- Status: Accepted
- Date: 2026-11-15

## Context

The technology stack must support the decisions made so far:

- self-contained builds for Windows and Linux on x64 and ARM64, as one program ([ADR-0011](0011-single-self-contained-application.md));
- an embedded database now, with an external database possible later;
- geometry processing for conflict detection ([ADR-0008](0008-field-versioning-conflicts-and-deletion.md));
- ISOXML, GeoJSON and KML import and export;
- a responsive, bilingual web interface with maps ([ADR-0010](0010-english-and-german-user-interface.md)).

AgOpenGPS and AgOpenWeb are written in C# on .NET, so many potential contributors know that platform.

Options considered for the backend: C# on .NET, Go, and TypeScript on Node.js. For the frontend: React, Vue or Svelte (each with TypeScript), and Blazor. For maps: Leaflet and MapLibre GL.

## Decision

- **Backend:** C# with ASP.NET Core.
- **.NET version:** always the newest major release of .NET, currently .NET 11. The project moves to each new major release when it appears, whether it is a long-term or a standard-term support release.
- **Data access:** Entity Framework Core. SQLite is the database in the first version. PostgreSQL can be added later through the same data model.
- **Geometry:** NetTopologySuite.
- **ISOXML:** the isoxml-dotnet library by dev4Agriculture (Apache-2.0), which AgOpenGPS also uses. It is only used inside the ISOXML format reader and writer ([ADR-0006](0006-separate-protocols-and-formats-from-domain-model.md)), so it can be replaced without affecting other components.
- **Frontend:** React with TypeScript, built into static files that the backend serves. There is no separate web server.
- **Maps:** Leaflet, with OpenStreetMap as the default background.

## Consequences

- One existing library covers ISOXML, which avoids implementing a large standard. The library has not reached version 1.0, so its interface may change between versions.
- Moving to each new .NET release means one upgrade per year. Each upgrade is small, and the project always uses a supported release. Since standard-term releases are supported for 24 months, there are about 12 months to move to the next release.
- Security fixes in .NET require a new AgFieldHub release, because the runtime is included in the self-contained builds.
- Contributors from the AgOpenGPS and AgOpenWeb projects can work on the backend in a familiar language.
- Self-contained .NET builds are larger than those of some other platforms (tens of megabytes). This is acceptable for the target hardware.
- Entity Framework Core needs a separate set of database migrations for each supported database. Adding PostgreSQL therefore adds ongoing maintenance.
- Two languages (C# and TypeScript) are used in the project.
- Blazor was not chosen because of its large initial download (WebAssembly) or its need for a constant connection (server mode), both of which are poor on mobile networks.
- Build tools, testing frameworks, CI and code style are decided during project setup.
