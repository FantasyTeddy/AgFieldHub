# AgFieldHub Requirements

- Status: Accepted (2026-11-15)
- Scope: first version (v1)

## 1. Introduction

This document lists the functional and non-functional requirements for the first version of AgFieldHub. It is derived from the [Architecture Decision Records](adr/) and from decisions made during discovery.

AgFieldHub is a self-hostable, open-source server for storing, versioning and synchronising field data from AgOpenGPS. It works with the AgShare integration that AgOpenGPS already contains, so AgOpenGPS does not need to be changed.

Sharing a field by link is also planned before 1.0 ([roadmap](roadmap.md)). Its requirements are added here once its rules are agreed.

## 2. Conventions

Each requirement has:

- an **id**, made of an area prefix and a number (for example `API-03`);
- a **status** and **source**: *agreed* requirements are confirmed by the project owner and refer to an ADR or to a decision made during discovery. New requirements are added as *proposed* until they are confirmed;
- an **acceptance criterion** that describes how it is verified.

The term **device** means one installation of AgOpenGPS (or another client) that uses its own API key. The term **current version** means the version of a field that clients receive when they download it.

## 3. Users and roles

| Role | Description |
|---|---|
| Farmer | Primary user group for v1. Uses AgOpenGPS on one or more machines and the web interface to check, restore and export fields. |
| Admin | Operates the server: installs and upgrades it, manages accounts and backups. On a farm server, often the same person as the farmer. |

Farms with employees, contractors and community servers are later user groups. The design must not exclude them.

## 4. Functional requirements

### 4.1 Compatibility API (API)

The AgShare-compatible API is the only connector in v1 ([ADR-0007](adr/0007-agshare-compatible-api-as-first-connector.md)). The expected client behaviour is described in [agopengps/agshare-protocol.md](agopengps/agshare-protocol.md), which this section refers to as "the protocol document".

- **API-01: Authentication** (agreed; ADR-0007)
  - Every request is authenticated by the header `Authorization: ApiKey <key>`.
  - Requests with a missing, unknown or revoked key receive `401`.
  - Acceptance: the AgOpenGPS connection test reports success for a valid key and "invalid API key" for an invalid or revoked one.
- **API-02: Field list** (agreed; ADR-0007, ADR-0008; amended 2026-12-30)
  - `GET /api/fields` returns the user's fields that are not in the trash, and the fields shared with the user (SHR-03), in the format of `GetOwnFieldDto`.
  - Acceptance: the AgOpenGPS download dialog lists exactly these fields.
- **API-03: Field download** (agreed; ADR-0007, ADR-0008; amended 2026-12-30)
  - `GET /api/fields/{id}` returns the current version in the format of `GetFieldDto`.
  - It returns `404` for unknown fields, for fields of other users that are not shared with the user, and for fields in the trash.
  - Acceptance: a field downloaded into AgOpenGPS shows the boundary and guidance lines of the current version.
