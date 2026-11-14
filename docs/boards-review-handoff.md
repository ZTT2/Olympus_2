# Boards review: repair handoff for Claude Opus

## Task

Fix the five findings below in Olympus_2. Verify each finding before changing code. Add regression tests for each confirmed failure.

Read `AGENTS.md` and `CONTEXT.md` first. Follow the current repository rules for claims, planning, tests, version changes, commits, and pushes.

Keep changes within this review scope. Do not change the user's database. Use isolated test databases for failure cases.

## Review baseline

- Review date: 14 November 2026.
- Reviewed branch: `master`.
- Reviewed commits: `a96a07b` through `b992d53`, inclusive.
- Comparison: `git diff a96a07b^ b992d53`.
- Scope: five Boards commits, 65 changed files.
- Findings: five Major issues. No Blocker findings identified.
- Method: code inspection, caller inspection, and existing test inspection.
- Build result: 0 warnings and 0 errors.
- Test summary: 5,944 passed; 4 skipped across the two test projects.
- No fixes or regression tests were added during the review.

The failure cases below were identified through code inspection. They were not reproduced with new executable tests during that review.

Line numbers refer to `b992d53`. Locate the named methods again if the code has changed. Compare current code before applying any suggested fix.

The snippets are implementation outlines, not complete patches. Some outlines require new internal overloads or fields.

## Relevant rules and files

Read the relevant sections, not the complete large documents:

- `CODEBASE.md`: sections 0, 13.4, and 14, plus the affected feature sections.
- `glossary.md`: Due dates, visits and the schedule; Overloaded words; Known drift.
- `architecture.md`: transactions, access control, errors, section 13, and decisions D84–D86.

Preserve these rules:

1. Administrators can change any task. Physicists can change only their assigned tasks. Client accounts cannot change tasks.
2. Only administrators can change boards and columns.
3. Entering Done completes a task. Leaving Done reopens it and clears its approval.
4. A finished task is both completed and approved.
5. Archiving normally depends on completion, approval, and the board's archive period.
6. Keep data changes and their audit entries in the same transaction.
7. Keep transaction ownership in the repository or manager, not in a view model.
8. Use the existing load-error and write-error paths.

Likely test files:

- `Tests/Olympus_2.Tests/Integration/TaskBoardTests.cs`
- `Tests/Olympus_2.Tests/ViewModels/BoardsPageTests.cs`
- `Tests/Olympus_2.Tests/ViewModels/HomeSidebarTests.cs`
- Existing tests for page-leave guards and calendar attachments, where applicable.

## 1. Major: failed reads can erase task links

**Location:** `ViewModels/TaskEditorViewModel.cs:259`, `LoadBoardsAndLinks`; writes at approximately lines 486–489 in `Save`.

### Evidence and effect

`LoadBoardsAndLinks` calls `Attempt` but discards its returned error. `Attempt` logs failures and returns a message; it does not display that message automatically.

The selections initially contain `LinkChoice.None`. A failed board, site, unit, or follow-up read can leave selections empty or partly loaded.

`CanSave` depends on access rights, not load success. `Save` copies those selections into the task's link fields. This can erase existing links.

### Required fix

Retain and display the load error. Refuse Save until all required link data has loaded successfully. Provide recovery through the established load/retry pattern where practical.

Do not treat an unsuccessful read as a user selection of None. Apply loaded selections together after successful reads where possible.

Minimal guard outline:

```csharp
_linksLoadError = Attempt(() => { /* existing reads */ },
    "Could not read the boards and links.");

// At the start of Save, before task fields change:
if (_linksLoadError is not null)
{
    ErrorMessage = _linksLoadError;
    return;
}
```

This outline alone does not provide Retry. Integrate recovery with the existing error-handling design.

### Regression tests and acceptance

1. Create a task with a unit link and a follow-up link.
2. Force a required read to fail before the selections are restored.
3. Execute Save and verify that the stored links remain unchanged.
4. Verify that the dialog displays an error.
5. Restore the read path and retry. Verify that the correct selections return and Save succeeds.
6. Repeat the preservation check for a task linked only to a site.

