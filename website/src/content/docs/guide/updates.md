---
title: Updates
description: Installing a new version, and going back.
---

AgFieldHub does not update itself. It asks GitHub once a day whether there is a new version, and shows it under "Administration", "Server". GitHub sees the IP address of the server. The check can be switched off there.

Read the release notes before you update.

## Installing a new version

Data and settings are kept. If the new version needs to change the data, AgFieldHub makes a backup first. During such an update, the disk needs free space of about four times the size of the file `agfieldhub.db` in the data folder. AgFieldHub is not reachable during the update. On a Raspberry Pi 4 with an SD card, this takes about a minute, and about 10 minutes when `agfieldhub.db` has 1 GB. The installation of the Debian package waits for it. AgOpenGPS does not repeat an upload that failed during this time by itself. It may even report success; see [An uploaded field does not arrive](troubleshooting.md#an-uploaded-field-does-not-arrive). Upload it by hand, or close the field again if "Upload On" is set.

- **Windows:** download the new installer and start it. It finds the installed version and offers "Update".
- **Debian package:** download the new package and install it like the first one:

  ```sh
  sudo apt install ./agfieldhub_<version>_arm64.deb
  ```

- **Docker:** change `AGFIELDHUB_VERSION` in `.env`, then:

  ```sh
  docker compose pull
  docker compose up -d
  ```

  `docker compose pull` also updates Caddy, if you use it. Do this from time to time even without a new AgFieldHub. The release notes say if the compose file has changed too.

- **Without installing:** stop AgFieldHub and unpack the new version into a new folder. Move the folder `data` and, if there is one, the file `agfieldhub.json` from the old folder to the new one, and start AgFieldHub there.

"Administration", "Server" then shows the new version.

The updates of Windows or Linux itself remain your task as well.

## If an update fails

If AgFieldHub cannot change the data, it leaves the data as it was and does not start. The log contains the reason; see [Troubleshooting](troubleshooting.md#the-log). The previous version still works with this data. Install it again as described below, without restoring a backup.

## Going back to an older version

An older version may not understand data that a newer one has changed. It then refuses to start. To go back, restore the backup made before the update. Everything that was uploaded or changed since the update is lost on the server.

The names of these backups end in `-before-update.zip`. If there is none from the time of the update, the update did not change the data, and you can leave out steps 1 and 3.

1. Copy the backup to a place outside the data folder.
2. Remove the new version and install the old one. The installers do not replace a newer version by an older one. It is normal that the installation then reports that AgFieldHub does not run: it does not start with the newer data. Continue with step 3.
   - Windows:
     1. Copy the settings file `C:\Program Files\AgFieldHub\agfieldhub.json` to another place. Uninstalling deletes it.
     2. Uninstall AgFieldHub and keep the data.
     3. Run the old installer. If you use another data folder or port than the suggested ones, enter them again under "Change folders and port".
     4. If you changed the settings file, for example for a certificate or a reverse proxy, copy it back and run `Restart-Service AgFieldHub`, both as administrator.
   - Debian package: `sudo apt remove agfieldhub`, then install the old package. The settings are kept.
   - Docker: write the old version into `.env`. If you leave out step 3, run `docker compose up -d`.
   - Without installing: move the folder `data` back to the folder of the old version.
3. [Restore the backup](backups.md#restoring-a-backup).
