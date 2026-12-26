# AgOpenWeb: Overview for AgFieldHub

AgOpenWeb is the successor to AgOpenGPS. This document records what AgFieldHub needs to know about it. It is based only on the public AgOpenWeb repository (see [ADR-0002](../adr/0002-clean-room-implementation.md)).

Source: [AgOpenGPS-Official/AgOpenWeb](https://github.com/AgOpenGPS-Official/AgOpenWeb), commit `093320eb8054a73f82463df2013197fd076cca9f` (2026-11-14), Apache-2.0. The state of the AgShare client (section 3) was checked again on 2026-12-26, at commit `2160e3cfea06d350137c0bcdffb44a0973a70a68`.

Statements are verified against this source unless marked as an assumption.

## 1. Project status

- AgOpenWeb is a rewrite of AgOpenGPS. It uses a web user interface served by a .NET 10 host.
- It runs on Windows, macOS, Linux and Android, and on iOS by sideloading.
- It can run headless on an in-cab computer, with the user interface opened in a browser on the local network.
- It is in active development and available as a beta build.
- It was forked from AgValoniaGPS, which is now archived and marked as succeeded by AgOpenWeb.

## 2. Field storage

AgOpenWeb uses its own field format. The full specification is published in the repository as [`Docs/FIELD_FILE_FORMATS.md`](https://github.com/AgOpenGPS-Official/AgOpenWeb/blob/develop/Docs/FIELD_FILE_FORMATS.md). That document, not this summary, is the reference.

Summary:

- Each field is a folder under `Documents/AgOpenWeb/Fields/<field name>/`.
- `field.geojson` is the only required file. It holds the origin, boundaries, headland, tracks, flags, headland lines and background image placement. The format is GeoJSON in WGS84.
- Optional files include:
  - `field.origin`
  - `background.png`
  - `contours.geojson`
  - `recorded-paths.geojson`
  - `elevation.csv`
  - several JSON settings files
  - `jobs/<task>/`, which holds work sessions and coverage stored as tiles
- AgOpenWeb imports AgOpenGPS field files once, when it opens a folder, and then deletes them. It never writes AgOpenGPS formats.
- The specification states that there is no installed base of older AgOpenWeb builds, so only the current format is supported.

## 3. Cloud client

AgOpenWeb includes an AgShare client (`Shared/AgOpenWeb.Services/AgShare/`) with the same configuration as AgOpenGPS:

- server URL, defaulting to `https://agshare.agopengps.com`
- API key, sent as `Authorization: ApiKey <key>`
- 5-second request time limit

The client has been switched off by default since 2026-11-15 ([pull request 837](https://github.com/AgOpenGPS-Official/AgOpenWeb/pull/837)), while work concentrates on the foundation and navigation:

- Its controls are hidden and its commands and settings are refused, so AgOpenWeb sends no requests to an AgShare server.
- The code and existing settings are kept. The pull request describes this as temporary.
- For development, the environment variable `AGOPENWEB_FEATURES=agshare` switches the client on.

Compared with the AgOpenGPS client described in [../agopengps/agshare-protocol.md](../agopengps/agshare-protocol.md):

- It uses only the basic endpoints:
  - `GET /api/fields`
  - `GET /api/fields/{id}`
  - `PUT /api/fields/{id}`
  - `GET /api/fields/public`
- It does not use the incremental boundary and guidance-line endpoints.
- The upload payload adds `convergence` and `sourceId`.
- The field list response model adds `OuterBoundary` and `AreaHa`.

Like AgOpenGPS, it only transfers the outline and guidance lines.

## 4. Stated plans

The field format specification states that:

- the cloud service must be extended to carry a whole field in both directions, including jobs and coverage;
- AgOpenWeb's client "will be updated to send and receive the full field once AgShare's API for it exists";
- the simplest lossless server design is to store each uploaded field folder's files as they are, and parse them for display and search.

Assumption: the protocol for full-field transfer has not been published yet.

## 5. Open questions

- When the AgShare client in AgOpenWeb will be switched on again.
- What the full-field protocol will look like, and when it will appear in the AgOpenWeb client.
- Whether the AgOpenWeb client will keep a configurable server URL.
- How long AgOpenGPS will remain in use alongside AgOpenWeb.
