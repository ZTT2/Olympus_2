# Admin

Admin (Administration in the account menu) is where an administrator manages accounts, backs up and restores the database, sets the practice brand and standard test intervals, reads the audit trail and adds or removes demonstration data.

## Who can see it

Only Administrator accounts see **Administration** in the account menu at the bottom of the sidebar. The page has five tabs: **Accounts**, **Backups**, **Practice**, **Data** and **Multi-user Sync**. Anyone else who reaches the page sees "Administration is only available to administrator accounts."

## Add an account

1. On the **Accounts** tab, under **User Accounts**, click **Add Account** (tooltip "Add an account").
2. Enter a **Username** and choose an **Access level** (Administrator, Physicist or Client).
3. Enter a **Password** and **Confirm password**. Leave **Make them choose a new password when they next sign in** ticked so the person picks their own at first sign-in.
4. Optionally fill in **First name**, **Last name**, **Title**, **Role** (job title), **Email** and **Phone**.
5. For a Client account, tick the sites under **SITES THIS CLIENT CAN VIEW**. **Select all** and **Clear** help with long lists. The client sees only those sites, and their units, shielding designs and reports, in the [Client Report Viewer](client-report-viewer.md), and cannot change anything. If there are no sites yet, add them in the [Equipment Manager](equipment-manager.md) first.
6. Select **Save**.

## Edit, reset or delete an account

- Select an account in the list (or type in "Filter accounts"), then click **Edit** to change its details, access level or sites.
- **Reset Password** (tooltip "Reset the selected account's password") opens "Reset Password for <username>". Enter and confirm a temporary password, keep the tick box if they must choose their own, and select **Save**.
- **Delete** asks for confirmation. There must always be at least one administrator, and you cannot delete the account you are signed in with.
- The reload button refreshes the list.

## Back up and restore the database

All of this is on the **Backups** tab.

1. Under **Automatic backups**, tick **Back up automatically when Olympus starts**, and optionally **Also back up when Olympus closes, if anything changed**. Set **At most every (hours)** and **Automatic backups to keep**. A line under the title summarises the settings.
2. **Back Up Now** saves a manual copy in the Backups folder. Manual backups are kept until you delete them. The list under **Backups in the Backups folder** shows each backup as Automatic, Manual or Before restore (the safety copy taken before a restore). The folder button on that header opens the Backups folder.
3. **Export Database Copy…** (under **Export a copy**) saves the database to a file and folder you choose, such as a USB drive. Olympus refuses to write over the database it is using, over a database that is open, or over a file that is not a database; an earlier copy with the same name is replaced only once the new copy is complete.
4. To restore, select a backup in the list and choose **Restore Selected**, or choose **Restore From File…** (under **Restore**) for a file elsewhere. Olympus checks the file first, then asks "Restore the database?". Changes made since that backup are lost, a safety copy of the current database is saved first, and everyone is signed out afterwards. If the backup was made on another computer, Olympus first asks for that computer's recovery key (see below).

### Pilot copy

For the multi-user sync pilot (`deploy/pilot.md`), **Save Pilot Copy…** (under **Pilot copy**) saves a copy of the database like **Export Database Copy…**, but with every dose report and every artifact image series taken out, with their audit entries, and the file rebuilt so nothing of them is left in it. This database is not changed. Restore the copy on the pilot computer with **Restore From File…** and the recovery key. Olympus refuses it while this database is connected to a sync service.

### Recovery key

The database is encrypted with a key that Olympus keeps on this computer. The **recovery key** is that same key written out as 55 letters and digits in 11 groups of five. Backups and database copies you export are encrypted with it too, so the recovery key is how you open them on another computer.

- The first time an administrator signs in after the database is encrypted, Olympus shows the recovery key once. Choose **Copy** or **Save to File**, tick that you have saved it, then choose **Done**.
- To see it again, go to **Backups** and choose **Show Recovery Key…**, then enter your password.
- Keep it away from this computer, for example in the practice's password manager or printed in a locked drawer. Anyone who has the key and a copy of the database can read it.
- Restoring a backup made on another computer asks for that computer's recovery key (the "Recovery Key Needed" box). The restored database is encrypted again with this computer's own key.

