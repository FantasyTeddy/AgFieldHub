# AgFieldHub Architecture

- Status: Accepted (2026-11-15)

This document describes how AgFieldHub is built to meet the [requirements](requirements.md). Significant decisions are recorded as [ADRs](adr/); this document gives the overall picture and the details.

## 1. Components

AgFieldHub follows the ports-and-adapters style ([ADR-0014](adr/0014-component-structure.md)). All dependencies point towards the core.

```
                     ┌────────────────────────────┐
                     │ Host (ASP.NET Core)        │
                     │ configuration, wiring,     │
                     │ serves the web interface   │
                     └─────────────┬──────────────┘
          ┌────────────────────────┼─────────────────────────┐
          ▼                        ▼                         ▼
 ┌──────────────────┐   ┌──────────────────┐   ┌──────────────────────┐
 │ Connector:       │   │ Web API          │   │ Storage              │
 │ AgShare API      │   │ (for the web     │   │ EF Core + SQLite,    │
 │                  │   │  interface)      │   │ file store           │
 └────────┬─────────┘   └────────┬─────────┘   └──────────┬───────────┘
          ▼                      ▼                        ▼
 ┌────────────────────────────────────────────────────────────────────┐
 │ Core: domain model, operations, ports                              │
 └────────────────────────────────────────────────────────────────────┘
          ▲
 ┌────────┴────────────────────────────────────────────┐
 │ Formats: AgShare JSON | ISOXML | GeoJSON | KML       │
 └──────────────────────────────────────────────────────┘
```

| Project | Responsibility |
|---|---|
| `AgFieldHub.Core` | Domain model, operations (for example "store an upload", "resolve a conflict"), ports |
| `AgFieldHub.Formats.AgShareJson` | Reads and writes the AgShare request and response formats |
| `AgFieldHub.Formats.IsoXml` | Reads and writes ISOXML; the only user of the ISOXML library |
| `AgFieldHub.Formats.GeoJson` | Reads and writes GeoJSON |
| `AgFieldHub.Formats.Kml` | Writes KML |
| `AgFieldHub.Connectors.AgShare` | The AgShare-compatible HTTP API |
| `AgFieldHub.WebApi` | The API used by the web interface |
| `AgFieldHub.Storage` | Database (EF Core with SQLite) and file store |
| `AgFieldHub.Host` | The program: configuration, wiring, serving the web interface |
| `frontend/` | The web interface (React and TypeScript) |

The projects for ISOXML, GeoJSON and KML are still empty: export and import are planned ([roadmap](roadmap.md)).

When a version is stored, the core derives the domain model from the original data through a format reader, which it obtains through a port. Formats are therefore adapters, like storage and connectors.

## 2. Data model

Storage decisions are recorded in [ADR-0015](adr/0015-field-data-storage.md), farms in [ADR-0038](adr/0038-farms.md).

```
User ── Farm member ── Farm

Farm ─┬─ Device
      │
      └─ Field ─┬─ Version 1 ─ Version 2 ─ Version 3 ...  (immutable)
                │      ├─ Original ──► file in the data folder
                │      └─ State (JSON: the domain model snapshot)
                ├─ Conflict
                └─ Device base (per device)

Activity log (for display)
```

### 2.1 Entities

| Entity | Main contents |
|---|---|
| User | Name (empty until the person enters it), email, password hash, role, language, unit system, time of requested deletion |
| Farm | Name (empty until an owner gives one), created; when it is to be deleted: the date, by whom, and whether together with their account |
| Farm member | Farm, user, role in the farm (member or owner), joined |
| Farm invitation | Farm, email address, role in the farm, token hash, created (when and by whom), expiry |
| Device | Farm, name, key hash, created, last seen, revoked |
| Field | Farm, external id (client GUID), current version, public flag, trash state (when and by whom), copied values of the current version (name, origin) |
| Version | Field, number, predecessor, time, device or user, connector, kind, original, state, and for versions without an original the information needed to rebuild the state |
| Original | Content hash, size, format |
| Device base | Device, field, the states the device holds according to its uploads, the versions it read since |
| Receipt | Field, device, time, original or recorded change, resulting version, the parts with a notice or an attention entry and their handling |
| Conflict | Field, the two variants, the receipt of the conflicting upload, the conflicting parts, resolution version |
| Activity | Farm, time, kind, field, version, device or user |

