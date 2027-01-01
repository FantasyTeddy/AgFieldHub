# AgFieldHub Documentation

This folder contains the project documentation: what AgFieldHub must do, how it is built, and the decisions behind it. How to build and test the code is described in [CONTRIBUTING.md](../CONTRIBUTING.md).

The [guide](https://fantasyteddy.github.io/AgFieldHub/guide/) is on the website: using AgFieldHub, and for operators installing, network and HTTPS, backups, updates and administration. Its files are in [website/](../website/src/content/docs/guide/).

## Contents

- [requirements.md](requirements.md): Functional and non-functional requirements for the first version.
- [architecture.md](architecture.md): How AgFieldHub is built.
- [roadmap.md](roadmap.md): What is planned, in which order.
- [adr/](adr/): Architecture Decision Records. One file per significant decision.
- [agopengps/](agopengps/): Technical notes on AgOpenGPS: the AgShare client protocol and the field folder format.
- [agopenweb/](agopenweb/): Technical notes on AgOpenWeb, the successor to AgOpenGPS.

## Sources and clean-room policy

AgFieldHub is an independent implementation. Its knowledge of AgOpenGPS comes only from public sources: the AgOpenGPS source code (Apache-2.0), public documentation, and observed behaviour. Non-public source code, including the AgShare server, is not used. See [ADR-0002](adr/0002-clean-room-implementation.md).

Technical notes mark each statement as one of:

- **Verified:** confirmed against public source code or observed behaviour, with a reference.
- **Assumption:** believed to be true but not yet confirmed.
- **Open:** an unresolved question.