Photos, attached reports and DICOM series in the Assets folder are not encrypted.

### If Olympus asks for the recovery key

If this computer has no key that opens the database, for example after you move the data folder to another computer or sign in with a different Windows account, Olympus shows **Unlock Database** instead of the sign-in page. Enter the recovery key and choose **Unlock**. Olympus remembers the key on this computer, so you are only asked once. If nobody has the recovery key, the database cannot be opened: restore a backup that this computer can open instead.

The **Database** panel on the **Data** tab shows which database is open (production or test), its path and size, and the number of records in the main tables.

## Back up the assets

The database backups include shielding verification photos, which are also saved as a Backup assets file beside each backup. The **Asset Backup** section of the **Backups** tab copies new and changed files of the asset folder (photos, attached reports, image series) to a folder you choose, such as a backup drive. It writes to a folder called "Olympus Assets" inside it and never deletes anything there.

1. Click **Choose Folder…** and pick the destination.
2. Click **Back up assets now**. Progress is shown below the button.
3. Optionally tick **Also back up the assets after each automatic backup**.

The section also shows the last asset backup time and how much storage image series and the asset folder use.

## Set the practice brand

On the **Practice** tab, **Practice Brand** is the letterhead printed at the top of test, visit, shielding and dose reports. Enter the **Practice name** and up to three contact lines (**Contact line 1** to **Contact line 3**: address, phone, e-mail, web), then click **Save**. Under **LOGO**, click **Choose logo…** to pick a PNG or JPEG (at most 2 MB, at least 600 px wide); a new logo is saved at once. **Remove logo** clears it. **PREVIEW** shows the letterhead. Leave it empty to print reports without one ("No letterhead: reports print without one.").

## Set standard test intervals

On the **Practice** tab, under **Test Intervals**, choose how often each modality is due for testing, counted from its latest completed test. The default is every 12 months. Choose **Not scheduled** to stop a modality appearing as due. For an interval that is not in the list (for example 14 months for mammography), choose **Custom…**, type the number of months (1 to 120) and click **Apply**. A unit can have its own interval in its editor. Units due within 30 days or overdue are listed on the [Dashboard](dashboard.md). Changes save as soon as you pick them.

## Set the idle lock

On the **Data** tab, **Idle Lock** sets how long this computer can sit without keyboard or mouse use before Olympus locks: **After 5 minutes** up to **After 60 minutes**, or **Off**. The default is 15 minutes. A new choice is saved at once and applies at once. The setting is for this computer only: it does not sync to other computers.

When Olympus locks, the screen shows **Olympus is locked** with the name of the person who is signed in. Nothing is lost: the open page, unsaved work, running simulations and sync carry on behind it, and windows that show images are hidden until it unlocks.

- **Unlock** (or Enter) needs the signed-in person's own password. After 5 incorrect passwords Olympus signs them out.
- **Sign Out Instead** signs out so that another person can sign in. If the open page has unsaved work, or a simulation is running, Olympus asks first; if you cancel, Olympus stays locked.
- Administrators have no other way past the lock.

Olympus never locks while a Sim Med scenario is running, and it never covers the patient monitor or the Sim Med panel windows, which show only simulated data.

## Read the audit trail

On the **Data** tab, click **Audit Trail** (tooltip "Who changed what and when") to see who changed what and when, with old and new values. The newest 2000 entries are shown, and you can type in the filter box (user, record, field or value). Entries cannot be edited.

## Add or remove demonstration data

These buttons are on the **Data** tab, under **Folders and Demonstration Data**.

