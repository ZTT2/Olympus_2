# Code review

Date: 2026-11-11 (America/Anchorage). Reviewed commit: `a427cb0`.

The review found 12 faults: 5 at P1 and 7 at P2.
P1 means high priority: data loss, incorrect report evidence, or access failure.
P2 means normal priority: incorrect results or failed operations under stated conditions.

This file contains notes only. No application code, tests, settings, or project documents were changed.

## Scope and limits

The review covered the current repository, not only its latest changes.
It examined these main areas and their callers and tests:

| Area | Review coverage |
|---|---|
| Data and accounts | Schema, access rules, audit trail, equipment, calendar, QC, and dosimetry |
| Storage and service | Backups, startup, sync contracts, sync accounts, endpoints, and row storage |
| Testing | Test sessions, suite and release lifecycle, formulas, input pages, and draft storage |
| Reports | Report context, templates, exports, history charts, and image selection |
| Imaging | DICOM import, anonymisation, blackout, saved series, annotations, and viewer lifetime |
| Shielding | Calculation paths, floorplan state, verification storage, and photo storage |
| Desktop | Sign-in, sign-out, navigation, search, page loads, editors, file handling, and packaging |

Findings below follow executable code paths. The review did not add tests or reproduce each fault in the desktop app.
It did not inspect patient data, validate clinical standards, audit external dependencies, or test deployed services.
Coverage of each area does not mean that every source line is fault-free.

## Findings

### 1. [P1] Sign-out keeps the previous account's search results

**Location:** `ViewModels/HomeViewModel.cs:159-185`; `ViewModels/MainViewModel.cs:112-116`; `App.axaml.cs:30`.

`HomeViewModel` is a singleton. Sign-out does not clear its search index, query, selected hit, or result collection.
The next sign-in calls `ShowStartPage()`, which changes the page but keeps search state.
Even a successful focus refresh replaces only the index, not the displayed results.

**Trigger:** Search as an administrator, then sign in as a client with fewer assigned sites. Let the next index read fail, then type a query.

**Effect:** The retained result collection contains the previous account's site names, unit details, and test details.
After a failed refresh, typing searches the old index and displays its results. This exposes search data; destination-page access checks can still refuse access.

**Proposed correction:** Clear all search state on account changes. Cancel obsolete loads and rebuild visible results after an index refresh.

**Test to add:** Use one home instance across administrator and client sign-ins. Assert that no previous-account result remains.

### 2. [P1] Separate image viewer windows remain writable after sign-out

**Location:** `Views/DicomViewerWindow.axaml.cs:25-36,55-73`; `ViewModels/DicomViewerViewModel.Saved.cs:56-59`; `Models/ClientAccess.cs:116-124`.

Saved series open in non-modal windows owned by the main window. Sign-out does not close these windows.
Each viewer keeps the edit permission assigned at creation. `EnsureCanEdit()` permits writes when the current user is null.

**Trigger:** Open a saved series as a physicist. Sign out through the main window. Change an annotation in the remaining viewer.

**Effect:** The viewer can save annotations without a signed-in account. Previously loaded images also remain visible across account changes.

**Proposed correction:** Close account-owned windows before clearing the account. Check the active account when saving viewer changes.

**Test to add:** Open a writable viewer, sign out, and attempt an annotation or baseline change. Assert that no write occurs.

### 3. [P1] Exit backup can miss committed WAL changes

**Location:** `Services/BackupService.cs:316-317`; `Data/DatabaseSchema.cs:238`.

The exit check compares only the database file's modification time with the latest automatic backup time.
The database uses WAL. Committed changes can remain in the WAL file while pooled connections keep the database open.
Those changes need not update the main database file's time.

**Trigger:** Make an automatic backup, save further changes without a WAL checkpoint, then close Olympus.

**Effect:** The exit check can skip the required backup. The latest automatic backup then lacks the later changes.
This does not itself delete the live database changes.

**Proposed correction:** Track committed changes or include WAL state in the backup decision.

