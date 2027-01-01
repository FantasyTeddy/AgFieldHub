---
title: Farms and members
description: Work on the same fields with other people, invite them and choose their role.
---

Fields and devices belong to a farm. All devices of a farm share its fields, and all its members see them.

Each new account gets a farm called "My farm", except when it is created with an invitation to a farm. For someone who works alone, nothing needs to be set up. An account can be a member of several farms. The menu under the name of the farm changes between them and creates new ones.

## Members and owners

"Manage farm" is in the same menu. There, owners rename the farm, invite people, remove them, and change their role:

| | Member | Owner |
|---|---|---|
| See all fields and their history | Yes | Yes |
| [Import fields](import.md) | Yes | Yes |
| Restore versions and resolve conflicts | Yes | Yes |
| Move fields to the trash and restore them | Yes | Yes |
| Delete fields permanently | No | Yes |
| Manage devices and their keys | No | Yes |
| Manage members, and delete the farm | No | Yes |

A farm can have several owners.

## Inviting someone

An invitation is a link that works once, for 7 days. If email is set up on the server, AgFieldHub sends it. Otherwise, the owner passes it on. Someone without an account creates one with the link, unless the admin of the server has switched this off.

## When someone leaves

When a member leaves or is removed, the fields, the devices and the history stay with the farm. The devices keep their keys: if the person still has a device or has seen its key, replace the key under "Devices".

If you delete your account, each farm without other members is deleted with it.

## Deleting a farm

An owner can delete a farm under "Manage farm". It is locked at once, its devices can no longer synchronise, and it is deleted after 7 days with all its fields, versions and devices. Until then, an owner can cancel this. If email is set up on the server, the other members get an email.