Use a narrow test seam if necessary. Do not alter production data or depend on timing-sensitive database locks.

## 2. Major: retrying a failed move can duplicate attachments

**Location:** `ViewModels/TaskEditorViewModel.cs:500–514`, `Save`.

**Related code:** `Models/CalendarTaskRepository.cs:342–360`, attachment inserts and transaction commit; `Models/CalendarTaskRepository.Boards.cs`, `MoveTask`.

### Evidence and effect

The dialog first calls `SaveTask`, which commits the task and new attachments. It then calls `MoveTask` in a separate transaction.

A failed or refused move leaves the dialog open. The newly inserted attachment objects still have `Id == 0`.

Another Save selects those objects as new attachments and inserts them again. Repeated attempts can create repeated image rows and audit entries.

A stale target column, a closed target board, or a database failure during the move can expose this path.

### Required fix

Prefer one repository operation for the edit, attachment changes, and requested move. Use one connection and transaction. Check the destination and access rules within that transaction.

Do not nest calls to public methods that each open and commit their own transactions.

Repository outline, requiring transaction-taking internal helpers:

```csharp
using var transaction = connection.BeginTransaction();
var id = SaveTask(transaction, task, added, removed, actor);
var move = MoveTask(transaction, id, columnId, -1, actor);
if (!move.Moved)
    throw new InvalidOperationException(move.Refusal);
transaction.Commit();
```

Skip the move when no column change was requested. Preserve normal saves and new-task behavior.

Keep audit writes inside the same transaction. Do not publish generated IDs or completion state to mutable input objects before commit succeeds.

If partial saves must remain, reconcile attachment IDs after each successful commit and make retries safe. Explain that choice in the final report.

### Regression tests and acceptance

1. Open an existing task and add an attachment.
2. Request a move whose target becomes invalid before Save.
3. Execute Save and verify that the operation fails without partial writes under the preferred atomic design.
4. Select a valid destination and retry.
5. Verify that exactly one attachment exists and audit entries match committed changes.
6. Verify that a refused move does not commit attachment removals or changed task fields.

Simulate the stale destination with repository calls in an isolated test. No second running app is required.

## 3. Major: deferred navigation omits page actions

**Location:** `ViewModels/HomeViewModel.cs:124–130`, `GoToBoards`; also line 113 in `GoToDashboard`.

**Related code:** `HomeViewModel.Open:64`; `ShieldingViewModel.SitePicker.cs:26`, `TryLeave`.

### Evidence and effect

`Open` can defer navigation when the current page has unsaved changes. Its stored retry callback invokes only `Open(page, title)`.

`GoToBoards` assigns `OpenUnit` after calling `Open`. That assignment does not run when the deferred callback later creates the Boards page.

Pipeline cards then have no navigation action. The same sequence leaves the Dashboard's `OpenBoards` delegate unset.

### Required fix

Ensure that deferred navigation runs the complete destination setup. Either retry the complete navigation command or initialize destination delegates inside the successful page-opening path.

One option, before each existing `Open` call:

```csharp
// In GoToBoards, after the access check:
if (!MayLeaveCurrentPage(GoToBoards)) return;

// In GoToDashboard, after the access check:
if (!MayLeaveCurrentPage(GoToDashboard)) return;
```

Check that the selected design does not display two leave prompts. Preserve cancellation and existing access checks.

### Regression tests and acceptance

1. Start from a page with a deferred leave guard, such as an unsaved Shielding design.
2. Request Boards. Confirm Save or Discard.
3. Verify that a pipeline card opens its unit in Equipment Manager.
4. Repeat navigation to Dashboard. Verify that Open Boards works.
5. Verify that Cancel retains the current page without creating the destination page.
6. Verify that ordinary navigation still works without a prompt.

Test the shell's delegate setup. Assigning delegates directly in a Boards test does not cover this failure.

## 4. Major: closing a board hides recently finished tasks

**Location:** `Models/CalendarTaskRepository.Boards.cs:149`, `GetArchivedTasks`.

