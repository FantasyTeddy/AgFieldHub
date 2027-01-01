---
title: Backups
description: What is backed up, copies in another place, and restoring.
---

AgFieldHub makes backups itself. They are in the folder `backups` in the data folder. This protects against mistakes, but not against a failed disk, theft or fire. Copies in another place protect against these too. They are optional but recommended.

## What AgFieldHub does

- A backup is made every day at 03:00, server time. If the computer was off, the backup follows shortly after the start.
- AgFieldHub can be used during a backup. On an SD card, a backup of many fields can take a quarter of an hour or longer, and single uploads can fail meanwhile; see [An uploaded field does not arrive](troubleshooting.md#an-uploaded-field-does-not-arrive).
- One backup, the newest, is kept for each of the last 7 days and for each of the 4 weeks before. Older ones are deleted.
- Before an update changes the data, a separate backup is made. The two newest of these are kept.
- "Administration", "Backups" shows the last backup and warns if one failed or is too old. "Back up now" makes one at once.

A backup is one zip file, for example `agfieldhub-backup-20270115T020000Z.zip`. The time in the name is in UTC. The file contains all accounts, devices, fields and versions, and the server settings made under "Administration". It does not contain the settings file `agfieldhub.json`, certificates, log files, or for Docker the compose file and `.env`. Keep copies of those you changed.

Do not copy the database file `agfieldhub.db` of a running server instead of a backup. The copy can be unusable.

## Keep backups safe

Backups are not encrypted. They contain all field data, the names and email addresses of all users, password hashes, the keys that protect logins and, if email is set up, the password of the mailbox. Anyone who has a backup can read the field data in it. Store backups where only you have access, and encrypt copies that leave your premises.

## Copies in another place

Copy only complete backups, whose names end in `.zip`. Test once that a copy can be restored.

### Windows

This copies new backups to a USB drive with the letter `E:`. It needs a PowerShell window opened as administrator:

```powershell
robocopy C:\ProgramData\AgFieldHub\backups E:\AgFieldHub-backups *.zip
```

To run it regularly, create a task in the Windows Task Scheduler that starts `robocopy` with these arguments, uses an administrator account, and has "Run with highest privileges" set.

BitLocker can encrypt the whole USB drive (Windows Pro).

### Debian package

This script copies new backups to a drive mounted at `/mnt/usb`. Create it as `/etc/cron.daily/agfieldhub-copy`, and make it executable with `sudo chmod +x`. It then runs daily:

```sh
#!/bin/sh
set -e
umask 077
mountpoint -q /mnt/usb || { echo "/mnt/usb is not mounted" >&2; exit 1; }
mkdir -p /mnt/usb/agfieldhub
for backup in /var/lib/agfieldhub/backups/*.zip; do
    copy=/mnt/usb/agfieldhub/$(basename "$backup")
    if [ ! -e "$copy" ]; then
        cp "$backup" "$copy.partial"
        mv "$copy.partial" "$copy"
    fi
done
```

Run it once to test it, and look at the drive:

```sh
sudo /etc/cron.daily/agfieldhub-copy
sudo ls -l /mnt/usb/agfieldhub
```

The script does not delete old copies; do that yourself from time to time.

### Docker

This copies all backups out of the volume into the current folder:

```sh
docker compose cp agfieldhub:/data/backups .
```

Alternatively, keep only the backups in an ordinary folder, from which your usual backup program can take them. The rest of the data stays in the volume:

1. Copy the existing backups out with the command above. This creates the folder `backups`. If there are none yet, create the folder yourself.
2. On Linux, give the folder to the account that AgFieldHub uses in the container, and close it to others:

   ```sh
   sudo chown -R 1654 backups
   sudo chmod 700 backups
   ```

3. In the compose file, add the last of these lines to the service `agfieldhub`:

   ```yaml
       volumes:
         - data:/data
         - ./backups:/data/backups
   ```

4. Apply the change with `docker compose up -d`.

### Encrypting copies

For copies at a cloud provider or in another building, use a backup program that encrypts, for example [restic](https://restic.net) or [Duplicati](https://duplicati.com). A single file can be encrypted with GnuPG, which asks for a password:

```sh
gpg --symmetric agfieldhub-backup-20270115T020000Z.zip
```

Keep the password in a place that does not depend on this computer. Without it, the copy is worthless.

## Restoring a backup

A backup replaces everything: accounts, devices, fields and settings return to the state at the time of the backup. Changes made after it are not in it. Devices keep working with their keys if these existed at that time.

To get back a single field, you do not need a backup. The field list has a trash, and each field has a history of its versions.

The backup can be restored on the same or another computer, also from Windows to Linux or the other way round. The installed AgFieldHub must have the same version as the backup or a newer one. On a new computer, first [install AgFieldHub](what-you-need.md#which-installation-to-choose); do only the step that installs and starts it, and do not create an account.

The data folder must be empty, except for the folder `backups`. The steps below therefore first move the present data aside, into a folder named `before-restore` with the date and time. Do not delete it before you have checked the result.

Start AgFieldHub only after the message "Restored the backup". If the restore reports an error instead, correct it, for example the name of the file, and repeat only the command with `restore`. An AgFieldHub that is started without a restored backup begins with empty data.

### Windows

In a PowerShell window opened as administrator, move the present data aside:

```powershell
Stop-Service AgFieldHub
Set-Location C:\ProgramData\AgFieldHub
$old = "backups\before-restore-$(Get-Date -Format yyyyMMdd-HHmmss)"
New-Item -ItemType Directory $old
Get-ChildItem -Force -Exclude backups | Move-Item -Destination $old
```

Restore the backup, with the name of yours:

```powershell
& "C:\Program Files\AgFieldHub\AgFieldHub.Host.exe" restore C:\ProgramData\AgFieldHub\backups\agfieldhub-backup-20270115T020000Z.zip
```

Then start AgFieldHub:

```powershell
Start-Service AgFieldHub
```

### Debian package

Move the present data aside:

```sh
old=/var/lib/agfieldhub/backups/before-restore-$(date +%Y%m%d-%H%M%S)
sudo systemctl stop agfieldhub
sudo mkdir -p "$old"
sudo find /var/lib/agfieldhub -mindepth 1 -maxdepth 1 ! -name backups -exec mv -t "$old" {} +
```

Restore the backup, with the name of yours:

```sh
sudo agfieldhub restore /var/lib/agfieldhub/backups/agfieldhub-backup-20270115T020000Z.zip
```

Then start AgFieldHub:

```sh
sudo systemctl start agfieldhub
```

### Docker

Stop AgFieldHub and copy all its data, with the backups, out of the volume. The second command lists the backups; check that the one you need is there:

```sh
docker compose stop
docker compose cp agfieldhub:/data ./before-restore
ls before-restore/backups
```

Delete the volume with the present data. This cannot be undone, so continue only if the copy is complete:

```sh
docker compose down
docker volume rm agfieldhub_data
```

Restore the backup into a new volume, with the name of yours:

```sh
docker compose run --rm -v ./before-restore/backups:/restore:ro agfieldhub restore /restore/agfieldhub-backup-20270115T020000Z.zip
```

If your backups are already in an ordinary folder, as described [above](#docker), this is shorter:

```sh
docker compose run --rm agfieldhub restore /data/backups/agfieldhub-backup-20270115T020000Z.zip
```

On Linux, the container needs read access to the files. If the restore reports that access is denied, run `sudo chown -R 1654 before-restore` and repeat it.

Then start AgFieldHub with `docker compose up -d`.

### Without installing

1. Stop AgFieldHub and rename the folder `data` to `data-old`.
2. Create a new folder `data`, and move the folder `backups` from `data-old` into it.
3. Restore the backup in the folder of the program, and start AgFieldHub again:

   ```sh
   ./AgFieldHub.Host restore data/backups/agfieldhub-backup-20270115T020000Z.zip
   ```

### Afterwards

1. Log in and check some fields.
2. On a new computer, correct the server address under "Administration", "Server", and in AgOpenGPS on each device.
3. When everything is in order, delete the folder with the previous data: `before-restore`, with the date and time in its name except with Docker, or `data-old`. With Docker, first keep the backups in it that you still need.