Administrative entities: invitations, password reset links, sessions, server settings, the operator's texts, backup runs.

The operator's texts (ACC-10) are the privacy policy, the legal notice and the welcome text of the login page, each in any of the languages of the web interface. They are Markdown: the web interface shows them without interpreting HTML and without loading pictures. A visitor sees a text in their own language or, if it is not written in it, in the server language, in English, or in the first language it is written in.

The server language is a server setting. Emails to people whose language is not known, such as invitations, use it too; the web interface does not. At set-up, it is the first language of the admin's browser that AgFieldHub has. On an installation from before this setting, or set up from the configuration, it is the language the first admin chose, or else that of the browser at the first visit of the admin area, and English until then.

All internal identifiers are time-ordered UUIDs (version 7), except those of the farms that existing accounts got with the update from 0.9, which are random.

A farm is created with each account, in the same transaction. The user recorded with a version, a handled entry or an activity has no foreign key, because the history of a farm stays when the account of a former member is deleted. The web API gives the name of this user, or the email address of an account without a name, only within the farm.

Every account created in the web interface has a name (FRM-07). An account from version 0.9, the configuration or a command has none at first: the web API then refuses everything that needs a login, except the session and entering the name, and the web interface asks for it. Devices are not affected.

### 2.2 Version kinds

| Kind | Created by | How the state is rebuilt |
|---|---|---|
| Upload | Full upload from a client | Format reader reads the original |
| Change | Change-only upload from a client | Format reader reads the original and applies it to the previous state. Requests without a body have no original; the change recorded in the version is applied ([ADR-0028](adr/0028-change-requests-without-a-body.md)) |
| Import | Import in the web interface | Format reader reads the original |
| Restore | User restores a version | Copy of the referenced version's state |
| Resolution | User resolves a conflict | Each part taken from the chosen variant |
| Variant restored | User restores the variant an upload with a notice replaced (CON-06) | The entry's parts taken from the replaced version, like a resolution |
| Attention entry applied | User applies an attention entry (CON-06) | Format reader reads the receipt's original; only the entry's parts are taken from it, like an upload's combination record |

### 2.3 Derived state

The derived state is a JSON document with the complete field content after the version: name, origin, boundary (outer ring and holes) and guidance lines. Each part can be compared on its own, which conflict detection requires. Parts that a format reader cannot interpret stay in the original and are not lost.

### 2.4 File store

Originals are stored in the data folder under the hash of their content (for example `originals/ab/cd/abcd…`). Files are written once and never changed or moved. Files that no version refers to any more are removed by a cleanup task (section 6.4).

### 2.5 Writing to the disk

On an SD card, each write that must be safe against a power loss takes long, and all writes run one after another. Three rules keep the waiting short on a Raspberry Pi (NFR-03):

- **Only what was promised waits for the disk:** an upload, and everything done in the web interface, is on the disk before it is answered. What the server only notes, when a device was last seen and which version it read, is not waited for. A power loss of the server can undo the notes of the last seconds, but does not damage the database. If the note of a read is lost, the server does not know that version as a possible base of the device (section 3.2); all versions remain available.
- **No checkpoints within requests:** SQLite first writes changes to a log, whose content must be moved into the database file from time to time. By default, SQLite does this within the request that fills the log. Here, a background task does it every second if there is something to move, in small portions, while reads and writes continue.
- **Small notes have small rows:** SQLite writes a changed row as a whole. The versions a device read are therefore in a table of their own, not beside the states of the device base, which are large.

## 3. Core algorithms

Decisions are recorded in [ADR-0016](adr/0016-change-detection-and-combination.md).

### 3.1 Processing a write request

Every write request from a client runs in one database transaction:

1. Authenticate the device by its API key.
2. Find the field by its external id within the fields of the device's farm. Create it if it does not exist; restore it if it is in the trash.
3. Let the format reader produce the state of the upload. A change-only request is applied to the current version; the reader reports the parts it changes.
4. Determine the device's possible bases (section 3.2).
5. Compare the upload, the possible bases and the current version part by part (section 3.3).
6. If anything changed, store the original in the file store and create the new version, with its combination record (section 3.4). Open a conflict for conflicting parts.
7. Record the receipt with its notices and attention entries, and update the device base, the activity log and the values copied to the field.

### 3.2 Possible bases

