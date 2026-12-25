# ADR-0035: Installers instead of scripts, and HTTPS with Docker

- Status: Accepted
- Date: 2026-12-25
- Supersedes: the install and upgrade scripts in [ADR-0011](0011-single-self-contained-application.md)

## Context

[ADR-0011](0011-single-self-contained-application.md) ships AgFieldHub for Windows and Linux with scripts that install and upgrade it as a service, and plans a Windows installer after the first version. Setting up the service takes several steps: a restricted account, a data folder that only this account can read, starting with the computer, and the firewall on Windows. A script and an installer need the same steps, and an installer that follows later would have to take over installations made by the script. Many likely operators use a Windows PC and expect a setup file.

The Docker set-up can optionally obtain a Let's Encrypt certificate (requirement OPS-07). Most self-hosted applications leave HTTPS to a reverse proxy; few obtain certificates themselves.

Options considered for the installation: scripts first and installers later, installers from the first version, and a script for Linux only. For HTTPS with Docker: Caddy as a second container, and obtaining certificates within AgFieldHub.

## Decision

- **Windows:** an installer built with Inno Setup, for x64 and ARM64.
- **Linux:** a Debian package for Debian, Ubuntu and Raspberry Pi OS, for x64 and ARM64. An RPM package can follow if there is demand.
- Both set up the service with its own restricted account and protected folders. A newer installer or package upgrades an existing installation and keeps its data.
- There are no install or upgrade scripts. The self-contained downloads remain, for running AgFieldHub without installing it and for other Linux systems.
- **HTTPS with Docker:** the Docker set-up can optionally start Caddy as a second container, which obtains and renews the certificate. AgFieldHub contains no code for obtaining certificates.
- The operator starts every upgrade, as decided in ADR-0011. There is no package repository in the first version.

## Consequences

- Installing needs no command line on Windows and one command on Debian-based systems.
- Until the installer is signed, Windows warns about an unknown publisher. Free signing for open-source projects requires a public repository.
- The release workflow builds the Windows installer on Windows and tests both installers.
- Operators who already use a reverse proxy continue to use it, and need no Caddy.