- **Add Demonstration Data** adds five made-up facilities in five states — Cedar Ridge Regional Medical Center (Colorado), Lakeshore Community Hospital (Michigan), Summit Outpatient Imaging (Tennessee), Bellwether Women's Imaging Center (Georgia) and Pinecrest Multi-Specialty Clinic with its dental suite (New Mexico) — and about 200 made-up units of every modality (serial numbers starting DEMO-). Every facility and unit has a picture in the Equipment Manager (drawn illustrations, not photos of real places or equipment). Units are linked to reference models with their capability fields filled in, and each has one to three years of tests on the practice suites, made from the readings of real completed reports with small changes: most are signed, a few are still in progress, about one in twelve has a failing result with its follow-up. Their reports open from the unit's tests as usual. It also adds test equipment, QC, dosimetry reports, site contacts, calendar tasks, shielding designs and synthetic image series.
- An existing reference model of the same make and model is used as it is; only its empty capability fields are filled in.
- **Remove Demonstration Data** asks "Remove the demonstration data?" and removes exactly those units, their tests, pictures and the reference models added with them, empties the capability fields it filled in, and removes the facilities once nothing else is at them. Nothing else changes.

## Open the data and log folders

On the **Data** tab, **Open Data Folder** opens the folder holding the database, backups and settings. **Open Log Folder** opens the daily log files (the last 14 days are kept), which hold the details of any error.

## Multi-user sync

The **Multi-user Sync** tab connects this computer to a sync service so several computers share one set of records. An administrator sets up the service and does the first sync (uploading this computer's records, or joining); everyone else connects afterwards. See [Multi-user sync](multi-user-sync.md). Joining replaces the database and keeps a "before joining" backup in the Backups folder.

## Messages and problems

| Message | What it means | What to do |
|---|---|---|
| Account created / Account saved / Account deleted | The change was made. | Nothing. |
| Password changed for <username> | The temporary password is set. | Give it to the person. |
| The passwords don't match. | Password and confirmation differ. | Retype both. |
| Enter a password. / Passwords need at least 5 characters. / Passwords can't start or end with a space. | Password rule not met. | Choose another. |
| Could not save the account: ... | The account could not be saved. | Read the reason and correct it. |
| Could not load accounts: ... | The list failed to load. | Click the reload button; check the log. |
| Database backed up to <file> / Database backed up (<file>) | A backup was made. | Nothing. |
| Saved <file> without its N dose reports (and M artifact series). Restore it on the pilot computer with the recovery key. | The pilot copy was made. | Restore it on the pilot computer (`deploy/pilot.md`). |
| This database is connected to a sync service. Make the pilot copy from a database that has never synced. | The pilot copy is refused once the database syncs. | Make it from the computer that holds the real records before it syncs. |
| Backup failed: ... | The copy could not be written. | Check the destination has space and is writable. |
| This file can't be restored. ... | The chosen file failed the check. | Choose another backup. |
| Restore failed: ... | Restoring stopped. | Check the log; the safety copy is in the Backups folder. |
| The backup settings could not be saved. | Automatic backup settings were not stored. | Check the data folder is writable. |
| No backups in the Backups folder yet. | Nothing to restore from the list. | Click **Back Up Now**. |
| Assets backed up: ... | The asset backup finished. | Nothing. |
| The asset backup didn't complete: ... | It stopped early. | Read the reason, then run it again. |
| The asset backup failed: ... | An error occurred. | Check the destination and the log. |
| Could not load the test intervals: ... / Could not save the interval: ... | The interval could not be read or stored. | Try again; check the log. |
| The data folder / backup folder / log folder could not be opened. | Olympus could not start your file manager. | Open the folder by hand. |
| Could not add / remove the demonstration data: ... | The action failed. | Check the log. |

## Related pages

- [Settings](settings.md) — your own profile and password.
- [Equipment Manager](equipment-manager.md) — add sites before assigning them to a client.
- [Client Report Viewer](client-report-viewer.md) — what a client account sees.
- [Multi-user sync](multi-user-sync.md) — connect computers, the first sync, conflicts and devices.
- [README](README.md) — signing in and the forced password change.
