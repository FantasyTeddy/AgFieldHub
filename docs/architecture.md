# AgFieldHub Architecture

- Status: Accepted (2026-11-15)

This document describes how AgFieldHub is built to meet the [requirements](requirements.md). Significant decisions are recorded as [ADRs](adr/); this document gives the overall picture and the details.

## 1. Components

AgFieldHub follows the ports-and-adapters style ([ADR-0014](adr/0014-component-structure.md)). All dependencies point towards the core.

```
                     ┌────────────────────────────┐
                     │ Host (ASP.NET Core)        │
                     │ configuration, wiring,     │
                     │ serves the web interface   │
                     └─────────────┬──────────────┘
          ┌────────────────────────┼─────────────────────────┐
          ▼                        ▼                         ▼
 ┌──────────────────┐   ┌──────────────────┐   ┌──────────────────────┐
 │ Connector:       │   │ Web API          │   │ Storage              │
 │ AgShare API      │   │ (for the web     │   │ EF Core + SQLite,    │
 │                  │   │  interface)      │   │ file store           │
 └────────┬─────────┘   └────────┬─────────┘   └──────────┬───────────┘
          ▼                      ▼                        ▼
 ┌────────────────────────────────────────────────────────────────────┐
 │ Core: domain model, operations, ports                              │
 └────────────────────────────────────────────────────────────────────┘
          ▲
 ┌────────┴────────────────────────────────────────────┐
 │ Formats: AgShare JSON | ISOXML | GeoJSON | KML       │
 └──────────────────────────────────────────────────────┘
```

| Project | Responsibility |
|---|---|
| `AgFieldHub.Core` | Domain model, operations (for example "store an upload", "resolve a conflict"), ports |
| `AgFieldHub.Formats.AgShareJson` | Reads and writes the AgShare request and response formats |
| `AgFieldHub.Formats.IsoXml` | Reads and writes ISOXML; the only user of the ISOXML library |
| `AgFieldHub.Formats.GeoJson` | Reads and writes GeoJSON |
| `AgFieldHub.Formats.Kml` | Writes KML |
| `AgFieldHub.Connectors.AgShare` | The AgShare-compatible HTTP API |
| `AgFieldHub.WebApi` | The API used by the web interface |
| `AgFieldHub.Storage` | Database (EF Core with SQLite) and file store |
| `AgFieldHub.Host` | The program: configuration, wiring, serving the web interface |
| `frontend/` | The web interface (React and TypeScript) |

When a version is stored, the core derives the domain model from the original data through a format reader, which it obtains through a port. Formats are therefore adapters, like storage and connectors.

## 2. Data model

Storage decisions are recorded in [ADR-0015](adr/0015-field-data-storage.md).

```
User ─┬─ Device
      │
      └─ Field ─┬─ Version 1 ─ Version 2 ─ Version 3 ...  (immutable)
                │      ├─ Original ──► file in the data folder
                │      └─ State (JSON: the domain model snapshot)
                ├─ Conflict
                └─ Device base (per device)

Activity log (for display)
```

### 2.1 Entities

| Entity | Main contents |
|---|---|
| User | Email, password hash, role, language, unit system, time of requested deletion |
| Device | User, name, key hash, created, last seen, revoked |
| Field | User, external id (client GUID), current version, public flag, trash state (when and by whom), copied values of the current version (name, centre point, outline) |
| Version | Field, number, predecessor, time, device or user, connector, kind, original, state, and for versions without an original the information needed to rebuild the state |
| Original | Content hash, size, format |
| Device base | Device, field, base version, the parts known from older versions, unconfirmed read (time and version) |
| Conflict | Field, the two variants, the common base version, the conflicting parts, resolution version |
| Activity | User, time, kind, field, version, device |

Administrative entities: invitations, password reset links, sessions, server settings, legal pages, backup runs.

All internal identifiers are time-ordered UUIDs (version 7).

### 2.2 Version kinds

| Kind | Created by | How the state is rebuilt |
|---|---|---|
| Upload | Full upload from a client | Format reader reads the original |
| Change | Change-only upload from a client | Format reader reads the original and applies it to the previous state. Requests without a body have no original; the change recorded in the version is applied ([ADR-0028](adr/0028-change-requests-without-a-body.md)) |
| Import | Import in the web interface | Format reader reads the original |
| Restore | User restores a version | Copy of the referenced version's state |
| Resolution | User resolves a conflict | Each part taken from the chosen variant |

