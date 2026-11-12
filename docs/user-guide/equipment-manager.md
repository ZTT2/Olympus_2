# Equipment Manager

The Equipment Manager is where you keep your sites and their units, record tests, sign them, attach reports and images, and plan a day's visit.

## Who can see it
- Administrators and physicists. Clients use the read-only [Client Report Viewer](client-report-viewer.md) instead.
- Everything on this page can be changed by those who can see it.

## Find a site or unit
1. In the **Sites** panel, type in the filter box ("Filter by name, shortcode, facility or state"), or scroll the list. The columns are State, Facility, Site and Shortcode.
2. Click a site. The top of the page shows its name and address, **Parent facility**, **Shortcode**, **Site test status** and **Primary physicist**, plus a count of its units by type (X-RAY, FLUOROSCOPY, CT · MRI · ULTRASOUND, MAMMOGRAPHY, NUCLEAR MEDICINE) and its **POINT OF CONTACT**.
3. In the **Units** panel, filter by "modality, make, model or serial", then click a unit. The columns are Modality, Make, Model and Serial Number.
4. The **Unit Details** panel on the right has the tabs **Details**, **Testing**, **Performance**, **Reference Comparisons**, **Reports**, **Images** and **Service Log**.

You can also use the search box in the header ("Search sites, units, serial numbers, tests…  (Ctrl+K)") to jump straight to a site, unit or test. The refresh button on the Sites panel (tooltip "Reload from database") reloads the lists.

## Add a site
1. Click the **+** button in the Sites panel (tooltip "Add new site").
2. Fill in **Parent Facility \***, **Site Name \***, **Address Line 1 \***, **City \***, **State \***, **ZIP \*** and **Shortcode \***. **Address Line 2** and **Primary Physicist** are optional.
3. Optionally click the photo area ("Click to choose a photo") to add a site photo.
4. Click **Add Site**. Olympus shows "Site added successfully". **Cancel** shows "Site addition canceled".

## Edit or delete a site
1. Select the site.
2. To edit, click the pencil button ("Edit selected site"), change the fields and click **Save Changes**. Olympus shows "Site edited successfully".
3. To delete, click the red trash button ("Delete selected site") and confirm with **Delete**. The warning reads "Delete the selected site? WARNING: This action cannot be undone". Olympus shows "Site deleted successfully".

## Manage a site's contacts
1. Select the site and click **Edit** next to **POINT OF CONTACT** (tooltip "Add, edit or delete the site's contacts"). The dialog is called "Points of Contact".
2. Click **New Contact**, or pick a contact from the list.
3. Fill in **Name \***, **Role**, **Phone**, **Email** and **Notes**. Tick **Primary contact for this site** for the contact shown on the page.
4. Click **Add Contact** (new) or **Save Contact** (existing). Use **Delete** to remove one and **Close** when done.

If a site has no contact the page says "No contact recorded for this site."

## Add or edit a unit
1. Select a site, then click **+** in the Units panel (tooltip "Add unit to the selected site"). To change a unit, select it and click the pencil button ("Edit selected unit").
2. Choose **Modality \***, then **Manufacturer \*** and **Model \***. The makes and models come from the reference models on the [Resources](resources.md) page.
3. Enter **Serial Number \*** (it must be unique). Optionally fill in **Model Number**, **Local ID**, **Department**, **Room** and **Primary Physicist**.
4. Set **Test interval**: "Standard for the modality" uses the interval set in the Admin page; the other choices override it for this unit, and "Not scheduled (this unit)" removes it from due lists. **Custom…** shows a **Custom interval (months)** field for any whole number of months from 1 to 120.
5. Add **Notes** and a photo if you like (**UNIT PHOTO**).
6. Click **Add Unit** (or **Save Changes**). Olympus shows "Unit added" or "Unit saved".

To delete a unit, select it, click the red trash button ("Delete selected unit") and confirm. The warning is "Delete the selected unit? WARNING: This action cannot be undone", followed by "Unit deleted successfully".

