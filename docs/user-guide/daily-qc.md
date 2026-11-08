# Daily QC

Use this page for routine quality control that technologists do between test sessions. Each unit has a checklist of daily and weekly checks. Record a value for each check and Olympus tells you what is due, missed or out of limit. Weeks run Monday to Sunday. QC is not a test session, and its results are kept for the annual survey.

## Who can see it

The page is in the sidebar group PHYSICIST APPLICATIONS. It is shown to Administrator and Physicist accounts only. Client accounts never see it. Everything on the page is available to the accounts that can open it; there is no separate read-only mode.

## Review what is due

1. Open **Daily QC** and choose a site from the drop-down at the top left.
2. Read the line under it, for example "2 due today · 1 missed · 0 out of limit this week".
3. Each unit in the list shows its room and serial number, then **Up to date** or a count of due, missed and out-of-limit checks. Units that need attention are shown in red. Olympus selects the first such unit for you.
4. Select a unit. Its checks appear under **QC Checklist**, each with its frequency, limits, the date it was last recorded and a state: **Done today** / **Done this week**, **Due today** / **Due this week**, or **Missed yesterday** / **Missed last week**.

## Record a check

1. Select the unit.
2. Type the measured value in the **Value** box on the check's row.
3. Press Enter or click **Record**.
4. A check with no limits can be recorded with the box empty. This logs that it was performed.

A value inside the limits is recorded as Pass. A value outside is recorded as Fail and counts as "out of limit". A check with no limits is recorded as Recorded.

## Set up a unit's checklist

1. Select a unit that has no checks yet and click **Add Standard Checks**. This loads the starting ACR checklist for CT, mammography, MRI or nuclear medicine. Adjust the limits to your own QC manual afterwards.
2. To add your own check, click the **+** button (Add a check). Fill in **Check** (required), **Frequency** (Daily or Weekly), **Lower limit**, **Upper limit** and **Units**. Leave both limits empty if the check is recorded but not judged.
3. To change a check, select it and click the pencil button (Edit the selected check). Changing a limit does not change past results.
4. To remove a check, select it, click the archive button, then **Retire**. The check leaves the checklist but its history is kept.

## Look at history and attach images

1. Select a check. The **History** panel lists its latest records with date, value and Pass, Fail or Recorded.
2. To attach images to a record (for example the daily water scan), click the image button on that history row and choose **Attach image series from DICOM files or a ZIP…** or **Attach image series from a folder…**. Complete the save dialog that opens. A record can have images attached only once; after that the row shows **Open images** instead.
3. Click **Open images** to view the series in the DICOM viewer.

## Messages and problems

| Message | What it means | What to do |
|---|---|---|
| '{text}' is not a number. | The value typed is not numeric. | Correct it and record again. |
| Enter the value for {check} ({limits}). | The check has limits, so it needs a value. | Type the measured value. |
| {check}: {value} is outside {limits}. Recorded as out of limit. | The value failed the limits. The record is saved. | Follow your QC procedure; open a follow-up or contact service as needed. |
| {check} recorded | Saved. | None. |
| Standard checks added. Adjust limits to your QC manual where needed. | The starting checklist was added. | Review each limit. |
| Limits must be numbers (or left empty). | A limit field holds text. | Enter a number or clear it. |
| Name the check, for example "CT water phantom: CT number". | The check has no name. | Enter a name. |
| The lower limit is above the upper limit. | Limits are the wrong way round. | Swap them. |
| No DICOM images found. | The chosen files or folder hold no DICOM images. | Choose different files. |
| Saved {n} image series. | Images attached. | None. |
| Could not load QC / the checklist / record the check: … | A database or permission error. | Click Reload; if it repeats, ask an administrator to check the log. |

## Related pages

- [Dashboard](dashboard.md) — overview of what needs attention across sites.
- [Follow-ups](follow-ups.md) — track failures found in test sessions.
- [DICOM Viewer](dicom-viewer.md) — view the images attached to a QC record.
- [Equipment Manager](equipment-manager.md) — add the units and sites that appear here.
