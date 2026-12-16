# Admin

Admin (Administration in the account menu) is where an administrator manages accounts, backs up and restores the database, sets the practice brand and standard test intervals, reads the audit trail and adds or removes demonstration data.

## Who can see it

Only Administrator accounts see **Administration** in the account menu at the bottom of the sidebar. The page opens with a header ("Administration") and six tabs, grouped by job: **Accounts** (with the number of accounts), **Practice**, **Backups and recovery**, **Security**, **Multi-user Sync** and **Maintenance**. Only the accounts are read when the page opens; each other tab is read the first time you open it (grey placeholder rows show meanwhile). The header's one main button follows the tab: **Add Account** on Accounts, **Back Up Now** on Backups and recovery. **Reload** (F5) is in the header's ⋯ menu. Anyone else who reaches the page sees "Administration is only available to administrator accounts."

## Find an account

Above the accounts table is the filter bar: type in "Filter accounts" (Ctrl+F) to find a username, name, title, role or access level, or use the chips:

- **Needs attention** (with how many) keeps the accounts with a warning in their **State**: **Must change password**, **No sites assigned** (a client) or **Not signed in for 90+ days**.
- **Access** keeps Administrators, Physicists, Clients or Trainees.

**Access** shows as a pill (Administrator, Physicist, Client, Trainee). **State** also shows "<release> pinned" for an account pinned to a test suite release.

## Add an account

1. On the **Accounts** tab, click **Add Account** in the header (Ctrl+N). The account editor opens in a side panel beside the table.
2. Enter a **Username** and choose an **Access level** (Administrator, Physicist, Client or Trainee).
3. Enter a **Password** and **Confirm password**. Leave **Make them choose a new password when they next sign in** ticked so the person picks their own at first sign-in.
4. Optionally fill in **First name**, **Last name**, **Title**, **Role** (job title), **Email** and **Phone**.
5. For a Client account, tick the sites under **SITES THIS CLIENT CAN VIEW**. Type in **Search sites** to find one in a long list; the count beside the heading says how many are ticked ("12 of 31 sites"). **Select all** and **Clear** tick or untick every site. The client sees only those sites, and their units, shielding designs and reports, in the [Client Report Viewer](client-report-viewer.md). If there are no sites yet, add them in the [Equipment Manager](equipment-manager.md) first.
6. To show a contact only its own modalities (for example CT), turn on **Only some modalities** and tick them. The contact then sees only those units, with their reports, QC, follow-ups, visits and messages, in the app, on the web page and in emails. The limit starts at the next sync of the contact's computer.
   - Before you set a limit, update each computer of the contact to Olympus 2.97.0 or later. An older version can keep rows outside the limit on that computer.
   - The limit also changes the site's emails. When one account of a site has a limit, a contact of that site who has no account gets no email about a conversation for the whole site or for another modality. The sync service can not know whose address that is. Give such a contact an account, or write to it yourself.
7. Select **Save** (Ctrl+S). **Cancel** or Esc closes the panel; with unsaved changes it asks first.

## Edit, reset or delete an account

- Point at an account (or select it): **Edit** (the pencil, F2, Enter or a double-click) opens it in the side panel, with the table still in view. Save and Cancel are at the foot of the panel.
- **Reset Password** (the key) opens "Reset Password for <username>". Enter and confirm a temporary password, keep the tick box if they must choose their own, and select **Save**.
- **Delete** is in the row's ⋯ menu (or the Delete key, or the side panel's ⋯ menu) and asks for confirmation. There must always be at least one administrator, and you cannot delete the account you are signed in with.
- A right-click on a row offers the same actions.

## Back up and restore the database

All of this is on the **Backups and recovery** tab.

At the top, four tiles say whether the data is protected, each with its one action:

- **Database backup**: how long ago the newest backup was made ("2 h ago"; a warning after 7 days, "None yet" when there is none). **Back Up Now**.
- **Asset backup**: when the asset folder was last copied ("No folder chosen" or "Never" are warnings). **Back Up Assets**.
- **Recovery key**: **Saved**, or **Not saved yet** when nobody has saved this computer's key. **Show Key…**.
- **Sync**: **Connected** (or **Problem**) with the last sync time in its tooltip, or **Not connected**. **Sync Now**, or **Set Up…**, which opens the Multi-user Sync tab.

