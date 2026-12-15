# Test Equipment

Test Equipment lists the instruments you use for testing: meters, ion chambers, phantoms, light meters and check sources, with their calibration. Instruments you tick in a test are printed on its report with their calibration.

## Who can see it

The page is in the sidebar group PHYSICS TESTING and is shown to Administrator and Physicist accounts only. Client accounts never see it. If the page is opened without edit rights, the add, edit, retire and delete buttons do nothing.

## Review the list

1. Open **Test Equipment**. The header reads "Keep every meter, chamber, phantom and check source in calibration, and know where each one is." On the right are the **⋯** menu (Reload), **QR Labels**, **Export List…** and **Add Instrument** (Ctrl+N). F5 reloads the list.
2. Under the header is the filter bar. Type in "Filter by name, type, make, model or serial" (Ctrl+F); the list follows once you stop typing. The chips **Expired**, **Due in 30 days**, **Checked out**, **Check sources** and **Retired** show how many instruments each would list; click one to narrow the list, and **Clear all** to show everything again. **Retired** lists only retired instruments. If nothing matches, the list says so with **Clear all**.
3. The list is grouped by category. Columns: **Instrument** (the name), **Type**, **Serial number**, **Calibration due** and **Status**.
4. Select an instrument to see it in the panel on the right; press Enter to move there from the list. **Status** is Calibration not recorded, Calibration expired {date}, Calibration due today / tomorrow / in {n} days (within 30 days), or Calibrated until {date}.
5. The panel's tabs are **Calibration** (the calibration history, see below), **Bookings**, **Constancy** (check sources only) and **Used in**. Each tab is read the first time you open it.
6. At the top of the panel is one action bar: the next step as the main button (**Record Calibration** when the calibration has expired or is due, **Return** when the instrument is checked out to you, otherwise **Check Out**), **Record Calibration** (when it is not the main button), **Book…**, **Edit** (F2), and **⋯** with **QR Label…**, **Retire** and **Delete**. The same actions are on the list's right-click menu.

Calibrations due within 30 days are also listed on the [Dashboard](dashboard.md).

## Kits and bookings

The switch on the right of the filter bar changes the page between **Instruments**, **Kits** and **Bookings**.

- **Kits** lists the equipment kits with their readiness: **Ready** (every instrument in calibration), **Due soon**, **Not ready** (an instrument expired, retired or deleted), **Calibration not recorded** or **Empty**, and who holds the kit's checked-out instruments. **Add Kit** (the header's main button in this view) and **Edit** (F2) open the kit in a side sheet: **Name**, **Modality**, the **Instruments** to tick and **Notes**. **Delete Kit** is in **⋯**.
- **Bookings** lists the bookings and checkouts of the next two weeks across every instrument, with a button to cancel each.

## Add an instrument

1. Click **Add Instrument** (tooltip "Add an instrument (Ctrl+N)"). The form opens in a side sheet on the right, in place of the instrument's details, so the list stays in view.
2. Enter **Name** (required) and choose **Type**.
3. Enter **Manufacturer**, **Model** and **Serial Number**.
4. Pick **Calibration Date** and **Calibration Due** from the calendar (or type them as yyyy-mm-dd), enter **Calibrated By** (laboratory) and **Calibration Certificate** number. If you leave the due date empty it is filled in one year after the calibration date.
5. For meters, ion chambers, electrometers, survey meters, solid-state dosimeters and Other, you can enter **Maximum Reading** (full scale on the highest range) and its **Unit**.
6. Add **Notes** (correction factors, accessories).
7. Click **Add Instrument** (or press Ctrl+S or Ctrl+Enter). To leave without saving, click **Cancel** or the close button, or press Esc; if you changed anything, Olympus asks **Discard your unsaved changes?** first (**Keep Editing** or **Discard**).

## Add a check source

1. Add an instrument and set **Type** to **Check source**. (From a shielding verification the form opens in a dialog as **Add Check Source** with the type fixed.)
2. Choose the **Nuclide**, enter the **Activity** from the source certificate with its **Unit**, and the **Reference Date** from the certificate.
3. Olympus shows **Activity today**, corrected for decay, for example "Activity today: 9.62 µCi (0.356 MBq)". The list shows the same in **Source / range**.
4. Use **Calibration Due** for the next certificate or leak-test date.
5. Click **Add Check Source**. Check sources are offered when you set up a shielding verification, see [Shielding](shielding.md).

