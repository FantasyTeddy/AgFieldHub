# ADR-0027: Management commands and default data folder

- Status: Accepted
- Date: 2026-11-15

## Context

The walking skeleton (milestone M1) needs a user account and a device API key before the web interface exists. Later requirements also need commands on the server: resetting the admin password (ACC-06), creating a backup (OPS-03) and restoring one (OPS-04).

The data folder is set in the configuration file or by environment variables ([ADR-0019](0019-configuration-backups-and-logging.md)). AgFieldHub also needs a location when nothing is configured. It runs as a self-contained download unpacked anywhere, as a Docker container and as a service ([ADR-0011](0011-single-self-contained-application.md)).

Options considered for accounts and keys: commands of the program, configuration settings, and a temporary HTTP endpoint. For the default data folder: a folder next to the program, the platform's usual location, and no default.

## Decision

- **Management commands:** the AgFieldHub program accepts management commands on the command line. The first ones are:
  - `user add <email>...` creates one or more user accounts;
  - `device add <email> <name>` creates a device and prints its API key once.

  Later commands, such as resetting the admin password, backup and restore, use the same mechanism.
- **Default data folder:** if no data folder is configured, AgFieldHub uses a folder named `data` next to the program. The Docker image and the install scripts set the platform's usual location explicitly, for example `/data` in Docker.

## Consequences

- Accounts and keys can be created before the web interface exists, and the commands remain useful for automation and recovery.
- Commands run on the server itself, so they need access to the data folder but no network access or login.
- An unpacked download keeps all its data in one place, including on a USB disk or in a home folder.
- Operators who install AgFieldHub without the install scripts must make sure the program's folder is writable, or configure a data folder.
