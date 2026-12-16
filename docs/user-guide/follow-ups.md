# Follow-ups

Follow-ups lists every failed test result from a completed test, every failed barrier or void of a completed shielding verification, and every QC value outside its range that someone logged a follow-up for (**Log follow-up** in a check's history on the QC page), until it is resolved. A QC follow-up is named "QC · " and the check, and its side sheet says where it came from, for example "From QC: Water CT number 7.2 HU on 2026-12-08"; click that line to open the unit's QC in the Site Workspace. For each one you record the severity, who is responsible, when the site was told, and how it was fixed.

## Who can see it

The page is in the sidebar group PHYSICS TESTING and is shown to Administrator and Physicist accounts only. Client accounts never see it. Open follow-ups can be changed by those accounts; a resolved follow-up is read-only (its fields are locked and the buttons are disabled).

## Review the list

1. Open **Follow-ups**. The header reads "Every open failure across your sites, until it is fixed". The scope chip beside the title shows **All sites**; pick one site to see only its follow-ups.
2. Under the header, **Insights** is one line of pills such as "3 critical", "2 not told", "4 open over 30 days" or "Cedar Ridge 5". Click a pill to show only those follow-ups; click it again to show everything. **Insights** in the header hides or shows the line. The charts by age and by site are on the [Dashboard](dashboard.md).
3. The filter bar under it: type in "Filter by site, unit, test or responsible" (Ctrl+F), or turn on **Not told**, **Escalated**, **Over 30 days**, **Severity** or **Resolved**. **Resolved** shows resolved follow-ups instead of open ones. **Clear all** removes every filter. On the right, **List** · **By site** · **Timeline** switches the view and **Sort** orders the list. **By site** is the list grouped under a heading per site ("Cedar Ridge · 3"), each site's follow-ups in the chosen sort.
4. The list has the columns **Severity**, **Failed test**, **Unit · Site**, **Age**, **Site told** ("Not told" until the site was told), **Responsible** and **Status** (**Open**, **Open · retested** or **Resolved**). Click a heading to sort by it. By default follow-ups whose site was not told come first, then escalated ones, then the oldest. Failures from a shielding verification are named "Shielding verification · {barrier}".
5. To keep a copy of the list, click **Export List…** in the header: the follow-ups shown, with the filters and sort on screen, are saved as a spreadsheet (CSV) with severity, failed test, unit, site, opened, days open, site told, responsible, status and resolution.
6. **Timeline** shows one lane per unit: a bar from the day a follow-up opened to the day it was resolved (or today), and a mark where the site was told. Choose the whole history or **Last 6 Weeks**, and tick **Show Resolved**. Bars outside the filters are dimmed; click a bar to open the follow-up.

Completing a test session opens one follow-up for each failed test.

## Open a follow-up in the Site Workspace

Press **Enter** or **Ctrl+Enter** on a row, double-click it, or use the row's Site Workspace button (or **Open in Site Workspace** in the side sheet). The Site Workspace opens on the unit's **Follow-ups** tab with the follow-up selected. Its **Back to Follow-ups** chip brings this page back with your filters and selection.

## Update a follow-up

1. Click a row. The follow-up opens in the side sheet beside the list.
2. Set **Severity** (Minor, Major or Critical) and type who is **Responsible**, or click one of the recent names under it.
3. Pick **Site told on** from the calendar (or type it as yyyy-mm-dd), or click **Today**.
4. Click **Save** (Ctrl+S). **Cancel** or Esc closes the sheet and asks first when something is not saved.

**Mark Site Told** (on the warning in the sheet, on the row, or in the row's right-click menu) records that the site was told today and saves at once, with **Undo** for 10 seconds.

## Change several follow-ups at once

Select rows with Ctrl or Shift. While two or more are selected, the filter bar becomes a bar with **Mark Site Told (n)**, **Assign…** and **Set Severity**, and **Clear** to drop the selection. Each saves every selected follow-up at once, with **Undo** for 10 seconds.

## Raise one finding for several units

**Same on Other Units…** (in the side sheet, or on a failed test in the testing dialog) raises the same finding on other units. **Raise for Several Units…** in the page's ⋯ menu starts a new finding. Type what was found, tick the units, and click **Create n follow-ups**. Each unit gets its own follow-up with its own status. A chip such as "Same finding · 3 units" shows that they belong together. A unit that already has an open follow-up for the finding cannot be ticked.

## Retest the failures

In the side sheet, **Open Failed Test** opens the failed test on the unit's Tests tab in the Site Workspace. Retests re-run only the failed tests (**Retest failed tests**, see [Equipment Manager](equipment-manager.md)); the retest is linked here and the status changes to Open · retested. **Log Service Call…** (Ctrl+N) adds the service call that fixes the follow-up.

## Email the service desk

1. In the side sheet, click **Email Service Desk…**. Olympus writes a draft with the unit, its serial number, the finding and the readings.
2. Check the address. Olympus fills it in from the service contact of this unit, or of another unit of the same make at the same site. It never takes an address from another site.
3. Tick the photos to send. They go out without the camera's notes and under neutral names.
4. Read the text and look at the photos. Then tick that they hold no patient data.
5. Click **Open in Mail App** and send the email yourself. Answer **Did you send it?** and Olympus logs the service call.
6. Or tick **Send later**. The service log then says "queued", and "Emailed" only after the sync service sent it. When the service refuses the address, the log says so.

## Ask the service engineer

With a sync server, and after an administrator turned on **Staff can make expiring links**, you can ask the engineer what was done. The engineer needs no account.

1. In the side sheet, click **Ask Service Engineer…**.
2. Read and edit the text that the engineer sees. The page also shows the site, the unit, its serial number and its room, and nothing else.
3. Choose how long the link works. Tick that the text holds no patient data and no names.
4. Click **Make Link**, then **Copy Link** or **Draft Email…**. Olympus shows the link once and sends nothing.
5. The answer comes to the follow-up and to the bell, marked **From outside, not checked**. Open the service report only if you expect it.
6. Click **Accept…** to write the work into the unit's service log, then book the retest. Or click **Dismiss…**: nothing is written.

The first answer closes the link. The follow-up stays open until you resolve it.

## Resolve a follow-up

1. Select the open follow-up.
2. Click **Resolve…** at the foot of the sheet and describe what was done and the retest result.
3. Click **Resolve**. The follow-up leaves the open list; **Undo** opens it again for 10 seconds.

## Link an artifact record

An artifact record is an image series saved against the unit to document a problem. It is saved from the DICOM Viewer, see [DICOM Viewer](dicom-viewer.md).

1. Select the follow-up. Under ARTIFACT RECORDS, the unit's unlinked artifact records appear in a drop-down.
2. Choose one and click **Link artifact record**.
3. Use **Open** to view a linked record, or **Unlink** to remove the link.
4. **Images** at the top of the sheet counts the linked records.

## Messages and problems

| Message | What it means | What to do |
|---|---|---|
| That is not a date. Type it as yyyy-mm-dd or pick it from the calendar. | A typed date could not be read. | Pick the date from the calendar, or clear the box. |
| Describe how the fault was fixed (for example: 'Collimator recalibrated by service; retest passed'). | Resolution is empty. | Describe the fix, then click Resolve. |
| Follow-up saved / Follow-up resolved / Marked 3 follow-ups site told | Done. | None, or Undo within 10 seconds. |
| That issue is already resolved or no longer exists. | Someone else resolved it, or it was removed. | Reload (F5, or Reload in the ⋯ menu). |
| No follow-ups match the filters | The filters or the site hide every follow-up. | Click **Clear all**. |
| No artifact records linked. Save one from the DICOM Viewer (Save to unit…, Artifact record) and link it here. | The follow-up has no artifact records. | Save one from the viewer first. |
| Artifact record linked to the follow-up. / Artifact record unlinked. | Done. | None. |
| This test is signed. Enter an amendment reason to change its images. | Linking would change the images of a signed test. | Make the change from the testing dialog with an amendment reason. |
| Could not load the follow-ups / artifact records: … | A database error. | Click the reload button; if it repeats, check the log. |

## Related pages

- [Dashboard](dashboard.md) — summary of open follow-ups.
- [Equipment Manager](equipment-manager.md) — run tests and use Retest failed tests.
- [Shielding](shielding.md) — failed barriers and voids from verifications appear here.
- [DICOM Viewer](dicom-viewer.md) — save artifact records.

## Email the list on a schedule

Choose **Schedule This List…** in the **...** menu. The email keeps your search, site and severity. A filter that it cannot
keep, such as **Site group** or **Overdue**, is refused: take it off first.
A schedule from before version 2.96 stops and gives you a notice, because it could hold more than the list you saw. Open it in
Settings, read what is sent, and save it.
