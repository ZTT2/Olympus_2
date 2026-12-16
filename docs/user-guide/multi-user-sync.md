# Multi-user sync

Several computers can share one set of records through a sync service. Each person signs in to Olympus as their own account, and that account syncs as itself. This page covers connecting a computer, the first sync, the sync status in the sidebar, sync conflicts, devices and disconnecting.

## Who can see it

- **Administrators** open **Administration** and choose the **Multi-user Sync** tab. They can do everything on this page, including **Set Up Server** and the first sync.
- **Every other account** (physicist, trainee or client) finds the same cards at the foot of [Settings](settings.md). They can connect their own account, sync, see their devices and disconnect. **Set Up Server**, the server address and the first sync are hidden for them: an administrator does those first. Until then, the page says "An administrator uploads this computer's records to the sync service or joins it first, in Administration › Multi-user Sync."

The sync status in the sidebar shows only while the signed-in account syncs on this computer.

Each account's changes wait for that account's own sync. If several people share a computer, a change you make is sent the next time Olympus syncs while you are signed in, not when someone else is. So connect your own account on every computer you work on. The first sync of a physicist or administrator after a client or trainee synced on the same computer takes longer: it brings every record again, once.

## Set up a new sync service

Do this once, on the computer that holds the real records, as an administrator. You need the address of the sync service and the setup secret it was started with.

