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

To be written.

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
