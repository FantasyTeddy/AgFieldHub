# AgFieldHub Roadmap

- Status: Accepted (2026-11-15)
- Scope: first version (1.0)

This roadmap orders the work towards version 1.0 into milestones. The milestones follow the [requirements](requirements.md) and the [architecture](architecture.md). The roadmap has no dates: each milestone is complete when its done criterion is met.

The order puts the largest risk first: compatibility with existing AgOpenGPS installations is proven before anything else is built on top of it.

## Milestones

```
M0 ─► M1 ─► M2 ─┬─► M3 ─┐
                ├─► M4 ─┼─► M6 (1.0)
                └─► M5 ─┘
```

M3, M4 and M5 all build on M2. They are planned in this order, but parts of them can be developed in parallel.

### M0: Project setup

- **Goal:** an empty but complete project: the solution structure of [ADR-0014](adr/0014-component-structure.md), continuous integration, test frameworks, code style, contribution guidelines.
- **Done when:** the build, the tests and the architecture check run automatically on every change.
- **Requirements:** NFR-05, NFR-06, NFR-07.

### M1: Walking skeleton

- **Goal:** AgOpenGPS 6.8.6 synchronises fields with AgFieldHub.
  - Full uploads, the field list and downloads work through the AgShare-compatible API.
  - Every upload is stored as a version, with its original and derived state.
  - There is no conflict detection yet: the latest upload becomes the current version, and the history keeps all versions.
  - The admin account and a device key are created without a web interface (for example by configuration or command).
- **Done when:** a field created in AgOpenGPS 6.8.6 can be uploaded, and downloaded into a second AgOpenGPS installation. The first request sequences are recorded as test data.
- **Requirements:** API-01, API-02, API-03, API-04, API-08, API-10, VER-01, VER-02, VER-04, ACC-08.

### M2: Data safety

- **Goal:** the complete synchronisation logic of [ADR-0008](adr/0008-field-versioning-conflicts-and-deletion.md) and [ADR-0016](adr/0016-change-detection-and-combination.md):
  - possible bases of each device and graded flags ([ADR-0031](adr/0031-possible-bases-and-graded-flags.md));
  - per-part comparison with the shape tolerance;
  - conflicts;
  - change-only uploads and deletes from the AgOpenGPS `develop` branch;
  - the trash, and restoring by upload.
- **Done when:** all recorded request sequences of both client versions produce the expected history and conflicts.
- **Requirements:** API-05, API-06, API-07, API-09, API-11, VER-03, VER-08, CON-01, CON-02, CON-03, CON-04, DEL-02, DEL-04, NFR-02.

### M3: Web interface

- **Goal:** a farmer can use AgFieldHub through the web interface:
  - login, dashboard, fields with map and history;
  - restoring versions, resolving conflicts, the trash;
  - devices, with the set-up wizard and live confirmation;
  - account settings;
  - English and German.
- **Done when:** the end-to-end tests of the main workflows pass in both languages and at phone width.
- **Requirements:** VER-06, VER-07, CON-05, CON-06, DEL-01, DEL-03, DEV-01, DEV-02, DEV-03, DEV-04, DEV-05, UI-01 to UI-05, UI-07 to UI-09, LANG-01, LANG-02, LANG-03, ACC-04, NFR-08, NFR-09, NFR-10, NFR-13.

### M4: Operation

- **Goal:** others can install, run and maintain AgFieldHub:
  - backups and restore, upgrades;
  - the admin area: users, invitations, optional email, satellite imagery, legal pages, update check;
  - account deletion, log retention, the set-up code;
  - Docker image and downloads for Windows and Linux, with install and upgrade scripts;
  - HTTPS options and the operator documentation.
- **Done when:** a fresh installation on each supported platform can be set up, backed up, restored and upgraded by following the operator documentation.
- **Requirements:** ACC-01, ACC-02, ACC-03, ACC-05, ACC-06, ACC-07, ACC-09, ACC-10, OPS-01 to OPS-08, UI-06, NFR-01, NFR-04, NFR-11, NFR-12.

### M5: Import and export

- **Goal:** field data can be moved in and out of AgFieldHub: ISOXML (versions 3 and 4), GeoJSON, KML, and the complete export.
- **Done when:** ISOXML files exported by AgOpenGPS import correctly, and AgFieldHub's ISOXML exports import correctly into AgOpenGPS.
- **Requirements:** VER-05, IO-01 to IO-06.

### M6: Release 1.0

- **Goal:** AgFieldHub is ready for its first users.
  - The manual test checklist is carried out with AgOpenGPS 6.8.6 on Windows.
  - Performance is measured on a Raspberry Pi 4.
  - The project's own security review is done, and the documentation is complete.
- **Done when:** every acceptance criterion of every requirement is met, and version 1.0.0 is released.
- **Requirements:** NFR-03, and the final check of all others.

## Assigning requirements

Each requirement is assigned to the milestone in which it is completed. Earlier milestones may implement parts of it. For example, API keys are checked from M1 on, but the protection against guessing (NFR-10) is completed in M3.
