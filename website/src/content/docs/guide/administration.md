---
title: Administration
description: Email, accounts, farms, forgotten passwords and data protection.
---

"Administration" is in the account menu of admins. It opens as a window with the tabs "Users", "Server" and "Backups".

## Email

Email is optional. Without it, AgFieldHub shows invitations and password reset links to the admin, who passes them on.

To send them by email, choose "Set up" under "Administration", "Server", "Email". You need the details of an existing mailbox from your email provider:

| Setting | Usual value |
|---|---|
| SMTP server | For example `smtp.example.com` |
| Port and encryption | 587 with STARTTLS, or 465 with TLS |
| User name and password | Those of the mailbox. Some providers require a separate app password |
| Sender address | The address of the mailbox |

Then choose "Send test email" and check that it arrives.

Links in emails lead to the server address, which is set on the same tab. It must be an address that the recipients can reach.

## Accounts

By default, only people you invite can have an account: "Administration", "Users", "Invite user". Allow everyone to sign up only if everyone who can reach the server may have an account.

Each person should have an account of their own. People who work with the same fields become members of the same farm.

## Farms

Fields and devices belong to a farm. All devices of a farm share its fields, and all its members see them. Each new account gets a farm called "My farm", except when it is created with an invitation to a farm. For someone who works alone, nothing needs to be set up.

"Manage farm" is in the account menu or, for someone with several farms, in the menu under the name of the farm. There, owners rename the farm, invite people, remove them, and change their role:

| | Member | Owner |
|---|---|---|
| See all fields and their history | Yes | Yes |
| Restore versions and resolve conflicts | Yes | Yes |
| Move fields to the trash and restore them | Yes | Yes |
| Delete fields permanently | No | Yes |
| Manage devices and their keys | No | Yes |
| Manage members, and delete the farm | No | Yes |

An invitation is a link that works once, for 7 days. With email set up, AgFieldHub sends it. Otherwise, the owner passes it on. Someone without an account creates one with the link. To allow only admins to bring in new people, switch off "Owners of farms can also invite people without an account" under "Administration", "Users".

When a member leaves or is removed, the fields, the devices and the history stay with the farm. The devices keep their keys: if the person still has a device or has seen its key, replace the key under "Devices".

A device works with one farm at a time, that of its key. To bring its fields into another farm, add the device there, enter the new key in AgOpenGPS, and upload the fields again. They start there with a new history.

## Forgotten passwords

- **Users:** with email set up, they use "Forgot your password?" on the login page. Otherwise, an admin creates a link under "Users", "Manage".
- **Admins without email:** run this command on the server. It shows a new password, which you can change in the settings after logging in. How to run commands is described under [Commands](commands.md).

  ```sh
  sudo agfieldhub user reset-password you@example.com
  ```

## Who can see the data

In the web interface, admins see the accounts, but only the fields of farms they are a member of. This is not a technical protection against the operator: anyone with access to the data folder or the backups can read all stored data. The data is not encrypted on the server.

If other people use your server, tell them this.

Passwords and device keys are stored only as hashes, which cannot be turned back. The password of the mailbox is stored encrypted, but the key for it is in the data folder and in the backups too.

## Connections to other servers

- **Maps:** the browser of each user loads map images from the servers of OpenStreetMap. These receive the IP address of the user, the address of your AgFieldHub server and the area shown. The AgFieldHub server itself does not contact them. Everything else in the web interface comes from your server.
- **Update check:** once a day, the server asks GitHub for the latest version. This can be switched off.
- **Email:** if set up, the server connects to your email provider.

The server makes no other connections. Caddy, if you use it, contacts the certificate authority.

## Log files

The log files in the folder `logs` of the data folder contain IP addresses. They are deleted after 7 days; "Administration", "Server" can change this to between 1 and 30 days. The system log of Linux and the log of Docker receive the same messages and follow their own rules.

## Deleting farms

An owner can delete a farm under "Manage farm". It is locked at once, its devices can no longer synchronise, and it is deleted after 7 days with all its fields, versions and devices. Until then, an owner can cancel this. With email set up, the other members get an email.

If you restore a backup from these 7 days, the farm is still to be deleted on the same date. If that date has passed, AgFieldHub deletes it with the next daily cleanup, which can run a minute after the start. To keep the farm, an owner has to cancel the deletion before that, or you restore a backup from before the deletion.

## Deleting accounts

Users can delete their account in the settings, and admins can delete any account under "Users", "Manage". The account is locked at once and deleted after 7 days. Until then, the user or an admin can cancel this.

Each farm without other members is deleted with the account, with all its fields, versions and devices. A farm with other members stays. If nobody else owns it, users choose a new owner, or delete the farm too, when they delete their account. When an admin deletes the account, the person who joined first becomes an owner.

Backups made earlier still contain the account. The daily and weekly backups are deleted after about five weeks. Backups made before updates stay until two newer ones exist, which can take much longer. Copies in other places stay until you delete them.

If you restore a backup from before the deletion, the account is back. Delete it again.

## Legal pages

If other people use your server, laws on data protection may require a privacy policy, and some countries a legal notice. "Administration", "Server" offers a template for each. The templates are a starting point and not legal advice.
