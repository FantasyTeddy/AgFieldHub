# ADR-0019: Configuration, backup format, file cleanup and logging

- Status: Accepted
- Date: 2026-11-15

## Context

AgFieldHub is operated by people with very different technical skills ([ADR-0003](0003-self-hosting-first.md)). Backups must be consistent and easy to move off-site ([ADR-0012](0012-built-in-backups.md)). Original files are only added during normal operation, but permanently deleted fields and accounts leave files that are no longer referenced ([ADR-0015](0015-field-data-storage.md)). A backup copies the database before the files, so a file deleted between these two steps would be missing from the backup. Log files must be deleted after a configurable period (requirement NFR-12). ASP.NET Core cannot write log files on its own.

## Decision

- **Configuration:**
  - Settings needed to start the program (data folder, network address and port, certificate) come from a configuration file and environment variables.
  - All other settings (for example registration, email, map provider, legal pages, log retention, update check, backup schedule and destination) are stored in the database and changed in the admin area. (Amended 2026-12-29: the schedule and folder of the backups are fixed; see ADR-0012.)
- **Backup format:** each backup is a single zip file. It contains the database, all originals, the keys that ASP.NET Core uses to protect cookies and links, and a description (AgFieldHub version, time, contents).
- **File cleanup:**
  - Original files are never deleted directly when a field or account is deleted permanently.
  - A daily cleanup task removes all original files that no version refers to.
  - The cleanup task and backups never run at the same time.
- **Logging:** log files are written with Serilog (Apache-2.0), using rolling files that are deleted by age.

## Consequences

- Operators change most settings in the browser, without editing files or restarting.
- Docker and service installations configure startup through the usual mechanisms of each platform.
- A backup is one file that can be copied anywhere. Restoring it also restores sessions and open invitation links.
- Disk space of deleted data is freed within a day, not immediately.
- Backups stay consistent without coordinating every single deletion.