What a device knows of a field is uncertain: uploads say exactly what it holds, but a read does not say whether the device stored the field ([ADR-0031](adr/0031-possible-bases-and-graded-flags.md)). For each device and field, the server therefore keeps:

- what the device holds according to its uploads: after a complete upload, the uploaded state; after a change-only request, each earlier possible base with the change applied;
- the versions the device read since its last upload.

These are the device's possible bases ([ADR-0032](adr/0032-corrections-to-possible-bases.md)). A complete upload leaves one. Change-only requests keep one per possible base, so a device that reads the field between change-only requests and never makes a complete upload, as the `develop` client does, collects more of them; they are full states.

The read the client makes for the public flag directly before every complete upload is a possible base like every other read. A device whose only possible base is this read appears to know the current version, and an upload from an old folder of a renamed field is taken for the device's current copy; these are known limitations (ADR-0032).

The server remembers each device's last request in memory, so that the public flag of a complete upload is applied only if the upload directly follows the client's read of the field, as its next request and at most 10 seconds later (requirement API-08), and so that a guidance line that directly follows a line of the same name is added (ADR-0033). After a restart nothing is remembered, and the stored flag is kept. If the response to the read is lost, or two devices share an API key and one uploads directly after the other's read, the upload's default applies and the field becomes not public.

A device without possible bases is treated as having an empty field.

### 3.3 Comparison

For AgShare data, the parts are the name, the origin, the boundary, and each guidance line, identified by its name. Values are compared as follows:

- Names are compared exactly.
- Geometries (origin, boundary rings, guidance lines) are converted to metres in a local plane and compared by shape: they are equal if their Hausdorff distance, measured with densification, is at most 1 cm. If the point lists already match point by point within 1 cm, the shape comparison is skipped.

For each part of a complete upload (requirement CON-02):

- equal to the current value: unchanged;
- equal to the value of a possible base: the current value stays. If not all possible bases have this value, the device may have changed the part back, and an attention entry is recorded. A device without possible bases that lacks a part the current version has also gets an attention entry;
- equal to no possible base: the uploaded value becomes current. If not all possible bases have the current value, a notice is recorded if a possible base has the current value, and a conflict is opened otherwise.

A change-only request sets the parts it changes, with the same notice and conflict rule. Parts it does not change are not affected. A guidance line whose name several lines share is added, with a notice, unless one of them has the same geometry; other lines are never removed. A guidance line sent directly after a line of the same name from the same device is added, even if the name has a single line, with a notice only if the name has a line this row has not sent, because the `develop` client sends every line of a changed name in a row ([ADR-0033](adr/0033-parallel-lines-of-a-shared-name.md)). The version records this, so that its state can be rebuilt.

### 3.4 Combination record, receipts and flags

A version created by an upload records which parts it takes from the upload. All other parts are taken from its predecessor, including parts that the upload left unchanged within the tolerance. Rebuilding the state follows this record instead of repeating the comparison.

Every accepted write request leaves a receipt, also when it changes nothing (requirement VER-08). Restoring a field from the trash by an upload records a notice. Notices and attention entries are recorded on the receipt, once per upload, with the parts concerned. Applying an attention entry later creates a new version that takes these parts from the receipt's received state. The receipt also records the version that was current after the request, which its notice and attention entry refer to. When a new version changes a part of an open entry, the part is marked on the receipt, and an entry whose parts are all marked is closed; restoring or applying takes only the unmarked parts.

If a part conflicts, the uploaded value becomes current (requirement CON-04), and a conflict record is opened with:

- the new version and the previous current version as the two variants,
- the receipt of the upload,
- the conflicting parts.

### 3.5 Restore and resolution

- A restore creates a version whose state is a copy of the restored version's state, and records which version was restored.
- A resolution creates a version from the current version, with each conflicting part set to the value the user chose: the value of one of the two variants, or the current value if a later version changed the part again. Other parts keep their current values, so changes made after the conflict are kept. The version records these choices. It closes the conflict. If every chosen value is already the current one, no version is created: the conflict is closed with the current version as its resolution.

Both are recorded in the activity log.

### 3.6 Permanent deletion

Permanently deleting a field (requirement DEL-03) removes the field with its versions, receipts, conflicts, possible bases and activity entries. The original files are removed by the file cleanup task once nothing refers to them (section 6.4).

If a device still holds the field and uploads it later, the upload creates a new field.

