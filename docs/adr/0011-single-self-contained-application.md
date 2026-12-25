# ADR-0011: Single self-contained application

- Status: Accepted. The install and upgrade scripts are superseded by [ADR-0035](0035-installers-and-https-with-docker.md).
- Date: 2026-11-15

## Context

AgFieldHub is designed for self-hosting ([ADR-0003](0003-self-hosting-first.md)). Likely operators range from farmers with a Windows office PC, a NAS or a Raspberry Pi, to clubs and dealers running a small cloud server. Many of them are not familiar with Docker or with running database servers. Docker on Windows requires additional components and, for larger companies, a paid licence.

The amount of data per installation is small. A field version from AgOpenGPS is a few kilobytes.

## Decision

- AgFieldHub runs as one self-contained program. By default it stores its data locally, in an embedded database and a data folder, and needs no separate database or storage server.
- It is distributed as:
  - a Docker image for x86 and ARM,
  - self-contained downloads for Windows and Linux (x64 and ARM64), with scripts to install and upgrade it as a service.
- The data layer is designed so that an external database and S3-compatible object storage can be added later for large installations. Which database is used by default is decided together with the technology stack.
- On start, AgFieldHub checks whether its data needs to be migrated to a new version. If so, it creates a backup ([ADR-0012](0012-built-in-backups.md)), migrates, and starts. If migration fails, it stops with a clear message. Downgrades are not supported; the pre-upgrade backup is restored instead. Stored originals are never changed by a migration ([ADR-0005](0005-original-data-is-source-of-truth.md)).
- AgFieldHub does not update itself. The admin area can show that a new version is available. This check can be switched off.

## Consequences

- Installation on Windows, Linux and Raspberry Pi does not require Docker.
- Backing up and moving an installation is simple, because all data is in one place.
- The technology stack must support self-contained builds for Windows, Linux, x64 and ARM64.
- Distribution by script is less convenient than an installer or package. A Windows installer is the first planned improvement after the first version.
- Large public installations may need the external database and storage options before they are practical.
