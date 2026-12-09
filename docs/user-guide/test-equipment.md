# Test Equipment

Test Equipment lists the instruments you use for testing: meters, ion chambers, phantoms, light meters and check sources, with their calibration. Instruments you tick in a test are printed on its report with their calibration.

## Who can see it

The page is in the sidebar group PHYSICS TESTING and is shown to Administrator and Physicist accounts only. Client accounts never see it. If the page is opened without edit rights, the add, edit, retire and delete buttons do nothing.

## Review the list

1. Open **Test Equipment**. The line at the top reads, for example, "12 in use · 1 calibration expired · 2 due within 30 days".
2. The list is grouped by category. Columns: **Instrument** (the name), **Type**, **Serial number**, **Calibration due** and **Status**. Type "Filter by name, type, make, model or serial" to narrow the list; if nothing matches, click **Clear Filter**. The reload button (F5) reloads it.
3. Select an instrument to see its calibration in the panel on the right: **Type**, **Make / model**, **Serial number**, **Source / range**, **Calibrated**, **Calibration due**, **Status**, **Calibration certificate**, **Calibrated by** and **NOTES**.
4. **Status** is Calibration not recorded, Calibration expired {date}, Calibration due today / tomorrow / in {n} days (within 30 days), or Calibrated until {date}.
5. Tick **Show retired** to include retired instruments.

Calibrations due within 30 days are also listed on the [Dashboard](dashboard.md).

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

1. Select the instrument and click **Edit** (tooltip "Edit the selected instrument (or record a new calibration) (F2)").
2. Enter the new calibration and due dates, laboratory and certificate number.
3. Click **Save Changes**. The side sheet closes and the details show the instrument again.

## Retire or delete an instrument

1. Select it and click **Retire**. A retired instrument is no longer offered for new tests; past tests keep it. Click **Return to Use** to bring it back.
2. To delete, click the trash button (tooltip "Delete the selected instrument (only if it was never used) (Delete)") and confirm. While editing an instrument, **Delete** is also in the side sheet's **More actions** (⋯) menu. Only an instrument that was never used in a recorded test or shielding verification can be deleted; otherwise retire it.

## Calibration and completing tests

A test session or shielding verification cannot be completed with an instrument whose calibration had expired by the test date. Record the new calibration here first, or save the work as a draft.

## Messages and problems

| Message | What it means | What to do |
|---|---|---|
| Required: Name | Name is empty. | Enter a name. |
| That is not a date. Type it as yyyy-mm-dd or pick it from the calendar. | A typed date could not be read. | Pick the date from the calendar, or clear the box. |
| The calibration due date is before the calibration date. | Dates are the wrong way round. | Correct them. |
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
