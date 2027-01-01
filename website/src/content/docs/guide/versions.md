---
title: Versions and conflicts
description: The history of a field, changes by several devices, and the trash.
---

Every upload that changes a field creates a new version. Earlier versions are kept. An upload without changes creates no version, and differences of up to 1 cm do not count as a change.

## Going back to an earlier version

The page of a field lists its versions under "History". Choose one to see on the map how it differs from the current version, and "Restore" to use it again. This creates a new version; nothing is deleted.

Devices receive the restored version only when they download the field again. If a device uploads its own copy before that, it can replace restored parts.

## When several devices change a field

AgFieldHub compares each upload part by part: the name, the reference point, the boundary, and each guidance line. If two devices changed different parts, both changes are kept. For example, one device can add a guidance line while another one changes the boundary.

If the same part was changed, it depends on what the device knew:

| Shown as | What happened | What you can do |
|---|---|---|
| Conflict | A device changed a part without knowing that it had been changed on another device or in the web interface. The last upload is in use | Choose a version for each part |
| To check: replaced a change | A device replaced a change that it may have known. The upload is in use | Keep the upload, or restore the replaced version |
| To check: not applied | An upload had different values, and it is not clear whether they are on purpose. The current values stay | Keep the current values, or use the uploaded ones |

The overview lists what is open. Until you decide, devices can keep working with the field and download the version in use. After a decision, download the field again on the devices.

With a conflict or a replaced change, both versions stay in the history, whatever you choose. Values that were not applied are not in the history: after "Keep the current values", they exist only on the device that uploaded them, until it downloads the field.

## Possible duplicates

Fields that have the same name or overlap are shown as possible duplicates. This happens, for example, when a field was created on two devices separately. AgFieldHub never merges them.

If it is the same field:

1. Upload the field from all devices.
2. Keep the one with the guidance lines you need. They are not carried over to the other one.
3. Move the other one to the trash.
4. Download the remaining field on the devices. If a device has the other one under a different name, delete it there. Otherwise, its next upload brings it back from the trash.

Deleting a field in AgOpenGPS also deletes what exists only on that device, such as the worked area and flags.

If they are different fields, choose "Not the same field". A device can have only one field with the same name, as AgOpenGPS stores each field in a folder with its name: downloading one replaces the other.

## Deleted fields

"Move to trash" on the page of a field removes it from the list of the devices. It stays in the trash until it is restored, with its full history, or deleted permanently. The trash is never emptied automatically, and only owners of the farm can delete fields permanently.

Devices that have the field keep it. If one of them uploads it again, the field comes back from the trash and is shown under "To check". If it was deleted permanently, the upload creates a new field.

Deleting a field in AgOpenGPS 6.8.6 removes it only from that device. Development versions after 6.8.6 also move it to the trash in AgFieldHub.
