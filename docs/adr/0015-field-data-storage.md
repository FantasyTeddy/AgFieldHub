# ADR-0015: Field data storage

- Status: Accepted
- Date: 2026-11-15

## Context

Every field version consists of the original data as received ([ADR-0005](0005-original-data-is-source-of-truth.md)) and the derived state: a snapshot of the domain model (name, origin, boundary, guidance lines and, later, further parts) after that version. Versions are immutable. Their state is always written and read as a whole, for comparison ([ADR-0008](0008-field-versioning-conflicts-and-deletion.md)), for downloads and for display. SQLite has no built-in geometry types. Future clients such as AgOpenWeb will add new kinds of parts.

## Decision

- **Tables:** users, devices, fields, versions, device base versions, conflicts and the activity log are stored as ordinary database tables.
- **Derived state:** the derived state of a version is stored as a JSON document in a column of the version table. The field table additionally holds a few values copied from the current version (name, centre point, outline) for lists and maps. (Amended 2026-12-29: name and origin only.)
- **Originals:** originals are stored as files in the data folder, named by the hash of their content. Identical content is stored once. Files are only ever added, never changed. The database records each original's hash, size and format.
- **Versions without an original:** restores and conflict resolutions have no received original. Their version record stores the information needed to rebuild their state: the restored version, or the chosen variant of each part.
- **Rebuilding:** every state can be rebuilt from the version history alone:
  - uploads and imports: the format reader reads the original, together with the previous state for change-only uploads;
  - restores: the state of the referenced version is copied;
  - resolutions: each part is taken from the chosen variant.
- **Activity log:** events (uploads, downloads, deletions, restorations, conflicts arising and being resolved) are recorded in an activity log for display. Downloads are recorded only when a read counts as a download under requirement CON-01. The activity log is not used to rebuild states. (Amended 2026-12-29: downloads are not recorded, as a read does not tell whether the device stored the field; see [ADR-0031](0031-possible-bases-and-graded-flags.md).)
- **Conflicts:** each conflict is a separate record. A field can have several open conflicts, which are resolved one after another.
- **Identifiers:** internal identifiers are time-ordered UUIDs (version 7). Version numbers per field (1, 2, 3, ...) are used for display only.

## Consequences

- New kinds of parts do not change the database tables. (Amended 2026-12-29: they still need a migration, if only an empty one. An older version refuses a database with a migration it does not know, and a migration makes AgFieldHub create a backup before the update. Without one, neither would happen.)
- When the structure of the derived state changes, states can be rebuilt from the originals instead of being migrated. (Amended 2026-12-29: so far, only the check for this exists. The states a device sent are stored in the same form and would have to be converted as well.)
- Database queries into the parts of a field (for example spatial queries) are not possible. If they are needed later, they require additional columns or an external database with geometry support.
- The database stays small, because the original content lives in files.
- Because files are only added, a backup that copies the database before the files is always consistent ([ADR-0012](0012-built-in-backups.md)).
- How a rebuild reproduces parts that were combined automatically by the three-way comparison is defined together with the core algorithms.
