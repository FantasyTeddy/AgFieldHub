# Backups

AgFieldHub makes backups itself. They are in the folder `backups` in the data folder. This protects against mistakes, but not against a failed disk, theft or fire. For that, copy the backups to another place.

## What AgFieldHub does

- A backup is made every day at 03:00, server time. If the computer was off, the backup follows shortly after the start.
- One backup is kept for each of the last 7 days and for each of the 4 weeks before. Older ones are deleted.
- Before an update changes the data, a separate backup is made. The two newest of these are kept.
- "Administration", "Backups" shows the last backup and warns if one failed or is too old. "Back up now" makes one at once.

A backup is one zip file, for example `agfieldhub-backup-20270115T020000Z.zip`. The time in the name is in UTC. The file contains all accounts, devices, fields and versions, and the server settings made under "Administration". It does not contain the settings file `agfieldhub.json`, certificates, log files, or for Docker the compose file and `.env`. Keep copies of those you changed.

Do not copy the database file `agfieldhub.db` of a running server instead of a backup. The copy can be unusable.

## Keep backups safe

Backups are not encrypted. They contain all field data and email addresses, password hashes, and the keys that protect logins. Anyone who has a backup can read the field data in it. Store backups where only you have access, and encrypt copies that leave your premises.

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

This copies new backups to a drive mounted at `/mnt/usb`:

```sh
sudo sh -c 'umask 077; mkdir -p /mnt/usb/agfieldhub && cp -n /var/lib/agfieldhub/backups/*.zip /mnt/usb/agfieldhub/'
```

To run it daily, create the file `/etc/cron.daily/agfieldhub-copy` and make it executable with `sudo chmod +x`:

```sh
#!/bin/sh
set -e
umask 077
mountpoint -q /mnt/usb || { echo "/mnt/usb is not mounted" >&2; exit 1; }
mkdir -p /mnt/usb/agfieldhub
cp -n /var/lib/agfieldhub/backups/*.zip /mnt/usb/agfieldhub/
```

Neither the drive nor the script deletes old copies; do that yourself from time to time.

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

The backup can be restored on the same or another computer, also from Windows to Linux or the other way round. The installed AgFieldHub must have the same version as the backup or a newer one. On a new computer, first [install AgFieldHub](installation.md); you do not need to set it up.

The data folder must be empty, except for the folder `backups`. The steps below therefore move the present data into `backups/before-restore`.

### Windows

In a PowerShell window opened as administrator, with the name of your backup in the last but one line:

```powershell
Stop-Service AgFieldHub
Set-Location C:\ProgramData\AgFieldHub
New-Item -ItemType Directory backups\before-restore
Get-ChildItem -Exclude backups | Move-Item -Destination backups\before-restore
& "C:\Program Files\AgFieldHub\AgFieldHub.Host.exe" restore C:\ProgramData\AgFieldHub\backups\agfieldhub-backup-20270115T020000Z.zip
Start-Service AgFieldHub
```

### Debian package

With the name of your backup in the last but one line:

```sh
sudo systemctl stop agfieldhub
sudo mkdir -p /var/lib/agfieldhub/backups/before-restore
sudo find /var/lib/agfieldhub -mindepth 1 -maxdepth 1 ! -name backups -exec mv -t /var/lib/agfieldhub/backups/before-restore {} +
sudo agfieldhub restore /var/lib/agfieldhub/backups/agfieldhub-backup-20270115T020000Z.zip
sudo systemctl start agfieldhub
```

### Docker

The backup is restored into a new volume. The old volume must be deleted for this, so first copy all backups out and check that the one you need is there:

```sh
docker compose cp agfieldhub:/data/backups .
ls backups
```

Then delete the volumes and restore. `down -v` deletes all data of this installation, except what you copied:

```sh
docker compose down -v
docker compose run --rm -v ./backups:/restore:ro agfieldhub restore /restore/agfieldhub-backup-20270115T020000Z.zip
docker compose up -d
```

On Linux, the container needs read access to the files. If the restore reports that access is denied, run `sudo chown -R 1654 backups` first.

### Without installing

Stop AgFieldHub, rename the folder `data`, and restore from the old folder in the folder of the program:

```sh
./AgFieldHub.Host restore data-old/backups/agfieldhub-backup-20270115T020000Z.zip
```

### Afterwards

1. Log in and check some fields.
2. On a new computer, correct the server address under "Administration", "Server", and in AgOpenGPS on each device.
3. When everything is in order, delete `backups/before-restore` or the renamed folder. It contains all previous data.