### 2.3 Derived state

The derived state is a JSON document with the complete field content after the version: name, origin, boundary (outer ring and holes) and guidance lines. Each part can be compared on its own, which conflict detection requires. Parts that a format reader cannot interpret stay in the original and are not lost.

### 2.4 File store

Originals are stored in the data folder under the hash of their content (for example `originals/ab/cd/abcd…`). Files are written once and never changed or moved. Files that no version refers to any more are removed by a cleanup task (section 6.4).

## 3. Core algorithms

Decisions are recorded in [ADR-0016](adr/0016-change-detection-and-combination.md).

### 3.1 Processing a write request

Every write request from a client runs in one database transaction:

1. Authenticate the device by its API key.
2. Find the field by its external id within the user's fields. Create it if it does not exist; restore it if it is in the trash.
3. Determine the device's base state (section 3.2).
4. Let the format reader produce the state of the upload. A change-only request describes a change to what the device knows, so it is applied to the device's base state.
5. Compare the base state, the upload and the current version part by part (section 3.3).
6. If anything changed, store the original in the file store and create the new version, with its combination record (section 3.4). If parts conflict, open a conflict.
7. Update the device base, the activity log and the values copied to the field.

### 3.2 Device base

For each device and field, the server keeps what the device last knew (requirement CON-01, [ADR-0029](adr/0029-device-base-from-uploads-only.md)): a base version, the parts for which the device knows an older value, and at most one unconfirmed read ([ADR-0030](adr/0030-recognising-downloads.md)).

- **On a read:** if the device read the same field at most 30 seconds before and requested no field list since, the read is a download: the base version becomes the version read, and the device knows all its parts. Otherwise, the read becomes the unconfirmed read.
- **On a request for the field list:** the device's unconfirmed reads are discarded.
- **After any upload:** the base version is the version that resulted from the upload (or the current version, if nothing changed). For parts in which the current value was kept because only another device changed it (section 3.3), the device still holds its older value. For these parts, the device base keeps the version it knew them from.

The base state is the state of the base version, with these parts taken from the versions recorded for them. A device that has no base state for a field is treated as if its base were an empty field. For a change-only request from such a device, this applies to the parts the request changes: if the current version differs in such a part, including a deletion, it is a conflict. The device knows nothing of the other parts.

### 3.3 Comparison

For AgShare data, the parts are the name, the origin, the boundary, and each guidance line, identified by its name. Each part of the upload is compared with the same part in the base state and in the current version:

- Names are compared exactly.
- Geometries (origin, boundary rings, guidance lines) are converted to metres in a local plane and compared by shape: they are equal if their Hausdorff distance, measured with densification, is at most 1 cm. If the point lists already match point by point within 1 cm, the shape comparison is skipped.

The rules of requirement CON-02 decide, for each part, whether the uploaded value, the current value or a conflict results.

### 3.4 Combination record

A version created by an upload records which parts it takes from the upload. All other parts are taken from its predecessor, including parts that the upload left unchanged within the tolerance. Rebuilding the state follows this record instead of repeating the comparison.

If a part conflicts, the uploaded value becomes current (requirement CON-04), and a conflict record is opened with:

- the new version and the previous current version as the two variants,
- the base version,
- the conflicting parts.

### 3.5 Restore and resolution

- A restore creates a version whose state is a copy of the restored version's state, and records which version was restored.
- A resolution creates a version that takes each conflicting part from the variant the user chose, and records these choices. It closes the conflict.

Both are recorded in the activity log.

## 4. Web API

Decisions are recorded in [ADR-0017](adr/0017-web-api.md).

The web interface talks to the server through its own API, separate from the AgShare compatibility API:

| API | Path | Used by | Defined by |
|---|---|---|---|
| AgShare compatibility API | `/api/fields/...` | AgOpenGPS, AgOpenWeb | The clients (fixed) |
| Web API | `/app/api/...` | The web interface | AgFieldHub |

- The web API uses REST with JSON.
- The server describes the web API in OpenAPI format. The TypeScript types and request functions of the web interface are generated from this description during the build, so a change in the backend that the frontend does not follow fails the frontend build.
- The web API does not need to stay compatible with older web interfaces, because both are always shipped together.
- Pages that need fresh data (device connection confirmation, conflict banner, dashboard) ask the server again every few seconds (polling). There is no push connection.

## 5. Security