## Read a unit's details
On the **Details** tab you see the make, model, modality, **Serial no.**, **Room**, **Model no.**, **Last tested**, **Local ID**, **Status**, **Department**, **Physicist**, **Next due** and **Interval**, and the **NOTES**. **Next due** reads "Not scheduled", "Now (never tested)", or a date followed by the due state.

## Start a test
1. Select the unit and open the **Testing** tab. The line at the top names the test protocol in use.
2. Click **New Test** (tooltip "Start testing this unit"). The testing dialog opens with the tabs **Tests**, **Testing Walkthrough**, **Summary**, **Test Equipment** and **Images**.
3. Set **Test date \*** (as yyyy-mm-dd), **Test type** and **Physicist**.
4. On the **Tests** tab, type each reading and press Enter for the next one. For pass/fail items, type P, F or N. Olympus shows the result, "✓ Pass" or "✗ Fail", and the **Limits** beside the entry. A small line shows the previous value; a note such as "Changed +25% since the previous test: check the set-up and the reading" appears when a reading moved by more than 10 %. Tick **Not performed** to skip an item, and add notes for the report.
5. Helpful buttons at the top: **Copy Previous Readings** fills only empty fields from the last test. **Import Meter File** fills readings from a CSV exported by your meter (columns: Name, Value, Unit). **Walkthrough** on a test jumps to its instructions in the **Testing Walkthrough** tab.
6. On **Test Equipment**, tick the instruments you used. Add them first on the [Test Equipment](test-equipment.md) page.
7. On **Summary**, check the counts (Passed, Failed, Still to do, Not performed) and the table with each test's **Previous** value, then write **Session notes** (findings and recommendations for the client).
8. Choose how to save:
   - **Save Draft** (Ctrl+S) keeps your work to finish later. Drafts do not count for statistics, due dates or clients.
   - **Complete** (Ctrl+Enter) saves the test as final. Failed items are added to [Follow-ups](follow-ups.md).
9. **Export PDF** saves the report; **Close** leaves without saving.

### Attach images to a test
1. In the testing dialog, open the **Images** tab.
2. Click **Add image series…** and choose "From DICOM files or a ZIP…" or "From a folder…". Olympus first saves the test as a draft so the images can be linked.
3. Or click **Add from unit library…** to link a series already saved for this unit.
4. Use **Open** to view a series and **Unlink** to remove the link. Tick **Show in report** on a key image to print it in the report. The chip on a test row (a picture symbol and a number) opens that test's linked series.

## View a unit's test suite
1. Select the unit and open the **Testing** tab.
2. Click **View Suite**. A read-only window opens with the tests this unit gets for your account: the sections, each test with its formula, its limits and criteria, and its walkthrough.
3. The window follows the same suite assignment and make or model changes that the Testing tab shows. It changes nothing, so close it when you are done.

## Calculations in the walkthrough
On the **Testing Walkthrough** tab of the testing dialog, each step for a test now has a **Calculation** block. It shows the test's formula as it is written, with the limits beside it. Use it to check how a result is worked out before you enter the readings. The **Tests** tab is unchanged.

## What changed in your tests
When your tests change, Olympus shows a window titled **What changed in your tests** after you sign in. Your tests change when the practice default release changes, or when your release is changed for you. The window lists each modality you have units for, with its version change (for example version 3 to version 5), a summary of what changed, and the notes the changes came with.

- Click **Got It** to close the window. Olympus will not show it again for that release.
- The first time you sign in after an update, Olympus records the current release and shows nothing.
- Sessions you started before the change keep the release they started on.

