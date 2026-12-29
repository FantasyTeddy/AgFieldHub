---
title: What you need
description: What you need to run an AgFieldHub server, and which installation to choose.
---

This guide is for the person who runs an AgFieldHub server: installing it, making it reachable, backing it up and keeping it up to date.

You need:

- A computer that runs whenever devices should synchronise: a Windows PC, a Raspberry Pi 4 with at least 2 GB of memory, or another computer or rented server with Linux. It needs a 64-bit system, x64 or ARM64.
- A network connection between this computer and your devices.

Optional but recommended: a second place for copies of the backups, for example a USB drive.

On a Raspberry Pi with an SD card, a single upload can take too long for AgOpenGPS during the daily backup, or when many fields are uploaded directly after one another. See [An uploaded field does not arrive](troubleshooting.md#an-uploaded-field-does-not-arrive).

A separate database or web server is not needed. AgFieldHub stores everything in one data folder.

## Which installation to choose

| Your computer | Recommended |
|---|---|
| Windows 10 (version 1809 or later), Windows 11, Windows Server 2019 or later | [Windows installer](windows.mdx) |
| Raspberry Pi OS (64-bit) or Debian, version 12 or later; Ubuntu 22.04 or later | [Debian package](linux.mdx) |
| A server that already runs Docker, or one that is reached with a domain and HTTPS | [Docker](docker.mdx) |
| Other Linux systems, or only a short trial | [Without installing](without-installing.mdx) |

Each page leads from the download to the first connected AgOpenGPS. Where a command or file name contains `<` and `>`, put your own value there; for `version`, the version you download, for example `1.2.3`.

How the server works inside is described in the [architecture](../../../../../docs/architecture.md).