## Record a new calibration

1. Select the instrument and click **Record Calibration** (the main button when the calibration has expired or is due, otherwise the button beside it). A side sheet opens with only the calibration's fields.
2. Pick **Calibrated** and, if it differs from one year on, **Calibration Due**. Enter **Laboratory**, **Certificate Number** and **Notes**.
3. **Choose File…** attaches the certificate (PDF or a picture); it is kept with this calibration.
4. **Once saved** shows the status the instrument will have. Click **Record Calibration**.

Every calibration is kept. The **Calibration** tab lists them newest first, with **Open certificate** on those with a file. A calibration older than the instrument's latest goes into the history only. **Edit** (F2) still changes the instrument's own fields, its current calibration included.

**Calibration Uncertainty** takes what the certificate states, one quantity per line, for example "kVp 1.5 %" or "mGy 5 %". **Coverage Factor (k)** is 2 unless the certificate says otherwise. Test results measured with this instrument then show their uncertainty. Leave it empty to show none.

## Find where an instrument was used

The **Used in** tab lists every test and shielding verification that used the instrument, newest first, with its date, site, unit and state. When a meter fails its calibration, click **Since last good calibration** to list only those on or after its last calibration, and **Export** to save the list as a spreadsheet (CSV) for the recall letter. Each row opens in the [Site Workspace](site-workspace.md).

## Retire or delete an instrument

1. Select it and choose **Retire** in **⋯**. A retired instrument is no longer offered for new tests; past tests keep it. **Return to Use** brings it back; click the **Retired** chip to find it.
2. To delete, choose **Delete** in **⋯** (or press Delete) and confirm. While editing an instrument, **Delete** is also in the side sheet's **More actions** (⋯) menu. Only an instrument that was never used in a recorded test or shielding verification can be deleted; otherwise retire it.

## Calibration and completing tests

A test session or shielding verification cannot be completed with an instrument whose calibration had expired by the test date. Record the new calibration here first, or save the work as a draft.

## Messages and problems

| Message | What it means | What to do |
|---|---|---|
| Required: Name | Name is empty. | Enter a name. |
| That is not a date. Type it as yyyy-mm-dd or pick it from the calendar. | A typed date could not be read. | Pick the date from the calendar, or clear the box. |
| The calibration due date is before the calibration date. | Dates are the wrong way round. | Correct them. |
| Enter the calibration date. | Record Calibration has no Calibrated date. | Pick the date. |
| The certificate file can't be found. | The chosen file was moved or deleted before saving. | Choose the file again. |
| Enter the activity as a number greater than zero (or leave it empty). | Activity invalid. | Enter a positive number. |
| Enter the maximum reading as a number greater than zero (or leave it empty). | Maximum reading invalid. | Enter a positive number. |
| Enter the activity from the source certificate. / Enter the reference date to correct for decay. / Choose the nuclide to correct for decay. | Activity today cannot be shown yet. | Fill in the missing item. |
| There is no half-life for {nuclide}. | The nuclide is not in the data. | Choose a listed nuclide. |
| {name} was used in {n} recorded test(s) or verification(s), so it can't be deleted. Retire it instead. | The instrument has history. | Click Retire. |
| Calibration expired before the test date: … Recalibrate the instrument (or record its new calibration) before completing the test, or save it as a draft. | Shown when completing a test with an expired instrument. | Record the new calibration here, or save a draft. |
| Instrument added / Instrument saved / {name} retired / {name} is back in use / Instrument deleted | Done. | None. |
| Could not save the instrument / change the instrument / load the test equipment: … | A database or permission error. | Try again; if it repeats, check the log. |

## Related pages

- [Dashboard](dashboard.md) — calibrations due within 30 days.
- [Equipment Manager](equipment-manager.md) — choose instruments in a test's Test Equipment tab.
- [Shielding](shielding.md) — uses check sources and meters in verifications.
- [Dosimetry](dosimetry.md) — worksheets use measured output.
