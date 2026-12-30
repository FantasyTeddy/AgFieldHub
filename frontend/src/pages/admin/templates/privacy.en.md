_This template describes what AgFieldHub does. Complete the parts in [square brackets], check that everything fits your server, and delete this paragraph._

## Who is responsible

[Name]

[Address]

[Email address]

## What this server does

This server runs AgFieldHub, a program that stores and synchronizes field data from AgOpenGPS.

## What is stored

- **Account:** your name, your email address, your password in a form that cannot be read back (a hash), failed logins in a row, when the account was created, whether it is confirmed, disabled or due to be deleted, whether you are an administrator, and your settings such as language and units.
- **Sessions:** when you logged in and until when the login is valid. A login ends after 30 days without use.
- **Farms:** which farms you are a member of, since when, and whether as an owner.
- **Devices:** the names of the devices of a farm, when each one last connected, and their keys in a form that cannot be read back.
- **Field data:** what the devices of a farm upload, such as field names, boundaries and guidance lines with their positions, with all earlier versions, and a history of which device or person changed what and when.
- **Invitations:** the email address of an invited person, until the invitation is accepted or withdrawn.
- **Log files:** technical messages, which can contain IP addresses and email addresses. They are deleted after [7] days. [If the system keeps the output of the program too, for example Docker or the system log: how long]

Your data is used only to provide this service.

## Who can see the data

The members of a farm see all its fields and their history. They also see the name and email address of the other members, and who changed what and when. Other users see none of this. The administrators see your name, your email address, when your account was created, its state (for example disabled or due to be deleted) and how many fields and devices the farms you own have. They also see the email addresses of persons invited by an administrator. The owners of a farm see those of persons invited to the farm. Whoever runs the server has technical access to everything stored on it.

## Backups

The server makes daily backups of all data. They are kept for up to about five weeks; backups made before updates can be kept longer. Deleted data stays in the backups until they are deleted. [Where copies of the backups are kept]

## Cookies

AgFieldHub uses only cookies that it needs to work: for your login and to protect against forged requests. Your browser also remembers whether you use the light or dark appearance. There is no tracking and no advertising.

## Maps

Map images come from OpenStreetMap. When you open a page with a map, your browser loads them from the servers of the OpenStreetMap Foundation, which receive your IP address, the address of this server and the area you look at. See the [privacy policy of the OpenStreetMap Foundation](https://osmfoundation.org/wiki/Privacy_Policy).

## Email

[Delete this section if email is not set up.] Emails about your account, such as invitations, links for a new password and messages about deletions, are sent through [email provider].

## Where the server is

[Hosting provider and country, or "The server is at the address above."]

## Deleting your account

You can delete your account in the settings. It is locked at once and deleted for good after 7 days, together with each farm that has no other member, with all its fields, versions and devices. You can cancel the deletion until then. A farm with other members stays. Its history then shows what you did without your name.

## Your rights

You can ask which data about you is stored, and have it corrected or deleted. Write to the address above. You can also complain to a data protection authority. [Authority in your country]

[Date]