## Continue, open or retest a test
- Select a test in the list and click **Continue** (draft), **Open** (complete) or **Open / Amend** (signed). The list shows Date, Type, Physicist, Status, Result, Signed and Retest.
- Click **Retest Failed** on a completed failed test to start a new test of only the failed items, linked to the original test's follow-ups.
- Click the eye button ("View the selected test's report") to read the report, or the download button ("Export the selected test's report as a PDF") to save it.
- Click the red trash button to delete a test. Signed tests cannot be deleted.

## Sign a test
1. Select a completed test and click **Sign**.
2. In the **Sign Test** dialog, check **Physicist \*** and **Credentials \*** (for example MS, DABR). They are filled in from your account.
3. Click **Sign and Lock**. Olympus shows "Test signed by <name>".
4. A signed test is locked. To change it later, open it ("Amend Signed Test"), enter the **Reason for amendment \***, and click **Save Amendment**. The change is recorded as a new version.

## Check performance and compare with other units
- **Performance** tab: summary tiles (for example "Completed tests", "Latest within limits"), a **Results over time** chart for the test you choose in the drop-down, and a **RESULTS BY TEST** table with Limits, Latest, Status, Average, Std dev, Tests and Within limits.
- **Reference Comparisons** tab: compares this unit with every unit of the same make and model. Tests where the unit's average is 2 or more standard deviations from the model's are flagged "Unusual for this model". The unit must be linked to a reference model for this to work.
- **Site summary**: click the chart button in the Units panel (tooltip "Summarise and compare the test results of the site's units, by modality"). Choose a **Modality**, and tick **Latest results** to show each unit's most recent result instead of its average.

## Attach and view reports
1. Open the **Reports** tab. These are files such as service reports, not test reports.
2. Click **+** (tooltip "Attach a report file to this unit"). Click **Choose File**, then enter **Title \***, pick the **Type \*** (Annual survey, Acceptance test, Shielding verification, Corrective action, Service report or Other), and set the **Report date** (yyyy-mm-dd) and **Notes**.
3. Click **Add Report**. Olympus shows "Report added". Client accounts assigned to this site can view it.
4. To read one, select it and click **View**. To remove one, select it and click the red trash button, then confirm. The message reads "The report and its file in Olympus will be permanently removed."

## Record that a report was sent
1. On the **Testing** tab, select a signed test.
2. Click **Mark Sent** when you send its report to the site. The **Report** column shows "Sent" and the date.
3. Click **Mark Acknowledged** when the site confirms it has the report.

Until the site acknowledges the report of the unit's latest signed test, the Dashboard shows the unit as **Report sent**.

## Keep a unit's service log
1. Open the **Service Log** tab.
2. Click **+** to add a service call: the vendor, the opened date and a description.
3. When the vendor has finished, select the call, click **Edit** and enter the **Closed** date.

While a service call has no closed date, the Dashboard shows the unit as **Awaiting service**.

## View and manage a unit's images
1. Open the **Images** tab to see the unit's saved image series, grouped, with baseline history and details on the right.
2. Use **Add image series…** to save new images, **Open** to view one, **Compare with baseline**, **Mark as baseline** (test series only), **Edit details**, **Download DICOM (ZIP)**, or the red trash button to delete.

## Plan a site visit
1. Select the site and click the calendar-check button in the Sites panel (tooltip "Plan today's visit: every unit due at this site, most urgent first").
2. The **Site Visit** dialog lists every unit due within 30 days. Click **Test** on a unit to start its test. The plan comes back when you finish.
3. Click **Export Plan** to save the plan as a spreadsheet, or **Visit Report** to make one PDF of all tests completed at this site today (listed under **COMPLETED TODAY**).
4. When all units are done, Olympus shows "Every unit due at <site> has been tested. Export the visit report from Plan Visit."

## Export to a spreadsheet
1. Click the spreadsheet button in the Units panel (tooltip "Export to a spreadsheet (CSV)").
2. Choose **Units at this site** or **Test results (selected unit, or the whole site)**.
3. Choose where to save. Olympus shows "Saved <file>". The file opens in Excel.

