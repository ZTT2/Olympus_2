# Dashboard

The Dashboard is the first page administrators and physicists see after signing in. It shows what needs attention (units due for testing, test equipment calibrations and open follow-ups), how many units are in Olympus, and a Schedule where you plan and track tasks.

## Who can see it
- Administrators and physicists. It is their starting page.
- Client accounts do not see it; they start on the [Client Report Viewer](client-report-viewer.md).
- On the Schedule, everyone can add a task, edit their own tasks and mark them complete. Only administrators can edit other people's tasks, delete or approve tasks, and choose who a task is assigned to.
- The same tasks are the cards of the [Boards](boards.md) page. A task with no date is on its board only; the line under the day's tasks says how many there are, and **Open Boards** goes there.

## Read the tiles
Four tiles run across the top. Each shows a count, a short label and a hint:
- **Overdue units** ("Past their test due date"): units whose test date has passed, or that were never tested.
- **Due in 30 days** ("Schedule these next").
- **Open follow-ups** (for example "2 not yet reported to the site").
- **Calibration expired** ("Test equipment out of date").

Overdue units and expired calibrations show their count in the error colour; due units and follow-ups use the warning colour. Click a tile to show only that group in **Needs attention**. Click it again, or click **Clear filter**, to see everything. Hover over a tile for its name and count.

Beside **Today** (the Schedule), **Units by modality** shows one bar per modality, with the number of units and sites in its header ("18 units · 2 sites"). Hover over the header to see how many units are up to date. If it says "No units recorded yet", add units in the [Equipment Manager](equipment-manager.md).

Click **Charts** in the **Units by modality** header to open the other dashboard charts in a window, one at a time. Use the arrows, or the **Go to chart** list, to move between them. The title names the chart shown, for example **Equipment by Modality**, **Units by Work State**, **Tests Completed per Month**, **Overdue Units by Site** or **Open Follow-ups by Severity**. In **Units by Work State**, a unit is "Scheduled" when the calendar has an open "Test due" task for it, "Being tested" when it has a draft test session, and "Report being finalized" when its latest test session is complete but not signed.

## Work through Needs attention
1. Look at the **Needs attention** panel ("Units, calibrations and follow-ups in one list"). It groups the rows: **Overdue for testing**, **Due soon**, **Test equipment calibration** and **Follow-ups**, each with a count.
2. Each row shows a name, a second line of details, a status chip, and one button. Hover over the chip on a unit row to see its due date.
3. Click the row's button:
   - **Start test** (overdue units) opens the testing dialog on a new test of the unit, over its **Test Results** tab in the [Equipment Manager](equipment-manager.md). **Cancel** leaves you on that tab; nothing is saved until **Save Draft** or **Complete**.
   - **Schedule** (units due soon) opens the **New task** dialog. See the next section.
   - **Open** (calibrations and follow-ups) goes to [Test Equipment](test-equipment.md) or [Follow-ups](follow-ups.md).
4. A line under the list reads, for example, "QC: … due · … missed · … out of limit this week | Follow-ups: … open". See [Daily QC](daily-qc.md).
5. Click the reload button at the top right of the panel to read the page again. "Last updated" shows when it was last read.

If nothing needs attention, the panel says "Nothing needs attention". If a tile filter is on and its group is empty, it says "Nothing in this group".

## Resume your open drafts
**My open drafts** (under **Today**) lists the tests you started and saved as a draft, newest first: the unit, its site, the test date and how far it got ("12 / 30 done"). Click **Resume** to open the draft in the testing dialog. The card is hidden when you have no drafts. A draft belongs to you when its **Physicist** is your name.

## Put a due test on your schedule
1. In **Needs attention**, find the unit.
2. Click **Schedule** on its row. On an overdue row, click the calendar button beside **Start test** (tooltip "Schedule this test: choose the date and details").
3. The **New task** dialog opens already filled in: the name "Test due: <unit>", an all-day task on the due date (today if the test is overdue or never done), assigned to you. The name cannot be changed, because it ties the task to the unit's test. Change the date or details if you like, then click **Add task**. Nothing is added until you do; **Cancel** adds nothing.
4. If this test is already on the schedule, Olympus says so instead of opening the dialog.

## Browse the Schedule
1. The schedule panel is titled **Today** when the selected day is today, and **Schedule** on any other day. Hover over its title to see the scope: administrators see "All team tasks"; everyone else sees "Tasks assigned to you".
2. Choose **Day**, **Week** or **Month** to change what the panel shows. The line under the title names the period, and its tooltip says how many days have tasks.
3. Use the arrow buttons ("Previous day", "Next day", and the same for week and month) to move. Click **Today** to jump back to today.
4. Click a day in the week strip or the month grid. A dot marks days with tasks (two dots for more than one task). Hover over a day to see how many tasks it has.
5. The tasks for the selected day are listed below, with their time, name and assignee. An empty day says "Nothing scheduled". Click a task to see its status, time, assignee, description, notes and attached images.

A task's status is one of: Open, Overdue, Awaiting approval, or Approved – not yet complete. Each task also shows the board and column its card is in, for example "Practice · In progress". When there is more than one board, the **Board** list under the tasks shows one board's tasks only.

## Add a task
1. Click **New task** (tooltip "Add a task on the selected day"), or click **Add a task** on an empty day. The dialog is titled **New task**.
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
2. An administrator then selects it and clicks **Approve**. An approved, completed task leaves the Schedule. It stays in the Done column of its board and moves to the Archive after the board's archive period; see [Boards](boards.md).

## Export the schedule or the billing list

The **Export** button (file icon) in the Today panel's header opens a menu.

- **Export to Calendar (.ics)…**: choose **Next 30 days**, **Next 90 days** or **All future tasks**, tick **Only my tasks** (administrators) and **Add the units' due dates** if you want them, click **Export** and choose where to save the file. Open or import it in Outlook, Google Calendar or Apple Calendar. Importing a newer file later updates the tasks you imported before instead of adding copies.
- **Billing Export…** (administrators and physicists): choose the **First month** and **Last month** (last month to start with), leave **Signed only** ticked to count only signed tests, click **Export** and choose where to save the CSV. It lists every completed test session of every site with its site, unit, modality, test type, suite, test date, signed date, physicist and whether it was a retest, and below that the number of test sessions per month, site and modality.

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
- [Daily QC](daily-qc.md) — the weekly QC counts shown under Needs attention.
- [Test Equipment](test-equipment.md) — calibration dates.
- [Admin](admin.md) — standard test intervals and client site access.
