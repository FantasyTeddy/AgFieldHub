# Troubleshooting

## The log

The log contains the reason if AgFieldHub does not start or something fails. How to run the command `status` is described under [Commands](installation.md#commands).

| Installation | Log |
|---|---|
| Windows | The newest file in `C:\ProgramData\AgFieldHub\logs`. If AgFieldHub cannot start at all, the Windows Event Viewer, "Windows Logs", "Application" |
| Debian package | `sudo journalctl -u agfieldhub -n 50` |
| Docker | `docker compose logs agfieldhub` |
| Without installing | The window of the program, and `data/logs` |

## The page does not open

1. On the server itself, open `http://localhost:5080`. If this works, AgFieldHub runs, and the cause is the network or the firewall. If not, look at the log.
2. Check the address: it needs `http://` or `https://` and the port, for example `http://192.168.1.10:5080`. Browsers sometimes change `http://` to `https://` by themselves.
3. Try the IP address of the server instead of its name.
4. Check that both are in the same network. Guest networks of a router usually cannot reach other computers.
5. Check the firewall:
   - Windows: the network must be set to "Private". In Setup, "Devices in my network" must be selected.
   - Linux: `sudo ufw status` shows whether port 5080 is allowed.
6. If the page only opens on the server, check that AgFieldHub does not listen on `localhost` only.

## Another program uses the port

The log then says that the address is already in use. Choose another port, as described under [Installation](installation.md), and change the address in all devices.

## AgOpenGPS does not connect

1. Open the server address in a browser on the same computer. If this fails, see above.
2. Compare the address in AgOpenGPS with the one shown under "Devices", including `http://` or `https://`.
3. The key is shown only once. If you are not sure that it is right, replace the key of the device under "Devices".
4. With HTTPS, the browser must show the page without a certificate warning.

## Mails do not arrive

Choose "Send test email" under "Administration", "Server", "Email". If it reports an error, check the port, the encryption and the password; some providers require a separate app password. If it reports success, look in the spam folder.

## The set-up code is lost

Until the set-up is complete, the code is in the file `setup-code.txt` in the data folder and appears in the log at each start. With Docker, use `docker compose logs agfieldhub`.

## Reporting a problem

Report problems on [GitHub](https://github.com/FantasyTeddy/AgFieldHub/issues), with the version, the kind of installation and the relevant lines of the log. Remove IP and email addresses first.
