# AgFieldHub

Open. Sync. Share.

AgFieldHub is an open-source server for managing, synchronising and backing up field data created with [AgOpenGPS](https://github.com/AgOpenGPS-Official/AgOpenGPS). It replaces AgShare and is designed to be self-hosted, so users keep control of their own data.

- AgOpenGPS connects to it through its existing AgShare settings. It does not need to be changed.
- Every upload is kept as a version. Earlier versions can be compared and restored.
- When two devices change the same part of a field, both versions are kept, and the user chooses in the web interface.
- It runs on Windows, on Linux (including a Raspberry Pi) and in Docker, and makes its own backups.
- The web interface is available in English and German.

## Status

AgFieldHub is under development towards version 1.0. There is no release yet. It has been tested with AgOpenGPS in the simulator, but not yet in daily use on a farm. Import and export of field data are not available yet.

## Documentation

- [Website](https://fantasyteddy.github.io/AgFieldHub/) with the [operator guide](https://fantasyteddy.github.io/AgFieldHub/guide/): installing, network and HTTPS, backups and updates
- [Roadmap](docs/roadmap.md)
- [Requirements](docs/requirements.md)
- [Architecture](docs/architecture.md)
- [Architecture Decision Records](docs/adr/)
- [AgShare client protocol](docs/agopengps/agshare-protocol.md)
- [AgOpenGPS field folder format](docs/agopengps/field-folder-format.md)

## Security

Please report vulnerabilities privately. [SECURITY.md](SECURITY.md) describes how.

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md) for how to build, test and change AgFieldHub.

## Licence

AgFieldHub is licensed under the [MIT licence](LICENSE).

## Relationship to AgOpenGPS and AgShare

AgShare is the hosted service that AgOpenGPS uses to store and share fields. AgFieldHub is for users who want to run such a server themselves. It uses the same client protocol, but does not exchange data with AgShare.

AgFieldHub is an independent project. It is not affiliated with or endorsed by the AgOpenGPS project or the AgShare service. It is written from public sources only, mainly the AgOpenGPS source code; the AgShare server is not public and was not used ([ADR-0002](docs/adr/0002-clean-room-implementation.md)).
