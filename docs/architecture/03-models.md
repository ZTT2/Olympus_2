# Models and managers

Part of the [Olympus architecture](../../architecture.md) file and function reference (§14). Written from the source at commit `0d8c37f` (version 2.9.3) on 20 November 2026.

Domain types and the static managers that own the SQL: sites and units, accounts and access, reference data, calendar and boards, QC, dosimetry, shielding, imaging, report templates, simulation records, test sessions, test suites and the formula engine.

Every file has an overview and a table of its members with inputs, outputs and behaviour. Views (`.axaml`) list their regions and controls instead.

## Contents

- [Models](#models) (36 files)
- [Models/Audit](#modelsaudit) (1 files)
- [Models/Boards](#modelsboards) (4 files)
- [Models/Dosimetry](#modelsdosimetry) (3 files)
- [Models/Imaging](#modelsimaging) (16 files)
- [Models/Qc](#modelsqc) (3 files)
- [Models/Reporting](#modelsreporting) (14 files)
- [Models/Shielding](#modelsshielding) (3 files)
- [Models/SimMed](#modelssimmed) (27 files)
- [Models/Simulation](#modelssimulation) (15 files)
- [Models/Testing](#modelstesting) (14 files)
- [Models/Testing/Suites](#modelstestingsuites) (36 files)
- [Models/Testing/Suites/Formulas](#modelstestingsuitesformulas) (25 files)

## Models

| File | Lines |
|---|---|
| [CalendarTask.cs](#calendartaskcs) | 205 |
| [CalendarTaskRepository.Boards.cs](#calendartaskrepositoryboardscs) | 253 |
| [CalendarTaskRepository.cs](#calendartaskrepositorycs) | 553 |
| [ClientAccess.cs](#clientaccesscs) | 342 |
| [CtProtocols.cs](#ctprotocolscs) | 118 |
| [DashboardCharts.cs](#dashboardchartscs) | 504 |
| [EquipmentManager.cs](#equipmentmanagercs) | 326 |
| [Floorplan.cs](#floorplancs) | 650 |
| [FloorplanItems.cs](#floorplanitemscs) | 242 |
| [GlobalSearch.cs](#globalsearchcs) | 112 |
| [NumberText.cs](#numbertextcs) | 149 |
| [PerformanceAverages.cs](#performanceaveragescs) | 82 |
| [PracticeBrand.cs](#practicebrandcs) | 273 |
| [ReferenceComponents.cs](#referencecomponentscs) | 384 |
| [ReferenceData.cs](#referencedatacs) | 443 |
| [ReferenceDataManager.cs](#referencedatamanagercs) | 378 |
| [ReferenceModelFields.cs](#referencemodelfieldscs) | 298 |
| [ReferenceModelRetiredKeys.cs](#referencemodelretiredkeyscs) | 156 |
| [ReferenceModelSeeder.cs](#referencemodelseedercs) | 208 |
| [ServiceCalls.cs](#servicecallscs) | 146 |
| [ShieldingDesign.cs](#shieldingdesigncs) | 255 |
| [ShieldingManager.Audit.cs](#shieldingmanagerauditcs) | 137 |
| [ShieldingManager.cs](#shieldingmanagercs) | 433 |
| [ShieldingManager.LeadEquivalent.cs](#shieldingmanagerleadequivalentcs) | 60 |
| [ShieldingManager.Revisions.cs](#shieldingmanagerrevisionscs) | 200 |
| [SitePointsOfContact.cs](#sitepointsofcontactcs) | 170 |
| [Sites.cs](#sitescs) | 41 |
| [SiteVisit.cs](#sitevisitcs) | 56 |
| [TextTools.cs](#texttoolscs) | 52 |
| [Units.cs](#unitscs) | 71 |
| [User.cs](#usercs) | 115 |
| [UserAuthentication.cs](#userauthenticationcs) | 110 |
| [UserManager.cs](#usermanagercs) | 424 |

### CalendarTask.cs

`Models/CalendarTask.cs` · 205 lines

Task model (`CalendarTask`, an `ObservableObject`) and image attachment model (`TaskAttachment`). A task is a card on a task board and, when scheduled, an entry on the dashboard calendar. Most members are plain data columns of the `CalendarTasks` table plus joined display names (board, column, unit, site, follow-up) that are read but never written. The rest are computed display strings and status flags used by the Boards and Dashboard views. `TaskAttachment` holds image bytes read from `CalendarTaskAttachments` and decodes an Avalonia `Bitmap` thumbnail once at load time.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `CalendarTask` (class) | - | - | Observable task/card model. |
| `CalendarTask` (copy constructor) / `CopyFrom` | `other` (CalendarTask) | - / void | Copies the data properties only (not `IsSelected`, which is UI state). The task editor works on a copy and writes it back with `CopyFrom` as soon as `SaveTask` succeeds (a reflection test covers every property). |
| `CalendarTask.IsSelected` | - | bool | `[ObservableProperty]` UI-only highlight in the dashboard agenda; not stored. |
| Stored properties | - | - | `Id`, `Name`, `Description`, `StartAt`, `EndAt`, `Notes`, `AssignedUserId`, `AssignedUserName`, `CreatedByUserId`, `IsCompleted`, `CompletedAt`, `IsApproved`, `ApprovedByUserId`, `ApprovedAt`, `BoardId`, `ColumnId`, `CardOrder` (position in column, smallest first), `IsScheduled` (default true; false = board only, never on the calendar), `UnitId`, `SiteId`, `FollowUpId` (optional links). Plain auto-properties. |
| Joined read-only properties | - | - | `BoardName`, `ColumnName`, `ColumnType`, `ArchiveAfterDays` (default `TaskBoard.DefaultArchiveAfterDays`), `UnitSerialNumber`, `UnitModality`, `SiteName`, `FollowUpName`, `FollowUpSeverity`: names behind the IDs, filled by the repository's SELECT. |
| `HasUnit`, `HasSite`, `HasFollowUp` | - | bool | True when the corresponding id is non-null. |
| `LinkText` | - | string - " · "-joined list | Unit serial number (or "Unit" when blank), site name (when non-blank), and "follow-up" / "follow-up, <severity>"; empty when nothing is linked. |
| `HasLink` | - | bool | `LinkText` is non-empty. |
| `BoardColumnText` | - | string | "<Board> · <Column>", empty when the column name is blank (task not saved). |
| `HasBoardColumn` | - | bool | `BoardColumnText` non-empty. |
| `IsFinished` | - | bool | Completed and approved. |
| `ArchivesOn` | - | DateTime? | Delegates to `BoardRules.ArchivesOn(...)` with the board's archive period; null while not finished. |
| `CardDateText` | - | string | Card date line: "Archives d MMM" for finished tasks, "Completed d MMM" for completed ones, "Not scheduled", "Today", or "ddd d MMM" of `StartAt`. Uses current culture and `DateTime.Today`. |
| `TimeRangeText` | - | string | "h:mm tt – h:mm tt" when start and end are the same date, else "MMM d, h:mm tt – MMM d, h:mm tt". |
| `IsOverdue` | - | bool | Scheduled, not completed, and `EndAt` earlier than `DateTime.Now`. |
| `IsAwaitingApproval` | - | bool | Completed but not approved. |
| `IsApprovedPending` | - | bool | Approved but not completed. |
| `IsOpen` | - | bool | Not completed, not approved and not overdue. |
| `HasDescription`, `HasNotes` | - | bool | Text is non-blank. |
| `StatusText` | - | string | "Awaiting approval", "Approved – not yet complete", "Overdue" or "Open" (first match in that order). |
| `ScheduleText` | - | string | "Not scheduled"; "All day" for exactly midnight-to-next-midnight; `TimeRangeText` for single-day (or end exactly next midnight) tasks; "ddd MMM d, h:mm tt – ..." for multi-day. |
| `AssigneeInitials` | - | string | `User.InitialsOf(AssignedUserName)`. |
| `TaskAttachment` (class) | - | - | An image attached to a task; bytes live in the database. |
| `TaskAttachment` properties | - | - | `Id`, `TaskId`, `FileName`, `ContentType`, `Data` (byte[]), `AddedAt`; `Thumbnail` (Bitmap?, private setter). |
| `TaskAttachment.LoadThumbnail` | - | void | Decodes `Data` into an Avalonia `Bitmap` via a `MemoryStream` and stores it in `Thumbnail`; any exception sets `Thumbnail` to null (UI falls back to the file name). Decodes at full resolution. |

### CalendarTaskRepository.Boards.cs

`Models/CalendarTaskRepository.Boards.cs` · 253 lines

Second half of the partial static class `CalendarTaskRepository`: the board-side operations on `CalendarTasks`. Covers moving cards between columns (with Done/re-open side effects and card renumbering), scheduling and unscheduling, the board, my-tasks, archive, week-range and unit-linked task lists, clearing dangling links when units/sites/follow-ups are deleted, and re-homing tasks when a user account is deleted. All writes happen in a single transaction and write audit-trail rows through `AuditTrail`. Tables touched: `CalendarTasks`, `TaskBoardColumns`, `TaskBoards`, `Users`, `Units`, `Sites`, `TestIssues`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `MoveResult` (record) | `Moved` (bool), `Refusal` (string?), `Effect` (MoveEffect) | - | Outcome of `MoveTask`: moved or not, the sentence to show when refused, and the completion effect. |
| `MoveTask` | `taskId` (int), `columnId` (int) - target column, `index` (int) - position (negative = end), `actor` (User) | `MoveResult` | In one transaction: loads the task (assignee, completed/approved flags, current column) and the target column (board, type, board closed); returns a refusal if either is missing or the board is closed; asks `BoardRules.PlanMove` whether the actor may do it. Updates BoardID/ColumnID plus completion (Complete sets IsCompleted/CompletedAt; Reopen clears completion and approval). For a Done column with index <= 0 puts the card on top (MIN(CardOrder)-1, never renumbering); otherwise rebuilds the order of the non-archived cards in the column with the task inserted at `index` and renumbers from the column's smallest CardOrder. Writes audit rows for Column, Completed and Approved changes. |
| `SetSchedule` | `taskId` (int), `startAt` (DateTime?), `endAt` (DateTime?), `actor` (User) | void | Throws ArgumentException if only one date is given or end <= start; throws InvalidOperationException when the task is gone and UnauthorizedAccessException unless `BoardRules.CanChange(actor, assignee)`. Sets StartAt/EndAt/IsScheduled=1, or with both null sets IsScheduled=0 (dates kept). Audits StartAt, EndAt and Scheduled via before/after `ReadAuditFields`. |
| `QueryTasks` | `tail` (string) - SQL after the shared SELECT, `parameters` (name/value tuples) | `List<CalendarTask>` | Runs `SelectTaskColumns + tail` via `Db.Query` with `ReadTask`. |
| `GetBoardTasks` | `boardId` (int), `now` (DateTime) | `List<CalendarTask>` | Non-archived tasks of a board ordered by CardOrder, ID; no per-user filter. |
| `GetTasksAssignedTo` | `userId` (int), `now` (DateTime) | `List<CalendarTask>` | Tasks assigned to a user on non-closed boards, non-archived (My tasks tab). |
| `GetArchivedTasks` | `boardId` (int?) - null = all boards, `search` (string?) - text filter, `now` (DateTime), `limit` (int, default `DefaultArchiveLimit` = 500) | `List<CalendarTask>` | Archived tasks, newest completion/approval first. The search strips `%` and `_` and does LIKE on name, description, notes, unit serial, linked site and the unit's site. |
| `GetTasksInRange` | `firstDay`, `lastDay` (DateTime) - inclusive days, `viewer` (User) | `List<CalendarTask>` | Calendar tasks overlapping the range (StartAt < end-of-last-day AND EndAt > start-of-first-day, on-calendar only) for the viewer (admins see all), ordered by start. |
| `CountUnscheduled` | `viewer` (User) | int | Count of unscheduled, not-completed tasks visible to the viewer (all boards, open or closed). |
| `GetTasksForUnit` | `unitId` (int), `now` (DateTime) | `List<CalendarTask>` | Non-archived tasks linked to a unit, ordered by IsCompleted, StartAt. |
| `GetOpenUnitTasks` | - | `List<CalendarTask>` | Every non-completed task linked to any unit, scheduled first then by start; used by `UnitPipeline`. |
| `OpenTaskUnitIds` | - | `HashSet<int>` | Distinct unit ids with an open linked task; returns an empty set when the table is missing (`DatabaseSchema.IsMissingTable`); other database errors propagate. |
| `HasBoardColumns` | `connection` (SqliteConnection) | bool | True when `CalendarTasks` has a `ColumnID` column and `TaskBoards` exists. |
| `ClearDanglingLinks` | `transaction` (SqliteTransaction) | void | No-op without board columns; else nulls UnitID/SiteID/FollowUpID on tasks pointing at rows that no longer exist in `Units`, `Sites`, `TestIssues`. |
| `CountTasksBlockingUserDeletion` | `transaction`, `userId` (int) | long | Count of tasks assigned to, created by or approved by the user that are not archived (all tasks when the board columns are missing). |
| `ForgetUser` | `transaction`, `userId` (int), `heirUserId` (int?) - the deleting admin | void | Chooses the heir (given id if different, else the lowest-id other administrator; returns if none). Writes an audit row per assigned task, keeps the leaving user's display name in `AssignedUserName` (when not already set), and reassigns AssignedUserID to the heir. CreatedByUserID and ApprovedByUserID stay as stored (WP-70, A05-07): user IDs are never reused, and no screen shows a name for them. |

### CalendarTaskRepository.cs

`Models/CalendarTaskRepository.cs` · 553 lines

First half of the static partial `CalendarTaskRepository`: schema creation, the shared SELECT/row mapper, calendar queries, the save/delete/complete/approve writes and the audit helpers. Dates are stored as ISO-8601 local text ("s" format) so they compare as strings. Owns tables `CalendarTasks` (with additive columns BoardID, ColumnID, CardOrder, IsScheduled, UnitID, SiteID, FollowUpID, AssignedUserName) and `CalendarTaskAttachments` (image blobs); board tables belong to `TaskBoardManager`. Every change writes an `AuditTrail` row (entity "CalendarTask").

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `IsoFormat` (const) | - | string | "s" - sortable local date text. |
| `EnsureTables` | - | void | Creates `CalendarTasks` and `CalendarTaskAttachments` if missing, adds the board/link columns with `Db.EnsureColumns`, then calls `TaskBoardManager.CreateTables()` (default board, column back-fill). |
| `GetUsers` | - | `List<User>` | Users assignable to tasks: `AccessLevel IS NULL OR AccessLevel < 2`, ordered by last name, first name, username; fills UserId, FirstName, LastName, Username, Title only. |
| `GetTasksForDay` | `day` (DateTime), `viewer` (User), `boardId` (int?) | `List<CalendarTask>` | Calendar tasks overlapping the day, visible to the viewer (non-admins see only their own), optionally limited to one board, ordered by StartAt. |
| `GetTaskCountsByDay` | `firstDay`, `lastDay`, `viewer`, `boardId` (int?) | `Dictionary<DateTime,int>` | Selects start/end of calendar tasks overlapping the range and counts each task on every day it overlaps (end exactly at midnight does not count the next day). |
| `GetTask` | `taskId` (int) | `CalendarTask?` | One task by id with joined names, or null. |
| `GetAttachments` | `taskId` (int) | `List<TaskAttachment>` | All attachments of a task including blob data, calls `LoadThumbnail` on each; AddedAt parsed with ParseExact. |
| `SaveTask` | `task` (CalendarTask), `addedAttachments`, `removedAttachmentIds`, `actor` (User) | int - task id | Throws UnauthorizedAccessException for client accounts or non-admins editing/assigning to others. For an unscheduled task sets StartAt=EndAt=now. Runs `SaveTaskInTransaction`; on any exception resets a new task's Id to 0. Each added attachment's `Id` and `TaskId` are set only after the commit. |
| `SaveTaskInTransaction` | same as `SaveTask` | int | One transaction: re-checks ownership for non-admin updates; INSERT (chooses board/column via `ColumnForNewTask`, CardOrder = max+1, CreatedBy = actor, audit "Created") or UPDATE (clears the stored assignee name when the assignee changes; throws InvalidOperationException if no row; audits field-by-field diffs). Then deletes removed attachments and inserts added ones, auditing each. Commits, then writes each inserted attachment's id back. Board, column, completion and approval are not touched. |
| `DeleteTask` | `taskId` (int), `actor` (User) | void | Administrators only (UnauthorizedAccessException otherwise); deletes the task's attachments and the task, audits "Deleted". |
| `Entity` (const) | - | string | "CalendarTask" audit entity name. |
| `TaskKey` | `taskId` | string | Invariant-culture id text used as audit key. |
| `AuditFields` (record struct) | - | - | Text snapshot used for audit diffs: Name, Description, StartAt, EndAt, Notes, AssignedTo, Scheduled, Unit, Site, FollowUp. |
| `ReadAuditFields` | `transaction`, `taskId` | `AuditFields` | Reads the snapshot (dates blank when unscheduled; unit as "S/N <serial>"; assignee as stored name or username); default struct when the task is missing. |
| `MarkComplete` | `taskId` (int), `assignedUserId` (int) | bool - now finished | UPDATE that completes the task only if it is assigned to that user and not yet completed, and moves it to the top of its board's first Done column. Audits Completed and Column. Returns whether the task is now completed and approved. |
| `Approve` | `taskId` (int), `actor` (User) | bool - now finished | Throws `UnauthorizedAccessException` unless the actor may edit (`BoardRules.ClientRefusal`) and is an administrator (`ApproveRefusal`). Sets IsApproved/ApprovedBy (the actor's id)/ApprovedAt only while the task is completed and not approved (`IsApproved = 0 AND ApprovedAt IS NULL` in the UPDATE: the stale-write guard, WP-74); audits "Approved"; returns whether the task is finished. When nothing was written: a deleted task throws `InvalidOperationException(TaskGone)`, one approved meanwhile `InvalidOperationException(ApprovedElsewhere)` (`RefuseStaleApproval`, private); a task that is simply not completed returns false. |
| `ApprovedElsewhere`, `TaskGone` (constants) | - | string | "This task was approved or changed elsewhere, so nothing was saved. Refresh to see it as it is now." / "That task no longer exists." |
| `OthersTasksRefusal` (const) | - | string | Message for non-admins touching others' tasks. |
| `OnCalendarSql` (const) | - | string | SQL predicate: scheduled and not (completed and approved). |
| `ArchivedSql` (const) | - | string | SQL predicate (needs alias `b` and `$now`): completed and approved and the board's archive period (default 14 days) elapsed since the later of CompletedAt/ApprovedAt. |
| `IsFinished` | `transaction`, `taskId` | bool | Completed and approved row exists. |
| `Iso` | `value` (DateTime) | string | Invariant "s" format. |
| `ColumnForNewTask` | `transaction`, `requestedColumnId` (int) | (int BoardId, int ColumnId) | Returns the requested column if it exists and is not Done; otherwise the first To do (then any non-Done) column of that board, or of the default board; throws InvalidOperationException if none. |
| `SelectTaskColumns` (const) | - | string | The shared SELECT with joins to Users, TaskBoards, TaskBoardColumns, Units, Sites (linked and the unit's site) and TestIssues. |
| `ReadTask` | `reader` (SqliteDataReader) | `CalendarTask` | Maps the 30 SELECT columns by ordinal to a task; dates via `ParseDate`. |
| `TaskFieldParameters` | `task` | `(string, object?)[]` | The shared name/description/dates/notes/assignee/scheduled/link parameters of the insert and the update; dates as `IsoFormat` text, never `DateTime` (WP-62). |
| `ViewerFilter` | `viewer` (User) | object | DBNull for admins (no per-user filter), else the user id (-1 when null). |
| `ParseDate` | `text` (string) | DateTime | `ParseExact` with "s" and invariant culture. |

### ClientAccess.cs

`Models/ClientAccess.cs` · 342 lines

Despite the name, holds three unrelated groups. (1) `ClientAccess`: which sites a client account may see (table `ClientSites`, PK UserID+SiteID) and the write guards `EnsureCanEdit`/`EnsureAdministrator` that data classes call; "nobody signed in" (start-up, tests) is allowed to write. (2) `UnitReport`, `UnitReportTypes`: the model and fixed type list for report files attached to units. (3) `UnitReportManager`: reads/writes table `UnitReports` and copies the report file under `Assets/Reports/<unitId>/`. Callers: Admin page, Client Report Viewer, `EquipmentManager` (site/unit delete), `DatabaseSchema` (table creation).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ClientAccess` (static class) | - | - | Client site visibility and write guards. |
| `ClientAccess.CreateTables` | - | void | `CREATE TABLE IF NOT EXISTS ClientSites (UserID, SiteID, PRIMARY KEY(UserID, SiteID))`. |
| `ClientAccess.GetSiteIds` | `userId` (int?) | `HashSet<int>` | Site ids assigned to an account; empty for null id. |
| `ClientAccess.CountSitesByUser` | - | `Dictionary<int,int>` | Number of assigned sites per account (`GROUP BY UserID`) for the Admin page. |
| `ClientAccess.SetSites` | `userId` (int?), `siteIds` (IEnumerable<int>) | void | Throws ArgumentException for a null id; `EnsureAdministrator`; in one transaction deletes the account's rows and inserts each distinct site id (through the internal overload, which audits). No existence check on sites. |
| `ClientAccess.SetSites` (internal) | `transaction`, `userId` (int), `siteIds` | void | The same replace in the caller's transaction, no access check (`UserManager.SaveAccount` and the public overload). A change writes one `User` audit row, field `ClientSites`, with the sorted site names before and after (`SiteNames`; none when unchanged). |
| `ClientAccess.VisibleSiteIds` | `user` (User?) | `IReadOnlySet<int>?` | Null = every site (administrators and physicists, via `CanUsePhysicistApplications`); empty set for null user; otherwise the client's assigned ids. A `SqliteException` is logged and yields an empty set. |
| `ClientAccess.CanEdit` | `user` (User?) | bool | True when the user may use physicist applications (admin or physicist). |
| `ClientAccess.EnsureCanEdit()` | - | void | Calls the overload with `GlobalConfig.currentUser`. |
| `ClientAccess.EnsureCanEdit(User?)` | `user` | void | Throws UnauthorizedAccessException("Client accounts can view...") when a non-null user cannot edit; null user is allowed. |
| `ClientAccess.EnsureAdministrator` | `message` (string) | void | Throws UnauthorizedAccessException(message) when the signed-in user exists and is not an administrator; nobody signed in passes. |
| `ClientAccess.ForgetSite` | `transaction`, `siteId` (int?) | void | Removes `ClientSites` rows for a deleted site (internal). |
| `ClientAccess.ForgetUser` | `transaction`, `userId` (int?) | void | Removes `ClientSites` rows for a deleted account (internal). |
| `ClientAccess.Execute` | `transaction`, `sql` (string), `id` (int?) | void | Runs the delete with `$id`; ignores a null id and swallows a "no such table" `SqliteException`. |
| `UnitReport` (class) | - | - | A report file record: `Id`, `UnitID`, `Title`, `ReportType` (default first of `UnitReportTypes.All`), `ReportDate`, `FilePath` (portable path under Assets), `Notes`, `AddedBy`, `AddedDate`. |
| `UnitReport.ResolvedFile` | - | string? | `GlobalConfig.ResolveAssetFileIn(FilePath, assetPath_Reports)`: full path, or null when the file is missing or outside Assets/Reports (a stored path is untrusted; WP-67 review). |
| `UnitReport.FileMissing` | - | bool | `ResolvedFile` is null. |
| `UnitReport.ReportDateDisplay` | - | string | Report date in the current culture short format, or an em dash. |
| `UnitReport.FileType` | - | string | Upper-case extension without the dot, or "File". |
| `UnitReportTypes.All` | - | `IReadOnlyList<string>` | Annual survey, Acceptance test, Shielding verification, Corrective action, Service report, Other. |
| `UnitReportManager.CreateTables` | - | void | Creates `UnitReports` (UnitID, Title, ReportType, ReportDate, FilePath, Notes, AddedBy, AddedDate). |
| `UnitReportManager.GetReports` | `unitId` (int?) | `List<UnitReport>` | A unit's reports, newest (report date, else added date) first; empty for null id. |
| `UnitReportManager.AddReport` | `report` (UnitReport), `sourceFile` (string) | int - new id | `EnsureCanEdit`; validates unit, title and source file (ArgumentException); copies the file into `Assets/Reports/<unit>/` with a safe, de-duplicated name ("name (2).pdf"); stores the portable path, UTC added date (round-trip "O") and current user as `AddedBy`; inserts the row with a `UnitReport` audit row (Created, field Title) in one transaction and sets `report.Id` after the commit. On any failure after the copy the copied file is deleted and the exception rethrown. |
| `UnitReportManager.DeleteReport` | `report` (UnitReport) | void | `EnsureCanEdit`; in one transaction deletes the row and writes its Deleted audit row (field Title) through the private `Delete(transaction, id)`, then deletes the file when it lies under the Reports folder. |
| `UnitReportManager.DeleteReportsForUnit` | `transaction`, `unitId` (int), `afterCommit` (List<Action>) | void | Deletes the unit's report rows in the caller's transaction, each with its Deleted audit row, and queues file deletions for after the commit (internal); each file is resolved only in `assetPath_Reports` (`GlobalConfig.ResolveAssetFileIn`: a file elsewhere is never looked for, a legacy absolute path finds its local copy; WP-67 second review). |
| `UnitReportManager.IsInReportsFolder` | `file` (string) | bool | `GlobalConfig.IsUnder(file, assetPath_Reports)` (a folder beside Reports, such as "Reports_old", is outside); logs a warning when false, so the file is left. |
| `UnitReportManager.TryDelete` | `file` (string) | void | Deletes a file, logging any exception. |

### CtProtocols.cs

`Models/CtProtocols.cs` · 118 lines

ACR CT Accreditation reference data: the four clinical protocols with their CTDIvol reference value and pass/fail limit (ACR CT dosimetry requirements revised 12/12/2019), the list of parameters recorded per protocol, and the status evaluation. Values are not persisted here: they are stored in a reference model's key/value fields under `ctp.<protocol>.<parameter>`. Used by `CtProtocolsViewModel` and `ResourceViewModels`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `AcrCtProtocol` (record) | `Key`, `Name`, `Patient`, `Phantom`, `ReferenceCtdi`, `PassFailCtdi`, optional `ReferenceCtdi32`, `PassFailCtdi32` | - | One ACR protocol and its limits (mGy); the 32 cm values exist only for pediatric abdomen. |
| `AcrCtProtocol.HasPhantomChoice` | - | bool | True when 32 cm limits are defined. |
| `AcrCtProtocol.LimitsFor` | `phantom` (string?) | (double Reference, double PassFail, string Phantom) | The 32 cm limits when the protocol has a phantom choice and `phantom` equals "32 cm"; otherwise the 16 cm/default limits and phantom label. |
| `CtdiStatus` (enum) | - | - | NotEntered, BelowReference, AboveReference, ExceedsPassFail. |
| `CtProtocols` (static class) | - | - | Constants `KeyPrefix` "ctp.", `Phantom16`, `Phantom32`; `All` (Adult Head 75/80, Adult Abdomen 25/30, Pediatric Head 35/40, Pediatric Abdomen 15/20 or 7.5/10 at 32 cm); `Parameters` (17 `ReferenceField`s in Acquisition, Reconstruction and Dose groups). |
| `CtProtocols.ParametersFor` | `protocol` (AcrCtProtocol) | `IEnumerable<ReferenceField>` | All parameters, omitting "phantom" unless the protocol has a phantom choice. |
| `CtProtocols.Key(AcrCtProtocol, ReferenceField)` | `protocol`, `parameter` | string | Storage key "ctp.<protocol>.<parameter>". |
| `CtProtocols.Key(string, string)` | `protocol`, `parameter` keys | string | Same, from raw keys. |
| `CtProtocols.IsProtocolKey` | `key` (string) | bool | Key starts with "ctp." (case-insensitive). |
| `CtProtocols.RecordedCount` | `model` (ReferenceModel) | int | Number of protocols with at least one non-blank recorded parameter. |
| `CtProtocols.Evaluate` | `protocol`, `ctdivol` (string?) - displayed CTDIvol text, `phantom` (string?) | `CtdiStatus` | NotEntered when the text does not parse (`ReferenceModelSchema.TryParseNumber`); ExceedsPassFail above the pass/fail limit; AboveReference above the reference; else BelowReference. |
| `CtProtocols.Describe` | `status` | string | Display sentence for a status. |
| `CtProtocols.FormatMgy` | `value` (double) | string | "0.# mGy" in the current culture. |

### DashboardCharts.cs

`Models/DashboardCharts.cs` · 504 lines

Builds the data for the Dashboard's carousel of 27 charts. Each chart has a pure builder taking plain sequences (unit-testable) returning a `DashboardChart` (title, kind Pie/Columns/Rows/Line, `ChartValue` list, empty text, note); `Load` reads units, schedule, completed sessions, follow-ups, QC records, instruments, shielding and dose reports from the database and assembles them in display order. Missing tables (area never opened) yield empty charts via `Read`. Called by `DashboardViewModel` through `Loading.Run`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DashboardChartKind` (enum) | - | - | Pie, Columns, Rows, Line. |
| `ChartValue` (record) | `Name` (string), `Count` (int) | - | One slice/column/row/point. |
| `DashboardChart` (record) | `Title`, `Kind`, `Values`, `EmptyText`, `Note` | - | One chart as data. |
| `DashboardChart.HasData` | - | bool | Any value has a count above zero. |
| `DashboardCharts` (static class) | - | - | Title constants (27), limits `MaxSlices` 8, `MaxRows` 10, `Months` 12, `Weeks` 12, `QcDays` 30. |
| `DashboardCharts.Load` | `units`, `sites`, `today` (DateTime) | `IReadOnlyList<DashboardChart>` | Reads the schedule (`TestSchedule.GetSchedule`), completed sessions since the first month, all follow-ups, QC records, test instruments and dose reports, then returns every chart in dashboard order. |
| `Modality` | `units` | `DashboardChart` | Pie of units by normalized modality ("Unspecified" for blank). |
| `UnitsBySite` | `siteNames` (IEnumerable<string?>) | `DashboardChart` | Rows chart of the 10 sites with most units ("No site" for blank). |
| `Makes`, `PrimaryPhysicists` | names | `DashboardChart` | Pies of units by make / owner. |
| `WorkStates` | `states` (IEnumerable<WorkState>) | `DashboardChart` | Pie, one slice per work state present in `UnitWork.Order`. |
| `DueStateOrder` (field) | - | list | Due-state display names, most urgent first. |
| `DueStates` | `states` (IEnumerable<DueState>) | `DashboardChart` | Pie per due state present, in `DueStateOrder`. |
| `Overdue`, `OverdueModalities` | `schedule` (IEnumerable<DueItem>) | `DashboardChart` | Pies of overdue (and never-tested) units by site / modality. |
| `DueMonths` | `dueDates` (IEnumerable<DateTime?>), `today` | `DashboardChart` | Columns for 12 months from the current month counting due dates on or after today. |
| `SinceLastTestGroups` (field) | - | list | Group names Under 6 months ... Never tested. |
| `SinceLastTested` | `lastTested`, `today` | `DashboardChart` | Columns counting scheduled units per last-test age group. |
| `SinceLastTestGroup` | `lastTested` (DateTime?), `today` | int | Group index: null = last ("Never tested"); whole months via `MonthsBetween` mapped to 0-4. |
| `CompletedPerMonth` | `countByMonth`, `today` | `DashboardChart` | Columns of complete sessions per month for 12 months. |
| `OverallResults` | `results` | `DashboardChart` | Pie ordered Pass, Fail, Incomplete, then others. |
| `Physicists`, `SessionModalities` | names | `DashboardChart` | Rows by physicist (max 10) / pie by modality of completed sessions. |
| `FailedPerMonth`, `FollowUpsOpened`, `DoseReportMonths` | `countByMonth`, `today` | `DashboardChart` | 12-month Line / Line / Columns charts. |
| `MostFailed` | `failuresByTest` | `DashboardChart` | Rows of the most-failed tests. |
| `FollowUps` | `openSeverities` | `DashboardChart` | Pie ordered Critical, Major, Minor, others. |
| `FollowUpAges` | `openedDates`, `today` | `DashboardChart` | Columns of open follow-ups by age (<30, 30-89, 90-179, 180+ days). |
| `QcResults` | `statuses` | `DashboardChart` | Pie ordered Pass, Fail, Recorded, others. |
| `QcWeeks` | `performed` (IEnumerable<DateTime>), `today` | `DashboardChart` | Columns of QC records per Monday-to-Sunday week, 12 weeks, labelled by Monday. |
| `CalibrationStates` | `states` | `DashboardChart` | Pie in order Expired, Due soon, Current, Not recorded. |
| `Categories` | `categories` | `DashboardChart` | Pie of test equipment by category. |
| `DesignStatuses` | `countByStatus` | `DashboardChart` | Pie of shielding designs by status. |
| `VerificationResults` | `countByResult` | `DashboardChart` | Pie of completed/signed verifications by result in the fixed order. |
| `ExamTypes` | `examTypes` | `DashboardChart` | Pie of dose reports by exam type in `DoseReport.ExamTypes` order. |
| `MonthKey` | `month` (DateTime) | string | "yyyy-MM" invariant. |
| `FirstMonth` | `today` | DateTime | First day of the oldest of the 12 months ending with today's month. |
| `WeekStart` | `day` | DateTime | The Monday of the day's week. |
| `MonthsBetween` | `from`, `to` | int | Whole months, minus one when the day of month has not yet been reached. |
| `CountByMonth` | `dates` | `Dictionary<string,int>` | Count per "yyyy-MM". |
| `MonthValues` | `first`, `countByMonth` | `List<ChartValue>` | 12 labelled ("MMM yy", current culture) month values, zero when missing. |
| `Group` | `names`, `blank` (string) | `IEnumerable<ChartValue>` | Counts names case-insensitively (current culture), blanks under `blank`. |
| `Merge` | `counts`, `blank` | `IEnumerable<ChartValue>` | Merges pre-counted values with the same name; blanks renamed. |
| `Ordered` | `values`, `order` (params string[]) | `List<ChartValue>` | Named items first in the given order, then the rest by name. |
| `Largest` | `values`, `max` (default 8) | `List<ChartValue>` | Sorted descending; beyond `max` the tail is summed into "Other". |
| `SessionRow`, `DatedRow`, `DoseRow` (records) | - | - | Private row shapes (date plus unit/physicist/result, status, exam type). |
| `Read<T>` | `table` (string), `read` (Func<SqliteConnection,T>), `none` (T) | T | Opens a connection and runs `read` only if the table exists, else returns `none`. |
| `ParseDate` | `text` (string?) | DateTime? | Invariant `TryParse`, date part only. |
| `From` | `from` (DateTime) | string | "yyyy-MM-dd" text bound as a lower date bound. |
| `CompletedSessions` | `from` | `List<SessionRow>` | `TestSessions` with Status Complete and TestDate >= from. |
| `FailedResultsSql` (const) | - | string | Shared FROM/WHERE for failed `TestResults` joined to complete sessions; appends `TestManager.NotLeftOutByRules`, so a row kept for a test the session's rules leave out is not counted (D139). |
| `FailedResultMonths` | `from` | `Dictionary<string,int>` | Failed results grouped by `substr(TestDate,1,7)`. |
| `FailedTests` | `from` | `List<ChartValue>` | Failed results per `TestName` ("Unnamed test" for blank). |
| `QcFrom` | `today` | DateTime | Earlier of the 12-week start and the 30-day start. |
| `QcRecords` | `from` | `List<DatedRow>` | `QcRecords` rows with PerformedDate >= from. |
| `DoseReports` | `from` | `List<DoseRow>` | `DoseReports` rows with ExamDate >= from. |
| `Statuses` | `table`, `sql`, `parameters` | `List<ChartValue>` | Runs a "name, count" query when the table exists. |

### EquipmentManager.cs

`Models/EquipmentManager.cs` · 326 lines

Static data manager for sites (`Sites` table) and units (`Units` table). Every write calls `ClientAccess.EnsureCanEdit()`, runs in a transaction and writes `AuditTrail` rows (entity "Site"/"Unit"). Also hosts the default admin account constants used by `DatabaseSchema`/`SyncStore`, and `createTables`, a one-line pass-through to `DatabaseSchema.EnsureCreated`. `Units.SiteID` is a TEXT column, hence the casts. Delete operations cascade to dependent tables and refuse to remove signed records.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DefaultAdminUsername`, `DefaultAdminPassword` | - | string consts | Credentials of the account created in a fresh database ("Admin"/"Admin"; forces a password change at first sign-in). |
| `SiteColumns`, `UnitColumns` | - | string consts | Column lists shared by the SELECTs. |
| `GetSites` / `GetSite` | - / `siteId` (int) | `List<Sites>` / `Sites?` | All sites / one site. |
| `ReadSite` | `r` (SqliteDataReader) | `Sites` | Maps the 12 site columns. |
| `SiteParameters` | `s` (Sites) | tuple array | The named parameters for insert/update of a site. |
| `AddSite` | `site` (Sites?) | bool | `EnsureCanEdit`; `INSERT ... WHERE NOT EXISTS (same SiteName)`; on success sets `SiteID` and audits "Created". False when the name existed or site is null. |
| `EditSite` | `site` (Sites?) | bool | `EnsureCanEdit`; reads the old row for the audit; in the same transaction returns false, changing nothing, when the name CHANGES to one another site uses (exact match, as `AddSite`; sites that already share a name stay editable); otherwise updates all site fields, audits every changed field (the photo path as `Photopath`) and returns true. Does nothing if the row id does not exist. |
| `DeleteSite` | `siteId` (int?) | void | Refused (InvalidOperationException) while units (counted with a CAST on the text column) or dose reports reference the site. Otherwise audits and deletes its contacts, deletes the site, removes client assignments and dangling task links, audits "Deleted". |
| `GetUnits` / `GetUnit` | - / `unitId` | `List<Units>` / `Units?` | All units / one unit. |
| `ReadUnit` | `r` | `Units` | Maps the 18 unit columns (dates via `r.Date`). |
| `UnitParameters` | `u` (Units) | tuple array | Named parameters for unit insert/update (manufacture date as "yyyy-MM-dd"). |
| `AddUnit` | `unit` (Units?) | bool | `EnsureCanEdit`; inserts unless a unit with the same SerialNumber exists; sets `unit.id`; audits "Created" with make/model, unit label and site name. |
| `EditUnit` | `unit` (Units?) | bool | `EnsureCanEdit`; in the same transaction returns false, changing nothing, when the serial number CHANGES to one another unit uses (exact match, as `AddUnit`; units that already share a serial stay editable); otherwise updates all editable fields (not LastTested/CurrentStatus), audits every updated field (site and reference model by name; `AuditCoverageTests` guards the list) and returns true. |
| `DeleteUnit` | `unitId` (int?) | void | Refused when the unit has signed test sessions or signed shielding verifications. Otherwise in one transaction removes reports, service calls, reference components, shielding designs, image series, verifications, sessions (each through `TestManager.DeleteSession(transaction, id)`, with their results, instruments, follow-ups and deliveries), QC records and checks (`QualityControl.DeleteForUnit`), dose-report links (audited on each report), detaches simulated units, deletes the unit, clears dangling task links and audits "Deleted"; every removed report, service call, design, verification, session, follow-up, QC check and QC record gets its own Deleted row (WP-03d). After the commit runs queued file clean-up actions. Also refused when a test session of the unit has newer formula rules (`TestManager.CountNewerRules`; message names the unit). |
| `SiteEntity`, `UnitEntity` | - | string consts | Audit entity names. |
| `Text` | `id` (int?) | string | Invariant id text (0 for null). |
| `UnitName` | `unit` | string | "Make Model" with blanks skipped. |
| `SiteName` | `transaction`, `siteId` (int?) | string? | Site name for audit text. |
| `ReferenceModelName` | `transaction`, `modelId` (int?) | string? | "Make Model" of a reference model for audit text. |
| `createTables` | - | void | Calls `DatabaseSchema.EnsureCreated()`. |

### Floorplan.cs

`Models/Floorplan.cs` · 650 lines

The 2D floorplan model for a shielding design, stored as JSON in `ShieldingDesigns.FloorplanData`, in metres (x right, y down). Declares `FloorplanModel` (walls, zones, annotation items, radiation sources, grid/offset/underlay settings, JSON round-trip and the geometry used by shielding calculations), `FloorplanChangeTracker`, `WallKinds`, the observable element classes `FloorplanWall`, `FloorplanZone`, `FloorplanSource`, source-share records, `FloorplanSourceKinds` and `Geometry2D`. Used by the shielding editor view model, the floorplan canvas/renderer, `ShieldingReportService` and `DemoDataService`. Distances from source to occupied point are the perpendicular distance to the wall segment plus `OccupiedPointOffset` (0.3 m, NCRP 147).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FloorplanModel` (class) | - | - | Observable floorplan document. |
| `FloorplanModel` state | - | - | `Walls`, `Zones`, `Items`, `Sources` (ObservableCollections); `GridSize` 0.25, `GridOpacity` 1, `OccupiedPointOffset` 0.3, `UnderlayPath`, `UnderlayWidth` 20, `UnderlayOpacity` 0.45 (`[ObservableProperty]`); `IsEmpty` (JsonIgnore). |
| `FloorplanModel.LegacySource` | set: `FloorplanSource?` | null | JSON name "Source": read-only legacy setter that inserts the old single source at index 0 of `Sources` if its id is not present; getter is always null so it is never written. |
| `FloorplanModel.ToJson` | - | string | Compact JSON of the model. |
| `FloorplanModel.FromJson` | `json` (string?) | `FloorplanModel` | Deserializes; blank or invalid JSON (logged) gives an empty model. |
| `FloorplanModel.IncludedSources` | `wall` | `IReadOnlyList<FloorplanSource>` | Sources named in `wall.SourceIds` that still exist; all sources when the list is empty or matches none. |
| `FloorplanModel.DistanceFor(wall, source)` | `wall`, `source` | double | Distance (m) from the source to the wall segment plus the occupied-point offset. |
| `FloorplanModel.NearestSource` | `wall` | `FloorplanSource?` | Included source with the smallest distance; null with no sources. |
| `FloorplanModel.DistanceFor(wall)` | `wall` | double? | Distance from the nearest included source, or null. |
| `FloorplanModel.ContributionsFor` | `wall`, `designPatientsPerWeek` (double?), `designWorkloadPerPatient` (double?) | `List<SourceContribution>` | Per-source barrier inputs. With one source: it carries the design's patients/workload (empty if design patients <= 0). Otherwise each included source uses its own patients/week or an equal share of the design's among all sources lacking one; own workload if > 0 else the design's; zero shares omitted. |
| `FloorplanModel.CombinedSourcesFor` | `wall` (FloorplanWall?), design patients, design workload | `List<SourceContribution>?` | Null when no wall, fewer than two sources, or no contributions; else the contributions. |
| `FloorplanModel.Rescale` | `factor` (double) | void | Throws ArgumentOutOfRangeException unless factor is positive and finite. Multiplies underlay width and wall end points, zone origin/size, source and item positions by the factor, rounded to 4 decimals (0.1 mm). Item sizes, grid and offset are unchanged. |
| `FloorplanModel.LinkedSourceFor` | `item` | `FloorplanSource?` | Source whose `LinkedItemId` is the item's id. |
| `FloorplanModel.LinkSource` | `item` (FloorplanItem) | `FloorplanSource?` | Existing linked source, else (for symbols that can be a source) adds a source at the item's centre with the item's label/symbol name; null for other symbols. |
| `FloorplanModel.SyncLinkedSources` | - | bool | Moves each linked source to its item's position; removes a source whose item is gone; true when anything changed. |
| `FloorplanModel.CtSharesFor` | `wall` (FloorplanWall?) | `List<SourceShare>?` | CT designs: each included source with its distance and an equal fraction 1/(all sources); null without a wall or source. |
| `FloorplanModel.NmSourcesFor` | `wall` | `List<NmSourceInput>?` | NM source locations included for the wall with their distances; null without wall or sources. |
| `FloorplanModel.NmSourcesAt` | `distance` (double) | `List<NmSourceInput>` | Every source location at one given distance (manual floor/ceiling barriers). |
| `FloorplanModel.RemoveSource` | `source` | void | Removes the source and removes its id from every wall's `SourceIds` (set to null when emptied). |
| `FloorplanModel.SourceLabel` | `source` | string | Its label or "Source n" (position in `Sources`). |
| `FloorplanModel.AdjacentZoneFor` | `wall` | `FloorplanZone?` | The zone chosen by `AdjacentZoneId`, or the last zone containing a probe point just beyond the wall (along nearest-source-to-wall direction, or the wall normal when the source is on the wall) at max(offset, 0.05) m. |
| `FloorplanChangeTracker` (class, IDisposable) | `model` | - | Subscribes to collection and property changes of the model and of every element, raising `Changed`. |
| `FloorplanChangeTracker.Dispose` | - | void | Unsubscribes from the model's collections and current elements. |
| `FloorplanChangeTracker.OnCollectionChanged` | sender, `e` | void | Moves element subscriptions for Old/New items (on a Reset, re-subscribes to what the collections hold now), then raises `Changed`. |
| `FloorplanChangeTracker.OnItemChanged`, `OnModelPropertyChanged` | sender, e | void | Raise `Changed`. |
| `WallKinds` | - | - | Constants Wall, Door, Window and `All`. |
| `WallKinds.Normalize` | `kind` (string?) | string | Case-insensitive match to a known kind, else "Wall". |
| `WallKinds.DefaultName` | `kind`, `existing` (walls) | string | "Barrier n" (for walls) or "<Kind> n", numbered after existing barriers of that kind; n moves up past a name an existing barrier already has (`TextTools.NextNumbered`). |
| `FloorplanWall` state | - | - | `[ObservableProperty]`: Id (GUID), X1/Y1/X2/Y2, Name, Kind, BarrierType ("Secondary"), Material ("Lead"), Thickness, UseFactor 1, Preshielding "None", PreshieldingCustom, SecondaryKerma, AdjacentZoneId, SourceIds, Notes, Color, LabelOffsetX/Y, LabelRotation. |
| `FloorplanWall.OnKindChanged` | `value` | void | Re-assigns `Kind` when the value is not a normalized kind. |
| `FloorplanWall` computed | - | - | `IsOpening`, `HasCustomLabelPosition`, `Midpoint`, `AlongWallAngle` (readable text angle, -90 < a <= 90), `Start`, `End`, `Length` (all JsonIgnore). |
| `FloorplanWall.ResetLabel` | - | void | Clears label offsets and rotation. |
| `FloorplanZone` state | - | - | `[ObservableProperty]`: Id, X, Y, Width, Height, Name, Description, Color, Occupancy 1, Controlled; computed `DesignGoal` (0.1 controlled, 0.02 uncontrolled mGy/wk), `AreaType`, `Bounds`. |
| `FloorplanZone.AreaType` setter | `value` (string) | void | Sets `Controlled` when the text is "Controlled". |
| `FloorplanZone.Contains` | `p` (Point) | bool | The polygon (even-odd test) contains the point; a rectangle's bounds when there is no `Outline`. |
| `FloorplanZone.Outline` | - | `double[]?` | Corners of a shaped area as fractions of the bounding box (x0, y0, x1, y1, ...); null = the rectangle. `IsPolygon`, `CornerCount`, `FloorArea`, `ShapeDisplay` follow it (D291). |
| `FloorplanZone.SetCorners` / `Corners` / `MakeRectangle` | corners in metres | void / `Point[]` / void | Sets the box and the outline from absolute corners (rounded to 0.1 mm; `IsReshaping` is true while the box moves ahead of the outline); reads them back; drops the outline. |
| `FloorplanZoneFill.Trace` (`Models/FloorplanZoneFill.cs`) | model, seed point | `List<Point>?` | The Fill tool: the outline of the space closed in by barriers around the point, or null when it leaks off the plan, the point is on a wall or there are no walls. |
| `SourceContribution`, `NmSourceInput`, `SourceShare` (records) | - | - | Barrier-calculation inputs: label, distance, patients/week, workload (`SourceContribution`); nuclide/activity/delay/hours/vial/body transmission/void/distance (`NmSourceInput`); label, distance, workload fraction (`SourceShare`). |
| `FloorplanSourceKinds` | - | - | XrayTube, CtIsocentre, NmSourceLocation; `DisplayName(kind)` gives the display text ("X-ray tube" by default). |
| `FloorplanSource` state | - | - | `[ObservableProperty]`: Id, Kind, X, Y, Label, LinkedItemId, Nuclide, ActivityMBq, DelayHours, HoursAtLocation, IsVial, BodyTransmission, VoidsBeforeArriving, PatientsPerWeek, WorkloadPerPatient. |
| `Geometry2D.Distance` | `a`, `b` (Point) | double | Euclidean distance. |
| `Geometry2D.ClosestPointOnSegment` | `p`, `a`, `b` | Point | Projection of p onto the segment, clamped to its ends (a when degenerate). |
| `Geometry2D.DistanceToSegment` | `p`, `a`, `b` | double | Distance from p to the segment. |

### FloorplanItems.cs

`Models/FloorplanItems.cs` · 242 lines

Annotation items on a floorplan and the catalogue of insertable symbols. `FloorplanItem` is an observable placed symbol, text box or image (position is its centre in metres, size unrotated, rotation clockwise in degrees, optional mirror); it takes no part in the shielding maths except that some symbols can be linked to a `FloorplanSource`. `FloorplanSymbols` lists 32 symbol kinds with default sizes, menu groups, icon names and (for CT gantry, PET/CT, SPECT, X-ray tube etc.) the source kind they offer. Serialized inside the floorplan JSON.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FloorplanItem` (class) | - | - | Observable placed item. |
| `FloorplanItem` state | - | - | `[ObservableProperty]`: Id (GUID), Kind (default Desk; notifies IsText/IsImage/IsSymbol/DisplayName/CanMirror), X, Y, Width 1, Height 1, Rotation, Mirrored, Label, Color, Text, FontSize 0.25 m, Bold, Boxed, ImagePath, Opacity 1. |
| `FloorplanItem.AutoFit` | - | bool (JsonIgnore) | When true a text box's height follows its content; off while loading so stored sizes stay. |
| `FloorplanItem.TextPadding` (const) | - | double | 0.3 (fraction of text height). |
| `OnTextChanged`, `OnFontSizeChanged`, `OnBoldChanged`, `OnWidthChanged` | new value | void | Each calls `FitText`. |
| `FloorplanItem.FitText` | - | void | For a text item with AutoFit: lays the text out with an Avalonia `FormattedText` at 100 px/m (wrapped at width minus padding), computes needed height (+ padding and 10% slack), and when it differs by >= 1 mm moves X/Y so the top edge stays fixed in the box's rotated frame and sets Height. |
| `IsText`, `IsImage`, `IsSymbol`, `CanMirror`, `DisplayName`, `Center` | - | - | JsonIgnore computed values (kind tests, catalogue name or raw kind, centre point). |
| `FloorplanItem.ToLocal` | `world` (Point) | Point | World to item-local coordinates (origin at centre, un-rotated, un-mirrored). |
| `FloorplanItem.ToWorld` | `local` (Point) | Point | Inverse of `ToLocal`. |
| `FloorplanItem.Contains` | `world` (Point), `tolerance` (double, default 0) | bool | Whether the point lies within the rotated rectangle (expanded by tolerance). |
| `FloorplanItem.Corners` | - | `Point[]` | The four world-space corners. |
| `FloorplanItem.Bounds` | - | Rect (JsonIgnore) | Axis-aligned bounds of the corners. |
| `FloorplanItem.Clone` | - | `FloorplanItem` | Copy of every visual property with a new Id. |
| `FloorplanSymbols` (static class) | - | - | String constants for 32 symbol kinds (Door ... Image). |
| `FloorplanSymbols.Symbol` (record) | `Kind`, `Name`, `Group`, `Width`, `Height`, `Icon`, `SourceKind` (string?) | - | Catalogue entry: stored id, menu name/section, default size (m), Lucide icon name, optional source kind for "Use as source location". |
| `FloorplanSymbols.All` | - | `IReadOnlyList<Symbol>` | The catalogue in menu order. |
| `FloorplanSymbols.Get` | `kind` (string?) | `Symbol?` | Catalogue entry by kind (linear search), or null. |

### GlobalSearch.cs

`Models/GlobalSearch.cs` · 112 lines

The Ctrl+K global search over sites, units and test sessions. `BuildIndex` reads everything the signed-in account may see once (sites, units, then all test sessions of visible units) into an in-memory `SearchIndex`; `Find` then filters that index per keystroke. Clients see only matches at their assigned sites (via `ClientAccess.VisibleSiteIds`) and only Complete test sessions. Used by `HomeViewModel` (through `Loading.Run`).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SearchHit` (record) | `Kind`, `Title`, `Subtitle`, `Id` (site/unit/session id by kind), `SiteId` (int?), `UnitId` (int?) | - | One match; constants `Site`, `Unit`, `Test`. |
| `SearchHit.Icon` | - | string | Lucide icon name by kind (Hospital, Monitor, ClipboardList). |
| `SearchIndex` (class) | - | - | Holds `Entries` (hit plus lower-cased searchable fields) and `Count`. |
| `GlobalSearch.DefaultLimit` | - | int | 50. |
| `GlobalSearch.BuildIndex` | - | `SearchIndex` | Loads visible sites and units (via `EquipmentManager`), adds one entry each with display title/subtitle and searchable fields (names, shortcode, serial, make, model, room, local id, modality, department, site name); then reads all `TestSessions` in one query (newest first) and adds an entry for each session of a visible unit (drafts only for editors or when nobody is signed in). `InSite` local function tests a site id against the visible set. |
| `GlobalSearch.Find(SearchIndex, ...)` | `index`, `query` (string?), `limit` (int) | `List<SearchHit>` | Splits the query into lower-case words; returns hits (in index order: sites, units, tests) where every word is contained in one of the entry's fields; empty query returns empty list; `limit` at least 1. |
| `GlobalSearch.Find(string?, int)` | `query`, `limit` | `List<SearchHit>` | Builds an index and searches it (one-off use). |
| `Norm`, `Prefixed` | string | string | Lower-case invariant of text; `prefix + text` or null when blank. |

### NumberText.cs

`Models/NumberText.cs` · 149 lines

The two ways text becomes a number (WP-07, A18-19, A05-04): what the user types, and what is already stored. Principle: nothing that is stored and reads as a value today reads as a different value afterwards, on the computer that wrote it. File formats (DICOM, JSON, the formula lexer, report layouts) use neither and stay invariant; the Simulation library keeps its own invariant copy; test readings keep `TestFormat.TryParse` (typed) and `ReadingKeys.ParseNumber` (stored, invariant).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TypedNumber` (record struct) | `Value` (double?), `Ambiguous` (bool), `Invariant` (string?) | - | A typed number, whether a single "," or "." before three digits could be a thousands separator, and the typed digits with a point ("7,50" is "7.50"). |
| `ParseTyped` | `text`, `culture` | `TypedNumber` | The former `PageClipboard.ParseNumber` core: both marks accepted; both together, the last is the decimal mark; one repeated, thousands groups; one once before three digits (non-zero whole part) is ambiguous and the culture decides. |
| `TryParseStored`, `ParseStored` | `text` | bool / double? | Today's reader exactly (current culture, then invariant, `NumberStyles.Float`); only when that gives no value, `^[+-]?digits,digits$` is a decimal comma, except one to three digits, ",", exactly three digits ("1,000", "0,125"), which stays no value. |
| `NormaliseTyped` | `text`, `culture` | string | The text to store for a typed number: kept as typed when it has no "," and reads with a point, or is not a number, or is an ambiguous form read as thousands in the culture; otherwise `TypedNumber.Invariant`. |
| `ForDisplay` | `stored`, `culture` | string | A plain number stored with a point shown with the culture's decimal mark, by swapping the mark in the text (never through a double); anything else as stored. |
| `SplitTypedList` | `text`, `culture` | string[] | Typed list items: ";" and new lines, and "," unless it is the culture's decimal mark. |
| `IsAmbiguousList` | `stored` | bool | Exactly one "," between digits, nothing else ("7,5"): may be one number or two; kept, shown to check, listed by the scan. |
| `IsAmbiguousStoredList` | `stored` | bool | No ";" and a piece between "/" or ", " of the "7,5" form ("70 / 80 / 7,5", "0,6 / 1,2"): the one rule for the upgrade (leaves it) and the editor (one chip to check, written back byte-identical). |
| `NeedsCheck` | `stored` | bool | Number text with a "," that does not read with a point (formulas, which read invariant, give it no value); the editor marks it. |
| `TryParseToday` | `text`, `out value` | bool | The reader before WP-07 (current culture, then invariant); `Validate` keeps it. |
| `IsAmbiguousFocalSpots` | `stored` | bool | A "/"- or ";"-piece with a "," between digits and no ".": the focal-spot upgrade leaves it. |

### PerformanceAverages.cs

`Models/PerformanceAverages.cs` · 82 lines

Computes the average test performance of every unit of a make and model across sites, from completed test sessions (the Performance Averages tab and the Reference Comparisons tab of the Equipment Manager). Reads `Units` and, through `TestManager.GetResults`, the test results; the statistics themselves come from `TestStatistics`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PerformanceSummary` (record) | `Modality`, `Make`, `Model`, `UnitCount`, `SiteCount`, `UnitsWithResults`, `SessionCount`, `OverallPassRate` (double?), `Metrics` (TestAverage list), `Headline` (TestAverage?), `HeadlineTrend` (YearPoint list) | - | Everything the tab shows for one make and model. |
| `PerformanceSummary.HasMetrics` | - | bool | At least one metric. |
| `PerformanceAverages.Tabulate` | `modality`, `referenceModelId` (int?), `make`, `model`, `idsOf` (Func<string, IReadOnlyList<string>>?) - maps a test id to its previous ids | `PerformanceSummary` | Trims make/model, finds the units (`FindUnits`), reads their results (`TestManager.GetResults`) and summarizes. |
| `PerformanceAverages.Summarize` | `modality`, `make`, `model`, `unitCount`, `siteCount`, `points` (IReadOnlyList<ResultPoint>), `idsOf` | `PerformanceSummary` | Metrics via `TestStatistics.Summarize`; headline = numeric metric with most results; its by-year trend; pass rate via `TestStatistics.PassRate`; distinct units and sessions counted from the points. |
| `PerformanceAverages.UnitRef` (record) | `UnitId`, `SiteId` | - | A unit and its site. |
| `PerformanceAverages.FindUnits` | `modality`, `referenceModelId` (int?), `make`, `model` | `List<UnitRef>` | Empty when there is no reference model and make or model is blank. Selects units linked to the model plus unlinked units whose trimmed make and model match case-insensitively, then keeps those whose modality group name equals `modality`. |
| `PerformanceAverages.CountUnits` | `modality`, `make`, `model`, `referenceModelId` (int?) | int | Count of `FindUnits`. |

### PracticeBrand.cs

`Models/PracticeBrand.cs` · 273 lines

The practice brand used on reports: name, up to three contact lines and a logo. One row (Id = 1) in table `PracticeBrand` (Name, ContactLines newline-joined, LogoPath, UpdatedAt, UpdatedBy; the sync `Uid` column is added by the schema/sync layer), plus the logo file under `Assets/Practice/logo-<timestamp>.png`. Anyone may read it; only an administrator (or nobody signed in) may change it, and every change is audited (entity "PracticeBrand", key "1"). A new logo is a new file; the old file is deleted after the transaction commits.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PracticeBrand` (record) | `Name` (string?), `ContactLines` (IReadOnlyList<string>), `LogoPath` (string?) | - | The saved brand; `Empty` instance. |
| `PracticeBrand.IsEmpty` | - | bool | No name and no logo (nothing to print). |
| `PracticeBrandManager` constants | - | - | `Entity`, `AssetSubfolder` "Practice", `MaxNameLength` 120, `MaxContactLines` 3, `MaxContactLineLength` 100, `MaxLogoFileBytes` 2 MB, `MaxLogoSourcePixels` 8000, `MaxLogoStoredWidth` 1200. |
| `PracticeBrandManager.LogoFolder` | - | string | Folder of the logo files under the assets root. |
| `PracticeBrandManager.CreateTables` | - | void | Creates the single-row `PracticeBrand` table (CHECK Id = 1). |
| `PracticeBrandManager.Get` | - | `PracticeBrand` | The saved brand or `Empty`. |
| `PracticeBrandManager.Read` | `connection` | `PracticeBrand` | Reads row 1 (contact lines split on newline, trimmed, max 3). |
| `PracticeBrandManager.SplitLines` | `joined` (string?) | `IReadOnlyList<string>` | Splits and trims stored lines. |
| `PracticeBrandManager.Save` | `name` (string?), `contactLines` (IEnumerable<string?>) | void | Administrator check; drops blank lines, trims; ArgumentException when over the length/count limits; upserts name and lines (logo unchanged) and audits Name and ContactLines changes. |
| `PracticeBrandManager.SetLogo` | `sourceFile` (string) | void | Administrator check; `PrepareLogo` validates/re-encodes; writes `logo-<yyyyMMddHHmmss>[-n].png`; in a transaction upserts the logo path and audits the file-name change (deleting the new file on failure); after commit deletes the previous file. |
| `PracticeBrandManager.RemoveLogo` | - | void | Administrator check; does nothing without a logo; clears LogoPath, audits, commits, then deletes the file. |
| `PracticeBrandManager.LoadLetterhead` | - | `ReportLetterhead` | Reads the brand and logo bytes for the report services; `ReportLetterhead.None` when empty or on any exception (logged as a warning). Meant for a pool thread. |
| `PracticeBrandManager.LoadLogo` | `brand` | byte[]? | Logo file bytes, only from `LogoFolder` (`GlobalConfig.ResolveAssetFileIn`; WP-67 review); null for no logo, a missing file or one outside the folder, or IO/permission errors (logged). |
| `PracticeBrandManager.PrepareLogo` | `sourceFile` (string) | byte[] - PNG | Internal. Throws InvalidOperationException with a user message for a missing file, over 2 MB, not PNG/JPEG, over 8000 px a side or undecodable; decodes with SkiaSharp, resizes to max 1200 px wide when wider, re-encodes as PNG. |
| `Upsert` | `transaction`, `updateSet` (string), `name`, `contactLines`, `logoPath` | void | `INSERT ... ON CONFLICT(Id) DO UPDATE` of row 1 with the given SET clause plus UpdatedAt (UTC "O"), UpdatedBy (current user name) and the deterministic sync Uid. |
| `JoinLines`, `FileNameOf` | lines / stored path | string? | Newline-join (null when empty) / file name of a stored path. |
| `DeleteLogoFile`, `DeleteQuietly` | stored path / file | void | Resolve and delete a logo file, logging IO/permission failures. Only a file inside `LogoFolder` is deleted: the stored path is resolved only there (`GlobalConfig.ResolveAssetFileIn`), so a file elsewhere is never looked for (WP-67 second review). |

### ReferenceComponents.cs

`Models/ReferenceComponents.cs` · 384 lines

Component catalogues (X-ray detectors, ultrasound transducers, NM collimators) and the components fitted to units. Catalogue rows live in `ReferenceComponents` (Kind, Make, Model, Data = JSON of field values keyed by field key, Notes, dates; `Uid` added by sync schema) and fitted rows in `UnitComponents` (UnitID, ComponentID, own SerialNumber, Label, Notes, SortOrder). Writes require `ClientAccess.EnsureCanEdit` and are audited (entities "ReferenceComponent", "UnitComponent"). Deleting a catalogue entry is refused while any unit has it fitted; `DeleteForUnit` is called from `EquipmentManager.DeleteUnit`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReferenceComponentKind` (enum) | - | - | XrayDetector, Transducer, Collimator. |
| `ReferenceComponent` (class) | - | - | One catalogue entry: `Id`, `Uid` (sync id), `Kind`, `Make`, `Model`, `Notes`, `CreatedDate`, `ModifiedDate`, `Values` (case-insensitive key/value map). |
| `ReferenceComponent.DisplayName`, `KindLabel`, `ModifiedDisplay` | - | string | "Make Model" trimmed; kind label; modified date (local, yyyy-MM-dd) or an em dash. |
| `ReferenceComponent` indexer | `key` (string) | string? | Get: value or null. Set: blank removes the key, otherwise stores the trimmed value. |
| `ReferenceComponent.Fields` | - | `IReadOnlyList<ReferenceField>` | Field definitions from `ReferenceModelSchema.ComponentFieldsFor` for the kind's link target. |
| `ReferenceComponent.Completeness` | - | string | "filled/total" of Core fields, or an em dash when none. |
| `ReferenceComponent.Clone` | - | `ReferenceComponent` | Deep copy (values dictionary copied). |
| `UnitComponent` (record) | `Id`, `UnitId`, `ComponentId`, `SerialNumber`, `Label`, `Notes`, `SortOrder`; init-only `Component`, `Uid` | - | A catalogue entry fitted to a unit. |
| `UnitComponent.Name`, `Key`, `KindLabel` | - | string | Catalogue display name or "(missing catalogue entry)"; test-instance key = trimmed Uid else the row id text; kind label. |
| `ReferenceComponents.CreateTables` | - | void | Creates both tables and their indexes (Kind; UnitID). |
| `ReferenceComponents.Label` | `kind` | string | Singular kind label ("X-ray detector", "Transducer", "Collimator"). |
| `ReferenceComponents.KindForGroup` | `group` (string?) | `ReferenceComponentKind?` | Catalogue for an X-ray, ultrasound or nuclear-medicine modality group; null otherwise. |
| `ReferenceComponents.LinkTargetOf` / `KindOf` | kind / `ReferenceLinkTarget` | `ReferenceLinkTarget` / `ReferenceComponentKind?` | Conversions between the component kind and the link-field target. |
| `ReferenceComponents.GetComponents` | `kind` (ReferenceComponentKind?) | `List<ReferenceComponent>` | All (or one kind of) catalogue entries ordered by make, model (case-insensitive); reads `Uid` only if the column exists; empty list when the table is missing; unknown kind text falls back to XrayDetector. |
| `GetComponent` | `id` (int?) | `ReferenceComponent?` | Loads the whole catalogue and picks one id. |
| `GetComponentByUid` | `uid` (string?) | `ReferenceComponent?` | Same, by trimmed Uid (ordinal). |
| `AddComponent` | `component` | int - new id | Edit check; `Validate`; `EnsureUnique` (make and model, case-insensitive, per kind); inserts with JSON values and UTC dates; audits "Created". |
| `UpdateComponent` | `component` | void | Requires a saved id (ArgumentException) and an existing row (InvalidOperationException); validates, checks uniqueness, updates make/model/values/notes/modified date and audits changed make, model, notes and each changed value key. |
| `CountFitted` | `componentId` (int?) | int | Number of `UnitComponents` rows using the entry. |
| `DeleteComponent` | `id` (int?) | void | No-op when missing; InvalidOperationException while fitted anywhere; otherwise deletes and audits. |
| `GetFitted` | `unitId` | `List<UnitComponent>` | A unit's fitted components ordered by SortOrder, ID, each with its catalogue entry (whole catalogue loaded into a dictionary); empty when the table is missing. |
| `Fit` | `unitId`, `componentId`, `serialNumber`, `label`, `notes` | int - new row id | Edit check; entry must exist; appends at max SortOrder + 1; audits "Created" with unit label, component name and serial. |
| `UpdateFitted` | `id`, `serialNumber`, `label`, `notes` | void | Updates the three text fields (blank stored as NULL); audits changes; InvalidOperationException when the row is gone. |
| `RemoveFitted` | `id` | void | One transaction around the private `RemoveFitted(transaction, id)`: audits "Deleted" with unit label and the catalogue entry's make and model (the row id when the entry is gone) plus serial (written before the delete), then deletes the row (no-op when missing). |
| `DeleteForUnit` | `transaction`, `unitId` | void | Deletes a unit's fitted rows in the caller's transaction, each through the private `RemoveFitted` (one audit row each); ignores a missing table. |
| `ReadFitted` | `r` | `UnitComponent` | Maps the 7 fitted columns. |
| `Validate` | `component` | void | ArgumentException for blank make/model or any field error from `ReferenceModelSchema.Validate`. |
| `EnsureUnique` | `connection`, `component` | void | InvalidOperationException when another entry of the same kind has the same make and model (case-insensitive). |
| `Blank` | `text` | string? | Trimmed text or null when blank. |

### ReferenceData.cs

`Models/ReferenceData.cs` · 443 lines

Types for the Resources page. `ModalityGroup` defines the nine modality tabs (X-Ray, Fluoroscopy, CT, MRI, Ultrasound, Mammography, Nuclear Medicine, Dental, Bone Densitometry) with the unit modalities each covers, plus a "General" tab with no unit models. The reference-field types (`ReferenceFieldKind`, `ReferenceFieldTier`, `ReferenceLinkTarget`, `ReferenceField`) describe what is recorded per make/model. `ReferenceModelSchema` (partial static class; the field lists are in ReferenceModelFields.cs) chooses the field list for a group/unit type and validates, splits and parses values. `ReferenceModel` is a make/model baseline record (values stored as JSON in `ReferenceUnitModels.Data`); `ResourceItem` is a document or link kept for a tab (table `Resources`); `ResourceSubTypes` lists the kinds.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ModalityGroup` (record) | `Name`, `Modalities` (IReadOnlyList<string>) | - | A Resources tab and the unit modalities filed under it; name constants XRay, Fluoroscopy, CT, MRI, Ultrasound, Mammography, NuclearMedicine, General. |
| `ModalityGroup.All` | - | list | The nine modality groups. |
| `ModalityGroup.Names` | - | `IEnumerable<string>` | Group names. |
| `ModalityGroup.ForModality` | `modality` (string?) | `ModalityGroup?` | Normalizes the modality (any spelling) with `Modalities.Normalize` and returns the group listing it; null if none. |
| `ModalityGroup.Find` | `name` | `ModalityGroup?` | Modality group by name (case-insensitive). |
| `ModalityGroup.GeneralGroup`, `ResourceTabs` | - | - | The General tab (no modalities) and every Resources tab (modalities then General). |
| `ModalityGroup.FindResourceTab` | `name` | `ModalityGroup?` | Tab by name, including General. |
| `ModalityGroup.IsGeneral` | - | bool | This is the General tab. |
| `ReferenceFieldKind` (enum) | - | - | Text, Number, Choice, YesNo, List (items joined by "; "), Link (another record by sync Uid). |
| `ReferenceFieldTier` (enum) | - | - | Core, Recommended, Optional. |
| `ReferenceLinkTarget` (enum) | - | - | None, XrayDetector, Transducer, Collimator, Hybrid (the CT/MR model of a hybrid system). |
| `ReferenceField` (record) | `Key`, `Label`, `Section`, `Kind` (default Text), `Unit`, `Choices`, `Hint`; init-only `Tier` (Recommended), `Why`, `AppliesTo`, `NumericItems`, `LinkTarget`, `LinkMany` | - | One field recorded for every model of a modality. |
| `ReferenceField.DisplayLabel`, `Options`, `IsCore` | - | - | "Label (unit)"; Yes/No or the choices; Tier is Core. |
| `ReferenceField.AppliesToUnitType` | `unitType` (string?) | bool | True when `AppliesTo` is null, the unit type is blank, or the normalized unit type is listed. |
| `ReferenceModelSchema.YesNo`, `ListSeparator` | - | - | {"Yes","No"} and "; ". |
| `ReferenceModelSchema.FieldsFor` | `group`, `unitType` | `IReadOnlyList<ReferenceField>` | The group's list (monitor/PET list for those unit types) filtered by applies-to; empty for an unknown group. |
| `ReferenceModelSchema.AllFieldsFor` | `group` | `IReadOnlyList<ReferenceField>` | Every field of every list in the group, first occurrence of each key. |
| `ReferenceModelSchema.SectionsFor` | `group`, `unitType` | `IEnumerable<string>` | Section names in first-appearance order. |
| `ReferenceModelSchema.Validate` | `field`, `value` | string? | Blank is valid. Returns an error text for a non-number Number, a Choice/YesNo outside its options, a List with a non-numeric item (numeric lists) or an item outside the choices; else null. Numbers and list items are read with `NumberText.TryParseToday` (the reader before WP-07); a number list that may hold a decimal comma (`NumberText.IsAmbiguousStoredList`) is valid, as it is kept unchanged and shown to check. |
| `ReferenceModelSchema.SplitList` | `value`, `numeric` (bool) | `IReadOnlyList<string>` | Splits on ";" and newlines (and "," when numeric), trimmed, empties dropped. The stored-list reader: unchanged by WP-07, so a stored "7,5" still reads as 7 and 5 (`NumberText.IsAmbiguousList` marks it). Typed lists use `NumberText.SplitTypedList`. |
| `ReferenceModelSchema.JoinList` | `items` | string? | Trims, drops blanks and duplicates (ordinal), joins with "; "; null when empty. |
| `ReferenceModelSchema.NumbersOf` | `value` | `IReadOnlyList<double>` | The finite numbers of a number-list value; unparsable items skipped. |
| `ReferenceModelSchema.TryParseNumber` | `text`, `value` (out double) | bool | Stored reference text as a number: `NumberText.TryParseStored` (today's current-culture-then-invariant reader, plus a decimal comma that reads as nothing today; WP-07). Used by `NumbersOf` and `CtProtocols.Evaluate`; `Validate` keeps `NumberText.TryParseToday`, so a stored "7,5" is still refused on an English computer. |
| `ReferenceModelSchema.ListFor` | `group`, `unitType` | `IReadOnlyList<ReferenceField>` | The unfiltered list for the group (Mammography monitor, NM PET lists chosen by unit type). |
| `ReferenceModelSchema.ListsOf` | `group` | `IEnumerable<IReadOnlyList<ReferenceField>>` | Both lists for Mammography and Nuclear Medicine, else the one list. |
| `ReferenceModelSchema.Is` | `a`, `b` | bool | Case-insensitive equality. |
| `ReferenceModelSchema.Compose` | `modality` (ReferenceField[]), `dicomIdentity` (bool) | `IReadOnlyList<ReferenceField>` | Common identity fields, then the modality's, then the documents-section common fields; omits the DICOM match fields when `dicomIdentity` is false. |
| `ReferenceModel` (class) | - | - | A make/model baseline: `Id`, `Uid`, `Modality` (group name), `Make`, `Model`, `UnitType`, `Notes`, `CreatedDate`, `ModifiedDate`, `Values` (case-insensitive key/value). |
| `ReferenceModel.DisplayName`, `ModifiedDisplay` | - | string | "Make Model"; modified date local yyyy-MM-dd or an em dash. |
| `ReferenceModel` indexer | `key` | string? | Get value; set trims and removes the key when blank. |
| `ReferenceModel.CoreFields` | - | `IEnumerable<ReferenceField>` | Core fields of this model's list (private). |
| `ReferenceModel.FilledCount`, `Completeness` | - | int / string | Number of Core fields with a value; "filled/total" or an em dash when no Core fields. |
| `ReferenceModel.ToJson` | - | string | Serialized `Values`. |
| `ReferenceModel.Clone` | - | `ReferenceModel` | Deep copy. |
| `ReferenceModel.ValuesFromJson` | `json` (string?) | `Dictionary<string,string?>` | Parses stored JSON, dropping blank values; invalid JSON logs a warning and yields an empty map. |
| `ResourceSubTypes.All`, `General` | - | lists | Resource kinds for modality tabs (Publication, ACR Manual, ...) and for the General tab. |
| `ResourceSubTypes.For` | `tab` | `IReadOnlyList<string>` | Kinds offered for a tab. |
| `ResourceItem` (class) | - | - | A document: `Id`, `Modality` (tab name), `SubType`, `Title`, `FilePath` (portable asset path or full path), `Url`, `Publisher`, `Year`, `Description`, `AddedDate`. |
| `ResourceItem` computed | - | - | `ResolvedFile` (via `GlobalConfig.ResolveAssetPath(FilePath, allowNetworkPath: true)`: a linked file may be on a share), `HasFile`, `IsNetworkLink` (`FilePath` is a network or device path: looked for only on an explicit open, off the UI thread; WP-67 review), `FileMissing` (never for a network link), `HasUrl`, `FileName` (last path segment or em dash), `FileType` (extension, "Link" or em dash), `AddedDisplay`, `SourceLine` (sub-type, publisher, year joined by " · "). |
| `ResourceItem.Clone` | - | `ResourceItem` | Shallow `MemberwiseClone`. |

### ReferenceDataManager.cs

`Models/ReferenceDataManager.cs` · 378 lines

SQLite storage for the Resources page: reference unit models (table `ReferenceUnitModels`: Modality, Make, Model, UnitType, Data JSON, Notes, dates; `Uid` added by the sync schema) and resource documents (table `Resources`). Reads and writes through the `Db` helpers (WP-62); its own `Db(string?)` stays (blank text stored as NULL, the rest trimmed). Every write calls `ClientAccess.EnsureCanEdit`, runs in a transaction and is audited (entities "ReferenceModel", "Resource"). Renaming a model also renames the `Units` that reference it; deleting a model is refused while units use it; deleting a resource removes its copied library file unless another resource shares it.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `CreateTables` | - | void | Creates both tables and indexes on Modality. |
| `GetReferenceModels` | `modality` (string?) | `List<ReferenceModel>` | All models (or one modality group) ordered by make, model; reads `Uid` only if the column exists. |
| `GetReferenceModel` | `id` (int?) | `ReferenceModel?` | Loads all models and picks one id. |
| `GetReferenceModelByUid` | `uid` (string?) | `ReferenceModel?` | Same, by trimmed Uid. |
| `AddReferenceModel` | `model` | int - new id | Edit check, `Validate`, `EnsureUniqueModel`; inserts with UTC "O" dates; audits "Created". |
| `UpdateReferenceModel` | `model` | void | Needs a saved id; validates, checks uniqueness, reads the old row, updates the model, sets `Units.Make/Model` of every unit linked to it, audits changed modality, make, model, unit type, notes and each changed value key, then writes one `Unit` audit row (Changed, field `UnitMakeModelField` "Make/Model", "make / model" before and after) for each linked unit whose make or model changed, in the same transaction (WP-70, A05-03). |
| `CountLinkedUnits` | `id` (int?) | int | Units whose `ReferenceModelID` is the id. |
| `DeleteReferenceModel` | `id` (int?) | void | Refused (InvalidOperationException) while units are linked; deletes and audits. |
| `Validate(ReferenceModel)` | `model` | void | ArgumentException for blank make/model or an unknown modality group. |
| `EnsureUniqueModel` | `connection`, `model` | void | InvalidOperationException when another model in the same modality has the same make and model (case-insensitive). |
| `ModelParameters` | `model` | `(string, object?)[]` | Modality, trimmed make/model, unit type, JSON data, notes: the parameters the insert and the update share. |
| `GetResources` | `modality` (string?) | `List<ResourceItem>` | All resources (or one tab) ordered by sub-type, title. |
| `AddResource` | `item` | int - new id | Edit check, `Validate`, insert with UTC added date, audit "Created". |
| `UpdateResource` | `item` | void | Needs a saved id; validates; updates; audits changed fields (looks the old row up in the full list). |
| `DeleteResource` | `item` | void | Deletes the row and audits; afterwards deletes the file when its stored path is in the resource library, the resolved file is inside `assetPath_Resources` (`IsInLibraryFolder`; otherwise left with a warning) and no other resource resolves to the same full file path (so "Resources\CT\a.pdf" and "Resources/CT/a.pdf" share a file; failure logged). A network link is never probed: not the deleted one, and in the shared-file check only its local fallback counts (`LocalFile`: `GlobalConfig.ResolveAssetPath` without the network, so a link whose share is gone but whose name finds the library file keeps it; WP-67 second review). |
| `LocalFile` (private) | `r` (ResourceItem) | string? | The resource's file found without reaching a network: `ResolveAssetPath(FilePath)` for a network link, else `ResolvedFile`. |
| `IsInLibraryFolder` (private) | `file` (string) | bool | `GlobalConfig.IsUnder(file, assetPath_Resources)`; logs a warning when false. The "Resources/" prefix alone is not enough: a missing file resolves by its bare name in any asset folder. |
| `IsInResourceLibrary` | `storedPath` (string?) | bool | Path starts with "Resources/" (either slash). |
| `CopyIntoLibrary` | `sourceFile`, `modality` | string - stored path | Edit check; copies the file into `Assets/Resources/<modality>/` with " (2)" style de-duplication and returns the portable path. |
| `Validate(ResourceItem)` | `item` | void | ArgumentException for missing title, unknown tab, missing type, or neither file nor URL. |
| `ResourceParameters` | `item` | `(string, object?)[]` | The resource parameters the insert and the update share. |
| `Db` | value (string?) | object | Blank-to-DBNull trimmer (not `Data.Db.Value`, which would store blank text; plan rule 16). |

### ReferenceModelFields.cs

`Models/ReferenceModelFields.cs` · 298 lines

Pure data half of the partial `ReferenceModelSchema`: the reviewed field lists (proposal of 2026-11-17) for each modality group. `CommonFields` (DICOM manufacturer and model-name match strings, Other names, Specification source) are composed with each modality's own array into the lists `XRayList`, `FluoroscopyList`, `CtList`, `MriList`, `UltrasoundList`, `MammographyList`, `MammographyMonitorList` (no DICOM identity), `GammaCameraList`, `PetList`. Each `ReferenceField` carries its section, kind, unit, choices, hint, tier (Core/Recommended/Optional), the "why a physicist needs it" help text, optional `AppliesTo` unit modalities, numeric-list flag and link target. Component catalogue field arrays (X-ray detector, transducer, collimator) are exposed through `ComponentFieldsFor`. Static fields initialize in text order, so the arrays must stay above the composed lists.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `CommonFields` (private static) | - | `ReferenceField[]` | dicomManufacturer, dicomModelNames, aliases (Identity) and specSource (Documents). |
| `XRayFields`, `FluoroscopyFields`, `CtFields`, `MriFields`, `UltrasoundFields`, `MammographyFields`, `MammographyMonitorFields`, `GammaCameraFields`, `PetFields` | - | `ReferenceField[]` | Modality-specific field definitions (generator, tube, detector, geometry, dose, QC, acceptance-spec sections ...). Data only. |
| `XrayDetectorFields`, `TransducerFields`, `CollimatorFields` | - | `ReferenceField[]` | Field definitions of the three component catalogues. |
| `DocumentsSection` (const) | - | string | "Documents": the section placed last by `Compose`. |
| `XRayList` ... `PetList` | - | `IReadOnlyList<ReferenceField>` | Composed lists per group/unit type, built once at type initialization. |
| `ReferenceModelSchema.ComponentFieldsFor` | `kind` (ReferenceLinkTarget) | `IReadOnlyList<ReferenceField>` | Fields of a component catalogue entry; empty for targets without a catalogue (None, Hybrid). |

### ReferenceModelRetiredKeys.cs

`Models/ReferenceModelRetiredKeys.cs` · 156 lines

Back-compatibility half of `ReferenceModelSchema`: keys that earlier field lists used and that formulas may still read as `{unit.<key>}`, and the upgrade applied when an older model is opened in the editor. Pure functions over a `ReferenceModel`; nothing is read from or written to the database here.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `RetiredReferenceKey` (record) | `Key`, `Label`, `Kind` (ReferenceFieldKind), `Derive` (Func<ReferenceModel,string?>) | - | An old key and how to compute its value from the new fields or from the value still stored under the old key. |
| `ReferenceModelUpgrade` (record) | `Values` (new field values), `Replaced` (old keys to drop) | - | Result of `Upgrade`. |
| `ReferenceModelSchema.RetiredKeysFor` | `group`, `unitType` | `IReadOnlyList<RetiredReferenceKey>` | Retired keys for the group/unit type (X-ray DAP meter, focal spots, inherent filtration, detector size, pixel pitch; fluoroscopy AKR limits; CT max kV; ultrasound max frequency; mammography tomosynthesis/contrast modes; NM hybrid CT, TOF, axial FOV), excluding any key the current list already has. |
| `ReferenceModelSchema.Upgrade` | `model` (ReferenceModel) | `ReferenceModelUpgrade` | Converts old values to the new fields (only into fields still empty): DAP meter Yes/No to KAP meter choice, Yes/No KAP meter to choice, inherent to total filtration, focal spot pair to small/large, tomosynthesis/contrast flags to FDA modes, "Battery / capacitor" generator to power source, hybrid CT "No" to CT option "None", crystal to scintillator, and re-joins lists typed with "/" or "," into "; "-separated form. Since WP-07 it leaves alone a number list that may hold a decimal comma (`NumberText.IsAmbiguousStoredList`) and a focal-spot text with a decimal comma (`NumberText.IsAmbiguousFocalSpots`; "0,6 / 1,2" used to become small 0, large 6), so opening and saving never rewrites them. Local function `Set(key, value, oldKey)` writes a value if the field exists and is empty and records the replaced old key. |
| `FocalSpots` (private static) | - | `RetiredReferenceKey` | "focalSpots" text derived as "small / large" from the two focal-spot fields. |
| `Stored` | `key`, `label`, `kind` | `RetiredReferenceKey` | Retired key whose value is just the stored value under that key. |
| `Mode` | `key`, `label`, `mode` | `RetiredReferenceKey` | Yes/No derived from whether the FDA modes list contains the mode (stored value when the list is empty). |
| `KapToYesNo` | `kap` (string?) | string? | "Built-in chamber"/"Calculated" to Yes, "None" to No, else null. |
| `IsYes` | `text` | bool | Trimmed case-insensitive "Yes". |
| `Format` | `value` (double) | string | "0.###" invariant. |

### ReferenceModelSeeder.cs

`Models/ReferenceModelSeeder.cs` · 208 lines

Seeds the built-in reference models at start-up from the embedded `ReferenceModels.built-in-models.json` (version number plus entries with modality, unit type, make, model, notes, aliases, spec source, `since` version, values and `replaces`). A model is added when its `since` version is newer than the version stored in `AppSettings['ReferenceModelSeedVersion']` (so a deleted model stays deleted); built-in models already present (matched by a Uid computed from group, make and model) get catalogue values filled into blank or still-seeded fields only; a make/model already present in the group is left alone. Not audited. Never throws: failures roll back, are logged and retried at the next start.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ResourceName`, `SeedVersionKey`, `SeedDate` | - | consts | Embedded resource name, settings key, fixed UTC created/modified date (2026-11-17) of seeded rows. |
| `Enabled` (internal static) | - | bool | Switch used by tests to turn seeding off/on (default on). |
| `Entry` (record) | `Modality`, `UnitType`, `Make`, `Model`, `Notes`, `Aliases`, `SpecSource`, `Source`; init-only `Since` (1), `Values`, `Replaces` | - | One catalogue model. |
| `Catalogue` (record) | `Version`, `Models` | - | The parsed catalogue. |
| `CatalogueFile`, `EntryFile` (private records) | - | - | JSON shapes with `JsonPropertyName` mappings. |
| `Load` | - | `Catalogue` | Reads and caches the embedded JSON (throws if the resource is missing or empty); trims make/model. |
| `KeyOf` | `modality`, `make`, `model` | string | Lower-case trimmed "modality\|make\|model" natural key. |
| `UidOf` | `entry` | string | Deterministic sync Uid via `SyncStore.Seeded("ReferenceUnitModels", key)`. |
| `ValuesOf` | `entry` | `Dictionary<string,string?>` | The values a seeded model starts with: non-blank spec values plus aliases (joined list) and specSource. |
| `Fill` | `current` (values map), `entry` | `Dictionary<string,string?>?` | Copy of `current` with each catalogue value written into a blank field or one still holding the `Replaces` value; null when nothing changed. |
| `Run` | - | int - models added plus filled | Skips if disabled, tables/Uid column missing or the stored seed version is current. In one transaction inserts new models (fixed dates, Uid) and updates `Data` of existing built-ins via `Fill`, then stores the new version in `AppSettings`; logs the counts; any exception is logged and 0 returned. |

### ServiceCalls.cs

`Models/ServiceCalls.cs` · 146 lines

The unit service log: vendor service calls, open from an opened date until a closed date (an open call makes the unit's work state "Awaiting service"). Table `ServiceCalls` (UnitID, OpenedDate, ClosedDate, Vendor, Description, CreatedDate; index on UnitID). Writes require `ClientAccess.EnsureCanEdit` and are audited (entity "ServiceCall"). Called by the unit service-log UI, the unit work-state logic (`OpenUnitIds`) and `EquipmentManager.DeleteUnit` (`DeleteForUnit`).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ServiceCall` (record) | `Id`, `UnitId`, `OpenedDate`, `ClosedDate` (DateTime?), `Vendor`, `Description` | - | One service call. |
| `ServiceCall.IsOpen`, `OpenedDisplay`, `ClosedDisplay` | - | bool / string | No closed date; "yyyy-MM-dd" of the opened date; closed date or "Open". |
| `ServiceCalls.CreateTables` | - | void | Creates the table and the unit index. |
| `ServiceCalls.Read` | `r` | `ServiceCall` | Maps the six columns (missing opened date becomes `DateTime.MinValue`). |
| `ServiceCalls.Get` | `unitId` | `List<ServiceCall>` | A unit's calls, newest opened first. |
| `ServiceCalls.OpenUnitIds` | - | `HashSet<int>` | Distinct unit ids with a call that has no closed date; a missing table (`DatabaseSchema.IsMissingTable`) yields an empty set; other database errors propagate. |
| `ServiceCalls.Add` | `unitId`, `opened`, `closed` (DateTime?), `vendor`, `description` | int - new id | Edit check, `Check`, insert (dates as day values), audit "Created" with unit label, vendor and opened day. |
| `ServiceCalls.Update` | `id`, `opened`, `closed`, `vendor`, `description` | void | Edit check, `Check`; InvalidOperationException if the call is gone; updates and audits changed opened/closed/vendor/description. A null closed date re-opens the call. |
| `ServiceCalls.Delete` | `id` | void | Edit check; one transaction around the internal overload. |
| `ServiceCalls.Delete` (internal) | `transaction`, `id` | void | No-op if missing; deletes and audits Deleted inside the caller's transaction. |
| `ServiceCalls.DeleteForUnit` | `transaction`, `unitId` | void | Deletes a unit's calls inside the unit deletion, each through the internal `Delete` (one audit row each). |
| `Check` | `opened`, `closed`, `vendor`, `description` | (string Vendor, string? Description) | ArgumentException for a blank vendor or a closed date before the opened date; returns trimmed values (blank description becomes null). |
| `Day` | `date` | string | "yyyy-MM-dd" invariant. |

### ShieldingDesign.cs

`Models/ShieldingDesign.cs` · 255 lines

Plain models for a shielding design (`ShieldingDesign`: one design/revision for a unit's room, with radiographic, CT (NCRP 147 DLP), nuclear-medicine (TG-108) or outside-design fields, the floorplan image path and floorplan JSON, and its `Barriers`) and one barrier (`ShieldingBarrier`: type, adjacent area, material, distance, T, U, P, existing/specified thickness, preshielding, K_sec component, calculated required thickness and lead equivalent). Barrier properties also produce the display strings used by the design summary panel and reports. Persisted by `ShieldingManager`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ShieldingDesign` state | - | - | Plain properties: `DesignID`, `UnitID`, `Name`, `Revision`, `DesignType`, `Status`, `CalculationMethod`, `Designer`, `WorkloadDistribution`, `PatientsPerWeek`, `WorkloadPerPatient`, `BeamKvp`, `TubeOutput`, CT fields (`HeadProceduresPerWeek`, `BodyProceduresPerWeek`, `HeadDlp`, `BodyDlp`, `CtKvp`, `CtContrastRepeatPercent`), `NmHourlyCheck`, outside-design fields (`OutsideDesigner`, `OutsideCompany`, `OutsideReportReference`), `Notes`, `FloorplanImagePath`, `FloorplanData`, `CreatedDate`, `ModifiedDate`, `Barriers`. |
| `ShieldingDesign.EffectiveCalculationMethod` | - | string | `ShieldingOptions.EffectiveCalculationMethod(CalculationMethod)`; no stored method means radiographic. |
| `ShieldingDesign.IsCt`, `IsNm`, `IsOutside` | - | bool | The effective method equals the CT, nuclear-medicine or outside-design method. |
| `ShieldingDesign.Clone` | - | ShieldingDesign | A copy to edit without touching the original: a memberwise copy with each barrier cloned too (the design editor saves onto a copy). |
| `ShieldingDesign.TotalWorkload` | - | double? | Patients per week times workload per patient (mA·min/week); null when either is missing. |
| `ShieldingDesign.RevisionDisplay`, `ModifiedDisplay` | - | string | "Rev n" or an em dash; modified (else created) date, local short format, or an em dash. |
| `ShieldingBarrier` state | - | - | Plain properties: `BarrierID`, `DesignID`, `WallId` (floorplan wall it came from), `Name`, `BarrierType`, `AdjacentArea`, `Material`, `Distance` (m), `OccupancyFactor`, `UseFactor`, `DesignGoal` (mGy/wk), `Thickness` (free text), `Preshielding`, `PreshieldingCustom`, `SecondaryKerma`, `SpecifiedThickness`, `RequiredByDesigner`, `RequiredThickness`, `RequiredLeadEquivalent`, `Notes`. |
| `DistanceText`, `OccupancyText`, `UseText`, `GoalText` | - | string? | "1.8 m", T, U (primary barriers only) and "0.1 mGy/wk" in the current culture; null when not entered. |
| `SpecifiedText` | - | string? | Thickness and material joined by a space; null when both are blank. |
| `RequiredText` | - | string? | Null before calculation; "No shielding required" when the requirement is <= 0; else "Required x mm <Material>" with the lead equivalent for non-lead materials. |
| `Additional` (private) | - | (double Millimetres, bool InLead)? | When a thickness is required, `ThicknessParser.AdditionalNeeded` of the existing thickness text, the requirement and the material. |
| `AdditionalText` | - | string? | "Existing is sufficient" or "Add x mm Pb/<Material>"; null when not determinable. |
| `NeedsMoreShielding`, `IsShieldingEnough` | - | bool | Shielding must be added; no shielding required or existing is enough. |
| `SummaryLine` | - | string | One-line description joining area, d, T, U, P, specified shielding, required and additional text with "  ·  ", or "No parameters entered". |

### ShieldingManager.Audit.cs

`Models/ShieldingManager.Audit.cs` · 137 lines

The audit rows for `UpdateDesign` beyond the core fields: every design input the UPDATE writes and every stored barrier value, recorded under the design (entity "ShieldingDesign"). Barrier rows are replaced on save, so before/after barriers are matched by a label key, never by row ID. Numbers and booleans use the invariant culture (doubles in round-trip format), so the text doesn't depend on the machine's language.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `AuditAdded`, `AuditRemoved`, `AuditChanged` (const) | - | string | "added", "removed", "changed". |
| `DesignInputChanges` | `before`, `after` designs | (Field, Before, After) list | WorkloadDistribution, PatientsPerWeek, WorkloadPerPatient, BeamKvp, TubeOutput, Head/BodyProceduresPerWeek, Head/BodyDlp, CtKvp, CtContrastRepeatPercent, NmHourlyCheck, Outside designer/company/report reference, FloorplanImagePath; plus one `Floorplan` entry (after "changed") when the floorplan text differs, never the plan data. Internal. |
| `BarrierChanges` | `before`, `after` barrier lists | (Field, Before, After) list | Matches barriers by `BarrierKeys`; one `Barrier <key> · <field>` entry per stored column (WallId excepted: it is the key); `Barrier <key>` with the name and "removed", or null and "added". Internal. |
| `BarrierKeys` | barriers | (Key, Barrier) list | WallId when set, else `<name>#<n>` (1-based among barriers with the same name; blank name "(unnamed)"); a key that would repeat gets `#<n>` added. Internal. |
| `BarrierValues` (private) | two barriers | (Field, Before, After) list | The 17 compared barrier fields. |
| `BarrierName`, `Blank`, `AuditText` (private) | barrier / text / number, int, bool | string | Trimmed name or "(unnamed)"; null as ""; invariant text. |

### ShieldingManager.cs

`Models/ShieldingManager.cs` · 433 lines

SQLite storage for shielding designs (`ShieldingDesigns`) and their barriers (`ShieldingBarriers`), including the additive column migrations. Saving a design replaces all its barrier rows. A partial class: the audit diff of a save is in `ShieldingManager.Audit.cs`. Writes require `ClientAccess.EnsureCanEdit` and are audited (entity "ShieldingDesign"). Deleting a design (or all designs of a deleted unit) is refused while it has a signed verification, and removes verifications, floorplan image, underlay and inserted images after the commit. Uses raw `SqliteCommand`s and its own helper functions.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `CreateTables` | - | void | Creates the two tables and indexes, adds 15 design columns and 8 barrier columns that arrived after the first release via `Db.EnsureColumns`, then creates the verification tables (`ShieldingVerificationManager.CreateTables`). |
| `GetDesignsForUnit` | `unitId` (int?) | `List<ShieldingDesign>` | A unit's designs (no barriers), most recently modified first, via `SELECT *`. |
| `GetDesignCountsByUnit` | - | `Dictionary<int,int>` | Design count per unit. |
| `GetDesign` | `designId` (int?) | `ShieldingDesign?` | One design with its barriers ordered by id. |
| `AddDesign` | `design` | int - new id | Edit check; inserts design and barriers (`InsertDesign`) in one transaction; audits "Created" with design label and unit. |
| `InsertDesign` | `transaction`, `design` | void | Sets created (if null) and modified UTC dates, inserts the design row and its barriers inside the caller's transaction and sets the new IDs; no audit row (private; `AddDesign`, `NewRevision`). |
| `UpdateDesign` | `design` | void | No-op for a null id; edit check; refuses a design whose stored status is Approved inside the transaction (`InvalidOperationException` `ApprovedLockMessage`, D127); reads the old design, updates the row (including CreatedDate), deletes and re-inserts all barriers, audits changes to name, revision, unit, type, status, method, designer, notes and the barrier count, plus every other design input (`DesignInputChanges`) and every barrier value (`BarrierChanges`), in the same transaction. |
| `DesignEntity` (const) | - | string | "ShieldingDesign". |
| `DesignLabel` | `name`, `revision` | string | "Name Rev n" for audit text. |
| `UnitLabelOrBlank` | `transaction`, `unitId` | string? | Unit label for audit text. |
| `DeleteDesign(int?)` | `designId` | void | Edit check; deletes one design in a transaction and then runs the queued file clean-up. |
| `DeleteDesignsForUnit` | `transaction`, `unitId`, `afterCommit` | void | Deletes every design of the unit (internal). |
| `DeleteDesign(transaction, designId, afterCommit)` | transaction, id, list | void | Throws InvalidOperationException for an Approved or Archived design (`DeleteLockMessage`, D127) or if signed verifications exist; queues deletion of the floorplan image, underlay and inserted images (best effort; resolved only in `assetPath_Shielding` (WP-67 second review) and deleted only when directly in it, where every design writer puts them, never a subfolder such as Verifications; others are left with a warning), deletes barriers, design and unsigned verifications (each with its Deleted row, through `ShieldingVerificationManager.DeleteForDesign`), audits "Deleted", queues verification photo folder deletion. |
| `WriteBarriers` | `transaction`, `design` | void | Inserts each barrier (19 columns) with `Db.Insert` and sets its id. |
| `DesignParameters` | `d` | `(string, object?)[]` | All design parameters through the private `Db(object?)`; dates as UTC "o" text; NmHourlyCheck as 0/1. |
| `ReadDesign` | `reader` | `ShieldingDesign` | Maps a design row by column name. |
| `Db`, `GetString`, `GetInt`, `GetDouble`, `GetDate` | value / reader, column | object / typed nullable | Null-to-DBNull (kept, plan rule 16: never `Data.Db.Value` here) and null-safe named-column readers (dates parsed with invariant culture, round-trip kind). |

### ShieldingManager.LeadEquivalent.cs

`Models/ShieldingManager.LeadEquivalent.cs` · 60 lines

Recalculate (WP-01a): stores the A14-21 correction of a draft design's lead equivalents. It writes `RequiredLeadEquivalent` with its own UPDATE per barrier and one "Corrected" audit row per barrier, not through `UpdateDesign`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LeadEquivalentCorrectionReason` (internal const) | - | string | "A14-21 correction", recorded with each audit row. |
| `RecalculateLeadEquivalents` | `designId` (int) | int - barriers changed | `ClientAccess.EnsureCanEdit()`; throws `InvalidOperationException` for a missing or non-Draft design; for each `Affected` barrier (`LeadEquivalentReview.Reviewed`) one `UPDATE ShieldingBarriers SET RequiredLeadEquivalent` and one `AuditTrail.Corrected` row (`Barrier <key> · RequiredLeadEquivalent`, old value, new value with the reason), all in one transaction. A second run changes nothing. |

### ShieldingManager.Revisions.cs

`Models/ShieldingManager.Revisions.cs` · 200 lines

The lock on an Approved design (WP-03e, D127): the stored status Approved refuses `UpdateDesign`; New revision copies the design to a Draft; Return to Draft is the administrator's way back.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ApprovedStatus` (internal const) | - | string | "Approved". |
| `ApprovedLockMessage` (const) | - | string | "This design is approved and locked. Start a new revision to change it." |
| `EnsureNotApproved` | `transaction`, `designId` | void | Throws `InvalidOperationException` (`LockMessage`) when the stored row's status is Approved or Archived (private; called by `UpdateDesign`). |
| `NewRevision` | `designId` (int) | int - new design id | `EnsureCanEdit()`; refuses a missing design and an NM design while radionuclide data is blocked; copies the design and barriers (`CopyForRevision`), numbers it one above the highest revision of the unit's designs with that name (and the source's), inserts it as Draft and writes one Created audit row (field Revision, "<name> Rev n from <name> Rev m, unit …"), in one transaction. The file copies are deleted if the write fails. The source is not changed. |
| `ReturnToDraft` | `designId`, `reason` | void | `EnsureCanEdit()`, then `EnsureAdministrator`; `ArgumentException` for a blank reason; reads the stored status in the transaction (not Approved or Archived: `InvalidOperationException`), one UPDATE to Draft and one Changed audit row (Status, old status, "Draft (reason: …)"). |
| `ArchiveDesign` | `designId` | void | `EnsureCanEdit()`; status-only UPDATE to Archived (and ModifiedDate) guarded by `Status = 'Approved'` (else `InvalidOperationException`), one Changed audit row Approved → Archived, one transaction. |
| `ArchivedStatus` (internal const), `IsLockedStatus`, `ArchivedLockMessage`, `LockMessage` | status | bool / string | Approved and Archived lock a design; the refusal text for each. |
| `DeleteLockMessage` (internal) | `designLabel`, `status` | string | "The design \"…\" is approved. Return it to Draft first to delete it." |
| `EnsureNoLockedDesigns` (internal) | `transaction`, `unitId`, `unitLabel` | void | Throws `InvalidOperationException` naming the unit's first Approved or Archived design (`EquipmentManager.DeleteUnit`). |
| `CopyForRevision` | `source`, `copies` | `ShieldingDesign` | The Draft copy of every design input and barrier value, with the floorplan image, imported drawing and inserted images copied to new files under `Assets/Shielding` (a missing file, or one outside Assets, becomes null: stored paths are untrusted and resolved only under Assets, so a file elsewhere is never looked for; WP-67, second review); each copy's stored path is added to `copies`. An I/O failure deletes the copies and throws `InvalidOperationException` (private). |

### SitePointsOfContact.cs

`Models/SitePointsOfContact.cs` · 170 lines

Contact people for a site (contact, radiation safety officer, facilities manager ...). `SiteContact` is the model; `SiteContacts` is the static data class over table `SiteContacts` (SiteID, Name, Role, Phone, Email, Notes, IsPrimary; index on SiteID) and owns the validation rules so every screen gets the same answer. Writes need `ClientAccess.EnsureCanEdit` and are audited (entity "SiteContact"); at most one primary contact per site is kept by clearing the flag on the others inside the save transaction. `EquipmentManager.DeleteSite` deletes a site's contacts.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SiteContact` (class) | - | - | `Id` (int?), `SiteId`, `Name`, `Role`, `Phone`, `Email`, `Notes`, `IsPrimary`. |
| `SiteContacts.CreateTables` | - | void | Creates the table and the SiteID index. |
| `SiteContacts.Problem` | `contact` | string? | Validation message or null: name required and at most 120 characters, email must pass `IsEmail`, phone needs at least 7 digits. |
| `SiteContacts.IsEmail` | `text` | bool | `System.Net.Mail.MailAddress` parse whose address equals the text exactly and which contains a dot. |
| `SiteContacts.HasEnoughDigits` | `phone` | bool | Counts digit characters, at least 7. |
| `SiteContacts.ForSite` | `siteId` | `List<SiteContact>` | A site's contacts, primary first, then by name. |
| `SiteContacts.Read` | `r` | `SiteContact` | Row mapper. |
| `SiteContacts.Save` | `contact` | int - id | Edit check; ArgumentException with the `Problem` text. In one transaction clears other primaries when this one is primary, inserts (id set, audit "Created") or updates (audits changed fields). Trimmed blanks stored as NULL. |
| `SiteContacts.Delete` | `contactId` | void | Edit check; deletes and audits the removal with the contact's name. |
| `Trim` | `text` | string? | Trimmed text or null when blank. |

### Sites.cs

`Models/Sites.cs` · 41 lines

Plain data class `Sites` (a site): `SiteID`, `Name`, `AddressLine1/2`, `City`, `State`, `ZIP`, `PhotoPath`, `CurrentTestStatus`, `Shortcode`, `FacilityName`, `Owner`. Read and written by `EquipmentManager`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Sites` (class) | - | - | Auto-properties only. |
| `Sites.Clone` / `CopyFrom` | `other` (Sites) for `CopyFrom` | Sites / void | A new site with every property copied / copies every property of another site into this one. The site editor works on a clone and writes it back with `CopyFrom` after the save succeeded; a test checks by reflection that every public settable property is copied. |

### SiteVisit.cs

`Models/SiteVisit.cs` · 56 lines

Plans and reports for one visit to a site. `SiteVisit.Plan` queues the site's units that are overdue, never tested or due within a window, most urgent first, using `TestSchedule.GetSchedule`; `ToCsv` exports the plan. `SiteVisitReport.CompletedOn` lists the complete tests of a site on one day for the combined visit report. Used by the Equipment Manager site tools and the site visit view models.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `VisitItem` (record) | `Unit` (Units), `Due` (DueItem) | - | One unit on the visit with its schedule state. |
| `SiteVisit.Plan` | `siteId`, `today`, `windowDays` (default `TestSchedule.DueSoonDays`) | `IReadOnlyList<VisitItem>` | Empty if the site is missing. Loads all units, keeps the site's, computes the schedule and returns items that are Overdue, NeverTested or due within `windowDays`, ordered Overdue, NeverTested, then others, each by next due date. |
| `SiteVisit.ToCsv` | `items` | string | CSV (via `CsvWriter.Build`) with Unit, Modality, Serial number, Room, Status, Next due, Interval. |
| `SiteVisitReport.CompletedOn` | `siteId`, `day` | `List<(Units Unit, TestSession Session)>` | For each of the site's units (ordered by modality, room) reads its sessions, keeps complete sessions dated that day and loads each in full with `TestManager.GetSession`. |

### TextTools.cs

`Models/TextTools.cs` · 52 lines

The small text helpers that managers and view models used to copy privately (WP-63). `internal static`, extension methods, each doing exactly what the copies did. A copy that did not trim, and the five `string.IsNullOrEmpty(x) ? null : x` sites (`DicomFileReader`, `MeterImport`, `SuiteListViewModel`, `TestEditorViewModel.ForEach`, `PropertyFieldViewModel`) are not these helpers: they keep whitespace-only text, so they stay.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TextTools.NullIfBlank` | `text` (string?) | string? | Trimmed text; null when null, empty or only white space (the stored form of "not given"). Also replaces `UserManager.Db(string?)` and `ReferenceDataManager.Db(string?)`: the parameter list turns null into `DBNull`. |
| `TextTools.TextOr` | `text` (string?), `fallback` (string) | string | Trimmed text, or the fallback when blank. The fallback is a constant, evaluated before the call: a fallback with a side effect (`SyncUid.New()`, `AuditTrail.CurrentUserName`, a throw) stays an inline ternary. |
| `TextTools.Plural` | `count` (int or long), `one`, `many` (optional) | string | "1 unit", "4 units"; `many` when the plural is not the word plus "s" ("study", "studies"). The number is formatted in the current culture, as the inline ternaries did. |
| `TextTools.PluralWord` | `count`, `one`, `many` | string | The bare word for a count ("unit" or "units"). |
| `TextTools.Norm` | `text` (string?) | string | Trimmed, each run of white space one space, lower case (invariant); null is "". The shared "same text" key (`SuiteResolver`, `SuiteValidator`, `SuiteDiff`, `PageClipboard.Normalize`, `PageColumnEditorViewModel`). |
| `TextTools.NextNumbered` | `prefix`, `existing` (names), `start` | string | "prefix n" for the first n from `start` up that no existing name has (ignoring case). With nothing taken it is "prefix start", so numbering by count stays as it was until a deletion would have made two names equal (new barriers, zones and sources on the floor plan). |
| `TextTools.ContainsText` | `value` (string?), `text`, `comparison` (default `OrdinalIgnoreCase`) | bool | False for null; the comparison stays the caller's choice (most filters are ordinal, a few follow the culture). |

### Units.cs

`Models/Units.cs` · 71 lines

Plain data class `Units` (an equipment unit): `id`, `SiteID`, `Modality`, `Make`, `Model`, `SerialNumber`, `ModelNumber`, `LocalID`, `Department`, `PhotoPath`, `LastTested`, `CurrentStatus`, `Notes`, `Owner`, `Room`, `ReferenceModelID` (the Resources reference model it instantiates), `TestIntervalMonths` (own interval; null = standard, 0 = not scheduled), `ManufactureDate`, and the lifecycle and technical fields `ServiceStatus` (null = In service), `InstallDate`, `AcceptanceTestDate`, `SoftwareVersion`, `Location` (building, floor), `ServiceContact` and `ServiceContract`. Read and written by `EquipmentManager`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Units` (class) | - | - | Auto-properties only. |
| `Units.IsInService` | - | bool | `UnitServiceStatus.IsInService(ServiceStatus)`. |
| `Units.Clone` / `CopyFrom` | `other` (Units) for `CopyFrom` | Units / void | As `Sites.Clone` / `CopyFrom`, for the unit editor (reflection test covers every property). |
| `Units.MakeModelLabel` (static) | `unit` (Units) | string | "Make Model" without blanks, else the modality, else "Unit". Used for file names, search hits and the test schedule; `ExportService.UnitLabel` calls it. |

### UnitServiceStatus.cs

`Models/UnitServiceStatus.cs`

The three service statuses of a unit and their stored form (column `Units.ServiceStatus`).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `InService` / `OutOfService` / `Retired` (const) | - | string | "In service", "Out of service", "Retired". |
| `All` | - | IReadOnlyList<string> | The three, for the unit editor's drop-down. |
| `Normalize` | `value` (string?) | string | A known status in any case (trimmed) is its canonical spelling; anything else, null included, is In service. |
| `IsInService` / `IsRetired` | `value` (string?) | bool | After `Normalize`. |
| `ToStored` | `value` (string?) | string? | Null for In service (so old rows and new rows agree), else the canonical text. |

### User.cs

`Models/User.cs` · 115 lines

The account model (`User`) and the access-level constants (`AccessLevels`). Level 0 = administrator (everything including Admin), 1 = physicist (physicist and client applications), 2 = client (client applications only). `User` is stored in table `Users` through `UserManager`; the signed-in account is `GlobalConfig.currentUser`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `User` (class) | - | - | Plain properties: `UserId`, `Username`, `EMail`, `FirstName`, `LastName`, `PhoneNumber`, `AddressLine1/2`, `City`, `State`, `Country`, `ZIP`, `OfficeNumber`, `AvatarPath`, `Title`, `Role`, `AccessLevel`, `LastLogin`, `PasswordResetRequired`. |
| `User.IsAdministrator` | - | bool | Access level equals `AccessLevels.Administrator`. |
| `User.CanUsePhysicistApplications` | - | bool | `AccessLevels.CanUsePhysicistApplications(AccessLevel)`. |
| `User.DisplayName` | - | string | "First Last" from non-blank parts, else the username, else empty. |
| `User.AccessLevelName` | - | string | Name of the access level. |
| `User.Initials` | - | string | `InitialsOf(DisplayName)`. |
| `User.InitialsOf` | `name` | string | "?" for an empty name, the first letter for one word, first letters of first and last word otherwise, upper-case. |
| `User.LastLoginDisplay` | - | string | Local "yyyy-MM-dd HH:mm" or "Never". |
| `User.Clone` | - | `User` | Shallow copy. |
| `AccessLevels` constants | - | - | `Administrator` 0, `Physicist` 1, `Client` 2, `Default` (= Physicist). |
| `AccessLevels.All`, `Names` | - | lists | Level/name pairs and the names. |
| `AccessLevels.Name` | `level` (int?) | string | Name, or "Level n"/"Level —" for unknown. |
| `AccessLevels.FromName` | `name` (string?) | int | Level for a name (case-insensitive); unknown or null names give `Default` (Physicist). |
| `AccessLevels.CanUsePhysicistApplications` | `level` (int?) | bool | True for Administrator and Physicist; null/unknown levels get no access. |

### UserAuthentication.cs

`Models/UserAuthentication.cs` · 110 lines

Sign-in flow over `UserManager`. `SignIn` = `CheckPassword` (safe off the UI thread, signs nobody in) followed by `CompleteSignIn` (records the sign-in and sets `GlobalConfig.currentUser`). An account with the reset flag gets `PasswordChangeRequired` and stays signed out until `CompletePasswordChange` succeeds. Also hosts the static `CurrentUserUpdated` event (raised by Settings and Admin pages, handled by `MainViewModel`).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SignInResult` (enum) | - | - | Failed (wrong username or password), Succeeded, PasswordChangeRequired, Unavailable (the database was busy or locked: the password check could not read it, or the sign-in could not be recorded). |
| `UserAuthentication.SignIn` | `username`, `password`, `account` (out User?) | `SignInResult` | Runs `CheckPassword`; on success calls `CompleteSignIn` (a failure to record becomes Unavailable and null account) and returns the up-to-date current user in `account`. |
| `UserAuthentication.CheckPassword` | `username`, `password`, `account` (out) | `SignInResult` | `UserManager.Authenticate(..., recordSignIn: false)`; a `SqliteException` is logged and gives Unavailable; wrong credentials Failed; reset flag gives PasswordChangeRequired. |
| `UserAuthentication.CompleteSignIn` | `account` | bool | `UserManager.RecordSignIn` then sets `GlobalConfig.currentUser`; returns false (nobody signed in) when a `SqliteException` occurs. |
| `UserAuthentication.CompletePasswordChange` | `account`, `currentPassword`, `newPassword` | `User` | `UserManager.ChangePassword` (throws with a message on a wrong or invalid password), records the sign-in and makes the account current; InvalidOperationException if the account is gone. |
| `UserAuthentication.Logout` | - | void | Clears `GlobalConfig.currentUser`. |
| `CurrentUserUpdated` (event), `NotifyCurrentUserUpdated` | - | - | Static event and its raiser. |

### UserManager.cs

`Models/UserManager.cs` · 424 lines

Static data manager for accounts (table `Users`; also `PasswordResetFlag`, `LastLoggedIn`). Passwords are salted PBKDF2 hashes (`PasswordHasher`); plain-text passwords from old builds are converted at start-up and hashes with an old work factor are re-hashed at sign-in. Admin-only operations (add, delete, reset password) go through `ClientAccess.EnsureAdministrator`; self-service operations check the signed-in account. Deleting an account is refused for the signed-in account, the last administrator and while unarchived tasks refer to it; it re-homes archived tasks, removes window/level presets, simulation settings, release pin/notice and client site assignments, and audits.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `GetUsers` | - | `List<User>` | All accounts ordered by access level, last name, first name, username. |
| `GetUser` | `id` (int?) | `User?` | One account by id. |
| `Authenticate` | `username`, `password`, `recordSignIn` (default true) | `User?` | Null for blank input or wrong credentials. Looks up rows by exact username, verifies each hash, spends equal time for an unknown user (verifies against a dummy hash), re-hashes an old hash, returns the account and (when allowed and no reset pending) records the sign-in. |
| `RecordSignIn` | `userId` (int?) | `User?` | Sets `LastLoggedIn` to UTC now and returns the refreshed account. |
| `UpgradeStoredPasswords` | - | int - accounts changed | Replaces non-hash stored passwords with hashes of the same password in one transaction. |
| `AddUser` | `user`, `password` | int - new id | Administrator only; validates profile and password; username must be unique (case-insensitive); inserts with the hashed password and reset flag; audits "Created". |
| `UpdateUser` | `user` | void | Needs an id; `EnsureCanUpdate`; validates; unique username; refuses to demote the only administrator; updates profile and access level and audits every changed field (username, access level, names, title, role, office number, email, phone; `UpdateProfile`, shared with `SaveAccount`). |
| `SaveAccount` | `user`, `newPassword` (string?), `clientSiteIds`, `pinReleaseId` (int?), `pinChanged` | int - account id | The account editor's save. Administrator check first; validates the profile (and, for a new account, the password; an existing account takes null); one transaction: unique username, insert (hashed as `AddUser`, audited) or update (last-administrator refusal; the old values are read in the transaction, "no longer exists" when there is no row; audited changes), `ClientAccess.SetSites`, and when `pinChanged` `ReleaseManager.SetPin`/`ClearPin` (null). On failure nothing is written and a new account's `UserId` is null again. |
| `SetPassword` | `userId`, `newPassword`, `requireChange` | void | Administrator only; writes a new hash and reset flag via `WriteNewPassword`. |
| `WriteNewPassword` | `userId`, `newPassword`, `requireChange`, `ownChange` | void | Validates password; InvalidOperationException if no row; in one transaction updates hash and reset flag and writes one `User` audit row, field `Password`, "Reset for <username>…" or "Changed for <username> with the current password" (never the password or hash). An own change with nobody signed in (the forced change) is recorded in the account's name. |
| `ChangePassword` | `userId`, `currentPassword`, `newPassword` | void | A non-administrator may change only their own; verifies the current password (InvalidOperationException if wrong), rejects an unchanged password (ArgumentException), writes the new hash and clears the reset flag. |
| `DeleteUser` | `userId`, `signedInUserId` | void | Administrator only; refuses the signed-in account, the last administrator and accounts with unarchived tasks; then `CalendarTaskRepository.ForgetUser`, `WindowPresetManager.ForgetUser`, `UserSimulationSettingsManager.ForgetUser`, deletes the user, `ReleaseManager.DeletePin/DeleteNotice`, `ClientAccess.ForgetUser`, audits "Deleted". |
| `CalendarTaskCount` | `transaction`, `userId` | long | Blocking task count; 0 when the calendar tables do not exist. |
| `EnsureCanUpdate` | `user` | void | Allows administrators or nobody signed in; others may only update their own profile and not username or access level (UnauthorizedAccessException otherwise). |
| `UnknownUserHash` (Lazy) | - | string | Dummy hash for constant-time failure on unknown usernames. |
| `StorePassword` | `connection`, `id`, `password`, `transaction` | void | Writes a fresh hash (`Db.Command`, with the caller's transaction or none). |
| `PasswordProblem` | `password` | string? | Message for blank, shorter than 5 characters, or leading/trailing spaces; else null. |
| `ValidatePassword`, `ValidateProfile` | password / user | void | Throw ArgumentException: password rules; username required without spaces, a name required, access level one of the known levels. |
| `EnsureUniqueUsername` | `connection`, `username`, `exceptId` | void | InvalidOperationException if another account has the username (case-insensitive). |
| `IsLastAdministrator` | `connection`, `userId`, `transaction` | bool | The account is an administrator and at most one administrator exists. |
| `ProfileParameters` | `user` | `(string, object?)[]` | The profile parameters the insert and the update share (level defaults to `AccessLevels.Default`). |
| `Read` | `r` | `User` | Maps the 18 `Columns`. |
| `Db` | value (string?) | object | Blank-to-DBNull trimmer (not `Data.Db.Value`; plan rule 16). |

### AuditTrail.cs

`Models/Audit/AuditTrail.cs` · 148 lines

Append-only audit log. Declares the `AuditEntry` record and the static `AuditTrail` class that owns the `AuditLog` table (ID, At, UserName, Entity, EntityID, Action, Field, OldValue, NewValue, EntityUid). Callers write entries inside their own `SqliteTransaction` so a change and its audit row commit together; nothing in the app updates or deletes rows. Timestamps are stored as round-trip ISO ("O") UTC text.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `AuditEntry` (record) | `Id` (long), `At` (DateTime), `UserName`, `Entity`, `EntityId`, `Action`, `Field?`, `OldValue?`, `NewValue?` | - | One stored change. Property `Summary` returns `Action` when `Field` is null, else `"Field: old -> new"` with "(blank)" for nulls. |
| `AuditTrail` (static class) | - | - | Constants `Created`, `Changed`, `Deleted`, `Signed`, `Amended` are the action names. |
| `AuditTrail.CreateTables` | - | void | Opens a connection, creates `AuditLog` and index `IX_AuditLog_Entity(Entity, EntityID)` if missing, adds the `EntityUid` column via `Db.EnsureColumns` when absent. |
| `AuditTrail.CurrentUserName` | - | string | `NameOf(GlobalConfig.currentUser)`. |
| `AuditTrail.NameOf` | `user` (User?) - account | string - username or "(not signed in)" | Fixed label for nobody. |
| `AuditTrail.UnitLabel` | `transaction`, `unitId` (int) | string - "S/N x" or "(unit no longer exists)" | Reads `Units.SerialNumber` for the id inside the transaction; used so audit text names units by serial, not local row id. |
| `AuditTrail.Record` | `transaction`, `entity`, `entityId`, `action`, optional `field`, `oldValue`, `newValue`, `at` (DateTime?), `user` (string?) | void; inserts one AuditLog row | Uses UtcNow and the current user when not given. If `SyncSchema.AuditEntityTable(entity)` names a catalogue table, inserts with `EntityUid` taken from a sub-select on that table by integer ID; on a SqliteException whose message contains "no such" (not-yet-upgraded DB) falls back to the plain insert without Uid. |
| `AuditTrail.RecordChanges` | `transaction`, `entity`, `entityId`, `fields` (IEnumerable of Field/Before/After), `at`, `user` | int - rows written | Skips pairs where both are null/empty or are ordinally equal; otherwise calls `Record` with action `Changed`. |
| `AuditTrail.For` | `entity`, `entityId` | List of AuditEntry, newest first | SELECT by Entity and EntityID ordered by ID DESC. |
| `AuditTrail.Recent` | `limit` (int, default 500) | List of AuditEntry, newest first | Newest rows across the log (admin view). |
| `AuditTrail.Read` (private) | `r` (SqliteDataReader) | AuditEntry | Row mapper; null columns become 0 / `DateTime.MinValue` / empty string. |

## Models/Boards

| File | Lines |
|---|---|
| [BoardRules.cs](#boardrulescs) | 155 |
| [TaskBoard.cs](#taskboardcs) | 67 |
| [TaskBoardManager.cs](#taskboardmanagercs) | 320 |
| [UnitPipeline.cs](#unitpipelinecs) | 58 |

### BoardRules.cs

`Models/Boards/BoardRules.cs` · 155 lines

Pure rules for task boards (no DB, no UI): who may move a task, what entering or leaving a Done column does, archive derivation, column and board validation, and the starter column set. Declares `MoveEffect`, `MovePlan` and static `BoardRules`. Used by the board manager and board view models.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `MoveEffect` (enum) | - | - | `None`, `Complete`, `Reopen`. |
| `MovePlan` (readonly record struct) | `Allowed` (bool), `Effect`, `Refusal` (string?) | - | Result of a move check; static `Allow(effect)` and `Refuse(why)` factories. |
| `BoardRules.ClientRefusal`, `NotYoursRefusal`, `ApprovedRefusal` | - | const string | Refusal sentences. |
| `BoardRules.TypeText` | `type` (BoardColumnType) | string | On-screen name ("To do", "In progress", "Review", else "Done"). |
| `BoardRules.TypeHelp` | `type` | string | One-sentence description per column type. |
| `BoardRules.Types` | - | IReadOnlyList of BoardColumnType | All four types in display order. |
| `BoardRules.TypeKey` | `type` | string | Stored name (`type.ToString()`). |
| `BoardRules.ParseType` | `key` (string?) | BoardColumnType | Case-insensitive enum parse; unknown, empty or undefined numeric value gives `ToDo`. |
| `BoardRules.CanChange` | `actor` (User), `assignedUserId` (int) | bool | `ClientAccess.CanEdit(actor)` and (administrator or the assignee). |
| `BoardRules.PlanMove` | `actor`, `assignedUserId`, `isCompleted`, `isApproved`, `to` (target column type) | MovePlan | Refuses clients and non-owners; moving into Done when not completed gives `Complete`; leaving Done when completed gives `Reopen`, refused when approved unless actor is administrator; else `None`. |
| `BoardRules.FinishedAt` | `isCompleted`, `isApproved`, `completedAt`, `approvedAt` | DateTime? | Null unless both flags are set; otherwise the later of the two dates (falls back to the one present). |
| `BoardRules.IsArchived` | flags, dates, `archiveAfterDays` (int), `now` | bool | True when FinishedAt + max(0, days) <= now. |
| `BoardRules.ArchivesOn` | flags, dates, `archiveAfterDays` | DateTime? | FinishedAt + max(0, days), or null. |
| `BoardRules.LimitReached` | `column`, `taskCount` | bool | Column has a TaskLimit and count >= limit. |
| `BoardRules.CountText` | `column`, `taskCount` | string | "n" or "n of limit". |
| `BoardRules.ValidateBoard` | `name`, `archiveAfterDays` | string? error | Name required, <= 60 chars trimmed, days 0..3650. |
| `BoardRules.ValidateColumns` | `columns` | string? error | Names required, <= 40 chars, unique case-insensitively (trimmed), limits 1..999 or null, at least one ToDo and one Done column. |
| `BoardRules.MoveToDay` | `isScheduled`, `startAt`, `endAt`, `day` | (Start, End) | Unscheduled or non-positive-length tasks become all-day on `day`; otherwise keeps time of day and duration. |
| `BoardRules.StarterColumns` | - | List of TaskBoardColumn | "To do", "In progress", "Done" with sort orders 0..2. |

### TaskBoard.cs

`Models/Boards/TaskBoard.cs` · 67 lines

Data classes for boards. `BoardColumnType` is stored by name in `TaskBoardColumns.ColumnType`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BoardColumnType` (enum) | - | - | `ToDo`, `InProgress`, `Review`, `Done`. |
| `TaskBoardColumn` (class) | - | - | State properties: Id, BoardId, Name, Type, SortOrder, TaskLimit (int?, warns only). |
| `TaskBoardColumn.Clone` | - | TaskBoardColumn | MemberwiseClone copy. |
| `TaskBoard` (class) | - | - | State properties: Id, Name, SortOrder, ArchiveAfterDays (default 14), IsClosed, IsDefault, Columns. Constants `DefaultArchiveAfterDays`, `DefaultName` ("Practice"). |
| `TaskBoard.FirstOf` | `type` | TaskBoardColumn? | First column of the type by SortOrder then Id. |
| `TaskBoard.Column` | `columnId` (int) | TaskBoardColumn? | Lookup by Id. |

### TaskBoardManager.cs

`Models/Boards/TaskBoardManager.cs` · 320 lines

Static owner of the `TaskBoards` and `TaskBoardColumns` tables (task rows live in `CalendarTaskRepository`). Creates the tables, seeds the default "Practice" board with three columns (deterministic Uids so every installation agrees), places unplaced tasks on it, reads boards with their columns, and provides administrator-only save/close operations that write audit entries (entity "TaskBoard", keyed by board id) in the same transaction. New-row Uids come from sync triggers; only seeded rows write Uid explicitly.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TaskBoardManager` constants | - | - | `Entity` ("TaskBoard"), `DefaultBoardKey` ("default"), `AdministratorRefusal`, private `IsoFormat` ("s"), `SyncSchemaUid` ("Uid"). |
| `CreateTables` | - | void | Creates `TaskBoards` (ID, Name, SortOrder, ArchiveAfterDays default 14, IsClosed, IsDefault, CreatedByUserID, CreatedAt) and `TaskBoardColumns` (ID, BoardID, Name, ColumnType, SortOrder, TaskLimit, SeedKey) plus index on BoardID. In one transaction: seeds the default board, and if `CalendarTasks.ColumnID` exists creates `IX_CalendarTasks_Column` and places unplaced tasks. Idempotent. |
| `DefaultBoardUid` | - | string | `SyncStore.Seeded("TaskBoards", "default")`. |
| `SeededColumnUid` | `seedKey` (string) | string | `SyncStore.Seeded("TaskBoardColumns", "default:" + seedKey)`. |
| `SeededColumns` (private static array) | - | - | Seed definitions: todo/To do, inprogress/In progress, done/Done. |
| `SeedDefaultBoard` (private) | `transaction` | void | Returns if a default board exists. Otherwise inserts "Practice" (SortOrder 0, 14 days, IsDefault 1, CreatedAt local time) and the three seeded columns, including the Uid column value only when that column already exists (else the sync schema backfills later). |
| `PlaceUnplacedTasks` (private) | `transaction` | void | When any `CalendarTasks.ColumnID IS NULL`, assigns them to the default board: completed ones to its first Done column, others to first To do (fallbacks to first column); sets `CardOrder = ID`. |
| `GetBoards` | `includeClosed` (bool) | List of TaskBoard | Open (or all) boards in display order (default first, SortOrder, ID), each with columns. |
| `GetBoard` | `boardId` (int) | TaskBoard? | One board by id (closed included) or null. |
| `GetDefaultBoard` | - | TaskBoard? | Board with IsDefault = 1. |
| `ReadBoards` (private) | `transaction`, `where` (SQL fragment), `parameters` | List of TaskBoard | Reads boards matching the fragment, then all columns (ordered SortOrder, ID) and attaches those whose BoardID matches; column type via `BoardRules.ParseType`. |
| `SaveBoard` | `board` (TaskBoard; Columns is the whole ordered set), `actor` (User) | int - board id | Throws `UnauthorizedAccessException` for non-administrators, `ArgumentException` for failed `BoardRules.ValidateBoard/ValidateColumns` or a name already used (case-insensitive) by another open board. Inserts (Id 0; audit "Created") or updates name and archive days (audit field changes; `InvalidOperationException` if row missing), then `SaveColumns`, all in one transaction. Assigns the new Id to the passed model. |
| `SaveColumns` (private) | `transaction`, `board`, `boardName` | void | Deletes stored columns not in the list (refused with a message while they hold tasks; audits "Column removed"); inserts new columns (Id 0; audits "Column added"); updates existing ones with name/type/limit/SortOrder = list index. Throws if a column id is not of this board, or if a column holding tasks changes between Done and another type. Audits per-field changes. Mutates the model's BoardId/SortOrder/Id. |
| `SetClosed` | `boardId`, `closed` (bool), `actor` | void | Administrator only. No-op when already in that state. Closing is refused for the default board and while the board has tasks that are not (completed and approved). Reopening is refused if another open board has the same name (NOCASE). Updates `IsClosed`, audits "Closed". Throws `InvalidOperationException` with user-facing sentences. |
| `TaskCount` (private) | `transaction`, `columnId` | long | Count of `CalendarTasks` in the column. |
| `Key` (private) | `boardId` | string | Invariant-culture id text for audit. |
| `Text` (private) | `value` (int?) | string? | Invariant-culture text or null, for audit values. |

### UnitPipeline.cs

`Models/Boards/UnitPipeline.cs` · 58 lines

Builds the "unit pipeline" view: units grouped in columns by work state. Declares `PipelineUnit`, `PipelineColumn`, static `UnitPipeline`. State comes from `UnitWork`, dates from `TestSchedule`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PipelineUnit` (record) | `Due` (DueItem), `State` (WorkState), `Task` (CalendarTask?) | - | A unit with its first open task. `CanSchedule` is true for Overdue or DueSoon. |
| `PipelineColumn` (record) | `State`, `Name`, `Units` | - | One column. |
| `UnitPipeline.States` | - | IReadOnlyList of WorkState | Column order: Overdue, DueSoon, Scheduled, BeingTested, ReportBeingFinalized, AwaitingService, AwaitingRetest. |
| `UnitPipeline.Build` | `schedule` (IReadOnlyList of DueItem), `states` (unit id to WorkState), `openUnitTasks` | List of PipelineColumn | Maps the first open task per unit id, places each unit whose id has a state in a pipeline column, sorts each column by NextDue (null first) then label (current-culture, ignore case). |
| `UnitPipeline.Load` | `today` (DateTime) | List of PipelineColumn | Reads units and sites from `EquipmentManager`, builds the schedule via `TestSchedule.GetSchedule`, gets states via `UnitWork.For`, open tasks via `CalendarTaskRepository.GetOpenUnitTasks`, then `Build`. |

## Models/Dosimetry

| File | Lines |
|---|---|
| [DoseCalculator.cs](#dosecalculatorcs) | 159 |
| [DoseReports.cs](#dosereportscs) | 211 |
| [DoseWorksheet.cs](#doseworksheetcs) | 251 |

### DoseCalculator.cs

`Models/Dosimetry/DoseCalculator.cs` · 159 lines

Pure static formulas for patient-dose estimates (ESD, DLP, effective dose, skin dose, SSDE, fetal dose). Every physicist-supplied value is a parameter; nothing has a default. Throws `ArgumentOutOfRangeException` for NaN/infinite/non-positive values. Used by the dose worksheet and dose pages.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DoseCalculator.CtConversionFactors` | - | IReadOnlyDictionary of string to double | Case-insensitive CT region factors in mSv per mGy.cm: Head 0.0021, Neck 0.0059, Chest 0.014, Abdomen 0.015, Pelvis 0.015. |
| `RadiographEntranceSurfaceDoseMgy` | `outputMgyPerMas`, `mAs`, `referenceDistanceCm`, `focusToSkinCm` (all > 0), `backscatterFactor` (>= 1) | double - ESD in mGy | output x mAs x (reference / FSD)^2 x backscatter. |
| `FluoroscopyEntranceSurfaceDoseMgy` | `airKermaRateMgyPerMin`, `minutes`, `referenceDistanceCm`, `focusToSkinCm`, `backscatterFactor` | double - ESD in mGy | Same formula with air kerma rate x screening time. |
| `DoseLengthProductMgyCm` | `ctdiVolMgy`, `scanLengthCm` (> 0) | double - DLP in mGy.cm | CTDIvol x scan length. |
| `CtEffectiveDoseMsv` | `doseLengthProductMgyCm` (double), `region` (string) | double? - mSv | Returns null when the region has no factor (checked before the DLP is validated); otherwise k x DLP. |
| `SkinDoseFromReferenceAirKermaMgy` | `referenceAirKermaMgy`, `focusToReferencePointCm`, `focusToSkinCm` (> 0), `backscatterFactor` (>= 1), `tableTransmission` (0 < x <= 1) | double - mGy | Ka,r x (FRP / FSD)^2 x backscatter x table transmission. |
| `EffectiveDiameterCm` | `apCm`, `lateralCm` (> 0) | double - cm | sqrt(AP x LAT). |
| `SizeSpecificDoseEstimateMgy` | `ctdiVolMgy`, `effectiveDiameterCm` (> 0), `phantomCm` (int 16 or 32) | double - SSDE mGy | a x exp(-b x Deff) x CTDIvol with AAPM 204 coefficients per phantom (32: 3.704369/0.03671937; 16: 1.874799/0.03871313); other phantom throws `ArgumentOutOfRangeException`. Calculated at any diameter; the worksheet flags one outside `SsdeFitRangeCm` (A04-06). |
| `SsdeFitRangeCm` | `phantomCm` (int) | (Min, Max)? - cm | The effective diameters AAPM Report 204 tabulates its factors over: 32 cm phantom 8-45 cm (Table 1D), 16 cm phantom 6-55 cm (Table 2D), ends inside; null for another phantom. |
| `FetalDoseFromCtMgy` | `ctdiVolMgy` (> 0) | double - mGy | Conservative estimate equal to CTDIvol (range covering the uterus). |
| `FetalDoseFromEntranceMgy` | `entranceDoseMgy` (> 0), `depthDoseFraction` (0 < x <= 1) | double - mGy | ESD x fraction. |
| `RequireFraction`, `RequirePositive`, `RequireAtLeastOne` (private) | `value`, `name` | void | Argument guards; throw `ArgumentOutOfRangeException` with a user-facing message. |

### DoseReports.cs

`Models/Dosimetry/DoseReports.cs` · 211 lines

Persistence for dosimetry reports. Declares the `DoseReport` model and the static `DoseReports` store owning tables `DoseReports` (patient MRN/name/DOB, exam type/date, physicist, InputsJson, ResultsJson, Method, Notes, CreatedDate, ModifiedDate; index on SiteID, ExamDate) and `DoseReportUnits` (ReportID, UnitID). Writes require edit rights (`ClientAccess.EnsureCanEdit`) and are audited under entity "DoseReport" (exam type, date and results only; never names or MRNs).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DoseReport` (class) | - | - | Model. Constants for exam types (`Radiography`, `Fluoroscopy`, `Ct`, `Fetal`) and `ExamTypes` list. State properties: Id (int?), SiteId, PatientMrn, PatientName, PatientDob, ExamType, ExamDate (default today), Physicist, Inputs (string dictionary, case-insensitive), Results (double? dictionary), Method, Notes, UnitIds. |
| `DoseReports.CreateTables` | - | void | Creates both tables, adds `PatientDOB` column if missing, creates the site/date index. |
| `DoseReports.Problem` | `report` | string? | First validation message: site chosen, MRN present and <= 32 chars, known exam type, exam date not later than tomorrow, DOB not after exam date; null if valid. |
| `DoseReports.Save` | `report` (DoseReport) | int - report id | Edit-access check, throws `ArgumentException` on `Problem` or when a listed unit belongs to another site (units without a site count as off-site). In one transaction inserts (audit Created/ExamType) or updates (audit, from `Changes` in `DoseReports.Audit.cs` read before the update: site and units by name, exam type and date, physicist, method, results JSON and each input as `Input <name>`; a notes change only as `NotesChanged` ("changed", free text may hold patient details); never the patient's name, MRN or date of birth) and rewrites `DoseReportUnits` from the distinct unit ids. Sets `report.Id`. |
| `DoseReports.Values` (private) | `report`, `inputsJson`, `resultsJson` | array of named parameters | Builds the insert/update parameters: trimmed MRN, blank-to-null text, ISO dates (yyyy-MM-dd), UTC "O" timestamp for `$now`. |
| `DoseReports.ForSites` | `siteIds` (IReadOnlyCollection of int, null = all) | List of DoseReport | Empty list for an empty collection; reads reports (newest exam first, then ID) and then each report's unit ids with a separate query. |
| `DoseReports.Get` | `reportId` | DoseReport? | One report with its unit ids, or null. |
| `DoseReports.Columns` / `Read` (private) | - / `r` (reader) | string / DoseReport | Column list and row mapper (null ExamDate becomes today, null type becomes Radiography). |
| `DoseReports.ParseInputs`, `ParseResults` (private) | `json` (string?) | dictionary | Deserialise the JSON columns into case-insensitive dictionaries; blank gives an empty one. |
| `DoseReports.Delete` | `reportId` | void | Edit-access check; in one transaction deletes the unit links and report and, if the row existed, audits Deleted with the exam type. |

### DoseWorksheet.cs

`Models/Dosimetry/DoseWorksheet.cs` · 251 lines

The per-exam-type worksheets: which inputs each method needs and how they become results plus a step-by-step working. One worksheet drives the live editor, the stored report and its PDF. Declares `DoseField`, `DoseCalculation` and static `DoseWorksheet`. Results are keyed by display names with units (constants `EsdPerExposure`, `EsdTotal`, `SkinDose`, `Dlp`, `EffectiveDose`, `Ssde`, `FetalDose`); method names are constants (`RadiographOutput`, `FluoroRateTime`, `FluoroReferenceKerma`, `CtDlp`, `FetalCtInRange`, `FetalFromEntrance`, `FetalEntered`). Used by `DosimetryViewModels`, `DoseReportService`, `QualityControlViewModels` (via `TryNumber`) and the demo data generator.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DoseField` (record) | `Key`, `Label`, `Unit`, `Hint?`, `Optional` | - | One input the physicist enters. |
| `DoseCalculation` (record) | `Results` (name to double?), `Steps` (text lines), `Problem` (string?) | - | Outcome. `IsComplete` = no problem and at least one result. `ResultFlags` (init; result name to text): a flag shown beside a result, today only the SSDE's `SsdeRangeFlag` (A04-06). |
| `MethodsFor` | `examType` (string) | IReadOnlyList of string | Methods offered for the exam type (Radiography 1, Fluoroscopy 2, CT 1, Fetal 3, otherwise none). |
| `FieldsFor` | `examType`, `method` (string?, null = first method) | IReadOnlyList of DoseField | Input fields for the method (keys such as output, refDistance, mas, fsd, bsf, exposures, rate, minutes, kar, kap, firp, table, ctdi, length, region, phantom, ap, lat, ga, esd, fraction, fetal); empty for an unknown method. |
| `Calculate` | `examType`, `method`, `inputs` (key to text), optional `typed` (bool) | DoseCalculation | Stored inputs (a saved report, the demo data) are read with `NumberText.TryParseStored`; the worksheet being typed passes `typed: true` and reads with `TryNumber` (WP-07). Parses every non-optional field (skipping `region`): returns a Problem for a missing or non-numeric value. Then runs the method's `DoseCalculator` formula and appends the working lines. Radiography supports an exposure count (whole number >= 1) giving per-exposure and total ESD; fluoroscopy adds an "upper estimate" note; CT gives DLP, optional effective dose (region must be a known factor) and optional SSDE (needs ap, lat and phantom; while typing, a phantom other than exactly 16 or 32 is refused with "CTDI phantom: enter 16 or 32 cm." and only one of AP and lateral with "Enter both AP and lateral to calculate SSDE.", both keeping the DLP results; stored inputs are unchanged, so a stored 16.4 still rounds to 16, WP-70 A04-09); fetal methods give a fetal dose (entered value must be non-negative). `ArgumentOutOfRangeException` from the calculator becomes a Problem (labelled with the field when the parameter name contains the field key) and discards results. Fetal results get a `FetalContext` line. |
| `SsdeRangeFlag` | `effectiveDiameterCm`, `phantomCm` | string? | "outside the fit range (8–45 cm)" (or 6–55 cm) when the diameter is outside `DoseCalculator.SsdeFitRangeCm`; null inside it or for an unknown phantom. Set on the SSDE by `Calculate` (CT); the number is unchanged. |
| `ResultLines` | `results` (name to double?), `calculation` | List of string | "name: F(value)" per non-null result, with " — flag" when `calculation.ResultFlags` has one; the editor passes the calculation's results, the report the stored ones. |
| `FetalContext` | `fetalDoseMgy` | string | Guidance sentence for below / at-or-above 50 mGy. |
| `FirstLine` (private) | `message` | string | First line of an exception message with the "(Parameter ...)" suffix removed. |
| `TryNumber` | `text`, `out value` | bool | The typed-number reader (worksheet typing, QC values): current culture, then the invariant culture (NumberStyles.Float, no thousands separators). |
| `F` | `v` (double) | string | Display format: "0" for zero; >= 100 no decimals, >= 10 one decimal, >= 1 two decimals, below 1 "G3"; current culture. |

## Models/Imaging

| File | Lines |
|---|---|
| [Annotation.cs](#annotationcs) | 201 |
| [ColourLut.cs](#colourlutcs) | 200 |
| [DecodedFrames.cs](#decodedframescs) | 35 |
| [FrameCache.cs](#framecachecs) | 205 |
| [ImageFrame.cs](#imageframecs) | 90 |
| [ImageGeometry.cs](#imagegeometrycs) | 158 |
| [ImageSeries.cs](#imageseriescs) | 98 |
| [ImageSeriesManager.cs](#imageseriesmanagercs) | 571 |
| [ImageSeriesManager.KeyImages.cs](#imageseriesmanagercs) | 149 |
| [ImageText.cs](#imagetextcs) | 168 |
| [ImageTextLayout.cs](#imagetextlayoutcs) | 696 |
| [LineProfile.cs](#lineprofilecs) | 66 |
| [RoiStatistics.cs](#roistatisticscs) | 71 |
| [SavedAnnotationMapper.cs](#savedannotationmappercs) | 50 |
| [SidePanelMode.cs](#sidepanelmodecs) | 39 |
| [WindowLevel.cs](#windowlevelcs) | 80 |
| [WindowPresetManager.cs](#windowpresetmanagercs) | 184 |

### Annotation.cs

`Models/Imaging/Annotation.cs` · 201 lines

The measurement/annotation object drawn on one slice, plus the layout that turns it into drawing primitives. `Annotation` is an `ObservableObject` (CommunityToolkit) holding pixel-space points and the text computed by `Measure`; `OverlayLayout` converts annotations to shapes (shared by the Avalonia screen and SkiaSharp exports) and to label requests. Declares `AnnotationKind` (Distance, Angle, Ellipse, Rectangle, Freehand, Profile, Probe, Text), the overlay records `OverlayPrimitive`, `OverlayLine`, `OverlayEllipse`, `OverlayPolygon`, `OverlayCross`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Annotation` (ctor) | `kind` (AnnotationKind) | - | Creates an annotation of fixed kind with a new Guid `Id` and empty `Points`. |
| State properties | - | - | `Id`, `Kind`, `Points` (List of PixelPoint); observable `Label`, `ValueText`, `DetailText`, `IsSelected`; read-only results `Stats` (RoiStats?), `Profile` (ProfileData?), `Fwhm`, `LabelLines`; settable `Suffix` (mirrored-ROI delta text), `MirrorOf` (Guid?); derived `IsRoi`. |
| `Annotation.OnLabelChanged` (partial) | `value` (string) | void | Only for Text annotations: `ValueText` becomes label plus suffix and `LabelLines` one line (or none when empty). |
| `Annotation.Measure` | `f` (ImageFrame) | void | Clears stats/profile/FWHM/detail, then by kind: Distance (mm if spacing else px), Angle (degrees, mm-aware), ROI shapes (`RoiStatistics.Compute`: mean, SD, area when known, min, max, pixel count in `DetailText`; "No pixels" when null; adds a delta line for a suffix), Profile (`LineProfile.Sample`, FWHM, length in mm or px), Probe (pixel value with units or "Outside the image"), Text (the label). Sets `ValueText` (plus suffix) and `LabelLines`; kinds with too few points yield empty text. Culture-specific number formatting. |
| `Annotation.ClearMeasurement` | - | void | Drops stats, profile, FWHM, value/detail text and label lines. |
| `Annotation.Offset` | `dx`, `dy` (double) | void | Moves every point by the pixel offset. |
| `OverlayPrimitive` and subtypes | `Highlighted` (+ geometry: line A/B, ellipse corners, polygon points/closed, cross centre; `Dashed`) | - | Records describing shapes in image pixel coordinates. |
| `OverlayLayout.Shapes` | `a` (Annotation) | IReadOnlyList of OverlayPrimitive | Shape-only primitives: line for Distance/Profile, two segments for Angle, normalised ellipse bounding box, rectangle polygon, freehand polygon (closed when >= 3 points), cross for Probe; empty without points; mirrored annotations are dashed, selected ones highlighted. |
| `OverlayLayout.LabelRequestFor` | `a`, `toScreen` (function PixelPoint to screen x/y) | LabelRequest? | Null when no points or no label lines; otherwise a request with the bounds of the points in screen space, the name (non-Text kinds with a label), the lines and the selected flag. |

### ColourLut.cs

`Models/Imaging/ColourLut.cs` · 200 lines

Colour lookup tables for greyscale display. `ColourLut` is an immutable record of 256 packed 0xAARRGGBB entries (copy-on-construct; exactly 256 entries or `ArgumentException`). `ColourLuts` holds the built-in set: Grey, Inverted Grey, Hot Iron, PET, Hot Metal Blue, PET 20 Step (the four DICOM standard palettes supplied at runtime through the internal `StandardPalettes` provider), Rainbow, Jet, Cool, Bone. The list is cached only once the standard palettes load; otherwise the Hot Iron formula is used and the next access retries.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ColourLut` (record) | `name`, `argb` (uint[256]) | - | Validates and clones; properties `Name`, `Argb`; const `Size` 256. |
| `ColourLuts.StandardPalettes` (internal static) | - | Func returning IReadOnlyList of ColourLut | Provider set by the Avalonia-side loader. |
| `ColourLuts.All` | - | IReadOnlyList of ColourLut | Under a lock: cached list, or a fresh list built from `TryLoadStandardPalettes` (cached only when the standard palettes loaded). |
| `ColourLuts.ResetAllCache` (internal) | - | void | Clears the cache and the warned-once flag (tests). |
| `ColourLuts.Grey` | - | ColourLut | Default LUT. |
| `ColourLuts.ByName` | `name` (string?) | ColourLut | Case-insensitive match in `All`; null or unknown gives Grey. |
| `BuildList` (private) | `standard` | IReadOnlyList | Grey, Inverted Grey, standard palettes or Hot Iron formula, Rainbow, Jet, Cool, Bone. |
| `TryLoadStandardPalettes` (private) | - | IReadOnlyList? | Calls the provider; null if absent, throwing (exception swallowed), wrong count or names/order differ from Hot Iron, PET, Hot Metal Blue, PET 20 Step. A throw or a mismatch logs one `LogService.Warn` the first time (`WarnOnce`; A04-30); an absent provider does not. |
| `Build` (private) | `name`, `formula` (int to RGB) | ColourLut | Evaluates the formula for i in 0..255, clamps channels, packs opaque ARGB. |
| `Pack` (private) | `channel` (int) | uint | Clamp to 0..255. |
| `GreyRgb`, `InvertedGreyRgb`, `HotIronRgb`, `RainbowRgb`, `JetRgb`, `CoolRgb`, `BoneRgb` (private) | `i` (int 0..255) | (R, G, B) | Integer formulas for each built-in LUT (Rainbow = four 64-step segments blue-cyan-green-yellow-red; Jet = 383 - abs(4i - k) per channel; Cool = (i, 255-i, 255); Bone = piecewise lift). |

### DecodedFrames.cs

`Models/Imaging/DecodedFrames.cs` · 35 lines

Thread-safe holder of the frames of one imported series decoded ahead of viewing (preload after import). Fixed-size array of `ImageFrame?`; written from many threads, read by panes; a missing frame is decoded on demand elsewhere.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DecodedFrames` (ctor) | `frameCount` (int) | - | Allocates the array (negative counts become 0). |
| `Count` | - | int | Number of held frames (volatile read). |
| `Get` | `index` | ImageFrame? | The frame or null (also for out-of-range). |
| `Set` | `index`, `frame` | void | Ignores out-of-range; atomically stores the frame and increments the count when the slot was empty. |
| `Clear` | - | void | Atomically empties every slot, decrementing the count. |

### FrameCache.cs

`Models/Imaging/FrameCache.cs` · 205 lines

Two helpers for the image viewer. `FrameCache` keeps decoded frames of one series within a memory budget (default 40 MB) around the frame being viewed, decoding on the thread pool at most two at a time, with prefetch of neighbours; failures are remembered in `Failures` and return null. `LatestOnly<T>` runs async work so only the latest run counts.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FrameCache` (ctor) | `count`, `load` (index and token to frame), `budgetBytes`, `prefetch` (default 3), `ready` (preloaded-frame lookup, not counted against the budget) | - | Stores configuration. |
| `Count`, `Failures` | - | int, IReadOnlyDictionary of index to message | Frame count; live failure map. |
| `CachedBytes` | - | long | Sum of cached frame sizes under the lock. |
| `GetAsync` | `index`, `ct` | Task of ImageFrame? | Throws `ArgumentOutOfRangeException` for a bad index; records the index as current; returns the cached or preloaded frame, else starts (or joins) a load and awaits it with `ct`; null when it cannot be decoded. |
| `TryGetCached` | `index`, `out frame` | bool | Also sets the current index; returns a cached or preloaded frame without loading. |
| `Prefetch` | `around` | void | For distances 1..prefetch on both sides, starts loads for indices in range that have not failed, are not ready and not cached (fire and forget). |
| `Start` (private) | `index` | Task of ImageFrame? | Under the lock: null when disposed, joins a pending load, or creates one and records it as pending if not already complete. |
| `LoadAsync` (private) | `index` | Task of ImageFrame? | Waits for a slot; returns null if the index is more than `prefetch` from the current one; runs `load` on the thread pool; stores the frame unless disposed and evicts; clears an earlier failure; maps cancellation to null and other exceptions to a `Failures` entry plus null; always removes the pending entry. |
| `Evict` (private) | - | void | While over budget and more than one frame cached, removes the frame farthest from the current index (never the current one). |
| `Dispose` | - | void | Marks disposed, clears frames, cancels the lifetime token and disposes the token source and slot semaphore once pending loads finish. |
| `LatestOnly<T>.Cancel` | - | void | Cancels the running work and invalidates its version without starting new work. |
| `LatestOnly<T>.Run` | `work` (token to Task of T) | Task of (IsCurrent, Value) | Cancels the previous run, starts the work with a new token, and returns its value with `IsCurrent` true only if no newer run or cancel happened. |

### ImageFrame.cs

`Models/Imaging/ImageFrame.cs` · 90 lines

One decoded image frame: `Values` (float, row-major, modality units such as HU), optional `Rgb` colour (colour frames also carry luminance in Values), pixel spacing, patient position and orientation, units, header window, MONOCHROME1 inversion flag. Shared across threads by the frame cache.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ImageFrame` (ctor) | `width`, `height`, `values` | - | Throws `ArgumentException` unless the value count is width x height. |
| State properties | - | - | `Width`, `Height`, `Values`, `Rgb`, `RowSpacingMm`, `ColumnSpacingMm`, `Position`, `Orientation`, `Units`, `HeaderWindowCentre`, `HeaderWindowWidth`, `InvertDisplay`. |
| Derived properties | - | - | `IsColour`, `HasSpacing` (both spacings > 0), `SizeBytes` (floats plus RGB words), `IsIntegerValued` (lazy, true when every value is a whole number within the 16-bit signed range). |
| `ComputeIsIntegerValued` (private) | - | bool | Scans all values. |
| `ValueAt` | `x`, `y` | float | `Values[y * Width + x]` with no bounds check. |
| `Downsample` | `maxSize` (int) | ImageFrame | Nearest-pixel copy no larger than `maxSize` on its long side (or this when already small); keeps RGB, units, inversion and header window but not spacing, position or orientation. |

### ImageGeometry.cs

`Models/Imaging/ImageGeometry.cs` · 158 lines

Pure geometry for image pixels and patient space. `PixelPoint` (readonly record struct X, Y) uses pixel coordinates where pixel centres lie at +0.5. `EdgeLetters` (declared elsewhere) holds left/right/top/bottom orientation letters.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DistanceMm` | `f`, `a`, `b` | double? | Euclidean distance in mm using column and row spacing; null without spacing. |
| `DistancePixels` | `a`, `b` | double | Pixel distance. |
| `AngleDegrees` | `a`, `vertex`, `b`, `f` | double | Angle at the vertex in degrees, scaled by spacing when known; 0 for a zero-length arm. |
| `ToPatient` | `f`, `p` | double[]? | Patient mm of a pixel position from position, orientation and spacing; null if any is missing. |
| `FromPatient` | `f`, `patient` (double[3]) | PixelPoint? | Projects a patient point onto the image plane; null without geometry. |
| `SlicePosition` (two overloads) | `f` or `position`, `orientation` | double? | Position along the plane normal; null without geometry. |
| `Normal` | `o` (double[6]) | double[3] | Row x column cross product. |
| `PositionLabel` | `frame` | string | "x/y/z/pos = value mm" (axis when the normal component > 0.8) or empty. |
| `EdgeLettersOf` | `orientation` (double[]?), `patientOrientation` (string?) | EdgeLetters? | Edge letters from the orientation cosines (L/P/H positive, R/A/F negative, second letter when the second component >= 0.5) or from the "L\F" text; null when unreadable. |
| `AxisLetters`, `AxisLetter`, `Opposite`, `PatientLetters` (private) | vector/axis/letters/text | string? | Helpers for the above. |

### ImageSeries.cs

`Models/Imaging/ImageSeries.cs` · 98 lines

Records for saved image series. `SeriesKinds` (`Test`, `Artifact`, `IsKnown`); `ImageSeries` (one anonymised DICOM series of a unit: ids, uid, kind, scan setting, modality, technique dictionary, device info, counts, size, asset folder, anonymised/blacked-out flags, source UID hash, baseline flags and dates, links to session/issue/QC record, notes, creator, timestamps, `FilesMissing`); `ImageSeriesFile` (id, uid, series id, index, relative path, SHA-256, size, optional frame count); `SavedAnnotation` (id, uid, series id, slice index, kind, geometry JSON, label, window, key-image and report flags, LUT name).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SeriesKinds.IsKnown` | `kind` (string?) | bool | True for Test or Artifact. |
| `ImageSeries.KindText` | - | string | "Artifact record" or "Test series". |
| `ImageSeries.SizeText` | - | string | `FormatSize(SizeBytes)`. |
| `ImageSeries.FormatSize` | `bytes` (long) | string | GB/MB (one decimal), KB (none) or B, current culture. |
| `ImageSeries`, `ImageSeriesFile`, `SavedAnnotation` (records) | see overview | - | Plain data carriers (init-only properties / positional fields). |

### ImageSeriesManager.cs

`Models/Imaging/ImageSeriesManager.cs` · 571 lines; annotations and key images in the partial `ImageSeriesManager.KeyImages.cs` · 149 lines

Static store for saved, anonymised DICOM image series. Owns tables `ImageSeries`, `ImageSeriesFiles` (with FrameCount), `ImageSeriesTests` and `ImageAnnotations` (key images, window, LUT, ShowInReport). Every write requires edit rights and is audited in the same transaction; reads are filtered to the signed-in client's visible sites (and, for a test series, to completed sessions) in memory, with null current user meaning unrestricted. Files are written elsewhere (`SeriesSaver`); this class registers rows, deletes folders and enforces signed-test locks (links and key images need an amendment reason). Baseline rule: one baseline per unit and scan setting, previous ones closed not deleted.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| Constants | - | string | `Entity`, `SignedLinkMessage`, `SignedDeleteMessage`, `OnlyTestSeriesBaseline`, `SignedKeyImageMessage`, `KeyRowInAnnotationsMessage` (KeyImages partial); private `Json` options. |
| `CreateTables` | - | void | Creates the four tables with unique Uid columns, indexes (unit, unit+setting, session, files by series, annotations by series+slice) and adds `ImageSeriesFiles.FrameCount` and `ImageAnnotations.Lut` when missing. |
| `Columns`, `From`, `Row`, `ReadRow` (private) | `r` | Row (series, site id, session status) | SELECT list (joins Units for site and TestSessions for status) and mapper; bad technique JSON becomes an empty dictionary. |
| `Visible` / `IsVisible` (private) | - / `Row`, visible sites | IReadOnlySet? / bool | Visible site ids for the signed-in user (null = all); a row is visible when no restriction, or its site is visible and it is an artifact, unlinked, or linked to a Complete session. |
| `Read` (two private overloads) | `where`, `order`, parameters (optionally a connection) | List of ImageSeries | `ReadVisible`, then sets `FilesMissing`: true when `SeriesFolder` is null (never probed) or that folder does not exist (WP-67). |
| `ReadVisible` (private) | connection, `where`, `order`, parameters | List of ImageSeries | Runs the select and filters by visibility; no folder probe (`FilesMissing` false). |
| `FullFolder`, `FullPath` | `s` (ImageSeries) / `f` (ImageSeriesFile) | string | Absolute path under `GlobalConfig.assetsRoot` from the '/'-separated stored path. |
| `Get`, `ForUnit`, `ForSession`, `ForIssue`, `ForQcRecord` | id | ImageSeries? / List | Visible series by id, or newest first (acquisition date, else created, then id) by unit/session/issue/QC record. |
| `ForQcCheck` | `unitId`, `checkId` | List of ImageSeries | The unit's visible series linked to a record of the QC check, newest first (the QC history, WP-23). |
| `ForUnitsWithoutFileCheck` | `unitIds` | List of ImageSeries | The units' visible series in one read (`UnitID IN (…)`), newest first, without the folder probe (counts; WP-23). Empty, with no query, for no units. |
| `FindBySourceHash` | `unitId`, `hash` | ImageSeries? | Series of the unit saved from the same original UID. |
| `BaselineFor`, `BaselineHistory` | `unitId`, `scanSetting` | ImageSeries? / List | Current baseline; all that have been baselines, latest first. |
| `Files`, `LinkedTests`, `Annotations` | `seriesId` | List | Empty when the series is not visible; otherwise the series' files (by index), linked protocol test ids, or saved annotations (by slice, id). |
| `TotalSizeBytes` | - | long | Sum of all series sizes (unfiltered query). |
| `IdText`, `Blank` (private) | id / value | string / string? | Invariant id text; trim-to-null. |
| `SessionLabel` (private) | `tx`, `sessionId` | string? | "TestType, yyyy-MM-dd" of a session for audit text. |
| `IsSignedSession` (private) | `c`, `sessionId` | bool | Session has a SignedDate. |
| `IsLinkedToSignedSession` (private and public overloads) | `c`/none, `seriesId` | bool | The series' linked session is signed. |
| `Existing` (private) | `c`, `id` | ImageSeries | Visible series or `InvalidOperationException("That image series no longer exists.")`. |
| `Register` | `s`, `files`, `testIds`, `amendmentReason` | int - new id | Edit check; validates kind and scan setting; a signed linked session needs a reason. In one transaction inserts the series (IsBaseline 0), its files and test links, audits Created fields and the session link (Amended when signed), then `MarkBaseline` if requested. |
| `InsertTests` (private) | `tx`, `seriesId`, `sessionId`, `testIds` | void | Inserts distinct non-blank test ids with new Uids. |
| `UpdateDetails` | `id`, `scanSetting`, `description`, `notes`, `amendmentReason` (string?, default null) | void | Edit check; renaming the scan setting of a series linked to a signed test needs `amendmentReason` (else InvalidOperationException `SignedScanSettingMessage`) and writes an Amended row (field ScanSetting, the reason); updates and audits changes; a baseline moved to another scan setting closes the other baselines of that setting. |
| `LinkSession` | `id`, `sessionId` (int?), `testIds`, `amendmentReason` | void | Relinks the series; needs a reason when the old or new session is signed; replaces its test links and audits (Amended plus TestSession and Tests changes). |
| `LinkIssue`, `LinkQcRecord` | `id`, `issueId` / `recordId` (int?) | void | Via `LinkColumn`. |
| `LinkColumn` (private) | `id`, `column`, `field`, `value` | void | Updates `TestIssueID` or `QcRecordID` and audits the change. |
| `SetBaseline` | `id`, `now` | void | Test series only (`InvalidOperationException` otherwise); no-op if already baseline; `MarkBaseline` in a transaction. |
| `MarkBaseline` (private) | `tx`, `s`, `now` | void | Closes other baselines, sets IsBaseline/BaselineSince, clears BaselineUntil, audits Baseline No to Yes. |
| `CloseOtherBaselines` (private) | `tx`, `unitId`, `scanSetting`, `exceptId`, `now` | void | Finds other baselines of the unit and setting, sets IsBaseline 0 and BaselineUntil, audits each. |
| `Delete` | `id` | void | Edit check; refused for a series of a signed session; deletes rows and audits Deleted (unit serial, kind, setting, count), then deletes the series folder (IO errors are logged) when `DeletableFolder` allows it; otherwise the folder is left with a warning. |
| `DeletableFolder` (internal) | `s` (ImageSeries) | `string?` | `SeriesFolder(s)`: the folder `Delete` may remove. |
| `SeriesFolder` | `s` (ImageSeries) | `string?` | The series' own folder: no "..", ".", rooted, backslash or colon segment in the stored folder, exactly Images/<UnitId>/<Uid> of the row (what `SeriesSaver` writes) and strictly inside `assetPath_Images`; else null. Checked by the start-up recovery of an interrupted save (A15-22), before deleting, writing a phantom analysis into and zipping from a series folder, and before every read of one: `DicomViewerViewModel.OpenSavedAsync`, the phantom analysis baseline scan, `ReportImages.ForSessionAsync`, `FilesMissing` (WP-66, WP-67). |
| `WithUids` (internal) | `uids` (IReadOnlyList<string>) | List of ImageSeries | The series with these Uids, read without the site filter or the missing-files probe, in batches of 500 parameters (start-up recovery of the folders in Images/.staging, before sign-in) |
| `DeleteRows` (private) | `tx`, `id` | void | Deletes files, test links, annotations and the series row. |
| `DeleteFolder` (private) | `folder` | void | Recursive directory delete; logs IO/permission errors. |
| `DeleteForSeries` (internal) | `id` | void | Removes a series' rows after an incomplete save and audits "Save did not complete". |
| `DeleteForUnit` (internal) | `tx`, `unitId`, `afterCommit` | void | Deletes every series row of a unit with audit and queues deletion of the unit's image folder for after commit. |
| `UnlinkSession` (internal) | `tx`, `sessionId` | void | Before a session is deleted: nulls the series' session, deletes their test links for that session and audits TestSession old label to nothing. |
| `SaveAnnotations` | `seriesId`, `sliceIndex`, `annotations` | void | The viewer's measurement autosave. Edit check; refuses any row marked as a key image (`ArgumentException`, `KeyRowInAnnotationsMessage`); in one transaction replaces only the slice's non-key rows (new Uid when missing), leaving its stored key image (and its id) in place; allowed on a signed series; not audited (working notes). |
| `SetKeyImage` | `seriesId`, `sliceIndex`, `key` (SavedAnnotation?, null clears) | void | The only writer of key images. Edit check; `ArgumentException` for a row not marked as a key image; reads the slice's key rows and the signed state inside the write's transaction; no-op when the oldest stored key row already matches (Show in report, window, LUT, geometry) and the slice has no duplicate key rows; otherwise refused on a series linked to a signed test (`SignedKeyImageMessage`, nothing written, duplicates left); inserts, or updates the oldest key row in place (row id and Uid kept) and deletes duplicates (one `KeyImage` "Slice n: duplicate removed" entry), or deletes every key row of the slice; in the same transaction it audits under `ImageSeries` each field that changed: `KeyImage` ("Slice n" added/removed), `ShowInReport`, `KeyImageWindow` ("Slice n: C c, W w"), `KeyImageLut` (name, Grey when none), `KeyImageGeometry`. Grey LUT stored as null. |
| `KeyFields` (private record), `StoredLut`, `InsertAnnotation` (private) | - | - | A key image's audited fields and their audit text; LUT name as stored (null for Grey); the shared `ImageAnnotations` insert. |
| `SetShowInReport` | `annotationId`, `show`, `amendmentReason` | void | Updates ShowInReport on a key image; throws if the key image is gone; no-op when unchanged; a signed linked session needs a reason; audits Amended and ShowInReport. The one key-image change allowed on a signed test. |

### ImageText.cs

`Models/Imaging/ImageText.cs` · 168 lines

Plain data types for the image text overlay (corner text, orientation letters, scale bar, colour bar, measurement labels). Laid out by `ImageTextLayout`; drawn on screen by Avalonia and in exports by SkiaSharp. All are records/structs with no behaviour except where listed.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LabelLine` (record) | `Caption`, `Value` | - | One caption and value pair of a measurement label. |
| `EdgeLetters` (record) | `Left`, `Right`, `Top`, `Bottom` | - | Orientation letters at the pane edges. |
| `TextRect` (readonly record struct) | `X`, `Y`, `Width`, `Height` | - | Rectangle in pane coordinates; `Right`, `Bottom` derived. |
| `TextRect.Intersects` | `o` (TextRect) | bool | True when the rectangles overlap (touching edges do not). |
| `TextAccent` (enum) | - | - | `None`, `Measurement`, `Selection`. |
| `TextRun`, `TextBlockPlan`, `LeaderPlan`, `ScaleBarPlan`, `LabelRequest` (records) | text/position/font; box, runs, accent; line ends and accent; x1/x2/y/tick/length mm; shape bounds, name, lines, selected | - | Layout inputs and outputs. |
| `MeasureText` (delegate) | `text`, `fontSize`, `semibold` | (Width, Height) | Text measurer supplied by the renderer. |
| `ImageTextContent` (record) | - | - | State properties: Title, StudyDate, Markers, SliceCounter, WidestSliceCounter, Position, Technique, Window, PresetName, Zoom, Letters, MmPerPixel, ShowText (default true), ColourBarLut, ColourBarTop, ColourBarBottom. |
| `ImageTextContent.WithColourBar` | `lut` (ColourLut?), `window` (WindowLevel), `colourFrame` (bool) | ImageTextContent | Copy with the colour bar cleared (colour frame, null or Grey LUT) or set with the window's top (centre + width/2) and bottom labels (current culture, no decimals). |
| `ColourBarPlan` (record) | `Strip`, `Lut`, `TopLabel`, `BottomLabel` | - | Colour bar; `FirstRow` (rounded strip Y) and `RowCount` (at least 2) derived. |
| `ColourBarPlan.ColourAtRow` | `row` (int, 0 = top) | uint ARGB | LUT entry for the row, top row = highest entry (255), bottom = 0. |
| `ImageTextPlan` (record) | - | - | State properties: TopLeft, TopRight, BottomLeft, BottomRight, Letters, ScaleBar, ScaleBarLabel, ColourBar, Labels (one per request, null where none), Leaders; static `Empty`. |

### ImageTextLayout.cs

`Models/Imaging/ImageTextLayout.cs` · 696 lines

The single pure layout of image text, shared by the screen (`DicomImageCanvas`) and PNG export (`ImageRenderer`). `Arrange` takes the text content, the measurement labels, the pane size and a text measurer, and returns positioned blocks that do not overlap. Top corners stack downward and bottom corners upward from the edges; right corners are right-aligned. In narrow panes it degrades in a fixed order (technique lines from the end, preset name, scale bar; title trimming, study date, second lines), loops at most 64 steps, drops orientation letters that would hit a corner block, leaves out the colour bar when it would cover something, and places each measurement label right of its shape, else below, above, left, else clamps and nudges it, adding a leader line when it is not right of the shape. A tiny pane (under 200 x 140 units) shows only title, slice counter, letters and scale-free content, and no measurement labels. All sizes scale by `unit`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ImageTextLayout.ReferenceTextSize` | - | const double 12 | Plain text size at unit 1; the screen unit is the theme caption size divided by this. |
| `ImageTextLayout.Arrange` | `content`, `labels` (LabelRequest list), `width`, `height` (pane), `pixelsPerImagePixel`, `unit`, `measure` (MeasureText) | ImageTextPlan | Returns `ImageTextPlan.Empty` for null content, `ShowText` false or a non-positive size; non-positive unit becomes 1; otherwise runs a `Pass`. |
| `ImageTextLayout.ScaleBarLengthMm` | `paneWidth`, `pixelsPerMm`, `unit` | double? | The largest of 1, 2, 5, 10, 20, 50, 100, 200, 500 mm whose bar is at most 25% of the pane width; null when none or shorter than 40 units. |
| `Line`, `Corners` (private structs) | text/size/semibold/width/height; four corner blocks | - | Internal layout records. |
| `State` (private class) | - | - | Degradation state: TitleMax, SecondMax, TechCap, TechActual, ShowPreset, ShowDate, ShowScale, Tiny. |
| `LabelRow` (private class) | - | - | One caption/value row of a measurement label with measured widths and height. |
| `Pass` (private class) ctor | `content`, `width`, `height`, `ppip`, `unit`, `measure` | - | Wraps the measurer in a per-pass dictionary cache and precomputes scaled inset, gap, padding and font sizes. |
| `Pass.Run` | `labels` | ImageTextPlan | Builds the scale bar, lays out the corners, applies the conflict-resolution loop, then colour bar, letters, scale bar (as obstacles) and each measurement label (null in a tiny pane). |
| `Pass.AddBox` (static) | `list`, `b` | void | Adds a block's box to the obstacle list when present. |
| `Pass.MakeLine` | `text`, `size`, `semi` | Line | Measures one line. |
| `Pass.Trim` | `text`, `size`, `semi`, `maxW` | string | Binary search for the longest prefix plus an ellipsis that fits `maxW`. |
| `Pass.LayoutCorners` | - | Corners | Builds all four corner blocks. |
| `Pass.BuildTopLeft` | - | TextBlockPlan? | Title (semibold 13, trimmed to `TitleMax`) and, unless tiny, the second lines (trimmed to `SecondMax`). |
| `Pass.SecondLines` | - | List of string | Study date (while shown) then each non-empty marker. |
| `Pass.BuildTopRight` | - | TextBlockPlan? | Slice counter and (not tiny) position, with minimum width from the widest slice counter so the text does not jump. |
| `Pass.BuildBottomLeft` | - | TextBlockPlan? | Technique lines, one per line (limited by `TechCap`, max width 45% of the pane and left of the scale bar); lines too wide are skipped; records `TechActual`. Null when tiny or none. |
| `Pass.BuildBottomRight` | - | TextBlockPlan? | Window line, preset name (while shown) and zoom; null when tiny. |
| `Pass.BuildCorner` | `lines`, `right`, `bottom`, `minTextWidth` | TextBlockPlan? | Trims over-wide lines, sizes the box with padding, aligns left or right, anchors at the top or bottom inset and emits runs. |
| `Pass.TopConflict`, `BottomConflict`, `VerticalConflict`, `Overlaps` (two overloads) | corners / blocks / rect | bool | Overlap tests between corner blocks, the scale rectangle and corners. |
| `Pass.LetterConflict`, `EdgeLetterHits` | corners, side / letter, edge, corner | bool | Whether a left/right orientation letter, centred on its edge, would sit on a corner block. |
| `Pass.ApplyBottom` | `c`, `allowScale` | bool | One bottom-row degradation step: drop the last technique line, then the preset name, then (if allowed) the scale bar. |
| `Pass.ApplyTop` | `c` | bool | One top-row step: trim the title (not below the minimum width unless the counter leaves less), drop the date, then trim the second lines. |
| `Pass.BuildScale` | - | void | Computes the scale bar (centred at the bottom, 12-unit tick, label "n mm" above it) and its covering rectangle; skipped when tiny or no pixel spacing. |
| `Pass.BuildColourBar`, local `Label` | `c` / `text`, `top` | ColourBarPlan? / TextBlockPlan | Strip at the right edge, half the height, centred, with top and bottom value labels; null when tiny, Grey, off-pane or overlapping a corner or the scale bar. |
| `Pass.BarArea` (static) | `p` | TextRect | Rectangle covering strip and labels. |
| `Pass.LetterBlock` | `s`, `edge` (0 left, 1 right, 2 top, 3 bottom), `c` | TextBlockPlan? | Semibold letter centred on its edge (right letter left of the colour bar, bottom letter above the scale label); null when it overlaps a corner block. |
| `Pass.BuildLetters` | `c` | IReadOnlyList of TextBlockPlan | The letters that fit. |
| `Pass.Fits`, `HitsAny` | rect, obstacles | bool | Inside the pane inset and not intersecting any obstacle. |
| `Pass.BuildLabel` | `req`, `obstacles`, `leaders` | TextBlockPlan? | Null when the shape is off-pane or has no rows. Builds name and caption/value rows (only the first line in a compact pane), trims captions and values to fit, tries four positions, else clamps and pushes clear of up to 8 obstacles; adds a leader when moved; adds its box to the obstacles. |
| `Pass.ClampInside` | `x`, `y`, `bw`, `bh` | TextRect | Keeps a label box inside the pane inset. |
| `Pass.MeasureRows`, `CapColumn`, `Widest` | rows | void / double | Measure rows; widest caption; widest row width. |
| `Pass.Leader`, `Nearest` | label, shape, accent / intervals | LeaderPlan / void | Leader endpoints on the nearest edges (or the overlap midpoint) of label and shape. |

### LineProfile.cs

`Models/Imaging/LineProfile.cs` · 66 lines

Line profile sampling and full width at half maximum. `ProfileData` (distances, values, `DistancesInMm`) is the result record; `LineProfile` is static.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ProfileData` (record) | `Distances`, `Values` (lists of double), `DistancesInMm` (bool) | - | Samples along a line with the distance of each from the start (mm with spacing, else pixels). |
| `LineProfile.Sample` | `f` (ImageFrame), `a`, `b` (PixelPoint) | ProfileData | Samples every half pixel (at least 2 points) by bilinear interpolation; distances scaled to the line's length in mm or pixels. |
| `LineProfile.Fwhm` | `p` (ProfileData) | double? | Null with fewer than 3 samples, a flat profile, or when the above-half region touches either end; otherwise the linearly interpolated crossing distance of the last above-half sample minus the first (half = midway between min and max). |
| `LineProfile.Cross` (private) | `d0`, `v0`, `d1`, `v1`, `level` | double | Distance where the segment crosses the level (d0 for equal values). |
| `LineProfile.Bilinear` (internal) | `f`, `x`, `y` (pixel coordinates, centres at +0.5) | double | Bilinear value with positions clamped to the image. |

### RoiStatistics.cs

`Models/Imaging/RoiStatistics.cs` · 71 lines

ROI statistics. `RoiShape` (Ellipse, Rectangle, Freehand), `RoiStats` (mean, sample SD, min, max, pixel count, area in mm2 when spacing is known) and static `RoiStatistics`. A pixel counts when its centre (x + 0.5, y + 0.5) is inside the shape.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `RoiShape` (enum), `RoiStats` (record) | - | - | Shape kinds; Mean, StandardDeviation, Min, Max, PixelCount, AreaMm2. |
| `RoiStatistics.Compute` | `f`, `shape`, `points` (two bounding-box corners, or polygon vertices for freehand) | RoiStats? | Null with too few points (2, or 3 for freehand) or no pixels inside. Single pass with Welford's mean and variance over the bounding box clipped to the image; area = pixel count x row x column spacing. |
| `RoiStatistics.EllipseTest` (private) | `minX`, `maxX`, `minY`, `maxY` | Func of (x, y) to bool | Inside-ellipse predicate; always false for a degenerate box. |
| `RoiStatistics.InPolygon` (private) | `poly`, `x`, `y` | bool | Even-odd ray-casting test. |

### SavedAnnotationMapper.cs

`Models/Imaging/SavedAnnotationMapper.cs` · 50 lines

Converts between viewer `Annotation`s and stored `SavedAnnotation` rows (table `ImageAnnotations`). Geometry JSON holds the kind and pixel points (camelCase).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `KeyImageKind` | - | const string "KeyImage" | Kind of a key-image row. |
| `Geometry` (private record) | `Kind`, `Points` (double[][]) | - | JSON shape. |
| `SavedAnnotationMapper.ToSaved` | `seriesId`, `sliceIndex`, `a` (Annotation) | SavedAnnotation | Row with id 0, empty uid, serialised geometry, the label, no window, not a key image. |
| `SavedAnnotationMapper.FromSaved` | `s` (SavedAnnotation) | Annotation? | Null for key images, unparsable kind or JSON, or no usable points (entries with fewer than 2 numbers are skipped); otherwise a new annotation with points and label. |
| `SavedAnnotationMapper.KeyImage` | `seriesId`, `sliceIndex`, `window`, `showInReport`, `lut` | SavedAnnotation | Key-image row with "{}" geometry, label "Key image", window centre and width, and the LUT name (null for Grey or none). |

### SidePanelMode.cs

`Models/Imaging/SidePanelMode.cs` · 39 lines

Viewer side-panel enums and width rule. `SidePanelMode` (Docked, Expanded, PoppedOut), `SidePanelTab` (Series, Measurements, Profile, Header) and `SidePanelLayout`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SidePanelMode`, `SidePanelTab` (enums) | - | - | Panel placement and tab order. |
| `SidePanelLayout.Docked`, `MinPanes`, `ExpandedShare` | - | const double 580, 480, 0.45 | Docked width, minimum pane width, share taken when expanded. |
| `SidePanelLayout.ExpandedWidth` | `available` (double) | double | `max(Docked, min(available x 0.45, available - 480))`. |

### WindowLevel.cs

`Models/Imaging/WindowLevel.cs` · 80 lines

Window/level mapping and presets. `WindowLevel` (readonly record struct of centre and width, width at least 1 via the constructor), `WindowPreset` (name, value, `IsCustom`) and static `WindowPresets` (built-in CT presets).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `WindowLevel` (ctor) | `centre`, `width` | - | Stores centre and `max(1, width)`. |
| `WindowLevel.Map` | `value` (float) | byte | DICOM linear window function (PS3.3 C.11.2.1.2.1): 0 at or below c - 0.5 - (w-1)/2, 255 above c - 0.5 + (w-1)/2, rounded linear ramp between. |
| `WindowLevel.Default` | `frame` | WindowLevel | The frame's header window when positive width, else the 1st to 99th percentile of the values (centre = midpoint, width = spread). |
| `WindowLevel.Percentiles` (internal) | `values` (float[]), `low`, `high` | (Low, High) | Nearest-rank percentiles of a stride sample of at most about 65536 values; (0, 1) for empty input. |
| `WindowLevel.ToString` | - | string | "W width L centre" (no decimals, current culture). |
| `WindowPreset` (record) | `Name`, `Value`, `IsCustom` | - | A preset; `ValueText` is "W w . L c" (up to 2 decimals, invariant culture). |
| `WindowPresets.For` | `modality` (string) | IReadOnlyList of WindowPreset | CT presets (Soft tissue 40/400, Lung -600/1500, Bone 400/2000, Brain 40/80, ACR phantom 0/400, ACR low contrast 100/100); empty for other modalities. |

### WindowPresetManager.cs

`Models/Imaging/WindowPresetManager.cs` · 184 lines

Owner of the `WindowLevelPresets` table (UserID, Modality, Name, Centre, Width, CreatedAt; unique per user, modality and name, case-insensitive). Custom presets are the signed-in account's own display preference: no edit-rights check and no audit, every query filtered by `GlobalConfig.currentUser`. The account's rows are cached by modality and reloaded when the account or database changes or after `Reload`. A static `Changed` event is raised after a save or delete.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| Constants | - | - | `Table`, `MaxNameLength` (40) and the message strings. |
| `CreateTables` | - | void | Creates the table and the unique index. |
| `All` | `modality` | IReadOnlyList of WindowPreset | Built-in presets followed by the account's custom presets for the modality. |
| `Custom` | `modality` | IReadOnlyList of WindowPreset | The account's custom presets (none when nobody is signed in). |
| `Save` | `modality`, `name`, `value` (WindowLevel) | string? | Returns a refusal message (not signed in, empty or over-long name, name already used by a built-in or custom preset, case-insensitive) or inserts, reloads the cache, raises `Changed` and returns null. A SQLITE_CONSTRAINT error reloads and returns the duplicate message. |
| `Delete` | `modality`, `name` | void | Deletes the account's preset by name (case-insensitive); reloads and raises `Changed` only if a row was removed. |
| `ForgetUser` | `transaction`, `userId` | void | Deletes an account's presets in the account-deletion transaction; ignores a missing table. |
| `Reload` | - | void | Marks the cache stale. |
| `CurrentUserId`, `Key` (private) | - / `modality` | int? / string | Signed-in user id; upper-cased trimmed modality. |
| `Cache` (private) | - | Dictionary | Returns the cached presets, reloading (under a lock) for a new user or database. |
| `Load` (private) | `userId` | Dictionary | Reads the user's rows by ID order into per-modality lists; a missing table gives an empty set. |

## Models/Qc

| File | Lines |
|---|---|
| [QcDayGrid.cs](#qcdaygridcs) | 180 |
| [QcTrend.cs](#qctrendcs) | 106 |
| [QcStanding.cs](#qcstandingcs) | 71 |
| [QcWorkingDays.cs](#qcworkingdayscs) | 58 |
| [QualityControl.cs](#qualitycontrolcs) | 446 |

### QcDayGrid.cs

`Models/Qc/QcDayGrid.cs` · 180 lines

Pure builder for the QC page's day grid. Declares `QcMark`, `QcDayCell` and static `QcDayGrid`. The grid is whole Monday-to-Sunday weeks ending with this week (14 days all-units view, 28 days single-unit view). Daily checks get one cell per day; weekly checks one 7-column cell per week. Only yesterday (daily) or last week (weekly) can be "Missed", and only when the check's overall state is Missed; older gaps are "No record".

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `QcMark` (enum) | - | - | `Pass`, `Fail`, `Recorded`, `Missed`, `Due`, `NoRecord`, `Future`, `NotWorkingDay` (a past or today's day that is not one of a daily check's working days and has no record: drawn empty, tooltip "Not a working day"; D128). |
| `QcDayCell` (record) | `Column`, `Span`, `Day`, `Mark`, `Record?`, `ToolTip`, `Caption?` | - | One cell; `HasRecord` is true when a record is shown; `IsOffDay` (init) marks a day that is not one of the daily check's working days (`QcDayStrip` shades it). |
| `QcDayGrid.TwoWeeks`, `FourWeeks` | - | const int 14 / 28 | Grid day counts. |
| `Weeks` | `dayCount` | int | `max(1, dayCount / 7)`. |
| `FirstDay` | `today`, `dayCount` | DateTime | Monday of this week minus the earlier weeks shown. |
| `Days` | `today`, `dayCount` | IReadOnlyList of DateTime | Every day of the grid, Monday first. |
| `WeekTitle` | `weekStart`, `today` | string | "This week", "Last week" or "n weeks ago" followed by "from yyyy-MM-dd". |
| `MarkOf` | `record` | QcMark | Pass, Fail, or Recorded for any other status. |
| `ValueText` | `value` (double?) | string | Current-culture value or an em dash. |
| `Cells` | `check`, `state` (QcDueState), `records` (any checks), `today`, `dayCount` | IReadOnlyList of QcDayCell | Filters records to the check (latest per day or week wins, ordered by Performed then Id) and emits record, Future, Due, Missed or NoRecord cells with tooltips; weekly cells carry a caption. |
| `RecordCell` (private) | `column`, `span`, `record`, `check`, `caption` | QcDayCell | Builds a record cell with tooltip "day . value units . status". |
| `StateText` | `check`, `state`, `outOfLimit` | string | Status line, e.g. "Done today", "Out of limit this week", "Missed last working day", "Due this week", "Not due today" (`QcDueState.NotDue`). |

### QcTrend.cs

`Models/Qc/QcTrend.cs` · 106 lines

Pure maths of the QC trend chart: which records are plotted, value scale, and pixel layout. Declares `QcTrendScale`, `QcTrendArea`, `QcTrendPoint`, `QcTrendLimit`, `QcTrendTick`, `QcTrendLayout` and static `QcTrend` (`MaxPoints` 30, `Padding` 0.14).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `QcTrendScale` (record) | `Min`, `Max`, `Ticks`, `Decimals` | - | Value range; `Format(value)` prints with the scale's decimals in the current culture. |
| `QcTrendArea` (readonly record struct) | `Left`, `Top`, `Right`, `Bottom` | - | Plot rectangle; `Width` and `Height` clamp at 0. |
| `QcTrendPoint` (record) | `Record`, `X`, `Y` | - | Plotted point; `IsFail` when the record status is Fail. |
| `QcTrendLimit`, `QcTrendTick`, `QcTrendLayout` (records) | label/value/Y, text/Y, points + limits + ticks + band + selected X + first/last day text | - | Pixel-space output of `Layout`. |
| `QcTrend.Points` | `records` | IReadOnlyList of QcRecord | Records with a value, oldest first (Performed, Id), last 30. |
| `QcTrend.Scale` | `points`, `low`, `high` (limits) | QcTrendScale? | Null when no points. Range covers values and limits; a zero-width range is widened by 1 each side; adds 14% padding; ticks at min, middle, max of the unpadded range; 1 decimal when range < 3, else 0. |
| `QcTrend.Y` | `scale`, `area`, `value` | double | Pixel height of the value (top = scale max). |
| `QcTrend.Layout` | `points`, `scale`, `low`, `high`, `selectedDay`, `area` | QcTrendLayout | X follows the date (first point at left, last at right; one point at left); builds points, upper/lower limit lines with labels, tick lines, the limit band (only when both limits), the selected-day X (only within the plotted dates) and the first/last day text. |
| `X` (local function) | `day` | double | Horizontal position for a date. |

### QcWorkingDays.cs

`Models/Qc/QcWorkingDays.cs` · 58 lines

The working days of a daily QC check as a seven-day bit mask (D128): Monday 1, Tuesday 2, Wednesday 4, Thursday 8, Friday 16, Saturday 32, Sunday 64.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `MondayToFriday`, `EveryDay` | - | const int | 31 and 127. |
| `Week` | - | IReadOnlyList of DayOfWeek | Monday to Sunday, in mask order. |
| `Bit`, `Includes`, `Of` | day / mask, day / days | int / bool / int | A day's bit, whether a mask has it, the mask of a set of days. |
| `ShortName` | `day` | string | "Mon" … "Sun" (editor toggles, audit text). |
| `Text` | `mask` | string | "Monday to Friday", "Every day", "None" or the short names ("Mon, Wed, Sat"); the audit form. |
| `PreviousWorkingDay` | `mask`, `day` | DateTime? | The last day in the mask before `day`, at most 7 days back; null for an empty mask. |

### QcStanding.cs

`Models/Qc/QcStanding.cs` · 71 lines

The due, missed and out-of-limit rules of QC checks in pure functions (WP-23, A04-11; WP-34b, A04-12, Q18), used by `QualityControl.DueFor`, `QualityControl.Summary` (the Dashboard), the QC page's site read (`QualityControl.StandingFor`, `QualityControlViewModel.ReadUnits`'s per-unit counts) and its day grid and checklist.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `QcStanding.WindowStart` | `today` | DateTime | Last week's Monday: the first day the rules look at. |
| `QcStanding.Evaluate` | `check`, `recordedDays` (days of the check's records), `today` | QcDueState | Weekly: Done if a record falls this week; Missed if last week (from the check's first week) has none. Daily: Done if today has one; Missed if the previous working day (`QualityControl.PreviousDay`) has none. Missed wins over Done; otherwise Due on a working day and NotDue on any other day. |
| `QcStanding.LatestInPeriodFailed` | `check`, `records` (any checks), `today` | bool | True when the check's latest record (by Performed, then Id) of its current period (today; this Monday-to-Sunday week for a weekly check) is Fail. Was `QcDayGrid.IsOutOfLimit`. |
| `QcStanding.IsOutOfLimit` | `item` (QcDueItem), `records`, `today` | bool | Q18's one rule: `item.State` is Done and `LatestInPeriodFailed`. A missed check is not out of limit (missed wins); retired checks have no item. |

### QualityControl.cs

`Models/Qc/QualityControl.cs` · 446 lines

Daily and weekly QC checklists per unit. Declares `QcCheck`, `QcRecord`, `QcDueState`, `QcDueItem` and static `QualityControl`, which owns tables `QcChecks` (UnitID, Frequency, Name, LowLimit, HighLimit, Units, CreatedDate, Active, WorkingDays) and `QcRecords` (CheckID, UnitID, PerformedDate yyyy-MM-dd, PerformedBy, ResultValue, Status, Notes) with indexes. Writes need edit rights and are audited ("QcCheck", "QcRecord"). Weeks run Monday to Sunday.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `QcCheck` (class) | - | - | State properties: Id, UnitId, Frequency (Daily/Weekly), Name, LowLimit, HighLimit, Units, CreatedDate, Active, WorkingDays (`QcWorkingDays` mask, Monday to Friday by default). `HasLimits` and `LimitText` ("a to b units", "at least", "at most", "not judged") are derived; `StoredWorkingDays` (the mask for a daily check, 127 for a weekly one) and `IsWorkingDay(day)`. |
| `QcRecord` (record) | `Id`, `CheckId`, `UnitId`, `Performed`, `PerformedBy`, `Value`, `Status`, `Notes` | - | One performed check. |
| `QcDueState` (enum), `QcDueItem` (record) | `Due`, `Done`, `Missed`, `NotDue`; `Check`, `State`, `LastPerformed` | - | A check's standing; `NotDue`: today is not one of a daily check's working days and nothing was missed (D128). |
| `QcCheck.Copy` | - | QcCheck | A copy with the same values (the QC page's checklist rows get copies of the site read's checks). |
| `QcUnitsStanding` (record) | `Items` (unit id to its List of QcDueItem), `Records` | - | What `StandingFor` read. |
| `QualityControl.Pass/Fail/Recorded` | - | const string | Status values. |
| `CreateTables` | - | void | Creates both tables and indexes on UnitID and (CheckID, PerformedDate). Upgrade: adds `WorkingDays INTEGER NOT NULL DEFAULT 127` when missing and, in the same transaction, sets daily checks to 31 (D128). |
| `ReadCheck`, `ReadRecord` (private) | `r` | QcCheck / QcRecord | Row mappers with defaults. A daily check whose stored mask has no day reads as Monday to Friday, a weekly one as every day (`ReadWorkingDays`). |
| `StandardChecks` | `modality` (string?) | IReadOnlyList of QcCheck | Starter checklist per modality (CT, mammography, MRI, NM gamma camera, NM PET) with limits where ACR sets one; empty otherwise. |
| `C` (local function) | `frequency`, `name`, `low`, `high`, `units` | QcCheck | Check factory inside StandardChecks. |
| `Problem` | `check` | string? | Name required, frequency Daily/Weekly, low <= high, a daily check has at least one working day (`NoWorkingDays`). |
| `AddCheck` | `check` | int - new id | Edit check, validation (`ArgumentException`), insert with CreatedDate, audit Created/Name, commit; sets `check.Id`. |
| `AddChecks` | `checks` | void | The same for a list in ONE transaction (the standard checks): all stored or none; validates every check first; sets each `check.Id` after the commit. |
| `UpdateCheck` | `check` | void | Edit check, requires saved id and existing row (`InvalidOperationException`); updates frequency, name, limits, units and working days, and audits Name, Frequency, LowLimit, HighLimit (round-trip invariant text), Units and WorkingDays (as `QcWorkingDays.Text`) changes. |
| `DeleteForUnit` (internal) | `transaction`, `unitId` | void | Inside the unit's deletion: a Deleted row per QC record (field Value) and per check (field Name), then deletes both. |
| `Retire` | `checkId` | void | Sets Active = 0 and audits Active Yes to No; records stay. |
| `ChecksFor` | `unitId`, `includeRetired` | List of QcCheck | Unit's checks, daily first then by name. |
| `Evaluate` | `check`, `value` (double?) | string | Recorded when no limits or no value; Pass when within inclusive limits; else Fail. |
| `Record` | `checkId`, `performed`, `value`, `performedBy`, `notes` | QcRecord | Edit check; loads the check (throws if missing); status from `Evaluate`; performer defaults to the current user; inserts the date as yyyy-MM-dd; audits Created/Value; returns the new record. |
| `StartOfWeek` | `day` | DateTime | Monday of the week containing the date. |
| `DueFor` | `unitId`, `today` | List of QcDueItem | The unit's entry of `StandingFor` without the unit's own records (three queries): each active check's state from `QcStanding.Evaluate` and its last performed day. |
| `StandingFor` | `unitIds`, `today`, `recordsFrom`, `withUnitRecords` (default true; false reads only the checks' records, through the check index) | QcUnitsStanding | Three queries whatever the number of units (WP-23): the units' active checks (by unit, then `ChecksFor`'s order), every record of those units or their checks from `recordsFrom` (or `QcStanding.WindowStart` when earlier) with no upper bound, and `MAX(PerformedDate)` per active check; states from `QcStanding.Evaluate`. No query for no units. |
| `PreviousDay` | `check`, `day` | DateTime? | The daily check's last working day before `day`, or null when that is before the check was added. |
| `Summary` | `today` | (Due, Missed, OutOfLimit) | Dashboard counts from two queries (active checks; records since last week's Monday), with `QcStanding.Evaluate` (NotDue counts as neither). OutOfLimit counts the active checks for which `QcStanding.IsOutOfLimit` holds (Q18, WP-34b; until then every Fail record from this Monday, retired checks included). |
| `History` | `checkId` | List of QcRecord | All records of a check, oldest first. |
| `RecordsForSite` | `siteId`, `fromInclusive`, `toExclusive` | List of QcRecord | All records of the site's units in the date range, oldest first, in one read. |
| `OutOfLimit` | `unitId`, `since` | List of QcRecord | Fail records for the unit since the day, newest first. |

## Models/Reporting

| File | Lines |
|---|---|
| [BlockCatalogue.cs](#blockcataloguecs) | 137 |
| [BlockCatalogue.Entries.cs](#blockcatalogueentriescs) | 160 |
| [BlockPresets.cs](#blockpresetscs) | 118 |
| [BlockSummaries.cs](#blocksummariescs) | 207 |
| [BlockTargets.cs](#blocktargetscs) | 79 |
| [BodySheets.cs](#bodysheetscs) | 44 |
| [LayoutEditor.cs](#layouteditorcs) | 441 |
| [LayoutJson.cs](#layoutjsoncs) | 442 |
| [PropertyRules.cs](#propertyrulescs) | 160 |
| [ReportLayout.cs](#reportlayoutcs) | 139 |
| [ReportTemplateManager.cs](#reporttemplatemanagercs) | 611 |
| [ReportTokenNames.cs](#reporttokennamescs) | 75 |
| [TemplateDiff.cs](#templatediffcs) | 269 |
| [TemplateExchange.cs](#templateexchangecs) | 353 |
| [TemplateValidator.cs](#templatevalidatorcs) | 263 |

### BlockCatalogue.cs

`Models/Reporting/BlockCatalogue.cs` · 137 lines

Declares the catalogue vocabulary and the lookup. `BlockPlacement` is a flags enum of where a block type may go; `PropertyKind` names the editor a property needs; `PropertyDescription` and `BlockDescription` are the records the entries are made of. `BlockCatalogue` holds a lazily built, immutable list (thread-safe `Lazy`) filled by `AddEntries` in `BlockCatalogue.Entries.cs`. Used by the layout editor, JSON reader, validator, summaries, presets and `ReportBlock` defaults.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BlockPlacement` (enum, [Flags]) | - | - | Header = 1, Footer = 2, Body = 4, Column = 8 (inside a column of a columns block). |
| `PropertyKind` (enum) | - | - | Text, TokenText, Integer, Number, Boolean, Choice, OrderedChoices, TextList, TokenTextList, InfoRows, ImagePath, TestId, Section, Widths. |
| `PropertyDescription` (record) | `Name`, `Label`, `Kind`, `Default` (JsonNode?), `Min`, `Max` (double?), `Choices` (IReadOnlyList<string>?) | - | One property of a block type: key in Props, designer label, editor kind, default, numeric range and allowed choices. |
| `BlockDescription` (record) | `Type`, `Label`, `Icon`, `Placement`, `Properties` | - | One block type of the catalogue. |
| `BlockCatalogue` (static partial class) | - | - | The catalogue. |
| `BlockCatalogue.All` | - | IReadOnlyList<BlockDescription> | Property: forces the lazy build and returns every description in catalogue order. |
| `BlockCatalogue.Find` | `type` (string) - block type name | BlockDescription? | Linear ordinal-equal search of `All`; null for an unknown type. |
| `BlockCatalogue.MaxColumnLevels`, `NestedColumnsProblem` | - | consts | Two levels of columns at most, and the sentence for deeper nesting. |
| `BlockCatalogue.PlacementProblem` | `d` (BlockDescription), `region` ("header"/"body"/"footer"), `inColumn` (bool) | string? | The one placement rule of the editor and the validator (WP-34a): null when allowed, else "An info panel block can't be placed in the header" or "... in a column" (article by first letter, no full stop; the editor adds one). |
| `BlockCatalogue.AddEntries` | `entries` (List<BlockDescription>) | void | Partial method declaration, implemented in the Entries file. |

### BlockCatalogue.Entries.cs

`Models/Reporting/BlockCatalogue.Entries.cs` · 160 lines

The second half of the partial static class `BlockCatalogue`: the implementation of `AddEntries`, which declares one `BlockDescription` per report block type in palette order (text, heading, image, columns, letterhead, infoPanel, instruments, resultBadge, summaryTable, readings, formula, chart, keyImages, followUps, notes, signature, spacer, rule, pageBreak). Each entry has a label, an icon name, the regions it may sit in (`BlockPlacement` flags) and its property list with kind, default JSON value, numeric range and choice list. Defaults declared here are what `ReportBlock.Str/Num/Flag/...` fall back to and what `LayoutEditor.Insert` copies into a new block. It is pure data; the lists are built lazily once by `BlockCatalogue.Described`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BlockCatalogue.AddEntries` | `entries` (List<BlockDescription>) - list to fill | void | Implements the partial method: adds the 19 block descriptions in order. Local constants `BodyColumn` (Body or Column) and `Everywhere` (all four placements) set placement; `pageBreak` is Body only; `letterhead` and `pageBreak` have no properties. |
| `Str` (local) | `value` (string?) | JsonNode? | JSON string node, or null for null. |
| `Num` (local) | `value` (double) | JsonNode | JSON number node. |
| `Int` (local) | `value` (int) | JsonNode | JSON integer node. |
| `Bool` (local) | `value` (bool) | JsonNode | JSON boolean node. |
| `Strings` (local) | `values` (params string[]) | JsonNode | JsonArray of strings (default for list properties). |
| `Numbers` (local) | `values` (params double[]) | JsonNode | JsonArray of numbers (column widths). |
| `Empty` (local) | - | JsonNode | New empty JsonArray (default of `infoPanel.rows`). |
| `Prop` (local) | `name`, `label`, `kind` (PropertyKind), `def` (JsonNode?) default, optional `min`/`max` (double?), `choices` (string[]?) | PropertyDescription | Shorthand constructor for a property description. |

### BlockPresets.cs

`Models/Reporting/BlockPresets.cs` · 118 lines

Ready-made palette entries and the single entry point that inserts a palette payload (a block type name or `preset:<key>`) into a layout. Presets are a fixed table (info panels for site/unit/session/physicist, page header and footer text, a failed-only summary table, readings with work shown, two-column row, result badge with counts, signature block with a "Reviewed by" line). Inserting a preset first inserts its block type through `LayoutEditor.Insert` and then applies each property through `LayoutEditor.SetProp`, so a preset is subject to the same checks; any refusal leaves the original layout unchanged. Pure; no persistence.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BlockPreset` (record) | `Key`, `Label`, `Type`, `Props` (IReadOnlyDictionary<string, JsonNode?>) | - | A preset: stable key (used in drag payload), palette label, block type made, properties set after insertion. |
| `BlockPresets.PresetPrefix` | - | const string | `"preset:"`. |
| `BlockPresets.All` | - | IReadOnlyList<BlockPreset> | Every preset in palette order (built once into a static field). |
| `BlockPresets.Find` | `key` (string) | BlockPreset? | Ordinal key lookup; null when unknown. |
| `BlockPresets.PreferredRegion` | `key` (string) - preset key | string? | `"header"` for `pageHeader`, `"footer"` for `pageFooter`, otherwise null (no preferred region). |
| `BlockPresets.Insert` | `layout` (ReportLayout), `payload` (string) - block type or `preset:key`, `target` (BlockTarget) | LayoutEdit | Blank payload gives "There is nothing to insert."; a plain type delegates to `LayoutEditor.Insert`; a preset key unknown gives a refusal; otherwise inserts the preset's type, then `SetProp` for each preset property with a deep-cloned value. On any refusal returns the original layout and the problem; on success returns the new layout and the new block id. |
| `BlockPresets.Build` | - | IReadOnlyList<BlockPreset> | Constructs the preset table (private). |
| `BlockPresets.Preset` | `key`, `label`, `type`, `props` (params (Name, Value)[]) | BlockPreset | Builds a preset from name/value pairs (ordinal dictionary). |
| `BlockPresets.Panel` | `key`, `label`, `title`, `rows` (params (Label, Value)[]) | BlockPreset | Builds an `infoPanel` preset with a title and rows as `{label, value}` objects. |
| `BlockPresets.S` / `B` | `value` (string / bool) | JsonNode | JSON string / boolean literal. |
| `BlockPresets.Strings` / `Numbers` | `values` (params string[] / double[]) | JsonNode | JsonArray of strings / numbers. |

### BlockSummaries.cs

`Models/Reporting/BlockSummaries.cs` · 207 lines

One-line text for each block on the report designer canvas ("Label · detail", max 80 characters, single line). The detail comes from the block's own properties and, when a sample test session is chosen, from `SampleFacts` (counts and names the caller extracted; Models never reads the database). Never throws: a failing detail becomes just the label. Culture-invariant number format (`0.##`).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SampleFacts` (record) | `TestCount`, `FailedCount`, `ReadingCount`, `KeyImageCount`, `InstrumentCount`, `FollowUpCount`, `OpenFollowUpCount` (int), `SiteName`, `UnitLabel`, `PhysicistName`, `ResultText` (string?), `SessionDate` (DateTime?) | - | Facts of the sample test session quoted by summaries; all default to 0/null. |
| `BlockSummaries.Summarize` | `block` (ReportBlock), `sample` (SampleFacts?) | string | Looks the type up in the catalogue ("Unknown block 'x'" when missing, "Unknown block ''" for null); builds label + separator + detail inside try/catch; result collapsed and truncated by `Finish`. |
| `BlockSummaries.Detail` | `block`, `type`, `sample` | string | Switch on block type producing the detail text; unknown types give empty. |
| `BlockSummaries.InfoPanel` | `block` | string | "Title, N rows" or just the row count. |
| `BlockSummaries.ResultBadge` | `block`, `sample` | string | Without sample "overall result[, with counts]"; with sample the result text (or "no result yet") and optionally test and failed counts. |
| `BlockSummaries.SummaryTable` | `block`, `sample` | string | Without sample the chosen columns; with sample "N failed of M tests" (filter failed), "section X" (filter section) or "M tests, N failed". |
| `BlockSummaries.Readings` | `block`, `sample` | string | Section scope (list or single string, else "all tests") plus the sample reading count. |
| `BlockSummaries.Formula` | `block` | string | Test id (or "no test chosen") plus ", work shown". |
| `BlockSummaries.Chart` | `block` | string | "pass rate, last N test sessions" or "<test> history, last N test sessions". |
| `BlockSummaries.KeyImages` | `block`, `sample` | string | "N per row" with the sample image count. |
| `BlockSummaries.FollowUps` | `block`, `sample` | string | "all follow-ups"/"open follow-ups", or the sample count of the filtered kind. |
| `BlockSummaries.Signature` | `block` | string | Number of lines, plus ", signature when signed" if `showSigned`. |
| `BlockSummaries.Snippet` | `text` (string?) | string | Collapsed text cut to 40 characters with an ellipsis; "no text yet" when empty. |
| `BlockSummaries.ImageName` | `path` (string?) | string | Last path segment (either slash) or "no image chosen". |
| `BlockSummaries.Points` | `value` (double) | string | `0.##` invariant. |
| `BlockSummaries.Collapse` | `text` (string?) | string | Whitespace runs to one space (Regex), trimmed; empty for null. |
| `BlockSummaries.Finish` | `line` (string) | string | Collapses and truncates to 80 characters with an ellipsis. |

### BlockTargets.cs

`Models/Reporting/BlockTargets.cs` · 79 lines

Helpers that locate blocks and build `BlockTarget`s for the designer canvas and palette. `BlockLocation` gives region, parent columns id, column and index. All methods are pure and null-tolerant.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BlockLocation` (record) | `Region`, `ParentColumnsId` (string?), `Column`, `Index` | - | Where a block sits. |
| `BlockTargets.Locate` | `layout`, `blockId` | BlockLocation? | Searches header, body, footer (descending into columns); null if absent or arguments empty. |
| `BlockTargets.After` | `layout`, `blockId` | BlockTarget? | Target just after the block in its own list (index + 1). |
| `BlockTargets.EndOf` | `layout`, `region` | BlockTarget | Target at the end of a region's top-level list. |
| `BlockTargets.Step` | `layout`, `blockId`, `direction` (int) | BlockTarget? | Target for moving one place up (-1) or down (+1) among siblings, expressed in `LayoutEditor.Move` terms (position after removal); null at either end or for direction 0. |
| `BlockTargets.Found` (private record) | `Location`, `Count` | - | A location plus the length of its list. |
| `BlockTargets.RegionList` | `layout`, `region` | List<ReportBlock>? | Header/Body/Footer list by name. |
| `BlockTargets.Find` | `list`, `region`, `parentId`, `column`, `id` | Found? | Recursive search through a list and its columns. |

### BodySheets.cs

`Models/Reporting/BodySheets.cs` · 44 lines

Splits a template body into canvas sheets at Page Break blocks. A break stays the last block of the sheet it ends; a trailing break yields an empty last sheet; an empty body is one empty sheet.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BodySheet` (record) | `Number` (from 1), `StartIndex` (body index of first block), `Blocks`, `EndsWithBreak` | - | One sheet. |
| `BodySheets.Split` | `body` (IReadOnlyList<ReportBlock>?) | IReadOnlyList<BodySheet> | Walks the body (skipping null entries but counting them in indexes), closing a sheet after each `pageBreak` block and appending the final sheet. |

### LayoutEditor.cs

`Models/Reporting/LayoutEditor.cs` · 441 lines

The pure edit functions of the report designer. Every call clones the layout, applies one change and returns a `LayoutEdit` (new layout) or, on refusal, the unchanged input layout and a readable problem. It enforces the block catalogue's placement rules (header/footer/body/column), a two-level column nesting limit, property kind/range/choice checks, id generation (`b` + next number) and page/style setting limits. Declares `BlockTarget` (region + optional parent columns block + column + position) and `LayoutEdit`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BlockTarget` (record) | `Region`, `ParentColumnsId`, `Column`, `Position`; consts `Header`, `Body`, `Footer` | - | Insertion point; position is clamped to the list. |
| `LayoutEdit` (record) | `Layout`, `Problem` (string?), `BlockId` (string?) | - | Outcome; `Ok` is `Problem is null`. |
| `LayoutEditor.PageSizes`, `PageOrientations`, `MinMargins`, `MaxMargins`, `MinBaseSize`, `MaxBaseSize` | - | consts | Allowed paper sizes ("Letter","A4"), orientations, margin 18-72 pt and base size 8-12 pt; aliases of the values in `PropertyRules`. |
| `LayoutEditor.Insert` | `layout`, `type` (string), `target` | LayoutEdit | Creates a block of a catalogue type with a fresh id and catalogue defaults (columns blocks get empty column lists), places it; refuses unknown types or illegal placement. |
| `LayoutEditor.AddPage` | `layout` | LayoutEdit | Inserts a `pageBreak` at the end of the body. |
| `LayoutEditor.Move` | `layout`, `blockId`, `target` | LayoutEdit | Removes the block and re-places it (position counts the list after removal); refuses moving a block into its own subtree or an illegal placement. Keeps the id. |
| `LayoutEditor.Remove` | `layout`, `blockId` | LayoutEdit | Removes the block and its children. |
| `LayoutEditor.Duplicate` | `layout`, `blockId` | LayoutEdit | Copies the block right after it, assigning new ids to the copy and all its descendants. |
| `LayoutEditor.SetProp` | `layout`, `blockId`, `property`, `value` (JsonNode?) | LayoutEdit | Sets or (null) removes a property after `PropertyRules.Check`; for a columns `widths` list grows or shrinks the columns (refuses dropping non-empty trailing columns, or clearing widths when the column count differs from the default). |
| `LayoutEditor.SetWhen` | `layout`, `blockId`, `when` (string?) | LayoutEdit | Sets or clears the block condition (blank becomes null); no syntax check here. |
| `LayoutEditor.SetInternal` | `layout`, `blockId`, `on` (bool) | LayoutEdit | Adds/removes the `internal` tag (case-insensitive removal first). |
| `LayoutEditor.SetPage` | `layout`, `setting` ("size","orientation","margins","font","baseSize"), `value` | LayoutEdit | Validates and applies one page setting; refuses unknown settings/values. |
| `LayoutEditor.SetStyle` | `layout`, `setting` ("accent","tableStripe"), `value` | LayoutEdit | Accent must match `#RRGGBB`; stripe must be boolean. |
| `LayoutEditor.Refuse` / `NoBlock` / `Fmt` | various | LayoutEdit / string | Result and message helpers (`Fmt` is invariant `0.##`). |
| `LayoutEditor.Location` (private record) | `List`, `Index`, `Region`, `ColumnDepth` | - | Where a block is; `Block` property reads it. |
| `LayoutEditor.RegionList` | `layout`, `region` | List<ReportBlock>? | List by region name. |
| `LayoutEditor.Locate` | `layout`, `id` | Location? | Searches header, body, footer. |
| `LayoutEditor.Find` | `list`, `region`, `depth`, `id` | Location? | Recursive search tracking column depth. |
| `LayoutEditor.Subtree` | `block` | IEnumerable<ReportBlock> | The block and every nested block. |
| `LayoutEditor.AllBlocks` | `layout` | IEnumerable<ReportBlock> | Every block in all regions with nested ones. |
| `LayoutEditor.NextIdNumber` | `layout` | long | One more than the highest `b<number>` id in use. |
| `LayoutEditor.Place` | `work`, `block`, `target` | string? | Resolves the target list (and parent columns block, region and column checks), runs `CheckSubtree`, the column depth rule, and inserts at the clamped position; returns the problem or null. |
| `LayoutEditor.CheckSubtree` | `block`, `region`, `inColumn` | string? | `BlockCatalogue.PlacementProblem` for the block and all nested blocks (nested ones in a column); `Place` adds the full stop. |
| `LayoutEditor.ColumnLevels` | `block` | int | 0 for non-columns, else 1 + deepest nested columns levels. |
| `LayoutEditor.AsString` / `AsBool` / `AsNumber` | `n` (JsonNode?) | string? / bool? / double? | Forward to `PropertyRules.Text` / `Flag` / `Number`. |
| `LayoutEditor.Clone` / `CloneList` / `CloneBlock` | layout / blocks / block | copies | Deep copies (props via `DeepClone`, tags, children). |

### LayoutJson.cs

`Models/Reporting/LayoutJson.cs` · 442 lines

Reads and writes the stored JSON of a template version. `Read` parses strictly (unknown properties, wrong types, unknown block types, props not in the catalogue, newer schema) and returns either a layout or a list of coded issues (R607 shape errors, R601 unknown type, J001 invalid JSON, J002 newer schema); it never throws. `Write` gives readable indented JSON (spec key order, props sorted); `Canonical` gives fully key-sorted compact JSON used for the SHA-256 content hash. Note: the writer does not emit a `schemaVersion` key.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LayoutJsonIssue` (record) | `Path`, `Code`, `Message` | - | One reading problem. |
| `LayoutJsonReadResult` | `Layout`, `Errors` | - | Layout (null when refused) and issues. |
| `LayoutJson.SchemaVersion`, `NewerSchemaMessage` | - | consts | Version 1 and the refusal text. |
| `LayoutJson.Read` | `json` (string) | LayoutJsonReadResult | Parses; non-object root or any collected error gives errors and no layout; any unexpected exception becomes one J001. |
| `LayoutJson.Write` | `layout` | string | Indented JSON, relaxed escaping. |
| `LayoutJson.Canonical` | `layout` | string | Compact JSON with all object keys ordinal-sorted. |
| `LayoutJson.ComputeHash` | `canonical` (string) | string | Lower-case hex SHA-256 of the UTF-8 text. |
| `LayoutJson.Refused` | `issue` | LayoutJsonReadResult | Helper for a single error. |
| `LayoutJson.Node` | `layout`, `sorted` (bool) | JsonNode | Builds the JSON tree (page, styles, header, body, footer); sorted = canonical, else only props sorted. |
| `LayoutJson.BlocksNode` / `BlockNode` | blocks / block | JsonArray / JsonObject | Serialize blocks (type, id, props clone, when, tags, children). |
| `LayoutJson.SortedProps` / `SortBlockProps` | root / blocks | JsonNode / void | Sort each block's props recursively for the readable form. |
| `LayoutJson.SortedClone` | `node` | JsonNode? | Deep clone with ordinal-sorted object keys. |
| `LayoutJson.Reader` (private class) | - | - | Strict reader accumulating `Errors`. |
| `Reader.Add` | `path`, `code`, `message` | void | Record an issue. |
| `Reader.IsNumber` / `IsString` / `IsBool` | `n` | bool | Kind tests on a JsonValue. |
| `Reader.Unknown` | `o`, `path`, `allowed` | void | R607 for each key not in the allowed list. |
| `Reader.Join` | `path`, `key` | string | Path join with dot. |
| `Reader.ReadLayout` | `top` (JsonObject) | ReportLayout | Checks top-level keys and `schemaVersion` (J002 when newer), reads page, styles and the three block lists. |
| `Reader.ReadPage` / `ReadStyles` | object, target | void | Typed reads of page and style settings (no range checks). |
| `Reader.Str` / `Num` | `o`, `path`, `key` | string? / double? | Typed property reads that record an R607 when the type is wrong. |
| `Reader.ReadBlocks` / `ReadBlockList` | parent+key / node+path | List<ReportBlock> | Read a list of blocks, reporting non-arrays. |
| `Reader.ReadBlock` | `node`, `path` | ReportBlock? | Reads type (R601 when unknown), id, when, tags, props (via `ReadProps`) and children (list of columns); null when type is missing or not text. |
| `Reader.ReadProps` | `props`, `description`, `path` | JsonObject | Copies props, reporting keys that are not catalogue properties and kind mismatches. |
| `Reader.CheckKind` | `v`, `p`, `path` | void | Type check per `PropertyKind` (no choices/range checks). |
| `Reader.AllStrings` | `v` | bool | Array of strings test. |
| `Reader.CheckRows` | `v`, `p`, `path` | void | Info rows must be objects with only text `label`/`value`. |

### PropertyRules.cs

`Models/Reporting/PropertyRules.cs` · 160 lines

The one set of value rules for block properties and the page and style settings (A06-03, WP-34a). The layout editor, the properties pane's number fields and the template validator check values here, so they accept the same values and use the same sentence. The layout JSON reader keeps its own looser shape check on purpose (it reads stored versions; a rule it lacks must never make a published version unreadable).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PropertyRules.PageSizes`, `PageOrientations`, `MinMargins`, `MaxMargins`, `MinBaseSize`, `MaxBaseSize` | - | consts | "Letter"/"A4", "portrait"/"landscape", margins 18-72 pt, base size 8-12 pt. |
| `PropertyRules.PageSettings`, `StyleSettings` | - | IReadOnlyList<PropertyDescription> | The settings table the properties pane shows (size, orientation, margins, font, baseSize; accent, tableStripe), with the limits and choices above. |
| `PropertyRules.Check` | `p` (PropertyDescription), `value` (JsonNode) | string? | The first problem, or null. |
| `PropertyRules.Problems` | `p`, `value` | IEnumerable<string> | Every problem as a sentence naming the label: kind (text, number, true/false, list...), whole number, range ("must be between 1 and 3", "at least", "at most"), choice ("'x' is not a choice for Filter"; one per bad item of an ordered list), widths 2-3 positive, info rows with only label/value text. |
| `PropertyRules.InRange` / `RangeWords` | `p`, `n` | bool / string | Limit test and its words. |
| `PropertyRules.Text` / `Flag` / `Number` / `AllText` | `n` (JsonNode?) | string? / bool? / double? / bool | Strict typed reads; a number from JSON text or set in memory (double, int, long, decimal, float), non-finite rejected; a numeric string is not a number. |

### ReportLayout.cs

`Models/Reporting/ReportLayout.cs` · 139 lines

The in-memory form of a template version: `PageSettings` (Letter, portrait, margin 43.2 pt, font Lato, base size 9), `StyleSettings` (accent #1F4E79, table stripe), `ReportLayout` (page, styles, header/body/footer block lists) and `ReportBlock` (type, id, `Props` JsonObject, optional `When` condition, tags, `Children` columns for columns blocks). `ReportBlock` offers typed property getters that fall back to the catalogue default.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PageSettings` (class) | - | - | State properties: `Size`, `Orientation`, `Margins`, `Font`, `BaseSize`. |
| `StyleSettings` (class) | - | - | State properties: `Accent` (hex), `TableStripe`. |
| `ReportLayout` (class) | - | - | State properties: `Page`, `Styles`, `Header`, `Body`, `Footer`. |
| `ReportBlock` (class) | - | - | State properties: `Type`, `Id`, `Props`, `When`, `Tags`, `Children`. |
| `ReportBlock.HasTag` | `tag` (string) | bool | Case-insensitive tag test. |
| `ReportBlock.Raw` | `name` | JsonNode? | The prop value if present and not null, else the catalogue default, else null. |
| `ReportBlock.Str` | `name` | string? | String value (non-string values via `ToString`). |
| `ReportBlock.Num` | `name` | double? | Number value (see `Number`). |
| `ReportBlock.Number` | `node` | double? | Reads double, int, long, decimal, or a numeric string (invariant parse). |
| `ReportBlock.Flag` | `name`, `fallback` (bool) | bool | Boolean value else fallback. |
| `ReportBlock.Strings` | `name` | IReadOnlyList<string> | String items of an array prop (empty otherwise). |
| `ReportBlock.Rows` | `name` | IReadOnlyList<JsonObject> | Object items of an array prop. |
| `ReportBlock.Numbers` | `name` | IReadOnlyList<double> | Numeric items of an array prop. |

### ReportTemplateManager.cs

`Models/Reporting/ReportTemplateManager.cs` · 611 lines

Storage and lifecycle of report templates (`ReportTemplates`: Name unique, Scope "Any" or a modality, Description, Created*) and versions (`ReportTemplateVersions`: number assigned at publish, state Draft/Published/Retired, SchemaVersion, Layout JSON, ContentHash, BasedOnVersionID, ChangeNote, Source, dates/users; unique index on (TemplateID, VersionNumber) and one draft per template). All writes require an administrator, run in a transaction, and publish/retire/import are audited. Published versions are immutable (only the built-in Standard v1 is refreshed once at start). Seeds the embedded "Standard" template (`ReportTemplates.standard.json`) once, guarded by the AppSettings key `ReportTemplateSeedCompleted`. Null `TemplateVersionID` on sessions/releases means Standard version 1.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReportTemplate` (class) | - | - | State properties: `Id`, `Name`, `Scope`, `Description`, `CreatedDate`, `CreatedBy`. |
| `ReportTemplateVersion` (class) | - | - | State properties: ids, `VersionNumber`, `State`, `SchemaVersion`, `Layout`, `ContentHash`, `BasedOnVersionId`, `ChangeNote`, `Source`, created/modified/published/retired dates and users. |
| `TemplatePublishResult` (record) | `Published`, `Problems` | - | Publish outcome. |
| `TemplateLifecycleException` | `message` | - | Refusal of a lifecycle step. |
| `ReportTemplateManager.CreateTables` | `connection` | void | Creates both tables and the two unique indexes (idempotent). |
| `ReportTemplateManager.ReadTemplate` / `ReadVersion` | `r` (SqliteDataReader) | object | Row mappers. |
| `ReportTemplateManager.GetTemplates` | - | List<ReportTemplate> | All templates by name; empty if the table does not exist. |
| `ReportTemplateManager.GetTemplate` | `id` | ReportTemplate? | One template. |
| `ReportTemplateManager.GetVersions` | `templateId` | List<ReportTemplateVersion> | Versions newest first, draft first. |
| `ReportTemplateManager.GetVersion` | `id` | ReportTemplateVersion? | One version. |
| `ReportTemplateManager.GetStandardVersion1` | - | ReportTemplateVersion? | The Standard template's version 1 or null. |
| `ReportTemplateManager.GetDraft` | `templateId` | ReportTemplateVersion? | The template's draft (private). |
| `ReportTemplateManager.InsertTemplate` / `InsertVersion` (internal) | transaction, entity, optional `uid` | int | Insert and return the new row id (explicit Uid only for seeded rows; `PracticeDefaults` uses them). |
| `ReportTemplateManager.StoreTemplateImage` / `TemplateImageExists` (internal) | PNG bytes / stored path | `string?` / bool | Stores a stored-format template picture in `ReportTemplates/images`, or checks one exists (for `PracticeDefaults`). |
| `ReportTemplateManager.StateOf` | `t`, `id` | string? | State through the shared `VersionedStore`. |
| `ReportTemplateManager.RequireDraft` | `t`, `versionId`, `refusal` | void | Throws `TemplateLifecycleException` if missing or not Draft. |
| `ReportTemplateManager.CreateTemplate` | `name`, `scope`, `description` | ReportTemplate | Admin only; validates name and scope ("Any" or known modality), rejects case-insensitive duplicate names, inserts. |
| `ReportTemplateManager.CreateDraft` | `templateId`, `basedOnVersionId` (int?), `replaceExistingDraft` (bool, default false) | ReportTemplateVersion | Admin only; refuses when a draft exists (with `replaceExistingDraft` deletes it in the same transaction as the insert, so a failure keeps it), or the base is not of this template or is itself a draft; copies layout/schema from the base, else an empty layout. |
| `ReportTemplateManager.SaveDraft` | `versionId`, `layout` | void | Admin only; writes `LayoutJson.Write(layout)` and ModifiedDate to a Draft only; not audited. |
| `ReportTemplateManager.DeleteDraft` | `versionId` | void | Admin only; deletes a draft. |
| `ReportTemplateManager.DeleteTemplate` | `templateId` | bool | Admin only; false if any non-draft version exists; otherwise deletes drafts and the template. |
| `ReportTemplateManager.Retire` | `versionId` | void | Admin only; must be Published; refused while a published release includes the version as an item's default or make template (a null `TemplateVersionID` counts as Standard v1); marks Retired and audits. |
| `ReportTemplateManager.Publish` | `versionId`, `changeNote` | TemplatePublishResult | Admin only; requires a draft and a note; reads the layout (read errors returned with their codes), runs `TemplateValidator.Validate` with the template scope and the image-exists check, stops on any error; otherwise assigns the next version number, content hash and publishes with an audit entry (note as new value). |
| `ReportTemplateManager.GetTemplateByName` | `name` | ReportTemplate? | Case-insensitive lookup. |
| `ReportTemplateManager.ExportVersionFile` | `versionId`, out `isZip`, out `missingImages` | byte[] | Builds the exchange file via `TemplateExchange.Export` with pictures from the template image store. |
| `ReportTemplateManager.StoreImportedImages` | `layout`, `imagesInFile` | ImageImportResult | Admin only; stores PNGs via `ContentImageStore.AddStoredAsync` (blocking wait) and rewrites picture paths in the layout. |
| `ReportTemplateManager.ImportDraft` | `read` (TemplateFileRead), `sourceNote`, `replaceExistingDraft` | ReportTemplateVersion | Admin only; creates the template if the name is new (scope must match an existing one), optionally replaces an existing draft, inserts a draft from the file layout and audits "Imported". |
| `ReportTemplateManager.StandardLayout` | - | ReportLayout | Embedded Standard layout, or an empty layout if unreadable. |
| `ReportTemplateManager.TryReadStandardLayout` | - | ReportLayout? | Reads the embedded resource (or the test override), logs and returns null on failure. |
| `ReportTemplateManager.StandardJsonForTests` | - | [ThreadStatic] Func<string>? | Test seam replacing the embedded JSON. |
| `ReportTemplateManager.ReadStandard` | `json` | ReportLayout? | Parses and logs errors. |
| `ReportTemplateManager.LayoutFor` | `templateVersionId` (int?) | ReportLayout | Layout of a version (null = Standard v1); never throws; falls back to the embedded Standard with a warning. |
| `ReportTemplateManager.RefreshBuiltInStandard` | `connection` | void | At start: if the untouched built-in Standard v1 still has a known earlier shipped hash, rewrites its layout and hash from the embedded one and audits "Corrected"; never throws. |
| `ReportTemplateManager.SeedStandard` | `connection` | void | Once (AppSettings marker): creates Standard and its published v1 with deterministic Uids and an audit entry; logs and retries next start on failure. |
| `ReportTemplateManager.Read<T>` | `sql`, `map`, `parameters` | List<T> | Query helper returning an empty list when the table is missing. |

### ReportTokenNames.cs

`Models/Reporting/ReportTokenNames.cs` · 75 lines

The list of token names allowed in template text (site, unit, session, suite, release, user, now, page) and a checker for unknown tokens with a nearest-name suggestion (edit distance up to 3).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReportTokenNames.All` | - | IReadOnlyList<string> | All token names without braces. |
| `ReportTokenNames.UnknownToken` (record) | `Token`, `Suggestion` | - | An unknown token and the closest known name or null. |
| `ReportTokenNames.UnknownTokens` | `text` (string) | IReadOnlyList<UnknownToken> | Finds `{name}` tokens (no whitespace or braces) not in `All`, with a Levenshtein-based suggestion. |
| `ReportTokenNames.Distance` | `a`, `b` | int | Levenshtein distance (two-row DP). |

### TemplateDiff.cs

`Models/Reporting/TemplateDiff.cs` · 269 lines

Compares two layouts for the pre-publish diff in the designer: page/style setting names that changed, and blocks matched by id that were added, removed, moved (other container, or out of order using the longest unchanged run) or changed (type, each prop, when, tags, column count). Pure.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BlockMove` (record) | `BlockId`, `FromPath`, `ToPath` | - | A moved block and its old/new path. |
| `BlockChange` (record) | `BlockId`, `Path`, `Old`, `New` | - | One changed value. |
| `TemplateDiff` (class) | - | - | State properties: `PageChanges`, `StyleChanges`, `Added`, `Removed`, `Moved`, `Changed`; `IsEmpty` is true when all are empty. |
| `TemplateDiff.Compare` | `a`, `b` (ReportLayout) | TemplateDiff | Flattens both layouts, indexes by id, finds added/removed/moved/changed. |
| `TemplateDiff.Summary` | - | string | "2 added, 1 removed, 1 moved, 3 changed; page: margins; style: accent" or "No changes". |
| `TemplateDiff.Entry` (private record) | `Block`, `Container`, `Path` | - | A block with its container key and path. |
| `TemplateDiff.Flatten` / `Walk` | layout / list, container, prefix, result | list / void | Document-order listing of blocks with paths like `body[2].columns[1][0]`. |
| `TemplateDiff.Index` | entries | Dictionary<string, Entry> | First entry per id. |
| `TemplateDiff.FindMoved` | entriesA/B, byIdA/B | HashSet<string> | Ids now in another container plus ids outside the longest increasing run within each container. |
| `TemplateDiff.OutsideLongestRun` | `values` (int[]) | IEnumerable<int> | Indexes not on the first longest increasing subsequence (`LongestRun.Mark`). |
| `LongestRun.Mark` (internal, `Models/LongestRun.cs`) | `values` (IReadOnlyList<int>) | bool[] | Marks the members of the first longest strictly increasing run (O(n^2) DP; the earliest run wins a tie). Shared by `SuiteDiff` and `TemplateDiff` (WP-60). |
| `TemplateDiff.BlockChanges` | `old`, `now` | IEnumerable<BlockChange> | Changes of type, props (JSON deep-equality), when, tags and column count. |
| `TemplateDiff.JsonText` / `TagText` | node / tags | string? | Text of a value or null. |
| `TemplateDiff.PageDifferences` / `StyleDifferences` | settings a, b | IReadOnlyList<string> | Names of differing settings, alphabetical (accent compared ignoring case). |

### TemplateExchange.cs

`Models/Reporting/TemplateExchange.cs` · 353 lines

The file form of a template version (`*.olympus-template.json`, ZIP over 20 MB, via `ExportEnvelope`): format, schema version, template name/scope/description, version details with a required content hash, the layout and embedded pictures. Reading is strict and returns issues with JSON paths; the content hash must match the canonical layout. Also finds the pictures a layout names and re-stores imported pictures. Pure data handling.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TemplateFileIssue` (record) | `Path`, `Message` | - | One reading problem. |
| `TemplateFileRead` (class) | - | - | State properties: `Errors`, `Name`, `Scope`, `Description`, `SchemaVersion`, `VersionNumber`, `ContentHash`, `ChangeNote`, `Layout`, `Images`; `Ok` is no errors and a layout. |
| `TemplateFileRead.Refused` | `path`, `message` | TemplateFileRead | Single-error result. |
| `TemplateExchange.FileFormat`, `ExtensionKind`, `JsonEntryName`, `ImageFolder` | - | consts | `olympus-report-template`, `olympus-template`, `template.json`, `ReportTemplates/images`. |
| `TemplateExchange.ImageSlot` (private record) | `Block`, `Property`, `Path` | - | A block property that names a picture. |
| `TemplateExchange.Slots` | `layout` | IEnumerable<ImageSlot> | Every non-blank `ImagePath` property value in all regions and columns. |
| `TemplateExchange.Enumerate` | `blocks` | IEnumerable<ReportBlock> | Blocks and nested blocks. |
| `TemplateExchange.ImagesOf` | `layout` | IReadOnlySet<string> | Distinct picture paths named. |
| `TemplateExchange.PrepareImages` | `layout`, `imagesInFile`, `store` (Func<byte[], string?>) | ImageImportResult | For each distinct picture present in the file, stores bytes and repoints blocks to the new stored path (error when not an image); blocks naming a picture the file lacks lose the property and produce a warning. Mutates the layout. |
| `TemplateExchange.SuggestedFileName` | `baseName`, `isZip` | string | Delegates to `ExportEnvelope`. |
| `TemplateExchange.Export` | `template`, `version`, `exportedBy`, `readImage`, out `isZip`, out `missingImages` | byte[] | Re-reads the stored layout (throws `TemplateLifecycleException` if unreadable), writes the envelope with the canonical hash, and embeds readable pictures (missing ones listed). |
| `TemplateExchange.Iso` | `value` (DateTime) | string | UTC `yyyy-MM-ddTHH:mm:ssZ`. |
| `TemplateExchange.Read` | `fileBytes` | TemplateFileRead | Never throws; wraps `ReadCore`. |
| `TemplateExchange.ReadCore` | `fileBytes` | TemplateFileRead | Opens the envelope, checks format and schema version (newer refused), template name/scope (scope normalised to "Any" or a modality), version block (hash required), reads the layout with `LayoutJson.Read` and compares the hash; collects all errors. |
| `TemplateExchange.IsNumber` / `Unknown` / `Text` | helpers | - | JSON kind test, unknown-key issues, required/optional text read. |

### TemplateValidator.cs

`Models/Reporting/TemplateValidator.cs` · 263 lines

Publish-time validation of a layout (spec section 6). Produces `TemplateProblem`s with codes: R601 unknown block type, R602 unknown token or page token outside text/heading, R603 test/section named in a template of scope Any or missing from the suite (warning unless `SuiteReferencesAreErrors`), R604 placement/column structure, R605 bad `when` condition (via `FormulaValidator.ValidateBlockWhen`), R606 missing picture, R607 invalid property/id/tag/page/style value, W651 font not installed. External checks come in through `TemplateChecks`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TemplateProblem` (record) | `Code`, `Severity`, `BlockId`, `Message` | - | One finding. `Text` is how every screen writes it: "R603 b4: message", or "R603: message" with no block. |
| `TemplateChecks` (record) | `ImageExists`, `FontInstalled` (Func<string,bool>?), `SuiteReferencesAreErrors` (bool), `SuiteName` (string?) | - | Injected checks and severity switch. |
| `TemplateValidator.Validate` | `layout`, `scope`, `suite` (ResolvedSuite?), `checks` | IReadOnlyList<TemplateProblem> | Runs page, style and the three regions. |
| `Run` (private class) | `scope`, `suite`, `checks` | - | Per-validation state with a set of seen ids; exposes `Problems`. |
| `Run.Error` | `code`, `blockId`, `message` | void | Adds an error. |
| `Run.CheckStyles` / `CheckPage` | settings | void | Accent colour pattern; size, orientation, margin 18-72, base size 8-12, optional font warning. |
| `Run.Walk` | `blocks`, `region`, `columnDepth` | void | Checks each block. |
| `Run.CheckBlock` | `block`, `region`, `columnDepth` | void | Id pattern and uniqueness, tags, unknown type (R601, still descends), placement, children, `when`, props, and recursion into columns. |
| `Run.CheckPlacement` | `block`, `d`, `region`, `columnDepth` | void | R604 with `BlockCatalogue.PlacementProblem` (the editor's sentence) and `NestedColumnsProblem` for columns nested beyond two levels. |
| `Run.CheckChildren` | `block`, `columnDepth` | void | Only columns blocks may have children; 2 or 3 columns; widths count equals column count. |
| `Run.CheckProps` / `CheckProp` | block, description, property, value | void | Unknown property (R607); every `PropertyRules.Problems` sentence as R607 "type.property: sentence" (no full stop); then the publish-only checks: tokens (R602), image existence (R606), test id and section references (R603). |
| `Run.Tokens` | `id`, `text`, `allowPage` | void | R602 for page tokens where not allowed and for each unknown token with suggestion. |
| `Run.ScopeIsAny` | - | bool | Template scope is "Any". |
| `Run.NamedTest` / `NamedSection` / `SuiteReference` | id, name, what | void | R603: error when scope is Any; otherwise error/warning when the resolved suite lacks the test or section. |
| `Run.Text` / `Texts` / `Fmt` | helpers | - | JSON reads (`Text` is `PropertyRules.Text`) and number formatting. |

## Models/Shielding

| File | Lines |
|---|---|
| [ShieldingVerification.cs](#shieldingverificationcs) | 491 |
| [ShieldingVerificationManager.Audit.cs](#shieldingverificationmanagerauditcs) | 185 |
| [ShieldingVerificationManager.cs](#shieldingverificationmanagercs) | 768 |
| [ShieldingVerificationSections.cs](#shieldingverificationsectionscs) | 182 |
| [VerificationFloorplanSnapshot.cs](#verificationfloorplansnapshotcs) | 58 |

### ShieldingVerification.cs

`Models/Shielding/ShieldingVerification.cs` · 491 lines

Data model and unit/constant helpers for a shielding verification (a survey of an installed room against its shielding design). Declares constant holders `VerificationMethods`, `VerificationStatuses`, `VerificationResults`, `DetectionModes`, `ReadingUnits`, `ActivityUnits` and the entities `ShieldingVerification`, `ShieldingVerificationBarrier`, `ShieldingVerificationPoint`. Persisted by `ShieldingVerificationManager`; results on points/barriers are stored so signed records and reports do not change. Barriers are keyed by floorplan wall id (or name) because design barriers have no stable id.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `VerificationMethods` | - | - | Constants `CheckSource`, `XRayBeam`; list `All`. |
| `VerificationStatuses` | - | - | Constants `Draft`, `Complete`, `Signed`; list `All`. |
| `VerificationResults` | - | - | Constants `Pass`, `Fail`, `Inconclusive`, `Incomplete`, `NotTested`; list `All`. |
| `VerificationResults.Rank` | `result` (string?) | int | Worst first: Fail 0, Inconclusive 1, Incomplete 2, Not tested 3, Pass 4; unknown or null is 2. |
| `VerificationResults.Worst` | `results` (IEnumerable of string?) | string? | The lowest-ranked non-null result, or null when none. |
| `DetectionModes` | - | - | Constants `Rate`, `Integrate`, `Count`; list `All`. |
| `ReadingUnits` | - | - | Unit constants (µSv/h, µGy/h, mR/h, µR/h, cpm, µSv, µGy, mR, µR), lists `RateUnits`, `IntegrateUnits`, `All`, and `MilliGrayPerRoentgen` (from `Radionuclide.RoentgenToMilligray`). |
| `ReadingUnits.IsCount` / `IsIntegrate` | `unit` (string?) | bool | cpm / one of the integrated units. |
| `ReadingUnits.ModeFor` | `unit` | string | Count, Integrate or Rate detection mode implied by the unit. |
| `ReadingUnits.FromMicroGray` | `microGray` (double), `unit` | double? | Air kerma in µGy (or µGy/h) to the unit; Sv and Gy units are treated as equal, mR = µGy / 8.76, µR via 1e6 factor; null for counts or unknown. |
| `ReadingUnits.ToMicroGray` | `reading`, `unit` | double? | Inverse conversion; null for counts or unknown. |
| `ReadingUnits.IsSievert` / `ComparisonNote` / `SievertComparedAsGrayNote` | `unit` (string?) | bool / string? / const | µSv or µSv/h; the note "µSv readings are compared as µGy (no H*(10)/Ka conversion applied)." for those units, else null. Shown by the verification editor and printed on its report, signed ones too (A04-22); the conversion is unchanged. |
| `ActivityUnits` | - | - | Constants µCi, mCi, MBq, GBq, `All`, `MegaBecquerelPerMilliCurie` (37). |
| `ActivityUnits.ToMegaBecquerel` | `activity` (double?), `unit` | double? | Converts to MBq; null for a null activity or unknown unit. |
| `ShieldingVerification` (class) | - | - | State properties: Id, DesignId, UnitId, Date, Surveyor, SurveyTime, Method, Status, Result, ResultReason, Notes; check-source snapshot (SourceInstrumentId/Name/Nuclide/Activity/ActivityUnit/ReferenceDate/ReferenceTime/CalibrationDue); meter snapshot (MeterInstrumentId/Name/SerialNumber/CalibrationDue/MaxReading); ReadingUnit, DetectionMode, Background, ReferenceTolerancePercent (20), PassFraction (0.9); X-ray beam (XrayKvp, XrayMas, XrayFiltration); Version, SignedBy, SignedCredentials, SignedDate, AmendmentReason (audit only), CreatedDate, ModifiedDate, FloorplanSnapshot (JSON, see `VerificationFloorplanSnapshot`; null before D127); child lists Barriers, Points, InspectionItems, Voids, Photos. |
| `ShieldingVerification` derived properties | - | - | `SurveyMoment` (Date + SurveyTime via `ReferenceTimes.Combine`), `SourceReferenceMoment`, `IsCheckSource`, `IsXRay`, `IsSigned` (SignedDate not null), `IsComplete` (status Complete or Signed), `SourceActivityMBq`, `DateDisplay` (short date, current culture), `VersionDisplay` ("v2" when Version > 1). |
| `ShieldingVerification.UseCheckSource` | `source` (TestInstrument?) | void | Copies id, label, nuclide, activity, unit, reference date/time and calibration due onto the verification (null clears). |
| `ShieldingVerification.UseMeter` | `meter` (TestInstrument?) | void | Copies id, name, serial, calibration due; copies MaxReading only when the meter's reading unit is unset or equals the verification's unit. |
| `ShieldingVerification.UsedInstruments` | - | IEnumerable of SessionInstrument | Yields the meter and (check-source method) the source, as recorded, for the calibration check. |
| `PointsFor`, `InspectionFor`, `VoidsFor`, `PhotosFor` | barrier (or kind, barrierKey, ownerKey) | IEnumerable | Child rows of one barrier/owner in SortOrder (points and voids tie-broken by Id). |
| `ShieldingVerificationBarrier` (class) | - | - | State: Id, VerificationId, BarrierKey, BarrierName, Material, SpecifiedThickness, RequiredLeadEquivalent, Result, ResultReason, Notes, ThicknessResult, InspectionStage, InspectionHeight, InspectionFullHeight, InspectionResult, VoidTestResult/Method/Coverage, VoidBaseline, VoidThresholdFactor, VoidThreshold. `DefaultInspectionHeight` is 2.1 m. |
| `ShieldingVerificationBarrier.InspectionHeightText` | - | string | "full height (floor to deck)" or the height with up to two decimals plus " m". |
| `ShieldingVerificationBarrier.UseDefaultInspectionHeight` | `nuclearMedicine` (bool) | void | Full height for nuclear medicine, else 2.1 m. |
| `ShieldingVerificationBarrier.KeyFor` | `barrier` (ShieldingBarrier) | string | Wall id, else the trimmed name, else empty. |
| `ShieldingVerificationBarrier.From` | `barrier` | ShieldingVerificationBarrier | Seeds a snapshot (name, material, specified or existing thickness, required lead equivalent or required thickness for lead). |
| `ShieldingVerificationBarrier.Label` | - | string | Barrier name or key. |
| `ShieldingVerificationPoint` (class) | - | - | State: Id, VerificationId, BarrierKey, PointKey (new key on construction), Label, X, Y, SourceDistance, DetectorDistance, OpenDistance, OpenReading, ShieldedReading, PointBackground, CountTimeSeconds, Notes, SortOrder; stored results Transmission, InferredLeadEquivalent, SpecifiedLeadEquivalent, BelowDetection, MeetsRequired, Result, ResultReason. |
| `ShieldingVerificationPoint.ShieldedDistance` | - | double? | Source distance plus detector distance when both set, else whichever is set. |
| `ShieldingVerificationPoint.InferredDisplay` | - | string | "≥ " prefix when below detection, value with two decimals plus " mm Pb", or an em dash. |

### ShieldingVerificationManager.Audit.cs

`Models/Shielding/ShieldingVerificationManager.Audit.cs` · 185 lines

The audit rows for `Save` of an existing verification beyond the core field list (finding A04-17): every stored header value the list misses and every stored child value, recorded under the verification (entity "ShieldingVerification"). Child rows are replaced on save, so before/after children are matched by key, never by row ID. Numbers use "R" and dates "yyyy-MM-dd", both invariant. Photos keep only the count row in `Save`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LegacyPointKeyPrefix` (const), `LegacyPointKey` | `rowId` (long) | string | "legacy-<row id>": the read-time key of a point stored without a `PointKey`. Internal. |
| `AuditChanges` | `before`, `after` verifications | (Field, Before, After) list | `HeaderChanges` then `ChildChanges`; appended to the core list in `Save`. Internal. |
| `HeaderChanges` | `before`, `after` | (Field, Before, After) list | ResultReason, SourceName, SourceActivityUnit, SourceReferenceDate, SourceCalibrationDue, MeterSerialNumber, MeterCalibrationDue, MeterMaxReading, DetectionMode, ReferenceTolerancePercent, PassFraction, XrayMas, XrayFiltration. Internal. |
| `ChildChanges` | `before`, `after` | (Field, Before, After) list | `Point <PointKey> · <field>`, `Void <VoidKey> · <field>`, `Item <BarrierKey>/<ItemCode> · <field>`, `Barrier <BarrierKey> · <field>`; a child on one side only gives one row without the field, with its label and "removed" or null and "added" (`ShieldingManager.AuditRemoved`/`AuditAdded`). Internal. |
| `Keyed`, `UniqueKeys` (private) | two child lists, key, name and value functions | (Field, Before, After) list | Matches by key; a key that repeats on one side gets `#<n>` (n from 2). |
| `PointAuditKey` (private) | point | string | `PointKey`, or the legacy key from the row id when empty. |
| `PointValues`, `VoidValues`, `ItemValues`, `BarrierValues` (private) | two children | (Field, Before, After) list | Every stored column except row ids, the key columns and `SortOrder`: 19 point, 9 void, 3 item and 18 barrier fields. |
| `AuditDate`, `AuditText` (private) | date / double, bool | string? | Invariant text. |

### ShieldingVerificationManager.cs

`Models/Shielding/ShieldingVerificationManager.cs` · 796 lines

Static storage for shielding verifications. Owns tables `ShieldingVerifications` (header, check-source and meter snapshot, signing columns), `ShieldingVerificationBarriers`, `ShieldingVerificationPoints`, `ShieldingInspectionItems`, `ShieldingVoids`, `ShieldingVerificationPhotos`, with VerificationID indexes (column migrations by `Db.EnsureColumns`). Every write requires edit rights and audits under entity "ShieldingVerification". Save replaces all child rows each time; a signed verification can only be saved with an amendment reason (version bump, signature kept). Photo files live under the verification photo store; staged files are cleaned after a week.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Entity` | - | const string | Audit entity name. |
| `AfterStoredRead` (internal, test seam) | - | `AsyncLocal<Action<SqliteTransaction>?>` | Test suite only: run inside `Save`'s and `Sign`'s write transaction straight after the stored row is read and checked (WP-68). Always null in the app. |
| `CreateTables` | - | void | Creates all six tables, adds columns (SourceCalibrationDue, SourceReferenceTime, SurveyTime, FloorplanSnapshot (D127), barrier section columns from `BarrierSectionColumns`, PointKey) when missing, creates indexes, and tries `VerificationPhotoStore.CleanStaleStaging(7 days, StagedPhotoFiles())`, logging IO/permission errors. |
| `BarrierSectionColumns` (internal) | - | array of (Column, Type) | The Phase 8 nullable barrier columns. |
| `Columns`, `BarrierColumns`, `InspectionColumns`, `VoidColumns`, `PhotoColumns`, `PointColumns` (private consts) | - | string | Column lists matching the readers below. |
| `Read`, `ReadBarrier`, `ReadInspection`, `ReadVoid`, `ReadPhoto`, `ReadPoint` (private) | `r` (SqliteDataReader) | entity | Row mappers with defaults (e.g. unit µSv/h, rate mode, tolerance 20, pass fraction 0.9). A point with a NULL `PointKey` gets the deterministic key `legacy-<row id>` (`LegacyPointKey`), the same on every read; nothing is written. A void without a key gets a new random key (`VoidKey` is NOT NULL, so this does not occur). |
| `GetForDesign` | `designId` | List of ShieldingVerification | Header rows of a design, newest survey first (no children). |
| `GetForUnit` | `unitId` | List of ShieldingVerification | Same, by unit. |
| `GetForDesigns` | `designIds` (IEnumerable of int?) | Dictionary of design id to verifications | Calls `GetForDesign` per non-null id; a `SqliteException` for one design is logged and that design is left out. |
| `Get` | `id` | ShieldingVerification? | Header plus barriers, points, inspection items, voids and photos (five child queries), or null. Opens a connection and calls the private overload. |
| `Get` (private) | `connection`, `transaction` (SqliteTransaction?), `id` | ShieldingVerification? | The same six queries on the connection, inside `transaction` when given (`Save` and `Sign` read the stored row under their write lock, WP-68). |
| `BarriersFromDesign` | `design` (ShieldingDesign), `nuclearMedicine` (bool?) | List of ShieldingVerificationBarrier | One seeded barrier per distinct non-empty key, with default inspection height (full for NM, else 2.1 m); `nuclearMedicine` overrides `design.IsNm`. |
| `Save` | `v` (ShieldingVerification) | int - photos that could not be moved | Edit check and `Validate`; for a completed verification runs the calibration check (`InstrumentManager.CalibrationProblem`, throws `InvalidOperationException`). Opens the connection and its write transaction (BEGIN IMMEDIATE) first and reads the stored row inside it (WP-68, A04-19): if signed, requires `AmendmentReason`, bumps Version, keeps signature, status Signed; otherwise keeps the version, clears signature fields, downgrades Signed to Complete. In one transaction stores the floorplan snapshot (unsigned: `VerificationFloorplanSnapshot.Take` once the row has its ID, then `VerificationFloorplanFiles.RemoveOthers` after the commit; an amendment keeps the stored one), inserts or updates the header, deletes and re-inserts barriers, points (SortOrder = list order), inspection items (only those with an answer or note, one per barrier and code, sort by checklist index), voids and photos, and audits (Created; for an existing verification the core field changes plus `AuditChanges`: every other stored header value and every changed point, void, inspection item and barrier value; and Amended version/reason for signed; FloorplanSnapshot "added"/"changed" when it differs), and for a completed verification opens its follow-ups with `TestIssues.OpenForVerification(transaction, …)` before the commit, so they commit with the save or not at all (WP-68, A04-18). After commit clears the reason and calls `PlacePhotos`. |
| `RequireKnown` / `RequireKnownIfSet` (private) | `all`, `value`, `what` | void | `Validate`'s check of a text value against its list of allowed values: ArgumentException "Unknown {what} '{value}'."; the second skips a value that is not set (WP-60, S03-1). |
| `StagedPhotoFiles` | - | IReadOnlySet of string | Full paths of stored photo files that still sit in the staging folder (so clean-up keeps them); each stored path is resolved only in the staging folder, so a file elsewhere is never looked for (runs at startup; WP-67 second review). |
| `InsertPhoto` (private) | `transaction`, `photo` | void | Inserts one photo row and sets its Id. |
| `PlacePhotos` (private) | `v` | int - failed moves | `VerificationPhotoStore.MoveIntoPlace`, updates stored paths of moved photos in a new transaction (when that fails the files are put back, `UndoMove`, and the exception is rethrown), and for unsigned verifications `RemoveUnreferenced`. |
| `FailedItems` (private) | `v` | string? | "barrier:code" list of failed inspection items for audit, or null. |
| `BarrierSummary` (private) | `v` | string? | "label=result; ..." for audit, or null. |
| `Validate` (private) | `v` | void | Throws `ArgumentException` for missing design/unit, unknown method/status/unit/mode/stage/void value/photo owner, invalid times, pass fraction outside (0,1], negative tolerance, points/items/voids without barrier key, unknown inspection code or answer, non-positive inspection height, void threshold factor <= 1, photos without file. |
| `Num` (private, two overloads) | `d` (double?) / `i` (int?) | string? | Invariant text for audit ("0.####" for doubles). |
| `Sign` | `id`, `signedBy`, `credentials`, `signedDate` | void | Edit check; requires a name; reads the verification inside its write transaction and requires it to exist, be unsigned and completed; sets status Signed, signer, credentials, date, ModifiedDate and, when it has none, the floorplan snapshot of the design now (audited FloorplanSnapshot "added"), and audits Signed/SignedBy, in one transaction. The UPDATE has `AND SignedDate IS NULL`: 0 rows (signed elsewhere) throws InvalidOperationException `SignedElsewhere` and nothing is written (WP-68). |
| `SignedElsewhere` (internal const) | - | string | "This verification was signed or changed elsewhere. Close it, open it again and check it before signing." |
| `Delete` | `id` | void | Edit check; no-op if missing; refuses signed ones. Deletes children, the verification's `TestIssues`, the row, clears dangling task links (`CalendarTaskRepository.ClearDanglingLinks`), audits Deleted, then deletes the photo folder. The deletion is the internal `Delete(transaction, id)`, which also writes a Deleted row per follow-up (`TestIssues.RecordDeleted`). |
| `DeleteForDesign`, `DeleteForUnit` | `transaction`, `designId` / `unitId` | List of int | Delete every verification of the design/unit (including signed ones; callers gate with the count methods) inside the caller's transaction, each through the internal `Delete` (one audit row each), returning their ids for photo-folder deletion after commit. |
| `CountSignedForUnit`, `CountSignedForDesign` | `transaction`, `unitId` / `designId` | int | Number of signed verifications. |
| `DeleteWhere` (private) | `transaction`, `where`, `parameter` | List of int | Collects ids, deletes children, test issues and rows matching the clause, clears dangling task links. |
| `DeleteRows` (private) | `transaction`, `where`, `parameter` | void | Deletes the matching rows from the barrier, point, inspection, void and photo tables. |

### ShieldingVerificationSections.cs

`Models/Shielding/ShieldingVerificationSections.cs` · 182 lines

Constant sets and small entities for the Phase 8 verification sections (inspection checklist, void test, photos). Declares `InspectionStages`, `InspectionItemResults`, `InspectionItems`, `VoidTestMethods`, `VoidTestCoverages`, `VoidTestResults`, `PhotoOwnerKinds` (string constants plus `All` lists) and the entities `ShieldingInspectionItem`, `ShieldingVoid`, `ShieldingVerificationPhoto`. Stored by `ShieldingVerificationManager`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `InspectionStages` / `InspectionItemResults` / `VoidTestMethods` / `VoidTestCoverages` / `VoidTestResults` / `PhotoOwnerKinds` | - | const strings and `All` lists | Allowed values: stages (Before drywall, During construction, Final); answers (Pass, Fail, N/A); void methods (Scan with check source, X-ray, Visual); coverages (Full, Seams joints and penetrations, Spot); void results (Not tested, Pass, Fail; aliases of `VerificationResults`); photo owners (Verification, Point, Inspection, Void). |
| `InspectionItems` | - | - | Fixed checklist codes (labelling, seams, penetrations, frames, height, continuity) with `Item(Code, Name, Hint)` records in `All`. |
| `InspectionItems.Find` | `code` (string?) | Item? | Lookup by code. |
| `ShieldingInspectionItem` (class) | - | - | State properties: Id, VerificationId, BarrierKey, ItemCode, ItemName, Result, Notes, SortOrder. Derived: `IsAnswered`, `HasContent` (answer or note), `Label` (name, checklist name or code). |
| `ShieldingVoid` (class) | - | - | State: Id, VerificationId, VoidKey (new GUID), BarrierKey, Label, X, Y, HeightAboveFloor, Description, Reading, ApproximateSize, Notes, SortOrder. |
| `ShieldingVoid.NewKey` | - | string | New GUID in "N" format. |
| `ShieldingVoid.DisplayName` | `index` (int) | string | Label, or "V" plus index + 1. |
| `ShieldingVerificationPhoto` (class) | - | - | State: Id, VerificationId, OwnerKind, BarrierKey, OwnerKey, FilePath (portable asset path), Caption, SortOrder, AddedDate. |
| `ShieldingVerificationPhoto.BelongsTo` | `kind`, `barrierKey`, `ownerKey` | bool | Same kind and, unless it is a verification-level photo, same barrier and owner key. |

### VerificationFloorplanSnapshot.cs

`Models/Shielding/VerificationFloorplanSnapshot.cs` · 58 lines

The floor plan a verification was surveyed on (D127), stored as JSON in `ShieldingVerifications.FloorplanSnapshot`: the design's `FloorplanData` (the plan JSON as stored, file paths included) and `FloorplanImagePath`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `VerificationFloorplanSnapshot` (record) | `FloorplanData`, `FloorplanImagePath` (string?) | - | Value equality: two snapshots are equal when both texts are. |
| `Of` | `design` | snapshot | The design's plan and image path now. |
| `DrawnFor` | `verification` | snapshot? | The stored snapshot of a Complete or Signed verification; null (draw today's design) for a Draft or a row without one. |
| `ToJson` / `FromJson` | - / `json` | string / snapshot? | Serialise; read (null for empty or unreadable text). |
| `Take` (internal) | `transaction`, `designId`, `verificationId`, `copies` (PendingCopies) | snapshot | The stored design's snapshot read inside the caller's transaction (empty when the design is gone), its images copied by `VerificationFloorplanFiles.Copy`. |
| `AuditForm` (internal) | `json` | string? | The snapshot with file paths cut to file names, so a re-copy of the same drawing isn't audited as a change. |

## Models/SimMed

The Sim Med engine and its catalogues (D150, D151). Overview per file; the patient monitor's older files (`PatientVitals.cs`, `PatientPresets.cs`, `PatientWaveforms.cs`, `SweepBuffer.cs`) are not described here yet.

| File | What it holds |
|---|---|
| AbcdeFindings.cs | ABCDE findings (`AbcdeFindings.All`: key, letter, label, options) and the patient's values now (`AbcdeFindingValues`: `Set`, `Follow`; capillary refill and pulses track the vitals until set). |
| Bleeding.cs | Bleed sites and controls (`BleedSites`: names, action keys, flow factors, which control fits which site), `Bleed`, the blood rig interface `IBloodValveController` with `SimulatedBloodValves`, and `BloodLoss` (blood volume, haemorrhage class). |
| CardiacRhythm.cs | `CardiacRhythm`, `CardiacRhythms.Info` (name, pulse, fixed rate or rate factor, shockable) and `EcgMorphology` (ST shift, T inversion, Brugada; `Findings()` in words). |
| Comorbidity.cs | The comorbidity library (`Comorbidity`, `Comorbidities.All` with group, effect and `ResponseModifiers`; `ResponseModifiers.For` multiplies a set). |
| Complication.cs | Complications (`Complications.All`: effect, onset, treated-by action keys, findings, temperature and ST change) and `ActiveComplication.Strength` (develops over the onset, fades after treatment). |
| ImagingOrder.cs | Imaging studies (each with its `SimImagingRegion` and whether it uses contrast) and `ImagingOrder` (ordered → on the table → images with findings, or no images yet). |
| RigProtocol.cs | The rig protocol (D156): `RigKind`, `RigHello`, the line formats (`Pump`, `Valve`, `Hello`, `Ping`, `Stop`), `ParseHello`, `ParseAddress`; port 5150, 3 s board watchdog. |
| SimMedRigs.cs | `SimMedRigs`: the IV rig and blood rig the engine drives, as `SwitchableInfusionDevice` and `SwitchableBloodValves` (simulated or hardware; `Use` stops the old device and replays the settings on the new). D156. |
| SimMedDeviceSettings.cs | The rig boards' addresses, per installation in `display-settings.json`. D156. |
| SimMedRemote.cs | The bedside remote's pure parts (D157): `RemoteAction`, `RemoteSnapshot`, `RemoteRequest`, `RemotePairing` (code, tokens, wrong-code limit, `IsLocalNetwork`), `RemoteHttp` (request reading with limits, responses with safety headers). |
| VoiceOrderText.cs | `Clean`: what Whisper heard → order-bar text (units, "blood pressure 90 over 50" → "bp 90/50", brackets and punctuation dropped). D158. |
| SimImagingContract.cs | The Sim Rad contract (D155): `SimImagingRequest` (what Sim Med sends when a scan ends; from version 2 its `Neuro` picture, `SimImagingNeuro`, D187), `SimImagingResult`, `SimImagingRegion`, `SimImagingContract` (version, timeout), `ISimImagingProvider.MakeImagesAsync` and `PendingSimImaging` (makes none). |
| Intervention.cs | `AbcdeLetter`, `InterventionKind` and `Interventions.All` (letter, name, action key, ongoing or once). |
| PatientWaveforms.Ecg.cs | `PatientWaveforms.EcgComplex` (one beat in II or V1 with ST shift, T inversion, Brugada; ventricular and dropped beats), `NormalPr`, `Compression` (CPR artefact). |
| PatientPhysiology.cs | The Sim Med engine's state and actions: `GiveBolus`, `SetInfusion`, `Perform` / `Stop`, `StartBleed` / `ControlBleed` / `EffectiveRate`, `StartComplication`, `SetRhythm`, `SetFinding`, `RecordAssessed`, `RecordDecision`, `OrderImaging`, `Schedule`, `StartScenario` / `EnterPhase` / `Expectations`, the event log and `VitalsRequested`. |
| PatientPhysiology.Step.cs | `Step(manual, dt)`: drug effects with comorbidity modifiers, blood loss, complications, temperature drift, breathing support and apnoea, rhythm and pulse, ECG morphology, findings, valve commands, imaging progress, scheduled steps and scenario triggers. |
| Pharmacology.cs | `DrugOnBoard`, `Pharmacology` (`Response`, `Step`: half-life and effect site), `InfusionPump`, the IV rig interface `IInfusionDevice` with `SimulatedInfusionDevice`. |
| RhythmGenerator.cs | `RhythmGenerator.Next` (II and V1 for every rhythm; beat clock `BeatTime`, `BeatSeconds`, `Perfusing`), `EcgLead`. |
| Scenario.cs | `Scenario` (with `Problems()`), `ScenarioPhase`, `PhaseEntry`, `VitalsPatch`, `PhaseTrigger`, `ExpectedAction`, `BuiltInScenarios`, `ExpectationResult` and `SimActions` (action key names). |
| ScenarioRun.cs | `ScenarioRun` (current phase, visits, `NextTimedTrigger`, `Expectations`), `ScheduledStep`, `VitalsRequest`. |
| DrugDrawers.cs | The drug cart's drawers by effect: `DrugDrawer`, `DrugDrawerInfo`, `DrugDrawers.All` (number, name, effect), `Of` (a drug's drawer from its class, synonyms included; lytics always in Bleeding), `Sort`. |
| SimDrug.cs | `DoseUnit` / `DoseUnits`, `DrugConcentration`, `VitalsEffect`, `SimDrug`, the drug library `SimDrugs.All`, and `DoseMath` (total dose, mL, pump mL/h, multiple of the reference dose). |
| SimEvent.cs | `SimEvent` (seconds, text, kind, lane, vitals snapshot, action key), `SimEventKind`, `SimEventLane`, `VitalsSnapshot`. |
| SimMedAccess.cs | Who may do what (D152): `CanOpen` (any signed-in account), `CanEdit` (staff any row, others their own), `CanDelete` (owner or administrator), `CanSee` (a run: staff, its owner, its trainees), `OwnerForNewRow`. |
| SimMedJson.cs | The JSON of Sim Med storage (`Options`, `Write`, `Read`; enums by name, computed properties left out) and scenario files (`WriteFile` with the saved drugs and comorbidities used, `ReadFile` refusing a newer format). |
| SimMedPanels.cs | `SimMedPanel` (the parts of the console that pop out), `SimMedPanelPlacement` (the screen a popped-out panel was on and whether it filled it; kept in the display settings) and `SimMedPanels` (the list and names). D153. |
| SimMedRecords.cs | Stored rows: `SimMedOwned` (id, Uid, owner, dates), `SavedScenario`, `SavedDrug`, `SavedComorbidity`, `SimRunRecord`, `SimRunTrainee` and `SimTrend` (the 1 s vitals with the rhythm, one list per value). |
| SimMedSchema.cs | `CreateTables`: `SimMedScenarios`, `SimMedDrugs`, `SimMedComorbidities`, `SimMedRuns`, `SimMedRunTrainees` (D152). |
| SimMedStore.cs | Owner of the `SimMed*` tables: list, save and delete scenarios, saved drugs and comorbidities (`LoadLibraries` puts them in the libraries) and runs (`Runs` without events and trend, `Run` in full; a saved run changes only its team label, notes and trainees). Every write checks `SimMedAccess` and audits; a row this version can't read is left out. |
| SimRunReview.cs | The review of a saved run: `Expectations` (scored from the stored phase entries and action keys, as the console scores them), `TeamEvents`, `VitalsRange`, `FileName`, and the CSV (`CsvHeaders`, `CsvRows`: one row per event and per trend sample, by time). |
| SimRunRecorder.cs | Records a sim run (D152): `Start` (at the engine's time now; the patient as it is), `Sample` (one trend point a second with the rhythm), `Events` (timed from the start), `Duration`, `Finish` (the `SimRunRecord` to save, with the scenario started during the run as its snapshot). |
| SimOrderParser.cs | The order bar's language: `SimOrderParser.Parse` turns a typed order (a drug and dose, a pump rate, a rhythm, vitals with "over …", assess, decide, tourniquet, bleed, imaging, interventions, complications, cycle nibp; "in N s/min" schedules it) into a `SimOrder` (label, run, warning) against an `ISimOrderTarget`. |
| SimPatient.cs | `SimPatient` (demographics, comorbidities, `Modifiers`, `SuggestedBaseline`) and `PatientSex`. |
| VitalsRamp.cs | `VitalsRamp` and `VitalsTransition` (Instant to 10 min, `Custom`, `Label`). |

## Models/Simulation

| File | Lines |
|---|---|
| [DraftAutosave.cs](#draftautosavecs) | 64 |
| [IterativeMethods.cs](#iterativemethodscs) | 88 |
| [PhantomManager.cs](#phantommanagercs) | 121 |
| [ReconstructionSettings.cs](#reconstructionsettingscs) | 198 |
| [SimulatedUnitManager.cs](#simulatedunitmanagercs) | 135 |
| [SimulatedUnitPhysics.cs](#simulatedunitphysicscs) | 51 |
| [SimulationLayout.cs](#simulationlayoutcs) | 45 |
| [SimulationManager.Actions.cs](#simulationmanageractionscs) | 127 |
| [SimulationManager.cs](#simulationmanagercs) | 365 |
| [SimulationManager.Jobs.cs](#simulationmanagerjobscs) | 169 |
| [SimulationManager.Reconstructions.cs](#simulationmanagerreconstructionscs) | 155 |
| [SimulationRecords.cs](#simulationrecordscs) | 146 |
| [SimulationSchema.cs](#simulationschemacs) | 104 |
| [StudySettings.cs](#studysettingscs) | 347 |
| [UserSimulationSettingsManager.cs](#usersimulationsettingsmanagercs) | 84 |

### DraftAutosave.cs

`Models/Simulation/DraftAutosave.cs` · 64 lines

A pure debouncer for autosaving a Draft study (no timer, no thread): each `Changed` replaces the pending value and restarts the wait; the owner's timer calls `Tick`, and `Flush` saves immediately. The pending value is cleared before the save call, so a throwing save is not repeated. Not thread-safe.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DraftAutosave<T>` (class) | `save` (Action<T>), `delay` (TimeSpan?, default 1 s), `clock` (Func<DateTime>?, default UtcNow) | - | Creates the debouncer; throws for null `save` or negative delay. |
| `DraftAutosave<T>.DefaultDelay` / `Delay` | - | TimeSpan | Default (1 s) and effective wait. |
| `DraftAutosave<T>.HasPending` | - | bool | True while a value waits. |
| `DraftAutosave<T>.Changed` | `value` (T) | void | Stores the value and sets the due time to now + delay; null throws. |
| `DraftAutosave<T>.Tick` | - | bool | Saves if pending and due; true if it saved. |
| `DraftAutosave<T>.Flush` | - | bool | Saves the pending value now; true if there was one. |
| `DraftAutosave<T>.Cancel` | - | void | Drops the pending value. |
| `DraftAutosave<T>.Save` | - | bool | Clears pending, calls the save delegate, returns true. |

### IterativeMethods.cs

`Models/Simulation/IterativeMethods.cs` · 88 lines

Static helpers for the reconstruction methods (FBP, OS-SART, SAFIRE-style, ADMIRE-style): labels, parsing stored labels, engine profile, the noise ratio of an IR strength from the built-in strength table, and the rules for iterative methods (Siemens-style kernel; ADMIRE needs a slice thickness that is a whole multiple of the 1.25 mm sub-slice).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `IterativeMethods.FbpLabel`, `OsSartLabel`, `SafireStyleLabel`, `AdmireStyleLabel`, `DefaultStrength` | - | consts | Method names; default IR strength (3). |
| `IterativeMethods.IsIterative` | `method` | bool | True for SAFIRE-style and ADMIRE-style. |
| `IterativeMethods.Label` | `method` | string | Display label (FBP for anything else). |
| `IterativeMethods.Parse` | `text` (string?) | ReconstructionMethod? | Case-insensitive prefix match (SAFIRE, ADMIRE, OS, FBP); null for blank/unknown. |
| `IterativeMethods.ProfileOf` | `method` | IrProfile | AdmireStyle profile for ADMIRE, else SafireStyle. |
| `IterativeMethods.NoiseRatio` | `method`, `strength` (int 1-5) | double | Target noise ratio from `IrStrengthTable.BuiltIn`; throws `ArgumentOutOfRangeException` outside 1-5. |
| `IterativeMethods.StrengthLabel` | `method`, `strength` | string | "3 · ≈ 67 % of FBP noise (water)" (current culture). |
| `IterativeMethods.Summary` | `method`, `strength` | string | "SAFIRE-style 3" or the plain label. |
| `IterativeMethods.Problem` | `method`, `kernel`, `sliceThicknessMm` | string? | Why an iterative method cannot run (generic kernel; ADMIRE with a non-multiple slice thickness), else null. |
| `IterativeMethods.IsWholeSubSlices` | `sliceThicknessMm` | bool | True when thickness/1.25 is finite, at least 1 and within 1e-6 of an integer. |

### PhantomManager.cs

`Models/Simulation/PhantomManager.cs` · 121 lines

Owner of the `Phantoms` table (user-saved synthetic phantoms; built-ins are code). Every write needs edit access, runs in a transaction and is audited (entity "Phantom"). Also declares the internal `SimulationText` helper shared by the simulation managers. Deleting a phantom clears the link in studies (`SimulationManager.ForgetPhantom`) which keep their snapshot.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PhantomManager.Entity`, `MaxNameLength`, message constants | - | consts | "Phantom", 80 and user messages. |
| `PhantomManager.All` | - | List<Phantom> | All phantoms by name (case-insensitive), then id. |
| `PhantomManager.Get` | `id` | Phantom? | One phantom. |
| `PhantomManager.Save` | `phantom` | int | Insert (Id 0; audits Name and BasedOnKey) or update (audits Name/Description changes and a "Definition changed" entry); validates name length and non-empty definition; throws `InvalidOperationException` if the row is gone; updates the passed object. |
| `PhantomManager.Delete` | `id` | void | Clears study links, deletes, audits; unknown id does nothing. |
| `PhantomManager.Key` | `id` | string | Invariant id text. |
| `PhantomManager.Read` | `r` | Phantom | Row mapper. |
| `SimulationText.Name` | `value`, `maxLength`, `emptyMessage`, `longMessage` | string | Trimmed name or `ArgumentException` when empty/too long. |

### ReconstructionSettings.cs

`Models/Simulation/ReconstructionSettings.cs` · 198 lines

Immutable record describing how one reconstruction is made (method, kernel, IR strength, OS-SART iterations/subsets/TV, matrix, field of view, slice thickness and increment in mm); stored in `SimulationReconstructions.ParametersJson` with the run's fingerprint and duration. Provides factory from a study's set-up, naming, a "changes slices" test and tolerant JSON read/write.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReconstructionSettings` (record) | - | - | State properties: `Method`, `Kernel`, `IrStrength`, `Iterations`, `Subsets`, `TotalVariation`, `TvWeight`, `Matrix`, `FieldOfViewMm`, `SliceThicknessMm`, `SliceIncrementMm`; `Matrices` (256/512/768), `MaxIterations` 50, `MaxSubsets` 100, `DefaultTvWeight` 0.3. |
| `ReconstructionSettings.From` | `settings` (StudySettings), `recipe` (SimulationRecipe) | ReconstructionSettings | What the study's own acquisition reconstructed. |
| `ReconstructionSettings.OsSart` | - | OsSartSettings | Default OS-SART settings with these iterations/subsets; TV weight 0 when TV is off. |
| `ReconstructionSettings.MethodText` | - | string | "OS-SART 12 × 20 TV", "SAFIRE-style 3 Br40f" or "FBP <kernel>". |
| `ReconstructionSettings.ImageText` | - | string | "512² · 250 mm field · 5 mm every 5 mm". |
| `ReconstructionSettings.NameAgainst` | `original` | string | Method text plus the parts (matrix, thickness, field) that differ. |
| `ReconstructionSettings.SliceCountOver` | `rangeMm`, `incrementMm` | int | Slices over the study's range at the increment (a range of exactly n increments keeps n + 1; 1 without an increment). |
| `ReconstructionSettings.ChangesSlices` | `original` | bool | True when thickness or increment differ by more than 1e-6. |
| `ReconstructionSettings.ParametersJson` | `fingerprintJson` (string?), `durationSeconds` (double?) | string | JSON with method label, kernel, iterations, subsets, TV, matrix, field, slice values, `strength` for iterative methods, optional duration and fingerprint. |
| `ReconstructionSettings.Read` | `json`, `fallback` | ReconstructionSettings | Parses stored JSON; each missing/invalid member comes from `fallback`; unreadable JSON gives `fallback`. |
| `ReconstructionSettings.FingerprintIn` | `json` | string? | Raw fingerprint JSON or null. |
| `ReconstructionSettings.DurationIn` | `json` | double? | `durationSeconds` or null. |
| `ReconstructionSettings.Text` / `Number` | root, name | string? / double? | Typed JSON reads. |

### SimulatedUnitManager.cs

`Models/Simulation/SimulatedUnitManager.cs` · 135 lines

Owner of the `SimulatedUnits` table (user-saved simulated units, optionally based on a real unit whose label is kept). Writes require edit access and are audited in the same transaction (entity "SimulatedUnit"); long JSON changes are audited as "changed" without text. Deleting clears study links.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SimulatedUnitManager.Entity`, `MaxNameLength`, message constants | - | consts | "SimulatedUnit", 80 and messages. |
| `SimulatedUnitManager.All` | - | List<SimulatedUnit> | All by name. |
| `SimulatedUnitManager.Get` | `id` | SimulatedUnit? | One unit. |
| `SimulatedUnitManager.Save` | `unit` | int | Insert or update; name and modality required; blank JSON stored as "{}"; audits Name/Modality/SourceLabel and "Parameters"/"Physics" changed; throws if the row is gone. |
| `SimulatedUnitManager.Delete` | `id` | void | Clears study links, deletes, audits. |
| `SimulatedUnitManager.ForgetUnit` | `transaction`, `unitId` | void | Called when a real unit is deleted: sets `SourceUnitID` to NULL (ignores a missing table). |
| `SimulatedUnitManager.Key` / `Read` | - | string / SimulatedUnit | Helpers. |

### SimulatedUnitPhysics.cs

`Models/Simulation/SimulatedUnitPhysics.cs` · 51 lines

`ScatterModel` enum (Off, Kernel, MonteCarlo) and the `SimulatedUnitPhysics` record: a simulated unit's physics defaults (scatter model, scatter correction, bone correction, noise) stored in `SimulatedUnits.PhysicsJson` as camelCase JSON with string enums.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ScatterModel` (enum) | - | - | Off, Kernel, MonteCarlo. |
| `SimulatedUnitPhysics` (record) | `Scatter`, `ScatterCorrection`, `BoneCorrection`, `Noise` | - | The four defaults. |
| `SimulatedUnitPhysics.Default` | - | SimulatedUnitPhysics | Monte Carlo scatter with correction, bone correction and noise on. |
| `SimulatedUnitPhysics.ToJson` | - | string | Serialises with camelCase names. |
| `SimulatedUnitPhysics.FromJson` | `json` (string?) | SimulatedUnitPhysics | `Default` for blank, `{}` or unreadable JSON; otherwise reads a private nullable `Stored` record and takes `Default`'s value for each absent member (WP-70, A06-11); a complete row reads exactly as stored. |

### SimulationLayout.cs

`Models/Simulation/SimulationLayout.cs` · 45 lines

Enum of the four study workspaces and their menu text.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SimulationLayout` (enum) | - | - | Ribbon, Pipeline, Instrument, Notebook (stored by name). |
| `SimulationLayouts.All` | - | IReadOnlyList<SimulationLayout> | Menu order. |
| `SimulationLayouts.LabelOf` | `layout` | string | "Ribbon console", "Pipeline canvas", "Instrument console" or "Teaching notebook"; throws for undefined values. |
| `SimulationLayouts.DescriptionOf` | `layout` | string | One-line description; throws for undefined values. |

### SimulationManager.Actions.cs

`Models/Simulation/SimulationManager.Actions.cs` · 127 lines

Partial of `SimulationManager`: study actions of the study screen menu: Duplicate, notes save, Delete Raw Data, and the delete-refusal rule. Also the internal `AuditSizes` formatter.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SimulationManager.MaxNotesLength`, `LongNotesMessage`, `DuplicateSuffix`, `NoRawDataMessage`, `RawDataRunningMessage` | - | consts | 20,000 characters etc. |
| `SimulationManager.Duplicate` | `id` | int | Edit access; copies set-up, snapshots, notes and quality of a study into a new Draft named "<name> (copy)" (cut to 120 characters), new random seed, no group, not demo; requires a phantom and unit source on the copy (else `InvalidOperationException`); calls `CreateStudy`. |
| `SimulationManager.NewSeed` | `original` | long | Random seed in [1, int.MaxValue) different from the original. |
| `SimulationManager.SaveNotes` | `id`, `notes` | void | Edit access; stores trimmed notes (blank = NULL) in any state; throws if too long or the study is gone. Not audited. |
| `SimulationManager.DeleteRawData` | `id` | long | Edit access plus delete rule; refused while Running or a job is queued/running; sets `RawBytes` to 0, audits "RawData", commits, then deletes the cache files; returns the previous byte count. |
| `SimulationManager.DeleteRefusal` | `tx`, `id`, `state`, `uid` | string? | "Cancel the simulation first." for Running or an active job, else the `SharedRefusal` hook result. |
| `SimulationManager.SharedRefusal` | - | Func<...>? | Placeholder hook for client sharing (never assigned). |
| `AuditSizes.Text` | `bytes` (long) | string | "12.3 MB" invariant. |

### SimulationManager.cs

`Models/Simulation/SimulationManager.cs` · 365 lines

Core of the static partial `SimulationManager`, owner of `SimulatedStudies` (and with the partials `SimulationReconstructions`); both are local only. Study lifecycle: Draft (autosaved, not audited), Running (Acquire), Complete/Failed/Interrupted. Audited: create, Acquire, ReturnToDraft, rename, delete. Administrators delete any study, physicists their own; Running studies cannot be deleted. Files are deleted after the commit. A study holds snapshots of its phantom and unit plus at most one link per kind (DB CHECK).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SimulationManager` constants | - | consts | `Entity`, `MaxNameLength` 120, user messages. |
| `SimulationManager.All` | - | List<SimulatedStudy> | Newest first. |
| `SimulationManager.Get` / `GetByUid` | `id` / `uid` | SimulatedStudy? | One study. |
| `SimulationManager.InGroup` | `groupUid` | List<SimulatedStudy> | Studies of a group by id. |
| `SimulationManager.CanDelete` | `user` (User?), `createdBy` | bool | No user: true; administrator: true; physicist: only if the creator name matches (trimmed, case-insensitive); other accounts: false. |
| `SimulationManager.CreateStudy` | `study` | int | Edit access; name and exactly one phantom and one unit source checked; saved links must exist; inserts a Draft with new Uid if none; audits Name, Phantom and SimulatedUnit; fills the object. |
| `SimulationManager.SaveDraft` | `study` | void | Autosave of the set-up for a Draft only (else `InvalidOperationException`); clears links to deleted phantoms/units; not audited; name unchanged. |
| `SimulationManager.Rename` | `id`, `name` | void | Renames in any state; no-op if unchanged; audited. |
| `SimulationManager.Acquire` | `id`, `by` (the job's account; the signed-in overload was removed, A06-12) | void | Draft/Failed/Interrupted becomes Running, requiring non-empty snapshots; clears error, completion and duration; audits under the account. |
| `SimulationManager.Complete` | `id`, `rawBytes`, `fingerprintJson`, `durationSeconds`, `by` | void | Running becomes Complete without a reconstruction row. Test seam only (production finishes through `CompleteAcquisition`); kept, A06-12. |
| `SimulationManager.Fail` | `id`, `error`, `by` | void | Running becomes Failed. |
| `SimulationManager.CompleteIn` | `tx`, args | void | The Complete update within a transaction. |
| `SimulationManager.Delete` | `id` | void | Checks delete rule and refusal, deletes reconstructions and study, audits; after commit cancels light jobs and deletes study files. |
| `SimulationManager.ForgetPhantom` / `ForgetSimulatedUnit` | `transaction`, id | void | Null out the study links. |
| `SimulationManager.CheckSources` / `CheckAtMostOneSource` | `s` | void | Exactly-one and at-most-one source rules. |
| `SimulationManager.ForgetMissingLinks` | `tx`, `s` | void | Clears links to rows that no longer exist. |
| `SimulationManager.HasSnapshot` | `json` | bool | Not blank and not "{}". |
| `SimulationManager.CheckLinks` | `tx`, `s` | void | Saved phantom/unit must exist. |
| `SimulationManager.RequireState` | `tx`, `id`, `message`, `allowed` | SimulatedStudyState | Returns the state or throws (gone / wrong state). |
| `SimulationManager.SetupParameters` | `s` | (string, object?)[] | SQL parameters for the set-up columns. |
| `SimulationManager.Json` | `value` | string | Blank becomes "{}". |
| `SimulationManager.PhantomLabel` / `UnitLabel` | `tx`, `s` | string | Audit labels (key, name or placeholder). |
| `SimulationManager.ParseEnum<T>` | `stored`, `fallback` | T | Case-sensitive defined-value parse. |
| `SimulationManager.Key` | `id` | string | Invariant text. |
| `SimulationManager.Read` | `r` | SimulatedStudy | Row mapper (unknown state becomes Failed, unknown quality Realistic). |

### SimulationManager.Jobs.cs

`Models/Simulation/SimulationManager.Jobs.cs` · 169 lines

Partial of `SimulationManager`: the database writes of simulation jobs, each for the account the job captured.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SimulationManager.InterruptedMessage`, `CannotAcquireAgainMessage` | - | consts | Message texts. |
| `SimulationManager.CompleteAcquisition` | `id`, `rawBytes`, `fingerprintJson`, `durationSeconds`, `reconstruction`, `by` | int | One transaction: Running becomes Complete and the first reconstruction row is inserted; returns its id. |
| `SimulationManager.AcquireAgain` | `id`, `by` | StudyCompletion | Complete becomes Running again (error cleared), audited under the account; returns what the study stored as Complete (M08-2). |
| `SimulationManager.UndoAcquireAgain` | `id`, `completion` (StudyCompletion), `reconstructionId` (int?), `by` | void | A cancelled or failed Acquire Again (or one whose files could not be moved into place): Running or Complete goes back to Complete with the stored error, raw size, fingerprint, completion time, duration and default reconstruction exactly as they were; deletes the run's own reconstruction row when given. Audited (Running to Complete) only from Running. |
| `SimulationManager.Raw` (private) | reader, column | object? | A column's stored value as it is (null for NULL). |
| `StudyCompletion` (record) | `Error`, `RawBytes`, `FingerprintJson`, `CompletedAt`, `DurationSeconds` (stored values), `DefaultReconstructionId` (int?) | - | What a Complete study stores of its acquisition, written back unchanged by `UndoAcquireAgain`. |
| `SimulationManager.UndoReconstruction` | `reconstructionId`, `by` | void | Deletes a non-default reconstruction row (job file move failed). |
| `SimulationManager.UndoCompletion` | `id`, `reconstructionId`, `error`, `by` | void | Study must be Complete: deletes the reconstruction row and sets Failed with the error, resetting raw size, fingerprint, completion and duration. |
| `SimulationManager.ReturnToDraft` | `id`, `by` | void | Running becomes Draft (cancelled acquisition), audited. |
| `SimulationManager.InterruptRunning` | - | int | At start-up marks all Running studies Interrupted with the message; returns the count. |

### SimulationManager.Reconstructions.cs

`Models/Simulation/SimulationManager.Reconstructions.cs` · 155 lines

Partial of `SimulationManager`: reconstructions (rows of `SimulationReconstructions`, files under Assets/Simulation/Studies/<Uid>). One default per study (unique index).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SimulationManager.MaxReconstructionNameLength` and messages | - | consts | 80 characters etc. |
| `SimulationManager.Reconstructions` | `studyId` | List<SimulationReconstruction> | A study's reconstructions oldest first. |
| `SimulationManager.ReconstructionsByStudy` | - | ILookup<int, SimulationReconstruction> | Every reconstruction in one read, keyed by study, oldest first within a study (the Studies list, WP-23). |
| `SimulationManager.GetReconstruction` | `id` | SimulationReconstruction? | One row. |
| `SimulationManager.AddReconstruction` | `reconstruction`, `by` (User?) | int | Edit access (for the given account); inserts via `InsertReconstruction`; returns the id. |
| `SimulationManager.InsertReconstruction` | `tx`, `reconstruction` | Func<int> | Checks name and study exists, creates Uid and portable path, applies the default rule (first or marked), inserts; returns a delegate that fills the object after commit. |
| `SimulationManager.SetDefaultReconstruction` | `id` | void | Makes it the study's default. |
| `SimulationManager.RenameReconstruction` | `id`, `name` | void | Validates and renames; not audited. |
| `SimulationManager.DeleteReconstruction` | `id` | void | Edit access plus study delete rule; deletes the row, promotes the newest remaining one if it was default, then deletes its folder; unknown id does nothing. |
| `SimulationManager.StudyOf` | `tx`, `reconstructionId` | int | Owning study id or `InvalidOperationException`. |
| `SimulationManager.ClearDefault` | `tx`, `studyId` | void | Clears the default flag. |
| `SimulationManager.ReadReconstruction` | `r` | SimulationReconstruction | Row mapper. |

### SimulationRecords.cs

`Models/Simulation/SimulationRecords.cs` · 146 lines

Plain data types of simulation storage: enums for quality, state and study-group kind, and the row classes `Phantom`, `SimulatedUnit`, `SimulatedStudy`, `SimulationReconstruction`, plus the `UserSimulationSettings` record.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SimulationQuality` (enum) | - | - | Preview, Realistic. |
| `SimulatedStudyState` (enum) | - | - | Draft, Running, Complete, Failed, Interrupted. |
| `StudyGroupKind` (enum) | - | - | Compare, Sweep. |
| `Phantom` | - | - | State properties: `Id`, `Uid`, `Name`, `Description`, `BasedOnKey`, `DefinitionJson`, `CreatedBy`, `CreatedAt`, `ModifiedAt`. |
| `SimulatedUnit` | - | - | State properties: `Id`, `Uid`, `Name`, `Modality`, `BasedOnKey`, `SourceUnitId`, `SourceLabel`, `ParametersJson`, `PhysicsJson`, `CreatedBy`, `ModifiedAt`. |
| `UserSimulationSettings` (record) | `Layout`, `AutoPreview`, `LastTab`, `LayoutHintSeen` | - | Preferences; `Default` is Ribbon, preview on, no tab, hint unseen. |
| `SimulatedStudy` | - | - | State properties for the row: ids, name, phantom/unit links and snapshots, placement/parameters/physics JSON, quality, seed, fingerprint, group fields, notes, state, error, raw bytes, demo flag, creator and dates. |
| `SimulationReconstruction` | - | - | State properties: `Id`, `Uid`, `StudyId`, `Name`, `ParametersJson`, `Path`, `IsDefault`, `SizeBytes`, `FileCount`, `CreatedAt`. |

### SimulationSchema.cs

`Models/Simulation/SimulationSchema.cs` · 104 lines

Creates the simulation tables (additive, idempotent) before the sync schema step: `Phantoms`, `SimulatedUnits`, `UserSimulationSettings` (one row per user, unique UserID), `SimulatedStudies` (own Uid, CHECKs allowing at most one phantom and one unit source, indexes on phantom, unit, group) and `SimulationReconstructions` (own Uid, index on StudyID, unique partial index so only one default per study).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SimulationSchema.CreateTables` | - | void | Opens a connection and runs the CREATE TABLE/INDEX IF NOT EXISTS statements. |

### StudySettings.cs

`Models/Simulation/StudySettings.cs` · 347 lines

The set-up of one simulated study (technique, geometry, detector, kernel, reconstruction method and strength, physics, quality, phantom placement) with JSON persistence into `ParametersJson`, `PhysicsJson` and `PlacementJson` (camelCase, nulls omitted; FBP method is not stored). Also `StudyPhysics` and `ScanPreset`, the editable scan presets (seven Siemens-style protocol examples).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `StudyPhysics` (record) | `Scatter`, `ScatterCorrection`, `BoneCorrection`, `Noise`, `AntiScatterGrid` | - | Physics toggles. |
| `StudySettings` (record) | - | - | State properties: `Kv`, `MAs`, `RotationTimeS`, `Bowtie`, `Rows`, `RowWidthMm`, `SliceThicknessMm`, `SliceCount`, `SliceSpacingMm`, `SliceCentreZMm`, `FieldOfViewMm`, `Kernel`, `Method`, `IrStrength`, `ElectronicNoiseCounts`, `Physics`, `Quality`, `Placement`; consts `MaxModuleSpacingMm` 40, `DefaultSliceThicknessMm` 5, `DefaultFieldOfViewMm`, `DefaultKernel` "Br40f". |
| `StudySettings.MaxSlices`, `TooManySlicesMessage` | - | consts | 64, the most slices one series may have (Set-up's Slices field, Reconstruct... and the request mapper), and its message ({0} the count). |
| `StudySettings.SliceCountProblem` | `count` | string? | `TooManySlicesMessage` for a count over `MaxSlices`, else null. |
| `StudySettings.SliceRangeMm` | - | double | First slice centre to last, mm (0 for one slice). |
| `StudySettings.SliceCentresMm` | - | IReadOnlyList<double> | Slice centres: `SliceCount` (min 1) slices `SliceSpacingMm` apart around `SliceCentreZMm`. |
| `StudySettings.Defaults` | `unit` (SimulatedUnitDefinition), `unitPhysics`, `phantom` | StudySettings | New-study set-up from a CT unit (throws if not CT); with a phantom, one slice per module centre. |
| `StudySettings.WithModuleSlices` | `phantom` | StudySettings | Sets count, spacing and centre from the module centres; unchanged if none or spacing is above 40 mm or not positive. |
| `StudySettings.ModuleCentresZMm` | `phantom`, `placement` | IReadOnlyList<double> | Scanner z of each module centre (built solid bounds), sorted. |
| `StudySettings.ParametersJson` / `PhysicsJson` / `PlacementJson` | - | string | Serialise the three columns. |
| `StudySettings.Read` | `parametersJson`, `physicsJson`, `placementJson`, `quality`, `defaults` | StudySettings | Each missing/unreadable value comes from `defaults`; IR strength outside 1-5 is ignored. |
| `StudySettings.Parse<T>` | `json` | T? | JSON read returning null on error. |
| `ParametersDto` / `PhysicsDto` / `PlacementDto` | - | - | Private nullable DTOs for the three columns. |
| `ScanPreset` (record) | `Name`, `Kv`, `MAs`, `Bowtie`, `Kernel`, `SliceThicknessMm`, `FieldOfViewMm`, `Method`, `Strength` | - | A scan preset; consts `AssumedMethodNote`. |
| `ScanPreset.All` | - | IReadOnlyList<ScanPreset> | The seven presets. |
| `ScanPreset.IrStrength` / `ProtocolMethodText` / `MethodText` / `Tip` | - | int / string | Strength (default 3), protocol text, short method text and tooltip. |
| `ScanPreset.ApplyTo` | `settings`, `bowties`, `phantom` | StudySettings | Applies kV, mAs, kernel, thickness, spacing, field, method, strength (bowtie only if the unit has it); module slices when a phantom is given. |
| `ScanPreset.Matches` | `settings` | bool | True when kV, mAs, bowtie, kernel, thickness and field equal the preset's. |
| `ScanPreset.Matching` | `settings` | ScanPreset? | First matching preset or null. |

### UserSimulationSettingsManager.cs

`Models/Simulation/UserSimulationSettingsManager.cs` · 84 lines

Owner of `UserSimulationSettings` (one row per account, UserID unique, deterministic Uid computed from the account's Uid). Every read/write uses the signed-in account from `GlobalConfig.currentUser`; writes need edit access; not audited.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `UserSimulationSettingsManager.Table` | - | const | "UserSimulationSettings". |
| `UserSimulationSettingsManager.Get` | - | UserSimulationSettings | Row of the signed-in user; defaults when none, nobody signed in or the table is missing. |
| `UserSimulationSettingsManager.Save` | `settings` | bool | Upsert (insert with deterministic Uid, update on UserID conflict); false when nobody is signed in. |
| `UserSimulationSettingsManager.SetLayout` | `layout` | bool | Saves current settings with a new workspace. |
| `UserSimulationSettingsManager.SettingsUid` | `userUid` | string | `SyncUid.Deterministic(Table, userUid)`. |
| `UserSimulationSettingsManager.ForgetUser` | `transaction`, `userId` | void | Deletes the user's row (ignores a missing table). |
| `UserSimulationSettingsManager.ParseLayout` | `stored` | SimulationLayout | Parsed name, or Ribbon for unknown/empty. |

## Models/Testing

| File | Lines |
|---|---|
| [InstrumentManager.cs](#instrumentmanagercs) | 265 |
| [LatestResults.cs](#latestresultscs) | 102 |
| [ReportDeliveries.cs](#reportdeliveriescs) | 99 |
| [SessionMode.cs](#sessionmodecs) | 14 |
| [TestEvaluator.cs](#testevaluatorcs) | 148 |
| [TestInstrument.cs](#testinstrumentcs) | 229 |
| [TestIssues.cs](#testissuescs) | 296 |
| [TestManager.cs](#testmanagercs) | 634 |
| [TestProtocol.cs](#testprotocolcs) | 292 |
| [TestProtocolService.cs](#testprotocolservicecs) | 164 |
| [TestSchedule.cs](#testschedulecs) | 264 |
| [TestSession.cs](#testsessioncs) | 207 |
| [TestSessionFactory.cs](#testsessionfactorycs) | 398 |
| [TestStatistics.cs](#teststatisticscs) | 159 |
| [UnitWork.cs](#unitworkcs) | 160 |

### InstrumentManager.cs

`Models/Testing/InstrumentManager.cs` · 270 lines

Static SQLite manager for test equipment and for the instruments each test session used. Owns tables `TestInstruments` (one row per instrument, with calibration, retirement and, from shielding verification phase 6, check-source and meter-range columns added by `Db.EnsureColumns`) and `TestSessionInstruments` (per-session copy of name, make/model, serial and calibration due date, primary key SessionID+InstrumentID). Writes call `ClientAccess.EnsureCanEdit()` and record in the audit trail (entity `TestInstrument`); session instruments are written inside the session's own save transaction.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `InstrumentManager` (static class) | - | - | Storage and rules for `TestInstrument` rows and `SessionInstrument` copies. |
| `InstrumentManager.CreateTables` | - | void; creates tables | Creates `TestInstruments` and `TestSessionInstruments` if missing, then adds the columns Nuclide, Activity, ActivityUnit, ActivityReferenceDate, ActivityReferenceTime, MaxReading, ReadingUnit to `TestInstruments` with `Db.EnsureColumns` when they are absent. |
| `InstrumentManager.Columns` (const) | - | string | The column list (21 columns, ActivityReferenceTime last) that `Read` indexes positionally. |
| `InstrumentManager.Read` | `r` (SqliteDataReader) - row in `Columns` order | `TestInstrument` | Maps a row to the model; `Retired` becomes `IsRetired`, activity reference time is parsed by `ReferenceTimes.Parse`. |
| `InstrumentManager.GetInstruments` | `includeRetired` (bool) - include retired ones | `List<TestInstrument>` | Reads instruments ordered by name (NOCASE) then serial; retired ones excluded unless asked for. |
| `InstrumentManager.GetInstrument` | `id` (int) - instrument id | `TestInstrument?` | Reads one instrument by id, null when absent. |
| `InstrumentManager.GetCheckSources` | - | `List<TestInstrument>` | Non-retired instruments whose Category equals `TestInstrument.CheckSourceCategory`, name order. |
| `InstrumentManager.FieldProblem` | `instrument` (TestInstrument) | string? - message or null | Validates the check-source/meter fields: activity > 0 and needs a known unit (`ActivityUnits.All`), reference time valid (`ReferenceTimes.IsValid`), max reading > 0 and needs a known unit (`ReadingUnits.All`). |
| `InstrumentManager.Save` | `instrument` (TestInstrument) - new (Id null) or existing | void; sets `instrument.Id`, `CreatedDate`, `ModifiedDate` | Requires edit access; throws `ArgumentException` for a blank name, a due date before the calibration date, or a `FieldProblem`; throws `InvalidOperationException` when an update touches no row (the instrument was deleted meanwhile). In one transaction inserts (reads the new id with `last_insert_rowid()`, audit Created) or updates (audit `RecordChanges` per field against a copy read before). Dates stored as date-only; numbers audited in invariant culture. |
| `InstrumentManager.Entity` (const) | - | string "TestInstrument" | Audit-trail entity name. |
| `InstrumentManager.DateText` | `date` (DateTime?) | string? | `yyyy-MM-dd` invariant text for audit values. |
| `InstrumentManager.UsageCount(int)` | `instrumentId` (int) | int | Opens a connection and counts uses. |
| `InstrumentManager.UsageCount(SqliteConnection,int)` | `connection`, `instrumentId` | int | Counts `TestSessionInstruments` rows plus, when the `ShieldingVerifications` table exists (checked in `sqlite_master`), verifications using it as source or meter. |
| `InstrumentManager.Delete` | `instrumentId` (int) | void | Requires edit access; throws `InvalidOperationException` when the instrument was used ("Retire it instead"); otherwise deletes the row and records an audit Deleted entry in one transaction. |
| `InstrumentManager.GetCalibrationsDue` | `today` (DateTime) | `List<CalibrationDueItem>` | Active instruments whose `StateOn(today)` is not Current, ordered Expired, DueSoon, other, then by due date (null last). |
| `InstrumentManager.GetSessionInstruments` | `connection`, `sessionId` (int) | `List<SessionInstrument>` | Reads the session's instrument copies ordered by name. |
| `InstrumentManager.GetSessionInstruments` (internal) | `transaction`, `sessionId` (int) | `List<SessionInstrument>` | The same query inside a session's save or sign transaction (WP-68). |
| `InstrumentManager.SaveSessionInstruments` | `transaction`, `sessionId`, `instruments` (IEnumerable<SessionInstrument>) | void | Deletes the session's rows and inserts one row per distinct InstrumentId (first wins), storing name, make/model, serial, due date. Called inside the session save. |
| `InstrumentManager.CalibrationProblem` | `instruments`, `testDate` (DateTime), `record` (string) - noun in the message | string? | Message listing instruments whose calibration was expired on `testDate` (name, serial, due date in the current culture) or null when none. |

### ReportDeliveries.cs

`Models/Testing/ReportDeliveries.cs` · 99 lines

Records when a signed test's report was sent to the site and when the site acknowledged it. Table `ReportDeliveries` (ID, SessionID unique, SentDate, AcknowledgedDate) is separate because a signed session is locked. Changes are audited against entity `TestSession` as ReportSentDate / ReportAcknowledgedDate. Used by `UnitWork` (work state "Report sent") and `UnitTestingViewModel`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReportDelivery` (record) | `SessionId` (int), `SentDate` (DateTime), `AcknowledgedDate` (DateTime?) | - | One delivery; `IsAwaitingAcknowledgement` is true while `AcknowledgedDate` is null. |
| `ReportDeliveries` (static class) | - | - | Reads and writes deliveries. |
| `ReportDeliveries.CreateTables` | - | void | Creates the table if missing. |
| `ReportDeliveries.ForUnit` | `unitId` (int) | `Dictionary<int, ReportDelivery>` by session id | Deliveries of the unit's sessions (join to `TestSessions` on UnitID). |
| `ReportDeliveries.All` | - | `Dictionary<int, ReportDelivery>` | Every delivery. |
| `ReportDeliveries.Read` | `sql` (string), `parameters` | `Dictionary<int, ReportDelivery>` | Runs the query; a missing SentDate becomes `DateTime.MinValue`; only a "no such table" `SqliteException` returns an empty dictionary; any other database error propagates. |
| `ReportDeliveries.MarkSent` | `sessionId` (int), `date` (DateTime) | void | Edit access required; throws `InvalidOperationException` unless the session has `SignedDate`; upserts SentDate (date only) in a transaction and audits old and new values. A second call changes the date; throws `ArgumentException` when the new date is after an existing acknowledged date. |
| `ReportDeliveries.MarkAcknowledged` | `sessionId`, `date` | void | Edit access required; throws if there is no delivery row ("Mark the report as sent first") or `date` is before the sent date (`ArgumentException`); updates AcknowledgedDate and audits. |
| `ReportDeliveries.Day` | `date` (DateTime) | string | `yyyy-MM-dd` invariant text for audit values. |

### SessionMode.cs

`Models/Testing/SessionMode.cs` · 14 lines

Enum telling the testing dialog how to run a session.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SessionMode` (enum) | - | - | `Normal` (readings saved, can complete and export) and `Trial` (dialog on a draft suite version: nothing saved, Save Draft/Complete/Export PDF hidden, closing discards). |

### TestEvaluator.cs

`Models/Testing/TestEvaluator.cs` · 148 lines

The legacy (protocol-based) test result evaluation, still used by the session editor and report tables for old protocols, plus the shared status strings.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TestStatus` (static class) | - | - | Status strings `Pass`, `Fail`, `Incomplete`, `Not performed`, `Recorded`; checklist answers `Pass`, `Fail`, `N/A`; `ItemChoices`. |
| `TestStatus.Overall` | `statuses` (IEnumerable<string?>) | string | Fail if any failed; Incomplete if any is incomplete or null; Pass if any Pass or Recorded; otherwise Incomplete (also for an empty list). |
| `TestEvaluation` (record) | `Value` (double?), `Status`, `Detail` | - | Outcome of one test; `Passed`. |
| `TestEvaluator.TargetKey` | `inputId` | string | `id:target`. |
| `TestEvaluator.Target` | `input` (TestInput), `values` | double? | The entered target (parsed with `TestFormat.TryParse`) or the protocol's nominal value. |
| `TestEvaluator.Evaluate` | `test` (TestDefinition), `values`, `notPerformed` | `TestEvaluation` | Not performed short-circuits; checklists via `EvaluateChecklist`, others via `EvaluateNumeric`. |
| `TestEvaluator.EvaluateChecklist` (private) | `test`, `values` | `TestEvaluation` | Fail when any item failed, Incomplete when any is blank, else Pass. |
| `TestEvaluator.EvaluateNumeric` (private) | `test`, `values` | `TestEvaluation` | Needs every input read (else Incomplete). Method decides the value: percent error (worst reading, targets must be non-zero), deviation (worst), CoV (SD/mean, needs 2+ readings and non-zero mean), linearity ((max-min)/(max+min) of reading per target), else the average. Pass/Fail from the value rounded to `Decimals` (0-6) within the limits (1e-9 tolerance). |

### TestInstrument.cs

`Models/Testing/TestInstrument.cs` · 229 lines

A piece of test equipment with calibration (and check-source or meter data), the calibration state logic, and the small records built from it.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `CalibrationState` (enum) | - | - | NotRecorded, Expired, DueSoon (within 30 days), Current. |
| `TestInstrument` (class) | - | - | Consts `DueSoonDays`, `CheckSourceCategory`, `SurveyMeterCategory`; lists `Categories`, `ReadingCategories`. State properties: `Id`, `Name`, `Category`, `Make`, `Model`, `SerialNumber`, calibration date/due/by/certificate, `Notes`, `IsRetired`, check-source `Nuclide`, `Activity`, `ActivityUnit`, `ActivityReferenceDate`, `ActivityReferenceTime`, meter `MaxReading`, `ReadingUnit`, created/modified dates. |
| `TestInstrument.Clone` / `CopyFrom` | `other` (TestInstrument) for `CopyFrom` | TestInstrument / void | As `Sites.Clone` / `CopyFrom`, for the instrument editor (reflection test covers every property). |
| `TestInstrument.ActivityReferenceMoment` | - | DateTime? | Reference date combined with the time of day (null without a date). |
| `TestInstrument.MakeModel` / `Label` / `CalibrationDateDisplay` / `CalibrationDueDisplay` | - | string | Display helpers (current culture). |
| `TestInstrument.IsCheckSource` | - | bool | Category equals the check source category. |
| `TestInstrument.ActivityMBq` | - | double? | Reference-date activity in MBq. |
| `TestInstrument.ActivityOn` | `at` (DateTime, local) | double? | Activity at `at` in the source's unit, decay-corrected from the reference moment (from the start of the reference day when no time is recorded); the plain activity when there is no reference date; null without activity or when the nuclide is unknown. |
| `TestInstrument.ActivityMBqOn` | `at` | double? | The same in MBq. |
| `TestInstrument.ActivityDisplay` | - | string | "10 µCi on 2020-01-01" or an em dash. |
| `TestInstrument.InventoryDetail` | - | string | For check sources "Cs-137 · 9.62 µCi today"; for meters "Max 1000 µSv/h"; else empty. |
| `TestInstrument.FormatActivity` / `FormatNumber` | activity, unit / number | string | Three significant figures with unit; "#,0" from 100 up, else "G3". |
| `TestInstrument.StateOf` | `due` (DateTime?), `day` | `CalibrationState` | NotRecorded without a date; Expired when the due date is before the day; DueSoon within 30 days; else Current. |
| `TestInstrument.StateOn` / `IsExpiredOn` | `day` | state / bool | For this instrument. |
| `TestInstrument.StateText` | `state`, `due`, `day` | string | "Calibration expired d", "due today", "due tomorrow", "due in n days", "Calibrated until d", "not recorded". |
| `TestInstrument.StatusText` | - | string | "Retired" or the state text for today. |
| `TestInstrument.ToSessionInstrument` | - | `SessionInstrument` | Snapshot (id, name, make/model, serial, calibration due) stored on a session. |
| `SessionInstrument` (record) | `InstrumentId`, `Name`, `MakeModel?`, `SerialNumber?`, `CalibrationDue?` | - | The instrument as it was when used; `CalibrationDueDisplay` ("Not recorded" when null). |
| `CalibrationDueItem` (record) | `Instrument`, `State`, `Today` | - | Dashboard row: `Label`, `Detail` (category and make/model), `StateText`, `IsExpired`. |

### TestIssues.cs

`Models/Testing/TestIssues.cs` · 296 lines

Follow-ups of failed results. Declares the `TestIssue` record and the static `TestIssues` manager that owns the `TestIssues` table (`ID, SessionID, TestID, TestName, Severity, NotifiedDate, Responsible, OpenedDate, ResolvedDate, Resolution, RetestSessionID`, unique on `(SessionID, TestID)`, plus `VerificationID` added by `Db.EnsureColumns`). A session failure issue uses the session id; a shielding-verification follow-up uses SessionID 0 and a `verification:{id}:...` TestID. Issues are opened automatically when a completed test (or verification) is saved, edited or resolved later, and every change is written to the audit trail with a deterministic sync Uid from `SyncStore`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TestIssue` (record) | Id, SessionId, TestId, TestName, Severity, NotifiedDate, Responsible, OpenedDate, ResolvedDate, Resolution, RetestSessionId, UnitId (default 0) | - | One follow-up row; `IsOpen` is true while `ResolvedDate` is null. UnitId is filled only by `Get`. |
| `TestIssues` (static class) | - | - | Constants `Minor`/`Major`/`Critical`, `Severities` list, table access. |
| `TestIssues.CreateTables` | - | void | Creates `TestIssues` if missing; adds `VerificationID` when the column is absent. |
| `TestIssues.VerificationTestId` | `verificationId` (int), `barrierKey` (string) | string | Builds `verification:{id}:{barrierKey}` with invariant formatting. |
| `TestIssues.Columns` / `Read` | `r` (SqliteDataReader) | TestIssue | Column list of 11 fields; `Read` maps a row, taking UnitId from column 11 only when the reader has 12 fields (else 0), defaults severity to Major and dates to MinValue. |
| `TestIssues.Get` | `unitId` (int?) - restrict to one unit; `includeResolved` (bool) | List<TestIssue> | Joins TestIssues to TestSessions (when VerificationID is null) and ShieldingVerifications; unit comes from whichever matched (COALESCE); only rows with an owner are returned; open-only by default; ordered by OpenedDate, ID. |
| `TestIssues.OpenForFailures` | `session` (TestSession), `now` (DateTime) | int - number opened | Opens its own transaction and calls the transaction overload. |
| `TestIssues.OpenForFailures` (internal) | `transaction`, `session`, `now` | int - number opened | Inside the caller's transaction (`TestManager.SaveSession`, WP-68), for each counted result (`CountedResults`, so a row kept for a left-out test, `LeftOutByRules`, opens none; WP-69, D139) with status Fail and no existing (SessionID, TestID) issue, inserts a Major issue with a Uid from `SyncStore.TestIssueUid` and audits `Created`. Returns 0 for an unsaved session. No access check (called from `SaveSession`); the caller commits. |
| `TestIssues.OpenTestIds` | `sessionId` (int?) | IReadOnlySet<string> | Test ids of the session's open follow-ups; empty for null. |
| `TestIssues.OpenForVerification` | `verification` (ShieldingVerification), `now` (DateTime) | int - number opened | Opens its own transaction and calls the transaction overload. |
| `TestIssues.OpenForVerification` (internal) | `transaction`, `verification`, `now` | int - number opened | Inside the caller's transaction (`ShieldingVerificationManager.Save`, WP-68; the caller commits). Returns 0 unless the verification is saved and complete. For every barrier opens a follow-up per void (`VerificationVoidTestId`), then one for the barrier when its result is Fail unless it fails only because of voids (thickness and inspection not Fail and voids exist). Uses local function `Open`. |
| `TestIssues.OpenForVerification.Open` (local) | `testId`, `name` (string) | bool | Skips when a SessionID 0 issue with that TestID exists; otherwise inserts (with VerificationID and Uid) and audits `Created`. |
| `TestIssues.VerificationVoidTestId` | `verificationId` (int), `voidKey` (string) | string | Builds `verification:{id}:void:{voidKey}`. |
| `TestIssues.Update` | `issueId` (int), `severity` (string), `responsible` (string?), `notifiedDate` (DateTime?) | void | Requires edit rights; rejects unknown severity (ArgumentException) and missing issue (InvalidOperationException); blank responsible becomes null; updates the row and audits changed Severity/Responsible/NotifiedDate (dates as invariant yyyy-MM-dd). |
| `TestIssues.Resolve` | `issueId` (int), `resolution` (string), `now` (DateTime) | void | Requires edit rights and non-blank text; throws if the issue is already resolved or gone; sets ResolvedDate and trimmed Resolution; audits `Changed` for ResolvedDate only. |
| `TestIssues.RetestLinkProblem` | `originalSessionId`, `unitId`, `retestSessionId` (int?) | string? | Why the link would be refused (a retest of itself, or the original is not a test of that unit), or null; `TestSessionEditorViewModel` checks it before saving. |
| `TestIssues.LinkRetest` | `originalSessionId`, `retestSessionId` (int) | int - issues linked | `EnsureCanEdit`; InvalidOperationException when the two are the same session or unless both exist and are of the same unit; in one transaction sets `RetestSessionID` on every issue of the original session that has none yet, with one audit row each (field RetestSession, the retest's type and date). |
| `TestIssues.RecordDeleted` (internal) | `transaction`, `where`, parameters | void | A Deleted row (field TestName) for each follow-up matching the filter, written before the caller deletes them (session, verification and unit deletion). |

### TestManager.cs

`Models/Testing/TestManager.cs` · 634 lines

Static SQLite storage for test sessions and results. Owns tables `TestSessions` (with Version, SignedBy/Credentials/Date, RetestOfSessionID and later-added suite stamp columns `SuiteVersionID, ReleaseID, OverrideMake, OverrideModel, AssignmentSource, ReportTemplate`, `UnitAttributes`, `TemplateVersionID`) and `TestResults` (value, unit, limits, `InputData` JSON, `SortOrder`), plus indexes. Optional columns are detected at run time because the suite seeder adds them after the backup. A signed session is locked: changes need `AmendmentReason` and bump `Version`. Saves run in one transaction, replace all result rows, update the unit's `LastTested`/`CurrentStatus`, and write audit entries; failed counted results of a completed session open issues in the same transaction (WP-68).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TestManager.CreateTables` | - | void | Creates both tables, adds Version/SignedBy/SignedCredentials/SignedDate/RetestOfSessionID when missing, creates `IX_TestSessions_Unit` and `IX_TestResults_Session`. |
| `TestManager` constants | - | - | `BaseSessionColumns` (18 columns), `StampColumns`, `UnitAttributesColumn`, `TemplateVersionColumn` and their indexes (`BaseSessionColumnCount` 18, `UnitAttributesIndex` 24, `TemplateVersionIndex` 25), `FormulaRulesColumn` (WP-69, always selected last and read by name), `ResultColumns`. |
| `TestManager.HasFormulaRulesColumn` | `connection` | bool | True when `FormulaRules` exists (added with the suite schema). |
| `TestManager.HasTemplateVersionColumn` | `connection` | bool | True when UnitAttributes and TemplateVersionID columns both exist. |
| `TestManager.HasStampColumns` | `connection` | bool | True when `SuiteVersionID` exists (PRAGMA table_info). |
| `TestManager.HasUnitAttributesColumn` | `connection` | bool | True when `UnitAttributes` exists. |
| `TestManager.SessionColumns` | `connection` | string | The SELECT column list for the columns that exist (base, +stamp, +UnitAttributes, +TemplateVersionID), then `FormulaRules` last when it exists. |
| `TestManager.ReadSession` | `r` (reader) | TestSession | Maps base columns; reads stamp columns when the field count is above 18, UnitAttributes at index 24 and TemplateVersionID at 25 when present; `FormulaRules` from the last column when it is named so, else null (the original rules). Defaults: TestDate today, TestType "Other", Status Draft, Version 1. |
| `TestManager.ReadResult` | `r` (reader) | TestResult | Maps a result row, parsing `InputData` through `TestResult.InputsFromJson`; the `:leftOutByRules` key becomes `LeftOutByRules` and is removed from `Inputs`. |
| `TestManager.GetSessions` | `unitId` (int) | List<TestSession> | The unit's sessions without results, newest first (TestDate DESC, ID DESC). |
| `TestManager.GetLatestCompleted` | `unitId` (int) | TestSession? | Finds the newest Complete session id and loads it with results; null when none. Does not exclude retests. |
| `TestManager.GetPreviousCompleted` | `unitId`, `excludeSessionId` (int?), `onOrBefore` (DateTime) | TestSession? | Newest Complete session of the unit, other than the excluded one, with TestDate up to the end of the given day; loads results. |
| `TestManager.GetSession(int)` | `sessionId` | TestSession? | Opens a connection and loads one session. |
| `TestManager.GetSession(connection, int)` | `connection`, `sessionId` | TestSession? | Loads the session row, its results (SortOrder, ID) and its instruments via `InstrumentManager.GetSessionInstruments`; null if the row is missing. |
| `TestManager.GetSession(transaction, columns, int)` (private) | `transaction`, `columns` (SessionColumns, read before the transaction), `sessionId` | TestSession? | The same reads inside a save's or sign's write transaction (WP-68). |
| `TestManager.AfterStoredRead` (internal, test seam) | - | `AsyncLocal<Action<SqliteTransaction>?>` | Test suite only: run inside `SaveSession`'s and `Sign`'s write transaction straight after the stored row is read and checked (WP-68). Always null in the app. |
| `TestManager.SaveSession` | `session` (TestSession) | void; sets `session.Id` for a new one | Requires edit rights. A Complete session whose instruments have a calibration problem throws InvalidOperationException. Recomputes `OverallResult` over `CountedResults` (not rows kept for left-out tests), stamps Created/Modified (UTC). Opens its write transaction (BEGIN IMMEDIATE) first and reads the stored row inside it (WP-68). A session with an id that no longer has a row throws InvalidOperationException ("That test no longer exists."); a stored session with newer rules (`HasNewerRules`) throws InvalidOperationException with `FormulaRuleSets.NewerRulesText` (WP-69, D139). If the stored row is signed, requires AmendmentReason and bumps Version while keeping the signature; otherwise clears signature fields. Builds INSERT or UPDATE with whichever stamp/attribute/template columns exist (TemplateVersionID is kept from the stored row; `FormulaRules` is 2 on every save except a stored Complete or signed session saved without an amendment, which keeps its value; D139), deletes and re-inserts results with sequential SortOrder, saves instruments, updates unit status, writes audit, opens issues for failures when complete (`TestIssues.OpenForFailures(transaction, …)`, counted results only), then commits: the follow-ups commit with the save or not at all (WP-68). |
| `TestManager.WriteAudit` | `transaction`, `session`, `before` (TestSession?), `at` | void | New session: one `Created` entry with unit label, type, date. Existing: field diffs (TestDate, TestType, Physicist, ProtocolName/Version, Status, OverallResult, Notes, Instruments, FormulaRules), result diffs, and for a locked session `Amended` entries for Version and Reason. |
| `TestManager.AuditDate` (private) | `date` | string | yyyy-MM-dd in the invariant culture: the test date in audit text (A09-09, D131); screens keep `TestSession.TestDateDisplay`. |
| `TestManager.InstrumentNames` | `session` | string | Sorted, comma-joined instrument names with serial numbers, used for the audit diff. |
| `TestManager.RecordResultChanges` | `transaction`, `sessionId`, `before`, `after`, `at` | void | Per TestId (case-insensitive): `Created` for new, field diffs (ResultValue "R" format, Status, limits, Notes, Inputs JSON) for kept, `Deleted` for removed results. Local `Text` formats doubles invariantly. |
| `TestManager.Sign` | `sessionId`, `signedBy`, `credentials` (string), `at` (DateTime?) | void | Requires edit rights and non-blank name/credentials; reads the session inside its write transaction, which must exist, be Complete and unsigned, and not have newer formula rules (`HasNewerRules`: InvalidOperationException with `FormulaRuleSets.NewerRulesText`; D139); sets signature columns (UTC now by default) with `AND SignedDate IS NULL` and audits `Signed`. 0 rows (signed elsewhere) throws InvalidOperationException `SignedElsewhere` and nothing is written (WP-68). |
| `TestManager.SignedElsewhere` (internal const) | - | string | "This test was signed or changed elsewhere. Close it, open it again and check it before signing." |
| `TestManager.DeleteSession` | `sessionId` | void | Requires edit rights; refuses a signed session and one with newer formula rules (`FormulaRuleSets.NewerRulesText`). In one transaction runs the internal overload and refreshes the unit status. |
| `TestManager.DeleteSession` (internal) | `transaction`, `sessionId` | void | Refuses a signed session (InvalidOperationException) and a session with newer formula rules (`FormulaRuleSets.NewerRulesText`). Writes its rows first: the session's Deleted row (unit label, type and `AuditDate` of the stored date), one per follow-up (`RecordDeleted`), and an unlink row (field `RetestSession` on each follow-up, `RetestOfSession` on each session, old value the session's type and date) for each link to it that is cleared. Then deletes results, instruments, follow-ups (a Deleted row each) and report deliveries of the session, clears RetestSessionID/RetestOfSessionID references, unlinks image series, and deletes the session. Also used by `EquipmentManager.DeleteUnit`; the caller clears dangling calendar links once. |
| `TestManager.CountNewerRules` (internal) | `transaction`, `unitId` | long | The unit's test sessions with `FormulaRules` above `NewestStored` (0 without the column); `EquipmentManager.DeleteUnit` refuses the unit when any. |
| `TestManager.UpdateUnitStatus` | `transaction`, `unitId` | void | Sets `Units.LastTested` to the newest Complete TestDate and `CurrentStatus` to that session's OverallResult (NULL when none). |
| `TestManager.NotLeftOutByRules` (internal const) | - | string | SQL condition on a result row `r`: not a row kept for a left-out test (`InputData` holding `":leftOutByRules":"true"`); used by `GetResults`, `CountStoredResults` and `DashboardCharts.FailedResultsSql` (D139). |
| `TestManager.GetResults` | `unitIds` (IReadOnlyCollection<int>?) | List<ResultPoint> | Flat results of Complete sessions, oldest first; empty list for an empty collection, all units for null; ids are inlined as integers. Leaves out rows kept for left-out tests (`InputData` holding `":leftOutByRules":"true"`). |
| `TestManager.CountStoredResults` | `testIds` (IReadOnlyCollection<string>), `modality` (string?) | (int Results, int Units) | Counts Complete-session results whose TestID (NOCASE) is in the set and the distinct units; optional modality filter in memory via `Modalities.Is`; (0,0) for an empty set. Rows kept for left-out tests (`LeftOutByRules`, SQL `NotLeftOutByRules`, also used by `GetResults`) do not count. |
| `TestManager.IdParameters` | `ids`, `parameters` (List) | string | Adds one `$tidN` parameter per distinct id (case-insensitive) and returns the comma-joined names. |

### TestProtocol.cs

`Models/Testing/TestProtocol.cs` · 292 lines

The JSON-backed legacy protocol model and helpers shared by the editor, charts and reports: `TestProtocol` (per-modality list of `TestDefinition`), `TestMethods` constants, `TestDefinition`, `TestInput`, `TestLimits`, `TestSample`, `TestWalkthrough`, `WalkthroughStep` with its JSON converter, `ManufacturerNote` and the `TestFormat` number/limit formatters. Loaded by `TestProtocolService`; nothing here touches the database.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TestProtocol` (class) | - | - | State: Version, UnitType, Name, Description, Equipment, GeneralNotes, Tests, `SourceFile` (not serialised). |
| `TestProtocol.Find` | `id` (string?) | TestDefinition? | Case-insensitive lookup of a test by id. |
| `TestProtocol.Validate` | - | IReadOnlyList<string> | Problems that block use: missing unitType, no tests, duplicate ids, blank id, unknown method, no inputs, missing nominal values for target-based methods. Throws NRE if a list is null. |
| `TestMethods` (static class) | - | - | Method names `value`, `percentError`, `deviation`, `cov`, `linearity`, `checklist` and `All`. |
| `TestMethods.Is` | `method` (string?), `name` | bool | Case-insensitive equality. |
| `TestMethods.NeedsTarget` | `method` | bool | True for percentError, deviation, linearity. |
| `TestDefinition` (class) | - | - | State: Id, Name, Section, Reference, Method, ResultUnit, Decimals, Inputs, Limits, Criteria, Sample, Walkthrough, `FormulaUsesTargets`; derived `IsChecklist`, `HasTargets`, `LimitText`. |
| `TestDefinition.FormatResult` | `value` (double?) | string | `TestFormat.Number` with the test's decimals. |
| `TestInput` / `TestLimits` / `TestSample` / `TestWalkthrough` / `ManufacturerNote` data | - | - | Plain data: input id/label/nominal/unit; limit Min/Max; demo-data Spread/Bias/Absolute/Scale; walkthrough Purpose/Equipment/Steps/Notes/ManufacturerNotes; note Make/Model/Note. |
| `WalkthroughStep` (class) | - | - | A step with Text, Image (path under Assets) and Caption; JSON-converted by `WalkthroughStepConverter`. |
| `WalkthroughStep.From` | `text` (string?) | WalkthroughStep | A text-only step. |
| `WalkthroughStep.ToString` | - | string | The text or empty. |
| `WalkthroughStepConverter.Read` | `reader`, `typeToConvert`, `options` | WalkthroughStep? | Null token gives null; a string is a text-only step; an object is read member by member (case-insensitive text/image/caption, unknown members skipped); other tokens throw JsonException. |
| `WalkthroughStepConverter.ReadText` | `reader` | string? | Reads a string or null, else JsonException "Must be a string." |
| `WalkthroughStepConverter.Write` | `writer`, `value`, `options` | void | Writes an object with only the non-null members. |
| `ManufacturerNote.AppliesTo` | `make`, `model` (string?) | bool | True when make matches (trimmed, case-insensitive) and the note has no model or the model matches. |
| `ManufacturerNote.Heading` | - | string | "Make (all models)" or "Make Model". |
| `TestFormat.Number` | `value` (double?), `decimals` (int) | string | An em dash for null, NaN or infinity; rounds with decimals clamped 0-6, avoids "-0", formats in the current culture. |
| `TestFormat.Limits` | `min`, `max` (double?), `decimals`, `unit`, `checklist` | string | "All items pass" for checklists; "± x" for symmetric limits; "lo - hi", "≥ lo", "≤ hi" or a dash, with the unit. |
| `TestFormat.WithinLimits` | `value`, `min`, `max` | bool | Inclusive comparison with a 1e-9 tolerance. |
| `TestFormat.TryParse` | `text` (string?), `value` (out double) | bool | Parses trimmed text in the current culture, then invariant. |

### TestProtocolService.cs

`Models/Testing/TestProtocolService.cs` · 164 lines

Loads and caches the per-modality protocol JSON files from `GlobalConfig.appFolder/TestProtocols` (the `Folder` property can be redirected by tests). Defaults are embedded resources `TestProtocols.<file>`. A missing file is written from the default; a file with a lower `version` than the shipped default is copied to `<name>.v<N>.bak.json` and replaced; an invalid or unreadable file falls back to the default and records a problem. Access to the cache and problems dictionaries is under one lock.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TestProtocolService.FileNames` | - | dictionary | Modality to JSON file name for the 19 modalities. |
| `TestProtocolService.Json` | - | JsonSerializerOptions | Case-insensitive, camelCase, indented, comments skipped, trailing commas allowed, nulls omitted on write, relaxed escaping. |
| `TestProtocolService.Folder` | - | string | Folder of the protocol files (settable). |
| `TestProtocolService.For` | `unitType` (string?) | TestProtocol? | Normalises the modality, returns null if unknown, else the cached protocol (loading on first use). |
| `TestProtocolService.ProblemFor` | `unitType` | string? | The recorded load problem for the modality. |
| `TestProtocolService.Reload` | - | void | Clears cache and problems. |
| `TestProtocolService.EnsureFiles` | - | void | Calls `For` for every modality so files are written/upgraded (start-up). |
| `TestProtocolService.PathFor` | `unitType` | string | Full file path (throws KeyNotFound for an unknown type). |
| `TestProtocolService.Default` | `unitType` | TestProtocol? | Parses the embedded default. |
| `TestProtocolService.DefaultText` | `unitType` | string? | Reads the embedded resource text, null when missing. |
| `TestProtocolService.Parse` | `json` | TestProtocol? | Deserialises with `Json` options. |
| `TestProtocolService.Load` | `unitType` | TestProtocol? | Create/validate/upgrade logic described above; catches Json, IO, access and NotSupported exceptions, logs to the console and records the problem. |
| `TestProtocolService.Finish` | `protocol`, `file` | TestProtocol? | Sets `SourceFile` and normalises `UnitType`. |

### TestSchedule.cs

`Models/Testing/TestSchedule.cs` · 264 lines

Test intervals and due dates. Declares `DueState`, `DueItem`, `IntervalChoice` and the static `TestSchedule`, which owns table `TestIntervals (Modality NOCASE PRIMARY KEY, IntervalMonths)` and the `Units.TestIntervalMonths` column (added with `Db.EnsureColumns`). A unit's own interval overrides its modality's standard (default 12 months; 0 or null means not scheduled). Due is last completed test plus the interval; never tested means due now; "due soon" is within 30 days.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DueState` (enum) | - | - | NotScheduled, NeverTested, Overdue, DueSoon, UpToDate. |
| `DueItem` (record) | Unit, SiteName, IntervalMonths, IsOverride, LastTested, NextDue, State, Today | - | One unit's schedule line. |
| `DueItem` display properties | - | - | `UnitLabel`, `Detail` (site, modality, room, S/N), `NextDueDisplay` ("Now" when never tested), `DaysUntilDue`, `StateText`, `IntervalText`, `IsOverdue`, `IsDueSoon`, `NeedsAttention`, `TaskName` ("Test due: label (S/N ...)"). |
| `IntervalChoice` (record) | Months (int?), Label | - | A combo-box choice; equality and hash use Months only; `IsCustom` when Months is -1. |
| `IntervalChoice.Equals` / `GetHashCode` / `ToString` | - | bool / int / string | Months-only equality, Months hash, Label text. |
| `TestSchedule.TryParseCustom` | `text`, `months` (out int) | bool | Whole number 1-120 in the current culture. |
| `TestSchedule.CreateTables` | - | void | Creates `TestIntervals` and the `Units.TestIntervalMonths` column. |
| `TestSchedule.IntervalText` | `months` (int?) | string | "Not scheduled", "Every month", "Every 12 months", "Every N months". |
| `TestSchedule.ModalityChoices` | `current` (int) | List<IntervalChoice> | Standard choices plus a stored custom one, ordered with 0 last, then "Custom...". |
| `TestSchedule.UnitChoices` | `standardMonths`, `current` (int?) | List<IntervalChoice> | "Standard for the modality (...)" first, then the unit overrides (custom value included), then "Custom...". |
| `TestSchedule.GetIntervals` | - | Dictionary<string,int> | Every modality at 12 months overlaid with stored rows (negative values clamped to 0). |
| `TestSchedule.SetInterval` | `modality`, `months` (int) | void | Edit rights required; negative throws; in one transaction upserts with a deterministic Uid and audits a change (entity `TestInterval` = `AuditEntity`, ID the modality, field `TestIntervalMonths`; the old value is the stored one or the default). |
| `TestSchedule.IntervalFor` | `unit`, `intervals` | (int? Months, bool IsOverride) | The unit's own interval (0 means not scheduled) or the modality's standard. |
| `TestSchedule.NextDue` | `lastTested` (DateTime?), `months` (int?) | DateTime? | Last date plus months, or null. |
| `TestSchedule.StateOf` | `lastTested`, `months`, `today` | DueState | NotScheduled / NeverTested / Overdue (due before today) / DueSoon (within 30 days) / UpToDate. |
| `TestSchedule.Evaluate` | `unit`, `intervals`, `today`, `siteName` | DueItem | Combines the helpers above for one unit. |
| `TestSchedule.GetSchedule` | `units`, `sites`, `today` | List<DueItem> | Evaluates every unit; sorted never tested, overdue, due soon, up to date, then not scheduled, by due date then label. |
| `TestSchedule.HasOpenTask` (item) | `item` (DueItem) | bool | True when an open task is linked to the unit (`CalendarTaskRepository.OpenTaskUnitIds`) or has the unit's task name; the Dashboard and Boards Schedule commands use it, with the same rule as the work state's Scheduled. |
| `TestSchedule.HasOpenTask` | `taskName` | bool | True when `CalendarTasks` has an uncompleted task with that name; SqliteException gives false. |

### TestSession.cs

`Models/Testing/TestSession.cs` · 207 lines

Plain data classes for a test visit: `TestSession`, `TestResult` and the `ResultPoint` record. A session carries identity, protocol/suite stamps, signature fields, `Results`, `Instruments`, and non-stored editor helpers (`StartNotice`, `CarriedResults`, `CarriedFromDate`, `AmendmentReason`, `Delivery`). Persisted by `TestManager`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TestSession` (class) | - | - | State properties: Id, UnitId, UnitType, ProtocolName/Version, TestDate, TestType, Physicist, Status (Draft/Complete), OverallResult, Notes, Created/ModifiedDate, Version, SignedBy/Credentials/Date, suite stamps (SuiteVersionId, ReleaseId, OverrideMake/Model, AssignmentSource, UnitAttributes, ReportTemplate, TemplateVersionID), `FormulaRules` (int?, null by default as a stored row without it; NULL = original rules; the factories set 2; WP-69) with `Rules` and `HasNewerRules` (a value newer than this build), RetestOfSessionId, Results, `CountedResults` (all but `LeftOutByRules` rows) and `Counted()` (a copy with only those, for reports), Instruments; constants `Draft`, `Complete`, `TestTypes`. |
| `TestSession.Rules` | - | `FormulaRuleSet` | The rules to show, resolve, report and export with: a Complete or signed session's stored `FormulaRules` (NULL → Original), the newest for a draft. |
| `TestSession.DeliveryDisplay` | - | string | "Acknowledged date", "Sent date" or blank from `Delivery`. |
| `TestSession.IsSigned` / `IsLocked` / `IsComplete` | - | bool | Signed when SignedDate is set; locked equals signed; complete when Status is Complete. |
| `TestSession.TestDateDisplay` | - | string | `yyyy-MM-dd` in the current culture. |
| `TestResult` (class) | - | - | State: Id, SessionId, TestId, TestName, Section, Method, ResultValue/Unit/Decimals, Status, LimitMin/Max, Notes, Inputs, SortOrder, `LeftOutByRules` (a stored row kept unchanged for a test the rules of an amendment leave out: recorded, never counted; stored as the `:leftOutByRules` input key, WP-69), `LimitMinExclusive`/`LimitMaxExclusive` (strict limits, stored as the `:strictLimits` input key "min", "max" or "both"; `WithStrictLimits`), CarriedFromDate, PreviousValue. |
| `TestResult.ResultDisplay` / `LimitDisplay` | - | string | Formatted value and limit text via `TestFormat`. |
| `TestResult.InputsJson` | - | string | Serialises the inputs dictionary to JSON (the stored `InputData`), adding `:leftOutByRules` = `true` when `LeftOutByRules`. |
| `TestResult.Copy` | - | TestResult | A copy with its own `Inputs`. |
| `TestResult.InputsFromJson` | `json` (string?) | Dictionary<string,string?> | Case-insensitive dictionary; blank gives empty; unreadable JSON is logged to the console and ignored. |
| `ResultPoint` (record) | UnitId, SessionId, Date, TestId, TestName, Section, Method, Value, Unit, Decimals, Status, LimitMin, LimitMax | - | One completed result flattened for statistics and charts. |

### LatestResults.cs

`Models/Testing/LatestResults.cs` · 102 lines

Where Start from last and Copy previous readings take each test's readings from (finding A09-01). The root is the unit's newest Complete full test session; a retest holds only some tests, so each test takes the newest stored result among the root and the Complete test sessions after it, matched through `ResolvedSuite.IdsOf`. Draft test sessions are never a source. Reads via `TestManager` and `ReleaseManager`; writes nothing.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LatestResults.For` | `unitId`, `resolved` (ResolvedSuite?), `beforeSessionId`, `onOrBefore` | LatestResults? | Loads the unit's Complete sessions newest first (only those before `beforeSessionId` in (test date, id) order, none after the day) until the first that is not a retest; null when none. With only retests, the oldest is the root. Each session walked is `Counted()`: a row kept for a left-out test is never a source. |
| `LatestResults.IsRetest` (private) | `session`, `resolved` | bool | Linked to an original, or stamped `retest` with fewer results than its own suite (else `resolved`): an orphaned retest whose original was deleted. |
| `Sessions`, `Root` | - | list, TestSession | The sessions walked, newest first; the root is the last (its stamp is what the Start from last notice compares with). |
| `IdsOf` | `testId` | IReadOnlyList<string> | The test's id and previous ids (its own id alone without a resolved suite). |
| `Find` | `testId`, `accept` (optional) | (TestResult, TestSession)? | The newest stored result of the test that has readings, is not Not performed and passes `accept` (same kind), and its session. |
| `PageSources` | `page`, `readers` | IReadOnlyList<TestSession> | An owned page: its owning test's session; a shared page: every session holding any of its readers, newest first (cells merge newest first). |

### TestSessionFactory.cs

`Models/Testing/TestSessionFactory.cs` · 398 lines

Builds unsaved draft sessions: new from a resolved suite, "Start from last" (suite-based only since WP-09a) and "Retest failed" (a suite-based version used by the app and a legacy protocol-based version). Also stamps a session with its suite assignment, follows the chain of retests to carry unchanged results, copies input pages, and builds the "Started from..." notice. Nothing here writes to the database; it reads via `TestManager`, `SuiteManager` and `ReleaseManager`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TestSessionFactory` constants | - | - | `DefaultDriftThreshold` 0.10; stored methods "formula" and "informational". |
| `TestSessionFactory.CreateRetest(original, testDate, physicist)` | original session, date, physicist | TestSession? | Legacy: draft holding only Fail results (of `CountedResults`), empty, linked to the original, `FormulaRules` 2; null when nothing failed; throws InvalidOperationException (`NewerRulesText`) for `HasNewerRules`. |
| `TestSessionFactory.NewFromSuite` | `unitId`, `unitType`, `testType`, `testDate`, `physicist`, `assignment` | TestSession | Empty draft stamped with the assignment, with one empty result per test of the resolved suite. |
| `TestSessionFactory.StartFromLast(..., assignment)` | `unitId`, `testDate`, `physicist`, `assignment` | TestSession? | New draft on the freshly resolved suite; for each test copies readings, targets and checklist answers by (test id, input id) from its newest stored result in `LatestResults` (the last full test session and the Complete sessions after it, matched through previous ids); sets `PreviousValue` from that result when kinds and units match; test type and `StartNotice` from the root (full) session; copies each page from `LatestResults.PageSources`. Null without a completed test. |
| `TestSessionFactory.CreateRetest(..., originalAssignment)` | `original`, `testDate`, `physicist`, `originalAssignment` | TestSession? | Throws InvalidOperationException (`NewerRulesText`) for `HasNewerRules`; reads failures and the dependants' pre-fill from `CountedResults`. Draft on the original's stamped suite with source `retest`: failed tests plus their dependants (via `SuiteDependencyGraph`), failed ones empty, dependants pre-filled; keeps original limits, template version and release; failed tests missing from the suite version are named in `StartNotice`; tests they read go to `CarriedResults`. Null when nothing can be retested. |
| `TestSessionFactory.CarriedForStoredRetest` | `retest`, `resolved` | List<TestResult> | Recomputes carried results for a stored draft retest from its original. |
| `TestSessionFactory.NewestStored` | `from`, `testIds`, `resolved` | List<TestResult> | Walks back along `RetestOfSessionId` (stopping on a repeat) taking the newest stored counted result (`CountedResults`) per id; returns them in suite order. |
| `TestSessionFactory.Stamp` | `session`, `assignment` | void | Copies suite version, release, override keys, unit attributes, source, report template, template version, suite name and version number onto the session. |
| `TestSessionFactory.IsSharpChange` | `previous`, `current` (double?), `threshold` | bool | True when the relative change exceeds the threshold; false for nulls or a zero previous value. |
| `TestSessionFactory.NewDraft` | `unitId`, `unitType`, `testType`, `testDate`, `physicist` | TestSession | Plain draft with no results and `FormulaRules` 2 (new, start-from-last, retest and trial sessions). |
| `TestSessionFactory.ResolvedOf` | `assignment`, `modality` | ResolvedSuite | The assignment's resolved suite, or resolves it from its stamped layers and unit-attribute snapshot. |
| `TestSessionFactory.CurrentTestOf` | `resolved`, `storedId` | ResolvedTest? | The suite test with that id or previous id. |
| `TestSessionFactory.PreviousOf` | `results`, `resolved`, `testId` | TestResult? | A stored result found under the test's id or any previous id. |
| `TestSessionFactory.EmptyResult` | `test`, `sortOrder` | TestResult | Empty result; a for-each test with no component fitted starts "Not performed" with an explanatory note. |
| `TestSessionFactory.NewResult` | `test`, `sortOrder`, `status`, `notes` | TestResult | Result row with method checklist/informational/formula. |
| `TestSessionFactory.ById` | `results` | Dictionary | Case-insensitive map by TestId; first wins. |
| `TestSessionFactory.CopyReadings` | `from`, `test`, `to` | void | Copies readings whose input still exists and whose index fits, re-keyed with `ReadingKeys.Key`, plus the changed target. |
| `TestSessionFactory.CopyPages` | `source`, `target`, `resolved`, `failedIds`, `sourceResolved` | void | Every page from one source session: calls the overload below. |
| `TestSessionFactory.CopyPages` (per-page sources) | `sourcesOf` (page, readers → sessions newest first), `target`, `resolved`, `failedIds`, `sourceResolved` | Dictionary<string, List<TestSession>> | For each input page copies, cell by cell, the newest value among the sessions `sourcesOf` names (none skips the page; the notice comes from the first) to the destination results (readers of the page, excluding failed retest owners) through `PageCopier`, and appends a toast text to `StartNotice`; returns the sessions that gave each page a value, by page id. |
| `TestSessionFactory.SameText` | `a`, `b`, `comparison` | bool | Trimmed comparison treating blank as null. |
| `TestSessionFactory.Carried` | `r`, `fromDate` | TestResult | Copy of a stored result marked with its source date. |
| `TestSessionFactory.BuildNotice` | `last` (the root full session), `assignment`, `resolved` | string? | Null when suite version and layers are unchanged; otherwise a sentence naming the old test date, new version and a `SuiteDiff` summary. |
| `TestSessionFactory.AsDefinition` | `resolved` | SuiteDefinition | Rebuilds a definition from a resolved suite for diffing. |

### TestStatistics.cs

`Models/Testing/TestStatistics.cs` · 159 lines

Pure statistics over `ResultPoint`s: `TestAverage` (mean, SD, range, pass rate, latest) and `YearPoint` records, and `TestStatistics` helpers. Pass, Fail and Recorded results count; Recorded values enter averages but not pass rate; for-each instance ids are pooled under the base test id; old ids can be joined to the current id through the resolved suite.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TestAverage` (record) | TestId, TestName, Section, Method, Unit, Decimals, LimitMin/Max, Results, Units, Mean, StandardDeviation, Min, Max, PassRate, Latest | - | Aggregate of one test. |
| `TestAverage` display properties | - | - | `IsNumeric`, `DisplayName`, `MeanText`, `StandardDeviationText`, `RangeText`, `HasPassRate`, `AllWithinLimits`, `SomeOutsideLimits`, `PassRateText`, `LimitText`, `LatestText`, `LatestDate`, `LatestStatus`, `LatestPassed`, `LatestFailed`. |
| `YearPoint` (record) | Year, Mean, Units | - | Yearly mean of one test. |
| `TestStatistics.Summarize(points, idsOf)` | points, optional id-set function | List<TestAverage> | Groups counted points by (mapped) test id; mean, sample SD (0 for one value), min/max, pass rate, latest by date then session id. |
| `TestStatistics.Summarize(points, suite)` | points, `ResolvedSuite` | List<TestAverage> | Same, using `suite.IdsOf`. |
| `TestStatistics.PassRate` | `points` | double? | Pass / (Pass + Fail) over counted points; null when none judged. |
| `TestStatistics.RateOf` | `list` | double? | Same rate for a prepared list. |
| `TestStatistics.ByYear(points, testId, idsOf)` | points, test id, optional id-set function | List<YearPoint> | Per year, the mean of per-unit means for one test (Recorded included). |
| `TestStatistics.ByYear(points, testId, suite)` | points, id, `ResolvedSuite` | List<YearPoint> | Same using `suite.IdsOf`. |
| `TestStatistics.ZScore` | `unitMean` (double?), `fleet` (TestAverage) | double? | (unit - fleet mean) / fleet SD; null without spread. |
| `TestStatistics.StandardDeviation` | `values` | double | Sample SD; 0 for fewer than two values. |
| `TestStatistics.ByBaseTest` | `points` | IEnumerable<ResultPoint> | Rewrites for-each instance ids and names to the base test. |
| `TestStatistics.BaseName` | `name` | string | Strips the " - component" suffix after the last em dash. |
| `TestStatistics.Counts` | `p` | bool | Status is Pass, Fail or Recorded. |
| `TestStatistics.KeyMap` | `points`, `idsOf` | Dictionary | Maps every id of each id set to the set's first id. |
| `TestStatistics.KeyOf` | `map`, `id` | string | Mapped id or the id itself. |

### UnitWork.cs

`Models/Testing/UnitWork.cs` · 160 lines

Derives each unit's work state (the Boards/Dashboard pipeline) from due state, session state, open calendar tasks and open service calls. Declares `WorkState`, `SessionProgress` and the static `UnitWork`. Nothing is stored.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `WorkState` (enum) | - | - | NotScheduled, Done, DueSoon, Overdue, Scheduled, BeingTested, ReportBeingFinalized, AwaitingRetest, AwaitingService, ReportSent. |
| `SessionProgress` (record struct) | HasDraft, LatestIsCompleteUnsigned, LatestSignedFailedWithoutRetest, LatestSignedReportSentNotAcknowledged | - | What a unit's sessions say about its work. |
| `UnitWork.Order` | - | list | The display and chart order of states. |
| `UnitWork.Of` | `due`, `sessions`, `hasOpenTask`, `hasOpenServiceCall` | WorkState | First match in priority order: draft, complete-unsigned, open service call, failed signed without retest, open task, report sent, then the due state. |
| `UnitWork.IsInProgress` | `state` | bool | True for Scheduled, BeingTested, ReportBeingFinalized. |
| `UnitWork.Text` | `state` | string | Display text of a state. |
| `UnitWork.For` | `schedule` (IReadOnlyList<DueItem>) | Dictionary<int,WorkState> | Reads sessions, open task names, unit-linked tasks and open service calls once, then computes a state per unit with an id. |
| `UnitWork.SessionProgressByUnit` | - | Dictionary<int,SessionProgress> | One query over all TestSessions (newest first per unit) plus `ReportDeliveries.All()`; derives the four flags per unit. |
| `UnitWork.OpenTaskNames` | - | HashSet<string> | Names of uncompleted calendar tasks; empty on SqliteException. |

## Models/Testing/Suites

| File | Lines |
|---|---|
| [ExportEnvelope.cs](#exportenvelopecs) | 225 |
| [FleetAverages.cs](#fleetaveragescs) | 63 |
| [ForEachExpander.cs](#foreachexpandercs) | 301 |
| [LegacyProtocolMapper.cs](#legacyprotocolmappercs) | 185 |
| [LibraryCopy.cs](#librarycopycs) | 3 |
| [OverrideOpBuilder.cs](#overrideopbuildercs) | 165 |
| [PageClipboard.cs](#pageclipboardcs) | 165 |
| [PageCopier.cs](#pagecopiercs) | 70 |
| [PageDemoData.cs](#pagedemodatacs) | 40 |
| [PageGuard.cs](#pageguardcs) | 14 |
| [PageKeys.cs](#pagekeyscs) | 38 |
| [PageRevert.cs](#pagerevertcs) | 29 |
| [PageRevisions.cs](#pagerevisionscs) | 78 |
| [PageRowRule.cs](#pagerowrulecs) | 24 |
| [PageSchema.cs](#pageschemacs) | 54 |
| [ReadingKeys.cs](#readingkeyscs) | 76 |
| [ReleaseBundle.cs](#releasebundlecs) | 706 |
| [ReleaseDiff.cs](#releasediffcs) | 61 |
| [PracticeDefaults.cs](#practicedefaultscs) | 489 |
| [ReleaseManager.cs](#releasemanagercs) | 720 |
| [ResolvedSuite.cs](#resolvedsuitecs) | 71 |
| [SuiteAssignment.cs](#suiteassignmentcs) | 115 |
| [SuiteDefinition.cs](#suitedefinitioncs) | 211 |
| [SuiteDiff.cs](#suitediffcs) | 500 |
| [SuiteEntities.cs](#suiteentitiescs) | 127 |
| [SuiteIds.cs](#suiteidscs) | 60 |
| [SuiteJson.cs](#suitejsoncs) | 794 |
| [SuiteJson.Images.cs](#suitejsonimagescs) | 159 |
| [SuiteJson.Pages.cs](#suitejsonpagescs) | 122 |
| [SuiteManager.cs](#suitemanagercs) | 482 |
| [SuitePages.cs](#suitepagescs) | 78 |
| [SuiteProblem.cs](#suiteproblemcs) | 33 |
| [SuiteResolver.cs](#suiteresolvercs) | 477 |
| [SuiteSeeder.cs](#suiteseedercs) | 502 |
| [SuiteValidator.cs](#suitevalidatorcs) | 621 |
| [TestLibrary.cs](#testlibrarycs) | 273 |
| [TestPageCopier.cs](#testpagecopiercs) | 71 |
| [TestPatterns.cs](#testpatternscs) | 237 |
| [UnitAttributeReader.cs](#unitattributereadercs) | 295 |

### ExportEnvelope.cs

`Models/Testing/Suites/ExportEnvelope.cs` · 225 lines

Pure data wrapper for exported test suites and report templates: plain JSON with pictures embedded as a top-level `images` object (stored path to base64), or a ZIP (`suite.json` plus `images/<name>.png`) once the JSON would exceed 20 MB. Reading detects ZIP by the `PK` header, bounds entry and total unpacked sizes (20 MB / 256 MB), and never throws; problems come back in `Error`. No file, database or UI access. Used by `SuiteJson.Images` and `TemplateExchange`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ExportEnvelopeContent` (record) | `Json` (string) - document without `images`; `Images` (map stored path to bytes); `Error` (string?) | - | Result of opening a file. |
| `ExportEnvelope` (static class) | - | - | Constants (`MaxJsonBytes` 20 MB, `FormatName`, `SchemaVersion`, `DefaultJsonEntryName`, `DefaultStoredFolder`, `MaxEntryBytes`, `MaxTotalBytes`) and the methods below. |
| `ExportEnvelope.Write` | `json` (string), `images` (map path to bytes), `isZip` (out bool), `jsonEntryName` (string) | byte[] file bytes | No images: UTF-8 JSON. Otherwise embeds base64 images in `root["images"]`; if that text is within `MaxJsonBytes` returns it, else returns a ZIP with the original JSON entry and one `images/<file name>` entry per distinct file name (duplicates skipped). Throws `ArgumentException` when `json` is not an object. |
| `ExportEnvelope.SuggestedFileName` | `baseName`, `extensionKind` (string), `isZip` (bool) | string | `baseName.kind.json` or `.zip`. |
| `ExportEnvelope.Read` | `fileBytes` (byte[]), `storedFolder` (string), `jsonEntryName` (string) | `ExportEnvelopeContent` | ZIP by `PK` header else JSON; catches InvalidData/IO/Json/Argument/NotSupported/InvalidOperation exceptions into `Error` "The file could not be read: ...". |
| `ExportEnvelope.Fail` | `message` | `ExportEnvelopeContent` | Empty content with an error. |
| `ExportEnvelope.Decode` | `bytes` | string | UTF-8 text with a BOM skipped. |
| `ExportEnvelope.FileNamePart` | `path` | string | Text after the last `/` or `\`. |
| `ExportEnvelope.ReadJson` | `text` | `ExportEnvelopeContent` | Invalid JSON is returned unchanged (the suite reader reports it); a non-object `images` or a non-base64 picture is an error; otherwise removes `images` and returns the remaining text plus decoded pictures. |
| `ExportEnvelope.ReadZip` | `fileBytes`, `storedFolder`, `jsonEntryName` | `ExportEnvelopeContent` | Reads the JSON entry and `images/*.png` entries (keyed `storedFolder/<name>`), refusing an entry over 20 MB or a total over 256 MB (checked on header size, then on bytes actually read); missing JSON entry is an error; embedded images from the JSON are merged with `TryAdd`. |
| `ExportEnvelope.ReadBounded` | `entry` (ZipArchiveEntry) | byte[]? | Unpacks in 80 KB chunks; null when more than `MaxEntryBytes` regardless of the header. |

### FleetAverages.cs

`Models/Testing/Suites/FleetAverages.cs` · 63 lines

Computes the `{fleet.<testId>.<stat>}` formula variable values: mean, min, max and count of each test's latest numeric result over the other units of the same make/model (the fleet of `PerformanceAverages`). Values ride in the unit attribute snapshot so a session keeps what it was created with.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FleetAverages` (static class) | - | - | Fleet statistic values. |
| `FleetAverages.Statistics` (field) | - | string[] mean/min/max/count | Statistics a formula may read. |
| `FleetAverages.Key` | `testId`, `statistic` (string) | string | `fleet.<testId>.<statistic>`. |
| `FleetAverages.For` | `unit` (Units) | `IReadOnlyDictionary<string, UnitAttributeValue>` | Finds the modality group, finds other units via `PerformanceAverages.FindUnits(group, ReferenceModelID, Make, Model)` excluding this unit, loads their results with `TestManager.GetResults`, and calls `FromResults`; empty with no group or no other units. |
| `FleetAverages.FromResults` | `points` (IEnumerable<ResultPoint>) | dictionary of key to `UnitAttributeValue` | Folds for-each instance ids to base tests (`TestStatistics.ByBaseTest`), keeps finite values, takes each unit's latest session per test (date then session id; all components of that session) and adds mean, min, max, count per test. Local `Add` writes one `UnitAttributeValue` labelled "Fleet <stat> of <test>". |

### ForEachExpander.cs

`Models/Testing/Suites/ForEachExpander.cs` · 301 lines

Per-component testing (D119). A suite test marked `ForEach` repeats once per fitted component of that kind (X-ray detector, transducer, NM collimator) within one session. The components and the hybrid CT/MR reference model's values are stored in the session's unit-attribute snapshot (`@components`, `@hybrid`) so reopening, amending and retesting give identical rows. `Expand` turns each for-each test into instances `testId@componentKey` named "Test — Component (serial)", or one Not performed row when none are fitted. Used by `ReleaseManager`, the designer preview and the live-preview view model.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ForEachExpander` (static class) | - | - | Constants `ComponentsProperty` "@components", `HybridProperty` "@hybrid", `SampleKey` "sample", and the methods below. |
| `ForEachExpander.KindsFor` | `modality` (string?) | `IReadOnlyList<string>` | Detector for X-ray groups, transducer for ultrasound, collimator for the NM gamma camera, otherwise none. |
| `ForEachExpander.ComponentKindOf` | `kind` (string) | `ReferenceComponentKind` | Maps a for-each kind to the component catalogue kind (unknown kinds map to Collimator). |
| `ForEachExpander.KindOf` | `kind` (ReferenceComponentKind) | string | Inverse mapping (default Collimator). |
| `ForEachExpander.HasHybrid` | `modality` | bool | True when the modality's reference schema has a link field targeting Hybrid. |
| `ForEachExpander.ComponentKeys` | `kind` (string) | `IReadOnlyDictionary<string, UnitAttributeInfo>` | Readable component fields: make, model, serial, label, then non-link catalogue fields with their attribute kind. |
| `ForEachExpander.HybridKeys` | `modality` | dictionary or null | make, model plus non-link fields of CT (and MR for PET) reference schemas; null when no hybrid link. |
| `ForEachExpander.KeysFor` | `modality` | `ForEachKeys` | Component keys per allowed kind plus hybrid keys, for the validator. |
| `ForEachExpander.HybridModalities` | `modality` | `IEnumerable<string>` | CT and MRI for PET, else CT. |
| `ForEachExpander.HybridModelOf` | `unit` (Units) | `ReferenceModel?` | Looks up the unit's reference model, takes the first uid in `hybridModel`, and fetches that model by uid. |
| `ForEachExpander.HybridValues` | `unit` | dictionary of `hybrid.key` to `UnitAttributeValue` | Make, model and every non-link field of the hybrid model; empty when no hybrid link or model. |
| `ForEachExpander.WithComponents` | `snapshot` (string?), `unit`, `resolved` (ResolvedSuite), `definition` (SuiteDefinition), `liveValues` (dictionary?) | string? snapshot JSON | When the suite uses for-each kinds, writes every fitted component (read from `ReferenceComponents.GetFitted`) of those kinds with make, model, serial, label and field values under `@components`; when formulas read hybrid keys, writes their live values under `@hybrid`. Returns the snapshot unchanged when neither applies. |
| `ForEachExpander.SnapshotComponent` (record) | `Key`, `Kind`, `Make`, `Model`, `Serial`, `Label` | - | One stored component; `DisplayName` is "Label (serial)" or "Make Model (serial)", falling back to the plural kind noun. |
| `ForEachExpander.ComponentsOf` | `snapshot` | `IReadOnlyList<SnapshotComponent>` | Components in stored order; empty for none or unreadable JSON. |
| `ForEachExpander.Expand` | `resolved`, `snapshot` | `ResolvedSuite` | Replaces each not-yet-instance for-each test with one instance per stored component of its kind (id `testId@key`, previous ids mapped too) or with one instance with empty component key (the Not performed row); returns the same suite when it has no for-each test. |
| `ForEachExpander.SampleSnapshot` | `snapshot`, `kind`, `componentValues`, `hybridValues` (dictionaries of FormulaValue?) | string? | Designer preview snapshot with one component keyed `sample` and hybrid values. |
| `ForEachExpander.Instance` | `test`, `componentKey`, `name` | `SuiteTest` | Clones the test (`SuiteResolver.Clone`), sets ComponentKey and Name; with a key also sets the instance id and previous ids. |
| `ForEachExpander.UsedHybridKeys` | `definition` | `IReadOnlyCollection<string>` | Hybrid keys read by formulas, limits and conditions (via `UnitAttributeReader.UsedKeys`). |
| `ForEachExpander.Parse` | `json` | JsonObject? | Parses a snapshot, null on blank or invalid JSON. |
| `ForEachExpander.Text` | `node` (JsonNode?) | string? | Non-blank string value or null. |

### LegacyProtocolMapper.cs

`Models/Testing/Suites/LegacyProtocolMapper.cs` · 185 lines

Maps a legacy `TestProtocol` (the `TestProtocols/*.json` shape) to a `SuiteDefinition` (spec 8.3): each test method becomes a formula over the test's inputs. Pure; used by the seeder and legacy import.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LegacyMapResult` (record) | `Definition`, `FailureReason`, `Warnings` | - | Mapping outcome. |
| `LegacyProtocolMapper.Map` | `protocol` (TestProtocol) | `LegacyMapResult` | Rejects duplicate test ids (case-insensitive) and any test that fails `MapTest`; otherwise returns the definition with equipment, notes and tests. |
| `LegacyProtocolMapper.MapTest` | `test`, `warnings`, `reason` (out) | `SuiteTest?` | Validates ids (pattern, length, reserved words), method, input ids, finite nominal and limits, linearity/cov needing two inputs; clamps decimals to 0 to 6 with a warning; builds the suite test with inputs, sample, formula and limits. |
| `LegacyProtocolMapper.MapSample` | `s`, `method` | `SuiteSample` | Copies sample parameters; style Linearity or Repeat by method. |
| `LegacyProtocolMapper.Formula` | `method`, `ids` | string | percent error: worst of (v - target) / target times 100; deviation: worst of v - target; cov: sd/mean; linearity: (max-min)/(max+min) of v/target; default: the value or the mean. |
| `LegacyProtocolMapper.IdProblem` | `what`, `id` | string? | Message when an id does not match `^[a-z][A-Za-z0-9]*$`, exceeds 40 characters or is reserved. |
| `LegacyProtocolMapper.IsFinite` | `value` (double?) | bool | Null or finite. |
| `LegacyProtocolMapper.Number` / `ExpandExponent` | `value` / `text` | string? / string | Shortest round-trip invariant text expanded to a plain decimal (the formula grammar has no exponent). |

### LibraryCopy.cs

`Models/Testing/Suites/LibraryCopy.cs` · 3 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LibraryCopy` (record) | `Test` (SuiteTest), `Pages` (List<SuitePage>) | - | A test copied from the library together with the pages it needs. |

### OverrideOpBuilder.cs

`Models/Testing/Suites/OverrideOpBuilder.cs` · 165 lines

Derives the override op (patch, replace, remove, add, and the page equivalents) for a scope layer from the base and the edited test or page (Stage B spec 8.2). The op is never hand-written. Used by `ScopeViewModel`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `OverrideOpBuilder.Derive` | `baseTest`, `edited` (SuiteTest?), `afterId` | `OverrideOp?` | Null when nothing differs; add after `afterId` when the base is absent; remove when the edit is absent; replace when id or kind differs; otherwise a patch: `Diff` of the two tests with `id`, `kind` and `inputs` removed (the smallest merge patch, JSON null deletes), plus keyed `inputs` changes and `inputOrder` when order differs. |
| `OverrideOpBuilder.DiffInputs` | `baseTest`, `edited`, `set` | void | Adds per-input patches (new inputs whole, removed as null) and the explicit input order when it differs from the natural order. |
| `OverrideOpBuilder.Diff` | `a`, `b` (JsonObject) | `JsonObject` | Recursive merge patch from a to b. |
| `OverrideOpBuilder.DerivePage` | `basePage`, `edited` (SuitePage?) | `OverrideOp?` | Add/remove page ops or a patch from `PageDiff` of the two page JSON nodes; null when equal. |
| `OverrideOpBuilder.PageDiff` | `a`, `b`, `type` | `JsonObject` | Merge patch for a page, table, column, cell or rows node; collections of tables, cells and columns become keyed child patches plus an order array; throws `InvalidOperationException` when an identity field (id, page test, kind, rows mode) changes. Identity keys, keyed collections, child types and order keys come from `PageSchema`. |
| `OverrideOpBuilder.NewPageChild` | `source`, `collection` | `JsonObject` | A new table/cell without its id (a table's columns keyed by id). |
| `OverrideOpBuilder.Copy` | `test` | `SuiteTest` | Deep copy by JSON round trip. |

### PageClipboard.cs

`Models/Testing/Suites/PageClipboard.cs` · 165 lines

Pure (no I/O, no state) clipboard handling for input pages. It parses tab-separated text (spreadsheet paste, with quoted fields), parses numbers that may use either decimal convention, and applies a pasted block to a table (from a physical row and column) or to the free-standing cells of a page, producing a new `PageEntries` map plus counters for the note the page shows afterwards. Also hosts `Normalize`, the whitespace-collapsing lower-case key used all over for matching choice items and row labels (used by `PageCopier`, `FormulaValidator`, `FormulaEvaluator`, `MeterImport`, the page editors). Used by `InputPageViewModel` and `PageColumnEditorViewModel`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PastedBlock` (record) | `Rows` (IReadOnlyList of rows of strings) - the cells, `Culture` (CultureInfo) - how to read numbers | - | A parsed clipboard grid with the culture to read its numbers in. |
| `ParsedPageNumber` (record) | `Value` (double?) - parsed number, `Ambiguous` (bool) - the text could be read two ways | - | Result of `ParseNumber`. `IsValid` = Value is not null; `Text` = Value formatted `"R"` invariant (the form stored in page keys), null when invalid. |
| `PagePasteResult` (class) | - | - | Output of a paste. State properties: `Entries` (the new entry map), `Drafts` (table cells whose text was invalid, keyed by column and row, kept for the UI to show), `CellDrafts` (same for page cells), `AmbiguousCells` / `AmbiguousPageCells` (cells stored from an ambiguous number), `FirstAmbiguous` (input and stored text of the first one), counters `Dropped`, `InvalidNumbers`, `Ambiguous`, `InvalidChoices`, `Truncated`, `TextLimitRefusals`, flag `HeaderDropped`. |
| `PageClipboard.Normalize` | `text` (string) | string - trimmed, runs of whitespace collapsed to one space, lower-cased invariant | The shared "same text" key: `TextTools.Norm`. |
| `PageClipboard.Parse` | `text` (string) - raw clipboard text, `culture` (CultureInfo) | `PastedBlock` | Hand-written TSV reader. Tab ends a field; CR, LF or CRLF ends a row; a field that starts with `"` is quoted (a doubled `""` is a quote, line breaks inside become a space). A trailing line break does not create an extra empty row; empty text gives one row with one empty field. |
| `PageClipboard.ParseNumber(text, culture)` | `text` (string), `culture` (CultureInfo) | `ParsedPageNumber` | Calls the overload below with no unit. |
| `PageClipboard.ParseNumber(text, culture, unit)` | `text` (string), `culture` (CultureInfo) - decides which separator is the decimal one when the text is ambiguous, `unit` (string?) - a trailing unit to strip | `ParsedPageNumber` | Trims, strips a trailing unit (case-insensitive) and a trailing `%`, then reads with `NumberText.ParseTyped` (moved there in WP-07, unchanged), which matches sign, digits with `.`/`,` separators and optional exponent. Both separators present: the last one is the decimal point and the other must group in threes. One separator repeated: must be grouping (threes). One separator once: with exactly 3 digits after it and a non-zero integer part it is ambiguous and the culture decides (decimal point if the culture's decimal separator equals it, else grouping); otherwise it is the decimal point. Parses invariant; non-finite or unmatched text gives an invalid result. |
| `PageClipboard.Copy` (private) | `source` (PageEntries?) | `PageEntries` | New map holding copies of the source's `Values` and `Cells` (empty when null). |
| `PageClipboard.ApplyTo(block, table, row, column, existing)` | `block` (PastedBlock), `table` (PageTable), `row` / `column` (int) - 1-based physical start, `existing` (PageEntries?) | `PagePasteResult` | Throws `ArgumentOutOfRangeException` when row or column < 1. Target columns are the table's columns from `column` on, minus calculated ones. Capacity is the label count (fixed) or `MaxRows ?? 50`. Drops a header row (`IsHeader`), then writes cell by cell: blank cells are skipped, non-blank out-of-range cells are counted in `Dropped`; reading columns go through `ParseNumber` (invalid goes to `Drafts` and `InvalidNumbers`, ambiguous is stored and flagged); choice columns must match an item by `Normalize` (stored as the item text, else `InvalidChoices` and a draft); text columns are cut to 1,000 characters and refused when the table's text would pass 100,000. Sets `DisplayedRows` (fixed: capacity; open: `min(max, max(Start ?? 3, highest used row))`). |
| `PageClipboard.IsHeader` (private) | `rows`, `columns` (reading and choice target columns), `culture` | bool | Needs at least two rows. The first row is a header when, for every reading column, its cell is not number-like and has a letter, and the second row's cell (when present) parses as a number. |
| `PageClipboard.ApplyTo(block, page, cell, existing)` | `block` (PastedBlock), `page` (SuitePage), `cell` (int) - 1-based first cell, `existing` (PageEntries?) | `PagePasteResult` | Flattens the block row by row onto the page's reading cells from `cell`. Excess values count as `Dropped`; blanks skip a cell; invalid numbers go to `CellDrafts`/`InvalidNumbers`; ambiguous ones are stored and flagged in `AmbiguousPageCells`. Throws `ArgumentOutOfRangeException` when `cell` < 1. |

### PageCopier.cs

`Models/Testing/Suites/PageCopier.cs` · 70 lines

Decides which stored input-page values carry over when a new test session is started from an earlier one (retest, start from last). `PageCopier.Copy` filters the source session's flat page keys against the current page definition and reports what could not be copied; `ToastText` turns the report into the start notice. Used by `TestSessionFactory.CopyPages`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PageCopyReport` (record) | `BeyondMaxRows`, `MissingKeys`, `ChangedLabels`, `ConflictedPages` (int, default 0) | - | Counts of values not copied and why. `operator +` adds two reports field by field. |
| `IPageCopyTarget` (interface) | - | - | `SourcePage` (the page as it was in the source session's suite) and `SourceConflicted` (the source had an unresolved conflict). |
| `PageCopyTarget` (record) | `SourcePage` (SuitePage?), `SourceConflicted` (bool) | - | Plain implementation of `IPageCopyTarget`. |
| `PageCopyResult` (record) | `Keys` (dictionary of keys to values), `Report` | - | The keys to write into the new session and the report. |
| `PageCopier.Copy` | `source` (flat key to value map of the old page), `page` (SuitePage) - the page now, `target` (IPageCopyTarget) | `PageCopyResult` | A conflicted source copies nothing and reports one conflicted page. Otherwise for each non-empty, non-revision key of this page: cells copy only if the page still has that non-calculated cell, else `MissingKeys`; table cells need the table and a non-calculated column (else `MissingKeys`); open tables drop rows past `MaxRows ?? 50` (`BeyondMaxRows`, counted per distinct row); fixed tables copy a row only if the old and current row labels exist and match under `PageClipboard.Normalize` (else `ChangedLabels`, per distinct row). |
| `PageCopier.ToastText` | `report` (PageCopyReport) | string | Joins the non-zero counts into "N rows weren't copied: ..." sentences with "; "; empty when all are zero. |

### PageDemoData.cs

`Models/Testing/Suites/PageDemoData.cs` · 40 lines

Makes made-up values for an input page, used by the suite viewer, the designer live preview and tests. `Fill` returns a flat key to value map; `At` reads one entry of a defaults/demo list.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PageDemoData.Fill` | `page` (SuitePage) | `Dictionary<string, string?>` keyed by page key | For each table: fixed tables use their row count, open tables `Start ?? 3` rows; each non-calculated column takes its explicit `Demo` entry, else (for reading columns only when no `Demo` list exists; always for others) its `Defaults` entry, else a generated value (choice: items cycled; text: "Sample n"; reading: `round(10 * (1 + 0.05 * row), 1)`). Then each non-calculated page cell gets `Demo ?? 10`. Numbers are formatted invariant. |
| `PageDemoData.At` | `values` (List of JsonNode?), `row` (int) - 1-based | string? | The entry's text, or null when the list is missing or too short. |

### PageGuard.cs

`Models/Testing/Suites/PageGuard.cs` · 14 lines

One helper: the pages a test owns.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PageGuard.SharedPages` | `def` (SuiteDefinition) | `IReadOnlyList<SuitePage>` | The definition's pages no test owns (`Test` blank): the pages Duplicate and Save To Library offer as readable. |
| `PageGuard.OwnedBy` | `def` (SuiteDefinition), `testId` (string) | `IReadOnlyList<SuitePage>` | The definition's pages whose `Test` equals the id (case-insensitive). Used by the designer before removing, copying or duplicating a test. |

### PageKeys.cs

`Models/Testing/Suites/PageKeys.cs` · 38 lines

The grammar of page keys stored in `TestResult.Inputs`: `@page.cell`, `@page.table.column#row` (row 1-based) and `@page#rev` (revision counter). Builds and parses them; ids must match `[A-Za-z][A-Za-z0-9_]*`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PageKey` (record) | `Page`, `Table`, `Column`, `Cell` (string?), `Row` (int?), `IsRevision` (bool) | - | The parts of a parsed key. |
| `PageKeys.CheckedId` (private) | `id` (string) | string | Returns the id or throws `ArgumentException("Invalid page item id.")` when it does not fully match the id pattern (also rejects a trailing newline). |
| `PageKeys.Cell` | `page`, `cell` (string) | string | `@page.cell`. |
| `PageKeys.TableCell` | `page`, `table`, `column` (string), `row` (int) | string | `@page.table.column#row`; throws `ArgumentOutOfRangeException` for row < 1. |
| `PageKeys.Revision` | `page` (string) | string | `@page#rev`. |
| `PageKeys.IsPageKey` | `key` (string?) | bool | True when it parses. |
| `PageKeys.TryParse` | `key` (string?), `result` (out PageKey) | bool | Full-match regex; row must fit an int. On failure `result` is an empty key. Also used by `ReadingKeys.TryParse` callers to tell page keys from reading keys. |

### PageRevert.cs

`Models/Testing/Suites/PageRevert.cs` · 29 lines

Reverts part of an edited page to its base (layer-less) version in the override editor.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PageItemPath` (record) | `Page` (string), `Table` (string?), `Item` (string?) | - | Which part to revert: whole page (no table, no item), a cell (item only), a table (table only) or a column (table and item). |
| `PageRevert.Drop` | `edited` (SuitePage), `basePage` (SuitePage), `path` (PageItemPath) | `SuitePage` - a new page | Whole page: a clone of the base. Otherwise clones the edited page, removes the named cell/table/column and re-inserts a clone of the base one at its base index (clamped); if the base lacks it the item is just removed. A column of a table missing from the edited page changes nothing. Never mutates its inputs. |

### PageRevisions.cs

`Models/Testing/Suites/PageRevisions.cs` · 78 lines

Revision handling for input pages shared between tests. Each test result stores its own copy of a page's keys plus a revision counter; this file loads the newest content from all copies and detects conflicts. Used by `TestSessionEditorViewModel.Pages` and `TestSessionFactory.CopyPages`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PageVersion` (record) | `Keys` (read-only dictionary), `Time` (DateTime?), `Computer` (string?) | - | One candidate content of a page. `Time` and `Computer` are never filled by `Load`. |
| `LoadedPage` (class) | internal ctor (`pageId`, `revision`, `versions`) | - | The state of one page while a session is open. State properties: `PageId`, `Revision` (highest seen, advances on save), `Versions`, `Keys` (the content in use: first version), `Conflict` (more than one different version at the highest revision). |
| `LoadedPage.Written` | `values` (flat map), `hidden` (bool) | `Dictionary<string,string?>?` | Null while in conflict. Otherwise this page's non-revision keys, with the revision counter incremented (`checked`, so overflow throws) unless `hidden`, in which case the existing revision key is kept. Also updates `Keys`. |
| `LoadedPage.Resolve` | `versionIndex` (int) | `Dictionary<string,string?>` | Throws `ArgumentOutOfRangeException` when not in conflict or the index is out of range. Makes that version the content, clears `Conflict`, and returns its content without the revision key (the next save writes highest + 1). |
| `PageRevisions.NextRevision` | `loaded` (LoadedPage) | long | `Revision + 1` (checked). |
| `PageRevisions.Content` (internal) | `inputs` (map), `page` (string) | dictionary | The keys that belong to the page, minus the revision key. |
| `PageRevisions.Load` | `copies` (IReadOnlyList of TestResult) - every result that may hold the page, `pageId` (string) | `LoadedPage` | Takes the results that hold any key of the page, finds the highest revision (missing or unreadable revision = 0) and collects the distinct contents (by key/value equality) among the results at that revision; more than one is a conflict. |
| `PageRevisions.Revision` (private) | `inputs`, `page` | long | The stored revision counter, 0 when absent or not a plain number. |
| `PageRevisions.Equal` (private) | `a`, `b` (dictionaries) | bool | Same count and same key/value pairs. |

### PageRowRule.cs

`Models/Testing/Suites/PageRowRule.cs` · 24 lines

The open-table display rule (E section 5.4): how many rows an open table shows. Positions are 1-based. Used by `InputPageViewModel.Refresh` and `InputPageEntryView` keyboard navigation.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PageRowRule.MaxRows` | `table` (PageTable) | int | The most rows a table holds: the label count of a fixed table, else `Rows.MaxRows ?? 50`. Used by paste, the entry view, key checks and the formula page slots. |
| `PageRowRule.DisplayedRows` | `start`, `maxRows`, `highestStoredPosition` (int) | int | `min(maxRows, max(start, highest + 1))`: the used rows plus one empty row, never fewer than start. |
| `PageRowRule.HighestStoredPosition` | `inputs` (flat map), `page` (string), `table` (PageTable) | int | The largest row number that has a non-empty value in a non-calculated column of the table; 0 when none (parses every key twice). |
| `PageRowRule.NewRowPosition` | `maxRows`, `highestStoredPosition` | int? | The next free row number, or null at the limit. |

### PageSchema.cs

`Models/Testing/Suites/PageSchema.cs` · 54 lines

The page JSON schema in one table (code review WP-64, S01-3): the keys each page object type takes, its identity keys and its keyed collections. Shared by the page reader (`SuiteJson.Pages.cs`), the page-patch merge (`SuiteResolver.MergePageObject`) and the page-patch diff (`OverrideOpBuilder.PageDiff`); the merge still returns an S420 string where the diff throws.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PageSchema.KeysOf` | `type` | `string[]` | The keys of a `page`, `table`, `rows`, `import`, `column` or `cell` object; any other type gets the cell keys. |
| `PageSchema.IsPatchKey` | `type`, `key` | bool | A key of the type, or the order key of one of its keyed collections (`tableOrder`, `cellOrder` on a page; `columnOrder` on a table). |
| `PageSchema.IsIdentity` | `type`, `key` | bool | `id`, a page's `test`, a column's or cell's `kind`, the rows' `mode`. |
| `PageSchema.IsKeyed` | `type`, `key`, `child` (out), `order` (out) | bool | True for a page's `tables`/`cells` and a table's `columns`; gives the child type and the order key. |
| `PageSchema.CollectionOf` | `orderKey` | string | The collection an order key reorders. |

### ReadingKeys.cs

`Models/Testing/Suites/ReadingKeys.cs` · 76 lines

The keys of a test's readings in `TestResult.Inputs`: `id` for a single reading, `id#n` (1-based) for multi-reading inputs; `id:target` is owned by `TestEvaluator`. Also reads stored readings.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReadingKeys.MaxOpenReadings` (const 50) | - | int | Cap for an "n" input. |
| `ReadingKeys.Key(string, int)` | `inputId`, `index` | string | `id#index`. |
| `ReadingKeys.Key(SuiteInput, int)` | `input`, `index` | string | The plain id for a single-reading input, else `id#index`. |
| `ReadingKeys.TargetKey` | `inputId` | string | `id:target` (delegates to `TestEvaluator.TargetKey`). |
| `ReadingKeys.TryParse` | `key` (string?), `inputId` (out), `index` (out) | bool | Plain key: index 1. `id#n` with n >= 1: that index. False for empty keys, target keys (contain `:`), page keys (start `@`), `#` first, or an unreadable/zero index. |
| `ReadingKeys.ReadList` | `input` (SuiteInput), `values` (map) | `IReadOnlyList<string?>` | Single input: one slot. Fixed count: exactly that many slots (null for missing). Open-ended: slots up to the highest index (1..50) holding non-blank text, holes null, empty list when none. |
| `ReadingKeys.ParseNumber` | `text` (string?) | double? | Trims and parses invariant (stored readings use a point); null when empty, unreadable or not finite. |

### ReleaseBundle.cs

`Models/Testing/Suites/ReleaseBundle.cs` · 706 lines

Release bundles: `*.olympus-release.zip` holding `release.json` (name, notes, and per modality the content hash and file of its suite version, optional template version and make templates, D141) plus the suite files (`suites/...`) and template files (`templates/...`). Export builds a bundle from a release; `Read` opens and strictly validates one; `Import` adds the files as drafts; `Status` reports where each item stands; `CreateRelease` makes a draft release once every item has a published version with the bundle's hash. Static, no state; touches `Releases`, `ReleaseItems`, suites, report templates through their managers. Used by `ReleasesViewModel`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BundleItem` (record) | `Modality`, `SuiteFile`, `SuiteHash`, `TemplateFile?`, `TemplateName?`, `TemplateHash?`, `MakeTemplates?` | - | One modality of a bundle (template fields null when the item uses Standard version 1); `MakeTemplateList` is the make templates, empty when none. |
| `BundleMakeTemplate` (record) | `Make`, `File`, `Name?`, `Hash` | - | One make template of a bundle item. |
| `BundleMakeTemplateStatus` (record) | `Make`, `State`, `TemplateVersionId?` | - | Where one make template stands here. |
| `ReleaseBundleRead` (class) | - | - | Result of reading: `Ok` (no errors), `Errors` (one line each with JSON path), `Name`, `Notes`, `Items` (modality order), `Files` (entry name to bytes). |
| `BundleSideState` (enum) | - | - | `Published`, `DraftImported`, `Missing`. |
| `BundleItemStatus` (record) | `Modality`, `Suite` (state), `SuiteText`, `SuiteVersionId?`, `Template` (state), `TemplateText` (plus one "Make: …" line per make template), `TemplateVersionId?`, `MakeTemplates?` | - | `Ready` = the suite, the default template and every make template Published. |
| `BundleImportResult` (record) | `Lines` (report lines), `ImportedDrafts` (int) | - | What an import did. |
| `ReleaseBundle` constants | - | - | `FormatName` "olympus-release-bundle", `ExtensionKind`, `JsonEntryName`, `SchemaVersion`, `StandardTemplateText`, `MaxEntryBytes` 64 MB. `SchemaVersion` is 2 (the newest read); a bundle is written as 2 only when it has a make template, else 1. |
| `ReleaseBundle.SuggestedFileName` | `releaseName` (string) | string | `Safe(name)` + `.olympus-release.zip`. |
| `ReleaseBundle.Safe` (private) | `name` | string | Replaces invalid file-name characters, `/`, `\` by `-` and spaces by `-`; "release" when empty. |
| `ReleaseBundle.Export` | `releaseId` (int) (the never-filled `notices` out parameter was removed, A08-03) | byte[] - the zip | Loads the release and its items (throws `SuiteLifecycleException` for an unknown or empty release, a vanished or draft suite/template version, or any missing step picture). For each modality (ordinal order) adds `suites/<file>` from `SuiteManager.ExportVersionFile`; adds the template file once per template version (not for Standard; `TemplateEntry`), and an item's `makeTemplates` (`{make, file, name, contentHash}`); writes `release.json` (format, schema, exportedAt UTC, exportedBy, app version, release name/notes, items). Compresses with Fastest. |
| `ReleaseBundle.Add` (private) | `zip`, `name`, `bytes` | void | Writes one zip entry. |
| `ReleaseBundle.Read` | `bundleBytes` (byte[]) | `ReleaseBundleRead` | Never throws (except out of memory): any exception becomes one refusal line. |
| `ReleaseBundle.ReadCore` (private) | `bundleBytes` | `ReleaseBundleRead` | Checks the `PK` header, unpacks every entry into memory (each <= 64 MB, total <= `ExportEnvelope.MaxTotalBytes`; names normalised to `/`, case-insensitive), parses `release.json` and validates strictly: unknown properties at every level, format, schemaVersion (number, not newer), release name, each item's modality (known, not repeated), suite file+hash (required), template file+hash(+name) (optional) and `makeTemplates` (`MakeTemplates`: a make once per brand, each with file+hash(+name)). Errors carry JSON paths; any error returns only errors. |
| `ReleaseBundle.Refuse` (private) | `error` | `ReleaseBundleRead` | A result holding one error. |
| `ReleaseBundle.ReadBounded` (private) | `entry` (ZipArchiveEntry) | byte[]? | Reads an entry in chunks and returns null as soon as it passes 64 MB (also when the declared length does). |
| `ReleaseBundle.Text` (private) | `o` (JsonObject), `path` (string), `errors` (list), `node` (JsonNode?) | string? | Reads a required string property (key = last path segment), adding "is required" / "must be text" errors. |
| `ReleaseBundle.FileAndHash` (private) | `node`, `path`, `files`, `errors`, `optional` (bool), `name` (out string?) | (string? File, string? Hash) | Reads `{file, contentHash[, name]}`: allowed keys only, the file must be in the bundle, the hash must be 64 hex digits (lower-cased). A missing node is an error unless optional. |
| `ReleaseBundle.Import` | `bundle` (ReleaseBundleRead) | `BundleImportResult` | Administrators only (`ClientAccess.EnsureAdministrator`); throws `SuiteLifecycleException` for an unreadable bundle. Imports each item's suite and, once per distinct template hash, its template and its make templates; each through `Guarded`, so one failure is a line and the rest continue. |
| `ReleaseBundle.Guarded` (private) | `label`, `lines`, `import` (Func<int>) | int | Runs an import and turns `InvalidOperationException`, `ArgumentException`, `SqliteException` or `IOException` into a "refused" line (0). |
| `ReleaseBundle.ImportSuite` (private) | `bundle`, `item`, `source` (note), `lines` | int (1 when a draft was made) | Skips when a published version with the hash exists or a draft exists (says whether it matches); otherwise reads the file (`SuiteJson.ReadFile`), requires the computed canonical hash to equal the bundle's, the same modality, stores step pictures (any missing picture refuses), then `SuiteManager.ImportDraft`. Writes `TestSuites`, `TestSuiteVersions` (via the manager) and the image folder. |
| `ReleaseBundle.ImportTemplate` (private) | `bundle`, `modality`, `templateName`, `fileName`, `hash`, `source`, `lines` | int | Same for a report-template file: read, check layout hash, skip when a published version fits the modality scope or a draft exists on that template, store pictures, `ReportTemplateManager.ImportDraft`. |
| `ReleaseBundle.SuiteDraftHash` (private) | `draft` (SuiteVersion) | string? | Canonical hash of a stored draft; null when unreadable. |
| `ReleaseBundle.TemplateDraftHash` (private) | `draft` (ReportTemplateVersion) | string? | Canonical layout hash of a draft template; null when unreadable. |
| `ReleaseBundle.FindPublishedTemplate` (private) | `name`, `hash`, `modality` | ReportTemplateVersion? | A published template version with the hash among templates whose scope is "Any" or the modality, the one named `name` first. |
| `ReleaseBundle.Status` | `bundle` | `IReadOnlyList<BundleItemStatus>` | Read-only: per item, the suite is Published (hash found), DraftImported (a draft has the content) or Missing; the template side is Published for Standard, else found/draft/missing likewise (`TemplateStatus`), with display text; each make template likewise. |
| `ReleaseBundle.CreateRelease` | `bundle` | `Release` | Administrators only. Refuses (naming modalities) unless every item is Ready. Picks a free name ("Name (2)" ...), creates a draft release, then saves the items (published suite version id, template version id and make templates per modality); on failure deletes the new empty draft and rethrows. |

### ReleaseDiff.cs

`Models/Testing/Suites/ReleaseDiff.cs` · 61 lines

Compares the items of two releases for the release-notes and "what changed" views.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReleaseItemChange` (record) | `Modality`, `OldVersionId?`, `NewVersionId?` | - | One modality added, removed or pointing at another suite version. |
| `ReleaseTemplateChange` (record) | `Modality`, `OldTemplateVersionId?`, `NewTemplateVersionId?`, `Make?` | - | A modality whose default template version differs (`Make` null; null version = Standard), or whose make template for `Make` was added, removed or changed (null version = none). |
| `ReleaseDiff.Compare` | `a`, `b` (item lists) | `IReadOnlyList<ReleaseItemChange>` | Per modality (case-insensitive, first item wins), the suite version ids that differ, sorted by modality; absent side = null. |
| `ReleaseDiff.CompareTemplates` | `a`, `b` | `IReadOnlyList<ReleaseTemplateChange>` | Only modalities in both releases: the default template change, then each make (by brand) whose make template differs. |

### PracticeDefaults.cs

`Models/Testing/Suites/PracticeDefaults.cs` · 489 lines

The practice defaults (D140): the practice suites and report templates in `PracticeSuites/` ship as embedded resources (`PracticeSuites.<file>`) and are written into the database once, after the suite seed, in one transaction behind `AppSettings['PracticeDefaultsCompleted']`. Each practice suite becomes a new published version of its modality's suite (every earlier version kept; change note "Practice suite from …", source "Built-in practice suite (<file>)"); each template file a published template version; the published release "Practice defaults" holds one item per modality with the first template of the suite that fits its base suite (R603) and becomes the practice default (release pins untouched). A suite or template version with the same content hash is reused, not duplicated; a release with exactly the same items is reused. Rows carry the fixed `SeedDate` (2026-11-30) and computed Uids (taken only when free). Each item also gets its make templates (D141; `PracticeSuiteFile.Makes`), each checked against the suite with that make's layer. A database that got the practice defaults before make templates (marker `PracticeMakeTemplatesCompleted` missing) gets them once in the same way: a new published release "Practice defaults 2" (published releases never change), made the practice default only when the default is a release the practice defaults wrote (`IsBuiltInDefault`: created by the system user, named "Practice defaults…"). A database from before the X-ray shot table (marker `PracticeShotTableCompleted` missing, D142) gets the current files once in the same way (`Republish`: unchanged versions are reused by hash, so only the X-ray suites and report templates become new versions, in a new release "Practice defaults 3" on such a database); a step also sets the missing markers of the steps before it. A failure rolls back and is stored in `PracticeDefaultsLastError`; testing keeps the current release. Off in the test run (`Enabled`).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PracticeSuiteFile` (record) | `Modality`, `SuiteFile`, `TemplateFiles`, `Makes?` (template file → make) | - | One shipped practice suite and its template files (first that fits the base = the default template; a file in `Makes` = that make's template). `MakeOf(file)`. |
| `PracticeDefaults` members | - | - | Const `ReleaseName` ("Practice defaults"); `SeedDate`; `Files` (19, in `Modalities.All` order); `Enabled` (internal); `LastResult`, `PostponedReason`, `LastError` (from AppSettings). |
| `PracticeDefaults.ResetState` (internal) | - | void | Clears `LastResult` and `PostponedReason`. |
| `PracticeDefaults.ReadResource` (internal) | file name | byte[] | The embedded file; throws when missing. |
| `PracticeDefaults.Pending` | - | bool | Enabled, the suite seed is done and the practice defaults or their make templates are not (an existing installation to back up). `Step` (private) names what is left. |
| `PracticeDefaults.TryBackupBeforeUpgrade` | `now` | bool | Reuses a before-upgrade copy with the seed marker that waits for the same step as the live database (`IsCopyBefore`), or takes one; false and `PostponedReason` on failure. |
| `PracticeDefaults.Run` (internal) | `connection` | `SeedResult` | Never throws. AlreadySeeded when disabled or done, Postponed when the backup failed; else builds the plan (reads, validates suites with `SuiteValidator` and templates with `TemplateValidator`, stores template pictures), applies it in one transaction (`Apply` on a database without the practice defaults, `AddMakeTemplates` on one that has them without make templates) and sets the markers; Failed with the stored error. |
| `Apply` / `AddMakeTemplates` / `Items` / `SuiteVersionFor` / `TemplateVersionFor` / `TemplateIdFor` / `ReleaseFor` / `Key` / `SetDefault` / `Complete` (private) | transaction, planned rows | ids | Write or reuse the suite versions, templates (a name taken by another scope gets " (practice)"), template versions and the release (a published release with the same `Key`, make templates included, is reused); audit each publish and the practice-default change; a modality with no practice suite keeps its item from the previous default. |
| `FreeUid` (private) | table, uid | `string?` | The computed Uid, or null when taken. |
| `Plan` (private) | - | - | `Build` reads every file before the transaction; `ChangeNoteFrom` turns "From the practice's …" into "Practice suite from the practice's …". |

### ReleaseManager.cs

`Models/Testing/Suites/ReleaseManager.cs` · 720 lines

Storage and rules for releases: tables `Releases`, `ReleaseItems`, `ReleaseItemTemplates` (make templates, D141), `UserReleasePins`, `UserReleaseNotices`; the practice default (`AppSettings['DefaultReleaseID']`); the release lifecycle (draft, publish, retire); pins; coverage gaps; and the assignment rules that decide which suite version a unit is tested with. Static. Every write checks `ClientAccess.EnsureAdministrator` (except a user recording their own notice) and runs in one transaction; reads of a missing table answer empty. Used by the release/suite designer view models, the unit Testing tab, `TestSessionFactory`, demo data.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReleaseManager.CreateTables` | `connection` | void | Creates the five tables (`TemplateVersionID` and `Uid` columns are added by `SuiteSeeder.CreateSuiteSchema`/`SyncStore`). |
| `ReleaseManager.ReadRelease` / `ReadItem` (private) | `r` (reader) | `Release` / `ReleaseItem` | Row mappers. |
| `ReleaseManager.GetReleases` | - | `List<Release>` | All, by id. |
| `ReleaseManager.GetRelease` | `id` (int?) | `Release?` | One, null for null id/unknown. |
| `ReleaseManager.GetItems` | `releaseId` (an internal overload takes the caller's `transaction`) | `List<ReleaseItem>` | Items ordered by modality, each with its `MakeTemplates` (`Attach`). |
| `ReleaseManager.DefaultRelease` | - | `Release?` | The release whose id is in AppSettings, or null. |
| `ReleaseManager.GetPin` | `userId` | `UserReleasePin?` | The user's pin. |
| `ReleaseManager.SetPin` | `userId`, `releaseId` | void | Admin only. Requires a Published release (else `SuiteLifecycleException`); upserts the pin; audits Created or Changed. An internal overload takes the caller's `transaction` (no access check; `UserManager.SaveAccount`). |
| `ReleaseManager.Id` (private) | `id` | string | Invariant integer text. |
| `ReleaseManager.NotSetUpText` (const) | - | string | Text for the disabled New Test buttons. |
| `ReleaseManager.ResolveFor(int?, Units)` | `userId`, `unit` | `AssignmentResult` | Never throws. NotSetUp when the seed is pending, the tables are missing or the seed marker is unset (or a missing-table error occurs); else `Resolve`. |
| `ReleaseManager.SuiteTablesExist` (private) | - | bool | True when `Releases`, `TestSuites`, `TestSuiteVersions` all exist. |
| `ReleaseManager.Resolve` (private) | `userId`, `unit` | `AssignmentResult` | Rules 1-3: unknown modality is not testable; the user's pin if the release is Published and has the modality (retired or lacking it sets a notice and falls back); else the practice default's item (none = not testable, with the notice); loads the suite version, parses it, reads unit attributes, resolves make/model layers (`SuiteResolver.Resolve`), builds the attribute snapshot (`UnitAttributeReader.ToSnapshot` plus component/hybrid values), expands for-each tests, and returns a `SuiteAssignment` (source Pin, Default or PinFallback) whose template version is `item.TemplateVersionFor(unit.Make)` (the make template of the unit's brand, else the default). |
| `ReleaseManager.ResolveFor(User?, Units)` | `user`, `unit` | `AssignmentResult` | Uses `user?.UserId`. |
| `ReleaseManager.AssignmentFor` | `session` (TestSession), `source` (string?), `rules` (FormulaRuleSet?) | `SuiteAssignment?` | Rebuilds the assignment of an existing session from its stamped suite version, override make/model and stored attribute snapshot (source Retest unless given), resolving the conditions with `rules` or else the session's own `Rules` (WP-69; a retest passes the newest); null when the session has no suite version. |
| `ReleaseManager.WithNotices` (private) | `notice`, `resolved` | string? | Joins the pin notice and the resolved suite's notices with newlines; null when none. |
| `ReleaseManager.CreateDraftRelease` | `name`, `notes`, `copyFromReleaseId` (int?) | `Release` | Admin only. Name must be non-blank and free (case-insensitive). Optionally copies another release's report template and items (with their make templates). One transaction. |
| `ReleaseManager.RequireName` / `RequireNameFree` / `RequireState` (private) | name / transaction, name, exceptId / transaction, id | string / void / string | Trim or `ArgumentException`; `SuiteLifecycleException` when taken; state text or "no such release". |
| `ReleaseManager.SaveDraftRelease` | `releaseId`, `name`, `notes`, `reportTemplate`, `items` | void | Admin only; draft only. Each item must name a known modality (once) and a Published suite version of that suite, and each make template a make (not blank, once per brand); rewrites the row and replaces all items and make templates. Template versions are not checked here (checked at publish). Not audited. |
| `ReleaseManager.DeleteDraftRelease` | `releaseId` | void | Admin only; only a draft; deletes make templates, items and the release. |
| `ReleaseManager.PublishRelease` | `releaseId` | `ReleasePublishResult` | Admin only; draft only. Collects problems (no items; a vanished, non-published or hash-failing suite version; template problems of the default and of each make template) and returns them without writing; else marks Published with date/user and audits a summary naming the template of each item and each make template. |
| `ReleaseManager.LayerMakes` | `version` (SuiteVersion) | `IReadOnlyList<string>` | The makes of the version's override layers, distinct, in suite order (the Releases tab's make suggestions); empty when the definition can't be read. |
| `ReleaseManager.TemplateLabel` (private) | `templateVersionId` | string | "Name vN" for the audit text; falls back to "version id"; never throws. |
| `ReleaseManager.TemplateProblems` (private) | `modality`, `version`, `templateVersionId`, `make?` | `List<string>` | Reasons a template version cannot be released: missing, not published, unreadable layout, or `TemplateFitProblems`. Never throws. |
| `ReleaseManager.TemplateFitProblems` (internal) | `modality`, `definition`, `suiteName`, `templateName`, `scope`, `layout`, `make?` | `List<string>` | Scope mismatch with the modality, or (R603 errors) a test/section the suite resolved for it lacks (the base, no layers, when `make` is null; else with that make's layer); shared by the release publish and `PracticeDefaults`. |
| `ReleaseManager.RetireRelease` | `releaseId`, `confirmedPinnedUsers` | `ReleaseRetireResult` | Admin only; published only. Refuses (no change) when it is the practice default, or when users are pinned and not confirmed; else marks Retired and audits. |
| `ReleaseManager.PinnedUserIds` | `releaseId` | `List<int>` | Users pinned to the release. |
| `ReleaseManager.CoverageGaps` | `releaseId` | `List<ReleaseCoverageGap>` | Modalities of existing units (`EquipmentManager.GetUnits`, all units) that the release has no item for, in modality order. |
| `ReleaseManager.SetPracticeDefault` | `releaseId`, `acknowledgedGaps` | `PracticeDefaultResult` | Admin only; published only. With gaps and no acknowledgement returns the gaps unchanged; else writes AppSettings and audits the change (and the acknowledged gaps). |
| `ReleaseManager.ClearPin` | `userId` | void | Admin only; deletes and audits when a pin exists. An internal overload takes the caller's `transaction` (no access check; `UserManager.SaveAccount`). |
| `ReleaseManager.GetNotice` / `SetNoticeSeen` | `userId` / `userId`, `releaseId` | `UserReleaseNotice?` / void | Reads or upserts the release the user last saw notes for; a missing table is ignored; not audited. |
| `ReleaseManager.EffectiveRelease` | `userId` | `Release?` | The pinned release if Published, else the practice default. |
| `ReleaseManager.GetPins` | - | `List<UserReleasePin>` | All pins. |
| `ReleaseManager.DeletePin` / `DeleteNotice` (internal) | `transaction`, `userId` | void | Used when a user is deleted; ignore a missing table; the pin delete is audited. |
| `ReleaseManager.InsertRelease` / `InsertItem` (internal) | `transaction`, release / item (and `uid`) | int (new id) / void | Raw inserts (an item with its make templates) used by the seeder and by the sync-compatible create path. |
| `ReleaseManager.Read<T>` (private) | `sql`, `map`, `parameters` | `List<T>` | `Db.Query` with the missing-table-means-empty rule. |

### ResolvedSuite.cs

`Models/Testing/Suites/ResolvedSuite.cs` · 71 lines

Result of applying override layers to a suite definition, plus the origin tags.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ResolvedOrigin` (static class) | - | - | Constants `Base`, `Make`, `Model`. |
| `ResolvedTest` (record) | `Test` (SuiteTest), `Origin` (string) | - | A test after all ops and the layer that last set it. |
| `ResolvedSuite` (class) | - | - | State properties: `Scope` ("base", "Make", "Make / Model"), `Make`, `Model`, `Equipment`, `GeneralNotes`, `Constants`, `Pages`, `Tests`, `Problems` (ops that could not apply), `Notices`, `LeftOutIds` (tests dropped by their `when`). |
| `ResolvedSuite.IdsOf` | `testId` | `IReadOnlyList<string>` | The id set (current id first, then previous ids) of the test with that id or whose previous ids contain it; just the id when unknown. Used for history joins. |
| `ResolvedSuite.IdSet` | `test` (SuiteTest) | `IReadOnlyList<string>` | Id then distinct non-blank previous ids (case-insensitive). |
| `ResolvedSuite.TestList` | - | `IReadOnlyList<SuiteTest>` | The tests without origin (a new list each call). |
| `ResolvedSuite.Find` | `id` (string?) | `ResolvedTest?` | Case-insensitive lookup. |

### SuiteAssignment.cs

`Models/Testing/Suites/SuiteAssignment.cs` · 115 lines

The value types around "which suite version is this unit tested with".

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `AssignmentSources` (static class) | - | - | Strings stored in `TestSessions.AssignmentSource`: `pin`, `default`, `pinFallback`, `retest`, `legacy`. |
| `SuiteAssignment` (record) | `SuiteVersion`, `Release?`, `Source`, `OverrideMake?`, `OverrideModel?`, `Notice?`, `Suite?`, `Resolved?`, `UnitAttributes?` (snapshot JSON), `TemplateVersionID?` | - | The chosen suite version, how and from which release, matched override layers and resolved suite. `ReportTemplate` = release's template or "standard"; `SuiteName` = suite name or empty. |
| `AssignmentResult` (class) | - | - | State properties `Assignment`, `NotSetUp`, `DisabledReason`, `Notice`, `IsTestable`. Factories `NotSetUpYet(reason)`, `NotTestable(reason, notice?)`, `Testable(assignment)` (notice taken from the assignment). |
| `ReleaseCoverageGap` (record) | `Modality`, `ActiveUnitCount` | - | A modality with units but no suite in a release. |
| `ReleasePublishResult` (record) | `Published`, `Problems` | - | Publish outcome. |
| `ReleaseRetireResult` (record) | `Retired`, `PinnedUserIds`, `IsPracticeDefault` | - | Retire outcome. |
| `PracticeDefaultResult` (record) | `Changed`, `Gaps` | - | Set-default outcome. |

### SuiteDefinition.cs

`Models/Testing/Suites/SuiteDefinition.cs` · 211 lines

The JSON document model of one suite version (`TestSuiteVersions.Definition`): header lists, constants, input pages, tests and override layers. These classes are serialised by `System.Text.Json` (camelCase, nulls omitted) and are also edited directly by the designer. `CurrentSchemaVersion` is 5.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SuiteDefinition` (class) | - | - | State properties: `Equipment`, `GeneralNotes`, `Constants`, `Pages`, `Tests`, `Overrides`. |
| `SuiteDefinition.Find` | `id` | `SuiteTest?` | Case-insensitive test lookup. |
| `SuiteDefinition.ToJson` | - | string | The stored JSON. |
| `SuiteDefinition.FromJson` | `json` | `SuiteDefinition` | Lenient deserialise (case-insensitive); an empty definition for a JSON null; `JsonException` for bad text. |
| `SuiteConstant` | - | - | `Id`, `Value`, `Unit`, `Label`, `Symbol` (a named suite number). |
| `SuiteTest` | - | - | Constants `Numeric`, `Checklist`, `Informational`. State properties: `Id`, `Name`, `Section`, `Kind`, `Reference`, `Criteria`, `Inputs`, `Formula`, `ResultUnit`, `Decimals`, `Limits`, `Walkthrough`, `Sample`, `When`, `Applies`, `PreviousIds`, `ForEach`; not stored: `ComponentKey` (set on a for-each instance), `IsInstance`, `IsChecklist`, `IsInformational`. |
| `SuiteInput` | - | - | `Id`, `Label`, `Unit`, `Nominal`, `Readings` rule, `Symbol`, `Dicom`. Derived: `ReadingRule` ("1" when blank), `IsMultiReading`, `IsOpenEnded` ("n"), `FixedReadingCount` (int or null). |
| `SuiteLimits` | - | - | `Min`, `Max`, `Pass` formula strings; `MinExclusive`, `MaxExclusive` make a bound strict (a result equal to it fails; printed ">" / "<"). |
| `SuiteSample` | - | - | Demo-reading generator parameters (`Spread`, `Bias`, `Absolute`, `Scale`, `Style` linearity or repeat). |
| `OverrideLayer` | - | - | `Make`, `Model?` (null = every model), `Note`, `Ops`. |
| `OverrideOp` | - | - | Op names `add`, `replace`, `remove`, `patch`, `addPage`, `patchPage`, `removePage`; properties `Op`, `Id`, `Test`, `Page`, `After`, `Set` (JSON merge patch). |

### SuiteDiff.cs

`Models/Testing/Suites/SuiteDiff.cs` · 500 lines

Compares two suite definitions field by field and renders a plain-English summary. Used when publishing (audit text), by the release-notes panel, by the session factory (what changed since the last version) and the designer's Diff screen. Pure.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FieldChange` (record) | `Path`, `Old`, `New` | - | One changed field (e.g. `limits.max`), null = absent. |
| `TestChange` (record) | `Id`, `Name`, `FieldChanges`, `RenamedFrom?` | - | A test in both versions with changes; `RenameText` "renamed a -> b". |
| `TestRef` (record) | `Id`, `Name`, `Section` | - | An added or removed test. |
| `OverrideChange` (record) | `Make`, `Model?`, `Kind` (added/removed/changed), `Changes` | - | A layer change. |
| `SuiteDiffResult` (record) | `HeaderChanges`, `Added`, `Removed`, `Changed`, `OverrideChanges`, `FormattingOnlyCount`, `PageChanges?` | - | The diff. `Categories` lists summary categories; `IsEmpty` ignores formatting-only changes. |
| `SuiteDiffResult.CategoryOf` | `path` | string | formula, limits, inputs, references (reference, dependsOn), walkthrough or other. |
| `SuiteDiffResult.DescribeStepChange` | `change` | string? | "step 3: text changed", "step 3 added" ... for walkthrough step paths; null otherwise. |
| `SuiteDiffResult.DescribePageChange` | `c` | string | Rewrites a page-change path to words (page, table, column, cell, moved, items added/removed/reordered, labels/defaults/demo replaced, added/removed/changed) by chained string replaces. |
| `SuiteDiffResult.Summary` | - | string | "No changes" or e.g. "2 added, 1 removed, 3 changed (formula 1, limits 2); header changed; overrides: Siemens changed; pages ...; layer ...". |
| `SuiteDiffBullets.Build` (`SuiteDiffBullets.cs`) | `diff`, `older`, `newer` | IReadOnlyList<string> | The release notes bullets: tests added / removed / renamed / changed by name (with what changed), suite details, make/model versions by kind, input pages added / removed / changed by name, layer page edits as one count per make/model; `Names` stops after `MaxNames` (6) with "and N more"; an empty diff gives `NoChanges`. |
| `SuiteDiff.Compare` | `a` (older), `b` (newer) | `SuiteDiffResult` | Compares equipment, notes, constants, then pairs tests by id or by a rename (b's previous ids containing an id only a has), reports added/removed, changed fields per pair (including `id`, `previousIds`, `position` for tests that moved off the longest common order, and `dependsOn` via `SuiteDependencyGraph` with renames mapped), then pages and override layers. |
| `SuiteDiff.PrevText` / `Distinct` (private) | test / tests | string? / dictionary | Previous ids as text; first test of each id. |
| `SuiteDiff.MovedIds` (private) | `bOrder`, `common` | `HashSet<string>` | Ids not on the longest increasing run of b-positions (`LongestRun.Mark`). |
| `SuiteDiff.Num`, `ListText`, `Blank`, `Plain` (private) | value / items / text / path,old,new,into | string / string / string? / void | Invariant "R" number, `[a, b]` list, blank to null, add a change when texts differ (ordinal). |
| `SuiteDiff.CompareLists` (private) | `path`, `a`, `b`, `into` | void | One change when the lists differ in order or content. |
| `SuiteDiff.CompareConstants` (private) | `a`, `b`, `into` | void | Added/removed constants and changes to value, unit, label, symbol. |
| `SuiteDiff.Formula` (private) | `path`, `o`, `n`, `into`, `formatting` (ref int) | void | Different formula text is a change unless both tokenise without errors to the same tokens (then it counts as formatting only). |
| `SuiteDiff.TokenKey` (private) | `r` (LexResult) | string | Canonical token string for comparison. |
| `SuiteDiff.CompareTest` (private) | `a`, `b`, `prefix`, `into`, `formatting` | void | Name, section, kind, forEach, reference, criteria, result unit, decimals, formula/when/applies/limits, inputs, walkthrough (purpose, equipment, steps, notes, manufacturer notes) and sample fields. |
| `SuiteDiff.CompareSteps` (internal) | `a`, `b` (List<WalkthroughStep>) | `List<FieldChange>` | The private comparison under `walkthrough.steps`, returned as a list; `TestComparisonViewModel.CompareSteps` words it (code review WP-64, S15-1). |
| `SuiteDiff.CompareSteps` (private) | `path`, `a`, `b`, `into` | void | By position: text/image/caption per common step, added/removed steps, and the list of step texts when the counts differ. |
| `SuiteDiff.StepText` / `NoteText` (private) | step / note | string | A step's text or picture file name; "Make Model: note". |
| `SuiteDiff.CompareInputs` (private) | `a`, `b`, `prefix`, `into` | void | Added/removed inputs by id, changes to label, unit, nominal, readings, symbol, dicom, and `inputs.order` for the shared ids. |
| `SuiteDiff.CompareOverrides` (private) | `a`, `b`, `formatting` | `List<OverrideChange>` | Layers matched by trimmed lower-case make and model; added/removed (with page ops) or changed (note, ops); sorted. |
| `SuiteDiff.IsPageOp` (private) | `o` | bool | addPage, patchPage or removePage. |
| `SuiteDiff.CompareOps` (private) | `a`, `b`, `into`, `formatting` | void | Ops matched by target (test id or `page:id`): added/removed ops, op/after changes, patch (`set`) contents flattened or compared as page nodes, page and test bodies. |
| `SuiteDiff.Flatten` (private) | `node` | dictionary | Dotted path to leaf text of a merge patch. |
| `SuiteDiff.ComparePages` (private) | `a`, `b`, `formatting` | `IReadOnlyList<FieldChange>` | Compares the pages of two definitions via their JSON nodes. |
| `SuiteDiff.PageText` (private) | `n` | string? | A node as text. |
| `SuiteDiff.ComparePageNodes` (private) | `a`, `b`, `path`, `into`, `formatting` | void | Recursive JSON diff: objects by key; arrays of pages/tables/columns/cells matched by `id` (columns also report a moved position); items/statColumns/import column lists compared as normalised sets (items also report reorder); other arrays replaced whole; `.formula` leaves use `Formula`. |

### SuiteEntities.cs

`Models/Testing/Suites/SuiteEntities.cs` · 127 lines

Plain data classes of the suite tables.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SuiteStates` | - | - | `Draft`, `Published`, `Retired` (shared by suite versions and releases). |
| `TestSuite` | - | - | One per modality: `Id`, `Modality`, `Name`, `Description`, created date/by. |
| `SuiteVersion` | - | - | A version row: ids, `VersionNumber` (null while draft), `State`, `SchemaVersion`, `Definition` JSON, `ContentHash`, `BasedOnVersionId`, `ChangeNote`, `Source`, created/modified/published/retired dates and users. `ParseDefinition()` returns `SuiteDefinition.FromJson(Definition)`. |
| `Release` | - | - | `StandardTemplate` const "standard"; `Id`, `Name`, `State`, `Notes`, `ReportTemplate`, created/published/retired dates and users. |
| `ReleaseItem` | - | - | `ReleaseId`, `Modality`, `SuiteVersionId`, `TemplateVersionID?` (null = Standard version 1), `MakeTemplates`; `TemplateVersionFor(make)` = the make template of that brand, else `TemplateVersionID`. |
| `ReleaseMakeTemplate` (record) | `Make`, `TemplateVersionID` | - | One make template of a release item (`ReleaseItemTemplates`). |
| `UserReleasePin` / `UserReleaseNotice` | - | - | A user's pinned release with date/by; the release a user last saw notes for with date. |

### SuiteIds.cs

`Models/Testing/Suites/SuiteIds.cs` · 60 lines

The one rule for a free test id (A08-01). Used by `TestPageCopier.Copy` (library copy), `OutlineViewModel.DuplicateSelected` and `NewTestPatternViewModel` (`FreeTestId`), and by the three "Add test" view-model paths (`NewNumberedTest`). Page ids keep their own rule (`TestPageCopier.Unique`).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SuiteIds.MaxTestIdLength` | - | const int | 40. |
| `SuiteIds.FreeTestId` | `baseId`, `definition` (SuiteDefinition) | string | The base id cleaned (ASCII letters and digits, lower-case first letter, "test" when empty, cut to 40), kept when free, else with 2, 3 ... appended (stem cut so the result stays within 40) until it is not the id or a previous id of any test in the definition (ignoring case). |
| `SuiteIds.FreeTestId` | `baseId`, `taken` (ids) | string | The same rule against a plain list of taken ids. |
| `SuiteIds.NewNumberedTest` | `isTaken` (id predicate), `section` (null = "General") | SuiteTest | A new numeric test: id "test" + the lowest n not taken, name "New test n", the section. Built the same way by the ribbon button and Ctrl+N (`SuiteDraftViewModel.AddTest`, `OutlineViewModel.AddTest`) and the scope's `AddTestHere`; each keeps its own insertion point and its own "taken" rule (WP-34d, A22-25, Q19 b). |

### SuiteJson.cs

`Models/Testing/Suites/SuiteJson.cs` · 794 lines

Canonical form, hashing, strict reading and export of suite files (spec section 8). `Canonical` writes a definition in schema property order with invariant numbers and no whitespace; the SHA-256 of that text is the content hash stored at publish (`SuiteManager`) and checked on import (`ReleaseBundle`). `Read` reads a suite file (or a legacy protocol file via `LegacyProtocolMapper`) and returns every problem as a value with its JSON path. The nested `Reader` class does the strict, path-reporting reading.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SuiteJsonIssue` (record) | `Path`, `Message` | - | One reading problem. |
| `SuiteJsonReadResult` (class) | - | - | `Definition` (null on errors), `Errors`, `Warnings`, `Ok`, and the header fields `Format`, `SchemaVersion`, `Modality`, `SuiteName`, `SuiteDescription`, `VersionNumber`, `State`, `ChangeNote`, `ContentHash`, `IsLegacyProtocol`, `HashMatches` (null when the file has no hash). |
| `SuiteJson` constants | - | - | `SchemaVersion` (= definition's), `NewerSchemaMessage`, `FileFormat` "olympus-test-suite". |
| `SuiteJson.Canonical` | `definition` | string | The compact canonical JSON (text-only walkthrough steps as plain strings). |
| `SuiteJson.CanonicalOfStored` | `storedJson` | string | Canonical form of stored text, without upgrading its schema. |
| `SuiteJson.ComputeHash` | `canonical` | string | SHA-256 lower-case hex. |
| `SuiteJson.Export` | `suite`, `version`, `exportedBy` | string | The indented file text: format, schema, exportedAt, exportedBy, app, suite header, version header (with hash when published), and the definition with every step as an object. |
| `SuiteJson.Iso` (private) | `value` | string | UTC `yyyy-MM-ddTHH:mm:ssZ` invariant. |
| `SuiteJson.Put` / `PutList` (private) | object, key, value(s) | void | Writes a property when non-empty. |
| `SuiteJson.CanonicalNode` (private) | `d`, `stepObjects` | `JsonObject` | Definition in schema order: equipment, generalNotes, constants, pages, tests, overrides. |
| `SuiteJson.StepNode` (private) | `step`, `stepObjects` | `JsonNode` | A plain string for a text-only step in canonical form, else an object (text/image/caption, empty ones omitted). |
| `SuiteJson.TestNode` (private) | `t`, `stepObjects` | `JsonObject` | A test: id, name, section, kind, when, applies, forEach, previousIds, reference, criteria, inputs, formula, resultUnit, decimals, limits, walkthrough, sample. |
| `SuiteJson.LayerNode` (private) | `l`, `stepObjects` | `JsonObject` | A layer and its ops (test, page, sorted set). |
| `SuiteJson.SortedClone` (private) | `node` | `JsonNode?` | Copy with object keys in ordinal order and numbers rewritten as doubles, so equal patches hash equally. |
| `SuiteJson.Read` | `json` | `SuiteJsonReadResult` | Never throws. Detects a legacy protocol (no `format`, has `unitType` and tests with `method`) and delegates; otherwise validates format, schema (newer is refused with a single error), known properties, suite header (modality must be known), version header (ISO date), the definition, and compares the file's hash to the computed canonical hash (a mismatch is a warning). |
| `SuiteJson.Failed` / `IsLegacy` / `ReadLegacy` (private) | path, message / top / json | result / bool / result | Error result; legacy detection; reads a `TestProtocol`, checks modality, name and tests, maps it with `LegacyProtocolMapper` and returns warnings or the failure reason. |
| `Reader.Error`, `Join`, `Known`, `Get`, `Obj`, `Arr` | path/key helpers | - | Error collection, dotted paths, unknown-property check, required property access. |
| `Reader.Str` | `o`, `path`, `key`, `required`, `maxLength` | string? | A trimmed string; blank counts as absent (error when required); length checked. |
| `Reader.StrList` | `o`, `path`, `key` | `List<string>` | Trimmed non-blank strings; non-strings are errors. |
| `Reader.Num` / `Int` / `Bool` | `o`, `path`, `key`, `required` | double? / int? / bool? | Typed readers with errors (finite number, 32-bit integer, true/false). |
| `Reader.CheckName` (private) | `path`, `id`, `what`, `seen` | void | Id rule `^[a-z][A-Za-z0-9]*$`, at most 40 chars, not a reserved word, not repeated (case-insensitive). |
| `Reader.Definition` | `d`, `path` | `SuiteDefinition` | Reads equipment, notes, pages, constants (unique ids), tests (at least one; unique ids) and override layers. |
| `Reader.Test` (private) | `t`, `path`, `testIds`, `hasPages` | `SuiteTest` | Reads and checks one test: id rule and uniqueness, name, section, kind, reference, criteria, when, applies, previous ids, forEach kind, inputs (at least one unless the suite has pages), formula (required unless checklist; forbidden for checklist), decimals 0-6, limits (min/max or pass, not for checklists), walkthrough, sample. |
| `Reader.ReadingsRule` (private) | `n`, `path` | string? | "1" to "20" or "n"; "1" is stored as absent. |
| `Reader.PreviousIdList` (private) | `t`, `path` | `List<string>?` | Distinct previous ids that follow the id rule; null when none. |
| `Reader.Walkthrough` / `Steps` (private) | `w`, `path` | `TestWalkthrough` / `List<WalkthroughStep>` | Purpose, equipment, steps (string or object; blank ones dropped), notes, manufacturer notes (make and note required). |
| `Reader.Sample` (private) | `s`, `path` | `SuiteSample` | Spread >= 0, bias, absolute, scale > 0, style linearity or repeat. |
| `Reader.Layer` / `Op` (private) | `l` / `o`, `path` | `OverrideLayer` / `OverrideOp` | A layer needs a make and at least one op; an op needs a known `op`, and `id`, `test`, `set` or `page` as its kind requires. |

### SuiteJson.Images.cs

`Models/Testing/Suites/SuiteJson.Images.cs` · 159 lines

Partial of `SuiteJson`: step pictures in suite files. Finds every picture path a definition names (tests, tests inside override ops, `walkthrough.steps` of patch ops), embeds them on export (JSON with embedded pictures, or a ZIP when large) and stores them again on import, pointing the steps at the newly stored names.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SuiteFileRead` (record) | `Result` (SuiteJsonReadResult), `Images` (path to bytes) | - | A suite file opened through the envelope. |
| `ImageImportResult` (record) | `Warnings`, `Errors` | - | Outcome of storing pictures; `Ok` = no errors. |
| `SuiteJson.ImageSlot` (private record) | `TestId`, `StepNumber`, `Path`, `Set` (Action<string?>) | - | One place naming a picture and a setter that rewrites or clears it. |
| `SuiteJson.ImageSlots` (private) | `d` (SuiteDefinition) | `IEnumerable<ImageSlot>` | Walks tests, override-op tests and patch `walkthrough.steps` object steps with a non-blank `image`. |
| `SuiteJson.StepSlots` (private) | `test` | `IEnumerable<ImageSlot>` | The picture slots of one test's steps. |
| `SuiteJson.ImagesOf(SuiteDefinition)` | `definition` | `IReadOnlySet<string>` | Distinct raw picture paths (ordinal). |
| `SuiteJson.ImagesOf(string)` | `storedDefinitionJson` | `IReadOnlySet<string>` | Same from stored text; throws `JsonException` when unreadable. |
| `SuiteJson.PrepareImages` | `definition`, `imagesInFile`, `store` (Func<byte[], string?>) | `ImageImportResult` | For each distinct path the file carries, stores the bytes (error when they do not decode); steps naming it are repointed to the stored path; steps whose picture is not in the file are cleared and listed as warnings. Mutates the definition. |
| `SuiteJson.ExportFile` | `suite`, `version`, `exportedBy`, `readImage` (Func<string, byte[]?>), `isZip` (out), `missingImages` (out) | byte[] | The file text from `Export` plus the pictures read through `readImage`, written by `ExportEnvelope.Write` (ZIP when over its JSON limit); unreadable pictures are listed, the step keeps naming them. |
| `SuiteJson.ReadFile` | `fileBytes` | `SuiteFileRead` | Opens the envelope (JSON or ZIP), reports an envelope problem as an error at path `file`, else reads the JSON strictly. |

### SuiteJson.Pages.cs

`Models/Testing/Suites/SuiteJson.Pages.cs` · 122 lines

Partial of `SuiteJson`: input pages in JSON. Serialises a page to a node (canonical, for hashing, diffing and patching) and reads page JSON strictly with the nested `Reader` partial.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SuiteJson.PageNode` (internal) | `page` (SuitePage) | `JsonObject` | camelCase, nulls omitted; each table's `import.columns` is sorted by key so equal pages serialise equally. |
| `SuiteJson.ReadPageNode` (internal) | `node` (JsonObject), `errors` (out) | `SuitePage` | Re-parses a copy of the node with the strict page reader (used after merging a page patch). |
| `Reader.Objects<T>` (private) | `o`, `path`, `key`, `required`, `read` | `List<T>` | Reads an array of objects with a per-item reader; non-objects are errors. |
| `Reader.Pages` / `Page` / `Table` / `Cell` | JSON object, path | `List<SuitePage>` / `SuitePage` / `PageTable` / `PageCell` | Strict readers: unknown properties are errors; `id`, `name`, `rows`, `columns` required where applicable. |
| `Reader.Strings` (private) | `o`, `p`, `key` | `List<string>?` | Null when the key is absent; non-string items are errors. |
| `Reader.Enum` (private) | `o`, `p`, `key`, `required`, `fallback`, `values` | string | A string that must be one of the values (error otherwise; returns the text or fallback). |
| `Reader.Rows` | `o`, `p` | `PageRows` | Mode fixed or open, labels, start, maxRows. |
| `Reader.Import` | `o`, `p` | `PageImport` | Column header lists, rowHeader, skipRows, decimal (auto, comma, point). |
| `Reader.Values` (private) | `o`, `p`, `key`, `kind` | `List<JsonNode?>?` | Defaults/demo arrays: numbers (or null) for reading/calculated columns, strings for others; deep-cloned. |
| `Reader.Column` | `o`, `p` | `PageColumn` | Kind (reading, calculated, choice, text), formula, decimals, symbol, items, defaults, demo. |

### SuiteManager.cs

`Models/Testing/Suites/SuiteManager.cs` · 482 lines

Storage and lifecycle of test suites and versions (`TestSuites`, `TestSuiteVersions`): reads, draft create/save/delete, publish (validate, hash, number, audit in one transaction), retire, import/export of files, step-image storage and the list of referenced images for the orphan sweep. Static; one draft at most per suite (unique partial index); published and retired versions are immutable. Writes require an administrator. Missing tables read as empty. `SuiteImageSweep` deletes unreferenced pictures older than 30 days; `PublishResult` and `SuiteLifecycleException` (an `InvalidOperationException`) are declared here too.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SuiteManager.CreateTables` | `connection` | void | Creates both tables and the unique indexes (version number per suite; one draft per suite). |
| `SuiteManager.ReadSuite` / `ReadVersion` (private) | reader | `TestSuite` / `SuiteVersion` | Row mappers. |
| `SuiteManager.GetSuites` | - | `List<TestSuite>` | All suites by modality. |
| `SuiteManager.GetSuiteByModality` | `modality` (string?, any spelling) | `TestSuite?` | The suite for the canonical modality. |
| `SuiteManager.GetVersions` | `suiteId` | `List<SuiteVersion>` | Newest first, a draft first. |
| `SuiteManager.GetVersion` | `id` (int?) | `SuiteVersion?` | One version. |
| `SuiteManager.GetLatestPublished` | `suiteId` | `SuiteVersion?` | Highest-numbered published. |
| `SuiteManager.GetDraft` | `suiteId` | `SuiteVersion?` | The draft. |
| `SuiteManager.InsertSuite` / `InsertVersion` (internal) | transaction, entity, `uid` | int (new id) | Raw inserts (the seeder passes deterministic uids). |
| `SuiteManager.CreateSuite` | `modality`, `name`, `description` | `TestSuite` | Admin only; known modality, name required, one suite per modality (`SuiteLifecycleException`). |
| `SuiteManager.CreateDraft` | `suiteId`, `copyFromVersionId` (int?), `replaceExistingDraft` (bool, default false) | `SuiteVersion` | Admin only; refused when a draft exists (with `replaceExistingDraft` deleted in the same transaction as the insert, so a failure keeps it); optionally copies a published or retired version of the same suite (records `BasedOnVersionId`). |
| `SuiteManager.SaveDraft` | `versionId`, `definition` | void | Admin only; draft only; writes the definition JSON and modified date. Not audited, not validated. |
| `SuiteManager.DeleteDraft` | `versionId` | void | Admin only; draft only. |
| `SuiteManager.DeleteSuite` | `suiteId` | void | Admin only; refused when any published or retired version exists; deletes its drafts and the suite. |
| `SuiteManager.Retire` | `versionId` | void | Admin only; published only; refused while a published release includes it; marks retired and audits. |
| `SuiteManager.RequireDraft` (private) | transaction, id, refusal | void | Throws when the version is missing or not a draft. |
| `SuiteManager.Publish` | `versionId`, `changeNote`, `acknowledgedWarningCodes` | `PublishResult` | Admin only; draft only; change note required. Validates with `SuiteValidator` (based-on, history, previous published, image check); any error, or a warning not acknowledged, returns the problems without writing. Otherwise diffs against the previous published version, assigns the next number, stores the canonical hash, publishes and audits the summary. |
| `SuiteManager.VerifyHash` | `v` | bool | True for drafts; else the canonical hash of the stored text must equal `ContentHash` (logs an error otherwise). |
| `SuiteManager.IsHashValid` | `versionId` | bool | Loads the version and verifies it. |
| `SuiteManager.ComputeStoredHash` (private) | `stored` | string | `ComputeHash(CanonicalOfStored(stored))`. |
| `SuiteManager.ImportDraft` | `read` (SuiteJsonReadResult), `sourceNote`, `replaceExistingDraft` | `SuiteVersion` | Admin only; the read must be Ok with a known modality. Creates the suite if absent, deletes or refuses over an existing draft, inserts a draft (source text), audits "Imported". |
| `SuiteManager.ExportVersion` | `versionId` | string | File text for a version under the current user's name. |
| `SuiteManager.ExportVersionFile` | `versionId`, `isZip` (out), `missingImages` (out) | byte[] | File with embedded step pictures read from the `TestSuites/images` store. |
| `SuiteManager.StoreImportedImages` | `definition`, `imagesInFile` | `ImageImportResult` | Admin only; stores pictures via `ContentImageStore.AddStoredAsync` (waited on synchronously) and repoints the steps. |
| `SuiteManager.StepImageExists` | `storedPath` | bool | Whether the picture exists in the step image folder (S410). |
| `SuiteManager.ReferencedImages` | - | `IReadOnlySet<string>` | Every step picture named by any suite version or test library entry (case-insensitive, `/` slashes). Throws when anything cannot be read, so the sweep deletes nothing then. |
| `SuiteManager.AddDefinitionImages` / `AddTestImages` / `AddPatchImages` / `AddImage` (private) | set, definition/test/patch/path | void | Collect picture paths from tests, override-op tests and patch steps. |
| `SuiteManager.Read<T>` (private) | sql, map, parameters | `List<T>` | Query with missing-table-means-empty. |
| `SuiteImageSweep.SweepImages` | `store` (ContentImageStore), `now` | int | Deletes unreferenced pictures at least 30 days old; logs and returns the count; never throws (failure = 0). |
| `PublishResult` (record) | `Published`, `Problems`, `DiffSummary`, `VersionNumber` | - | Publish outcome. |
| `SuiteLifecycleException` | `message` | - | A lifecycle step was refused. |

### SuitePages.cs

`Models/Testing/Suites/SuitePages.cs` · 78 lines

Plain data classes for input pages inside a suite definition (all serialised in the definition JSON).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SuitePage` | - | - | `Id`, `Name`, `Test` (owning test id, null = shared), `Tables`, `Cells`. |
| `PageTable` | - | - | `Id`, `Label`, `Rows`, `RowLabel`, `StatColumns`, `Import`, `Columns`. |
| `PageRows` | - | - | Consts `Fixed`, `Open`; `Mode`, `Labels` (fixed), `Start`, `MaxRows` (open). |
| `PageColumn` | - | - | Consts `Reading`, `Calculated`, `Choice`, `Text`; `Id`, `Label`, `Unit`, `Kind`, `Formula`, `Decimals`, `Symbol`, `Items` (choice), `Defaults`, `Demo` (JSON values). |
| `PageCell` | - | - | A cell outside tables: `Id`, `Label`, `Unit`, `Kind` (reading or calculated), `Formula`, `Decimals`, `Symbol`, `Demo` (double?). |
| `PageImport` | - | - | Meter-file mapping: column header lists, `RowHeader`, `SkipRows`, `Decimal`. |

### SuiteProblem.cs

`Models/Testing/Suites/SuiteProblem.cs` · 33 lines

The validation finding type.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ProblemSeverity` | - | - | Strings `error`, `warning`, `info`. |
| `SuiteProblem` (record) | `Code` (S401 to S428, W502 to W514, I506, F2xx), `Severity`, `Scope` ("base", "Make", "Make / Model"), `TestId?`, `Message` | - | One finding; `IsError` (blocks publishing), `IsPageProblem`. |
| `SuiteProblem.IsPageCode` | `code` (string) | bool | True for four-character codes F218-F227, S414-S424, W509-W512. |

### SuiteResolver.cs

`Models/Testing/Suites/SuiteResolver.cs` · 477 lines

Applies override layers (base, then make, then make + model) to a suite definition to give the resolved suite for a unit, then drops tests whose `when` condition is false. Also holds the JSON merge-patch machinery for test patches (`patch` ops) and keyed page patches (`patchPage`). Static and pure; used by `ReleaseManager`, `SuiteValidator`, the override editor and tests. Problems found while applying ops are returned in `ResolvedSuite.Problems` (S401-S407, S418-S424), never thrown.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SuiteResolver.SameId` / `SameSection` (private) | ids / sections | bool | Case-insensitive id match; section match on `TextTools.Norm`. |
| `SuiteResolver.Resolve` | `definition`, `make`, `model` (string?), `attributes` (unit attribute values, optional), `rules` (FormulaRuleSet, newest by default) | `ResolvedSuite` | Finds the make layer (no model) and, when both make and model are given, the model layer (matching trimmed, case-insensitive), resolves them and applies conditions with the test session's formula rules (WP-69). |
| `SuiteResolver.ApplyConditions` (private) | `resolved`, `attributes`, `rules` | `ResolvedSuite` | Evaluates each test's `when` with `rules` over the suite constants (the first of a repeated id) and unit values: false leaves the test out (id in `LeftOutIds`, its owned pages dropped); true keeps it; missing data (E310) or any other problem keeps it and adds a notice. Returns the input unchanged when no test has a condition. |
| `SuiteResolver.MissingLabel` (private) | `message` | string | The quoted field label in an E310 message, mapped through `UnitAttributeReader.LabelFor`. |
| `SuiteResolver.ResolveLayers` | `definition`, `makeLayer`, `modelLayer` | `ResolvedSuite` | Clones every test and page (JSON round trip), applies the make then the model layer (test ops, removal of pages owned by removed tests, page ops) and sets scope, make, model, equipment, notes and constants. Used by the validator too. |
| `SuiteResolver.ScopeOf` (private) | `layer` | string | "Make" or "Make / Model". |
| `SuiteResolver.Clone` (internal) | `test` | `SuiteTest` | JSON round-trip copy (drops `ComponentKey`). |
| `SuiteResolver.Apply` (private) | `tests` (list), `layer`, `origin`, `problems` | void | Runs each non-page op once per test id: `add` (id must be free; `after` must exist in the same section, else end of the section), `replace` (same id, full test), `remove`, `patch` (merge patch; `id` and `kind` cannot be patched). Failures become S401, S402, S403, S406 or S407 problems and the op is skipped. |
| `SuiteResolver.ApplyMergePatch(test, set)` | `test`, `set` | `SuiteTest` | Applies a patch to a copy (error discarded). |
| `SuiteResolver.ApplyMergePatch(test, set, out error)` | `test`, `set`, `error` (out string?) | `SuiteTest` | Serialises the test to a node, merges, deserialises; on any problem returns a clone of the original and sets `error`. |
| `SuiteResolver.Find` (private) | `obj`, `name` | string? | The existing key matching a name case-insensitively. |
| `SuiteResolver.Merge` (private) | `target`, `patch`, `topLevel`, `error` (ref) | void | RFC 7386-style merge: null removes, objects merge recursively, other values (including arrays) replace; at top level `inputs` is a keyed map handled by `MergeInputs` and `inputOrder` reorders inputs. |
| `SuiteResolver.MergeInputs` (private) | `target`, `value`, `error` (ref) | void | Per-input-id patch: null removes an input, an object merges into an existing input or adds a new one (new input needs a label). |
| `SuiteResolver.ApplyPages` (private) | `pages`, `layer`, `usedIds`, `problems` | void | Page ops: `addPage` (id not used earlier in scope), `removePage`, `patchPage` (merges the keyed patch into the page node, re-reads it strictly). Duplicate targets in one layer are S419, bad ids S418, bad patch S420-S424. |
| `SuiteResolver.MergePages` / `MergePageObject` (private) | `target`, `patch`, `type`, `error` (ref) | void | Keyed patch of a page/table/column/cell: allowed properties and identity keys per type from `PageSchema`; `tables`/`cells`/`columns` are maps by id (null removes, new items need no id in the body, new tables need rows and columns); `rows`/`import` merge by type; `tableOrder`/`cellOrder`/`columnOrder` reorder. Errors are returned as "Sxxx: message" strings. |

### SuiteSeeder.cs

`Models/Testing/Suites/SuiteSeeder.cs` · 502 lines

First start-up after the suite upgrade (spec 2.3). Backs the database up, creates the suite tables and columns, imports the 14 effective legacy test protocols as published version 1 of each suite, groups them in the release "Imported protocols" made the practice default, back-fills `TestSessions.SuiteVersionID`, and self-checks completed sessions against version 1. Guarded by `AppSettings['SuiteSeedCompleted']`; runs the whole seed in one transaction and rolls back on failure (the next start retries). Seeded rows carry the fixed `SeedDate` and deterministic uids so two installations produce identical rows for sync. Static; in-memory state (`State`, `LastResult`) guarded by a lock only in `Finish`/`ResetState`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SeedOutcome` (enum) | - | - | `Seeded`, `AlreadySeeded`, `Failed`, `Postponed`. |
| `SeedResult` (record) | `Outcome`, `Error?` | - | Result of `Run`/`TryAgain`. |
| `SeedState` (record) | `Pending`, `PostponedReason?` | - | In-memory view: seed not completed; backup error while postponed. |
| `SuiteSeeder` members | - | - | Consts `ImportedReleaseName`, `SystemUser`; `SeedDate`; properties `State`, `LastResult`, `LastSelfCheck` (internal), `LastError` (from AppSettings), `Fallbacks` (modalities whose local protocol file fell back to the built-in one). |
| `SuiteSeeder.ResetState` | - | void | Clears the state, the cached pending answer and `PracticeDefaults`' state (tests, new database). |
| `SuiteSeeder.PrepareStartup` | `desktopLifetime` (bool), `now` | bool | Reads `SuiteSeedPending`, sets `State`, and returns whether `EnsureCreated` may include the suite steps: false when a desktop start had to back up and the backup failed. With no seed pending but `PracticeDefaults.Pending()`, a desktop start takes the practice defaults backup (`PracticeDefaults.TryBackupBeforeUpgrade`); its failure postpones only the practice defaults and still returns true. |
| `SuiteSeeder.TryBackupBeforeUpgrade` | `now` | bool | Reuses the pending upgrade backup or creates one (prefix includes the database file name); false and `State.PostponedReason` on failure. |
| `SuiteSeeder.UpgradePrefix` (internal) | - | string | Backup name prefix for this database file. |
| `SuiteSeeder.FindPendingUpgradeBackup` | - | `BackupInfo?` | Newest valid backup with this prefix whose copy has no seed marker, only when the live database already has the suite tables. |
| `SuiteSeeder.FindBeforeUpgradeCopy` (internal) | `isPendingCopy` (Func<SqliteConnection,bool>) | `BackupInfo?` | Newest valid before-upgrade copy of this database file whose read-only connection satisfies the predicate (the suite seed's and the practice defaults' reuse rule). |
| `SuiteSeeder.LiveHasSuiteTables` / `IsPreUpgradeCopy` (private) | - / backup, predicate | bool | `TestSuites` exists; backup validates and satisfies the predicate. |
| `SuiteSeeder.TryAgain` | `now` | `SeedResult` | Admin only. Ensures a backup, then runs `DatabaseSchema.EnsureCreated(true)` and returns its result. When only the practice defaults are left (seed done, `PracticeDefaults.Pending()`), takes their backup (Postponed on failure, the seed state untouched) and returns `PracticeDefaults.LastResult`. |
| `SuiteSeeder.Run` | - | `SeedResult` | Never throws. Creates the schema, returns AlreadySeeded (also seeding the Standard report template) or builds the import plan, seeds in one transaction, logs fallbacks, runs the self-check, seeds the Standard template, and records failure text in AppSettings. Either way it then runs `PracticeDefaults.Run` (its own transaction, marker and error; the seed result is not changed by it). |
| `SuiteSeeder.Finish` (private) | `result` | `SeedResult` | Stores `LastResult` and clears the pending state on success. |
| `SuiteSeeder.RememberError` (private) | `message` | void | Writes `SuiteSeedLastError` outside the rolled-back transaction. |
| `SuiteSeeder.CreateSuiteSchema` (internal) | `connection` | void | Creates `AppSettings`, suite, release, template and library tables; adds `TemplateVersionID` to `ReleaseItems`/`TestSessions`, the stamp columns and then `FormulaRules INTEGER` (WP-69, NULL for existing rows) to `TestSessions` (`Db.EnsureColumns`); then `SyncStore.EnsureSchema`. |
| `SuiteSeeder.Seed` (private) | `t` (transaction), `plan` | `Dictionary<string,int>` | Inserts each suite and its published v1 (canonical hash, audit), the "Imported protocols" release with its items, the practice default, the back-fill, fallback list and the completion marker. |
| `SuiteSeeder.BackFill` (private) | `t`, `versionIds`, `now` | void | Every session with no suite version: a known modality links to v1 (source `legacy`), others only get source `legacy` and are logged. Audits a summary row. |
| `SuiteSeeder.RunSelfCheck` (private) | `plan`, `versionIds` | void | Re-evaluates every Complete linked session with `SuiteTestEvaluator`, logs differences and keeps them in `LastSelfCheck`; failures are only logged. |
| `SuiteSeeder.CheckSession` (private) | `session`, `entry` | `IEnumerable<string>` | One line per stored result that v1 does not reproduce (value to 1e-9 or status), evaluated with the original formula rules (a stored pre-suite session). |
| `SuiteSeeder.SameStored` / `Show` / `Id` (private) | values / value / id | bool / string / string | Comparison within 1e-9; "0.########" text; invariant int text. |
| `SuiteSeeder.Entry` / `ImportPlan` (private) | - | - | A planned suite (modality, file, name, description, definition, source note, fallback reason, protocol version); `ImportPlan.Build` maps each modality's effective protocol (falling back to the built-in default when the local file cannot be mapped) with `LegacyProtocolMapper`. |

### SuiteValidator.cs

`Models/Testing/Suites/SuiteValidator.cs` · 621 lines

The publish-time checks of a suite definition: the base and every make and make + model layer, each resolved and checked as a whole suite. Produces `SuiteProblem`s: S4xx errors (ids, layers, op targets, walkthrough steps and pictures, readings rule, input pages, for-each), W5xx warnings (no limits, unused inputs, returning ids, stale overrides, unread pages), I506 info, and formula codes from `FormulaValidator` prefixed by the layer scope. A warning a parent layer already gave is not repeated in its child layer. Pure; the image check is injected. Used by `SuiteManager.Publish` and the designer.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SuiteValidator.Validate` | `definition`, `basedOn`, `history`, `modality`, `lastPublished`, `imageExists`, `forPublish` | `IReadOnlyList<SuiteProblem>` | Runs previous-id checks, W503, the test-id rule (S408), duplicate ids (S403), duplicate constant ids ignoring case (S428, WP-69), the base checks, then each layer (S405 no make, S404 duplicate layer; resolve; compare against the previous published layers; checks; base-change warnings when copied from a version). `forPublish` is not used. |
| `SuiteValidator.ValidateCount` (internal) | - | int | How many times `Validate` ran in this process (Interlocked); the designer tests count one validation per pause with it. |
| `SuiteValidator.SameId` / `IsModelLayer` / `ScopeOf` / `Key` / `SeverityOf` (private) | - | - | Id match, layer helpers, dedupe key, severity from the code's first letter (names compare through `TextTools.Norm`). |
| `SuiteValidator.AddIdProblem` (private) | `problems`, `scope`, `id` | void | S408 unless the id is non-empty, <= 40 chars and matches the id pattern. |
| `SuiteValidator.AddConditionReadWarnings` (private) | `problems`, `resolved`, `scope`, `prefix`, `checkAll`, `ownKeys`, `parentKeys` | void | W507: a test whose formula or limits read a test that has a condition. |
| `SuiteValidator.AddSuiteChecks` (private) | `problems`, `resolved`, `scope`, `checkAll`, `ownKeys`, `parentKeys`, `unitKeys`, `imageExists`, `previous`, `previousResolved`, `basePages`, `forEachKeys` | void | Adds resolver problems of this scope, formula and page-formula problems (de-duplicated against the parent layer, with a "removed by layer" hint for F218), page checks, for-each checks, layer previous-id checks, W507, page read checks, then per test (layer: only touched tests) S409, W508, S413, walkthrough problems and W502 unused inputs. |
| `SuiteValidator.AddWalkthroughProblems` (private) | `problems`, `test`, `scope`, `prefix`, `imageExists` | void | S411 no steps; S412 step without text or picture; S410 picture missing (when an image check is given). |
| `SuiteValidator.FileNameOf` (private) | `storedPath` | string | Last path segment. |
| `SuiteValidator.AddLayerPreviousIdProblems` / `AddPreviousIdProblems` (private) | problems, resolved or definition, scope/basedOn | void | S408: a previous id equal to a current id or shared by two tests; in the base also previous ids dropped since the based-on/last published version. |
| `SuiteValidator.Node` (private) | `test` | `JsonNode?` | The test as a JSON node. |
| `SuiteValidator.AddBaseChanges` (private) | problems, layerStart, definition, basedOn, layer, scope | void | For a layer's ops against the older base: S403 (added id now exists in base), S401 (target removed or renamed), W505 (replaced test changed), I506 (removed test changed), W504 (patched path changed in base). |
| `SuiteValidator.Paths` / `Dig` (private) | patch / node, path | paths / `JsonNode?` | Leaf paths of a patch; case-insensitive path lookup (arrays by `id`). |
| `SuiteValidator.AddPageChecks` (private) | problems, resolved, scope, prefix, previous | void | Input page rules: `data` reserved (S414), at most 20 pages, ids (S415), owner test exists and is not a checklist (S416), table and cell counts, cell kinds, row mode and counts, column counts and kinds, reserved column ids, textual column properties and items (S422), defaults/demo shape and size, text limits, import mapping (S423), W512 lost choice items. |
| `SuiteValidator.AddForEachChecks` (private) | problems, resolved, scope, prefix, ownKeys, parentKeys, forEachKeys | void | S426 for-each kind not offered by the modality or on a test that owns a page; W513 when no formula reads the component; S427 when another test reads a for-each test's result. |
| `SuiteValidator.TestsRead` / `ReadsComponent` (private) | `test` | `IEnumerable<string>` / bool | Test ids read by a test's formulas (formula, applies, limits); whether any formula reads a component variable. |
| `SuiteValidator.AddPageReadChecks` (private) | problems, resolved, scope, prefix, ownKeys, parentKeys | void | S417 a test with no inputs and no page read; W509 page never read; W511 shared page read by one test; W510 reading cell or column never read. |

### TestLibrary.cs

`Models/Testing/Suites/TestLibrary.cs` · 273 lines

Storage of the test library (`TestLibrary` table): suite tests, with the input pages they own, saved by an administrator for reuse. Copies into a suite are independent. Writes require an administrator and are not audited. Stored `Definition` is a bare test JSON, or a wrapper `{schemaVersion, test, pages}` when pages exist.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LibraryEntry` (class) | - | - | `Id`, `Name`, `Modality?`, `Test`, `Pages`, `ModifiedDate`, `ModifiedBy`, `IsUnreadable` (init; the placeholder of a row whose stored test can't be read, A08-17), `UnreadableMessage` (the tab's line for it, null when readable). |
| `TestLibrary.UnreadableMessage` | - | `const string` | "This test can't be read. Delete it, or restore it from a backup." |
| `TestLibrary.CreateTable` (internal) | `connection` | void | Creates the table. |
| `TestLibrary.List` | `modality` (string?) | `List<LibraryEntry>` | Entries of a modality plus those with none, or all when null, by name; a row whose stored test can't be read gives a placeholder (`IsUnreadable`, empty test, name and modality kept, logged as a warning) instead of failing the list (A08-17). |
| `TestLibrary.Get` | `id` | `LibraryEntry?` | One entry; strict, throws when the stored test can't be read (copying into a suite uses it). |
| `TestLibrary.Save(name, modality, test)` | name, modality, test | int | Saves a bare test (see next). |
| `TestLibrary.Save(name, modality, test, pages)` | + `pages` | int - new row id | Admin only; name required; writes the wrapper when pages are given. |
| `TestLibrary.Update` | `id`, `name`, `modality`, `test`, `pages` (null keeps the stored pages) | void | Admin only; replaces name, modality, definition; throws `InvalidOperationException` for an unknown id. |
| `TestLibrary.Rename` | `id`, `name` | void | Admin only. |
| `TestLibrary.Delete` | `id` | void | Admin only; throws for an unknown id. |
| `TestLibrary.CopyInto` | `id`, `draft` | `SuiteTest` | The copy from `CopyIntoWithPages`, test only. |
| `TestLibrary.CopyIntoWithPages` | `id`, `draft` | `LibraryCopy` | Reads the entry (throws if missing) and returns an independent copy with ids unique in the draft and formulas rewritten, via `TestPageCopier.Copy`. |
| `TestLibrary.ReadEntry` (private) | reader | `LibraryEntry` | Row mapper (parses the definition). |
| `TestLibrary.ReadListedEntry` (private) | reader | `LibraryEntry` | `ReadEntry`, or the unreadable placeholder on `JsonException`, `InvalidCastException` or `NotSupportedException`. |
| `TestLibrary.Wrapper` (private) | - | - | The stored wrapper shape. |
| `TestLibrary.ToJson` (private) | `test`, `pages` | string | Wrapper JSON when pages exist, else the bare test. |
| `TestLibrary.ParseDefinition` (internal) | `json` | (SuiteTest, List<SuitePage>) | Reads either shape leniently; throws `JsonException` for unreadable text. |
| `TestLibrary.CleanName` / `CleanModality` / `Missing` (private) | - | string | Trim (name required), trim or null, error text. |

### TestPageCopier.cs

`Models/Testing/Suites/TestPageCopier.cs` · 71 lines

Copies a suite test with the input pages it owns (or reads) into a draft: new unique ids, pages re-owned by the copy, and `{data.page...}` references rewritten. Also the generic JSON deep clone used by the page editors. Used by `TestLibrary`, the outline (duplicate) and the library view model.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TestPageCopier.Clone<T>` | `value` | T | JSON round-trip deep copy. |
| `TestPageCopier.Unique` | `id`, `existing` (ids) | string | For page, cell, table and column ids (not tests, see `SuiteIds`): the id, or `id_2`, `id_3` ... the first not in `existing` (case-insensitive). |
| `TestPageCopier.Copy` | `test`, `owned` (pages), `target` (SuiteDefinition), `sharedRead` (pages, optional) | `LibraryCopy` (test, pages) | Clones the test with a free id (`SuiteIds.FreeTestId`: digits appended, not a current or previous id of any target test) and no previous ids; includes shared pages the test reads (found by `PageReadAnalysis`) as owned copies; gives each page an id unique among the target's pages and add-page ops; sets `page.Test`; rewrites references with `Rewrite`. Originals are untouched. |
| `TestPageCopier.Rewrite` | `test`, `pages`, `mapping` (old to new `data.` path) | void | Rewrites formula, applies and limits of the test, and cell and column formulas of the pages. |
| `TestPageCopier.RewriteFormula` | `text`, `mapping`, `rowVariables` | string? | Parses the formula and replaces each variable whose path equals or starts with a mapped key (longest key first) with the mapped path, editing from the end so positions stay valid; unparseable text is returned unchanged. |

### TestPatterns.cs

`Models/Testing/Suites/TestPatterns.cs` · 237 lines

The ready-made test shapes of "Suggest From Pattern" in the test designer: an enum of patterns, their names and descriptions, the options record, and a factory that writes a complete `SuiteTest` (inputs, formula, limits). The test is not added to any suite.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TestPattern` (enum) | - | - | PercentErrorVsTarget, CoefficientOfVariation, DeviationVsTarget, WithinPercentOfTarget, Linearity, InterpolatedHalfValue, Checklist, Informational. |
| `TestPatternInfo.All` | - | `IReadOnlyList<TestPattern>` | The eight patterns in list order. |
| `TestPatternInfo.DisplayName` | `pattern` | string | Title Case name; throws `ArgumentOutOfRangeException` for an unknown value. |
| `TestPatternInfo.Description` | `pattern` | string | One-line description of the formula and limits. |
| `PatternOptions` (record) | - | - | State properties: `Name`, `Id?`, `Section`, `InputId`, `InputLabel?`, `Unit?`, `Nominal?`, `Percent` (5), `Limit?`, `ResultUnit?`, `Decimals` (2), `SecondInputId?`. |
| `TestPatterns.Create` | `pattern`, `options` | `SuiteTest` | Builds the test: percent error (`percenterror(x, x.target)`, limits -p and p), CoV (`x.cov times 100`, max `Limit ?? 2`, "n" readings), deviation (limits plus or minus `Limit ?? 1`), within-percent (limits plus or minus p/100 of the target), linearity (two "n" inputs, max 0.05), interpolated half-value (thickness and reading, placeholder min 0), checklist (three placeholder items), informational (`x.average`, no limits). |
| `TestPatterns.Var` / `Num` (private) | path / value | string | `{path}`; invariant "0.########". |
| `TestPatterns.DeriveId` (private) | `name` | string | lowerCamelCase from the letters and digits of the name; "test" when none; "t" prefix when starting with a digit; cut to 40. |

### UnitAttributeReader.cs

`Models/Testing/Suites/UnitAttributeReader.cs` · 295 lines

Reads the unit attributes a suite may use as `{unit.key}` (make, model, serial, manufacture date as yyyymmdd, every field of the unit's reference model for its modality group, retired keys derived from newer fields, fleet averages and hybrid values), turns them into the snapshot stored in `TestSessions.UnitAttributes`, and reads a snapshot back (including `@components` and `@hybrid`). Also finds which keys a definition reads. Static; uses `ReferenceDataManager`, `FleetAverages`, `ForEachExpander`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `UnitAttributeReader.DateNumber` | `date` | double | yyyymmdd as a number. |
| `UnitAttributeReader.ValuesFor(unit, referenceModel)` | `unit` (Units), `referenceModel` (ReferenceModel?) | dictionary of key to `UnitAttributeValue` | Record keys (make, model, serial, manufactureDate) plus each non-link reference field (numbers invariant, Yes/No boolean, numeric lists, text) and retired keys derived from the model; no model means those values are missing. |
| `UnitAttributeReader.ValuesFor(unit)` | `unit` | dictionary | Loads the linked reference model (DB), adds fleet averages and hybrid values. |
| `UnitAttributeReader.KeysFor` | `modality` | dictionary of key to `UnitAttributeInfo` | The keys, labels and kinds a suite of this modality may read (F215). |
| `UnitAttributeReader.LabelFor` (internal) | `key` | string? | A key's label from any modality group. |
| `UnitAttributeReader.ToSnapshot` | `values`, `usedKeys` | string? | JSON object of only the used keys (sorted; null for a missing value); null when no key is used. |
| `UnitAttributeReader.ToNode` (internal) | `value` | `JsonNode?` | Text, number list, boolean, number or null. |
| `UnitAttributeReader.FromNode` (private) | `element` | `FormulaValue?` | A snapshot value as a formula value. |
| `UnitAttributeReader.ReadForEach` (private) | `property`, `modality`, `values` | void | Reads `@hybrid` into `hybrid.*` keys and `@components` into per-component `make/model/serial/label` and value keys. |
| `UnitAttributeReader.FromSnapshot` | `json`, `modality` | dictionary | Reads a stored snapshot (labels from the modality's keys); empty for null, blank or unreadable JSON. |
| `UnitAttributeReader.UsedKeys(definition)` | `definition` | `IReadOnlyCollection<string>` | The `{unit.*}` keys (including fleet keys) read by formulas, limits, conditions, pages and patches of the definition and its layers. |
| `UnitAttributeReader.UsedKeys(definition, family)` (internal) | `definition`, `family` (VariableKind) | collection | The same for unit, hybrid or component variables. |
| `UnitAttributeReader.Collect` (private overloads) | page / test / patch node / formula | void | Feed every formula string to the collector; for a formula, parse and walk variables of the wanted family. |
| `UnitAttributeReader.CollectPatch` (private) | `node`, `add` | void | Finds formula-like properties (formula, when, applies, min, max, pass) in a merge patch. |
| `UnitAttributeReader.KindOf` (internal) | `kind`, `numericItems` | `UnitAttributeKind` | Number, Boolean, List or Text. |
| `UnitAttributeReader.ValueOf` (internal) | `kind`, `numericItems`, `text` | `FormulaValue?` | Stored field text as a formula value (invariant numbers, yes/no, number list, text). |
| `UnitAttributeReader.TextValue` / `YesNo` | text | `FormulaValue?` | Trimmed text or null; "yes"/"no" to boolean. |

## Models/Testing/Suites/Formulas

| File | Lines |
|---|---|
| [ForEachKinds.cs](#foreachkindscs) | 102 |
| [FormulaAst.cs](#formulaastcs) | 294 |
| [FormulaComparison.cs](#formulacomparisoncs) | 71 |
| [FormulaEditorModel.cs](#formulaeditormodelcs) | 487 |
| [FormulaError.cs](#formulaerrorcs) | 176 |
| [FormulaEvaluator.cs](#formulaevaluatorcs) | 789 |
| [FormulaFunctions.cs](#formulafunctionscs) | 55 |
| [FormulaGuide.cs](#formulaguidecs) | 113 |
| [FormulaGuideSections.cs](#formulaguidesectionscs) | 121 |
| [FormulaLexer.cs](#formulalexercs) | 280 |
| [FormulaMath.cs](#formulamathcs) | 397 |
| [FormulaParser.cs](#formulaparsercs) | 568 |
| [FormulaRuleSet.cs](#formularulesetcs) | 52 |
| [FormulaScope.cs](#formulascopecs) | 184 |
| [FormulaTypesetter.cs](#formulatypesettercs) | 635 |
| [FormulaValidator.cs](#formulavalidatorcs) | 779 |
| [FormulaValidator.References.cs](#formulavalidatorreferencescs) | 92 |
| [FormulaValue.cs](#formulavaluecs) | 52 |
| [FormulaWalker.cs](#formulawalkercs) | 110 |
| [MathLayout.cs](#mathlayoutcs) | 39 |
| [PageContext.cs](#pagecontextcs) | 29 |
| [PageEntries.cs](#pageentriescs) | 13 |
| [PageEvaluator.cs](#pageevaluatorcs) | 86 |
| [PageReadAnalysis.cs](#pagereadanalysiscs) | 63 |
| [PageSlots.cs](#pageslotscs) | 60 |
| [SuiteDependencyGraph.cs](#suitedependencygraphcs) | 292 |
| [SuiteTestEvaluator.cs](#suitetestevaluatorcs) | 367 |

### ForEachKinds.cs

`Models/Testing/Suites/Formulas/ForEachKinds.cs` · 102 lines

Names and helpers for the for-each kinds and the component/hybrid variable keys. Pure, no database.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ForEachKinds` (static class) | - | - | Constants `Detector`, `Transducer`, `Collimator`, `InstanceSeparator` '@', `HybridPrefix` "hybrid". |
| `ForEachKinds.IsKnown` | `kind` (string?) | bool | True for the three kinds. |
| `ForEachKinds.VariablePrefix` | `kind` | string | "probe" for a transducer, else the kind. |
| `ForEachKinds.KindOfPrefix` | `prefix` | string? | probe/detector/collimator to kind, else null. |
| `ForEachKinds.Plural` | `kind` | string | "X-ray detectors", "transducers", "collimators". |
| `ForEachKinds.EachLabel` | `kind` | string | Designer picker label "Each X-ray detector" etc. |
| `ForEachKinds.NoneFittedText` | `kind` | string | "No <plural> fitted". |
| `ForEachKinds.InstanceId` | `testId`, `componentKey` | string | `testId@componentKey`. |
| `ForEachKinds.BaseId` | `testId` | string | The part before '@'. |
| `ForEachKinds.IsInstanceId` | `testId` (string?) | bool | True when '@' occurs after position 0. |
| `ForEachKinds.ComponentValueKey` | `componentKey`, `field` | string | Unit-dictionary key `@componentKey.field`. |
| `ForEachKinds.HybridValueKey` | `field` | string | `hybrid.field`. |
| `ForEachKeys` (class) | - | - | Component fields by kind (`Components`) and hybrid fields (`Hybrid`, null when no hybrid link); `None` empty map. |
| `ForEachKeys.For` | `kind` (string?) | dictionary | Fields of one kind; empty for null or a kind the modality does not offer. |

### FormulaAst.cs

`Models/Testing/Suites/Formulas/FormulaAst.cs` · 294 lines

The syntax tree of a formula, produced by `FormulaParser`, read by the validator, evaluator, typesetter and walker. Every node carries `Start`/`Length` offsets into the formula text. All classes are immutable with get-only properties.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Expr` (abstract class) | `start`, `length` (int) | - | Base node; `Start`, `Length` index the formula text. |
| `NumberExpr` | `value` (double), `start`, `length` | - | Numeric literal (`Value`). |
| `StringExpr` | `value` (string), `start`, `length` | - | `"text"` literal: a cases label or a text comparison operand. |
| `VariableKind` (enum) | - | - | Input, Const, Result, Test, Unknown, Unit, Session, Data, Row, Fleet, Component, Hybrid: what a `{...}` refers to. |
| `VariableExpr` | `kind`, `name`, `property` (string?), `raw` (text between braces), `start`, `length` | - | A `{...}` variable: Name is the input/constant/test id (or key), Property the part after the name (or the prefix for Component, the statistic for Fleet). |
| `UnaryExpr` | `op` ("-", "+", "not"), `operand`, `start`, `length` | - | Unary operator. |
| `MultiplySpelling` (enum) | - | - | Star, Times, Dot, Juxtaposition: how a multiplication was written (typesetter only). |
| `BinaryExpr` | `op`, `left`, `right`, `start`, `length`, `spelling` | - | Binary operator (`+ - * / ^ and or < > <= >= = !=`; word forms normalised, juxtaposition is `*`). |
| `CallExpr` | `name`, `args` (IReadOnlyList<Expr>), `start`, `length` | - | Function call. |
| `BracketKind` (enum) | - | - | Round, Square. |
| `GroupExpr` | `inner`, `bracket`, `start`, `length` | - | Bracketed part; value of `Inner`, bracket kept for typesetting. |
| `BigOperatorKind` (enum) | - | - | Sum, Product. |
| `BigOperatorExpr` | `kind`, `indexName`, `lower`, `upper`, `body`, `start`, `length` | - | `sum_(i=1)^(n) body` or `product_...`. |
| `BoundIndexExpr` | `name`, `start`, `length` | - | Bare index name inside a big operator. |
| `ReadingCountExpr` | `start`, `length` | - | Bare `n` inside a big operator: reading count of the test's first multi-reading input. |
| `CaseBranch` | `value`, `condition` (Expr?) | - | One `cases` branch; `IsOtherwise` when the condition is null. |
| `CasesExpr` | `branches`, `start`, `length` | - | `cases(a "if" c, b "otherwise")`. |
| `SubscriptExpr` | `baseExpr`, `subscript`, `start`, `length` | - | Value with subscript (`linfit(...)_1`, `mu_0`). |
| `SymbolExpr` | `name`, `start`, `length` | - | Greek letter, typesetting only (a value use is error F103). |

### FormulaComparison.cs

`Models/Testing/Suites/Formulas/FormulaComparison.cs` · 71 lines

The six numeric comparisons under each `FormulaRuleSet` (WP-69, A07-05; architecture.md D139). The original rules are kept exactly, because signed test sessions are shown with them. Pure.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FormulaComparison.Relative` / `Absolute` (const) | - | 1e-9 / 1e-12 | The two parts of the revised tolerance. |
| `FormulaComparison.Compare` | `op` (`<`, `<=`, `>`, `>=`, `=`, `!=`), `l`, `r`, `rules` | bool | The comparison under the given rules; another operator throws `ArgumentOutOfRangeException`. |
| `FormulaComparison.Equal` | `a`, `b` | bool | Revised equality: \|a − b\| ≤ 1e-9 × max(\|a\|, \|b\|) + 1e-12. |
| `FormulaComparison.Revised` (private) | `op`, `l`, `r` | bool | Every comparison from the one equality: `<` only when not equal and less, `<=` when equal or less (likewise `>`, `>=`); an operand that is not finite goes to `Exact`. |
| `FormulaComparison.Exact` (private) | `op`, `l`, `r` | bool | IEEE 754 comparison, for an infinity or NaN under the revised rules: ∞ = ∞, NaN equal to nothing (only `!=` holds). |
| `FormulaComparison.Original` / `OriginalEqual` (private) | `op`, `l`, `r` | bool | The rules before WP-69: `=`/`!=` within 1e-9 × max(1, \|a\|, \|b\|), `<`/`>` exact, `<=`/`>=` within an absolute 1e-9. |

### FormulaEditorModel.cs

`Models/Testing/Suites/Formulas/FormulaEditorModel.cs` · 487 lines

UI-free logic of the formula editor control: colour runs, completions, bracket matching and click-to-fix. Offsets are 0-based into the text as typed (the lexer reads `×`, `≤` and curly quotes in place). No method throws for any input. Used by `Controls/FormulaEditor` and `FormulaDialogViewModel`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `HighlightClass` (enum) | - | - | Input, Test, Unit, Const, Function, Symbol, Number, String, Comment, Error, Plain. |
| `HighlightRun` (record) | `Start`, `Length`, `Class`, `Message` (string?) | - | A coloured span; Message set on error runs. |
| `Completion` (record) | `Label`, `Insert`, `Detail` | - | One completion entry; Insert replaces the typed prefix. |
| `FormulaEditorModel` (static class) | - | - | Constants `InputProperties` and private tables for symbols, keywords, Greek, namespaces, built-in constants. |
| `FormulaEditorModel.Highlight` | `source`, `context` (ValidationContext?) | `IReadOnlyList<HighlightRun>` | Runs for the whole text: lexer classes with the validator's errors (or parse errors without a context) laid over them; no gaps or overlaps. |
| `FormulaEditorModel.ErrorsOf` | `source`, `context` | `IReadOnlyList<FormulaError>` | Validator errors (or parse errors); empty for blank text; swallows any exception. |
| `FormulaEditorModel.HighlightWithErrors` | `source`, `errors` | runs | Paints token classes, comment spans, then each error (zero-length errors mark one character; clamped to the text); merges equal neighbours into runs. |
| `FormulaEditorModel.Paint` | `classes` (array), `start`, `length`, `cls` | void | Fills a clamped range. |
| `FormulaEditorModel.ClassOf` | `token` | `HighlightClass` | Variable: test./unit./component or hybrid/const./input; known function word; symbol or Greek word; number; string; else Plain. |
| `FormulaEditorModel.CommentSpans` | `s`, `lexed` | list of (Start, Length) | Finds `//` comments in the gaps between tokens (the lexer drops them), stopping at an unclosed `{` or quote. |
| `FormulaEditorModel.FindComments` | `s`, `from`, `to`, `spans` | void | Adds each `//` to end-of-line span in the range. |
| `FormulaEditorModel.Completions` | `source`, `caret` (int), `context` | `IReadOnlyList<Completion>` | Completions at the caret filtered by the typed prefix: after `{` inputs, result, data/row/test/unit/const/probe/hybrid namespaces; after `{x.` input properties or the page path members (pages, tables, cells, columns, rows, row statistics); after a bare word functions, big operators, cases and Greek names; none inside a string or comment. |
| `FormulaEditorModel.PrefixStart` | `source`, `caret` | int | Start of the identifier before the caret (letters, digits, `_`). |
| `FormulaEditorModel.ReferencePathBefore` | `s`, `dotIndex` | string? | The dotted path between `{` and the dot, or null when the dot is not inside a variable. |
| `FormulaEditorModel.InsideStringOrComment` | `s`, `caret` | bool | True when the caret is inside a string token, an unterminated string or a comment. |
| `FormulaEditorModel.ReadingsDetail` | `rule` | string | "input", "input, readings" or "input, N readings". |
| `FormulaEditorModel.IsComponentOrHybrid` | `text` | bool | Variable text starts with hybrid. or a component prefix. |
| `FormulaEditorModel.NamespaceDetail` | `ns` | string | Description for test./unit./const.. |
| `FormulaEditorModel.MatchingBracket` | `source`, `caret` | (Start, Length)? | The `()`, `[]` or `{}` pair next to the caret (before the caret tried first), from lexer tokens; a mismatch clears the pairing stack. |
| `FormulaEditorModel.FixFor` | `source`, `error` (FormulaError) | string? | Replacement text for the error span for F201 (variable or const), F103 (const hint), F206 (test), F215 (unit), F202 (property); null otherwise or when the span is outside the text. |
| `FormulaEditorModel.ApplyFix` | `source`, `error` | string? | The source with the error span replaced by `FixFor`. |

### FormulaError.cs

`Models/Testing/Suites/Formulas/FormulaError.cs` · 176 lines

The error record of the formula engine (codes F1xx parse, F2xx validate, E3xx evaluate) with factory methods for the coded messages, the "did you mean" suggester and its edit distance.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FormulaError` (record) | `Code`, `Message`, `Start`, `Length`, `Suggestion` | - | One problem; `NotPerformedSource` (init) names the test behind E307/E311. |
| `FormulaError.NotPerformed` | `source` (TestOutcome), `start`, `length` | `FormulaError` | E307 "needs X, which was not performed". |
| `FormulaError.ReadingNumberOutOfRange` | `raw`, `inputId`, `readings`, `start`, `length` | error | F213. |
| `FormulaError.IndexOutsideBigOperator` | `raw`, `start`, `length` | error | F214. |
| `FormulaError.UnknownUnitAttribute` | `key`, `knownKeys`, `start`, `length` | error | F215 with suggestion. |
| `FormulaError.ComponentWithoutForEach` | `raw`, `kind`, `start`, `length` | error | F228. |
| `FormulaError.UnknownComponentKey` | `prefix`, `key`, `knownKeys`, `start`, `length` | error | F229 with suggestion. |
| `FormulaError.NoHybridLink` | `raw`, `start`, `length` | error | F230. |
| `FormulaError.ConditionVariableNotAllowed` | `start`, `length` | error | F216. |
| `FormulaError.LinfitNeedsSubscript` | `start`, `length` | error | F217. |
| `FormulaError.TooFewReadings` | `label`, `readings`, `needed`, `start`, `length` | error | E308. |
| `FormulaError.NoUnitValue` | `label`, `start`, `length` | error | E310. |
| `FormulaError.LeftOut` | `source`, `start`, `length` | error | E311. |
| `FormulaError.ReadingCountsDiffer` | `firstLabel`, `firstCount`, `secondLabel`, `secondCount`, `start`, `length` | error | E312. |
| `FormulaError.NoCaseApplies` | `start`, `length` | error | E313. |
| `FormulaError.UnknownPageItem` | `raw`, `known`, `start`, `length`, `removedBy` | error | F218 with suggestion from any dotted part. |
| `FormulaError.PageIndexOutOfRange` | `raw`, `table`, `rows`, `fixedRows`, `start`, `length` | error | F219. |
| `FormulaError.RowOutsideColumn` | `raw`, `start`, `length` | error | F220. |
| `FormulaError.OwnedPage` | `page`, `owner`, `reader`, `start`, `length` | error | F221. |
| `FormulaError.PageFamilyNotAllowed` | `start`, `length` | error | F222. |
| `FormulaError.PageTextNotAllowed` | `label`, `choice` (bool), `start`, `length` | error | F223 (choice column vs text column wording). |
| `FormulaError.ChoiceItemNotAllowed` | `label`, `item`, `start`, `length`, `compared` | error | F224. |
| `FormulaError.AppliesVariableNotAllowed` | `start`, `length` | error | F225. |
| `FormulaError.PageReadingCountNotAllowed` | `start`, `length` | error | F226. |
| `FormulaError.PageBooleanNotAllowed` | `label`, `start`, `length` | error | F227. |
| `FormulaError.EmptyPageCell` / `EmptyTableCell` / `NoUsedRows` | label/table, column, row, `start`, `length` | error | E314 / E315 / E316. |
| `FormulaError.FailedPageCell` | `label`, `row` (int?), `error`, `start`, `length` | error | E317 wrapping the inner message. |
| `FormulaError.UnusedRow` / `EmptyChoice` / `NotApplicable` | table/label, row/value, `start`, `length` | error | E318 / E319 / E320. |
| `FormulaError.ToString` | - | string | "code message". |
| `FormulaError.IsEvaluation` | - | bool | Code starts with 'E'. |
| `FormulaError.IsNotPerformed` | - | bool | Code is E307 or E311. |
| `FormulaError.Suggest` | `name`, `candidates` | string? | Closest candidate within edit distance 2 (abbreviation such as avg counts as 1); null when none. |
| `FormulaError.IsAbbreviation` | `name`, `candidate` | bool | True when name (3+ letters) is a subsequence of the longer candidate. |
| `FormulaError.Distance` | `a`, `b` | int | Case-insensitive Levenshtein distance. |
| `FormulaError.Number` (int / double overloads) | value | string | Invariant text (G6 for doubles). |
| `FormulaError.Readings` | `count` | string | "1 reading" / "N readings". |

### FormulaEvaluator.cs

`Models/Testing/Suites/Formulas/FormulaEvaluator.cs` · 789 lines

Evaluates a parsed formula against a `FormulaScope`. Intended to be total: failures become `EvalResult.Error` (E3xx), a result is never silently 0, big operators are capped (100,000 terms per evaluation; bounds up to 1e9) and deep input is guarded by `EnsureSufficientExecutionStack`. The nested `Run` class holds the evaluation state (scope, big-operator index bindings, term count, root `worst` winner). Used by `SuiteTestEvaluator`, `PageEvaluator`, the report renderer (block `when`) and designer previews.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `EvalResult` | `value` (FormulaValue?), `error` (FormulaError?), `worstIndex` (int?) | - | Outcome; `Ok`, `Number` (value as a single number or null), `WorstIndex` (argument that won a root `worst(...)`). |
| `FormulaEvaluator.Tolerance` (const) | - | 1e-9 | Comparison tolerance of the original rules (and the whole-number check of a big operator's limits). |
| `FormulaEvaluator.Evaluate(string?, scope)` | `formula`, `scope` | `EvalResult` | Parses (row variables allowed when `scope.Row` is set) and evaluates; the first parse error is returned as the error. |
| `FormulaEvaluator.EvaluateBlockWhen` | `formula`, `scope` | `EvalResult` | Parses with `{session.x}` variables enabled and evaluates a report block's `when`. |
| `FormulaEvaluator.Evaluate(Expr, scope)` | `root`, `scope` | `EvalResult` | Runs `Run.Eval`; catches `EvalAbort` and `InsufficientExecutionStackException` (E300 "too complex"). |
| `EvalAbort` (private exception) | `error` | - | Carries the `FormulaError` out of the recursive evaluator. |
| `Binding` (private record) | `Name`, `Value`, `Outer` | - | Linked list of active big-operator index values. |
| `Run` (private class) | `scope`, `root` | - | One evaluation; remembers the root call for `worst` detail. |
| `Run.Fail` | `code`, `message`, `at`, `suggestion` | `EvalAbort` | Builds an abort at the node's span. |
| `Run.Unwrapped` | `e` | `Expr` | Strips groups. |
| `Run.Eval` | `e` (Expr) | `FormulaValue` | Dispatches by node type; a `SymbolExpr` has no value (E300 with a const hint for pi/e). |
| `Run.SymbolHasNoValue` | `symbol` | `EvalAbort` | E300 "has no value here". |
| `Run.Variable` | `v` | `FormulaValue` | By kind: input (or page column in a row scope), data, row, const, result (limits only), test result, unit attribute, component/hybrid field (an input with the prefix name wins), fleet value (E306 when missing), session value. |
| `Run.Input` | `v` | `FormulaValue` | Reads an input: bare (list for multi-reading, else reading, E301 when empty), bound index or reading number (E308 out of range), or a property: average/mean, target (E303), count, sd, cov, min, max, range, sum, median, worst, first, last; `i` outside a big operator and unknown properties are E300. |
| `Run.PageVariable` | `v`, `rowOnly` (bool) | `FormulaValue` | Resolves `{data.page.table.column...}`: cell, indexed cell, choice cell, row list, `rows`, `rN` row (list or statistic), or the column list of used rows; E316 when the table has no used rows, E318 for an unused row; `rowOnly` returns placeholders without reading values (for `count`). |
| `Run.RowVariable` | `v` | `FormulaValue` | `{row.n}`, `{row.count}` or a statistic over the table's stat columns of the current row. |
| `Run.PageCellValue` | `cell`, `table`, `row`, `v` | `FormulaValue` | A page cell's value: E300 for a text column, the cell's stored error (wrapped as E317 for calculated cells), a finite number or choice text; E314/E315/E319 for empty cells. |
| `Run.PageStatistic` | `statistic`, `values`, `at` | `FormulaValue` | mean/average, sd, cov, min, max, count, sum, median, range of a row; unknown name is E300. |
| `Run.AllReadings` | `slot`, `at` | double[] | All readings as finite numbers; E301 at the first empty one. |
| `Run.ReadingAt` | `slot`, `number` (from 1), `at` | double | Reading N; E308 outside the readings, E301 when empty. |
| `Run.EmptyReading` | `slot`, `number`, `at` | `EvalAbort` | E301 message. |
| `Run.Constant` | `v` | double | pi, e or a suite constant; unknown is E300. |
| `Run.TestResult` | `v` | double | `{test.id.result}`: the stored value, E307/E311 propagate Not performed/left out, otherwise E306; only `.result` supported. |
| `Run.UnitAttribute` | `v` | `FormulaValue` | Unit attribute value; E310 when missing or null. |
| `Run.Attribute` | `values`, `v`, `owner` | `FormulaValue` | Component or hybrid field; E310 when absent or null. |
| `Run.BoundIndex` | `name` | int? | Looks up the innermost binding. |
| `Run.BoundIndexValue` | `index` | `FormulaValue` | Value of a bare index name (E300 outside its operator). |
| `Run.ReadingCount` | `at` | `FormulaValue` | Bare `n`: count of the first multi-reading input (E308 when none). |
| `Run.Number` / `AsNumber` | `e` or `value`, `at` | double | Evaluates and requires a single number (E300 for boolean, list or text). |
| `Run.Boolean` / `AsBoolean` | `e` or `value`, `at` | bool | Requires a true/false value (E300 otherwise). |
| `Run.ListArgument` | `e` | `IReadOnlyList<double>` | A list value, or a single number as a list of one. |
| `Run.Finite` | `value`, `at` | double | E305 when NaN or infinite. |
| `Run.Result<T>` | `result` (MathResult<T>), `at`, `divides`, `firstList`, `secondList` | T | Value of a `FormulaMath` helper or its problem as E304/E309/E312 (names both inputs)/E302 (zero divisor when `divides`)/E305. |
| `Run.InputLabel` | `e` | string? | Label of an input variable expression, for E312. |
| `Run.Unary` | `u` | `FormulaValue` | Negation, plus, not. |
| `Run.Binary` | `top` | `FormulaValue` | Walks a left-leaning chain of binary nodes in a loop (no stack growth) and applies each operator. |
| `Run.Apply` | `b` (BinaryExpr), `leftValue` | `FormulaValue` | and/or (the original rules evaluate both sides; the revised stop when the left side decides, A07-06), text `=`/`!=`, arithmetic (E305 non-finite, E302 division by zero), `^`, numeric comparisons through `FormulaComparison.Compare` with the scope's rules. |
| `Run.CompareText` | `b`, `left`, `right` | `FormulaValue` | `=`/`!=` of a text attribute and a literal; case-insensitive, or page-clipboard-normalised for page choices; other text comparisons are E300. |
| `Run.IsComparableText` | `e` | bool | Unit, session, data, component, hybrid variable or a choice column input. |
| `Run.Divide` / `Power` | `a`, `b`, `at` | double | E302 for zero divisor or 0 to a negative power; E305 non-finite. |
| `Run.BigOperator` | `big` | `FormulaValue` | Evaluates sum or product over an integer range (limits must be whole and within 1e9, total terms capped), binding the index; empty range gives 0 or 1. |
| `Run.CheckReadingCountsAgree` | `big` | void | For a sum/product up to bare `n`, throws E312 when a body input read as `{x.i}` has a different reading count than the first multi-reading input. |
| `Run.FirstMultiReadingInput` | - | `InputSlot?` | First input whose rule allows several readings. |
| `Run.BigOperatorLimit` | `limit`, `which`, `name` | int | Whole-number limit within bounds (E305 otherwise). |
| `Run.Cases` | `cases` | `FormulaValue` | First branch whose condition is true (lazily); E313 when none applies. |
| `Run.Subscript` | `s` | `FormulaValue` | Item of a list value (linfit result or list); E300 otherwise. |
| `Run.Call` | `c` | `FormulaValue` | Checks arity, handles `count` shortcuts for page variables, then dispatches frac, sqrt, root, abs, exp, ln, log, floor, ceil, round, cov, percenterror, deviation, linearity, interpolate, halfvalue, linfit, polyval, polyrsq, polycoef, and the list functions min, max, mean/avg, median, count, sd and worst (records the winning argument for a root call). |
| `Run.PolyFit` | `c` | `PolyFitValues` | Fit for polyval/polyrsq/polycoef from x list, y list, degree. |
| `Run.AgainstTarget` | `c`, `withNumber`, `withList`, `divides` | `FormulaValue` | Helper for percenterror/deviation/linearity with a number or list target. |
| `Run.Min` / `Max` | `values` | double | Smallest / largest (no empty guard). |
| `Run.Root` | `n`, `a`, `at` | double | n-th root; negative radicand only for odd whole n; E302 for n = 0. |

### FormulaFunctions.cs

`Models/Testing/Suites/Formulas/FormulaFunctions.cs` · 55 lines

Table of formula functions and their allowed argument counts (spec 4.2).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FormulaFunctions` (static class) | - | - | Holds the name to (min, max) argument table (28 functions; max `int.MaxValue` means any number). |
| `FormulaFunctions.Names` | - | `IEnumerable<string>` | All function names. |
| `FormulaFunctions.IsKnown` | `name` | bool | True when the name is in the table. |
| `FormulaFunctions.ArityProblem` | `name`, `count` (int) | string? | Null for unknown names or a valid count; otherwise "name needs N argument(s)" or "at least N". |

### FormulaGuide.cs

`Models/Testing/Suites/Formulas/FormulaGuide.cs` · 113 lines

The formula-language guide (`docs/formula-language.md`) embedded in the assembly as resource `Docs.formula-language.md`; exposes its text for the reference panel, its code-block examples and the descriptions of its function tables (sections 3 and 3.1). Parsed lazily once.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FormulaGuide` (static class) | - | - | Lazy guide text, examples and function rows. |
| `FormulaGuide.Markdown` | - | string | The embedded guide (empty if the resource is missing). |
| `FormulaGuide.Examples` | - | `IReadOnlyList<string>` | Fenced-code lines that contain `{` or a call, split at `formula:`, `min:`, `max:` labels. |
| `FormulaGuide.DescriptionFor` | `functionName` | string? | Description (second table column) of a function from the guide, or null. |
| `FormulaGuide.FunctionNames` | - | `IReadOnlyList<string>` | Names of the functions the tables describe (internal). |
| `FormulaGuide.LoadMarkdown` | - | string | Reads the manifest resource as UTF-8. |
| `FormulaGuide.Lines` | `markdown` | `IEnumerable<string>` | Splits on any newline style. |
| `FormulaGuide.FindExamples` | `markdown` | list | Walks fenced blocks collecting example lines. |
| `FormulaGuide.FindFunctionRows` | `markdown` | dictionary | In sections "3. " and "3.1 " reads table rows: backticked `name(` spans in column one (excluding sum/product/cases) map to the column-two text. |

### FormulaGuideSections.cs

`Models/Testing/Suites/Formulas/FormulaGuideSections.cs` · 121 lines

Splits the guide's Markdown into sections for the Edit Formula reference panel. Pure; no line makes `Parse` throw.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `GuideSection` (record) | `Title`, `Lines` | - | A heading with the lines under it, without list/table markers. |
| `FormulaGuideSections.Parse` | `markdown` (string?) | `IReadOnlyList<GuideSection>` | `#`/`##` headings start sections; list items and table rows lose markers (cells joined with " — "); fenced code lines are kept; blank, table rules and horizontal rules dropped. Null or blank input gives none. |
| `FormulaGuideSections.SplitLines` | `markdown` | `IEnumerable<string>` | Splits on any newline style. |
| `FormulaGuideSections.Add` | `sections`, `title`, `lines` | void | Appends a section when it has a title or lines. |
| `FormulaGuideSections.IsHeading` | `line`, `text` (out) | bool | True for `# ` or `## ` lines. |
| `FormulaGuideSections.LineText` | `trimmed` | string? | Text of one body line without its list or table markers, or null. |
| `FormulaGuideSections.NonEmpty` / `Plain` | `text` | string? / string | Null for empty; `Plain` removes backticks and escaped pipes and trims. |

### FormulaLexer.cs

`Models/Testing/Suites/Formulas/FormulaLexer.cs` · 280 lines

Splits formula text into tokens. Positions index the text as given (so pasted `×`, `≤` keep their place). Total: never throws, never loops. Maximum length 2000 characters (F101 when longer).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TokenKind` (enum) | - | - | Number, Variable, Word, Plus, Minus, Star, Slash, Caret, LParen, RParen, Comma, Less, Greater, LessEq, GreaterEq, Equal, NotEqual, LBracket, RBracket, Underscore, String, End. |
| `Token` | `kind`, `text`, `start`, `length`, `number` | - | Lexical token; for a variable `Text` is the inside of the braces, for a string the text between quotes. |
| `LexResult` | `tokens`, `errors` | - | Tokens (always ending with End) and problems. |
| `FormulaLexer.Tokenize` | `text` (string?) | `LexResult` | Skips whitespace and `//` comments; reads numbers, words, `{variables}` (F102 when unclosed or nested), quoted strings (straight or curly, F101 without a closing quote on the line), one-character operators from the `SingleCharacter` table (`+ - − – * / ^ ( ) [ ] _ , = ≤ ≥ ≠`; the three minus signs are one kind), `×` (word times), `·` (dot), `<`, `>` and `!=` (they look one character ahead); unexpected characters are F101 and skipped. Local functions `Add` and `AddWord` append a token and advance. |
| `FormulaLexer.IsLetter` / `IsDigit` | `c` | bool | ASCII letter / digit tests. |
| `FormulaLexer.NormalizeText` | `s` | string | Space-like characters to plain spaces, curly single quotes to apostrophe. |
| `FormulaLexer.IsQuote` | `c` | bool | `"` or a curly double quote. |
| `FormulaLexer.EndOfLine` | `text`, `from` | int | Index of the next newline or the end. |
| `FormulaLexer.ClosingQuote` | `text`, `from` | int | Next quote on the same line, or -1. |
| `FormulaLexer.ReadNumber` | `text`, `start`, `tokens`, `errors` | int new position | Reads digits, an optional fraction and an optional exponent (only when digits follow `e`); invariant parse; non-finite is F101 "too large". |
| `FormulaLexer.Shorten` | `literal` | string | First 12 characters plus an ellipsis. |
| `FormulaLexer.ReadWord` | `text`, `start`, `tokens` | int | Reads letters/digits; joins `lt.eq`, `gt.eq`, `eq.not` into one word. |

### FormulaMath.cs

`Models/Testing/Suites/Formulas/FormulaMath.cs` · 397 lines

Pure numeric helpers behind the formula functions. Nothing throws: problems come back as `MathResult<T>` with a `MathProblem`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `MathProblem` (enum) | - | - | None, TooFewValues (E304), OutOfRange (E309), LengthMismatch (E312), NotANumber, BadArgument. |
| `MathResult<T>` (struct) | `Value`, `Problem`, `Message`, `CountA`, `CountB` | - | Result; `Ok`, `Success`, `Fail`. |
| `LinFitValues` (struct) | `Slope`, `Intercept`, `RSquared` | - | Least-squares line. |
| `PolyFitValues` (record) | `Coefficients` (x^0 up), `RSquared` | - | Polynomial fit; `At(x)` evaluates by Horner. |
| `FormulaMath.Fmt` / `Ok` / `TooFew` | value or name | string / `MathResult<double>` | Private: G15 text; success only when finite (else NotANumber); too-few-values failure. |
| `FormulaMath.Floor` / `Ceil` | `a` | `MathResult<double>` | Whole number below / above. |
| `FormulaMath.Round` | `a`, `decimals` | result | Half-to-even rounding to 0 to 15 whole decimals, else BadArgument. |
| `FormulaMath.Mean` | `x` | result | Arithmetic mean, at least 1 value. |
| `FormulaMath.Min` / `Max` | `x` | result | Smallest / largest, at least 1 value. |
| `FormulaMath.Count` | `x` | double | Number of values. |
| `FormulaMath.Median` | `x` | result | Median (mean of middle two for even count). |
| `FormulaMath.Sd` | `x` | result | Sample standard deviation (n-1), at least 2 values. |
| `FormulaMath.Cov` | `x` | result | sd / mean; NotANumber for a zero mean. |
| `FormulaMath.Worst` | `x` | result | Value of largest magnitude, sign kept, first on a tie. |
| `FormulaMath.PercentError` (number / list target) | `x`, `target(s)` | result | Worst of (x-t)/t*100; zero target is NotANumber; length mismatch is LengthMismatch. |
| `FormulaMath.Deviation` (number / list target) | `x`, `target(s)` | result | Worst of x-t. |
| `FormulaMath.Linearity` (number / list target) | `x`, `target(s)` | result | (max-min)/(max+min) of x/t; at least 2 values; target must be above zero. |
| `FormulaMath.Mismatch` | `a`, `b` | result | LengthMismatch with counts. |
| `FormulaMath.Interpolate` | `xs`, `ys`, `at` | result | Linear interpolation; exact x match returns y; outside the range is OutOfRange. |
| `FormulaMath.HalfValue` | `thickness`, `reading` | result | Thickness at which the reading falls to half of the first, log-linear between bracketing readings; first reading must be positive; never reaching half is OutOfRange. |
| `FormulaMath.OutOfRange` | `value`, `low`, `high` | result | E309 message. |
| `FormulaMath.LinFit` | `xs`, `ys` | `MathResult<LinFitValues>` | Least-squares line; needs equal lengths, at least 2 points, x not all equal; r2 is 1 when y is constant. |
| `FormulaMath.PolyFit` | `xs`, `ys`, `degree` (double) | `MathResult<PolyFitValues>` | Degree 1 to 4 (`MaxPolyDegree`); needs degree+1 distinct x; solves normal equations on centred and scaled x with partial-pivot elimination, expands back to x coefficients, computes r2. |
| `FormulaMath.Horner` | `coefficients`, `x` | double | Polynomial value. |
| `FormulaMath.Binomial` | `n`, `k` | double | Binomial coefficient. |

### FormulaParser.cs

`Models/Testing/Suites/Formulas/FormulaParser.cs` · 568 lines

Recursive-descent parser for the formula language. Total: never throws to the caller, stops at the first problem (lexer problems are all reported), and every recursion counts against `MaxDepth` 100 (F101 "nested too deeply"). Precedence lowest first: or, and, not, comparison (not chainable), + -, * / times dot and juxtaposition, unary - +, ^ (right-associative), postfix `_`, primary. A Greek letter parses to a `SymbolExpr`; `{session.x}` and `{row.x}` become session/row variables only when the corresponding flag is set. Used everywhere a formula is read.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ParseResult` | `root` (Expr?), `errors` | - | Tree or the problems; `Ok` when no errors and a root. |
| `FormulaParser.Parse(string?, bool, bool)` | `text`, `sessionVariables` (default false), `rowVariables` (default false) | `ParseResult` | Tokenizes (returns lexer errors if any), parses, expects the end; a `ParseAbort` becomes a single error. |
| `ParseAbort` (private exception) | `error` | - | Carries the first parse error. |
| `Parser` (private class) | `tokens`, `sessionVariables`, `rowVariables` | - | Holds position, depth, bound big-operator indexes and the big-operator nesting count. |
| `Parser.Current` / `Peek` / `Advance` | offset | `Token` / void | Token access that stays on the End token. |
| `Parser.Fail` / `Unexpected` / `Unclosed` | token or code, text | `ParseAbort` | Builds F101 style errors ("Unexpected end", "Unexpected X at N", "Unclosed ("). |
| `Parser.Display` | `token` | string | Variable tokens shown with braces. |
| `Parser.ExpectEnd` | - | void | Throws if anything follows the formula. |
| `Parser.Enter` | - | void | Increments depth; throws when over 100. |
| `Parser.ExpectClose` | `open`, `closer` | `Token` | Consumes the closing bracket or throws unclosed/unexpected. |
| `Parser.IsWord` | `t`, `word` | bool | Word token with that text. |
| `Parser.ParseFormula` / `ParseOr` / `ParseAnd` / `ParseNot` / `ParseCompare` / `ParseAdd` / `ParseMul` / `ParseUnary` / `ParsePow` / `ParsePostfix` / `ParsePrimary` | - | `Expr` | One precedence level each; comparison rejects chaining ("join two comparisons with and"); multiplication accepts `*`, `times`, `dot`, `/` and juxtaposition (not after a string; "2 3" is rejected). |
| `Parser.CompareOperator` | `t` | string? | Maps comparison tokens and words (lt, gt, lt.eq, gt.eq, eq, eq.not) to operators. |
| `Parser.StartsOperand` / `IsKeyword` | token / word | bool | Whether juxtaposition may continue; operator words. |
| `Parser.ParseGroup` | `open`, `closer`, `bracket` | `Expr` | Round or square bracket group. |
| `Parser.ParseWord` | `t` | `Expr` | Bound index, bare `n` inside a big operator, sum/product, Greek symbol (F103 if called like a function), known function call, `cases`; unknown calls F103, bare unknown words F101 with a "variables need braces" hint, a function name without parentheses F104. |
| `Parser.ParseCall` | `name` | `Expr` | Parses comma-separated arguments. |
| `Parser.ParseCases` | `name` | `Expr` | Parses `value "if" condition` / `value "otherwise"` branches; wrong shape is F103. |
| `Parser.ParseBigOperator` | `name` | `Expr` | Parses `sum_(i=1)^(n) body`; body is one multiplicative term; index bound in the body only; validates the limit syntax. |
| `Parser.CanNameIndex` | `word` | bool | Not a keyword, function or big-operator word. |
| `Parser.ParseVariable` | `t` | `Expr` | Classifies `{...}`: `data.*` page variables (3 to 6 parts), `row.*` (when enabled), input/result, const/test/unit/session, component and hybrid, `test.id.result`, `fleet.id.stat`, reading numbers (`{x.3}`); anything else Unknown; invalid segments are F101. Local helpers `PageVariable` and `Make` build `VariableExpr`. |
| `Parser.End` | `e` | int | End offset of a node. |

### FormulaRuleSet.cs

`Models/Testing/Suites/Formulas/FormulaRuleSet.cs` · 52 lines

The formula rules a test session is evaluated with, stored as `TestSessions.FormulaRules` (WP-69; architecture.md D139).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FormulaRuleSet` (enum) | - | - | `Original` (1; stored as NULL): the engine as it was before WP-69. `Revised` (2): one comparison tolerance (A07-05), short-circuit `and`/`or` (A07-06), the first of a repeated constant id everywhere (A07-09). |
| `FormulaRuleSets.Newest` / `NewestStored` (const) | - | `Revised` / 2 | The rules of every new evaluation and the value every save writes. |
| `FormulaRuleSets.Of` | `stored` (int?) | `FormulaRuleSet` | NULL or below 2 is Original, 2 or more Revised. |
| `FormulaRuleSets.IsNewer` | `stored` (int?) | bool | True above `NewestStored` (a newer Olympus saved it): read as Revised, but read-only here. |
| `FormulaRuleSets.NewerRulesText` / `NewerReportText` (const) | - | string | The dialog notice and `SaveSession` refusal, and the report note, for such a session. |
| `FormulaRuleSets.Stored` | `rules` | int? | NULL for Original, else the number. |

### FormulaScope.cs

`Models/Testing/Suites/Formulas/FormulaScope.cs` · 184 lines

Everything a formula can read while it is evaluated: inputs, constants, other tests' outcomes, unit attributes, component and hybrid fields, pages and the current row, session values, and `{result}`. Names are case-sensitive. Plain mutable data holders, built per evaluation.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `InputSlot` (single reading) | `id`, `label`, `reading` (double?), `target` (double?) | - | One-reading input; rule "1". |
| `InputSlot` (several readings) | `id`, `label`, `readings` (list of double?), `target`, `readingsRule` | - | Multi-reading input; `Reading` is the mean or null when any reading is empty; `IsMultiReading` is true when the rule is not "1". |
| `InputSlot.MeanOrNull` | `readings` | double? | Mean or null when empty or any missing. |
| `OutcomeState` (enum) | - | - | Value, Incomplete, NotPerformed, LeftOut. |
| `TestOutcome` | `name`, `state`, `stored` (double?) | - | What a formula sees of another test: display name, state and stored value. |
| `UnitAttributeValue` | `label`, `value` (FormulaValue?) | - | One unit/component/hybrid/fleet value; null value means "no value" (E310). |
| `FormulaScope` | - | - | Dictionaries `Inputs`, `Constants`, `Tests`, `Unit`, `Component`, `Hybrid`, `Pages`, `Session`; `Row` (current table row), `Result` (compared result for limits), `HasComponent`, `Rules` (the `FormulaRuleSet` of the evaluation, newest by default; WP-69). |
| `FormulaScope.AddConstants` | `constants`, `lastWins` (bool) | void | Adds suite constants: the first of a repeated id wins, or the last with `lastWins` (the original rule of page cells and `applies`). |
| `FormulaScope.AddUnitValues` | `values`, `componentKey` (string?) | void | Splits one unit dictionary: keys starting with '@' go to `Component` (only the given component's, prefix removed), `hybrid.` keys to `Hybrid`, the rest to `Unit`; a non-empty `componentKey` sets `HasComponent`. |

### FormulaTypesetter.cs

`Models/Testing/Suites/Formulas/FormulaTypesetter.cs` · 635 lines

Turns a parsed formula into a `MathNode` layout tree for the math renderer and PDF reports. Brackets are added by precedence; fractions and exponents are laid out as such; variables show their Symbol field (Typst-like text read by the private `SymbolReader`), their value (when substituting), or a fallback name.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReferencePath` (record) | `Kind`, `Id`, `Property` | - | A variable as handed to `IFormulaSymbols`. |
| `IFormulaSymbols` (interface) | - | - | `SymbolFor(path)` returns the Symbol field text; `ValueTextFor(path)` the text of the value for shown work. |
| `FormulaTypesetter.Typeset` | `root` (Expr), `symbols`, `substituteValues` | `MathNode` | Typesets a tree; numbers formatted "R" invariant. |
| `FormulaTypesetter.TypesetOrRaw` | `source`, `symbols`, `substituteValues` | `MathNode` | Parses and typesets keeping numbers as written; on parse failure or any exception returns the raw text in the error hue. |
| `FormulaTypesetter.Raw` / `HueOf` / `Row` / `Join` / `UnwrapRound` | various | `MathNode` etc. | Error text node; hue by variable kind; row builder; comma-joined arguments; strips one round group. |
| `FormulaTypesetter.WithHue` | `node`, `hue` | `MathNode` | Recolours a node tree recursively. |
| `FormulaTypesetter.GreekOrName` | `name` | `MathNode` | Greek letter in italic, or a name (italic if one letter, else upright). |
| `Builder` (private class) | `source`, `symbols`, `substitute` | - | One typesetting run. |
| `Builder.Build` | `node` | `MathNode` | Dispatch by node type (numbers, strings, symbols, variables, groups, unary, binary, calls, subscripts, big operators, cases). |
| `Builder.NumberText` | `n` | string | Source text of a number when available, else "R" invariant. |
| `Builder.Prec` / `Child` / `IsNegation` | node, minimum precedence | int / `MathNode` / bool | Precedence of a node; builds a child and brackets it when it binds weaker. |
| `Builder.Unary` | `u` | `MathNode` | Minus/plus/not (¬) rows. |
| `Builder.Binary` | `b` | `MathNode` | Fractions for `/`, scripts for `^` (merging a subscripted base), flat rows otherwise. |
| `Builder.Chain` | `top` | `MathNode` | Flattens a left-leaning chain of one precedence into one row, iteratively. |
| `Builder.OperatorText` | `b` | `MathNode` | Operator glyphs (−, ×, ·, ≤, ≥, ≠, ∧, ∨, thin space for plain/juxtaposed products). |
| `Builder.Call` | `c` | `MathNode` | sqrt, root, frac, abs, floor and ceil as radicals/fractions/brackets; other functions as `name(args)`. |
| `Builder.BigOperator` | `big` | `MathNode` | ∑ / ∏ with `i=lower` below, upper above and the body. |
| `Builder.Cases` | `cases` | `MathNode` | Brace with one row per branch ("if cond" or "otherwise"). |
| `Builder.Variable` | `v` | `MathNode` | Unknown in error hue; substituted value; fleet and component/hybrid/unit labels; input properties as overline (mean), σ, CV, n, "set", function-style (max, min, sum, ...) or subscripts. |
| `Builder.SafeSymbol` / `SafeValueText` | `path` | string? | Call the symbol provider, swallowing exceptions. |
| `Builder.BaseSymbol` | `path`, `hue` | `MathNode` | The Symbol field read by `SymbolReader`, or the id as a fallback. |
| `SymbolReader.Read` | `text` | `MathNode?` | Reads a Symbol field (words, quoted text, numbers, `_`/`^` scripts, `/` fractions, brackets, operator signs); null when it does not read or on any exception. |
| `SymbolReader.SkipSpace` / `Peek` | - | void / char | Whitespace skipping and lookahead. |
| `SymbolReader.Sequence` / `Term` / `Scripted` / `ScriptAtom` / `Atom` | closer | `MathNode?` | The symbol grammar (depth limit 40). |
| `SymbolReader.UnwrapRound` | `node` | `MathNode` | Strips a round bracket node. |

### FormulaValidator.cs

`Models/Testing/Suites/Formulas/FormulaValidator.cs` · 779 lines

Static checks of formulas (F2xx): names, properties, types, argument counts, cross-test references, input pages, and circular references. Pure and total. Defines the validation context, check result, problem records and the formula part enum.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FormulaPart` (enum) | - | - | Formula, Min, Max, Pass, When, BlockWhen, Applies, PageColumn, PageCell. |
| `UnitAttributeKind` (enum) | - | - | Number, Boolean, Text, List. |
| `UnitAttributeInfo` | `label`, `kind` | - | A unit attribute a formula may read. |
| `ValidationContext` | `part`, `testId`, `inputIds`, `constantIds`, `tests` (id to is-checklist) | - | What a formula is checked against; init properties `InputReadings`, `UnitAttributes`, `Pages`, `Table`, `ForEach`, `ComponentAttributes`, `HybridAttributes`; `IsLimit`; `ReadingsRule(inputId)` returns the rule or "1". |
| `FormulaCheck` | `errors`, `usedInputs`, `testReferences` | - | Result of checking one formula; `Ok` when no errors. |
| `FormulaProblem` | `testId`, `part` (string?), `error` | - | A problem in one formula of one test (part null = about the test). |
| `FormulaValidator.Validate(string?, ctx)` | `text`, `context` | `FormulaCheck` | Parses (row variables for page columns) and validates; for a page formula using bare `n` reports F226. |
| `FormulaValidator.ValidateBlockWhen` | `text` | `FormulaCheck` | Parses with session variables and validates a report block `when` (variables `overall`, `testType`, `status`, `failCount`, `passCount`, `recordedCount`, `imageCount`, `instrumentCount`, `isRetest`, `isSigned`, `hasNotes`). |
| `FormulaValidator.Validate(Expr, ctx)` | `root`, `context` | `FormulaCheck` | Runs page-use checks then the type check; then requires a boolean for pass/when/applies (F212), a number for formula and limits (F205/F212). |
| `FormulaValidator.Unwrap` | `e` | `Expr` | Strips groups. |
| `FormulaValidator.CheckBinaryChain` | `chain`, `s` | `Kind` | Walks a left-leaning chain iteratively. |
| `FormulaValidator.CheckBinary` | `b`, `left`, `right`, `errors` | `Kind` | and/or need booleans; text `=`/`!=` needs a text attribute and a literal; arithmetic and comparison need numbers (F212). |
| `FormulaValidator.Check` | `e`, `s` | `Kind` | Kind inference for every node; symbols F103, unary, calls, big operators, cases, subscripts (only on linfit, index 1 to 3). |
| `FormulaValidator.CheckReadingCount` | `n`, `s` | `Kind` | Bare `n`: F226/F225/F216 per part, F213 when the test has no multi-reading input. |
| `FormulaValidator.BigName` | `op` | string | "sum" or "product". |
| `FormulaValidator.CheckCall` | `c`, `s`, `subscripted` | `Kind` | Arity (F204), sd needing a list, linfit needing a subscript (F217), argument kinds (list functions accept lists; interpolate's third and the polynomial functions' later arguments are numbers). |
| `FormulaValidator.Expect` | `actual`, `wanted`, `at`, `message`, `errors` | void | F212 when kinds differ and the actual kind is known. |
| `FormulaValidator.CheckVariable` | `v`, `s` | `Kind` | Applies the per-part rules in order (row variables, page-formula families, applies, data, block-when, session, condition limits) then dispatches input, const, result, test, fleet, unit, component/hybrid. |
| `FormulaValidator.CheckInput` | `v`, `s` | `Kind` | F201 unknown input with suggestion; records used input; validates property (known property, reading number within the readings rule F213, bound index F214, unknown property F202). |
| `FormulaValidator.ContextFor` | `part`, `owner`, `inputIds`, `constantIds`, `byId`, `attributes`, `pages`, `forEach` | `ValidationContext` | Builds the context for one formula of a test (readings rules per input, for-each keys). |
| `FormulaValidator.ValidateTests` | `tests`, `constants`, `unitAttributes`, `pages`, `forEach` | `IReadOnlyList<FormulaProblem>` | Checks every test's condition and applies, decimals (F211), formula (F101 if missing), min, max, pass and pass+limits conflict (F212), built-in constant ids, and circular test references (F209). Local `Add` validates one text. |
| `FormulaValidator.PageItemKind` / `PageItem` | item/variable | `Kind` / `PageItemContext?` | Kind of a page item; resolves a variable to its page item. |
| `FormulaValidator.CheckPageUses` | `root`, `state` | void | Marks invalid page uses (yes/no F227, text F223, choice items outside a comparison with a literal in the list F223/F224). Local `Visit` walks the tree. |
| `FormulaValidator.CheckPageVariable` | `v`, `state` | `Kind` | Validates `{data...}`: unknown page/table/column/cell (F218), owned page (F221), row and index range (F219), row statistics, applies restrictions (F225). |
| `FormulaValidator.ValidatePages` | `pages`, `constants`, `unitAttributes`, `tests` | `IReadOnlyList<FormulaProblem>` | Validates every calculated column and cell formula and reports page-level circular references (F209). |

### FormulaValidator.References.cs

`Models/Testing/Suites/Formulas/FormulaValidator.References.cs` · 92 lines

Partial of `FormulaValidator`: checks references to other tests, fleet statistics, and component/hybrid fields.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FormulaValidator.CheckTestReference` | `v`, `ctx`, `errors`, `tests` (list) | void | `{test.id.result}`: F210 for a property other than result, F208 own result, F206 unknown test (with suggestion), F207 checklist; records the read test id. |
| `FormulaValidator.CheckFleetReference` | `v`, `ctx`, `errors` | void | `{fleet.id.stat}`: F210 for a statistic other than mean/min/max/count, F206 unknown test, F207 checklist; a test may read its own fleet value. |
| `FormulaValidator.CheckComponentOrHybrid` | `v`, `ctx`, `errors` | `Kind` | F228 when the prefix is not the owning test's for-each kind, F229 unknown key, F230 no hybrid link; returns the field's kind. |
| `FormulaValidator.KindOf` | `attribute` | `Kind` | Unit attribute kind to validator kind. |

### FormulaValue.cs

`Models/Testing/Suites/Formulas/FormulaValue.cs` · 52 lines

The value type of the evaluator.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FormulaValue` (readonly struct) | - | - | Number, boolean, list of numbers or text; properties `Number`, `Boolean`, `IsBoolean`, `List`, `Text`, `IsNumber`, `IsList`, `IsText` (others hold empty defaults). |
| `FormulaValue.Of(double)` / `Of(bool)` / `Of(IReadOnlyList<double>)` / `Of(string)` | value | `FormulaValue` | Factory per kind. |

### FormulaWalker.cs

`Models/Testing/Suites/Formulas/FormulaWalker.cs` · 110 lines

Helpers to look through a syntax tree, and the parsed form of a page variable.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FormulaWalker.Walk` | `root`, `visit` | void | Calls `visit` for the node and every descendant, parents first. |
| `FormulaWalker.InputIds` | `root` | `IReadOnlyList<string>` | Input ids read, first-use order. |
| `FormulaWalker.TestIds` | `root` | `IReadOnlyList<string>` | Test ids read through `{test.id.result}`. |
| `FormulaWalker.DataReferences` | `root` | `IReadOnlyList<DataReference>` | Every `{data...}` variable; arguments of `count(...)` are marked row-only. |
| `FormulaWalker.RowReferences` | `root` | `IReadOnlyList<VariableExpr>` | Every `{row...}` variable. |
| `DataReference` (record) | `Page`, `Table`, `Item`, `Property`, `RowReference`, `Raw` | - | Parsed page variable; `IsRows`, `IsRow`, `NodeId` (page.table.item). |
| `DataReference.From` | `v`, `rowOnly` | `DataReference` | Splits the raw variable text into page, table, item, property. |

### MathLayout.cs

`Models/Testing/Suites/Formulas/MathLayout.cs` · 39 lines

Layout tree the typesetter produces and the renderer draws (immutable records).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `MathStyle` / `MathHue` (enums) | - | - | Normal, Italic, Upright, Operator; None, Input, Test, Unit, Const, Error. |
| `MathNode` and subtypes `MathText`, `MathRow`, `MathFraction`, `MathScripts`, `MathRadical`, `MathBracket`, `MathOverline`, `MathBigOperator`, `MathCases` | positional data | - | Text run, row, fraction, base with sub/superscript, radical with optional index, bracket pair, overline, big operator with limits, brace with case rows. |

### PageContext.cs

`Models/Testing/Suites/Formulas/PageContext.cs` · 29 lines

Validator-side descriptions of input pages.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PageItemContext` (record) | `Id`, `Label`, `Kind`, `Items`, `IsYesNo`, `Symbol` | - | A page cell or column. |
| `PageTableContext` (record) | `PageId`, `Id`, `Label`, `RowCount`, `FixedRows`, `Columns`, `StatColumns` | - | A table. |
| `PageContext` (record) | `Id`, `Test`, `Tables`, `Cells` | - | A page. |
| `PageContext.From` | `pages` (IEnumerable<SuitePage>) | dictionary of page id to `PageContext` | Builds contexts, first definition winning on duplicate ids; row count is the label count (fixed) or max rows (default 50); stat columns default to reading columns; yes/no calculated items detected by `PageEvaluator.IsYesNo`. |

### PageEntries.cs

`Models/Testing/Suites/Formulas/PageEntries.cs` · 13 lines

The entered text of one input page, without storage keys.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PageEntries` | - | - | Dictionaries `Values` (table, column, row) and `Cells`. |
| `PageEntries.Cell(id)` / `Cell(id, text)` | `id`, `text` | string? / void | Get or set a cell's text. |
| `PageEntries.TableCell(table, column, row)` / `TableCell(table, column, row, text)` | keys, `text` | string? / void | Get or set a table cell's text. |

### PageEvaluator.cs

`Models/Testing/Suites/Formulas/PageEvaluator.cs` · 86 lines

Calculates the page items that tests read, plus yes/no items shown for the record. Only nodes required by the tests (and their dependencies, and yes/no items) are computed, in dependency order from `SuiteDependencyGraph`; cycles give F209 on the cells. Writes results into the `PageSlots`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PageEvaluator.Evaluate(PageSlots, ...)` | `page`, `tests`, `constants`, `unit`, `rules` | void | Single-page overload. |
| `PageEvaluator.Evaluate(IReadOnlyDictionary<string,PageSlots>, ...)` | `pages`, `tests`, `constants`, `unit`, `rules` (FormulaRuleSet, newest by default; WP-69), `everyItem` (false by default) | void | Resets all calculated cells, finds required nodes (read by tests, plus yes/no and text, plus transitive; every node with `everyItem`, which every page display passes), evaluates them with a `FormulaScope` of `rules` in graph order (per used row for table columns; a repeated constant id: the last wins under the original rules, the first under the revised), and marks cyclic ones with F209. Local `Read` collects test reads; local `Cell` evaluates one slot. |
| `PageEvaluator.IsYesNo` | `formula` (string?) | bool | True when the formula (groups stripped) is a top-level `=` or `!=`. |
| `PageEvaluator.IsText` / `IsTextCases` | `formula` (string?) / root `Expr` | bool | True for a `cases(…)` whose every value is a text literal: a text calculated item, calculated for display like a yes/no item (also required) and never readable (F223). |

### PageReadAnalysis.cs

`Models/Testing/Suites/Formulas/PageReadAnalysis.cs` · 63 lines

Which page values and row references the tests read transitively (before unit conditions).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PageReadAnalysis` | - | - | Sets `ValueReads`, `RowReferences`, `Readers` (page to reading tests), `PagesByTest`. |
| `PageReadAnalysis.Analyze` | `pages`, `tests` | `PageReadAnalysis` | For each test reads its formula, limits and applies, follows calculated page items through their formulas (table inputs and row statistics included), and records pages used. Local functions `UsePage`, `Value`, `Read`. |

### PageSlots.cs

`Models/Testing/Suites/Formulas/PageSlots.cs` · 60 lines

Runtime holders for an input page's cell values.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `CellSlot` | - | - | `Label`, `Kind`, `Value` (FormulaValue?), `Text`, `Error`; `IsEmpty`. |
| `TableSlots` | - | - | `Definition`, `RowCount`, `UsedRows` (sorted set), `Cells`, `StatColumns`; `Cell(column,row)` returns the slot or a fresh empty one. |
| `PageSlots` | - | - | `Definition`, `Cells`, `Tables`. |
| `PageSlots.From` | `page` (SuitePage), `entries` (PageEntries) | `PageSlots` | Parses entered text into slots: numbers for reading cells, text/choice values (falling back to fixed-row defaults); a row is "used" when a reading is entered that differs from its default. |
| `RowSlot` (record) | `Page`, `Table`, `Row` | - | The current table row during a calculated-column evaluation. |

### SuiteDependencyGraph.cs

`Models/Testing/Suites/Formulas/SuiteDependencyGraph.cs` · 292 lines

Which tests (and which page items) read which other tests'/items' results. Edge A to B when a formula, limit or condition of A contains `{test.B.result}`. Built from formula text only; unparseable formulas add no edges. Provides topological order (Kahn, ties by suite position), unordered members, cycles (Tarjan components, shortest cycle paths) and affected-set queries.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SuiteDependencyGraph` (class) | - | - | Properties `Order`, `Unordered`, `Cycles`, `CyclicTests`, `TestIds`, `PageGraph`. |
| `SuiteDependencyGraph.Build(tests)` | `tests` | graph | Builds nodes (first test with an id wins), edges from parsed formula/limits/when, finds cycles and order. |
| `SuiteDependencyGraph.PagesReadBy` | `testId` | `IReadOnlyList<string>` | Pages a test reads (only set by the pages overload). |
| `SuiteDependencyGraph.Build(tests, pages)` | `tests`, `pages` | graph | The test graph plus `PageGraph` over calculated columns and cells (edges from data references and own-table inputs) and `PageReadAnalysis`-based `PagesReadBy`. |
| `SuiteDependencyGraph.DependsOn` | `id` | `IReadOnlyList<string>` | Ids the node reads, suite order; falls back to the page graph. |
| `SuiteDependencyGraph.DirectDependants` | `id` | `IReadOnlyList<string>` | Ids that read the node directly. |
| `SuiteDependencyGraph.AffectedBy` | `id` | `IReadOnlyList<string>` | The test itself, then its transitive dependants in evaluation order. |
| `SuiteDependencyGraph.IndexOf` | `id` | int? | Node index. |
| `SuiteDependencyGraph.ComputeOrder` | - | void | Kahn ordering; nodes left over are `Unordered`. |
| `SuiteDependencyGraph.FindCycles` | - | void | Tarjan strongly connected components (local `Connect`), then one shortest cycle per uncovered node, rotated to start at the earliest suite position. |
| `SuiteDependencyGraph.ShortestCycleThrough` | `start`, `component` | `List<int>` | Breadth-first shortest cycle inside the component. |
| `SuiteDependencyGraph.Rotate` | `path` | `List<int>` | Starts at the smallest index and closes the path. |

### SuiteTestEvaluator.cs

`Models/Testing/Suites/Formulas/SuiteTestEvaluator.cs` · 367 lines

Works out a suite test's result from entered readings, the test's formula and limits (spec 4.4), for one test or a whole resolved suite in dependency order. Pure and total (apart from the guarded page evaluation). Handles for-each "none fitted" rows, Not performed and propagated Not performed (E307/E311), applies conditions, checklist tests, rounding to decimals (compared) and decimals + 2 (stored), informational tests, pass formulas, and min/max limits.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SuiteTestResult` | `testId`, `testName`, `evaluation` (TestEvaluation), `storedValue`, `compareValue`, `limitMin`, `limitMax`, `error` | - | Result of one test; init `PropagatedFrom`, `NotApplicable`; settable `Notice`; computed `MarkedNotPerformed`. |
| `SuiteTestEvaluator.Evaluate` | `test`, `values` (by input id, `id:target`, `id#n`), `constants`, `others`, `notPerformed`, `unit`, `leftOut`, `pages`, `evaluatePages`, `rules` (FormulaRuleSet, newest by default; WP-69) | `SuiteTestResult` | Optionally evaluates the pages for this test, then `EvaluateCore`, both with `rules`. |
| `SuiteTestEvaluator.EvaluateCore` | same as above (without the flag) | `SuiteTestResult` | For-each none-fitted row, marked Not performed, applies condition (constants: the last of a repeated id wins under the original rules, the first under the revised; false gives E320 Not applicable with the cause identified by a local `Cause` walk; errors give a notice), then checklist or numeric evaluation. |
| `SuiteTestEvaluator.EvaluateSuite` | `tests`, `constants`, `valuesByTest`, `notPerformed`, `unit`, `leftOut`, `pages`, `rules` | `IReadOnlyList<SuiteTestResult>` in suite order | Evaluates pages, builds the dependency graph, evaluates tests in order (each seeing the earlier results), and gives tests on or behind a cycle an E306 Incomplete result. |
| `SuiteTestEvaluator.Make` | `test`, `value`, `status`, `detail`, `error`, `stored`, `compared`, `min`, `max` | `SuiteTestResult` | Result factory. |
| `SuiteTestEvaluator.Checklist` | `test`, `values` | `SuiteTestResult` | Fail if any item failed, Incomplete if any unanswered, else Pass. |
| `SuiteTestEvaluator.Incomplete` / `Propagated` | `test`, `error` | `SuiteTestResult` | Incomplete with the error; Not performed propagated from a marked test (`PropagatedFrom`). |
| `SuiteTestEvaluator.Numeric` | `test`, `values`, `constants`, `others`, `unit`, `leftOut`, `pages`, `rules` | `SuiteTestResult` | Builds the scope with `rules` (input slots from readings and targets, unit values, constants with the first of a repeated id, outcome values), propagates Not performed from tests it reads, reports missing readings (E301), evaluates the formula, rounds, then pass/min/max limits; local `Stop` maps a not-performed error to Propagated, else Incomplete. |