**Related code:** `Models/Boards/TaskBoardManager.cs:298`, `SetClosed`; `GetBoards`; `GetTasksAssignedTo`; `BoardsViewModel.ReopenArchivedTask`.

### Evidence and effect

`SetClosed` permits closing a board when every task is completed and approved. It does not require the archive period to have elapsed.

Board tabs and My tasks exclude closed boards. `GetArchivedTasks` still requires the normal archive period, which defaults to 14 days.

A recently finished task can therefore disappear from the accessible board and archive lists. An unlinked task has no unit Tasks tab as another route.

The UI reopens a closed board through an archived task. That route is unavailable while the task waits for its archive period.

The user guide states that a closed board's finished tasks stay in Archive. The current query does not ensure that behavior.

### Required fix

Keep finished tasks accessible after closing their board. Prefer including finished tasks from closed boards in the Archive query.

Suggested query predicate:

```csharp
var archiveFilter =
    $"({ArchivedSql} OR " +
    "(b.IsClosed = 1 AND t.IsCompleted = 1 AND t.IsApproved = 1))";
```

Use that predicate in `GetArchivedTasks`, retaining its search, board filter, ordering, and limit.

Distinguish archive-list visibility from the normal age-based archive rule. Check effects on account deletion, board counts, labels, and reopening.

Do not silently redefine `BoardRules.IsArchived` across the app. If the fix requires changing architecture D84, follow the repository's approval rule first.

### Regression tests and acceptance

1. Create a non-default board with a 14-day archive period.
2. Create an unlinked task, complete it, and approve it today.
3. Close the board today.
4. Verify that Archive immediately provides access to the task.
5. Reopen the task and verify that its board reopens and its approval clears.
6. Verify that an open board's recently finished task still follows its configured archive period.
7. Verify archive search and board filtering for the closed-board task.

## 5. Major: new tasks can enter closed boards

**Location:** `Models/CalendarTaskRepository.cs:518`, `ColumnForNewTask`.

**Related code:** `CalendarTaskRepository.Boards.cs`, the closed-target check in `MoveTask`.

### Evidence and effect

`ColumnForNewTask` accepts an explicit non-Done column without checking its board's `IsClosed` value.

The fallback query also lacks that check. A requested Done column can therefore fall back to a non-Done column on a closed board.

A stale column selection can create an unfinished task on a hidden board. An undated, unlinked task then has no normal calendar or unit route.

`MoveTask` already refuses closed destinations. New-task creation must enforce the same invariant.

### Required fix

Check the destination board inside the existing save transaction. Apply the check before both explicit-column selection and Done-column fallback.

Guard outline:

```csharp
var closed = Db.ScalarLong(transaction, """
    SELECT COUNT(*) FROM TaskBoardColumns c
    JOIN TaskBoards b ON b.ID = c.BoardID
    WHERE c.ID = $id AND b.IsClosed = 1
    """, ("$id", requestedColumnId));
if (closed > 0)
    throw new InvalidOperationException("That board is closed.");
```

Preserve the valid default-board behavior when no explicit column was supplied. Do not silently redirect a request for a closed board.

### Regression tests and acceptance

1. Capture an empty non-default board's column IDs, then close the board.
2. Attempt to save a new undated task into its To do column. Verify refusal.
3. Repeat with an In progress column.
4. Repeat with its Done column to cover fallback selection.
5. Verify that no task, attachment, or creation audit entry remains after refusal.
6. Verify that new tasks still enter valid open boards and the default board.

## Completion checks

1. Demonstrate each confirmed failure with a regression test before or alongside its fix.
2. Run focused tests during implementation.
3. Run the final build and complete test suite required by `AGENTS.md`.
4. Apply the required app version change once for the repair task.
5. Complete UI checks if the fixes change a dialog or layout.
6. Review changed access checks, transaction boundaries, audit entries, and retry behavior.
7. Remove file claims when the work ends.
8. Commit and push according to the current repository rules.

Report which findings were fixed, the verification results, the version change, and the short commit hash. Explain any rejected finding with current-code evidence.