Deleting an account (requirement ACC-09) first locks it, like a disabled account: its sessions end, the devices of its farm are refused unless another member has an active account, and only the right password at login learns that it is to be deleted, with the date. Its user can cancel the deletion there and is logged in; an admin can cancel it in the admin area. The last active admin cannot be deleted, and an account that is to be deleted no longer counts as an active admin. After 7 days, the daily run deletes the account with its sessions and each farm that has no other member, in one transaction per account; open invitations made by a deleted admin stay, no longer naming who made them; as an invitation lasts 7 days, this matters for links another admin renewed meanwhile. Invitations to farms end with the account of the owner who made them. An account that cannot be deleted is logged and tried again the next day, without keeping the others. This happens before the file cleanup of the same run removes the original files that nothing refers to any more. With email set up, the account gets an email when its deletion is asked for.

A farm that an owner deletes (requirement FRM-08) is locked at once: its devices are refused, its invitations do not work, and nothing in it can be opened. After 7 days, the daily run deletes it with its fields, versions, receipts, conflicts, devices, activity and invitations, in one transaction per farm. A farm deleted together with an account goes in the transaction of the account, so that both can be kept until then. As long as the farm exists, any of its owners can cancel this. With email set up, all other members get an email.

What happens to the farms of a deleted account (requirement FRM-05) depends on whether an owner remains who can log in, that is, whose account is neither disabled nor to be deleted:

- When a user deletes their own account, the request must name a new owner, or the deletion of the farm, for exactly those farms that would be without such an owner. It must also name the farms without other members, which are deleted with the account. If this has changed meanwhile, nothing happens and the user is asked again. New owners get the role in the same transaction, and keep it if the deletion of the account is cancelled.
- Cancelling the deletion of the account also cancels that of the farms chosen this way. An owner who remains can also cancel the deletion of the farm alone.
- An admin is not asked and not told about the farms. When the account is deleted for good and a farm is left without an owner who can log in, the member who joined first of those who can log in becomes an owner.

## 4. Web API

Decisions are recorded in [ADR-0017](adr/0017-web-api.md).

The web interface talks to the server through its own API, separate from the AgShare compatibility API:

| API | Path | Used by | Defined by |
|---|---|---|---|
| AgShare compatibility API | `/api/fields/...` | AgOpenGPS, AgOpenWeb | The clients (fixed) |
| Web API | `/app/api/...` | The web interface | AgFieldHub |

- The web API uses REST with JSON.
- What belongs to a farm has the farm in its address: `/app/api/farms/<farm>/fields`. One check in front of all these addresses answers `404` both for a farm that does not exist and for one the user is not a member of. The pages of the web interface have the farm in their address too, `/farms/<farm>/fields`, so that browser tabs can show different farms. Page addresses from version 0.9, without a farm, lead to the right farm.
- What only owners may do (FRM-02) has a second check at its address and answers `403`. Every change that a person makes in a farm is checked again once no other change can happen: while the request waited, the person may have been removed, or the farm deleted. The lock for changes takes the person and the role the change needs, so no change can leave this check out. An upload of a device is checked again in the same way. It also keeps two owners who act at the same time from leaving the farm without one. The web interface does not show members what only owners can do. After a `403`, a `404` or the answer that the farm is to be deleted, it asks again for the farms of the user.
- A farm that is to be deleted answers `409` at all its addresses, except the one to delete it and to cancel that. The list of the user's farms says when it is deleted, who asked for it and who can cancel it.
- The attention bell asks once for all farms of the user (`/app/api/attention`).
- The server describes the web API in OpenAPI format. The TypeScript types and request functions of the web interface are generated from this description during the build, so a change in the backend that the frontend does not follow fails the frontend build.
- The web API does not need to stay compatible with older web interfaces, because both are always shipped together.
- Pages that need fresh data (device connection confirmation, the attention bell, the overview) ask the server again every few seconds (polling). There is no push connection.

## 5. Security

Decisions are recorded in [ADR-0018](adr/0018-authentication-and-secrets.md).

### 5.1 Web interface

