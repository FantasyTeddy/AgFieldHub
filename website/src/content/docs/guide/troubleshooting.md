---
title: Troubleshooting
description: What to check when something does not work.
---

## The log

The log contains the reason if AgFieldHub does not start or something fails. How to run the command `status` is described under [Commands](commands.md).

| Installation | Log |
|---|---|
| Windows | The newest file in `C:\ProgramData\AgFieldHub\logs`. If AgFieldHub cannot start at all, the Windows Event Viewer, "Windows Logs", "Application" |
| Debian package | `sudo journalctl -u agfieldhub -n 50` |
| Docker | `docker compose logs -t agfieldhub` |
| Without installing | The window of the program, and `data/logs` |

At each start, the log shows the version, the operating system and the kind of installation. It also shows each request of a device that AgFieldHub refused or that failed, with the reason:

```
PUT /api/fields/0b5e… from device "Tractor": 400. The upload is not valid JSON. The error is at $.Origin.Longitude, line 1, byte 87.
GET /api/fields from unknown device at 192.168.1.20: 401. The API key is unknown.
```

If a device repeats the same request, the log shows it at most every 10 minutes, with the number of requests left out. An entry with `404` and "normal before its first upload" is no problem for a new field.

## The page does not open

1. Run the command `status` on the server. If AgFieldHub answers, the cause is the address, the network or the firewall. If not, look at the log.
2. Check the address: it needs `http://` or `https://` and the port, for example `http://192.168.1.10:5080`. Browsers sometimes change `http://` to `https://` by themselves.
3. Try the IP address of the server instead of its name.
4. Check that both are in the same network. Guest networks of a router usually cannot reach other computers.
5. Check the firewall:
   - Windows: the network must be set to "Private". In Setup, "Devices in my network" must be selected.
   - Linux: `sudo ufw status` shows whether port 5080 is allowed.
6. If the page only opens on the server, check that AgFieldHub does not listen on `localhost` only.

## Another program uses the port

The log then says that the address is already in use. Choose another port, as described on the page of your [installation](what-you-need.md#which-installation-to-choose), and change the address in all devices.

## AgOpenGPS does not connect

1. Open the server address in a browser on the same computer. If this fails, see above.
2. Compare the address in AgOpenGPS with the one shown under "Devices", including `http://` or `https://`.
3. Look at the log. Requests that succeed do not appear. If a request fails in AgOpenGPS and the log shows nothing about it, the address, `http://` or `https://`, the certificate or the network is probably wrong. If the log says that the API key is unknown or revoked, continue with the next step. It also says if the farm of the device is to be deleted, or if none of its members has an active account.
4. The key is shown only once. If you are not sure that it is right, replace the key of the device under "Devices". Only owners of the farm can do this.
5. With HTTPS, the browser must show the page without a certificate warning.

## An uploaded field does not arrive

AgOpenGPS 6.8.6 does not reliably say when an upload has failed. The "AgShare Upload" dialog reports success even if there was no connection or the server refused the upload. If the automatic upload when closing a field fails, no message appears. An upload also fails if the answer takes longer than 5 seconds. This can happen on a Raspberry Pi with an SD card, during a backup or when many fields are uploaded directly after one another.

Fields are uploaded automatically only if "Upload On" is set in the "AgShare API" window. It is off by default.

To check, open the field in the web interface: an upload that changed something appears there as a new version. An upload without changes adds no version.

If the version is missing:

1. Do not download the field with "AgShare Download" on that device. This would replace the changes on the device with the older version from the server.
2. Check the connection, as described [above](#agopengps-does-not-connect).
3. Upload the field again: field dialog, "AgShare Upload".

## Emails do not arrive

Choose "Send test email" under "Administration", "Server", "Email". If it reports an error, check the port, the encryption and the password; some providers require a separate app password. If it reports success, look in the spam folder.

## The set-up code is lost

Until the set-up is complete, the code is in the file `setup-code.txt` in the data folder and appears in the log at each start. With Docker, use `docker compose logs agfieldhub`.

## Reporting a problem

Report problems on [GitHub](https://github.com/FantasyTeddy/AgFieldHub/issues/new?template=problem.yml). The form asks for the version, the kind of installation and what happened. For an idea or a question, an ordinary issue is enough. AgFieldHub is maintained by volunteers, so an answer may take a while.

What helps depends on the problem:

| Problem | Please add |
|---|---|
| AgFieldHub does not start, or fails after an update | The log from the last start on; after an update, also the previous version |
| AgOpenGPS does not connect or does not upload | The version of AgOpenGPS, HTTP or HTTPS, the time, and the log lines from that time |
| A field is wrong, missing or in conflict | What was done on which device in which order, with times, and the log lines from that time. Describe the field in words |
| A page looks wrong or does not work | The browser and its version, computer or phone, and a screenshot without a map |
| Emails do not arrive | The error shown by "Send test email" |

Everything on GitHub is public and may be copied, even if it is deleted later. Never send:

- **A backup or files from the data folder,** except lines of the log. They contain all fields, the names and email addresses of all users, password hashes, the keys that protect logins, and the password of the mailbox that AgFieldHub sends from.
- **API keys, passwords or the set-up code.** Anyone who has the API key of a device can read, change and delete the fields of its farm. If you have posted a key, replace it under "Devices" at once.
- **Field locations:** coordinates, field files of AgOpenGPS, or screenshots with a map. They show where someone farms.
- **Email addresses and IP addresses.**

The log contains no API keys, passwords or coordinates. It can contain IP addresses, email addresses, names of devices, names of folders and, until the set-up is complete, the set-up code. Replace them before you post it, for example with "192.168.x.x".

Report security problems privately, as described in [SECURITY.md](../../../../../SECURITY.md).
