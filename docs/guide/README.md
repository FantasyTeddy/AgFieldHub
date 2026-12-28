# Operator Guide

This guide is for the person who runs an AgFieldHub server: installing it, making it reachable, backing it up and keeping it up to date. No release has been published yet; the guide describes the first one.

## Contents

- [Installation](installation.md): Windows, Raspberry Pi, Debian and Ubuntu, Docker, or without installing.
- [Network and HTTPS](network.md): home network, VPN, a domain with HTTPS, reverse proxies and your own certificate.
- [Backups](backups.md): what is backed up, copies in another place, and restoring.
- [Updates](updates.md): installing a new version, and going back.
- [Administration](administration.md): email, accounts, forgotten passwords and data protection.
- [Troubleshooting](troubleshooting.md): what to check when something does not work.

How the server works inside is described in [architecture.md](../architecture.md).

## What you need

- A computer that runs whenever devices should synchronise: a Windows PC, a Raspberry Pi 4 with at least 2 GB of memory, or another computer or rented server with Linux. It needs a 64-bit system, x64 or ARM64.
- A network connection between this computer and your devices.
- A second place for copies of the backups, for example a USB drive.

On a Raspberry Pi with an SD card, a single upload can take too long for AgOpenGPS during the daily backup, or when many fields are uploaded directly after one another. See [An uploaded field does not arrive](troubleshooting.md#an-uploaded-field-does-not-arrive).

A separate database or web server is not needed. AgFieldHub stores everything in one data folder.

## Which installation to choose

| Your computer | Recommended |
|---|---|
| Windows 10 (version 1809 or later), Windows 11, Windows Server 2019 or later | [Windows installer](installation.md#windows) |
| Raspberry Pi OS (64-bit) or Debian, version 12 or later; Ubuntu 22.04 or later | [Debian package](installation.md#raspberry-pi-debian-and-ubuntu) |
| A server that already runs Docker, or one that is reached with a domain and HTTPS | [Docker](installation.md#docker) |
| Other Linux systems, or only a short trial | [Without installing](installation.md#without-installing) |