**Test to add:** Create a real backup, commit a later WAL write, and call the exit backup without a checkpoint.
Assert that the new backup contains the write.

### 4. [P1] Missing image files shift saved annotations onto different images

**Location:** `Services/Imaging/ReportImages.cs:54-64,84`; `ViewModels/DicomViewerViewModel.Saved.cs:82-91`.

Both paths scan the files that remain in the series folder. They then apply saved annotations using the original slice index.
They do not preserve a missing frame's position.

**Trigger:** Save three single-frame files. Mark the second image as a key image. Remove the first file, then export the report.

**Effect:** Saved index 1 now selects the original third image. Its report caption and annotations belong to the original second image.
The viewer has the same index shift when it restores annotations. A missing-file message does not correct that mapping.

**Proposed correction:** Resolve saved frames by stable file/frame identity. Preserve missing positions or omit their images explicitly.

**Test to add:** Remove the first file from a saved series. Assert that each remaining annotation still selects its original image.

### 5. [P1] A failed photo move can end in permanent photo loss

**Location:** `Services/VerificationPhotoStore.cs:83-86`; `Models/Shielding/ShieldingVerificationManager.cs:526-529,552-561`;
`ViewModels/ShieldingVerificationEditorViewModel.Saving.cs:92,201`.

Verification storage commits before staged photos move into their final folder. `MoveIntoPlace()` logs move errors but does not fail the save.
The editor then clears its imported-file list. Closing the editor deletes its staging folder.

**Trigger:** Add a verification photo. Temporarily lock its staged file during Save. Release the lock, then close the editor.

**Effect:** Save appears successful, but the database still references the staged path. Closing can delete the only saved photo copy.

**Proposed correction:** Report move failures and preserve referenced staging files until final placement succeeds.
Make database paths and final file placement recoverable as one operation.

**Test to add:** Force one move failure, close the editor, and reopen the verification. Assert that its photo remains available.

### 6. [P2] A rejected duplicate unit can replace an existing unit's photo

**Location:** `ViewModels/UnitEditorViewModel.cs:293-310`; `Services/ImageService.cs:112-118`; `Models/EquipmentManager.cs:177-179`.

The editor saves a photo before `AddUnit()` checks for a duplicate serial number.
The filename uses the site ID and serial number. `SavePng()` writes directly to that path.

**Trigger:** Add a unit at the same site with an existing unit's serial number and a different photo.

**Effect:** The operation rejects the duplicate unit after replacing the existing unit's photo file.
The rejected operation has changed another record's visible photo.

**Proposed correction:** Stage photos under unique names. Publish the new asset only after the unit save succeeds.

**Test to add:** Attempt this duplicate insertion. Assert that the original photo bytes and stored path remain unchanged.

### 7. [P2] Dialog export drops the test session signature and version

**Location:** `ViewModels/TestSessionEditorViewModel.cs:789-815,908`; `Services/Reporting/Blocks/SessionBlocks.cs:60-69`.

`BuildSession()` omits `Version`, `SignedBy`, `SignedCredentials`, and `SignedDate`. Dialog export passes this new object to the report service.

**Trigger:** Open an unchanged signed amendment and export its PDF from the test session dialog.

**Effect:** The report treats the session as unsigned. Its session version returns to the default value of 1.
Signature and amendment details differ from the stored record.

**Proposed correction:** Preserve stored signature and version fields for unchanged exports. Handle unsaved amendments explicitly.

**Test to add:** Export a signed session at version 2 through the dialog path. Check its signature fields and version.

### 8. [P2] Historical test reports include later test sessions

**Location:** `Services/Reporting/ReportContextBuilder.cs:202-209`.

`RecentSessions()` removes only the current session ID from stored history. It adds the reported session, sorts all sessions, then takes the newest entries.
It does not limit history to the reported session's date.

**Trigger:** Export an older test report after further completed sessions exist for its unit.

**Effect:** Its history chart includes later results. With enough later sessions, the chart omits the reported session itself.

**Proposed correction:** Limit history by the reported session's date and a stable same-day order before applying the entry limit.

