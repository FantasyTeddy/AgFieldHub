# AgFieldHub Architecture

- Status: Draft (Phase 3, in progress)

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
| Version | Field, number, predecessor, time, device or user, connector, kind, original, state, and for restores and resolutions the information needed to rebuild the state |
| Original | Content hash, size, format |
| Device base | Device, field, base version, last unconfirmed read (time and version) |
| Conflict | Field, the two variants, the common base version, the conflicting parts, resolution version |
| Activity | User, time, kind, field, version, device |

Administrative entities: invitations, password reset links, sessions, server settings, legal pages, backup runs.

All internal identifiers are time-ordered UUIDs (version 7).

### 2.2 Version kinds

| Kind | Created by | How the state is rebuilt |
|---|---|---|
| Upload | Full upload from a client | Format reader reads the original |
| Change | Change-only upload from a client | Format reader reads the original and applies it to the previous state |
| Import | Import in the web interface | Format reader reads the original |
| Restore | User restores a version | Copy of the referenced version's state |
| Resolution | User resolves a conflict | Each part taken from the chosen variant |

### 2.3 Derived state

The derived state is a JSON document with the complete field content after the version: name, origin, boundary (outer ring and holes) and guidance lines. Each part can be compared on its own, which conflict detection requires. Parts that a format reader cannot interpret stay in the original and are not lost.

### 2.4 File store

Originals are stored in the data folder under the hash of their content (for example `originals/ab/cd/abcd…`). Files are written once and never changed or moved.

Open: when files of permanently deleted fields and accounts are removed, and how this is coordinated with running backups (see section 6).

## 3. Core algorithms

To be written.

## 4. Web API

To be written.

## 5. Security

To be written.

## 6. Operation

To be written.

## 7. Testing

To be written.
