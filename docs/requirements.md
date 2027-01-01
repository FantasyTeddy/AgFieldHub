# AgFieldHub Requirements

- Status: Accepted (2026-11-15)
- Scope: first version (v1)

## 1. Introduction

This document lists the functional and non-functional requirements for the first version of AgFieldHub. It is derived from the [Architecture Decision Records](adr/) and from decisions made during discovery.

AgFieldHub is a self-hostable, open-source server for storing, versioning and synchronising field data from AgOpenGPS. It works with the AgShare integration that AgOpenGPS already contains, so AgOpenGPS does not need to be changed.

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

Within a farm, there are owners and members ([section 4.11](#411-farms-frm)). Contractors and community servers are later user groups. The design must not exclude them.

## 4. Functional requirements

### 4.1 Compatibility API (API)

The AgShare-compatible API is the only connector in v1 ([ADR-0007](adr/0007-agshare-compatible-api-as-first-connector.md)). The expected client behaviour is described in [agopengps/agshare-protocol.md](agopengps/agshare-protocol.md), which this section refers to as "the protocol document".

- **API-01: Authentication** (agreed; ADR-0007)
  - Every request is authenticated by the header `Authorization: ApiKey <key>`.
  - Requests with a missing, unknown or revoked key receive `401`.
  - Acceptance: the AgOpenGPS connection test reports success for a valid key and "invalid API key" for an invalid or revoked one.
- **API-02: Field list** (agreed; ADR-0007, ADR-0008; amended 2026-12-30)
  - `GET /api/fields` returns the fields of the device's farm that are not in the trash, in the format of `GetOwnFieldDto`.
  - Acceptance: the AgOpenGPS download dialog lists exactly these fields.
- **API-03: Field download** (agreed; ADR-0007, ADR-0008; amended 2026-12-30)
  - `GET /api/fields/{id}` returns the current version in the format of `GetFieldDto`.
  - It returns `404` for unknown fields, for fields of other farms, and for fields in the trash.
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
- **API-06: Field deletion** (agreed; ADR-0008)
  - `DELETE /api/fields/{id}` moves the field to the trash ([section 4.4](#44-deletion-and-trash-del)).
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

- **VER-01: Field identity** (agreed; ADR-0008, ADR-0038; amended 2026-12-30)
  - Each field has an internal id.
  - The id sent by a client is stored as an external id, scoped to the farm. The same external id uploaded by a device of another farm creates a separate field of that farm.
  - Acceptance: two farms uploading the same external id get two independent fields.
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
- **VER-05: Server-generated ids** (agreed; discovery; amended 2026-12-31: before 1.0, with the shapefile import)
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
- **DEL-02: Restore by upload** (agreed; ADR-0008)
  - An upload to a field in the trash restores it as a new version, with a notice (CON-06).
  - The web interface shows which device deleted the field and which device restored it.
  - Acceptance: an automated test, and a manual test with two AgOpenGPS installations.
- **DEL-03: Permanent deletion** (agreed; ADR-0008, ADR-0038; amended 2026-12-30)
  - Fields are removed permanently only in the web interface, after explicit confirmation, either individually or by emptying the trash. Only owners of the farm can do this.
  - The trash is never emptied automatically.
  - Acceptance: no API request removes data permanently.
- **DEL-04: Renaming** (agreed; ADR-0008)
  - The web interface does not offer renaming.
  - A name change sent by a client is accepted as a new version.
  - Acceptance: an automated test.

### 4.5 Devices (DEV)

- **DEV-01: Device management** (agreed; ADR-0008, ADR-0038, discovery; amended 2026-12-30)
  - The owners of a farm create and manage its devices. A device has a name. Each device has its own API key.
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
- **IO-04: GeoJSON import** (agreed; discovery; amended 2026-12-31: before 1.0)
  - Fields can be imported from GeoJSON.
  - Acceptance: a GeoJSON export of AgFieldHub imports into equivalent fields.
- **IO-05: Complete export** (agreed; discovery)
  - A user can export all their data, including all originals and all versions, as one zip file.
  - Acceptance: the zip contains every original stored for the user's fields.
- **IO-06: Conversion losses** (agreed; ADR-0005)
  - For each export format, the documentation states which information it cannot carry.
  - Acceptance: the statement exists for every format.
- **IO-07: Import** (proposed; ADR-0039)
  - Owners and members can import fields from a file. Nothing is stored before they confirm the import.
  - Before importing, the page shows the areas of the file in a list and on a map, beside the farm's fields. Each can be selected or left out in the list. A click on an area, on the map or in the list, highlights it in both and selects nothing. From the list, the map goes to an area that is out of view or too small to see.
  - The areas can be filtered by the values of columns. The filter, which also opens from the highlighted area, shows them as a table with all their values, the highlighted area first; each column can be filtered in its heading. Only areas that fit the filter are shown and imported. What was selected before stays selected when the filter is removed.
  - The list can be searched by names and values. The search changes nothing about what is imported; the map zooms to what it finds.
  - Areas that cannot be imported are listed with their row and the reason. The others can still be imported.
  - Imported areas become new fields with a server-generated id (VER-05). Existing fields never change.
  - Areas whose boundary or name a field of the farm already has are pointed out, come first and are not selected. An area that repeats a boundary of the same file follows the first one, and is not selected either. Only areas that fit the filter count for this, as a file can have the same fields for several years.
  - The file is kept as the original (VER-04). The history names the format, the file and the person.
  - Acceptance: after importing a file with several fields, each selected area is a new field that a device can download, the existing fields have no new version, and every state can be rebuilt from the original. A second import of the same file selects none of the fields that were imported.
- **IO-08: Names of imported fields** (proposed; ADR-0039)
  - The user puts the names of all areas together from the columns of the file and any text. Some values of each column are shown, of the areas that fit the filter. The resulting names appear in the list and on the map. Without this, the areas are numbered. Columns that have the same value for all areas are not offered.
  - Single names can be changed in the row of the highlighted area. They stay when the names are put together differently.
  - The page states that names cannot be changed after the import.
  - Names that occur more than once in an import get a number. Characters that Windows does not allow in folder names become a hyphen, as AgOpenGPS uses the name as the folder.
  - Acceptance: names from two columns with text in between appear in the list, on the map and in the imported fields.
- **IO-09: Shapefiles** (proposed; ADR-0039)
  - A shapefile is imported from a zip file that contains at least its `.shp`, `.dbf` and `.prj` files.
  - Each separate part of a shape becomes a field. Holes are kept. Parts smaller than 50 m² are not selected.
  - A file is refused with the reason if it cannot be read, a file is missing, it contains more than one shapefile or no areas, its coordinate system is not supported, or it is too large. The file can have up to 10 MB, 50 MB unpacked, and 500,000 boundary points; the number of fields is not limited.
  - The page states if the positions of the file can differ from those of a receiver by up to 2 m, as with NAD83 or ETRS89, and which corrections they fit.
  - Acceptance: fields in latitude and longitude, UTM, Lambert, Albers and Web Mercator are at most 1 cm from their true position.

### 4.7 Web interface (UI)

- **UI-01: Navigation** (agreed; discovery; amended 2026-12-30)
  - The main navigation is Overview, Fields and Devices. On phones, it is a bar at the bottom of the screen.
  - The settings and, for admins, the administration are reached through the account menu, as are the guide on the website and the form for reporting problems on GitHub. The farm and its members are reached in the menu of the farm's name (FRM-06). Each opens as a window over the page and closes back to it; on phones, it fills the screen. Links, the back button and reloading work for them as for pages.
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
- **UI-03: Attention indicator** (agreed; discovery; changed in the M3 design pass; amended 2026-12-30)
  - A bell on every page counts and lists what needs attention: open conflicts, uploads to review and possible duplicates, and for admins problems of the server, such as failed or old backups. It covers all farms of the user; with several farms, an entry names its farm. Each entry leads to where it is dealt with, and disappears once it is resolved; nothing is marked as read.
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
  - Users can change their name, email address, password, language and unit system (metric or imperial).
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
- **ACC-02: Registration** (agreed; discovery; amended 2026-12-30)
  - By default, accounts are created only by invitation, by an admin or by an owner of a farm (FRM-03).
  - Open registration can be enabled by the admin.
  - With email set up, a signed-up address must be confirmed with a link sent to it before the account can be used.
  - Acceptance: with the default setting, sign-up without an invitation is not possible. With email set up, an account created by signing up cannot log in until its address is confirmed.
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
  - Fields are visible only to the members of their farm.
  - The public flag from clients is honoured (API-08). There is no public field page in v1.
  - Acceptance: a new field is not public.
- **ACC-09: Account deletion** (agreed; discovery, ADR-0038; amended 2026-12-30)
  - Users can delete their own account in the settings, after confirming their password. Admins can delete any account.
  - The account is locked immediately and deleted permanently after 7 days, together with each farm that has no other member (FRM-05). Until then, the user or an admin can cancel the deletion.
  - Data remaining in backups disappears as backups are rotated out. The operator documentation explains this.
  - Acceptance:
    - after 7 days, no data of the account remains outside backups; what the person did in farms that remain is shown without their name;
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
- **OPS-04: Restore** (agreed; ADR-0012; amended 2026-12-30)
  - A documented command restores a backup into an empty installation.
  - Farms and accounts that are to be deleted are deleted 7 days after the restore, whatever their date was. Until then, the deletion can be cancelled.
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

### 4.11 Farms (FRM)

- **FRM-01: Farms** (agreed; ADR-0038)
  - Fields and devices belong to a farm. An account can be a member of several farms.
  - A new account gets a farm of its own, unless it is created with an invitation to a farm. Every user can create further farms, up to 50 that they own.
  - These farms are called "My farm", in the language of the person. Owners can rename a farm. The first invitation to a farm that still has this name asks for another one.
  - The devices of a farm work as long as one of its members has an active account.
  - Acceptance:
    - an account created with an invitation to a farm sees only that farm, until the user creates another one;
    - all members of a farm see the same fields and devices, and nobody else does;
    - with two members, the devices keep working while the account of one is disabled, and are refused while both are;
    - after an upgrade from 0.9, every account has its fields, devices and history as before, and its devices work with their existing keys.
- **FRM-02: Roles** (agreed; ADR-0038; amended 2026-12-30)
  - Members see all fields and their history, restore versions, resolve conflicts, handle notices and attention entries, move fields to the trash and restore them.
  - Owners can also delete fields permanently, manage devices and their keys, and invite members, remove them and change their role. A farm can have several owners. The last one who can log in, whose account is neither disabled nor to be deleted, cannot leave or give up the role. An admin can still disable the account of the last owner. The dialog says that nobody can then manage the members and devices.
  - Changes to the farm itself are not recorded: who invited or removed a member, changed a role, managed a device or deleted a field permanently.
  - Acceptance: an automated test for each right, for both roles and for a person who is not a member.
- **FRM-03: Inviting members** (agreed; ADR-0038)
  - An owner invites a person by email address. The invitation is sent or shown as in ACC-05.
  - The person joins with their account, or creates one with the invitation. The admin can switch off that owners bring in people without an account.
  - Acceptance: both ways work. With the setting switched off, a person without an account cannot join.
- **FRM-04: Leaving** (agreed; ADR-0038)
  - When a member leaves or is removed, the farm keeps its fields, devices and history.
  - Acceptance: the person no longer sees the farm, and nothing in the farm has changed.
- **FRM-05: Deleting an account** (agreed; ADR-0038; amended 2026-12-30)
  - If the last owner who can log in (FRM-02) of a farm with other members deletes their account, they choose a new owner or delete the farm too. A dialog lists what happens to each of their farms. A farm without other members is deleted with the account.
  - Cancelling the deletion of the account also keeps the farms that were deleted with it. A new owner keeps the role.
  - If an admin deletes the account of the only owner, the person who joined first, of those who can log in, becomes an owner when the account is deleted for good, unless the farm has another owner by then.
  - The history of a farm that remains shows "Deleted account" for what the person did.
  - Acceptance: an automated test for each case.
- **FRM-06: Farms in the web interface** (agreed; amended 2026-12-30)
  - The web interface shows one farm at a time. The name of the open farm is in the header, below that of AgFieldHub. In its menu, the user changes the farm, opens its window and creates another farm. The menu shows which farms have conflicts.
  - The menu is at the same place for a user with one farm and with several.
  - Members see the window without what only owners can do.
  - Acceptance: with two farms, a conflict in the farm that is not open is counted by the bell, and its entry opens the field in the right farm.
- **FRM-07: Names of people** (agreed; 2026-12-30)
  - Every account has a name. It is required when an account is created in the web interface: at set-up, at sign-up and with an invitation. Any text of a reasonable length is accepted.
  - An account without a name, from version 0.9 or created by configuration or command, is asked for it the next time the person opens the web interface, before anything else. Until then, others see its email address. Its devices are not affected.
  - The members of a farm and its history are shown with these names. The list of members also shows the email addresses, to all members.
  - Acceptance:
    - a version restored by a member shows the member's name to the other members;
    - no account can be created in the web interface without a name;
    - after an upgrade from 0.9, a person is asked for the name once, and the devices keep working before that.
- **FRM-08: Deleting a farm** (agreed; ADR-0038; amended 2026-12-30)
  - An owner can delete a farm, after explicit confirmation. It is locked immediately, its devices are refused, and it is deleted permanently after 7 days with its fields, devices and history. Until then, an owner can cancel the deletion.
  - During these 7 days, the farm stays in the menu of all members. Its page shows who deleted it, when it will be gone and who can cancel this. Nothing else in it can be opened.
  - With email set up, all other members get an email when an owner deletes a farm.
  - Acceptance:
    - after 7 days, no data of the farm remains outside backups, and its members keep their accounts and other farms;
    - a deletion cancelled within 7 days leaves all data intact, and the devices work again with their keys.

## 5. Non-functional requirements

Several requirements in this document support data protection laws such as the GDPR and the Swiss Federal Act on Data Protection: data export (IO-05), account deletion (ACC-09), legal pages (ACC-10), and NFR-11 to NFR-13. The legal obligations lie with the operator of an installation. AgFieldHub makes it possible to meet them.

- **NFR-01: Backup and restore** (agreed; ADR-0012)
  - Acceptance: an automated test backs up an installation with fields, versions and conflicts, restores it into an empty installation, and finds all data identical.
- **NFR-02: No silent data loss** (agreed; ADR-0005, ADR-0008)
  - No request from a client and no action in the web interface makes stored data unrecoverable, except permanently deleting fields (DEL-03), deleting an account (ACC-09) and deleting a farm (FRM-08).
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

- Groups of farms that share all their fields
- Moving fields and devices between farms
- Notifications (for example email on conflicts)
- Two-factor authentication and single sign-on
- Merging duplicate fields
- Renaming fields in the web interface
- A public field page and public field search
- Transfer of complete fields (requires a client protocol that does not exist yet)
- Official support and documentation for AgOpenWeb
- A companion application for AgOpenGPS field folders
- Satellite imagery on maps
- Import of ISOXML (IO-02)
- Shapefile export
- Sharing fields with other farms, and by link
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