**Test to add:** Export the oldest session from a set larger than the chart limit. Assert that later sessions are absent.

### 9. [P2] Asset backup can copy its previous backup output

**Location:** `Services/AssetBackupService.cs:108-121`; `ViewModels/AdminViewModel.AssetBackup.cs:118`.

The chosen destination can be the asset folder or a folder inside it. The copy creates `Olympus Assets` there before scanning the source tree.
Later scans include previous backup output.

**Trigger:** Choose the asset folder as the backup destination. Run asset backup more than once.

**Effect:** Each run creates another nested backup copy. Storage use grows, and later copies can fail from path or disk limits.

**Proposed correction:** Resolve both paths and reject destinations inside the source tree before creating output folders.

**Test to add:** Attempt backup to the source folder and to its child folder. Assert rejection without new output files.

### 10. [P2] Client sign-in prevents the automatic asset backup on exit

**Location:** `App.axaml.cs:141`; `Services/AssetBackupService.cs:35-38,57-63`.

The exit handler calls `RunAfterAutomaticBackupAsync()` without `systemTask: true`. Its default permission check rejects signed-in clients.
The startup path already passes the system-task flag in `Services/StartupTasks.cs:41`.

**Trigger:** Enable asset backup after automatic backup. Close with a client signed in when an exit database backup is required.

**Effect:** The database backup can succeed, while the following asset backup fails its access check.

**Proposed correction:** Use the system-task flag for the exit operation, as startup does.

**Test to add:** Run the exit backup path with a client account. Assert that configured asset copying completes.

### 11. [P2] Failed calendar insertion leaves an ID that breaks retry

**Location:** `Models/CalendarTaskRepository.cs:239,287-305`; `ViewModels/TaskEditorViewModel.cs:282-293`.

`SaveTask()` assigns `task.Id` before attachment insertion, audit writes, and transaction commit finish.
If a later operation fails, the transaction rolls back but the object keeps its ID. The dialog retries that same object.

**Trigger:** Create a task. Cause attachment insertion or commit to fail after ID assignment. Correct the cause and retry Save.

**Effect:** A physicist receives an edit-access error because the task now appears saved.
An administrator takes the update path for a row that does not exist. That path does not check its affected-row count.

**Proposed correction:** Assign the object ID after commit, or restore it after failure. Reject updates that affect no row.

**Test to add:** Force a failure after insertion, retry the same object, and assert that exactly one complete task exists.

### 12. [P2] Blackout changes the colour format without converting pixels

**Location:** `Services/Dicom/DicomBlackout.cs:96-99,136-137`.

Uncompressed input is cloned. After applying blackout rectangles, the code changes any three-sample YBR format to RGB.
It does not convert the remaining YBR samples to RGB values.

**Trigger:** Apply a blackout plan to an uncompressed `YBR_FULL` image with coloured pixels outside the rectangle.

**Effect:** The output labels unchanged YBR bytes as RGB. Pixels outside the blackout rectangle show incorrect colours.

**Proposed correction:** Convert colour samples before changing their format label, or retain the original format with correct blackout samples.

**Test to add:** Use known YBR colours. Compare decoded pixels outside the rectangle before and after blackout.

## Validation

The local clean build passed with 0 errors and 0 warnings:

```text
dotnet build Olympus_2.sln -nologo -v q --no-incremental -warnaserror
```

The full existing test suite was invoked with:

```text
dotnet test Olympus_2.sln --no-build -nologo --logger "console;verbosity=minimal"
```

| Test project | Passed | Failed | Skipped | Reported total |
|---|---:|---:|---:|---:|
| Olympus_2.Tests | 5,305 | 0 | 3 | 5,308 |
| Olympus.SyncService.Tests | 48 | 0 | 0 | 48 |

Total: 5,353 passed, 0 failed, and 3 skipped in the reported summaries.
The three skipped tests require visual preview output settings. Explicit performance tests also did not run in this default invocation.

The proposed tests above were not added or run. Existing passing tests do not disprove these untested paths.