- **API-04: Full upload** (agreed; ADR-0007, ADR-0008)
  - `PUT /api/fields/{id}` creates a field or uploads a complete new state.
  - The result follows the rules in [section 4.3](#43-conflicts-con).
  - The request is never rejected because of a conflict.
  - Acceptance: an upload from AgOpenGPS is reported as successful and appears as a version in the web interface.
- **API-05: Incremental changes** (agreed; ADR-0007)
  - The server supports these requests:
    - `PATCH /api/fields/{id}/boundary`
    - `PUT /api/fields/{id}/ablines`
    - `DELETE /api/fields/{id}/ablines?name=`
  - Each one is applied to the current version according to [section 4.3](#43-conflicts-con).
  - For a field that does not exist or is in the trash, they return `404`, so the client falls back to a full upload.
  - Acceptance: the incremental uploads of the AgOpenGPS `develop` branch produce the same server state as full uploads of the same changes.
- **API-06: Field deletion** (agreed; ADR-0008; amended 2026-12-30)
  - `DELETE /api/fields/{id}` moves the field to the trash ([section 4.4](#44-deletion-and-trash-del)). For a field shared with the user, it only ends the share (SHR-05).
  - Acceptance: after deleting a field in AgOpenGPS `develop`, it no longer appears in the field list and can be restored in the web interface.
- **API-07: Public field search** (agreed; ADR-0008)
  - `GET /api/fields/public` returns `200` with an empty list.
  - Acceptance: an automated test.
- **API-08: Public flag** (agreed; ADR-0008, ADR-0032; amended 2026-11-16)
  - The `IsPublic` value sent by clients is stored and returned unchanged.
  - The value of a complete upload is applied only if the upload directly follows the device's read of the field, or creates the field: clients send `false` when that read fails.
  - Acceptance: an automated round-trip test.
- **API-09: Supported client versions** (agreed; protocol document section 10)
  - The server supports both the behaviour of AgOpenGPS release 6.8.6 (full uploads only) and that of the `develop` branch (incremental uploads and deletes).
  - Acceptance: automated tests that replay the request sequences of both versions, plus a manual test with AgOpenGPS 6.8.6.
- **API-10: JSON handling** (agreed; protocol document section 2)
  - Property names in requests are accepted regardless of capitalisation.
  - Responses use a format the clients can read.
  - Acceptance: tests with the request and response models of both client versions. The exact capitalisation and date format are confirmed against the real client (open question in the protocol document).
- **API-11: AgOpenWeb** (agreed; ADR-0007, discovery)
  - Requests from AgOpenWeb use the same endpoints and are accepted.
  - AgOpenWeb is not officially tested or documented in v1.
  - Acceptance: none in v1.

### 4.2 Fields and versions (VER)

- **VER-01: Field identity** (agreed; ADR-0008)
  - Each field has an internal id.
  - The id sent by a client is stored as an external id, scoped to the user. The same external id uploaded by another user creates a separate field of that user.
  - Acceptance: two users uploading the same external id get two independent fields.
- **VER-02: Versions** (agreed; ADR-0008)
  - Every write request that changes a field creates a new, immutable version.
  - A version records the device, the time, the connector and its predecessor.
  - Acceptance: the version history shows every change with this information. No operation modifies an existing version.
- **VER-03: Unchanged uploads** (agreed; ADR-0008)
  - A request that changes nothing (within the tolerance of CON-03) creates no version.
  - Acceptance: uploading the same field twice creates one version.
- **VER-04: Original data** (agreed; ADR-0005)
  - The data of every version is stored exactly as received.
  - All derived data can be rebuilt from the originals.
  - Acceptance:
    - the stored original is byte-identical to the received request body;
    - a test rebuilds all derived data and compares it with the existing derived data.
- **VER-05: Server-generated ids** (agreed; discovery; amended 2026-12-30: after 1.0)
  - Fields created on the server (for example by import) receive a server-generated external id, so clients can download them.
  - Acceptance: an imported field can be downloaded into AgOpenGPS, and its later uploads update the same field.
- **VER-06: Restore** (agreed; discovery)
  - The user can restore any earlier version. Restoring creates a new version.
  - The web interface states that a device receives the restored version only with its next download.
  - Acceptance: after restoring, the current version equals the restored one, and the history contains all previous versions.
- **VER-07: Possible duplicates** (agreed; ADR-0008)
  - Fields with the same name or overlapping boundaries are marked as possible duplicates in the web interface.
  - They are never merged automatically.
  - Acceptance: two fields uploaded with different ids and the same name are both kept and marked.
- **VER-08: Receipts** (agreed; ADR-0031, ADR-0032; amended 2026-11-16)
  - Every accepted write request is kept as a receipt: the device, the time, the original or the recorded change, and the resulting version, if any. This includes requests that change nothing. Rejected requests change nothing and leave no receipt.
  - Acceptance: an upload that changes nothing leaves a receipt with its original.

### 4.3 Conflicts (CON)

- **CON-01: Possible bases** (agreed; ADR-0008, ADR-0031, ADR-0032; amended 2026-11-16)
  - For each device and field, the server keeps what the device holds according to its last upload (after a change-only request, each earlier possibility with the change applied), and every version the device read since, including the read directly before a complete upload. These are the device's possible bases.
  - A device without possible bases is treated as having an empty field.
  - Acceptance:
    - a device that is behind keeps the changes of other devices: parts it did not change are kept, and parts it changed are taken with a notice or an attention entry where other devices changed them too;
    - previews, Download All and the public-flag check never let a device's later upload replace or ignore a change without a flag;
    - the simulation of AgOpenGPS devices and the example farms find no change that is replaced or ignored without a flag.
- **CON-02: Per-part comparison** (agreed; ADR-0008, ADR-0031; amended 2026-11-16)
  - An upload is compared part by part with the device's possible bases and the current version.
  - For AgShare data, the parts are the name, the origin, the boundary, and each guidance line, identified by its name.
  - The rules for a complete upload:

    | Uploaded value | Result | Without flag if | Otherwise |
    |---|---|---|---|
    | Equal to the current value | Unchanged | Always | – |
    | Equal to a possible base | Current value | All possible bases have this value | Attention entry (CON-06) |
    | Equal to no possible base | Uploaded value | All possible bases have the current value | Notice (CON-06) if a possible base has the current value, otherwise conflict |

  - If a device without possible bases uploads a field without a part that the current version has, the part stays, and an attention entry is recorded.
  - A change-only request sets the value of the part it names. If not all possible bases have the current value, this is a notice if a possible base has it, and a conflict otherwise.
  - A change-only request for a guidance line whose name several lines share changes nothing if one of them has the same geometry, and otherwise adds the line with a notice. It never removes another line. A line that directly follows a line of the same name from the same device is added, because the client sends every line of a changed name in a row; with a notice only if the name has a line the row has not sent (ADR-0033).
  - Deleting a part counts as changing it.
  - Acceptance: one automated test per rule, for both full and incremental uploads.
- **CON-03: Tolerance** (agreed; ADR-0008, ADR-0016; amended 2026-11-15)
  - Geometry is compared by shape with a tolerance, so that differences caused by a download and upload round trip do not count as changes.
  - Two geometries are equal if no point of either is more than 1 cm from the other.
  - Acceptance:
    - for fields created in AgOpenGPS, downloading a field into AgOpenGPS and uploading it unchanged creates no version and no conflict;
    - for fields from other sources, the first such round trip may create one version with the boundary as AgOpenGPS stores it, but never a conflict;
    - moving a boundary point by more than 1 cm creates a new version.
- **CON-04: Conflict handling** (agreed; ADR-0008)
  - A conflicting upload is accepted, and the field is marked as being in conflict.
  - The latest upload becomes the current version. The other variant remains available.
  - Acceptance: after a conflict, both variants can be viewed in the web interface, and a download returns the latest upload.
- **CON-05: Conflict resolution** (agreed; ADR-0008)
  - The user resolves a conflict per conflicting part, by choosing one variant for each.
  - Resolving creates a new version and removes the conflict marker. If every chosen value is already the current one, no version is created; the conflict is closed, and the activity log records the resolution.
  - Acceptance: a resolved field contains the chosen variant of each part, and the history contains both conflicting versions.
- **CON-06: Notices and attention entries** (agreed; ADR-0031)
  - A notice records that an upload replaced another device's change that the uploading device may have known. The upload is current; the other variant remains in the history.
  - An attention entry records that an upload's value was not applied because the device may have changed it back or may not know the current value. The current value stays.
  - Restoring a field from the trash by an upload (DEL-02) records a notice.
  - Notices and attention entries are recorded once per upload, with the parts concerned.
  - The web interface shows a short summary of open notices and attention entries on the overview, and the details on the field page. A notice can be confirmed, or the other variant restored. An attention entry can be applied, which creates a new version, or dismissed.
  - Each notice and attention entry is handled as a whole, with all its parts. "Confirm all" confirms all open notices and dismisses all open attention entries of a field, after a confirmation.
  - A part that a later version changes again is no longer restored or applied. An entry whose parts were all changed again closes by itself and stays closed.
  - A notice that guidance lines were added under a name other lines already have can only be confirmed; nothing was replaced, and the older lines are kept.
  - Acceptance:
    - an automated test per kind;
    - after applying an attention entry, the current version has the upload's value of each part not changed again since, and the history contains all versions.

### 4.4 Deletion and trash (DEL)

- **DEL-01: Trash** (agreed; ADR-0008)
  - Deleted fields are moved to a trash and can be restored in the web interface.
  - Acceptance: a deleted field appears in the trash and, after restoring, in the field list with its full history.
- **DEL-02: Restore by upload** (agreed; ADR-0008; amended 2026-12-30)
  - An upload from a device of the owner to a field in the trash restores it as a new version, with a notice (CON-06). For devices of others, see SHR-05.
  - The web interface shows which device deleted the field and which device restored it.
  - Acceptance: an automated test, and a manual test with two AgOpenGPS installations.
- **DEL-03: Permanent deletion** (agreed; ADR-0008)
  - Fields are removed permanently only in the web interface, after explicit confirmation, either individually or by emptying the trash.
  - The trash is never emptied automatically.
  - Acceptance: no API request removes data permanently.
- **DEL-04: Renaming** (agreed; ADR-0008)
  - The web interface does not offer renaming.
  - A name change sent by a client is accepted as a new version.
  - Acceptance: an automated test.

### 4.5 Devices (DEV)

- **DEV-01: Device management** (agreed; ADR-0008, discovery; amended 2026-12-29)
  - The user creates devices with a name. Each device has its own API key.
  - Devices can be renamed, and their keys revoked.
  - A device that never uploaded or deleted a field can be deleted. Any other device stays, because the history refers to it.
  - Acceptance: a revoked key is rejected with `401` (API-01), and so is the key of a deleted device. A device in the history cannot be deleted.
- **DEV-02: Connecting a device** (agreed; discovery)
  - When a device is created, the web interface shows the server address, the API key and instructions for AgOpenGPS.
  - It confirms the device's first successful contact live.
  - Acceptance: the AgOpenGPS connection test makes the confirmation appear without reloading the page.
- **DEV-03: Last seen** (agreed; discovery)
  - The web interface shows when each device last contacted the server.
  - Acceptance: the value updates after each request from the device.
- **DEV-04: One key per device** (agreed; ADR-0008)
  - The web interface recommends a separate key for each device.
  - Acceptance: the recommendation is part of the device set-up.
- **DEV-05: Key display** (agreed; discovery)
  - An API key is shown in full only once, when it is created.
  - A lost key is replaced by creating a new key for the device; the old key is revoked.
  - Acceptance: after leaving the creation page, the full key cannot be displayed again.
- **DEV-06: Last changes** (agreed; 2026-12-28; amended 2026-12-29)
  - The page of a device lists the ten fields that the device changed last. Each field appears once, with its shape and the last thing the device did to it, for example "Uploaded, version 3", and leads to its page.
  - On wide windows, from 1600 pixels, a map beside the page shows all fields. The fields that are not in this list are pale.
  - Acceptance: an upload of the device appears in its list, and not in the list of another device. Several uploads of a field appear as one entry.

### 4.6 Import and export (IO)

- **IO-01: ISOXML export** (agreed; discovery)
  - One or more fields are exported as a `TASKDATA` zip, containing the boundary, holes and guidance lines.
  - Version 4 is the default; version 3 can be selected.
  - Acceptance: AgOpenGPS imports the exported file with the same boundaries and guidance lines.
- **IO-02: ISOXML import** (agreed; discovery; amended 2026-12-30: after 1.0)
  - Each partfield in an ISOXML file becomes a new field. An import never overwrites an existing field.
  - The imported file is stored as the original.
  - Acceptance: a file exported by AgOpenGPS (version 3 and version 4) is imported with its boundaries and guidance lines.
- **IO-03: GeoJSON and KML export** (agreed; discovery)
  - Fields can be exported as GeoJSON and as KML.
  - Acceptance: the exported files open correctly in a common GIS application.
- **IO-04: GeoJSON import** (agreed; discovery; amended 2026-12-30: after 1.0)
  - Fields can be imported from GeoJSON.
  - Acceptance: a GeoJSON export of AgFieldHub imports into equivalent fields.
- **IO-05: Complete export** (agreed; discovery)
  - A user can export all their data, including all originals and all versions, as one zip file.
  - Acceptance: the zip contains every original stored for the user's fields.
- **IO-06: Conversion losses** (agreed; ADR-0005)
  - For each export format, the documentation states which information it cannot carry.
  - Acceptance: the statement exists for every format.

### 4.7 Web interface (UI)

- **UI-01: Navigation** (agreed; discovery; amended 2026-12-30)
  - The main navigation is Overview, Fields and Devices. On phones, it is a bar at the bottom of the screen.
  - The settings and, for admins, the administration are reached through the account menu, as are the guide on the website and the form for reporting problems on GitHub. Each opens as a window over the page and closes back to it; on phones, it fills the screen. Links, the back button and reloading work for them as for pages.
  - Export and the trash are reached from Fields.
  - Acceptance: review against this structure.
- **UI-02: Overview** (agreed; discovery; amended 2026-12-28)
  - The overview shows all fields on a map, and beside it:
    - what needs attention: open conflicts, possible duplicates and a short summary of open notices and attention entries (CON-06), or a message that everything is up to date;
    - recent activity;
    - the devices, with when each was last seen;
    - the number of fields.
  - For a new account, it shows the device set-up and a guide for moving from AgShare instead.
  - Acceptance: review against this list.
- **UI-03: Attention indicator** (agreed; discovery; changed in the M3 design pass; amended 2026-11-22)
  - A bell on every page counts and lists what needs attention: open conflicts, uploads to review and possible duplicates, and for admins problems of the server, such as failed or old backups. Each entry leads to where it is dealt with, and disappears once it is resolved; nothing is marked as read.
  - The overview lists the fields in conflict first, the field list shows them first and marks them, and the page of a field in conflict shows the conflict with a way to resolve it.
  - Acceptance: while a conflict is open, the bell's count on every page includes it, and the count is gone when nothing needs attention.
- **UI-04: Field list** (agreed; discovery)
  - Fields are shown as a list and on a map, with markers for conflicts, entries to check and possible duplicates.
  - Acceptance: review.
- **UI-05: Field detail** (agreed; discovery; amended 2026-12-29)
  - The field page shows the field on a map and its version history, with consecutive versions from the same device grouped into one upload.
  - It allows comparing a version with the current one, restoring, exporting and deleting, resolving conflicts, and handling notices and attention entries (CON-06).
  - What needs attention is in a card at the top of the map, on phones below the name of the field: one at a time, conflicts first, then uploads to check and possible duplicates. The map shows the version in use and, dashed, the other one.
  - Acceptance: review.
- **UI-06: Map** (agreed; ADR-0013, discovery; amended 2026-12-25)
  - Maps use OpenStreetMap.
  - Acceptance: the map works without any configuration.
- **UI-07: Phones** (agreed; discovery)
  - All functions are usable on a phone screen.
  - Supported browsers are the current versions of Chrome, Edge, Firefox and Safari, on desktop and on phones.
  - Acceptance: all workflows can be completed in each supported browser, including on a screen 360 pixels wide.
- **UI-08: In-app guidance** (agreed; ADR-0010, discovery)
  - Everything a farmer needs to know is explained in the interface itself, including:
    - the device set-up,
    - moving from AgShare,
    - what a restore and a conflict mean.
  - When the server cannot be reached, the page keeps what it shows and says so, with the time of the last answer. It loads again once the server is back. (Added 2026-12-28.)
  - There is no separate user manual in v1.
  - Acceptance: review of each workflow.
- **UI-09: Account settings** (agreed; discovery; amended 2026-12-30)
  - Users can change their name (SHR-04), email address, password, language and unit system (metric or imperial).
  - With email set up, a new email address must be confirmed with a link sent to it and the password of the account. Until then, the account keeps its present address. After the change, the old address is told by email.
  - Acceptance: review.

### 4.8 Accounts and administration (ACC)

- **ACC-01: First start** (agreed; discovery; amended 2026-11-22)
  - On first start, the admin account is created in the web interface.
  - A one-time set-up code is required, also on the server itself: behind a reverse proxy, every request may come from the server. The code is shown:
    - in the console,
    - in the log,
    - in a file in the data folder, which is deleted after set-up,
    - by the installer or package at the end of the installation.
  - Admin details can also be provided as environment variables.
  - Acceptance: tests for each path.
- **ACC-02: Registration** (agreed; discovery; amended 2026-11-22)
  - By default, accounts are created only by invitation.
  - Open registration can be enabled by the admin.
  - With email set up, a signed-up address must be confirmed with a link sent to it before the account can be used.
  - Acceptance: with the default setting, sign-up without an invitation is not possible. With email set up, a new account cannot log in until its address is confirmed.
- **ACC-03: Roles** (agreed; discovery; amended 2026-11-22)
  - The roles are admin and user.
  - Admins manage accounts, and have no view of other users' field data in the web interface. The admin area shows only the number of an account's fields and devices.
  - Acceptance: an admin cannot open another user's fields.
- **ACC-04: Login** (agreed; discovery, ADR-0018; amended 2026-11-15)
  - Users log in with their email address and password.
  - Passwords have at least 12 characters, with no rules about character types. Commonly used passwords are rejected.
  - A login session lasts 30 days and is extended with each use.
  - Acceptance:
    - passwords shorter than 12 characters and common passwords are rejected;
    - a session unused for 30 days requires a new login.
- **ACC-05: Invitations and password resets** (agreed; discovery)
  - If email is configured, invitations and password reset links are sent by email.
  - Otherwise, the admin generates them in the admin area, with a copy button and a QR code.
  - Acceptance: both paths work, with and without email configured.
- **ACC-06: Admin password recovery** (agreed; discovery)
  - A command on the server resets the admin's password.
  - Acceptance: an automated test.
- **ACC-07: Admin area** (agreed; discovery, ADR-0011, ADR-0012; amended 2026-12-25)
  - The admin area provides:
    - user management (invite, disable, reset password);
    - backup status and "back up now";
    - who can create an account, next to the invitations;
    - server settings (address, language, legal pages, email, log retention);
    - version information and the update notice.
  - The server language is the main language of an installation: for the operator's texts (ACC-10) when the visitor's language is not written, and for emails to people whose language is not known, such as invitations. It is pre-set to the language of the admin at set-up.
  - Acceptance: review.
- **ACC-08: Visibility** (agreed; ADR-0008; amended 2026-12-30)
  - Fields are private by default. Other users see a field only if it is shared with them (SHR).
  - The public flag from clients is honoured (API-08). There is no public field page in v1.
  - Acceptance: a new field is not public.
- **ACC-09: Account deletion** (agreed; discovery)
  - Users can delete their own account in the settings, after confirming their password. Admins can delete any account.
  - The account is locked immediately and deleted permanently, with all its fields, versions and devices, after 7 days. Until then, the user or an admin can cancel the deletion.
  - Data remaining in backups disappears as backups are rotated out. The operator documentation explains this.
  - Acceptance:
    - after 7 days, no data of the account remains outside backups;
    - a deletion cancelled within 7 days leaves all data intact.
- **ACC-10: Legal pages** (agreed; discovery; amended 2026-12-25)
  - In the admin area, the operator can enter the text of a privacy policy and of a legal notice. Each filled-in page is linked on all pages without login and, when logged in, in the account menu.
  - The operator can also enter a short welcome text for the login page, shown below the login form.
  - Each text can be entered in any of the languages of the web interface. Visitors whose language is missing see it in the server language (ACC-07), or else in English or the first language it is written in.
  - AgFieldHub provides a privacy policy template, in English and German, that describes the data AgFieldHub stores and processes. The operator adds their own details.
  - It also provides a short legal notice template, in English and German, that lists the usual details for the operator to complete.
  - Both pages are optional.
  - Acceptance:
    - a filled-in page is reachable from every page without logging in;
    - the privacy policy template matches the data actually stored (review at each release).

### 4.9 Operation (OPS)

- **OPS-01: Distribution** (agreed; ADR-0011, ADR-0035; amended 2026-12-25)
  - AgFieldHub is shipped as:
    - a Docker image for x86 and ARM;
    - an installer for Windows (x64 and ARM64) and a Debian package for Debian, Ubuntu and Raspberry Pi OS (x64 and ARM64), which install and upgrade it as a service;
    - self-contained downloads for Windows and Linux (x64 and ARM64), to run it without installing it.
  - Acceptance: installation succeeds on each platform with the documented steps.
- **OPS-02: Storage** (agreed; ADR-0011, ADR-0013)
  - AgFieldHub stores all data locally, in an SQLite database and a data folder.
  - Acceptance: a fresh installation needs no external database or storage service.
- **OPS-03: Backups** (agreed; ADR-0012; amended 2026-12-29)
  - Backups are created:
    - automatically, once a day,
    - on demand,
    - by command,
    - before each upgrade.
  - Each backup is a consistent snapshot, written to the folder `backups` in the data folder and pruned by a retention policy.
  - The admin area shows the last successful backup and warns about failures or old backups.
  - Acceptance: see NFR-01.
- **OPS-04: Restore** (agreed; ADR-0012)
  - A documented command restores a backup into an empty installation.
  - Acceptance: see NFR-01.
- **OPS-05: Upgrades** (agreed; ADR-0011)
  - On start, AgFieldHub detects whether its data needs migrating. If so, it backs up, migrates, and starts, or stops with a clear message if migration fails.
  - Downgrades are not supported.
  - Stored originals are never changed by a migration.
  - Acceptance: an upgrade test from the previous release, including tests of a failing migration and of an interrupted first start.
- **OPS-06: Update notice** (agreed; ADR-0011)
  - The admin area shows when a new release is available.
  - The check can be switched off. AgFieldHub never updates itself.
  - Acceptance: with the check switched off, AgFieldHub makes no request to the release server.
- **OPS-07: Network set-ups** (agreed; discovery)
  - AgFieldHub can be used over the internet with HTTPS, on a local network, and through a VPN.
  - **Automatic HTTPS:** the Docker set-up can optionally start Caddy, which obtains and renews a Let's Encrypt certificate for a configured domain (ADR-0035).
  - **Own certificate:** operators can provide their own certificate.
  - **Plain HTTP:** the web interface shows a warning that the API key is sent unencrypted.
  - Acceptance: AgOpenGPS connects successfully in each documented set-up.
- **OPS-08: Operator documentation** (agreed; ADR-0010, ADR-0011, ADR-0012, discovery)
  - English documentation covers:
    - installation and the network set-ups,
    - backups and off-site copies,
    - upgrades,
    - email configuration,
    - the fact that operators can technically read all stored data.
  - Acceptance: review.

### 4.10 Languages (LANG)

- **LANG-01: Languages** (agreed; ADR-0010)
  - The web interface is available in English and standard German.
  - Each user chooses their language.
  - Acceptance: every page can be used in both languages.
- **LANG-02: Completeness** (agreed; ADR-0010)
  - Every user-facing text exists in both languages.
  - Acceptance: an automated check fails if a text is missing in either language.
- **LANG-03: Formatting** (agreed; ADR-0010)
  - Dates, numbers and units are formatted according to the user's language and unit system.
  - Acceptance: review in both languages and both unit systems.

### 4.11 Sharing (SHR)

Fields can be shared with other accounts on the same server ([ADR-0038](adr/0038-sharing-between-accounts.md)). The **recipient** is the person a field is shared with.

- **SHR-01: Offering a field** (agreed; ADR-0038)
  - The owner shares a field with one person, by entering their email address.
  - The answer is the same whether or not an account with this address exists.
  - Acceptance: the answers for a known and an unknown address do not differ.
- **SHR-02: Accepting** (agreed; ADR-0038)
  - The recipient accepts or declines the offer in the web interface.
  - Acceptance: before the offer is accepted, the field is not in the field list of the recipient or their devices.
- **SHR-03: Editing** (agreed; ADR-0038)
  - The recipient's devices list, download and upload the field. Their uploads follow the same rules as those of the owner's devices ([section 4.3](#43-conflicts-con)).
  - The recipient sees the whole history, and can restore versions, resolve conflicts, and handle notices and attention entries.
  - Only the owner can move the field to the trash, delete it permanently or share it.
  - Acceptance:
    - the request sequences of two devices of one account give the same history and conflicts as with devices of the owner and a recipient;
    - a recipient cannot delete or share the owner's field.
- **SHR-04: Name for the recipient** (agreed; ADR-0038)
  - An account has a name. It is asked for at the latest when the user shares a field for the first time.
  - For the recipient, the field's name is followed by the owner's name, for example "Home (Miller)". The recipient can change the owner's name when accepting; after that, it stays the same for this share.
  - Acceptance: a recipient's device downloads and uploads the field, and the owner's field keeps its name.
- **SHR-05: Ending a share** (agreed; ADR-0038)
  - The owner and the recipient can end a share. If the recipient deletes the field, on a device or in the web interface, only the share ends.
  - If a device of the recipient uploads the field after that, it becomes a new field of the recipient. The same happens while the owner's field is in the trash; the upload does not restore it.
  - Acceptance: after each way of ending a share, the owner's field is unchanged, and a later upload from the recipient's device creates a field of the recipient.
- **SHR-06: Own copies** (agreed; ADR-0038)
  - A shared field has its own external id for each recipient. A copy that the recipient already has stays a separate field, and both are marked as possible duplicates (VER-07).
  - Acceptance: a recipient who already has a field with the owner's external id accepts the share, and has two separate fields.

## 5. Non-functional requirements

Several requirements in this document support data protection laws such as the GDPR and the Swiss Federal Act on Data Protection: data export (IO-05), account deletion (ACC-09), legal pages (ACC-10), and NFR-11 to NFR-13. The legal obligations lie with the operator of an installation. AgFieldHub makes it possible to meet them.

- **NFR-01: Backup and restore** (agreed; ADR-0012)
  - Acceptance: an automated test backs up an installation with fields, versions and conflicts, restores it into an empty installation, and finds all data identical.
- **NFR-02: No silent data loss** (agreed; ADR-0005, ADR-0008)
  - No request from a client and no action in the web interface makes stored data unrecoverable, except permanently deleting fields (DEL-03) and deleting an account (ACC-09).
  - Acceptance: the test suite covers every write path and checks that all previous versions remain available.
- **NFR-03: Response time** (agreed; ADR-0007, discovery)
  - In normal use, the server answers client requests well within the clients' 5-second time limit. Normal use means up to four devices, each with one upload and three downloads about every 10 seconds.
  - Not covered on an SD card: requests during a backup, and many uploads directly after one another. Single requests can then take longer than 5 seconds. The operator guide says so.
  - Acceptance: on a Raspberry Pi 4 with 2 GB of memory, holding 500 fields with 20 versions each, 95% of API requests in normal use are answered within 1 second, and none takes longer than 5 seconds.
- **NFR-04: Platforms** (agreed; ADR-0011, discovery)
  - AgFieldHub runs on Windows and Linux, on x64 and ARM64. The smallest supported Raspberry Pi is a Raspberry Pi 4 with 2 GB of memory.
  - Acceptance: the release tests run on each platform, including a Raspberry Pi 4 with 2 GB.
- **NFR-05: Clean-room implementation** (agreed; ADR-0002)
  - Contributions are based only on public sources.
  - Acceptance: review of contributions.
- **NFR-06: Architecture** (agreed; ADR-0006)
  - Connectors and format readers and writers depend on the domain model, never the other way round.
  - Acceptance: an automated check of project dependencies.
- **NFR-07: Platform currency** (agreed; ADR-0013)
  - AgFieldHub uses the newest major release of .NET.
  - Acceptance: review at each .NET release.
- **NFR-08: Secret storage** (agreed; discovery; amended 2026-11-22)
  - API keys and passwords are stored only as secure hashes.
  - Exception: secrets AgFieldHub must use itself, such as the password of the SMTP server, are stored encrypted with the data-protection keys in the data folder. They are never shown or sent back, and are as safe as the data folder and its backups.
  - Acceptance: the database contains no API key or user password in readable or decryptable form, and the SMTP password only encrypted.
- **NFR-09: Accessibility** (agreed; discovery)
  - The web interface has sufficient contrast and can be operated with a keyboard. No formal accessibility standard is targeted in v1.
  - Acceptance: review of each page.
- **NFR-10: Protection against guessing** (agreed; discovery)
  - Repeated failed logins and repeated requests with invalid API keys are slowed down. Requests with valid keys are not affected.
  - Acceptance: an automated test shows increasing delays after repeated failures.
- **NFR-11: Outgoing connections** (agreed; ADR-0011, discovery)
  - Apart from the optional update check and configured email, the server makes no outgoing connections.
  - The operator documentation states that map images are loaded by the user's browser from OpenStreetMap.
  - Acceptance: with the update check switched off and no email configured, the server makes no outgoing connections.
- **NFR-12: Log retention** (agreed; discovery; amended 2026-11-22)
  - Logs that contain IP addresses are deleted after a retention period that the operator can set between 1 and 30 days. The default is 7 days.
  - Logs are kept in one file per day and deleted by whole days: with 7 days, the files of today and the 6 days before are kept, so the oldest entries may be up to about a day older than the period before the daily run removes them (user's choice).
  - Acceptance: an automated test shows that the files of days before the configured period are removed, and that values outside 1 to 30 days are rejected.
- **NFR-13: No third-party resources** (agreed; discovery)
  - Fonts, icons and scripts are delivered by AgFieldHub itself and never loaded from other servers. Map images are the only exception (NFR-11).
  - Acceptance: with the map hidden, the web interface makes no requests to other servers.
- **NFR-14: Useful log** (agreed 2026-12-26)
  - At each start, the log shows the version, the operating system, the processor architecture and the kind of installation.
  - Requests of devices that are refused or fail are logged with time, method, path, status and reason, and the device if it is known. Repeated requests do not flood the log.
  - The log never contains API keys, coordinates or request bodies.
  - A normal first start gives no warning except that the set-up is missing.
  - Acceptance: automated tests for each point.

## 6. Not in v1

- Sharing fields with organisations or groups of users
- Notifications (for example email on conflicts)
- Two-factor authentication and single sign-on
- Merging duplicate fields
- Renaming fields in the web interface
- A public field page and public field search
- Transfer of complete fields (requires a client protocol that does not exist yet)
- Official support and documentation for AgOpenWeb
- A companion application for AgOpenGPS field folders
- Satellite imagery on maps
- Import of ISOXML and GeoJSON (VER-05, IO-02, IO-04)
- Shapefile import and export
- Import of KML
- ISOXML tasks, recorded work data, coverage and machine data
- Editing fields in the web interface
- Real-time data exchange between machines
- Integrations with proprietary platforms
- PostgreSQL and S3-compatible storage
- Automatic local HTTPS with a generated certificate authority
- Uploading backups directly to remote storage
- Linux packages other than the Debian package, and a package repository
- Languages other than English and German, and a translation platform
- A separate user manual
- Compliance with a formal accessibility standard (such as WCAG)

## 7. Assumptions

- Users can configure the server address and API key in AgOpenGPS (verified in the protocol document).
- AgOpenGPS rejects HTTPS certificates that Windows does not trust (to be tested).
- Field data per version is small (a few kilobytes for AgShare data).


