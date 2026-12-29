# ADR-0012: Built-in backups

- Status: Accepted
- Date: 2026-11-15

## Context

AgFieldHub stores field history that exists nowhere else. Devices hold only the current state of their fields. Many self-hosting operators do not have a backup routine, and copying the files of a running database can produce an unusable copy.

## Decision

- AgFieldHub creates backups itself, on a configurable schedule (daily by default), on demand from the admin area, and by command. (Amended 2026-12-29: the schedule is fixed, daily at 03:00.)
- A backup is a consistent snapshot. The database is copied with a mechanism that is safe while the application runs, and the stored files are copied afterwards. Because stored originals are never changed ([ADR-0005](0005-original-data-is-source-of-truth.md)), every file referenced by the database copy is guaranteed to exist.
- Backups are written to a configurable folder and pruned by a retention policy (for example 7 daily and 4 weekly backups). (Amended 2026-12-29: the folder is always `backups` in the data folder. With Docker, another folder can be mounted there.)
- A backup is always created before data is migrated to a new version ([ADR-0011](0011-single-self-contained-application.md)).
- The admin area shows when the last backup succeeded, and warns when backups fail or are too old.
- A documented command restores a backup into an empty installation.
- Copying backups to another location is the operator's responsibility. The operator documentation explains how.

## Consequences

- Operators get working backups without setting anything up.
- Restoring must be tested automatically: a test backs up an installation, restores it, and compares the result.
- Backups need disk space, which the retention policy limits.
- Uploading backups directly to remote storage is not part of the first version.
