# ADR-0005: Original data is the source of truth

- Status: Accepted
- Date: 2026-11-14

## Context

AgFieldHub receives field data in several formats: AgShare JSON from AgOpenGPS and AgOpenWeb today, and complete field folders in the future. These formats change over time and contain data that AgFieldHub may not understand yet. A normalised domain model is needed for maps, search and comparison, but any translation into it can lose information.

## Decision

- Every field version stores the data exactly as it was received. Stored originals are never modified.
- The domain model is derived from the originals. It may be persisted for queries, but it can always be rebuilt from them.
- When data is delivered in a format other than its original, the conversion must state which information it cannot carry.

## Consequences

- Unknown files and properties are preserved without special handling.
- Improving a format reader only requires rebuilding the derived data.
- Storage grows with every version, so retention and deduplication must be addressed in the architecture.
- Requests that only describe a change (such as replacing a boundary) must be stored as received, together with the resulting complete state.
