# Installation

All downloads are on the [releases page](https://github.com/FantasyTeddy/AgFieldHub/releases). In the file names, `<version>` stands for the version, for example `1.2.3`. Choose `x64` or `amd64` for computers with Intel or AMD processors, and `arm64` for ARM processors such as in a Raspberry Pi.

After each kind of installation, continue with [First steps](#first-steps).

## Windows

1. Download `agfieldhub-<version>-setup-x64.exe` and start it. The installer is not signed, so Windows warns about an unknown publisher. Choose "More info" and "Run anyway" if you downloaded the file from the releases page.
2. Choose who can connect:
   - "Devices in my network": Setup opens the Windows Firewall for private and company networks.
   - "Only this computer": for a trial, or behind a reverse proxy on the same computer.
3. "Change folders and port" is needed only if the suggestions do not suit you.
4. The last page shows the addresses and the set-up code.

Setup refuses a data folder to which other accounts of the computer have access, because they could have changed its contents.

If Setup says that Windows treats your network as public, other devices cannot connect. If it is your home network, set it to "Private" in the Windows network settings.

AgFieldHub starts with Windows, also when nobody is logged in. Make sure that the computer does not go to sleep.

| | |
|---|---|
| Program | `C:\Program Files\AgFieldHub` |
| Settings | `C:\Program Files\AgFieldHub\agfieldhub.json` |
| Data | `C:\ProgramData\AgFieldHub`, readable only by administrators and the service |
| Service | `AgFieldHub` |

Run [commands](#commands) in a PowerShell window opened with "Run as administrator":

```powershell
& "C:\Program Files\AgFieldHub\AgFieldHub.Host.exe" status
```

To change who can connect or the port, run Setup again and choose "Change settings". To remove AgFieldHub, uninstall it in the Windows settings. The settings file is deleted. The data is kept unless you choose "Delete everything".

## Raspberry Pi, Debian and Ubuntu

1. Download `agfieldhub_<version>_arm64.deb` for a Raspberry Pi, or `agfieldhub_<version>_amd64.deb` for a computer with an Intel or AMD processor. A Raspberry Pi needs the 64-bit version of Raspberry Pi OS.
2. Install it from the folder of the download:

   ```sh
   sudo apt install ./agfieldhub_<version>_arm64.deb
   ```

3. The installation ends with the address and the set-up code. If a note follows that the download is "performed unsandboxed as root", it is harmless.

If the Raspberry Pi has no screen, see [Without a screen](#without-a-screen).

Other devices in the network can connect at once. If the `ufw` firewall is on, allow it with `sudo ufw allow 5080/tcp`.

| | |
|---|---|
| Program | `/usr/lib/agfieldhub` |
| Settings | `/etc/agfieldhub/agfieldhub.json` |
| Data | `/var/lib/agfieldhub` |
| Service and its account | `agfieldhub` |

Run [commands](#commands) with `sudo agfieldhub`, for example:

```sh
sudo agfieldhub status
```

To use another port:

```sh
sudo agfieldhub configure --address 'http://*:5081'
sudo systemctl restart agfieldhub
```

`sudo apt remove agfieldhub` removes the program and keeps settings and data. `sudo apt purge agfieldhub` also deletes the settings, but never the data. To delete the data, with all backups in it, use `sudo rm -r /var/lib/agfieldhub`.

### Without a screen

A Raspberry Pi or server without a screen and keyboard is installed from another computer over SSH. SSH must be switched on; Raspberry Pi Imager offers this when it writes the SD card. In the commands, replace `<user>` with your user name on the Raspberry Pi and `<address>` with its name or IP address.

1. Download the package on your computer. In the folder of the download, copy it to the Raspberry Pi. This works in a terminal on Linux and macOS, and in PowerShell on Windows:

   ```sh
   scp agfieldhub_<version>_arm64.deb <user>@<address>:/tmp/
   ```

2. Connect to the Raspberry Pi:

   ```sh
   ssh <user>@<address>
   ```

3. Install the package there:

   ```sh
   sudo apt install /tmp/agfieldhub_<version>_arm64.deb
   ```

The installation shows the address and the set-up code. Open the address in the browser of your computer. Updates are installed in the same way.

## Docker

You need Docker with Compose version 2. There are two compose files, both on the releases page:

- `compose.yaml`: for your own network, or behind a reverse proxy that you already have.
- `compose.https.yaml`: for the internet, with a domain and HTTPS. It also starts [Caddy](https://caddyserver.com), which obtains the certificate. Read [A domain with HTTPS](network.md#a-domain-with-https) first.

1. Create a folder and put the compose file into it.
2. In the same folder, create a file named `.env`:

   ```
   AGFIELDHUB_VERSION=1.2.3
   ```

   Use the version you want to install. An exact version changes only when you change it here. With `1`, you get the newest version 1 each time you pull the image.

   With `compose.https.yaml`, add these two lines. The second one makes `docker compose` use this file, so all commands in this guide work without `-f`:

   ```
   DOMAIN=fields.example.com
   COMPOSE_FILE=compose.https.yaml
   ```

3. Start it and show the set-up code:

   ```sh
   docker compose up -d
   docker compose logs agfieldhub
   ```

The address is `http://<this computer>:5080`, or `https://<your domain>` with `compose.https.yaml`. With `compose.yaml`, the line `AGFIELDHUB_PORT=5081` in `.env` selects another port.

The data is in a Docker volume. `docker compose down` keeps it. `docker compose down -v` deletes it, with all backups in it.

Run [commands](#commands) in the running container:

```sh
docker compose exec agfieldhub AgFieldHub.Host status
```

Daily backups are made at 03:00 UTC. To use your own time zone, add this to the service `agfieldhub` in the compose file. If the file already has an `environment:` line there, add only the second line to it:

```yaml
    environment:
      TZ: Europe/Berlin
```

## Without installing

The plain downloads run without being installed. AgFieldHub then runs only as long as its window is open, and only this computer can reach it.

- **Windows:** unpack `agfieldhub-<version>-win-x64.zip` into a folder of its own and start `AgFieldHub.Host.exe`.
- **Linux:** unpack `agfieldhub-<version>-linux-x64.tar.gz` and start `./AgFieldHub.Host` in its folder.

Open `http://localhost:5080`. The window shows the set-up code. The data is in the folder `data` next to the program.

To let other devices connect, stop AgFieldHub, run this command in its folder, and start it again:

```sh
./AgFieldHub.Host configure --address 'http://*:5080'
```

## First steps

1. Open the address in a browser. The page "Set up AgFieldHub" appears.
2. Enter the set-up code, your email address and a password with at least 12 characters. This creates the admin account. The code is also in the log and, until the set-up is complete, in the file `setup-code.txt` in the data folder.
3. Under "Devices", add a device for each AgOpenGPS installation. The page shows which address and key to enter in AgOpenGPS.
4. Under "Administration", "Server", check the server address. Links in emails lead there.
5. Set up [copies of the backups](backups.md#copies-in-another-place).

Before you use AgFieldHub over the internet, read [Network and HTTPS](network.md).

## Commands

| Command | What it does |
|---|---|
| `status` | Says whether AgFieldHub is running and answers |
| `backup` | Makes a backup now |
| `restore <file>` | Restores a backup, see [Backups](backups.md#restoring-a-backup) |
| `user add <email>` | Creates a user account and shows its password |
| `user reset-password <email>` | Gives an account a new password and shows it |
| `device add <email> <name>` | Adds a device to an account and shows its key |
| `configure` | Changes the address, the data folder and the certificate |

`--help` after a command shows its options. How to run a command depends on the installation:

| Installation | Command |
|---|---|
| Windows | `& "C:\Program Files\AgFieldHub\AgFieldHub.Host.exe" status` as administrator |
| Debian package | `sudo agfieldhub status` |
| Docker | `docker compose exec agfieldhub AgFieldHub.Host status` |
| Without installing | `./AgFieldHub.Host status` in the folder of the program |

`configure` does not apply to Docker, where environment variables in the compose file take its place.