1. Under **Automatic backups**, tick **Back up automatically when Olympus starts**, and optionally **Also back up when Olympus closes, if anything changed**. Set **At most every (hours)** and **Automatic backups to keep**. A line under the title summarises the settings.
2. **Back Up Now** (in the header) saves a manual copy in the Backups folder. Manual backups are kept until you delete them. The list under **Backups in the Backups folder** shows each backup as Automatic, Manual or Before restore (the safety copy taken before a restore). The folder button on that header opens the Backups folder.
3. **Export Database Copy…** (under **Export a copy**) saves the database to a file and folder you choose, such as a USB drive. Olympus refuses to write over the database it is using, over a database that is open, or over a file that is not a database; an earlier copy with the same name is replaced only once the new copy is complete.
4. To restore, select a backup in the list and choose **Restore Selected** in the **Danger Zone** at the foot of the tab, or choose **Restore From File…** there for a file elsewhere. Olympus checks the file first, then asks "Restore the database?". The question names the backup (its kind, date and size) and counts from the audit trail what was changed since it was made, for example "Since this backup: 14 tests, 3 units and 1 account were changed. These changes will be lost." A safety copy of the current database is saved first, and everyone is signed out afterwards. If the backup was made on another computer, Olympus first asks for that computer's recovery key (see below).

### After a restore of the sync service: quotes and invoices

When the sync service itself is restored from a backup, each computer sends again what the service lost. Quotes and invoices keep their numbers. In four rare cases the service refuses one, and it appears under **Sync Conflicts** on the computer that issued it. Nothing is lost: the document stays on that computer with its number.

| What happened | What the conflict says |
|---|---|
| Another computer issued a new document before this one was sent again, and got the same number | Another document has this number, or bills the same visit |
| The invoice was credited and its visits were billed again, and the new invoice arrived before the credit note | Another document has this number, or bills the same visit |
| The site was archived after the invoice was issued | The sync service refused it: invalid |
| More than 500 documents of one series were lost | The number is far above the last one |

What to do:

1. Look at the number on the document that the client has.
2. Compare it with the Agreements page on a computer that has synced. If the other document is the wrong one, void that one first.
3. Click **Back to Draft** on the refused document only if a new number is right. Issue it again, and send the new one to the client: the client's copy keeps the old number.
4. An invoice that was refused because its site is archived has no **Back to Draft**. Restore the site, void the refused invoice with a reason, and make it again from the completed visit. The void stays on this computer only.

### Pilot copy

For the multi-user sync pilot (`deploy/pilot.md`), **Save Pilot Copy…** (under **Pilot copy**) saves a copy of the database like **Export Database Copy…**, but with every dose report and every artifact image series taken out, with their audit entries, and the file rebuilt so nothing of them is left in it. This database is not changed. Restore the copy on the pilot computer with **Restore From File…** and the recovery key. Olympus refuses it while this database is connected to a sync service.

### Recovery key

The database is encrypted with a key that Olympus keeps on this computer. The **recovery key** is that same key written out as 55 letters and digits in 11 groups of five. Backups and database copies you export are encrypted with it too, so the recovery key is how you open them on another computer.

- The first time an administrator signs in after the database is encrypted, Olympus shows the recovery key once. Choose **Copy** or **Save to File**, tick that you have saved it, then choose **Done**.
- To see it again, go to **Security** and choose **Show Recovery Key…** (or **Show Key…** on the Recovery key tile of **Backups and recovery**), then enter your password.
- Keep it away from this computer, for example in the practice's password manager or printed in a locked drawer. Anyone who has the key and a copy of the database can read it.
- Restoring a backup made on another computer asks for that computer's recovery key (the "Recovery Key Needed" box). The restored database is encrypted again with this computer's own key.

Photos, attached reports and DICOM series in the Assets folder are not encrypted.

### If Olympus asks for the recovery key

If this computer has no key that opens the database, for example after you move the data folder to another computer or sign in with a different Windows account, Olympus shows **Unlock Database** instead of the sign-in page. Enter the recovery key and choose **Unlock**. Olympus remembers the key on this computer, so you are only asked once. If nobody has the recovery key, the database cannot be opened: restore a backup that this computer can open instead.

The **Database** panel on the **Maintenance** tab shows which database is open, its path and size, and the number of records in the main tables.

## Back up the assets

The database backups include shielding verification photos, which are also saved as a Backup assets file beside each backup. The **Asset Backup** section of the **Backups and recovery** tab copies new and changed files of the asset folder (photos, attached reports, image series) to a folder you choose, such as a backup drive. It writes to a folder called "Olympus Assets" inside it (with several practices on this computer, each one after the first has its own folder there) and never deletes anything there.

1. Click **Choose Folder…** and pick the destination.
2. Click **Back up assets now**. Progress is shown below the button.
3. Optionally tick **Also back up the assets after each automatic backup**.

**Restore Assets…** is in the **Danger Zone** at the foot of the tab.

The section also shows the last asset backup time and how much storage image series and the asset folder use.

## When the database is not found

If Olympus was used on this computer and its database file is missing or empty, it shows **Database Not Found**. It does not make a new database by itself.

1. If the file is on a drive that is not connected, connect the drive and start Olympus again.
2. If the file is lost, select a backup and press **Restore This Backup**. Olympus can ask for the recovery key.
3. Only if you do not need the old records on this computer, give a new password for the Admin account, type START EMPTY and press **Start Empty**. The backups stay.

