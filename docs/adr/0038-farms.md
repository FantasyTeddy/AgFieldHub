# ADR-0038: Farms with members

- Status: Accepted
- Date: 2026-12-30

## Context

Fields and devices belong to one account. Several people who work on the same farm must therefore share one login. Fields can also not be given to others, such as a contractor or a neighbour.

Options considered:

- **Sharing between accounts:** the owner offers single fields to other people. For people of the same farm, every new field would have to be shared again. Farms would later need a second change of who owns a field.
- **Communities:** everyone keeps their own fields, and all members can see and change all of them. Fields of the same name clash in AgOpenGPS, which uses the name as the folder. It is unclear what happens to the fields of a member who leaves.
- **Farms:** fields and devices belong to a farm, and its members work with them together.

For permissions within a farm, no roles, two roles, an additional role that can only view, and single permissions for each member were considered.

## Decision

### Farms

- Fields and devices belong to a farm, not to an account. A device reads and writes the fields of its farm.
- A new account gets a farm of its own, unless it is created with an invitation to a farm. Existing accounts get one with their fields and devices.
- These farms are called "My farm", in the person's language. An owner can rename a farm at any time; the first invitation asks for a name.
- An account can be a member of several farms, and can create further farms.
- The devices of a farm work as long as one of its members has an active account.
- Fields and devices are not moved between farms in the first version.
- Fields will be shared between farms, not between accounts. This follows in a later version, with its own record.

### Roles

- A member has one of two roles. A farm can have several owners.

| | Member | Owner |
|---|---|---|
| See all fields and their history | Yes | Yes |
| Restore versions, resolve conflicts, handle notices and attention entries | Yes | Yes |
| Move fields to the trash and restore them | Yes | Yes |
| Delete fields permanently | No | Yes |
| Manage devices and their keys | No | Yes |
| Invite and remove members, and change their role | No | Yes |

- The roles of the server, admin and user, stay as they are. An admin does not see the fields of farms they are not a member of.

### Joining and leaving

- An owner invites a person by email address. The person joins with their account or creates one with the invitation, also if accounts are otherwise created only by invitation of an admin. The admin can switch off that owners bring in people without an account.
- When a member leaves or is removed, the fields, the devices and the history stay with the farm.
- If the last owner who can log in deletes their account and the farm has other members, they first make another member an owner, or choose to delete the farm too. A farm without other members is deleted with the account.
- If an admin deletes the account of the only owner, the person who joined first, of those who can log in, becomes an owner once the account is deleted for good.
- An owner can delete a farm. It is locked at once and deleted permanently after 7 days, as an account is. Until then, an owner can cancel the deletion.
- After an account is deleted, the history of its farms shows "Deleted account" instead of the person.

## Consequences

- For someone who works alone, nothing changes.
- A farm sees at once every field any member or device adds. Nothing has to be shared within a farm.
- The conflict detection does not change: it compares devices, not accounts.
- Members can move fields to the trash, because the `develop` branch of AgOpenGPS does so when a field is deleted on a tractor, and the server cannot tell who drives it. The trash keeps the field.
- A key can be read in AgOpenGPS on the tractor. After removing a member who had access to a tractor, an owner can replace its key.
- AgOpenGPS stores one key, so a tractor works with one farm at a time.
- To bring existing fields into another farm, a tractor gets a key of that farm and uploads its fields again. They start there with a new history; the old one stays in the former farm.
- **Known limitation:** this works with AgOpenGPS 6.8.6. The `develop` branch skips fields it already uploaded to the same server and that have not changed since. It compares the server's address, not the key, so it does not notice the other farm (source: `AgShareUploader.cs`).
- An account can be without a farm, for example after it was removed from its only one. It can then create one.
- The external id of a field is scoped to the farm instead of the user ([ADR-0008](0008-field-versioning-conflicts-and-deletion.md)).
- Every place that looks up fields, devices, the activity log and duplicates by account must use the farm instead. Existing data is migrated.
- More roles can be added later.
