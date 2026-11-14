# Dashboard

The Dashboard is the first page administrators and physicists see after signing in. It shows how many sites and units are in Olympus, which units are due for testing, and a Schedule where you plan and track tasks.

## Who can see it
- Administrators and physicists. It is their starting page.
- Client accounts do not see it; they start on the [Client Report Viewer](client-report-viewer.md).
- On the Schedule, everyone can add a task and mark their own tasks complete. Only administrators can edit, delete or approve tasks, and choose who a task is assigned to.

## Read the summary cards
The four cards across the top are:
- **Total Facility Count** ("Active and archived in database"): the number of sites. The card says "Facility", but it counts sites.
- **Facility Count** ("Tested by current user"): currently shows a fixed placeholder value, not real data. Ignore it for now.
- **Total Unit Count** ("All units in database").
- **Testing Status**: three numbers, in this order: Overdue, Due in 30 days, Up to date. Hover over the first number to see "Past their due date, or never tested".

Each card shows "Last updated" with the time the figures were loaded. The chart panel shows one chart at a time; the arrows in its header step through them and the title names the chart shown: **Equipment by Modality**, **Units by Work State** (done, report sent, due soon, overdue, awaiting service, awaiting retest, and the units in progress: scheduled, being tested, report being finalized), **Tests Completed per Month** (the last 12 months), **Overdue Units by Site** and **Open Follow-ups by Severity**. A unit is "scheduled" when the calendar has an open "Test due" task for it, "being tested" when it has a draft test session, and "report being finalized" when its latest test session is complete but not signed. If it says "No units recorded yet", add units in the [Equipment Manager](equipment-manager.md).

## Find units that are due for testing
1. Look at the **Due for Testing** panel. Its subtitle reads, for example, "3 overdue · 5 due within 30 days".
2. Each row shows the unit, its details, a badge with its due state, and "Due" with the date.
3. A second line shows the Daily QC and Follow-ups summary ("Daily QC: … due · … missed · … out of limit this week | Follow-ups: … open"). See [Daily QC](daily-qc.md) and [Follow-ups](follow-ups.md).
4. Under **TEST EQUIPMENT CALIBRATION** you see test equipment whose calibration is expired or due soon. See [Test Equipment](test-equipment.md).

If nothing is due, the panel says "No units are overdue or due in the next 30 days."

## Put a due test on your schedule
1. In **Due for Testing**, find the unit.
2. Click **Schedule** on its row (on an overdue row, the calendar button beside **Start test**; tooltip "Schedule this test: choose the date and details").
3. The **New task** dialog opens already filled in: the name "Test due: <unit>", an all-day task on the due date (today if the test is overdue or never done), assigned to you. Change the date or details if you like, then click **Add task**. Nothing is added until you do; **Cancel** adds nothing.
4. If this test is already on the schedule, Olympus says so instead of opening the dialog.

## Browse the Schedule
1. In the **Schedule** panel, read the line under the title. Administrators see "All team tasks"; everyone else sees "Tasks assigned to you".
2. Use the arrow buttons ("Previous month", "Next month") to change month. Click **Today** to jump back to today.
3. Click a day in the grid. A dot marks days with tasks (two dots for more than one task). Hover over a day to see how many tasks it has.
4. The tasks for that day are listed below the grid. Click a task to see its status, time, assignee, description, notes and attached images.

A task's status is one of: Open, Overdue, Awaiting approval, or Approved – not yet complete.

## Add a task
1. Click **New task** (tooltip "Add a task on the selected day"), or click **Add a task** on an empty day.
2. Fill in **Task \*** (for example "Annual survey – CT room 2"). Add a **Description** if you want.
3. Under **When**, enter **Starts** and **Ends**. Tick **All day** to choose only the first and last day.
4. Choose **Assigned to \*** (administrators only; for everyone else it is you, with the note "Tasks you add are assigned to you.").
5. Optionally add **Notes** (access instructions, contacts, equipment to bring) and images with **Add images**. Images can be PNG, JPEG, GIF, BMP or WebP, up to 10 MB each.
6. Click **Add task**. Olympus shows "Task added to the calendar".

## Edit or delete a task (administrators)
1. Click the task in the day list.
2. Click **Edit**, change the details and click **Save changes**. Olympus shows "Task updated".
3. To remove it, click the trash button (tooltip "Delete task") and confirm. The dialog says "The task and its images are removed from the calendar. This can't be undone." Olympus shows "Task deleted".

## Complete and approve a task
1. The person the task is assigned to selects it and clicks **Mark complete**.
2. An administrator then selects it and clicks **Approve**. Approved, completed tasks are removed from the calendar.

## Messages and problems
| Message | What it means | What to do |
|---|---|---|
| This test is already on the schedule | A task for this unit's test is already open. | Look for it on the due date, or finish it first. |
| Could not add the task: … | The task could not be saved. | Try again; if it keeps happening, tell your administrator. |
| Give the task a name. | **Task** is empty. | Type a name. |
| Choose who this task is assigned to. | **Assigned to** is empty. | Pick a person. |
| Choose the first and last day. / Enter both a start and an end date and time. | A date or time is missing. | Fill in **Starts** and **Ends**. |
| The last day can't be before the first day. / The end must be after the start. | The dates are in the wrong order. | Correct them. |
| Skipped: <file> (over 10 MB) | An image was too large or could not be read, so it was not attached. | Use a smaller image. |
| Could not save the task: … | The save failed. | Try again. |
| Task marked complete. Waiting for admin approval | Your completion is recorded; an administrator must approve it. | Ask an administrator to approve it. |
| Task completed and approved, so it was removed from the calendar | The task was already approved. | Nothing to do. |
| Task approved / Approved and removed from the calendar | An administrator approved the task. | Nothing to do. |

## Related pages
- [Equipment Manager](equipment-manager.md) — open a unit and start its test.
- [Follow-ups](follow-ups.md) — open items from failed tests.
- [Daily QC](daily-qc.md) — the weekly QC counts shown in Due for Testing.
- [Test Equipment](test-equipment.md) — calibration dates.
- [Admin](admin.md) — standard test intervals and client site access.