- Login with email and password through ASP.NET Core Identity.
- After login, the browser holds an HTTP-only cookie that refers to a server-side session. Sessions last 30 days and are extended with each use.
- Over HTTPS, all cookies are secure and their names start with `__Host-`. Over HTTP, they have other names: a browser does not let an HTTP page replace a secure cookie, so with the same names nobody could log in after going back from HTTPS to HTTP.
- The server can end sessions: a password change ends the user's other sessions, and disabling a user ends all of theirs. Every login starts a new session and ends the one the browser had, so on a shared computer a session never passes from one user to another.
- Requests that change data are protected against cross-site request forgery by ASP.NET Core's built-in mechanisms.
- Passwords: at least 12 characters, no rules about character types, common passwords rejected. Stored with Identity's password hashing.
- Repeated failed logins are slowed down (Identity lockout and rate limiting, NFR-10). A locked account gets the same answer at login as a wrong password, so that the answer does not show that the account exists. In the settings and at the link for a new email address, the answer says how long to wait. Attempts to accept an invitation are slowed down per client address like sign-ups, because the answer tells whether the address of the invitation has an account.
- Failures are counted per client address. Behind a reverse proxy, the client address is taken from the proxy's `X-Forwarded-For` header, but only if the proxy's address is configured as trusted.

### 5.2 Devices

- API keys have the form `AgFieldHub-<GUID>`, generated with a cryptographically secure random number generator.
- The key is shown in full once, when it is created (DEV-05). The server stores only its SHA-256 hash.
- Each API request is authenticated by hashing the key from the `Authorization` header and looking up the hash. Revoked keys are rejected with `401`, and so are the keys of a farm that is to be deleted or in which no member has an active account.
- Repeated requests with invalid keys are slowed down (NFR-10).

### 5.3 Set-up

The first admin account is created as described in requirement ACC-01. AgFieldHub is set up once an admin account exists; until then, the web interface shows the set-up page instead of the login.

- The one-time set-up code is generated randomly at first start and kept in `setup-code.txt` until set-up, so that it stays the same across restarts. It is shown in the console and the log at every start, accepted once, and then deleted. Wrong codes are slowed down per address.
- The code is needed on the server itself too. A reverse proxy on the same computer that adds no forwarding header makes every visitor look like the server itself, so no request can be trusted for its address.
- With `AgFieldHub:Admin:Email` and `AgFieldHub:Admin:Password` in the configuration, the admin account is created at start. If they are incomplete or not accepted, the start stops with the reason.

### 5.4 Invitation, password reset and confirmation links

- An invitation is for one email address and works once, for 7 days. Only a hash of its token is stored, like API keys; the link exists in readable form only when it is made. Inviting an address again or making a new link replaces the earlier link.
- An invitation to a farm (FRM-03) follows the same rules, in a table of its own: several farms and an admin can invite the same address. Only owners of the farm see and manage it, admins do not. A farm has at most 20 open invitations. The link counts, not the address: someone who is logged in with an account of another address can join, and the page shows both addresses first. An invitation ends when the owner who made it, or its newest link, leaves the farm, is removed, or is no longer an owner: someone who was removed could otherwise come back with a link they kept. While the account of that owner is disabled or about to be deleted, the link does not work. Another owner can make a new one. With a new account, the address is that of the invitation. When the owner passed the link on, nothing has confirmed that address, as with an admin's invitation.
- Inviting to a farm does not show which addresses have an account: the answer to the owner, the email and the page behind the link are the same. The owner may have the link, however, and trying to create an account with it fails if the address has one. There is no other way to tell the invited person.
- Emails with invitations to farms are sent on behalf of any user, not only of admins. Each user can have 50 sent in 24 hours, and all users together 200, because someone could create further accounts with invitations of their own; after that, the owner gets the link to pass on. Names of people and farms in these emails are changed so that mail programs do not make links of them. If the mail server refuses an email, the owner sees only that it was not sent; the reason is in the log. The emails that tell members that their farm is to be deleted follow the same rules for names. The deletion of the same farm or account is told by email at most three times in 24 hours, because it can be cancelled and asked for again any number of times. A user can cause 50 emails about deletions in 24 hours, and all users together 200; emails for accounts that an admin deletes do not count.
- A password reset link is an ASP.NET Core Identity token: valid for 24 hours, and bound to the password, so it stops working once the password has changed.
- With email set up, a sign-up waits for its address to be confirmed (ACC-02). The confirmation link is an ASP.NET Core Identity token as well, valid for 24 hours; it confirms the address only with the password chosen at sign-up, so the owner of an address someone else signed up with is not logged in to that account. Failed attempts there are slowed down per client address. Before the confirmation, the right password gets the answer that the address is not confirmed; this is not counted as a failed login. A lost link can be sent again; that request gets the same answer for every address and is slowed down per client address. A new password set through a reset link confirms the address too, since that link also came by email. Signing up with an address that has an account gets the same answer as with a new one, and the owner of the address gets an email instead; so sign-up does not show which addresses have an account. Without email, sign-up says that the address is taken: there is no other way to tell the visitor, so there it does show it, slowed down per client address.
- With email set up, a new address of an account is confirmed the same way (UI-09): the link goes to the new address, and the account keeps its present one until the link is opened and the password entered. A mistyped address therefore locks nobody out, and whoever receives that link cannot get the account without the password. The link names the new address and works for that address only; a new request, a changed address or a changed password ends it. After the change, the old address gets an email that names the new one, so that the owner learns of a change somebody else made; password reset links sent to the old address stop working. Requests are slowed down per client address, refused ones too, so emails cannot be sent in bulk. Unlike sign-up, the settings say when an address belongs to another account: only logged-in users can ask, and a mistyped address would otherwise go unnoticed. Without email, the address changes at once.
- Without email, the admin area shows a link once, with a copy button and a QR code (ACC-05); a new one can be made at any time, and a new reset link ends the earlier ones.
- Links in emails lead to the server address, a server setting. It is taken from the admin's browser at set-up, or on an installation from before it, or set up from the configuration, at the first visit of the admin area; the admin can change it on the Server tab. A request without login never decides where a link leads: its Host header can be chosen freely, and a link built from it would carry the token to another site. Without a stored address, such a request sends no email. An owner of a farm does not decide it either: without a stored address, an invitation to a farm is not sent, and the owner gets a link with the address of their own browser.
- In all these links the token follows `#`. Browsers never send that part to a server, so it does not end up in the log of a reverse proxy; the page sends the token in the body of its request.

