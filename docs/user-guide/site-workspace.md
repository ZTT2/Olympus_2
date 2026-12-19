# Site Workspace

The Site Workspace shows everything Olympus stores about one site, or one unit of it, in one place: its units and when
they are due, its completed tests, open follow-ups, dose reports, shielding designs, attached reports, site documents and contacts. You
edit them in place: a site, unit, contact, document, service call or follow-up opens in a panel on the right (see
[Edit in place](#edit-in-place)), and tests and site surveys run inside the workspace. The
[Equipment Manager](equipment-manager.md) keeps the register of all units and the actions across many units.

## Who can see it

The page is in the sidebar group PHYSICS TESTING, after Equipment Manager, and is shown to Administrator and Physicist
accounts only. Client and trainee accounts never see it.

## Open a site or unit

1. Open **Site Workspace** from the sidebar. It opens on the site or unit you looked at last (the first site the first
   time).
2. The **Sites and units** list on the left shows each site with its unit count and red and amber chips for overdue
   units and open follow-ups. Click the arrow beside a site to show or hide its units.
3. Type in "Filter by site, unit, room or serial number" to narrow the list. Tick **Needs attention only** to keep only
   units that are overdue, due within 30 days, or have an open follow-up. If nothing matches, click **Clear Filter**.
4. Click a site or a unit to open it.

The list stays in place while you work, also when a row's details are open. To make room, click the fold button at the
top of the list (or press **Ctrl+B**): it folds to a narrow rail of site initials, with a red dot for a site with
overdue units and an amber dot for one with open follow-ups. Click an initial to open that site; click the unfold
button (or press **Ctrl+B** again) to bring the list back. Olympus remembers your choice.

### Choose a site by its group

With many sites, let the list open with your [site groups](health-systems.md). Tick **Show site groups first** above the
list, on the site cards page, or in **Settings › Start page**. Olympus remembers it for your account. The box shows once
there is a site group.

1. The list shows the top site groups, each with its number of sites, its overdue units and its open follow-ups. The
   groups in a group count too. Sites in no group are under **Ungrouped sites**. A group without a site is left out.
2. Click a group, or select it and press **Enter**. Its own groups come first, then its sites.
3. Click a site as before.
4. To go back, click a name in the path above the list. **Backspace** or **Alt+Left** in the list goes one group up.

Right-click a group and choose **Set Picture…** to give it a [picture](health-systems.md#give-a-group-a-picture) that shows on its card and its line.

The filter box finds a site, unit or group in all groups and shows the path of its group. Clear the text to go back to
where you were. The other filters take sites out of the groups, and the numbers count the sites that are left. If a
filter hides every site of the group on screen, the list shows the nearest group above it that still has one. A site that you open
from another page opens its group in the list. The folded rail and the site cards show the same group.

You can also open the workspace from:

- the Equipment Manager: **Open in Site Workspace** on the open site's band (it opens the selected unit, or the site);
- the Follow-ups page, a Dashboard row and the site map: they open the site or unit, on the right tab;
- the search box (Ctrl+K): a site or unit result opens its workspace. A test result still opens the unit's Test Results
  tab in the Equipment Manager.

When another page opened the workspace, a **Back to …** button above the header (for example **Back to Follow-ups**)
takes you back to that page.

## The record header

The header names the record (a unit shows its site above the name; click the site to go back to it) and shows chips
such as "2 overdue", "1 due in 30 days", "1 open follow-up" or "All tests current". Click a chip to see what it counts.

- A site's main button is **Start Visit** (**Ctrl+Shift+V**). It opens the survey of the site's visit inside the
  workspace (see [Visit a site](#visit-a-site)); **Back to …** above
  it returns to the site. Beside it, **Add Unit…** opens the unit panel. The **...** menu has **Edit Site…**,
  **Add Contact…**, **Site Summary…** (compare the units' results by modality), **QR Labels…**, **Export Test
  Results…** (CSV) and, if you can edit, **Delete Site…** (it asks first, and **Undo** brings the site back).
- A unit's main button is **Start Test** (**Ctrl+T**). The testing screen opens in place of the tabs, with
  **Back to …** above it; when you save or cancel, you are back on the unit. The **...** menu has **Edit Unit…**, **Site Summary…**, **QR Label…** and **Export Test Results…**.

While a test or survey is open, the sites and units list is greyed out: finish or go back first.

If a unit has a test that was started and not finished, its Overview shows a **Draft in progress** strip with the date,
the physicist and how many tests are done. Click **Continue** to open it.

## Tags

Open the **...** menu and choose **Tags…** to mark a site or unit in your own way, for example "Rural" or "Mobile". A unit
also has the tags of its site. Filter by a tag in the sites and units list, in the unit register and on the other list
pages, or type the tag in the search box (Ctrl+K). Client accounts never see tags.

## Merge a duplicate

Use this when one real site or unit is in Olympus twice. Physicists and administrators only. When a client account is
assigned to one of the two sites, only an administrator can merge them or undo it. Two units are merged only when they
are at the same site: move one of them first, or merge the two sites.

1. Open the record to keep. In the **...** menu, choose **Merge Duplicate Site…** or **Merge Duplicate Unit…**.
2. Choose the other record. The dialog shows what each one holds. Click **Swap** to keep the other one.
3. For each value that differs, choose the one to keep.
4. Click **Merge into …**, read the note, then click **Merge Now**.

The tests and records of both now stand under the kept record. Signed tests do not change. Work that another computer
still saves under the old record shows under the kept one too. To undo, open the same dialog on the kept record and
click **Undo Merge**.

The report of a test compares only with earlier tests of the same record, not with those of the other one. The testing
dialog shows the same Previous values. When you move the kept unit to another site, the other record goes with it; after
Undo Merge it stays at the new site. If another
computer changed one of the records first, the sync service can refuse a merge. Both records then come back as they were,
and **Sync conflicts** says why.

## Archive a site

Use **Archive Site…** in the **...** menu for a client you no longer serve. The site and its units leave every list, and
their due dates, notices, plans and scheduled emails stop. Nothing is deleted. The dialog names the client accounts of
the site: they keep their signed reports and get nothing new.

To see archived sites, choose **Archived** in the status filter of the sites and units list. **Restore Site** puts the
site back in use.

## Replace a contact

On a site's **Contacts**, open a contact. In its **...** menu, choose **Replace Contact…**. Type who takes over; the
dialog lists each place that changes. Only an administrator can let a new address get scheduled emails.

## Survey labels

**Survey Labels…** prints the control room sticker of each unit: the last signed test, its result, the next due month,
the physicist and a QR code. Choose your label sheet or label printer, and print at actual size (100 %). On a visit, the
button is on the last step.

## Visit a site

Physicists and administrators only. Click **Start Visit** on a site (**Ctrl+Shift+V**), type "start survey" and the
site's name in the search box (**Start survey at …**), or click **Start Survey** on a visit card on Boards. The visit
opens inside the workspace, under **Back to <site>**.

Before you start, click **Check the Units** to go through the register: each unit is **Here**, **Moved** (type the new room)
or **Gone**, and you can add a unit that is not in the list. Nothing changes until you click **Update Register**.

1. **Choose units** comes first. It lists the site's units in service: the units due (overdue, never tested or due
   within 30 days) come first, marked **Due** and ticked. Untick a unit to leave it out of this visit, or tick another
   one. A warning above the list names test equipment whose calibration lapses before the visit or that someone else
   has booked. **Export Plan** saves the due units as a spreadsheet. Click **Start Visit**.
2. On the left are the visit's units in that order, each with its state: **To do**, **In progress** (a draft),
   **Completed**, **Signed** or **Skipped**. A due unit you left unticked is listed as skipped ("Not chosen for this
   visit"). Click a unit to go to it.
3. On the right is the unit's test. A unit with a draft opens that draft; otherwise a new test starts with the test
   equipment of the previous unit already ticked (only instruments still calibrated on the test date).
4. **Complete & Next** completes the test and opens the next unit still to test. **Save Draft** saves and keeps the
   unit on screen. **Previous Unit** and **Next Unit** move without completing: what you entered is saved as a draft.
5. **Images** opens the test's Images tab (the unit's image series, **Add from unit library**, open in the DICOM Viewer).
6. **Skip** leaves a unit untested on this visit: type the reason and click **Skip Unit**. A skipped unit shows its
   reason; **Undo Skip** brings it back. **Choose Units…** returns to the first step to change the ticks. Skips are kept
   while the visit is open.
7. **Finish** (or completing the last unit) shows the **Visit Summary**: each unit with its passed and failed counts or
   its skip reason, then the tests completed today. Use **Sign All**, **Visit Report** (one PDF of every test completed
   at the site today), **Mark Reports Sent** and **Email Reports**. Under **TRAVEL** note the odometer readings, miles,
   travel time and notes, then **Save Travel**. **Back to Units** returns to the units. **Sort Photos…** files the day's
   photos: add or drop them, and Olympus reads when each was taken and puts it under the test that was open then. Place
   the photos under **No test open** yourself, check the groups, then click **File n photos**. If the camera clock was
   wrong, enter the minutes in **Correct camera clock (min)**. A signed test takes no photos.
8. **Close** (or Esc, or **Back to <site>**) saves the test on screen as a draft and returns to the site. The site's
   **Visits** tab lists the visit.

## Tabs

The tabs sit in one row, always in the same order; in a narrow window the row scrolls sideways. A site has
**Overview**, **Units**, **Visits**, **Tests**, **Follow-ups**, **Shielding**, **Dosimetry**, **Documents** and **Contacts**.
A unit has **Overview**, **Tests**, **QC**, **Follow-ups**, **Performance**, **Comparisons**, **Images**, **Service Log**, **Components**
(units that have them), **Documents**, **Tasks**, **Protocols** (CT units) and **Reference Model**. **Comparisons** compares the unit with every unit of
the same make and model (it was **Reference Comparisons** in the Equipment Manager). The number after a tab's name
counts its rows; the Follow-ups count is red while follow-ups are open.

- **Overview** shows cards: the next due tests, recent dose reports, open follow-ups, shielding, the primary contact and
  the latest activity for a site; the unit details, its attached reports, its test history, open follow-ups and activity for a
  unit. Click a line to open it on its tab; **View All** opens the whole tab.
  A new site, with no units yet, opens on a **Set up this site** card instead: **Add units**, **Add a primary contact**,
  **Add the registration certificate**, **Set the primary physicist** and **Plan the first visit**, each opening the
  right editor and marked **Done** once it is done.
- A site with an agreement has an **Agreement** card with the day it renews. The site's **⋯** menu has **Visit Expenses…**,
  **Agreement of a Visit…** and **Capital Plan…** ([Agreements](agreements.md)).
- **Units** lists the site's units, the most urgent first.
- **Visits** lists the site's past visits of the last 2 years: each day with completed tests, with the number of units
  tested, the physicist and whether any test had failures. Select a visit to see its tests, open a unit, or
  file the day's photos with **Sort Photos…**. Olympus knows when each test was open only on the computer
  where it was done, for 90 days. On another computer, or for an older visit, place the photos by hand. A signed test takes no photos.
- **Tests** lists completed tests with "x of y passed" (results that are only recorded are not counted). A site shows
  the last 2 years; a unit shows all of its tests.
- **Follow-ups** lists the open follow-ups only. Resolved ones stay on the [Follow-ups](follow-ups.md) page.
- **Shielding**, **Dosimetry** (the site's dose reports) and **Contacts** list the site's records.
- On **Dosimetry**, **New Dose Report…** (Ctrl+N) starts a report for the site with its units listed; a report's details show its
  values, results, notes and **Follow-up plan**, with **Edit…** (F2) and **Duplicate…**. The editor opens in place of the
  tabs; its **Back to …** returns to the site (it asks first about unsaved changes) and **Save Report** selects the report.
- **Documents** on a site lists the documents of the whole site (certificates, summaries, shielding reports and letters,
  see below) and then the reports attached to its units; the **Unit** column says which. On a unit, **Documents** lists
  the reports attached to it (attach them with **Add Report** on the unit's Documents tab).
- **Reference Model** shows the unit's reference model, its core fields and the other units that use it.

Select a row (or press **Enter**) to open its details beside the list. The list gets narrower, so every column stays
in view. The details end with buttons such as **Open Unit Record**, **Open Test**, **Open Follow-up**, **Edit
Contact…**, **Open in Shielding** or **Open Report**. Click the X (or press **Esc**) to close the
details. **Open Test** opens the test inside the workspace, like **Start Test**.

## Edit in place

Editing happens in a panel on the right, over the list, so the record stays in view:

- **Edit Site…**, **Edit Unit…** and **Add Unit…** from the header;
- **Add Contact…** and **Edit Contact…** (its **...** menu has **Delete Contact…**);
- **Add Document…** and **Edit Document…** (its **...** menu has **Delete Document…**);
- a service call on a unit's **Service Log** tab;
- **Open Follow-up**: the same panel as on the Follow-ups page, with **Resolve**.

Press **F2** on a selected row to edit it, and **Ctrl+N** to add a row on the Units, Documents, Contacts, Service Log
and Tasks tabs. Click the main button to save, or **Cancel** to close. If you made changes and open another record or
another panel, Olympus asks whether to discard them. When another page sends you to a follow-up or document, its panel
opens by itself.

## The Activity card

Activity is built from what is already stored: tests completed and signed, reports sent and acknowledged, follow-ups
opened, told to the site and resolved, service calls opened and closed, the unit's installation, acceptance test,
reference model and software version changes, retirement and replacement, and (for a site) dose reports by exam date
and documents added. The newest 10 are shown.

On a unit, **View Timeline** opens every event of the unit, newest first and grouped by year. The chips at the top
(All, Unit, Tests, Reports, Follow-ups, Service, QC) keep one kind of event. Click an event to open it: a test or a
follow-up opens on its tab, a service call opens the unit's Service Log in the Equipment Manager. **QC** events are the
step changes found on the unit's QC checks (see the QC page's **Find step changes**).

### As Of… (the time machine)

**As Of…** in the ⋯ menu of a unit or a site shows the record as it stood at the end of a day you pick: its details then,
the practice default release and suite version in force with their limits, the QC check limits, the tests signed by then
and the follow-ups open then (a site also lists its units then). Values are rewound through the audit trail. Anything the
record cannot rebuild, such as a field before the audit trail began, shows as **Unknown**: Olympus never guesses. Nothing
can be changed there; **Back to Today** closes it. Staff only.

## Site documents

A site's **Documents** tab keeps the documents of the whole site, such as a state registration certificate, an
accreditation certificate, a physics summary, a shielding report or a letter. A report about one unit stays an attached
report of that unit.

1. Open the site and choose the **Documents** tab.
2. Click **Add Document…**. Click **Choose File** and pick the file; Olympus copies it in.
3. Type a **Title**, choose the **Type** (Registration certificate, Accreditation certificate, Physics summary, Shielding
   report, Correspondence or Other) and, if you know it, the **Document date**. Add **Notes** if they help.
4. Click **Add Document**.

Select a document to see its details. **Open Document** shows the file, **Edit Document…** changes the title, type, date and
notes (to replace the file, add the new one and delete the old one), and **Delete…** removes the document and its file
after you confirm. Every change is written to the audit trail. Client accounts do not see site documents.

A site that still has documents cannot be deleted on the Equipment Manager: delete its documents first.
