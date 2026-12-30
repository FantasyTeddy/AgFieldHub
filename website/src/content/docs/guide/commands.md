---
title: Commands
description: Manage AgFieldHub in a terminal, for example to reset the password of an admin or to make a backup.
---

AgFieldHub is managed in the web interface. Some tasks can also be done with a command in a terminal on the server, and a few only there:

| Task | Command | Also in the web interface |
|---|---|---|
| [Check whether AgFieldHub answers](#check-whether-agfieldhub-answers) | `status` | No |
| [Reset a password](#reset-a-password) | `user reset-password` | Yes, by an admin who can log in |
| [Add an account](#add-an-account) | `user add` | Yes, "Administration", "Users" |
| [Add a device](#add-a-device) | `device add` | Yes, "Devices" |
| [Make a backup](#make-a-backup) | `backup` | Yes, "Administration", "Backups" |
| [Restore a backup](#restore-a-backup) | `restore` | No |
| [Change the address, data folder or certificate](#change-the-address-data-folder-or-certificate) | `configure` | No |

## How to run a command

Every command begins with the name of the program. How that is written depends on the installation:

| Installation | Where | Beginning of the command |
|---|---|---|
| [Windows](windows.mdx) | PowerShell, opened with "Run as administrator" | `& "C:\Program Files\AgFieldHub\AgFieldHub.Host.exe"` |
| [Linux](linux.mdx) | Terminal | `sudo agfieldhub` |
| [Docker](docker.mdx) | Terminal, in the folder with the compose file | `docker compose exec agfieldhub AgFieldHub.Host` |
| [Without installing](without-installing.mdx) | Terminal or PowerShell, in the folder of the program | `./AgFieldHub.Host` |

The command itself follows after a space. For example, `status` is run like this with Docker:

```sh
docker compose exec agfieldhub AgFieldHub.Host status
```

The examples on this page are written for Linux. For another installation, replace `sudo agfieldhub` with the beginning from the table.

AgFieldHub can keep running during all commands except `restore`.

- `sudo agfieldhub --help` shows all commands.
- `sudo agfieldhub backup --help` shows the options of a command, here `backup`.
- `sudo agfieldhub --version` shows the installed version.

## Check whether AgFieldHub answers

```sh
sudo agfieldhub status
```

The answer is `AgFieldHub answers at` or `AgFieldHub does not answer at`, with the address. In the second case, see [Troubleshooting](troubleshooting.md).

Directly after a start, AgFieldHub can need a moment. With `--wait 30`, the command waits up to 30 seconds for an answer.

## Reset a password

This is the way back in for an admin who has forgotten the password and has no email set up:

```sh
sudo agfieldhub user reset-password you@example.com
```

The command shows a new password, once only. The account is logged out everywhere, and a lock after too many failed logins is lifted. Devices keep working with their API keys. The password can be changed in the settings after logging in.

## Add an account

```sh
sudo agfieldhub user add anna@example.com
```

The command shows the password of the new account, once only. The web interface asks for the name of the person after the first login. The account is not an admin, and has a farm of its own. Several addresses, separated by spaces, create several accounts.

## Add a device

This adds the device "Tractor" to the farm of the account with this email address:

```sh
sudo agfieldhub device add you@example.com "Tractor"
```

The command shows the API key for AgOpenGPS, once only.

If the account is a member of several farms, `--farm` says which one gets the device. Without it, the command lists the farms with their names and ids:

```sh
sudo agfieldhub device add you@example.com "Tractor" --farm "Miller Farm"
```

## Make a backup

AgFieldHub makes a backup every day by itself. This makes another one at once, for example before a larger change:

```sh
sudo agfieldhub backup
```

The command shows the name of the new file. It is in the same folder as the daily backups and is deleted with them after some time.

With `--to`, the backup goes to another folder and stays there until you delete it. With the Linux package, this must be a folder that the account `agfieldhub` can write to. This creates one and makes a backup in it:

```sh
sudo install -d -o agfieldhub -m 700 /srv/agfieldhub-backups
sudo agfieldhub backup --to /srv/agfieldhub-backups
```

With Docker, `--to` means a folder inside the container. [Backups](backups.md#docker) describes how to copy backups out of it.

## Restore a backup

`restore` replaces all data with that of a backup. AgFieldHub must be stopped first and the present data moved aside, so follow the steps under [Restoring a backup](backups.md#restoring-a-backup).

## Change the address, data folder or certificate

`configure` changes the file `agfieldhub.json`, which AgFieldHub reads when it starts. Settings that are not named stay as they are.

| Option | What it sets |
|---|---|
| `--address` | Who can connect, and the port: `http://*:5080` for all devices in the network, `http://localhost:5080` for this computer only |
| `--data-folder` | The folder for all data. Existing data is not moved |
| `--certificate` and `--certificate-key` | The certificate for an address with `https://` and its private key, two PEM files. See [Network and HTTPS](network.md) |

For example, to use port 5081:

```sh
sudo agfieldhub configure --address 'http://*:5081'
```

The change applies after AgFieldHub is restarted:

| Installation | Restart |
|---|---|
| Windows | `Restart-Service AgFieldHub` |
| Linux | `sudo systemctl restart agfieldhub` |
| Without installing | Close AgFieldHub and start it again |

On Windows, the address can also be changed by running Setup again and choosing "Change settings". This also adapts the firewall, which `configure` does not.

With Docker, `configure` is not used. These settings are in the compose file and in `.env`; see [Docker](docker.mdx#change-the-port-or-the-time-zone).
