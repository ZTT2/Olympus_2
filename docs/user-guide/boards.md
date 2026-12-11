# Boards

Boards shows the practice's tasks as cards in columns, so you can see what is waiting, what is being worked on and what is done. The cards are the same tasks as on the Dashboard's Schedule: a task with a date is on both, and a task with no date yet is on its board only. The page also shows which units need work (the unit pipeline) and keeps finished tasks (the archive).

## Who can see it

The page is in the sidebar under **Dashboard** and is shown to Administrator and Physicist accounts only. Client accounts never see it.

- Everyone sees every card on a shared board.
- You can add tasks, and change, move and schedule the tasks assigned to you.
- Administrators can change, move, reassign and delete any task, approve finished tasks, and add boards and edit their columns.

## The header

The header holds what you do on the whole page:

- **Board** picker beside the title: the shared board the **Board** tab shows. Every database starts with the board **Practice** (To do, In progress, Done).
- **Plan Week…** (administrators and physicists): suggests site visits for a week from the units that are due, then adds them as tasks. After **Create Tasks** the week strip shows the planned week. The Dashboard can also open Boards on a given week, or straight into Plan Week.
- **New task** (Ctrl+N): adds a task to the board.
- **New ▾**: starts a task of a given kind: **Visit**, **Retest**, **Test due** or **Task**.
- **Workload…** (administrators): each physicist's sites and units due, where you can **Reassign** them.
- The **⋯** menu: **Edit columns…**, **Add board…** and **Close board…** (administrators), and **Reload** (F5).

## The tabs

- **Board**: the board chosen in the header.
- **My tasks**: your tasks on every board, in the columns To do, In progress, Review and Done.
- **Unit pipeline**: the units that need work, by work state. Read-only.
- **Archive**: finished tasks that have left their board.

Each tab shows how many tasks or units it holds. The page opens on the tab you last used since you signed in.

## Read a card

A task's card shows its kind (Visit, Retest, Test due; a plain task shows none), its name, what it is linked to (a unit and its site, or a site), its date ("Today", "Fri 20 Nov" or "Not scheduled") and the assignee's initials. A status chip says **Overdue**, **Awaiting approval** or **Approved**. A finished card shows when it will be archived, for example "Archives 28 Nov".

A visit card also shows its progress, for example "3 of 5 units tested". Point at a card, or select it, to see its buttons: **Open in Site Workspace** (Ctrl+O) and, on a visit or retest, **Start Survey** or **Start Test**.

The number beside a column's name is how many tasks it holds. When the column has a task limit it reads "3 of 4", and turns into a warning chip when the limit is reached. The limit never stops you moving a card.

## Add a task

1. Open a task board and click **New task** (Ctrl+N), or **Add task** at the foot of a column to start in that column. The task opens in a sheet on the right, so the board stays in view. Opening a card opens it in the same sheet.
2. Fill in **Task** and, if you like, **Description** and **Notes**.
3. **Board and column** says where the card will sit. A new task cannot start in a Done column.
4. A task added here has no date: **On the Schedule** is clear. Tick it to give the task a start and end; it then also appears on the Dashboard's Schedule.
5. Choose the **Kind**: **Task** (anything), **Visit** (a site visit; needs a site), **Retest** or **Test due** (need a unit). For a visit, **Units to test** lists the site's units, with the ones that are due ticked; untick any you will not test. Leave **Task** blank and the name is filled in for you, for example "Visit: Main Clinic".
6. Under **Linked to**, choose the **Site** and **Unit** the task is about, and a **Follow-up of that unit** if it is about one. All three are optional.
7. Click **Add task** (Ctrl+S), or **Cancel** (Esc).

A task linked to a site or unit has **Open in Site Workspace** at the top of its sheet, and a visit or retest also has **Start Survey** or **Start Test**, which opens the Site Workspace and starts the work. Save or cancel your changes first. In the Site Workspace a band names the task you came from; **Mark done** there moves it to the board's Done column.

## Plan from the Needs planning tray

Administrators and physicists see **Needs planning** at the left of the Board tab. It lists what has no task yet:

- **Units due**: units overdue or due soon with no open task.
- **Retests**: open follow-ups that need a retest and have no task.
- **No date**: open tasks with no date.

Drag an item onto a column or a day to plan it, or select it and press **Enter** to open it in the sheet. The button at the top of the tray folds it away and opens it again. An administrator can **Undo** a task the tray just created.

## Move a card

- Drag a card to another column to change its stage, and up or down to change its place in the column. The card moves at once; if the change cannot be saved it goes back and a message says why. After moving a card to **Done** you can click **Undo**.
- With the keyboard: select a card with Tab and the arrow keys, then press **Ctrl+Right** or **Ctrl+Left** to move it one column. **Enter** opens it.
- You can also open the task and choose another **Board and column**. This is how a task moves to another board.

What a column does depends on its type:

| Type | What it means |
|---|---|
| To do | Not started. Tasks with no date can wait here. |
| In progress | Being worked on. |
| Review | Work finished, waiting for a check before it counts as done. |
| Done | Moving a task here completes it. An administrator approves it here. Moving it out again re-opens it. |