## 6. Operation

Decisions are recorded in [ADR-0019](adr/0019-configuration-backups-and-logging.md).

### 6.1 Data folder

```
data/
  agfieldhub.db        SQLite database
  originals/           original files, named by content hash
  keys/                keys that ASP.NET Core uses to protect cookies and links
  logs/                log files
  backups/             daily backups and those made before an update
  instance.lock        held by the running server
  maintenance.lock     held while a backup, the file cleanup or a migration runs
  agfieldhub.db.before-upgrade
                       copy of the database, only while it is migrated (OPS-05)
  agfieldhub.db.creating
                       only while a new database is created (OPS-05)
  restore-in-progress/ only while a backup is restored
  setup-code.txt       only until set-up is complete
```

The keys must be included in backups. Without them, sessions and open invitation and reset links become invalid after a restore.

### 6.2 Configuration

| Where | What |
|---|---|
| Configuration file and environment variables | Data folder, network address and port, certificate, trusted reverse proxies, admin details for automated set-up (ACC-01) |
| Admin area (stored in the database) | Registration, server address and language, email, legal pages, log retention, update check |

The operator's configuration file is `agfieldhub.json`, next to the program. No download contains it, so a new version keeps it, and the management commands read it as the server does. Environment variables and arguments take precedence, with the names of the settings, such as `Urls` and `AgFieldHub__DataFolder`. (`ASPNETCORE_URLS` does not: ASP.NET Core reads it before the file.) For example:

```json
{
  "Urls": "http://*:5080",
  "AgFieldHub": { "DataFolder": "C:\\ProgramData\\AgFieldHub" }
}
```

The command `configure` changes the address, the data folder and the certificate in this file and keeps all other settings; the installers use it.

With an own certificate, AgFieldHub speaks HTTPS itself (OPS-07): `configure --address https://*:443 --certificate <file> --certificate-key <file>`. Both are PEM files, and the certificate's file also contains the intermediate certificates. The account of the service must be able to read them. When the files are replaced, new connections use the new certificate within a few seconds, without a restart. A PFX file is possible with the settings `Kestrel:Certificates:Default:Path` and `Password`. If the certificate cannot be used, AgFieldHub does not start and says why.

The command `status` asks the running server, at its configured address, whether it answers.

The installations differ as follows:

