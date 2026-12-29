---
title: Commands
description: Commands of the program, and how to run them.
---

| Command | What it does |
|---|---|
| `status` | Says whether AgFieldHub is running and answers |
| `backup` | Makes a backup now |
| `restore <file>` | Restores a backup, see [Backups](backups.md#restoring-a-backup) |
| `user add <email>` | Creates a user account and shows its password |
| `user reset-password <email>` | Gives an account a new password and shows it |
| `device add <email> <name>` | Adds a device to an account and shows its key |
| `configure` | Changes the address, the data folder and the certificate |

`--help` after a command shows its options. How to run a command depends on the installation:

| Installation | Command |
|---|---|
| Windows | `& "C:\Program Files\AgFieldHub\AgFieldHub.Host.exe" status` as administrator |
| Debian package | `sudo agfieldhub status` |
| Docker | `docker compose exec agfieldhub AgFieldHub.Host status` |
| Without installing | `./AgFieldHub.Host status` in the folder of the program |

`configure` does not apply to Docker, where environment variables in the compose file take its place.