Decisions are recorded in [ADR-0018](adr/0018-authentication-and-secrets.md).

### 5.1 Web interface

- Login with email and password through ASP.NET Core Identity.
- After login, the browser holds an HTTP-only cookie that refers to a server-side session. Sessions last 30 days and are extended with each use.
- The server can end sessions: a password change ends the user's other sessions, and disabling a user ends all of theirs.
- Requests that change data are protected against cross-site request forgery by ASP.NET Core's built-in mechanisms.
- Passwords: at least 12 characters, no rules about character types, common passwords rejected. Stored with Identity's password hashing.
- Repeated failed logins are slowed down (Identity lockout and rate limiting, NFR-10).

### 5.2 Devices

- API keys have the form `AgFieldHub-<GUID>`, generated with a cryptographically secure random number generator.
- The key is shown in full once, when it is created (DEV-05). The server stores only its SHA-256 hash.
- Each API request is authenticated by hashing the key from the `Authorization` header and looking up the hash. Revoked keys are rejected with `401`.
- Repeated requests with invalid keys are slowed down (NFR-10).

### 5.3 Set-up

The first admin account is created as described in requirement ACC-01. The one-time set-up code is generated randomly at first start, accepted once, and then invalidated.

## 6. Operation

Decisions are recorded in [ADR-0019](adr/0019-configuration-backups-and-logging.md).

### 6.1 Data folder

```
data/
  agfieldhub.db        SQLite database
  originals/           original files, named by content hash
  keys/                keys that ASP.NET Core uses to protect cookies and links
  logs/                log files
  backups/             default backup destination (configurable)
  setup-code.txt       only until set-up is complete
```

The keys must be included in backups. Without them, sessions and open invitation and reset links become invalid after a restore.

### 6.2 Configuration

| Where | What |
|---|---|
| Configuration file and environment variables | Data folder, network address and port, certificate, admin details for automated set-up (ACC-01) |
| Admin area (stored in the database) | Registration, email, map provider, legal pages, log retention, update check, backup schedule, destination and retention |

### 6.3 Background tasks

These tasks run inside AgFieldHub. No external scheduler is needed.

| Task | When |
|---|---|
| Backup | On the configured schedule (daily by default), on demand, before migrations |
| Final account deletion | Daily, for accounts whose 7-day period has passed (ACC-09) |
| Log cleanup | Daily, according to the configured retention (NFR-12) |
| File cleanup | Daily (section 6.4) |
| Update check | Daily, unless switched off (OPS-06) |

### 6.4 Backups and file cleanup

A backup:

1. takes a consistent copy of the database with SQLite's online backup mechanism;
2. adds all original files, the keys and a description (AgFieldHub version, time, contents);
3. writes everything into one zip file in the backup destination;
4. deletes old backups according to the retention policy.

Original files are deleted only by the file cleanup task, which removes all files that no version refers to. Backups and the file cleanup share a lock, so they never run at the same time. Every file referenced by a backup's database copy is therefore included in that backup.

Restoring unpacks a backup into an empty data folder (OPS-04).

### 6.5 Logging

Logs are written to the console and, with Serilog, to rolling files in the data folder. Files older than the configured retention (1 to 30 days, default 7) are deleted.

## 7. Testing

Decisions are recorded in [ADR-0020](adr/0020-test-strategy.md).

| Level | Scope | Examples | Requirement ids |
|---|---|---|---|
| Unit | Core logic in isolation | Comparison rules (CON-02 table), shape comparison including densification | No |
| Integration | Components with real dependencies | Storage with SQLite, format readers with real files, backup and restore (NFR-01), upgrade from the previous release (OPS-05) | Yes |
| API | Whole server in memory, over HTTP | AgShare API with recorded request sequences (API-09), web API | Yes |
| End-to-end | Web interface in a real browser | Connecting a device, restoring, resolving a conflict; both languages; phone width | Yes |
| Manual (per release) | Real client and hardware | AgOpenGPS 6.8.6 on Windows; performance on a Raspberry Pi 4 (NFR-03) | Yes |

**Recorded request sequences** cover at least: first upload, upload without changes, upload after a download, an upload from a device that is behind, change-only uploads (`develop`), line deletion, and field deletion. They are recorded from real AgOpenGPS installations and stored as test data.

**Traceability:** every acceptance criterion in the requirements is covered by at least one test above the unit level. A report lists the requirements and the tests that cover them.