The list shows when each backup was made, from the date in its name. A backup without a date in its name shows the date of the file, marked "file date". That date can be wrong after a copy.

If Olympus closed while this computer joined the sync service (for example after a power cut), the next start shows **Joining Was Interrupted**. Press **Put Back the Database from Before Joining** to get your old records back, then join again. When work in the new database was not sent yet, you must first type **PUT BACK**. Olympus keeps a copy of the new database in the backup folder; a new database that is too damaged to copy stays in the data folder with ".kept" and the date in its name. **Go On with the New Database** is there only when the new database already has accounts. When the join is complete and only its end was not noted, the page offers only that button; an administrator finds the old database in **Admin › Backups**. If the copy from before joining is gone or damaged and nobody can sign in, the page lists your other backups. After you put the database back, the device of the stopped join stays in the list of the sync service: an administrator removes it with **Revoke** on the **Devices** card of [Multi-user sync](multi-user-sync.md#devices-and-revoke).

If Olympus shows **Database in Use**, another program (for example a backup or a virus scan) holds the file. Close that program and start Olympus again. Nothing is wrong with your records.

## Set the practice brand

On the **Practice** tab, **Practice Brand** is the letterhead printed at the top of test, visit, shielding and dose reports. Enter the **Practice name** and up to three contact lines (**Contact line 1** to **Contact line 3**: address, phone, e-mail, web), then click **Save** in the bar that appears at the foot of the card while the name or a contact line is changed (**Cancel** puts back what is saved). Under **LOGO**, click **Choose logo…** to pick a PNG or JPEG (at most 2 MB, at least 600 px wide); a new logo is saved at once. **Remove logo** clears it. **PREVIEW** shows the letterhead. Leave it empty to print reports without one ("No letterhead: reports print without one.").

## Set standard test intervals

On the **Practice** tab, under **Test Intervals**, choose how often each modality is due for testing, counted from its latest completed test. The default is every 12 months. Choose **Not scheduled** to stop a modality appearing as due. For an interval that is not in the list (for example 14 months for mammography), choose **Custom…**, type the number of months (1 to 120) and press Enter or leave the field. **Units on it** says how many in-service units follow the interval (a unit can have its own interval in its editor instead). Units due within 30 days or overdue are listed on the [Dashboard](dashboard.md). A change saves at once and the message offers **Undo** ("CT interval: 12 → 14 months").

## Set dose notification levels

On the **Practice** tab, under **Dose Notification Levels**, type up to five levels per exam type, separated by semicolons (for example 1; 3; 5). A field saves when you press Enter or leave it, with **Undo**; a typing problem shows under the field and nothing is saved. Leave a field empty for no level.

## Set the detector and tube fields

On the **Practice** tab, **Detector and Tube Fields** has a row per make of your units. Olympus compares each new image series with the unit's record. The software version and the standard Detector ID need no setting. For the X-ray tube, type the DICOM field that holds the tube serial, for example 0019,1010, and click **Save**. The make's DICOM conformance statement names the field. Only private fields and fields of group 0018 are accepted. While it is empty, a new tube is not spotted.

## Set the idle lock

On the **Security** tab, **Idle Lock** sets how long this computer can sit without keyboard or mouse use before Olympus locks: **After 5 minutes** up to **After 60 minutes**, or **Off**. The default is 15 minutes. A new choice is saved at once and applies at once. The setting is for this computer only: it does not sync to other computers.

When Olympus locks, the screen shows **Olympus is locked** with the name of the person who is signed in. Nothing is lost: the open page, unsaved work, running simulations and sync carry on behind it, and windows that show images are hidden until it unlocks.

- **Unlock** (or Enter) needs the signed-in person's own password. After 5 incorrect passwords Olympus signs them out.
- **Sign Out Instead** signs out so that another person can sign in. If the open page has unsaved work, or a simulation is running, Olympus asks first; if you cancel, Olympus stays locked.
- Administrators have no other way past the lock.

Olympus never locks while a Sim Med scenario is running, and it never covers the patient monitor or the Sim Med panel windows, which show only simulated data.

## Read the audit trail

The **Security** tab lists the **Audit Trail**: who changed what and when, with old and new values, newest first. It reads 200 changes at a time; **Load Older** reads the next 200 further back. Type in "Filter changes" (Ctrl+F) to search the whole trail by user, record, field or value, or use the chips: **User**, **Record** (Site, Unit, TestSession, User and so on) and **Date** (Last 24 hours, Last 7 days, Last 30 days, Last 12 months). Select a site or unit change and press Enter (or **Open in Site Workspace**) to open that record. Entries cannot be edited.

## Add or remove demonstration data

**Add Demonstration Data** is on the **Maintenance** tab, under **Demonstration Data**; **Remove Demonstration Data** is in the **Danger Zone** below it.

- **Add Demonstration Data** adds five made-up facilities in five states — Cedar Ridge Regional Medical Center (Colorado), Lakeshore Community Hospital (Michigan), Summit Outpatient Imaging (Tennessee), Bellwether Women's Imaging Center (Georgia) and Pinecrest Multi-Specialty Clinic with its dental suite (New Mexico) — and about 200 made-up units of every modality (serial numbers starting DEMO-). Every facility and unit has a picture in the Equipment Manager (drawn illustrations, not photos of real places or equipment). Units are linked to reference models with their capability fields filled in, and each has one to three years of tests on the practice suites, made from the readings of real completed reports with small changes: most are signed, a few are still in progress, about one in twelve has a failing result with its follow-up. Their reports open from the unit's tests as usual. It also adds test equipment, QC, dosimetry reports, site contacts, calendar tasks, shielding designs and synthetic image series.
- An existing reference model of the same make and model is used as it is; only its empty capability fields are filled in.
- **Remove Demonstration Data** asks "Remove the demonstration data?" and removes exactly those units, their tests, pictures and the reference models added with them, empties the capability fields it filled in, and removes the facilities once nothing else is at them. Nothing else changes.

## Keep two practices on one computer

If you work for two practices, Olympus can keep both on this computer. Each practice has its own database, accounts, settings, backups and sync server. No record goes from one to the other.

1. Open **Administration › Maintenance › Practices on this Computer**.
2. Type the name of the other practice and a password for its administrator (two times), then press **Add Practice**.
3. Press your name in the sidebar, then **Switch Practice** and the practice to open.

Olympus asks about unsaved work, closes and opens again with the other practice. The first time, that practice is empty: sign in as **Admin** with the password that you gave it, or join its sync server. The window title, the header and the sign-in page show which practice is open.

- Olympus opens the practice that was open last. If it is not sure which one that was, or its folder is gone, it asks and changes nothing.
- Only an administrator of the first practice can add a practice or put one back. To rename a practice or take it off the list, open that practice.
- The practice that you had before stays where it was. Nothing in it changes.
- **Remove from List** deletes nothing. The practice stays on the computer, and **Put Back** shows it again.
- Save the recovery key and make backups in each practice.
- If scanners send to this computer, they reach the practice that is open.

## Report a problem, and read the reports

Each staff member can tell the administrators about a problem:

1. Open the account menu and choose **Report a Problem…**.
2. Write what went wrong. Do not write a patient's name or number.
3. Read each part that goes with it: the version and page, the last errors of the log, and a picture of the Olympus window. Turn off what must not go out. You can also delete log lines.
4. Press **Send to Administrators**, or **Open Email Draft Instead** to send it yourself from your mail app.

- The picture is off at first, because a page can show patient data. Look at the whole picture before you send it.
- Olympus cuts names, addresses, files and keys out of the log lines. It can miss some, so read the lines.
- Nothing goes out by itself, and nothing goes to an outside service.
- A client or trainee account has the email draft only.

To read the reports, open **Administration › Maintenance › Problem Reports**. Choose a report to see all of it. Press **Mark Done** when it is solved, or **Delete Report…** to remove it on every computer. Only administrators and the sender's own computer receive a report.

## Open the data and log folders

On the **Maintenance** tab, under **Folders and Checks**, **Open Data Folder** opens the folder holding the database, backups and settings. **Open Log Folder** opens the daily log files (the last 14 days are kept), which hold the details of any error.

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
| No backups in the Backups folder yet | Nothing to restore from the list. | Click **Back Up Now**. |
| Assets backed up: ... | The asset backup finished. | Nothing. |
| The asset backup didn't complete: ... | It stopped early. | Read the reason, then run it again. |
| The asset backup failed: ... | An error occurred. | Check the destination and the log. |
| Could not load the practice settings: ... / Could not save the interval: ... | The Practice tab or an interval could not be read or stored. | Try again; check the log. |
| CT interval: 12 → 14 months · Undo | The interval was saved. | **Undo** within 10 seconds puts it back. |
| Save or cancel the account you are editing first. | Another account has unsaved changes in the side panel. | Save or cancel it, then open the other account. |
| The data folder / backup folder / log folder could not be opened. | Olympus could not start your file manager. | Open the folder by hand. |
| Could not add / remove the demonstration data: ... | The action failed. | Check the log. |

## Related pages

- [Settings](settings.md) — your own profile and password.
- [Equipment Manager](equipment-manager.md) — add sites before assigning them to a client.
- [Client Report Viewer](client-report-viewer.md) — what a client account sees.
- [Multi-user sync](multi-user-sync.md) — connect computers, the first sync, conflicts and devices.
- [README](README.md) — signing in and the forced password change.