| | Windows installer | Debian package |
|---|---|---|
| Program | `C:\Program Files\AgFieldHub` | `/usr/lib/agfieldhub`, with the command `agfieldhub` |
| Configuration file | next to the program | `/etc/agfieldhub/agfieldhub.json`, linked next to the program |
| Data folder | `C:\ProgramData\AgFieldHub` | `/var/lib/agfieldhub` |
| Account of the service | `NT SERVICE\AgFieldHub` | `agfieldhub` |
| Who can connect | asked, the network by default | the network |
| Data on uninstalling | asked, kept by default | always kept, also by `apt purge` |

Both refuse to replace a newer version by an older one. The Windows installer creates the folders with their access rights before it copies anything. It uses an existing data folder only if no other account has access to it, as any user may create folders in `C:\ProgramData`.

The Docker image contains the program of the Linux download on a base image without a shell, runs with an account of its own (1654) and keeps the data in the volume `/data`. It is configured with environment variables. There are two compose files: `compose.yaml` publishes port 5080 without encryption; `compose.https.yaml` publishes only Caddy, which reaches AgFieldHub over a private network. A trusted reverse proxy is given by its address or, as there, by its network.

Without HTTPS, the web interface says beside the server address that the connection is not encrypted (OPS-07). It judges by the address in the browser: a calm note for addresses of a private network or a recognized VPN, a warning for all others. The login page and the pages for setting up, signing up, accepting an invitation, confirming a new account and resetting a password then show the warning too.

Without a configured address, AgFieldHub listens on `http://localhost:5080`, so only the computer it runs on can reach it.

The admin area has the tabs Users, Server and Backups. An account and a text of the operator have pages of their own below their tab. Where something new goes follows this rule:

1. A tab is for something the admin comes back to, with its own list, state or actions.
2. A setting is next to what it controls: who can create an account is on the Users tab, next to the invitations. So is whether owners of farms bring in people without an account.
3. Everything else about the server itself is on the Server tab.

### 6.3 Background tasks

These tasks run inside AgFieldHub. No external scheduler is needed. If a daily backup was missed, for example because the computer was switched off at night, it is made shortly after the start.

| Task | When |
|---|---|
| Backup | Daily at 03:00 server time (a failed backup is tried again after an hour), on demand, before migrations |
| Final deletion of farms and accounts | Daily, for those whose 7-day period has passed (FRM-08, ACC-09) |
| Log cleanup | Daily, according to the configured retention (NFR-12) |
| File cleanup | Daily, after the backup (section 6.4) |
| Update check | A minute after the start, then daily, unless switched off (OPS-06); a failed check is tried again after an hour. It asks GitHub for the latest release; the result is kept in memory |

### 6.4 Backups and file cleanup

A backup:

1. takes a consistent copy of the database with SQLite's online backup mechanism;
2. adds all original files, the keys and a description (AgFieldHub version, time, contents);
3. writes everything into one zip file in the backup destination;
4. deletes old backups according to the retention policy.

While the server runs, a backup writes in portions of 1 MB and pauses after each for as long as it took, so that requests are answered meanwhile. The backup before an update does not pause, as no requests are answered yet.

The retention policy keeps the newest backup of each of the last 7 days and of each of the 4 calendar weeks (Monday to Sunday) before the current week; days and weeks are those of the server's time zone. It deletes only files named like AgFieldHub's daily backups. Backups made before an update have their own name and are kept apart: the two newest are kept. Backups are not encrypted. They contain password and key hashes and the keys that protect cookies, so they must be protected like the data folder.

The admin area shows the newest backup, read from the backup folder, and failed backups with their reason (OPS-03). Failures are kept in memory only: after a restart, the next run reports them again. Backups older than 2 days are shown as a problem too. "Back up now" runs in the background, so that a long backup is not cut off by the timeout of a reverse proxy; it follows the same rules as the daily backup and counts as the backup of its day.

Original files are deleted only by the file cleanup task, which removes all files that no version or receipt refers to. Backups and the file cleanup share a lock, so they never run at the same time. Every file referenced by a backup's database copy is therefore included in that backup. The cleanup also holds the write lock, as an upload stores its original's file before the row that records it.

Restoring unpacks a backup into an empty data folder (OPS-04); only the folder `backups` may already be there, and it is left as it is. The backup is unpacked first into a subfolder and then into place, the database last. AgFieldHub does not start on a folder with an unfinished restore; restoring again starts over. A backup of a newer AgFieldHub is refused; a backup of an older one is migrated on the next start. All farms and accounts that are to be deleted get a new period of 7 days (FRM-08, ACC-09): otherwise one of the first daily runs would delete what the backup may have been restored for. All get the same date, because a farm goes with the account of its only member.

