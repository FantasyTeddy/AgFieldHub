# <img src="website/public/favicon.svg" width="36" height="36" alt="" align="top"> AgFieldHub

**Your AgOpenGPS fields, on your own server.**

AgFieldHub stores field data from [AgOpenGPS](https://github.com/AgOpenGPS-Official/AgOpenGPS) and synchronises it between your devices. It takes the place of AgShare and runs on your own computer or server. AgOpenGPS connects to it through its existing AgShare settings and does not need to be changed.

**[Website](https://fantasyteddy.github.io/AgFieldHub/)** | **[Guide](https://fantasyteddy.github.io/AgFieldHub/guide/)** | **[Releases](https://github.com/FantasyTeddy/AgFieldHub/releases)** | **[Report a problem](https://github.com/FantasyTeddy/AgFieldHub/issues/new?template=problem.yml)**

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="website/src/assets/pictures/overview-dark.webp">
  <img src="website/src/assets/pictures/overview.webp" alt="The overview of AgFieldHub: seven fields on a map, one of them in conflict, with devices and activity beside it">
</picture>

## What it does

- **Versions:** every change to a field is kept. You see on the map what changed, compare versions, and restore an earlier one.
- **Conflicts:** when two devices change the same part of a field, both versions are kept, and you choose which one to use.
- **Trash:** deleted fields can be restored.
- **Import:** field boundaries from shapefiles become fields that your devices can download.
- **Backups:** AgFieldHub makes one every day by itself.
- **Farms:** several people work with the same fields and devices, each with their own login. One server can have several farms.
- **Web interface:** for computer and phone, in light and dark colours, in English and German.

The [roadmap](docs/roadmap.md) shows what is planned next.

## Set it up

The guide leads from the download to the first connected AgOpenGPS:

| Your computer | Installation |
|---|---|
| Windows 10 or 11 | [Installer](https://fantasyteddy.github.io/AgFieldHub/guide/windows/) |
| Debian, Ubuntu, Raspberry Pi OS | [Package](https://fantasyteddy.github.io/AgFieldHub/guide/linux/) |
| Docker | [Compose file](https://fantasyteddy.github.io/AgFieldHub/guide/docker/) |
| Another Linux system, or just to try it | [Without installing](https://fantasyteddy.github.io/AgFieldHub/guide/without-installing/) |

AgFieldHub needs a 64-bit system, and no separate database or web server. A Raspberry Pi 4 with 2 GB of memory is enough.

## Development

AgFieldHub is written in C# (.NET) and TypeScript (React). [CONTRIBUTING.md](CONTRIBUTING.md) describes how to build, test and change it. The [documentation](docs/README.md) contains the [requirements](docs/requirements.md), the [architecture](docs/architecture.md), the [decisions](docs/adr/) and the [roadmap](docs/roadmap.md), and notes on the [AgShare client protocol](docs/agopengps/agshare-protocol.md) and the [AgOpenGPS field folder format](docs/agopengps/field-folder-format.md).

Please report vulnerabilities privately, as described in [SECURITY.md](SECURITY.md).

## Relationship to AgOpenGPS and AgShare

AgShare is the hosted service that AgOpenGPS uses to store and share fields. AgFieldHub is for users who want to run such a server themselves. It uses the same client protocol, but does not exchange data with AgShare.

AgFieldHub is an independent project. It is not affiliated with or endorsed by the AgOpenGPS project or the AgShare service. It is written from public sources only, mainly the AgOpenGPS source code; the AgShare server is not public and was not used ([ADR-0002](docs/adr/0002-clean-room-implementation.md)).

## Licence

[MIT](LICENSE). Map data in the picture: © [OpenStreetMap contributors](https://www.openstreetmap.org/copyright).
