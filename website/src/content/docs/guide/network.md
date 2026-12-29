---
title: Network and HTTPS
description: Home network, VPN, a domain with HTTPS, reverse proxies and your own certificate.
---

Without HTTPS, passwords and device keys are sent unencrypted. In your own network this is usually acceptable. Over the internet it is not: use a VPN or HTTPS there.

| Situation | Suitable |
|---|---|
| Devices synchronise only at home | [Home network](#home-network) |
| One farm, devices also synchronise on the road | [VPN](#vpn) |
| Several farms or many users | [A domain with HTTPS](#a-domain-with-https) |
| A web server or NAS already handles HTTPS | [Your own reverse proxy](#your-own-reverse-proxy) |
| You have a certificate of your own | [Your own certificate](#your-own-certificate) |

Do not forward port 5080 of your router to AgFieldHub. That would make the unencrypted connection reachable from the internet.

## Home network

This works after the installation. Devices use the address `http://<name or IP address of the computer>:5080`, for example `http://192.168.1.10:5080`.

Set your router to always give the computer the same IP address. The setting is often called DHCP reservation. Otherwise the address in all devices becomes wrong when it changes.

If "Upload On" is set in the "AgShare API" window, AgOpenGPS uploads a field when it is closed. It is off by default. If the device is not at home at that moment, the upload fails and is not repeated by itself. Upload these fields by hand at home: field dialog, "AgShare Upload". AgOpenGPS does not reliably say that an upload failed; see [An uploaded field does not arrive](troubleshooting.md#an-uploaded-field-does-not-arrive).

## VPN

A VPN connects your devices to your network, or directly to the server, through an encrypted connection. The server cannot be reached by strangers, and you need neither a domain nor a certificate. For a single farm, this is the simplest safe way to synchronise on the road.

Two common ways:

- **VPN in the router:** many routers offer WireGuard or another VPN. Devices connect to the router and then use the same address as at home.
- **VPN service such as Tailscale:** it is installed on the server and on every device. Devices then use the VPN address of the server, for example `http://100.101.102.103:5080`.

The VPN must be running on each device when it synchronises.

If devices cannot connect to a Windows server through the VPN, Windows may treat the VPN as a public network, for which the firewall stays closed. In a PowerShell window opened as administrator, the first command shows the networks, and the second one sets one of them to "Private":

```powershell
Get-NetConnectionProfile
Set-NetConnectionProfile -InterfaceAlias "<name>" -NetworkCategory Private
```

## A domain with HTTPS

With Docker, `compose.https.yaml` starts AgFieldHub together with Caddy. Caddy obtains a certificate from Let's Encrypt and renews it.

Before the first start:

1. You need a domain or subdomain, for example `fields.example.com`, whose DNS entry leads to the public IP address of the server. If that address changes from time to time, use a dynamic DNS service.
2. The ports 80 and 443 must be reachable from the internet. At home, forward both from the router to the server.
3. Write the domain into `.env`, as described under [Docker](docker.mdx).

Then start it with `docker compose up -d` and open `https://<your domain>`. If the page does not appear, `docker compose logs caddy` shows why Caddy got no certificate.

Some internet connections, often mobile ones, have no public IP address of their own. Forwarding ports does not work there; use a VPN or a rented server.

## Your own reverse proxy

A reverse proxy, such as Caddy, nginx or the one of a NAS, accepts HTTPS connections and passes them to AgFieldHub.

The steps are for a proxy on the same computer. Two other cases:

- **Proxy on another computer:** leave the address of AgFieldHub as it is. Allow port 5080 in the firewall only for the proxy, and enter the IP address of the proxy in step 2.
- **Proxy in a container:** connect it to the Docker network of AgFieldHub, `agfieldhub_default`. It then reaches AgFieldHub at `http://agfieldhub:5080`.

1. Make AgFieldHub reachable only for the proxy. Use the address `http://localhost:5080`:
   - Windows: choose "Only this computer" in Setup.
   - Debian package: `sudo agfieldhub configure --address http://localhost:5080`
   - Docker: change the line under `ports:` in `compose.yaml` to `"127.0.0.1:5080:5080"`.
2. Tell AgFieldHub which address the proxy has. Without this, all visitors seem to come from the proxy. One of them entering wrong passwords would slow down everyone, and login cookies would not be limited to HTTPS.
   - Windows and Debian package: add `TrustedProxies` to the section `AgFieldHub` in the settings file `agfieldhub.json`, and keep the lines that are already there. On Windows, start the editor with "Run as administrator"; the file is closed to other programs.

     ```json
     {
       "Urls": "http://localhost:5080",
       "AgFieldHub": {
         "DataFolder": "/var/lib/agfieldhub",
         "TrustedProxies": ["127.0.0.1", "::1"]
       }
     }
     ```

   - Docker: remove the `#` before the `environment:` lines in `compose.yaml`. The network given there covers the addresses that Docker usually uses for a proxy on the same computer.
3. Restart AgFieldHub:
   - Windows, as administrator: `Restart-Service AgFieldHub`
   - Debian package: `sudo systemctl restart agfieldhub`
   - Docker: `docker compose up -d`

   If AgFieldHub does not start after a change to `agfieldhub.json`, the command `status` shows mistakes in the file.
4. [Change the address](#after-changing-the-address).

Enter only addresses of proxies you control. Networks are possible too, for example `192.168.1.0/24`.

A complete configuration for Caddy, which obtains the certificate itself:

```
fields.example.com {
    reverse_proxy localhost:5080
}
```

For nginx, inside the `server` block that handles HTTPS:

```nginx
location / {
    proxy_pass http://localhost:5080;
    proxy_set_header Host $host;
    proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
    proxy_set_header X-Forwarded-Proto $scheme;
    client_max_body_size 30m;
}
```

Other proxies need the same three headers. AgFieldHub does not redirect from HTTP to HTTPS; that is the task of the proxy.

## Your own certificate

AgFieldHub can handle HTTPS itself if you have a certificate. It needs two files in PEM format:

- the certificate, followed by all intermediate certificates (with Let's Encrypt, `fullchain.pem`);
- its private key, without a password (with Let's Encrypt, `privkey.pem`).

All devices must trust the certificate. This is the case for certificates of the usual certificate authorities. A certificate you created yourself must first be installed as trusted on every device.

AgFieldHub does not obtain or renew certificates. To renew the certificate, replace both files. New connections use it within a few seconds, without a restart. If the certificate cannot be used at the start, AgFieldHub does not start, and its log says why.

After setting it up, [change the address](#after-changing-the-address).

### Debian package

The service must be able to read the files, but nobody else should read the key:

```sh
sudo install -m 644 fullchain.pem /etc/agfieldhub/certificate.pem
sudo install -m 640 -g agfieldhub privkey.pem /etc/agfieldhub/certificate-key.pem
sudo agfieldhub configure --address 'https://*:443' --certificate /etc/agfieldhub/certificate.pem --certificate-key /etc/agfieldhub/certificate-key.pem
sudo systemctl restart agfieldhub
```

If the `ufw` firewall is on, allow the port with `sudo ufw allow 443/tcp`.

The service cannot read the folder of Let's Encrypt's Certbot, so the files must be copied after each renewal. Certbot runs scripts in `/etc/letsencrypt/renewal-hooks/deploy` for this. Create the file `agfieldhub` there and make it executable with `sudo chmod +x`. Put your domain into the third line; Certbot runs the script for every certificate on the computer:

```sh
#!/bin/sh
set -e
[ "$RENEWED_LINEAGE" = /etc/letsencrypt/live/fields.example.com ] || exit 0
install -m 640 -g agfieldhub "$RENEWED_LINEAGE/privkey.pem" /etc/agfieldhub/certificate-key.pem
install -m 644 "$RENEWED_LINEAGE/fullchain.pem" /etc/agfieldhub/certificate.pem
```

`sudo apt purge agfieldhub` deletes the folder `/etc/agfieldhub` with these copies.

### Windows

Create a folder for the two files that only administrators and the service can read, and copy them there. In a PowerShell window opened as administrator, in the folder with the two files:

```powershell
$folder = "C:\ProgramData\AgFieldHub-certificate"
New-Item -ItemType Directory $folder
icacls $folder /inheritance:r /grant "*S-1-5-32-544:(OI)(CI)F" "*S-1-5-18:(OI)(CI)F" "NT SERVICE\AgFieldHub:(OI)(CI)R"
Copy-Item privkey.pem, fullchain.pem $folder
& "C:\Program Files\AgFieldHub\AgFieldHub.Host.exe" configure --address "https://*:5080" --certificate "$folder\fullchain.pem" --certificate-key "$folder\privkey.pem"
Restart-Service AgFieldHub
```

The address is then `https://<name in the certificate>:5080`. This example keeps port 5080 because Setup has opened the firewall for it, if you chose "Devices in my network". For another port, change the firewall rule "AgFieldHub" too. If you choose "Change settings" in Setup later, the address changes back to `http://`; an ordinary update keeps it.

### Docker

Put the two files into a folder `certificate` next to `compose.yaml`, and change the service `agfieldhub`:

```yaml
    ports:
      - "443:5443"
    environment:
      Urls: https://*:5443
      Kestrel__Certificates__Default__Path: /certificate/fullchain.pem
      Kestrel__Certificates__Default__KeyPath: /certificate/privkey.pem
    volumes:
      - data:/data
      - ./certificate:/certificate:ro
```

On Linux, AgFieldHub runs in the container with the user number 1654, which must be able to read the files:

```sh
sudo chown -R 1654 certificate
sudo chmod -R u=rX,go= certificate
```

Apply the change with `docker compose up -d`.

## After changing the address

When devices and browsers use a new address, for example with `https://`, change it in two places:

- "Administration", "Server", "Server address": links in emails and invitations lead there.
- In AgOpenGPS on each device, including `https://` and, if it is not 443, the port.
