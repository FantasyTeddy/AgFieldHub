# ADR-0018: Authentication and secrets

- Status: Accepted
- Date: 2026-11-15

## Context

Users log in to the web interface with email and password (requirement ACC-04), mostly from phones. Devices authenticate every API request with an API key (API-01). API keys and passwords may only be stored as hashes (NFR-08), and repeated failures must be slowed down (NFR-10). API requests must be answered quickly, also on a Raspberry Pi (NFR-03).

The web interface and the API are served by the same server. AgOpenGPS accepts any API key format and sends it unchanged. Its settings dialog lets users type or paste the key. AgShare uses keys of the form `AgShare-<GUID>`.

## Decision

- **Web sessions:**
  - After login, the browser receives an HTTP-only cookie that refers to a session stored on the server.
  - Sessions last 30 days and are extended with each use.
  - Sessions can be ended by the server, for example when a password changes or an admin disables a user.
  - Protection against cross-site request forgery uses the mechanisms built into ASP.NET Core.
- **Accounts:** ASP.NET Core Identity provides password hashing, lockout after failed logins, and the tokens for invitation and password reset links. Only the parts that AgFieldHub needs are used.
- **Passwords:** at least 12 characters, with no rules about character types. Passwords on a list of commonly used passwords are rejected.
- **API keys:**
  - Keys have the form `AgFieldHub-<GUID>`, for example `AgFieldHub-3f2b9c1e-8a4d-4f6b-9e2a-7c5d1b0e4a93`.
  - The GUID is generated with a cryptographically secure random number generator.
  - Keys are stored as SHA-256 hashes. Passwords use the slow hashing method of ASP.NET Core Identity.

## Consequences

- Sessions can be revoked immediately, unlike tokens kept in the browser.
- Security-critical account functions rely on a widely used, maintained component instead of custom code.
- API keys are easy to read and type on a tractor tablet: only lower-case hexadecimal characters and hyphens after the prefix.
- The prefix lets users and secret-scanning tools recognise AgFieldHub keys.
- Checking an API key costs a single fast hash per request. This is safe because keys are random (122 bits) and cannot be guessed.
- Identity adds its own database tables to the schema.