Before an existing database is migrated (OPS-05), AgFieldHub makes a backup and copies the database file aside. If a migration fails, the copy is put back and AgFieldHub stops with a message, so the previous version can be started again. A copy left by an interrupted migration, for example after a power loss, is put back on the next start. If the creation of a new database was interrupted, it is created again; a database with an account is never deleted. A database last used by a newer version is refused. The running server holds an instance lock, so a second server on the same data folder is refused, and a management command does not migrate or put back the database while the server runs.

### 6.5 Logging

Logs are written to the console and, with Serilog, to one file per day in `logs/` in the data folder (`agfieldhub-20261122.log`; a large day continues in `agfieldhub-20261122_001.log`). The "Logging" settings decide what both receive. Log files contain IP addresses, so files of days before the retention period are deleted (NFR-12): the admin sets it on the Server tab, from 1 to 30 days, 7 by default, today included. They are deleted by the daily run and when the period is changed.

The log is what operators send when they report a problem (NFR-14):

- **Start:** the first entry has the version, the operating system, the processor architecture and the kind of installation. The kind is recognised by what only that kind has: a setting in the Docker image, the program folder of the Debian package, or the uninstaller of the Windows installer.
- **Requests of devices:** requests to the AgShare-compatible API that are refused or fail are logged as warnings, with method, path, status, reason and device, or the IP address if the device is unknown. Errors of AgFieldHub itself are logged as errors. A `404` for a field is only information, as it is part of the protocol.
- **Left out:** API keys, coordinates and request bodies. The path is reduced to its known words and the field id. For invalid JSON, the entry has the position of the error, not the text.
- **Repetitions:** the same problem of the same client is logged at most once in 10 minutes. The next entry has the number of requests left out. The web server also logs each error of AgFieldHub itself, with its details.

Two messages of the libraries are silenced, because they do not apply:

- Entity Framework warns that some migrations cannot run in a transaction and must be undone by hand if interrupted. AgFieldHub does this itself (section 6.4).
- Data protection warns that its keys are stored unencrypted. This is intended: they are part of backups and must work on another computer (section 6.1).

### 6.6 Releases

A release is made in three steps:

1. A tag such as `v1.2.3` on the released commit starts the release workflow. It runs all checks of the CI, builds the downloads, installers and packages for x64 and ARM64, installs and tests them on real systems of both kinds, and tests the Docker image. If everything passes, it leaves a draft of the release on GitHub, with all files attached.
2. The maintainer does the manual tests (section 7) with the files of the draft and writes the release notes.
3. Publishing the draft makes the release visible to the update check, and starts the workflow that publishes the Docker image. The image contains the program of the released Linux downloads. It gets the exact version as its tag. From 1.0.0, the newest release of a major version also gets that number as a tag; a pre-release never does.

Versions with a suffix, such as `v1.2.3-beta.1`, are pre-releases, which the update check does not announce. Started by hand, the release workflow only builds and tests.

GitHub creates the Docker image as private while the repository is private, and making the repository public does not change it. For the first release, the package must be made public in its settings, which is checked by pulling the image without being logged in.

## 7. Testing

Decisions are recorded in [ADR-0020](adr/0020-test-strategy.md).

| Level | Scope | Examples | Requirement ids |
|---|---|---|---|
| Unit | Core logic in isolation | Comparison rules (CON-02 table), shape comparison including densification | No |
| Integration | Components with real dependencies | Storage with SQLite, format readers with real files, backup and restore (NFR-01), upgrade from the previous release (OPS-05) | Yes |
| API | Whole server in memory, over HTTP | AgShare API with recorded request sequences (API-09), web API | Yes |
| End-to-end | Web interface in a real browser | Connecting a device, restoring, resolving a conflict; both languages; phone width | Yes |
| Manual (per release) | Real client and hardware | AgOpenGPS 6.8.6 on Windows; performance on a Raspberry Pi 4 (NFR-03) | Yes |

**Recorded request sequences** cover at least: first upload, upload without changes, upload after a download, an upload from a device that is behind, change-only uploads (`develop`), line deletion, and field deletion. They are recorded from real AgOpenGPS installations and stored as test data.

**Traceability:** every acceptance criterion in the requirements is covered by at least one test above the unit level. A report lists the requirements and the tests that cover them.
