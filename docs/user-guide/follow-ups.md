# Follow-ups

Follow-ups lists every failed test result from a completed test, and every failed barrier or void of a completed shielding verification, until it is resolved. For each one you record the severity, who is responsible, when the site was told, and how it was fixed.

## Who can see it

The page is in the sidebar group PHYSICS TESTING and is shown to Administrator and Physicist accounts only. Client accounts never see it. Open follow-ups can be changed by those accounts; a resolved follow-up is read-only (its fields are locked and the buttons are disabled).

## Review the list

1. Open **Follow-ups**. The line at the top reads, for example, "3 open · 1 critical · 2 not yet reported to the site".
2. The list is grouped by site, then by severity (most severe first), with the unit as each row. Columns: **Failed test**, **Opened**, **Days**, **Site told**, **Responsible**, **Status** and **Images**. Click a heading to sort. Type in "Filter by site, unit, test or responsible" to narrow the list; if nothing matches, click **Clear Filter**.
3. **Status** is **Open**, **Open · retested** (a retest has been run) or **Resolved**. Failures from a shielding verification are named "Shielding verification · {barrier}".
4. Tick **Show resolved** to include resolved follow-ups.
5. Select a row to see it in the **Follow-up** panel.

Completing a test session opens one follow-up for each failed test.

## Update a follow-up

1. Select an open follow-up.
2. Set **Severity** (Minor, Major or Critical) and type who is **Responsible** (service engineer, site contact and so on).
3. Pick **Site told on** from the calendar (or type it as yyyy-mm-dd), or click **Today** to record that the site was told today. **Today** saves at once.
4. Click **Save Details**.

## Retest the failures

Retests are started from the unit's **Test Results** tab in the Equipment Manager: select the failed test, open the **...** button and choose **Retest failed tests**, which re-runs only the failed tests. The retest is linked here and the status changes to Open · retested. See [Equipment Manager](equipment-manager.md).

## Resolve a follow-up

1. Select the open follow-up.
2. Describe what was done and the retest result in **Resolution**.
3. Click **Resolve**.

## Link an artifact record

An artifact record is an image series saved against the unit to document a problem. It is saved from the DICOM Viewer, see [DICOM Viewer](dicom-viewer.md).

1. Select the follow-up. Under ARTIFACT RECORDS, the unit's unlinked artifact records appear in a drop-down.
2. Choose one and click **Link artifact record**.
3. Use **Open** to view a linked record, or **Unlink** to remove the link.
4. The **Images** column in the list counts the linked records.

## Messages and problems

| Message | What it means | What to do |
|---|---|---|
| That is not a date. Type it as yyyy-mm-dd or pick it from the calendar. | A typed date could not be read. | Pick the date from the calendar, or clear the box. |
| Describe how the fault was fixed (for example: 'Collimator recalibrated by service; retest passed'). | Resolution is empty. | Describe the fix, then click Resolve. |
| Follow-up saved / Follow-up resolved | Done. | None. |
| That issue is already resolved or no longer exists. | Someone else resolved it, or it was removed. | Click the reload button. |
| No artifact records linked. Save one from the DICOM Viewer (Save to unit…, Artifact record) and link it here. | The follow-up has no artifact records. | Save one from the viewer first. |
| Artifact record linked to the follow-up. / Artifact record unlinked. | Done. | None. |
| This test is signed. Enter an amendment reason to change its images. | Linking would change the images of a signed test. | Make the change from the testing dialog with an amendment reason. |
| Could not load the follow-ups / artifact records: … | A database error. | Click the reload button; if it repeats, check the log. |

## Related pages

- [Dashboard](dashboard.md) — summary of open follow-ups.
- [Equipment Manager](equipment-manager.md) — run tests and use Retest failed tests.
- [Shielding](shielding.md) — failed barriers and voids from verifications appear here.
- [DICOM Viewer](dicom-viewer.md) — save artifact records.