## Complete and approve a task

1. Move the card into a **Done** column. The task is completed and its card says **Awaiting approval**. (Marking the task complete on the Dashboard does the same.)
2. An administrator clicks **Approve** on the card. The card says **Approved** and the task leaves the Schedule.
3. The card stays in Done for the board's archive period (14 days unless the board says otherwise), then moves to the **Archive** tab.
4. Only an administrator can move an approved card out of Done. That re-opens the task and clears its approval.

## Schedule a task from the board

The planning lane above the board shows two weeks, with the tasks of each day as chips ("+2 more" when there are more). Weekends are shaded.

1. Use the arrows to choose the weeks, or **This Week**.
2. Click a day to show only its tasks on the board; click it again to show them all.
3. Drag a card onto a day. The task moves to that day and keeps its time of day and its length. A task with no date becomes an all-day task on that day. **Undo** puts the old date back.
4. To take a date away again, open the task and clear **On the Schedule**.

The arrow at the right of the strip folds the days away, which leaves more room for the board on a small screen. The line "2 tasks have no date yet" counts the open tasks that are on a board only.

## Find tasks

- **Filter tasks** (Ctrl+F) keeps the cards whose name, kind, description, notes, link or assignee contains what you type. It applies once you pause typing.
- The **Assignee** chip shows one person's tasks; a **Day** chip appears when you click a day in the planning lane. **Clear** removes every filter. The bar says how many tasks are shown, for example "4 of 12 tasks".
- **Group by** splits the board into lanes: **No lanes**, **By site** or **By person**. Click a lane's heading to fold it. Administrators can drag a card into another person's lane to reassign it.
- A column's count and task limit always count every card, filtered out or not.

## The unit pipeline

Units are listed in the columns **Overdue**, **Due soon**, **Scheduled**, **Being tested**, **Report being finalized**, **Awaiting service** and **Awaiting retest**. A unit moves by itself as its testing progresses; cards cannot be dragged. Units that need nothing are not shown.

- Click a card to open the unit in the Site Workspace. A chip there brings you back to Boards.
- On a unit that is overdue or due soon and has no task, click **Schedule Task…**. The New task sheet opens with the unit's "Test due" task filled in, linked to the unit. Once it is saved the unit moves to **Scheduled**, and its card names the task.

## The archive

The **Archive** tab lists finished tasks whose archive period has passed, newest first, as a table: task, kind, board, site and unit, completed date and assignee. **Search the archive** looks in the name, description, notes, unit and site.

- Point at a row for its buttons. **Open** shows the task and its history.
- **Re-open** (administrators) puts the task back in the first To do column of its board, open and not approved.

No task is deleted for being finished. To delete a task, an administrator opens it, chooses **Delete task…** in the sheet's **⋯** menu, then confirms.

## Add a board and edit its columns (administrators)

1. In the header's **⋯** menu choose **Add board…**, or open a board and choose **Edit columns…**.
2. Enter the **Board name** and **Archive after (days)**: how long an approved task stays in Done.
3. For each column enter a name, choose its type and, if you want one, a task limit. **Add column** adds a row; the arrows move a column; the trash button removes it. The list runs top to bottom as the board runs left to right.
4. Click **Add board** or **Save**.

**Close Board…** hides a board from the page. Its finished tasks stay in the Archive. A board closes only when every task on it is completed and approved, or moved to another board. Re-opening one of its archived tasks opens the board again. The board Practice cannot be closed, because new tasks from the Dashboard go to it.

## Messages and problems

| Message | What to do |
|---|---|
| You can move only the tasks assigned to you. | Ask the assignee or an administrator to move the card. |
| This task is approved. Only an administrator can re-open it. | Ask an administrator. |
| "Practice" has no Review column | On My tasks and a unit's Tasks tab a card moves within its own board. That board has no column of the type you dropped it on. |
| A board needs at least one To do and one Done column. | Keep or add one of each in Edit Columns. |
| "In progress" still holds 2 tasks. Move them to another column first, then remove the column. | Move the cards, then remove the column. |
| "In progress" holds tasks, so it can't change between Done and another type. Move its tasks out first. | Changing the type would complete or re-open those tasks. Move them first. |
| "Project" still has 3 tasks that are open or not approved yet. Finish and approve them, or move them to another board, then close the board. | Finish and approve the tasks, or open each one and choose another board. |
| The board "Project" is closed. | A card cannot move to a closed board. Re-open one of its archived tasks to open the board again. |
| Another board is now named "Project". Rename that board first, then open this one again. | Rename the newer board, then re-open the archived task. |
| Only the assignee or an administrator can change this task. | The task dialog is showing someone else's task. You can read it; ask the assignee or an administrator to change it. |

## Related pages

- [Dashboard](dashboard.md): the Schedule shows the same tasks by day.
- [Equipment Manager](equipment-manager.md): a unit's **Tasks** tab shows the tasks linked to it.
- [Follow-ups](follow-ups.md): a task can be linked to a follow-up.