1. Open **Administration** and choose the **Multi-user Sync** tab. The **Connect to a Sync Service** card is shown while this computer is not connected.
2. Enter the **Server address** (for example https://sync.example.org). The address must be https; plain http works only for a service on this same computer.
3. Check **This computer's name**. It is shown in the devices list and starts as this computer's name.
4. Enter **Your password on the sync service**. For a new service, this becomes your password there.
5. Under **A new sync service**, enter the **Setup secret** and click **Set Up Server**. Your account becomes the first administrator of the empty service, and this computer connects as it.
6. The page now says "Nothing syncs yet." and asks the service whether it is empty. When it is, click **Upload This Computer's Records** and confirm "Upload this computer's records?" with **Upload**. Every record on this computer is sent to the service and becomes the shared copy that other computers join. It can take several minutes and Olympus stays usable. If it stops, run it again: nothing is sent twice.
7. When it ends you see "Uploaded N records. Other computers can join now." The page then shows the status, **Sync Now** and the devices.

## Connect another computer

**On a new computer, anyone with a sync account can do it from the sign-in screen.** A new installation shows **Sign in with a sync server**, ticked, with the server address filled in (`https://sync.olympusmedicalphysics.com`; type another one if yours differs). Sign in with your own sync username and password: the computer joins the shared records and opens. Only `https://` addresses are accepted. The default administrator account of the new computer still signs in locally. A computer that already has its own records does not offer this: an administrator joins it as below.

An administrator can also join a computer from Administration:

1. On the new computer, sign in as an administrator and open **Administration**, then **Multi-user Sync**.
2. Enter the **Server address**, check **This computer's name**, enter **Your password on the sync service** and click **Connect**.
3. The page now says the sync service already has records. Enter your password again if asked, then click **Join** and confirm "Join the sync service?" with **Join**.
4. Joining replaces this computer's database with the service's records. The current database is kept in the Backups folder as a "before joining" backup, so it can be restored (see [Admin](admin.md)). If the join fails, the database is put back. When it works, everyone is signed out.
5. Each person then signs in with their **sync password**, the password their account has on the sync service. This first sign-in is checked with the service, so the computer needs to be online. After that, the password works here offline too.

## Connect your own account

Physicists, trainees and clients do this once the computer has joined the service.

1. Open **Settings** and scroll to the Multi-user Sync cards at the foot.
2. The **Server address** is the one an administrator saved for this computer; you can't change it. Check **This computer's name**, enter **Your password on the sync service** and click **Connect**. The page says you are signing in as the account that is signed in.
3. When it works you see "Connected to <address>." and the **Sync Service** card appears.

If the computer has not joined yet, an administrator must do that first.

## The sync status

While your account syncs, the sidebar shows a badge near the account menu. It says one of:

| Badge | What it means |
|---|---|
| **Synced 10:42** | The last run worked. It shows the time, or the date if the run was not today. |
| **Syncing…** | A run is going now. |
| **Offline** | The sync service could not be reached. Changes stay on this computer until the next sync. |
| **Sync problem** | The last run stopped with an error. Click the badge to read why. |
| **Not synced yet** | This computer has not completed a run yet. |

When there are sync conflicts, the badge adds their number, for example "Synced 10:42 · 2 conflicts". An administrator's count includes every conflict on this computer; every other account counts its own.

Click the badge to open the **Multi-user sync** flyout. It shows the status, the details (when it last synced and, after a failed run, why), **Sync Now** and the list of conflicts.

Olympus syncs by itself every 5 minutes while you are signed in, and once more when Olympus closes. After a run that is offline or fails, it waits longer before trying again. Click **Sync Now** (in the flyout or on the **Sync Service** card) to send your changes and fetch everyone else's straight away.

## Files and image series

Files that records hold travel with them: unit reports, photos, shielding verification photos and image series. A record is sent to other computers only once its files are on the sync service, so nobody receives a report whose file they can't open. A file arriving here is checked before it is used; if it doesn't match what was sent, the record shows it as missing and the next sync tries again. A download that drops carries on where it stopped.

Image series can be large, so they come to this computer only when someone opens them here. In a unit's **Images** list, a series from another computer shows **Not downloaded yet**. Open it in the viewer and it downloads, with "Downloading this series from the sync service: N %" in the viewer's status line; after that it stays on this computer. Without a connection, the viewer says "Not available offline" and opens nothing.

When another computer deletes a record, its file is removed here too, unless another record here still uses the same file.

A calendar task attachment travels inside its task and must be 10 MB or less. Olympus refuses a larger one when you add it; a task that already holds one stays on this computer and shows as **Too large** in the conflicts list.

## Sync conflicts

Sometimes a change you made here does not end up as the shared version. The **Sync Conflicts** card lists them. Each row shows the kind, the record, what differs and when; an administrator also sees whose change it was. Every other account sees its own conflicts, and an administrator sees all of them.

| Kind | What it means |
|---|---|
| **Lost** | Another computer saved a later change, so its version is the one kept everywhere. The row lists what is different here. "Not sent: rows you added" means that this computer had an incomplete list of the record (for example who was told of a dose), because a client or trainee account synced here before you. |
| **Duplicate** | Another record on the sync service already has this name. |
| **Rejected, still linked** | Not deleted: another record still points to it. |
| **Rejected** | The service refused the change. The row says why, for example that it was signed or amended on another computer first, that it holds a signed record, or that this account may not change it. |
| **Could not be read** | A change from the sync service could not be read here and was skipped. |
| **Kept** | Deleted on another computer, but kept here because a record under it has a change still to send. |
| **Kept, restored** | Kept here, and sending its change put it back for everyone. |
| **Kept, then deleted** | Kept here until its change was sent, then deleted as the other computer asked. |
| **Too large** | The change is too large to sync, for example a calendar task with an attachment over 10 MB. It stays on this computer. |

What you can do with a row:

- **Keep** takes the conflict off the list and leaves the record as it is here. It works for every kind.
- **Save Photo…** (for a photo that was not filed because another computer signed the test first) saves the photo to a file and takes the row off the list. The signed test does not change.
- **Use This Version** (for a lost change) puts your version back. Olympus asks "Use your version?"; confirm with **Use This Version**. The next sync sends it to every computer as the newest change, and the other computer's version is replaced. For "Not sent: rows you added", your rows go next to the ones that the record has now. The record's history notes that you did. If the version kept everywhere is signed, Olympus says "The version kept everywhere is signed, so yours can't replace it. Amend the record instead."
- **Rename** (for a site or unit held back as a duplicate) gives the record another name. Type it in **New site name** or **New serial number** and click **Rename**. The record is sent again at the next sync. If the duplicate is not one you can rename here, rename it where it is edited, then sync.

## When a record changes on another computer

If you have a site, unit, test or shielding design open in its editor and another computer changes it, a banner appears: "Changed on another computer by <name>. Reload to see it; your unsaved changes here are dropped." The name is left out when it is not known.

Click **Reload** to show the record as it is now. Anything you had not saved in the editor is dropped. A record you have not saved yet never shows the banner.

## Devices and Revoke

The **Devices** card lists every computer that has signed in to the sync service: its name, the account, and when it was last seen ("Last seen ...", "Never seen" or "Revoked"). This computer is marked "(this computer)". Every other account sees its own devices; an administrator sees everyone's. The reload button refreshes the list.

Click **Revoke** to stop a lost or unused device syncing. It must sign in again to sync. You cannot revoke this computer; use **Disconnect** for that.

## Expiring links

An expiring link opens one signed report, or asks a service engineer about one follow-up, in a browser and without an account. Anyone who has the link can use it until it ends.

1. An administrator ticks **Staff can make expiring links**. It is off at first. When it is off, no link works.
2. Staff make a link from a signed test (**Share Report Link…**) or from a follow-up (**Ask Service Engineer…**).
3. The card lists every link: who made it, how often it was opened, its end, and why an ended link stopped.
4. Click **Revoke** to end a link at once.

A link also stops when its record is deleted or reopened, when the follow-up moves to another unit or site, and while the account that made it is suspended. Turning the setting off ends every open link for good, also when you turn it on again.

## Sync check

On the **Sync Service** card, **Save Sync Check…** saves a text file listing every record that syncs on this computer, with a fingerprint of each. Two computers that are in step save the same list, and the sync service makes the same list of what it holds. Compare them with `deploy/compare-sync-checks.ps1`; the pilot (`deploy/pilot.md`) does this at the end of its week. A client computer holds only its own sites, so its list is shorter.

## Disconnect

On the **Sync Service** card, click **Disconnect**. An administrator's Disconnect signs this computer out of the sync service and forgets the address and every account's sign-in here (it remembers which service it joined: this database never syncs with another one), so each person connects again afterwards; anyone else's signs out only their own account, and everyone else on this computer keeps syncing. The records stay here, and nothing syncs until you connect again. Connecting again carries on where it stopped. If the service cannot be reached, the computer still disconnects and its device simply lapses there.

## Messages and problems

| Message | What to do |
|---|---|
| Connected to <host>. | Nothing. |
| An administrator connects this computer to a sync service first. | Ask an administrator to connect and join this computer, then connect from Settings. |
| The sync service at <host> is set up with <name> as its first administrator. | Next, upload this computer's records. |
| Uploaded N records. Other computers can join now. | Nothing. |
| The upload stopped: ... Run it again to carry on. | Click **Upload This Computer's Records** again. Nothing is sent twice. |
| Disconnected. Nothing syncs on this computer until you connect again. | Connect again when you want to sync. |
| <device> (<account>) is revoked. It must sign in again to sync. | Nothing. |
| Sync isn't set up for the account that is signed in. | Connect this account first. |
| Sign in to Olympus first. | Sign in, then try again. |
| The sync service could not be reached. Check the address and that this computer is online. | Check the **Server address** and the network. |
| The sync service did not answer in time. | Try again in a moment. |
| The sync service could not be reached; changes stay on this computer until the next sync. | Nothing: it tries again by itself, or click **Sync Now**. |
| Only an administrator account can set up a sync service. | Ask an administrator. |
| The setup secret is wrong. | Check the **Setup secret** with whoever started the service. |
| The sync service was started without a setup secret, so it can't be set up from here. | Ask whoever runs the service. |
| The sync service is already set up; connect with an account instead. | Use **Connect**, not **Set Up Server**. |
| The user name or password is wrong. | Retype your sync password. |
| This account must choose a new password before it can sync. | Choose a new password (see [README](README.md)), then connect. |
| Too many sign-in attempts; try again later. | Wait, then try again. |
| The sync sign-in has expired or was revoked; sign in again. | Click **Connect**, or disconnect and connect again. |
| The sync service refuses an installation whose database is not encrypted. | Ask an administrator. |
| This installation is not signed in to the sync service. | Click **Connect**. |
| It needs a newer Olympus on this computer to sync. | Update Olympus on this computer. |
| This computer is connected to a different sync service than the one it joined. Disconnect and join again. | Nothing was sent or fetched. Check the **Server address** with whoever runs the service: a restored service keeps its identity, a new or another practice's service does not. If this computer must move to that service, an administrator disconnects it and joins that service, which replaces this computer's database (the old one is kept as a backup). |
| The sync service refused the request (<code>). | Try again; if it repeats, ask an administrator and check the log. |
| The sync settings could not be read. / The sync settings could not be saved. | Check that the data folder is writable. |
| Saved the sync check of N records to <file>. | Nothing. |
| The sync check could not be saved. | Choose another folder; the log says why. |
| The conflict could not be removed from the list. | Try **Keep** again. |
| Sync can't be set up while the database is locked. | Unlock the database first (see [Admin](admin.md)). |
| Not available offline: this series' images are on the sync service and download when this computer is online and connected. | Connect to the network (and to the sync service), then open the series again. |
| Some of this series' images could not be downloaded; they are shown as missing. | Open the series again later. |
| An attachment in this record is over 10 MB, the most the sync service takes. | Remove the attachment or replace it with a smaller one; the task is then sent at the next sync. |

## Related pages

- [Admin](admin.md) — backups, including the "before joining" backup, and restoring.
- [Settings](settings.md) — where physicists, trainees and clients find the same cards.
- [Equipment Manager](equipment-manager.md) — sites and units, which show the changed-on-another-computer banner.
- [README](README.md) — signing in, including online sign-in on a joined computer.