## Messages and problems
| Message | What it means | What to do |
|---|---|---|
| Required: <field names> | Required boxes for a site or unit are empty. | Fill in the named fields. |
| Choose a make and model from the Resources reference models. | The make and model are not on the reference list. | Pick from the list, or add them on the Resources page first. |
| A unit with serial number <number> already exists. | Serial numbers must be unique. | Check the number, or find the existing unit. |
| No <group> reference models yet. Add the make and model on the Resources page first. | There is nothing to choose from for this modality. | Add the reference model in [Resources](resources.md). |
| Could not save the site / unit: … | The save failed. | Try again; report it if it repeats. |
| No test protocol is defined for this unit's modality. | There is no test list for this kind of unit. | Contact your administrator. |
| Enter the test date as yyyy-mm-dd. | The test date is not valid. | Retype it, for example 2026-11-06. |
| This test is signed. Enter the reason for the change to save it as an amendment. | You are changing a signed test. | Fill in **Reason for amendment \***. |
| Could not save the test: … | The test was not saved. | Try again. |
| Enter the name of the physicist signing the test. / Enter the physicist's credentials (for example DABR, MS). | A signing field is empty. | Fill it in. |
| Every field already has a value: nothing was copied. | **Copy Previous Readings** only fills empty fields. | Clear a field first if you want it replaced. |
| Could not read the file: … | The meter file could not be read. | Check it is a CSV with columns Name, Value, Unit. |
| Saved as a draft so the images can be linked. | Images need a saved test to link to. | Carry on; complete the test later. |
| This test is signed. Enter an amendment reason to change its images. | Images on a signed test need a reason. | Fill in **Reason for amendment \***. |
| This unit has no test series that aren't linked to a test yet. | Nothing is left in the unit's library to link. | Use **Add image series…** instead. |
| Test completed: n failed items added to Follow-ups | The test is complete and failures were logged. | Review them in [Follow-ups](follow-ups.md). |
| Test completed / Test saved as a draft / Amendment saved | The save worked. | Nothing to do. |
| Delete the <type> of <date>? The test and all of its results will be permanently removed. | Confirmation before deleting a test. | Confirm only if you are sure. |
| Images linked to a signed test can't be deleted. | Signed tests keep their images. | Amend the test if needed. |
| This unit isn't linked to a reference model. Edit the unit and choose its make and model from the Resources list to compare it with other units of its kind. | The comparison needs a reference model. | Edit the unit and choose its make and model. |
| This unit has no completed tests yet, so there is nothing to compare. | Only Complete tests count. | Complete a test. |
| No completed tests have been recorded for this unit. | (Read-only view) no Complete tests. | Nothing to do. |
| The report file could not be found. | The attached report's file is missing. | Delete and add the report again. |
| Choose the report file. / Enter the report date as year-month-day, e.g. 2026-11-06. | Report details are incomplete. | Fix and retry. |
| Choose a test series to compare with its baseline. / No baseline for <scan setting> yet. / This series is the baseline for <scan setting>. | You cannot compare right now. | Pick a test series that has an older baseline. |
| Only test series can be baselines. | Artifact records cannot be baselines. | Choose a test series. |
| Could not export: … | The spreadsheet was not saved. | Try another location. |
| Enter the contact's name. / That email address doesn't look valid. / That phone number needs at least 7 digits. | The contact was not saved. | Correct the field. |

## Related pages
- [Client Report Viewer](client-report-viewer.md) — what clients see of your sites, units, tests and reports.
- [Dashboard](dashboard.md) — which units are due and your schedule.
- [Follow-ups](follow-ups.md) — items created when a test fails.
- [Resources](resources.md) — reference models for makes and models.
- [Test Equipment](test-equipment.md) — instruments used in tests.
- [DICOM Viewer](dicom-viewer.md) — save images to a unit.
- [Shielding](shielding.md) — shielding designs.
- [Admin](admin.md) — standard test intervals and client site access.
