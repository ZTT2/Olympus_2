# Equipment Manager

The Equipment Manager is the register of every unit at every site: one list to find, compare and change many units at once. Open a unit to work on it in the [Site Workspace](site-workspace.md). The page's older site view (site band, units and unit tabs) is still there while the Site Workspace takes over its tabs.

## The unit register
1. When you open the page, you see **Equipment Manager** with the lead "Every unit at every site in one list. Open a unit to work on it in the Site Workspace." and the scope chip **All sites** (or the site the Site filter picks).
2. The list has the columns **Unit**, **Site**, **Modality**, **Serial**, **Room**, **Last tested**, **Next due**, **Status**, **Follow-ups** (open follow-ups) and **Primary physicist**. Click a column heading to sort by it.
3. **Status** is one pill with a word: **Overdue**, **Never tested**, **Due in 30 days**, **Current**, **Not scheduled**, **Out of service** or **Retired**. Point at it for the exact text, such as "12 days overdue".
4. The filter bar under the header: type in "Filter by site, unit, room or serial" (Ctrl+F), or use the chips **Overdue** and **Open follow-ups** (each with its count) and **Site**, **Modality**, **Status**, **Service status** and **Primary physicist**. Active filters show as chips with an x; **Clear all** removes them. Retired units are hidden unless **Service status** or **Status** is set to **Retired**. On the right: "N of M units", the view switch **List** / **By site** (a heading per site with its count) and the sort (**Site**, **Next due**, **Unit**). Your filters are kept when you come back, and can be saved as a view.
5. **Enter** or a double-click opens the unit in the Site Workspace. Right-click a unit for **Open in Site Workspace**, **Open Site in Site Workspace**, **Show Unit Tabs** (the unit's tabs on this page), **Edit Unit** (F2), **Add Unit** (Ctrl+N), **Duplicate Unit**, **Retire Unit…** or **Return to Service**, and **Delete Unit** (Delete).
6. **Add Unit** (Ctrl+N) adds a unit at the site the Site filter picks, or at the selected unit's site. With neither, Olympus asks you to choose the site first.
7. Beside it are **Import Sites and Units** and **Export** (the units shown, or the selected units). **Add Site…** and **Refresh** (F5) are in the **...** menu.
8. While the list loads you see grey placeholder rows. With no units yet, the page offers **Import Sites and Units**; when the filters hide every unit, **Clear all**.

## Change many units at once
1. Select units with Ctrl+click or Shift+click. With two or more selected, the filter bar becomes "N selected" with **Set Primary Physicist**, **Set Test Interval**, **Set Service Status**, **Export Selected** and **Clear selection**.
2. Pick a value from the button's menu. Each unit is changed once and written to the audit trail; Olympus shows how many units changed. Units that already have the value are left alone.
3. **Set Service Status** offers **In service** and **Out of service**; retired units are left alone. Retire a unit with **Retire Unit…** (it asks for the date and reason).

## Who can see it
- Administrators and physicists. Clients use the read-only [Client Report Viewer](client-report-viewer.md) instead.
- Everything on this page can be changed by those who can see it.

## Find a site or unit (the older site view)
1. Right-click a unit in the register and choose **Show Unit Tabs** to open its site here.
2. (The site cards are gone from this page: a site opens in the Site Workspace.)
3. The search box finds a site or unit too (see below).
4. At the top of the open site, the site band shows its photo, a **SITE** drop-down (tooltip "Change site") to jump to another site, and its **Address**, **Contact**, **Facility** and **Phone**. Click **Site details** (tooltip "Site details: shortcode, test status, primary physicist") to see **Shortcode**, **Site test status**, **Primary physicist** and the **UNITS AT SITE** count, split by type (X-RAY, FLUOROSCOPY, CT · MRI · ULTRASOUND, MAMMOGRAPHY, NUCLEAR MEDICINE). Click **All Sites** (tooltip "Back to the list of sites") to return to the register.
5. Beside the band are **Edit Site**, **Plan Visit** and a **...** button (tooltip "More site actions") with **Manage contacts…** and **Delete site…**.
6. The **Units** pane lists the units at the site, grouped by modality, with the columns Unit, Serial, Room and Status. Filter it with "Filter by modality, make, model or serial", then click a unit.
7. The unit pane on the right is called **Unit Details** until you pick a unit, with the note "Its details, tests and reports open here." Once you pick one, it shows the unit's name, a status chip and **Edit Unit**, and has the tabs **Details**, **Test Results**, **Performance**, **Reference Comparisons**, **Reports**, **Images**, **Service Log** and, for X-ray, ultrasound and gamma camera units, **Components**. Ctrl+N always adds a unit here; on the Reports, Service Log and Components tabs use their own Add button.

You can also use the search box in the header ("Search sites, units, tests, actions…  (Ctrl+K)"): a test opens here on the unit's Test Results tab, and a site or unit opens in the [Site Workspace](site-workspace.md). The open site's band has **Open in Site Workspace**, which opens the selected unit (or the site) there.

## Add a site
1. On the site cards, click the dashed **Add Site** card at the end (or **Add Site** when there are no sites yet). The dialog is called **Add Site**.
2. Fill in **Site Name \***, **Parent Facility \***, **Address Line 1 \***, **City \***, **State \***, **ZIP \*** and **Shortcode \***. **Address Line 2** and **Primary Physicist** are optional.
3. Optionally click the **SITE PHOTO** area ("Click to choose a photo") to add a site photo. Click the photo again to replace it.
4. Click **Add Site**. Olympus shows "Site added successfully". **Cancel** shows "Site addition canceled".

## Edit or delete a site
1. Open the site.
2. To edit, click **Edit Site**, change the fields and click **Save Changes**. Olympus shows "Site edited successfully".
3. To delete, click the **...** button ("More site actions"), choose **Delete site…** and confirm with **Delete**. The warning reads "Delete the selected site? WARNING: This action cannot be undone". Olympus shows "Site deleted successfully".

## Manage a site's contacts
1. Open the site, click the **...** button ("More site actions") and choose **Manage contacts…**. The dialog is called "Points of Contact".
2. Click **New Contact**, or pick a contact from the list.
3. Fill in **Name \***, **Role**, **Phone**, **Email** and **Notes**. Tick **Primary contact for this site** for the contact shown in the site band.
4. Click **Add Contact** (new) or **Save Contact** (existing). Use **Delete** to remove one and **Close** when done.

If a site has no contact, **Contact** and **Phone** in the site band show a dash.

## Add or edit a unit
1. Open a site, then click **Add Unit** in the Units pane (tooltip "Add a unit to this site (Ctrl+N)"). To change a unit, select it and click **Edit Unit** (tooltip "Edit the selected unit (F2 in the units list)").
2. Choose **Modality \***, then **Manufacturer \*** and **Model \***. The makes and models come from the reference models on the [Resources](resources.md) page.
3. Enter **Serial Number \*** (it must be unique). Optionally fill in **Model Number**, **Local ID**, **Department**, **Room** and **Primary Physicist**.
4. Set **Test interval**: "Standard for the modality" uses the interval set in the Admin page; the other choices override it for this unit, and "Not scheduled (this unit)" removes it from due lists. **Custom…** shows a **Custom interval (months)** field for any whole number of months from 1 to 120.
5. Add **Notes** and a photo if you like (**UNIT PHOTO**).
6. Click **Add Unit** (or **Save Changes**). Olympus shows "Unit added" or "Unit saved".

To delete a unit, select it, click the red trash button ("Delete selected unit (Delete)") and confirm. The warning is "Delete the selected unit? WARNING: This action cannot be undone", followed by "Unit deleted successfully".

## Read a unit's details
On the **Details** tab you see the make, model, modality, **Serial no.**, **Model no.**, **Local ID**, **Room**, **Department**, **Primary physicist**, **Last tested**, **Status**, **Next due** and **Test interval**, and the **NOTES** ("No notes recorded." when empty). **Next due** reads "Not scheduled", "Now (never tested)", or a date followed by the due state.

## Start a test
1. Select the unit and open the **Test Results** tab. The muted line at the top names the test suite and release in use.
2. Click **New Test** (tooltip "Start testing this unit"), or **Start from Last** to start a new test with the readings of the unit's last completed test. The testing dialog opens with the tabs **Tests**, **Walkthrough**, **Summary**, **Test equipment** and **Images**.
3. Set **Test date \*** (pick it from the calendar, or type it as yyyy-mm-dd), **Test type** and **Physicist**.
4. The **Tests** tab has a row of tabs. When the suite has input pages, the first is **Data Entry** (with the number of tables): every input page of the test, where you type, paste or import the page readings. Each table shows **Used by:** with the tests that read it. Then there is one tab per section, with how many of its tests are done ("3 / 8"). A test card shows its formula, the **Readings used** (the page values it reads, read-only), **Edit in Data Entry** (jumps to that table and highlights it), **Walkthrough**, and any chart the report draws for that test. Switch **Tabs | Side by side** to see Data Entry on the left and a section's results on the right; Olympus remembers your choice. On a test card, type each reading and press Enter for the next one. For pass/fail items, type P, F or N. Olympus shows the result, "✓ Pass" or "✗ Fail", and the **Limits** beside the entry. A small line shows the previous value; a note such as "Changed +25% since the previous test: check the set-up and the reading" appears when a reading moved by more than 10 %. Tick **Not performed** to skip an item, and add notes for the report.
5. The **Data** menu at the top of the **Tests** tab has **Copy previous readings** (fills only empty fields from the last test, and ticks the instruments it used), **Import meter file…** (fills readings from a CSV exported by your meter; columns: Name, Value, Unit) and **Export input pages…**. The walkthrough button on a test jumps to its instructions in the **Walkthrough** tab.
6. On **Test equipment**, tick the instruments you used. Add them first on the [Test Equipment](test-equipment.md) page.
7. On **Summary**, check the counts (Passed, Failed, Still to do, Not performed) and the table with each test's **Previous** value, then write **Session notes** (findings and recommendations for the client).
8. Choose how to save:
   - **Save Draft** (Ctrl+S) keeps your work to finish later. Drafts do not count for statistics, due dates or clients.
   - **Complete** (Ctrl+Enter) saves the test as final. Failed items are added to [Follow-ups](follow-ups.md).
9. **Export PDF** saves the report; **Close** (Esc) leaves without saving. The footer reads, from the right: **Complete**, **Save Draft**, **Export PDF**, then **Close**, so Close never sits between the two saves.

On a laptop, switch on **Focus mode** (beside **Report preview**, or press F11): Olympus goes full screen and the testing
dialog takes the whole screen. Esc or F11 puts the window back as it was (Esc then closes the dialog as usual); closing the
dialog puts it back too. Olympus remembers focus mode for your account. Press F1 in the testing dialog to open this section.

### Attach images to a test
1. In the testing dialog, open the **Images** tab.
2. Click **Add image series** and choose **Add image series from DICOM files or a ZIP…** or **Add image series from a folder…**. Olympus first saves the test as a draft so the images can be linked.
3. Or choose **Add image series from the unit library…** to link a series already saved for this unit.
4. Use **Open** to view a series and **Unlink** to remove the link. Tick **Show in report** on a key image to print it in the report. The chip on a test row (a picture symbol and a number) opens that test's linked series.

## View a unit's test suite
1. Select the unit and open the **Test Results** tab.
2. Click the **...** button (tooltip "More actions for the selected test") and choose **View suite**. A read-only window opens with the tests this unit gets for your account: the sections, each test with its formula, its limits and criteria, and its walkthrough.
3. The window follows the same suite assignment and make or model changes that the **Test Results** tab shows. It changes nothing, so close it when you are done.

## Calculations in the walkthrough
On the **Walkthrough** tab of the testing dialog, each step for a test now has a **Calculation** block. It shows the test's formula as it is written, with the limits beside it. Use it to check how a result is worked out before you enter the readings. The **Tests** tab is unchanged.

## What changed in your tests
When your tests change, Olympus shows a window titled **What changed in your tests** after you sign in. Your tests change when the practice default release changes, or when your release is changed for you. The window lists each modality you have units for, with its version change (for example version 3 to version 5), a summary of what changed, and the notes the changes came with.

- Click **Close** to close the window. Olympus will not show it again for that release.
- The first time you sign in after an update, Olympus records the current release and shows nothing.
- Sessions you started before the change keep the release they started on.

## Continue, open or retest a test
- Select a test in the list and click **Continue** (draft), **Open** (complete) or **Open / Amend** (signed). You can also double-click it. The list shows Date, Type, Physicist, Result, Signed, Retest and Report.
- Open the **...** button ("More actions for the selected test") for the rest. **Retest failed tests** starts a new test of only the failed items of a completed failed test, linked to the original test's follow-ups. **View report** ("View the selected test's report") shows the report, and **Export PDF…** saves it. **View suite** opens the unit's suite. **Delete test…** deletes a test; signed tests cannot be deleted.
- Tick **Internal Copy** (when it is shown) to keep internal blocks in the report. Clients always get a client copy.

## Sign a test
1. Select a completed test and click **Sign**.
2. In the **Sign Test** dialog, check **Physicist \*** and **Credentials \*** (for example MS, DABR). They are filled in from your account.
3. Click **Sign and Lock**. Olympus shows "Test signed by <name>".
4. A signed test is locked. To change it later, open it ("Amend Signed Test"), enter the **Reason for amendment \***, and click **Save Amendment**. The change is recorded as a new version. To see what an amendment changed, choose **Compare with signed version** in the test's **⋯** or right-click menu (or **Compare with Signed Version** at the top of the testing dialog): it lists each reading, result, status and note before and after, with who amended it, when and why. Pick any two versions in **From** and **To**.

## Check performance and compare with other units
- **Performance** tab: summary tiles (for example "Completed tests", "Latest within limits"), a **Results over time** chart for the test you choose in the drop-down, and a **RESULTS BY TEST** table with Limits, Latest, Status, Average, Std dev, Tests and Within limits.
- **Reference Comparisons** tab: compares this unit with every unit of the same make and model. Tests where the unit's average is 2 or more standard deviations from the model's are flagged "Unusual for this model". The unit must be linked to a reference model for this to work.
- **Site summary**: click the chart button in the Units pane (tooltip "Summarise and compare the test results of the site's units, by modality"). Choose a **Modality**, and tick **Latest results** to show each unit's most recent result instead of its average.

## Attach and view reports
1. Open the **Reports** tab. These are files such as service reports, not test reports.
2. Click **Add Report** (tooltip "Attach a report file to this unit"). Click **Choose File**, then enter **Title \***, pick the **Type \*** (Annual survey, Acceptance test, Shielding verification, Corrective action, Service report or Other), and set the **Report date** (calendar, or typed as yyyy-mm-dd) and **Notes**.
3. Click **Add Report**. Olympus shows "Report added". Client accounts assigned to this site can view it.
4. To read one, select it and click **View Report** (tooltip "Open the report in the viewer"). To remove one, select it and click the red trash button, then confirm. The message reads "The report and its file in Olympus will be permanently removed."

## Record that a report was sent
1. On the **Test Results** tab, select a signed test.
2. Open the **...** button and choose **Mark report sent** when you send its report to the site. The **Report** column shows "Sent" and the date.
3. Choose **Mark acknowledged** when the site confirms it has the report.

Until the site acknowledges the report of the unit's latest signed test, the Dashboard shows the unit as **Report sent**.

## Keep a unit's service log
1. Open the **Service Log** tab.
2. Click **Add Service Call** to add a service call: the vendor, the opened date and a description.
3. When the vendor has finished, select the call, click **Edit** and enter the **Closed** date.

While a service call has no closed date, the Dashboard shows the unit as **Awaiting service**.

## Record a unit's detectors, transducers or collimators
1. Open the **Components** tab (X-ray, ultrasound and gamma camera units).
2. Click **Add**, pick the detector, transducer or collimator from the catalogue and enter its serial number and an optional label (for example "Wall stand" or "Probe 2").
3. To change the serial number, label or notes, select it and click **Edit**; to take it off the unit, click **Remove** (the catalogue entry stays).

The list to pick from is the catalogue on the [Resources](resources.md) page. When it is empty, add the entries there first.

## See a unit's tasks
1. Open the **Tasks** tab. The tasks linked to the unit are shown as cards in the columns **To do**, **In progress**, **Review** and **Done**, each with its board and column, date and assignee.
2. Click **Add Task** to start a task that is already linked to the unit, with no date yet. Nothing is saved until **Add task**.
3. Drag a card to another column to change its stage, or click it to open the task. You can move and change your own tasks; administrators any task.
4. While a linked task is open, the unit's work state is Scheduled. The same cards are on the [Boards](boards.md) page.

## View and manage a unit's images
1. Open the **Images** tab to see the unit's saved image series, grouped, with baseline history and details on the right.
2. Use **Add image series…** to save new images, **Open** to view one, **Compare with baseline**, **Mark as baseline** (test series only), **Edit details**, **Download DICOM (ZIP)**, or the red trash button to delete.

## Plan a site visit
1. Open the site and click **Plan Visit** (tooltip "Plan today's visit: every unit due at this site, most urgent first").
2. The **Site Visit** dialog lists every unit due within 30 days. Click **Test** on a unit to start its test. The plan comes back when you finish.
3. Click **Export Plan** to save the plan as a spreadsheet, or **Visit Report** to make one PDF of all tests completed at this site today (listed under **COMPLETED TODAY**).
4. When all units are done, Olympus shows "Every unit due at <site> has been tested. Export the visit report from Plan Visit."

## Survey a site (one screen for the whole visit)
Physicists and administrators only. Start it with **Start Survey** in the **Site Visit** dialog, with **Start Survey** on a site in the [Site Workspace](site-workspace.md), or by typing "start survey" and the site's name in the search box (**Start survey at …**).
1. The survey fills the window. On the left are the visit's units, most urgent first, each with its state: **To do**, **In progress** (a draft), **Completed**, **Signed** or **Skipped**. Click a unit to go to it.
2. On the right is the unit's test, the same as the testing dialog. A unit with a draft opens that draft; otherwise a new test starts with the test equipment of the previous unit already ticked (only instruments still calibrated on the test date).
3. **Complete & Next** completes the test and opens the next unit still to test. **Save Draft** saves and keeps the unit on screen. **Previous Unit** and **Next Unit** move without completing: what you entered is saved as a draft.
4. **Images** opens the test's Images tab (the unit's image series, **Add from unit library**, open in the DICOM Viewer).
5. **Skip** leaves a unit untested on this visit: type the reason and click **Skip Unit**. A skipped unit shows its reason; **Undo Skip** brings it back. Skips are kept while the survey is open.
6. **Finish** (or completing the last unit) shows the **Visit Summary**: each unit with its passed and failed counts or its skip reason. From there use **Sign All**, **Visit Report** and **Mark Reports Sent**, as in the Site Visit dialog. **Back to Units** returns to the units.
7. **Close** (or Esc) saves the test on screen as a draft and closes the survey.

## Export to a spreadsheet
1. Click the spreadsheet button in the Units pane (tooltip "Export to a spreadsheet (CSV)").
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
| Required: Test date | The test date is empty. | Pick the date from the calendar. |
| That is not a date. Type it as yyyy-mm-dd or pick it from the calendar. | A typed date could not be read. | Pick the date from the calendar, or retype it, for example 2026-11-06. |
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
