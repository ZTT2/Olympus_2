# Services

Part of the [Olympus architecture](../../architecture.md) file and function reference (§14). Written from the source at commit `0d8c37f` (version 2.9.3) on 20 November 2026.

Cross-cutting and platform work: backups, logging, crash handling, exports and PDF reports, shielding calculators, DICOM reading and anonymising, image rendering, report rendering from templates, and the simulation job runner and stores.

Every file has an overview and a table of its members with inputs, outputs and behaviour. Views (`.axaml`) list their regions and controls instead.

## Contents

- [Services](#services-1) (51 files)
- [Services/Dicom](#servicesdicom) (21 files)
- [Services/Imaging](#servicesimaging) (8 files)
- [Services/Reporting](#servicesreporting) (8 files)
- [Services/Reporting/Blocks](#servicesreportingblocks) (7 files)
- [Services/Simulation](#servicessimulation) (20 files)
- [Services/Sync](#servicessync) (6 files; added in 2.19.5, D154)
- [Olympus.Look/UiStyles](#olympuslookuistyles) (11 files; added in 2.10.0)
- [Services (Sim Med)](#services-sim-med) (1 file)

## Services

| File | Lines |
|---|---|
| [AccessibleNames.cs](#accessiblenamescs) | 244 |
| [AssetBackupService.cs](#assetbackupservicecs) | 199 |
| [AttachableFileTypes.cs](#attachablefiletypescs) | 39 |
| [BackupService.cs](#backupservicecs) | 634 |
| [BackupService.Guards.cs](#backupserviceguardscs) | 158 |
| [BackupService.SharedAssets.cs](#backupservicesharedassetscs) | 169 |
| [ChartStyle.cs](#chartstylecs) | 150 |
| [Cleanup.cs](#cleanupcs) | 47 |
| [ColorParser.cs](#colorparsercs) | 140 |
| [ContentImageStore.cs](#contentimagestorecs) | 274 |
| [CrashHandler.cs](#crashhandlercs) | 256 |
| [CsvWriter.cs](#csvwritercs) | 60 |
| [CtShieldingCalculator.cs](#ctshieldingcalculatorcs) | 161 |
| [DatabaseEncryption.cs](#databaseencryptioncs) | 372 |
| [DemoDataService.cs](#demodataservicecs) | 438 |
| [DemoDataService.Fleet.cs](#demodataservicefleetcs) | 525 |
| [DemoDataService.Practice.cs](#demodataservicepracticecs) | 324 |
| [DemoDataService.Records.cs](#demodataservicerecordscs) | 621 |
| [DemoDataService.Shielding.cs](#demodataserviceshieldingcs) | 280 |
| [DesignEnergy.cs](#designenergycs) | 100 |
| [DocumentReaders.cs](#documentreaderscs) | 635 |
| [DoseReportService.cs](#dosereportservicecs) | 138 |
| [ExportService.cs](#exportservicecs) | 123 |
| [ImageService.cs](#imageservicecs) | 161 |
| [LauncherService.cs](#launcherservicecs) | 124 |
| [LeadEquivalentReview.cs](#leadequivalentreviewcs) | 188 |
| [LeadSpecification.cs](#leadspecificationcs) | 114 |
| [LeadSpecificationReview.cs](#leadspecificationreviewcs) | 102 |
| [LegacyThicknessParser.cs](#legacythicknessparsercs) | 59 |
| [LengthParser.cs](#lengthparsercs) | 49 |
| [LogService.cs](#logservicecs) | 211 |
| [MeasurementUnits.cs](#measurementunitscs) | 188 |
| [MeterImport.Apply.cs](#meterimportapplycs) | 62 |
| [MeterImport.cs](#meterimportcs) | 132 |
| [MeterImport.Table.cs](#meterimporttablecs) | 160 |
| [NmShieldingCalculator.cs](#nmshieldingcalculatorcs) | 165 |
| [OutsideDesign.cs](#outsidedesigncs) | 32 |
| [PageCsvFiles.cs](#pagecsvfilescs) | 87 |
| [PageCsvText.cs](#pagecsvtextcs) | 21 |
| [PdfText.cs](#pdftextcs) | 28 |
| [PhotoLoader.cs](#photoloadercs) | 287 |
| [RadionuclideData.cs](#radionuclidedatacs) | 345 |
| [ReferenceTimes.cs](#referencetimescs) | 39 |
| [ReportLetterhead.cs](#reportletterheadcs) | 91 |
| [ShieldingConstants.cs](#shieldingconstantscs) | 561 |
| [ShieldingReportService.cs](#shieldingreportservicecs) | 700 |
| [ShieldingReportService.Approved.cs](#shieldingreportserviceapprovedcs) | 70 |
| [ShieldingReportService.LeadEquivalent.cs](#shieldingreportserviceleadequivalentcs) | 31 |
| [ShieldingVerificationCalculator.cs](#shieldingverificationcalculatorcs) | 407 |
| [ShieldingVerificationReportService.cs](#shieldingverificationreportservicecs) | 173 |
| [ShieldingVerificationSections.cs](#shieldingverificationsectionscs) | 220 |
| [StartupTasks.cs](#startuptaskscs) | 90 |
| [SyncAttachmentHasher.cs](#syncattachmenthashercs) | 166 |
| [SurveyPlanner.cs](#surveyplannercs) | 283 |
| [TableImportTypes.cs](#tableimporttypescs) | 34 |
| [TempReportFile.cs](#tempreportfilecs) | 19 |
| [TestReportService.cs](#testreportservicecs) | 120 |
| [ThemeService.cs](#themeservicecs) | 421 |
| [ThicknessParser.cs](#thicknessparsercs) | 218 |
| [ThicknessTextReview.cs](#thicknesstextreviewcs) | 175 |
| [UiDensityService.cs](#uidensityservicecs) | 66 |
| [UiScaleService.cs](#uiscaleservicecs) | 280 |
| [UiStyleService.cs](#uistyleservicecs) | 186 |
| [UserNotices.cs](#usernoticescs) | 25 |
| [VerificationFloorplanFiles.cs](#verificationfloorplanfilescs) | 121 |
| [VerificationPhotoStore.cs](#verificationphotostorecs) | 205 |

### AccessibleNames.cs

`Services/AccessibleNames.cs` · 244 lines

Static helper that gives Avalonia controls an automation (screen-reader) name derived from what the screen already shows: an icon-only button takes its tooltip text, any templated control takes ShadUI `ControlAssist.Label`, and text/combo/numeric/auto-complete/date-picker inputs take the text of a nearby `TextBlock` with class `FieldLabel` or else their placeholder. A name set explicitly in XAML or code is never overwritten; the class remembers the last name it wrote per control in a `ConditionalWeakTable` and only updates or clears that one. `Register()` hooks class-level property-changed and Loaded handlers once at start-up. Threading: UI thread only (`_writing` is a static flag used to tell its own writes from explicit ones).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `AccessibleNames` (static class) | - | - | Derives and maintains `AutomationProperties.Name` for buttons and input controls. |
| `Register` | - | void | Idempotent (Interlocked flag). Adds class handlers for `ToolTip.Tip` (Button), `ContentControl.Content` (Button), `ControlAssist.Label` and `TextBox.PlaceholderText` (TemplatedControl), `Control.Loaded` (inputs only), `TextBlock.Text` (re-names inputs near a `FieldLabel` whose text changed) and `AutomationProperties.Name` (an external change while not `_writing` forgets the derived name so it counts as explicit). |
| `Refresh` | `root` (Control) - top of a logical tree | void | Re-derives the name of every input and button under root (snapshot of logical descendants); for trees that are never shown so Loaded never fires. |
| `NameFor` | `control` (Control) | string? - the derived name or null | Priority: ControlAssist.Label text; for inputs the field label text (trailing `*`/`:` stripped) then placeholder; for a Button whose content is not a string/TextBlock, the tooltip when it is a string. |
| `FieldLabelFor` | `input` (Control) | TextBlock? - the visible label | Returns null for templated-part inputs or inputs without a Control parent. Looks in the parent Panel (`LabelIn`); if the input is the only field in a non-UserControl/TopLevel wrapper (`IsWrapperOf`) repeats the search one level up with the wrapper as target. |
| `IsInput` | `control` (Control) | bool | TextBox, ComboBox, NumericUpDown, AutoCompleteBox or CalendarDatePicker. |
| `IsField` | `control` (Control) | bool | IsInput or ToggleButton, Slider, DatePicker, TimePicker (things that own a label, so a label before them is not the next input's). |
| `HoldsField` | `control` (Control) | bool | IsField, or a non-TextBlock with a direct logical child that is a field (one level only). |
| `IsFieldLabel` | `control` (Control); `label` (out TextBlock) | bool | True for a TextBlock with class `FieldLabel` and non-blank `Text` (inline-only labels are skipped); also outputs the cast TextBlock. |
| `IsWrapperOf` | `parent` (Control), `input` (Control) | bool | False for UserControl/TopLevel. For a Panel: true when it has no FieldLabel child and no other child that holds a field. Otherwise true when the parent has exactly one logical child. |
| `LabelIn` | `panel` (Panel), `target` (Control) | TextBlock? | Non-Grid: walks siblings backwards from the target, returns the first FieldLabel, stops (null) at the first sibling holding a field. Grid: nearest label to the left in the same row, else nearest above in the same column (`NearestInGrid`). |
| `NearestInGrid` | `children`, `target`, `sameLine` (Func<Control,bool>), `position` (Func<Control,int>), `targetPosition` (int) | TextBlock? | Among cells on the same line and before the target, picks the nearest label-or-field; on a tie a field beats a label; returns the label only if the winner is a label. |
| `UpdateInputsNear` | `label` (TextBlock) | void | When a FieldLabel's text changes, calls `Update` for sibling inputs and inputs wrapped one level deep in non-TextBlock siblings. |
| `Text` | `value` (string?) | string? | Trimmed text or null if blank. |
| `LabelText` | `value` (string?) | string? | Trimmed text with trailing `*` and `:` removed repeatedly; null if nothing remains. |
| `Update` | `control` (Control) | void | Leaves an explicit (non-derived, non-empty) name alone. Otherwise computes `NameFor`; writes it (and records it in `Derived`) or, when null, sets the name to null only if a derived one existed. Wraps writes in `_writing`. |

### AssetBackupService.cs

`Services/AssetBackupService.cs` · 199 lines

Incremental copy of the whole Assets folder to `<destination>/Olympus Assets` for the "asset backup" feature (separate from the small verification-photo ZIP that database backups carry). A file is copied when missing at the destination or different in size or mtime (2 s tolerance); copies go to `<name>.partial` then are renamed; nothing at the destination is ever deleted; `Images/.staging/` is skipped. Each run writes one audit entry (`AuditTrail`, entity `AssetBackup`) and a log line, and a completed run stores `BackupSettings.LastAssetBackup`. Used by the Admin page (manual run with progress) and `StartupTasks` (after the automatic backup and on exit, within `ExitBudget`).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `AssetBackupResult` (record) | Copied (int), Skipped (int), Bytes (long), Errors (IReadOnlyList<string>), Completed (bool) | - | Outcome of one run; Completed means every file is in the backup and nothing was cancelled. |
| `AssetBackupService` (static class) | - | - | Constants `Entity`, `DestinationFolderName`, `PartialSuffix`, `ExitBudget` (60 s). |
| `RunAsync` | `destination` (string) - existing folder; `progress` (IProgress<(int Done,int Total)>?); `ct` (CancellationToken); `now` (DateTime? UTC, default UtcNow); `systemTask` (bool) - skips the access check | Task<AssetBackupResult> | Calls `ClientAccess.EnsureCanEdit()` unless systemTask; runs `Copy` on the thread pool (not cancelled by ct itself, ct is polled per file); writes an audit entry; if Completed stores `Settings.LastAssetBackup` and saves settings; logs Info on success or Warn (first 10 errors) otherwise. |
| `RunAfterAutomaticBackupAsync` | `ct` (CancellationToken), `systemTask` (bool) | Task<AssetBackupResult?> | Returns null when `AssetBackupAfterAutomatic` is off or no folder is set; otherwise runs `RunAsync`, catching IO/Unauthorized/InvalidOperation exceptions into a Warn log (returns null). |
| `Summary` | `r` (AssetBackupResult) | string | "N copied, N unchanged, size" plus ", not complete (N problem(s))" when incomplete; current culture. |
| `Record` | `r` (AssetBackupResult), `at` (DateTime) | void | Opens a DB connection and transaction and writes one `AuditTrail.Record` (Created, new value = Summary); a SqliteException or InvalidOperationException is logged as a warning, not thrown. |
| `InsideAssets` | `destination` (string) | string | Error text for a backup folder that overlaps the asset folder. |
| `Overlaps` | `backupRoot` (string), `assetsRoot` (string?) | bool | True when either full path (trailing separator normalised, case-insensitive) starts with the other; false for blank assetsRoot. |
| `IsStaging` | `relative` (string) | bool | True for paths under `Images/.staging/`. |
| `IsInFlightTemp` | `relative` (string) | bool | True for a `.tmp` file (another writer's half-written file, e.g. ContentImageStore); skipped by `Copy` (A14-05). |
| `Copy` | `destination` (string), `progress`, `ct` | AssetBackupResult | Fails (not completed) when the destination is blank/missing, overlaps the asset folder or cannot be created. Enumerates all asset files (minus staging and in-flight `.tmp` files), then per file: stop on cancellation; skip if same length and mtime within 2 s; else copy to `.partial`, set the mtime, move over the target. IO/Unauthorized errors are collected per file; a leftover `.partial` is deleted in `finally`. Reports progress after each file. |
| `TryDelete` | `partial` (string) | void | Deletes a file, swallowing IO/Unauthorized errors. |
| `Unavailable` | `destination` (string) | string | Error text "The backup folder isn't available". |

### AttachableFileTypes.cs

`Services/AttachableFileTypes.cs` · 39 lines

The one list of file types a user can attach to a record (glossary: Attachable file types) and that Olympus hands to the operating system to open. Both attach pickers (resource file, unit report file) build their filter from it, and `LauncherService.OpenFileAsync` opens only these types.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Documents` | - | IReadOnlyList<string> | pdf, doc, docx, xls, xlsx, ppt, pptx, rtf, txt, md, csv, dcm (no dot). |
| `Images` | - | IReadOnlyList<string> | png, jpg, jpeg, gif, bmp, webp, tif, tiff, heic (no dot). |
| `IsAttachable` | `path` (string?) | bool | True when the extension is in either list (any letter case); false for no extension. |
| `PickerFilter` | - | IReadOnlyList<FilePickerFileType> | "Documents", "Images" (patterns from the lists) and "All files". |

### BackupService.cs

`Services/BackupService.cs` · 634 lines

Database backup, restore and settings. Declares `BackupSettings` (persisted as `backup-settings.json` in the app folder), `BackupInfo` (a file in `<appFolder>/Backups`), `BackupCheck`, and the static `BackupService`. Backups use SQLite's online backup API (`BackupDatabase`) so they are consistent while the DB is in use, plus a ZIP (`<name> assets.zip`) of verification photos and practice-brand assets beside each (or, when the files have not changed since the newest earlier backup, a small reference to that backup's ZIP: see `BackupService.SharedAssets.cs`). Automatic backups (start-up when due, exit when the DB or its `-wal` changed) are pruned to `KeepCount`; before-restore copies keep 5; before-upgrade copies are never pruned. `BackupGate` (re-entrant Lock) serialises CreateBackup/scheduled/exit/prune/restore; `SettingsGate` serialises writing the settings file. Raises `DatabaseRestoring` (handlers may veto) and `DatabaseRestored`. Restore is the only operation that checks `ClientAccess.EnsureCanEdit()`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BackupSettings` (class) | - | - | State properties: AutomaticBackups (default true), BackupOnExit (true), IntervalHours (24), KeepCount (10), AssetBackupFolder, AssetBackupAfterAutomatic, LastAssetBackup (UTC). |
| `BackupInfo` (record) | Path (string), Created (DateTime), Size (long) | - | Derived members: FileName, IsAutomatic/IsBeforeRestore/IsBeforeUpgrade (by filename prefix), Kind (display text), CreatedDisplay ("g" current culture), SizeDisplay, AssetsPath (via `ResolveAssetsPath`: its own ZIP or the shared one it references), HasAssets (File.Exists on that ZIP). |
| `BackupCheck` (record) | IsValid (bool), Message (string), NeedsRecoveryKey (bool) | - | Result of `Validate`; NeedsRecoveryKey is true when the file is encrypted with another computer's key (or the key given does not open it). |
| `BackupService.Folder` / `SettingsPath` | - | string | `<appFolder>/Backups` and `<appFolder>/backup-settings.json`. |
| `BackupService.Settings` | - | BackupSettings | Static property initialised from `LoadSettings()` at type load. |
| `LoadSettings` | - | BackupSettings | Reads and sanitises backup-settings.json; any exception (or missing file) logs a warning and yields defaults. |
| `ReloadSettings` | - | void | Replaces `Settings` with a fresh `LoadSettings()`. |
| `SaveSettings` | - | bool | Under SettingsGate: sanitises, creates the app folder and writes indented JSON; returns false (logged) on any exception. |
| `Sanitize` | `s` (BackupSettings) | BackupSettings | Clamps KeepCount to 1..365 and IntervalHours to 1..744; mutates and returns s. |
| `BackupTo` | `path` (string) - target .db file | void | Under BackupGate: refuses a target that must not be replaced (`EnsureTargetCanBeReplaced`, throws InvalidOperationException with a sentence for the user); creates the folder; opens the live DB and a non-pooled `<path>.<8 hex>.partial` target and runs `BackupDatabase`; moves the partial over the target (`MoveIntoPlace`) and deletes any partial left in `finally`, so a failed backup leaves the old file as it was; then saves the assets with `WriteBackupAssets` (own ZIP or a reference to a shared one), logging (not throwing) IO/UnauthorizedAccess failures and deleting the old ZIP and reference so a new database is never paired with old assets. |
| `AssetsPathFor` | `backupPath` (string) | string | Folder of the backup + file stem + " assets.zip". |
| `WriteAssets` | `zipPath` (string) | int - files written | Collects files with `IncludedAssetFiles` (verification photos, practice brand; no path segment starting with `_`); with no files deletes an existing ZIP and returns 0; else writes entries relative to Assets (forward slashes, Fastest compression, file's last-write time) to a `.partial` file, adds the `ManifestEntry` (one line per file: path, length, SHA-256 of the bytes written) and moves it over the ZIP. |
| `RestoreAssets` | `zipPath` (string) | int - files restored | `ClientAccess.EnsureAdministrator(RestoreRefusal)` first (`Restore` calls the private `RestoreAssetsCore` and skips it). Returns 0 when the ZIP is missing. Extracts only entries inside the included folders to Assets (the manifest entry is skipped), overwriting same names, skipping entries that resolve outside the Assets root (zip-slip guard). Deletes nothing. |
| `CreateBackup` | `prefix` (string), `now` (DateTime) | BackupInfo | Under BackupGate: names `<prefix><yyyy-MM-dd HHmmss>[ (n)].db` in Backups, calls `BackupTo`, sets the file mtime to `now`, logs, returns the info. Since 2.19.0 the file is encrypted with the device key; so are `BackupTo` copies (Export Database Copy). |
| `GetBackups` | - | List<BackupInfo> | All `*.db` files in Backups, newest (by LastWriteTime) first; files that vanish during listing are skipped. |
| `LatestAutomatic` | - | BackupInfo? | First automatic backup from `GetBackups`. |
| `IsDue` | `now` (DateTime) | bool | AutomaticBackups is on and there is no automatic backup or the newest is at least IntervalHours old. |
| `RunScheduledBackup` | `now` (DateTime) | BackupInfo? | Under BackupGate: returns null if there is no/empty DB or not due; else CreateBackup(AutomaticPrefix) then Prune. Any exception is logged and null returned. |
| `RunExitBackup` | `now` (DateTime) | BackupInfo? | Under BackupGate: null if automatic/exit backups are off or no DB; compares `LastChanged` of the live DB with the newest automatic backup's time and skips when nothing changed; else creates an automatic backup and prunes. Never throws. |
| `LastChanged` | `dbPath` (string) | DateTime | Later of the DB file's and its `-wal` file's last-write time (local). |
| `HasDatabase` | - | bool | Live DB file exists and is non-empty. |
| `Prune` | - | int | Takes BackupGate and runs `PruneLocked`, which also removes `.partial` files over one hour old (`DeleteStalePartials`). |
| `PruneLocked` | - | int - files removed | Deletes automatic backups beyond KeepCount and before-restore copies beyond 5; a delete failure is logged and skipped. Then `DeleteUnusedAssets` removes assets ZIPs and references no backup uses any more. |
| `Validate` | `path` (string) | BackupCheck | Fails for missing/empty file; opens read-only, runs `PRAGMA integrity_check` (must be exactly "ok"), requires tables Sites, Units and Users; success message counts sites, units, test sessions, accounts. SqliteException becomes a failed check. With an optional `backupKey` (DatabaseKey?) it opens an encrypted file with that key instead of this computer's (D148); an encrypted file the key does not open gives `NeedsRecoveryKey`. |
| `Restore` | `path` (string) - backup .db; `now` (DateTime) | BackupInfo - the safety copy | `ClientAccess.EnsureAdministrator(RestoreRefusal)`; validates; refuses the live DB itself; raises `DatabaseRestoring` (may throw InvalidOperationException to veto); under BackupGate runs `RestoreLocked`; then raises `DatabaseRestored`. Optional `backupKey` as for `Validate`; the restored database is always re-encrypted with this computer's device key (`DatabaseEncryption.EncryptCopy`). |
| `Serialised` | `action` (Action) | void | Runs the action under BackupGate. |
| `RestoreLocked` | `path` (string), `now` (DateTime) | BackupInfo | Makes a before-restore safety backup; clears connection pools; `BackupDatabase` from the chosen file into the live DB path; clears pools; restores the assets ZIP found by `ResolveAssetsPath` (IO/Unauthorized/InvalidData logged); resets and re-runs `SuiteSeeder` start-up preparation; `DatabaseSchema.EnsureCreated()`; marks running simulations Interrupted (`SimulationManager.InterruptRunning`); `RecordRestore`; prunes; clears `StartupTasks.IntegrityProblem`; logs. |
| `RecordRestore` (private) | `path` (string) | void | Writes the restore as the newest row of the restored database's audit trail: entity `RestoreEntity` ("Backup"), ID `RestoreEntityId` ("Restore"), action `AuditTrail.Restored`, "<file name>, taken <UTC time> UTC", by the signed-in user. A Sqlite/IO failure is logged, not thrown (the restore has happened). |
| `FormatSize` | `bytes` (long) | string | "n B", "x.x KB" or "x.x MB" (current culture). |
| `IncludedAssetFolders` / constants | - | - | Folders `VerificationPhotoStore.AssetSubfolder` and `PracticeBrandManager.AssetSubfolder`; prefixes "Olympus auto ", "Olympus backup ", "Olympus before restore ", "Olympus before upgrade "; `BeforeRestoreKeepCount` 5; `AssetsSuffix`. |
| `DatabaseRestoring` / `DatabaseRestored` (events) | - | - | Pre-restore veto hook (called on the restoring thread) and post-restore notification (app signs out). |

### BackupService.Guards.cs

`Services/BackupService.Guards.cs` · 158 lines

The part of the static `BackupService` that keeps a backup from damaging a file it should not touch (code review A14-01): the target checks and the `.partial` files a backup is written through. It opens no database connection (those stay in `BackupService.cs`).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `AfterPartialWrittenForTests` | - | Action<string>? | Test hook, null in production: called with the partial path after the database copy and before the move. |
| `IsLiveDatabaseFile` | `path` (string) | bool | True when the path, after `CanonicalPath`, equals the current database or either configured location (`GlobalConfig.dbLocation_prod`, `dbLocation_test`, read at call time) or its `-wal`, `-shm` or `-journal` file, ignoring letter case. Nothing else in the data folder matches. |
| `CanonicalPath` | `path` (string) | string | Full path with `..` resolved, each existing symbolic link followed, in Unicode form C. Short (8.3) names, `subst` drives and hard links are not resolved; the two checks below cover those. |
| `EnsureTargetCanBeReplaced` | `path` (string) | void | Throws InvalidOperationException when the target is the live database, has a `-wal` or `-shm` file beside it (a database open under any name), or exists, is not empty and does not start with the SQLite header. |
| `IsEmptyOrSqliteFile` | `path` (string) | bool | Reads the first 16 bytes. |
| `PartialPathFor` | `path` (string) | string | `<path>.<8 hex>.partial`. |
| `MoveIntoPlace` | `partial`, `target` (string) | void | `File.Move` with overwrite; an IOException is tried again twice, 150 ms apart. |
| `DeletePartial`, `DeleteQuietly` | path (string) | void | Best-effort delete of a partial file and its `-wal`, `-shm` and `-journal`; a failure is logged as a warning. |
| `DeleteStalePartials` | - | void | Deletes `.partial` files (and their SQLite side files) in the Backups folder whose last write is over one hour old. |

### BackupService.SharedAssets.cs

`Services/BackupService.SharedAssets.cs` · 169 lines

The part of the static `BackupService` that lets backups share one assets ZIP (D149). While the verification photos and brand files do not change, a new backup in the Backups folder gets a small reference file (`<backup> assets.ref`, holding the ZIP's file name) instead of its own ZIP. Restore and the backup list follow the reference. A ZIP is deleted only when no backup owns or references it. Backups written to any other folder always get their own ZIP.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `AssetsReferenceSuffix` | - | const string | " assets.ref". |
| `ManifestEntry` | - | internal const string | Name of the entry at the root of an assets ZIP that lists its files; restore ignores it. |
| `AssetsReferencePathFor` | `backupPath` (string) | string | Folder of the backup + file stem + " assets.ref". |
| `ResolveAssetsPath` | `backupPath` (string) | string | The backup's own ZIP if it exists, else the ZIP its reference names if that exists, else the own ZIP's path (which does not exist). |
| `ReferencedZipName` (private) | `referencePath` (string) | string? | The file name in the reference; null when the file is missing, unreadable (IO/Unauthorized) or not a plain name ending in `AssetsSuffix` (so a reference cannot point outside the folder). |
| `IncludedAssetFiles` (private) | - | List<string> | Files under `IncludedAssetFolders` with no path segment starting with `_`, sorted by path. |
| `ManifestLine` (private) | `entry` (string), `bytes` (byte[]) | string | "path, tab, length, tab, SHA-256 in hex". |
| `CurrentManifest` (private) | `files` | string | The manifest the current files would get, lines joined by newline. |
| `EntryName` (private) | `file` (string) | string | Path relative to Assets with forward slashes. |
| `ManifestOf` (private) | `zipPath` (string) | string? | The manifest text inside a ZIP; null for a ZIP without one (made before shared assets) or one that cannot be read. |
| `WriteBackupAssets` (private) | `backupFull` (string) | void | Removes an old reference. In the Backups folder, when `SharedZipFor` finds a ZIP, writes a reference to it and deletes the backup's own ZIP; otherwise calls `WriteAssets` for its own ZIP. |
| `SharedZipFor` (private) | `backupFull` (string) | string? | The newest other backup's ZIP when its manifest equals `CurrentManifest` of the current files; null with no files, no earlier ZIP or no match. |
| `WriteReference` (private) | `referencePath`, `zipName` (string) | void | Writes the name through a `.partial` file and `MoveIntoPlace`; the partial is deleted in `finally`. |
| `DeleteUnusedAssets` (private) | - | void | In the Backups folder: deletes references whose backup is gone, then ZIPs that no backup owns or references. Called by `PruneLocked`. |

### ChartStyle.cs

`Services/ChartStyle.cs` · 150 lines

Shared look for LiveCharts charts: reads theme colour tokens from the running app's resources (falling back to fixed hex when there is no app), builds axes, line/column/row series and dashed tolerance lines. Also declares `ChartKey`, the key entry shown under charts. Used by the unit-testing, dashboard and trend view models.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ChartKey` (record) | Name (string), Color (string), Dashed (bool=false) | - | Legend entry; the `Brush` property is parsed once from Color with `Brush.Parse` (throws on unparseable text). |
| `ChartStyle.Token` | `key` (string), `fallback` (string) | string "#AARRGGBB" | Looks the key up in `Application.Current` resources for the active theme variant; accepts a solid brush or a Color; otherwise returns the fallback. |
| `ChartStyle.Hex` | `c` (Color) | string | "#AARRGGBB" text (SkiaSharp-parsable). |
| Colour properties | - | string | `Primary` (ForegroundColor), `Secondary` (MutedColor), `Limit` (ChartLimitColor), `Grid` (BorderColor), `Background` (CardBackgroundColor); each reads the token on every access. |
| `ChartStyle.PaletteColor` | `index` (int) | string | Series colour for any index, wrapping modulo 8 (also for negative indices). |
| `ChartStyle.Axis` | `labels` (string[]?), `labeler` (Func<double,string>?) | Axis | Axis with muted 12 pt labels; separators only when numeric (labels null); categorical axes get MinStep 1 and ForceStepToMin so every label shows. |
| `ChartStyle.Line` | `name`, `values` (IEnumerable<double?>), `color` (string? default Primary), `showPoints` (bool) | LineSeries<double?> | 3 px unsmoothed line, hollow card-coloured points (size 9, or 0). |
| `ChartStyle.LimitLine` | `name`, `value` (double), `count` (int) | LineSeries<double?> | Dashed 2 px line of `max(count,1)` identical values, no points. |
| `ChartStyle.Columns` | `name`, `values`, `color?` | ColumnSeries<double?> | Columns, max bar width 28. |
| `ChartStyle.Rows` | `name`, `values`, `color?` | RowSeries<double?> | Horizontal bars, max bar width 18. |
| `ChartStyle.AddLimits` | `series` (List<ISeries>), `key` (List<ChartKey>), `min`, `max` (double?), `count` (int) | void | Adds upper/lower limit lines and key entries; one key ("Limit") when only one bound, a single "Limits" key (replacing the last entry) when both. |
| `ChartStyle.ShortName` | `name` (string), `max` (int=30) | string | Name cut at the first "(" (when not at index 0), trimmed, truncated with an ellipsis beyond max. |

### Cleanup.cs

`Services/Cleanup.cs` · 47 lines

Best-effort deletion (WP-63): a file in use or a read-only folder is logged and left, and the caller carries on. Only `IOException` and `UnauthorizedAccessException` are swallowed. Replaces twelve private folder-delete and several file-delete copies; the sites that differ on purpose stay (`StudiesTabViewModel.Preview` catches only `IOException`, `ClientAccess`, `ShieldingManager` and `DocumentViewerViewModel` log at Error, `DiskStageCache` words its log differently, `DeviceProbe` is in another assembly).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Cleanup.TryDeleteFolder` | `folder`, `what` (optional), `recursive` (default true), `log` (default true) | bool | Deletes the folder when it exists; true when it did. A failure is logged as "Could not delete {what} {folder}" ("Could not delete {folder}" without `what`) or not at all when `log` is false. |
| `Cleanup.TryDeleteFile` | `file`, `what` (optional), `log` (default true) | bool | Deletes the file (a missing file is not an error); true when the call went through. Same log text. |

### ColorParser.cs

`Services/ColorParser.cs` · 140 lines

Parses and formats colours for the floorplan colour picker (`ColorPickerButton`) and the floorplan renderers. Accepts hex (#RGB, #RRGGBB, #AARRGGBB, # optional), rgb()/rgba() including percentages and bare "r,g,b", hsl()/hsla(), and named colours. Uses two source-generated regexes; numbers parse with the invariant culture.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ColorParser` (static partial class) | - | - | Colour text parsing and formatting. |
| `Functional`, `Hex` (GeneratedRegex) | - | Regex | Functional pattern `[fn](a, b, c[, d])` with comma/space/slash separators; hex pattern of 3, 6 or 8 digits. |
| `TryParse` | `text` (string?), `color` (out Color) | bool | Blank is false. Hex first, then functional (hsl\* via `FromHsl`, otherwise rgb with channel clamping and optional alpha), then Avalonia named-colour parsing. |
| `ToHex` | `c` (Color) | string | "#RRGGBB" when opaque else "#AARRGGBB". |
| `ToRgb` | `c` (Color) | string | "rgb(r, g, b)". |
| `ToHsl` | `c` (Color) | string | "hsl(h, s%, l%)" with rounded integers, invariant culture. |
| `FromHsl` | `h`, `s`, `l`, `alpha` (double) | Color | Hue wrapped to 0-360, s and l clamped 0..1, standard HSL to RGB conversion. |
| `ToHslComponents` | `c` (Color) | (double H, S, L) | Standard RGB to HSL (grey gives h=s=0). |
| `Hue` | `p`, `q`, `t` (double) | double | HSL helper for one channel. |
| `Number` | `s` (string) | double | Invariant `double.Parse` after trimming a trailing %. |
| `Fraction` | `s` (string) | double | Value / 100 when it ends with % or is above 1, else as is. |
| `Alpha` | `s` (string) | double | Like Fraction, clamped 0..1. |
| `Channel` | `s` (string) | byte | Percent scaled to 255 or raw number, clamped. |
| `ToByte` | `v` (double) | byte | Round and clamp 0..255. |

### ContentImageStore.cs

`Services/ContentImageStore.cs` · 274 lines

Content-addressed store for step and template images under an Assets subfolder (for example `TestSuites/images`). Images are decoded with SkiaSharp, scaled down so the long side is at most `maxPixels` (default 1600), re-encoded as PNG and named by the first 32 hex characters of the SHA-256 of the PNG bytes, so a picture is stored once. Files are written via a unique `.tmp` then moved, and never overwritten; re-adding an existing picture only touches its mtime. A start-up sweep deletes unreferenced PNGs older than a cut-off. Instance per subfolder; no static state.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ContentImageStore` (class) | `assetSubfolder` (string), `maxPixels` (int=1600) | - | Constructor validates a relative folder without ".." or "." segments (ArgumentException) and maxPixels >= 1; resolves the full folder under `GlobalConfig.assetsRoot`. |
| `MaxSourceBytes` | - | const int | 20 MB source limit. |
| `AddAsync` | `sourceBytes` (byte[]), `ct` | Task<string?> | Null for empty/over-limit input; otherwise on the thread pool decodes, scales and encodes PNG (null if undecodable) and writes it; returns the stored path `<subfolder>/<hash>.png`. Cancellation throws OperationCanceledException. |
| `AddStoredAsync` | `pngBytes` (byte[]), `ct` | Task<string?> | Accepts already stored-format PNG bytes (e.g. from an imported file); null unless they decode completely as PNG; writes unscaled. |
| `Resolve` | `storedPath` (string?) | string? | Full file path, or null for blank, rooted/drive paths, paths outside the subfolder, ".." escapes or a missing file; IO errors give null. |
| `Exists` | `storedPath` (string?) | bool | Resolve is not null. |
| `ReadBytes` | `storedPath` (string?) | byte[]? | File bytes or null when missing/unreadable. |
| `Sweep` | `referenced` (IReadOnlySet<string>), `olderThan` (DateTime) | int - files deleted | Deletes `*.png` files in the folder that are not in the referenced set (case-insensitive, normalised) and whose UTC mtime is older than the cut-off; undeletable files are left. |
| `IsDecodablePng` | `bytes` (byte[]) | bool | SKCodec says PNG and a full-size decode succeeds. |
| `DecodeUpright` | `codec` (SKCodec) | SKBitmap? | Decodes and turns the bitmap as the EXIF `EncodedOrigin` says (mirror/rotate cases 2-8), so phone photos are stored upright (A14-13). |
| `DecodeScaleAndEncode` | `source` (byte[]) | byte[]? | `SKCodec` + `DecodeUpright`, resize with linear/mipmap sampling when over maxPixels, PNG encode at quality 100; null on failure. |
| `Write` | `png` (byte[]) | string? | Computes the name, returns the stored path (touching the mtime) if the file exists, else writes temp + move (tolerating a concurrent writer) and deletes the temp; null on IO failure. |

### CrashHandler.cs

`Services/CrashHandler.cs` · 256 lines

Last-resort error handling, installed only in the desktop app. Logs unhandled AppDomain, unobserved-task and UI-thread exceptions, saves the open test as a draft through a registered callback (`RegisterDraftSaver`, set by the testing dialog), and shows a small plain-code error window instead of closing; more than 5 UI errors in 10 s lets the app close. Static state (`Gate` lock, draft owner/saver, burst counters, a showing-message flag) is touched mainly on the UI thread.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `RegisterDraftSaver` | `owner` (object), `save` (Func<string?>) | void | Under lock stores the owner and saver (replacing any previous). |
| `UnregisterDraftSaver` | `owner` (object) | void | Clears the saver only when owner is the registered one (reference equality). |
| `HasDraftSaver` | - | bool | True when a saver is registered. |
| `Install` | - | void | Once only: hooks `AppDomain.UnhandledException` (log, save draft), `TaskScheduler.UnobservedTaskException` (log, mark observed) and `Dispatcher.UIThread.UnhandledException`. |
| `OnUiThreadException` | `sender`, `e` (DispatcherUnhandledExceptionEventArgs) | void | Logs, saves the draft, updates the 10-second burst counter; over the limit it logs and leaves the exception unhandled; otherwise sets Handled and shows the message. |
| `TrySaveDraft` | - | string? | Runs the saver outside the lock; logs on success, swallows and logs exceptions; returns the saved description or null. |
| `MessageFor` | `error` (Exception), `savedDraft` (string?) | string | User text: advice, optional draft note, log file path and "Type: message". |
| `ShowMessage` | `error`, `savedDraft` | void | Suppressed while a message window is open; builds the window and shows it as a dialog of the main window when visible, else plainly; failures are logged. |
| `AppResource` | `key` (string) | object? | Theme resource lookup for the active variant, or null. |
| `CreateMessageWindow` | `message` (string), `owner` (Window?), `resource` (Func<string,object?>) | Window | Builds a plain (non-ShadUI) window with a selectable text block, "Open Log Folder" and "Continue" buttons, theme tokens with hard-coded fallbacks (lookup exceptions tolerated), UI scale applied through a LayoutTransformControl; the log button calls `LauncherService.OpenFolderAsync`. |
| `Token<T>` (local function) | `key` (string), `fallback` (T) | T | Reads a resource and returns it when it is of type T, else the fallback; exceptions give the fallback. |
| `LoadIcon` | `owner` (Window?) | WindowIcon? | Owner's icon, else the app's .ico asset, else null (logged). |
| Event handlers | - | - | `close.Click` closes the window; `openLogs.Click` opens the log folder; `window.Closed` clears the showing flag. |

### CsvWriter.cs

`Services/CsvWriter.cs` · 60 lines

Builds CSV text for exports: quotes fields containing comma, quote or newline, and defuses spreadsheet formula injection by prefixing an apostrophe to text starting with `=`, `+`, `-`, `@`, tab or CR unless the whole field parses as an invariant number. Also holds the two export layouts (unit list and completed results). Used by `ExportService`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Build` | `headers` (IEnumerable<string>), `rows` (IEnumerable<IEnumerable<string?>>) | string | Header line then one line per row, each field passed through `Field`, lines ended with `Environment.NewLine`. |
| `Field` | `value` (string?) | string | Null becomes empty; apostrophe-prefix for formula-like non-numeric text; quotes and doubles quotes when needed. |
| `Number` | `value` (double?), `decimals` (int=4) | string | Invariant fixed-point text or empty. |
| `UnitList` | `units` (IEnumerable<Units>) | string | Columns Site ID, Unit ID, Modality, Make, Model, Serial, Room, Local ID, Last tested (yyyy-MM-dd), Status, interval months. Caller must pass only permitted units. |
| `Results` | `unitIds` (IReadOnlyCollection<int>?) | string | Reads `TestManager.GetResults(unitIds)` (null = all) and writes one row per result with value and limits at the result's own decimals. |

### CtShieldingCalculator.cs

`Services/CtShieldingCalculator.cs` · 161 lines

NCRP 147 CT shielding by the DLP method for one barrier: computes weekly secondary kerma at 1 m from head/body workload, DLP and a contrast allowance, spreads it over one or several isocentre shares by inverse square, derives transmission B = P/(T*K0) and a thickness from the CT-scatter Archer fit for lead and concrete (other materials fall back to the Table A.1 primary-beam fit with a warning). Returns a `BarrierResult` with a step-by-step text. Pure function; reads constants from `NcrpCtData`/`NcrpTableA1`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `CtBarrierInputs` (record struct) | HeadProceduresPerWeek, BodyProceduresPerWeek, HeadDlp, BodyDlp, ContrastRepeatPercent (double?), Kvp (int?), Material (string?), Distance, Occupancy, DesignGoal (double?), IsPrimary (bool), Sources (IReadOnlyList<SourceShare>?) | - | Inputs for one CT barrier. |
| `UsedFit` (private record struct) | Alpha, Beta, Gamma (double), Source (string), Fallback (bool) | - | The Archer coefficients chosen and where they came from. |
| `FitFor` | `kvp` (int), `material` (string) | UsedFit? | CT-scatter fit if present, else Table A.1 fit flagged as fallback, else null. |
| `WeeklyKermaAt1m` | `headN`, `bodyN`, `headDlp`, `bodyDlp`, `contrastPercent` (double?) | double? (mGy/wk) | Null when no workload or a DLP is missing for a used region; else (N_head*kappa_head*DLP + N_body*1.2*kappa_body*DLP) times the contrast factor. Used for display and the report. |
| `Calculate` | `i` (CtBarrierInputs) | BarrierResult | Validates inputs in order (workload, DLPs, kVp 120/140, occupancy, design goal, material, distance or sources with positive distances, fit) returning a failed result with a message; computes K1/wk, K(0) (single distance or sum of share*K1/d^2), B, thickness via `ArcherCalculator.Thickness`, a lead equivalent for non-lead materials, warnings (fallback fit, primary flag ignored); result thickness is clamped at 0. |
| `Fail` (local function) | `problem` (string) | BarrierResult | Failed result carrying the message in both text fields. |

### DatabaseEncryption.cs

`Services/DatabaseEncryption.cs` · 372 lines

Encryption of the database file (D148, 2.19.0), SQLite3 Multiple Ciphers in the SQLCipher 4 format. At start `Prepare` finds or makes this computer's device key, upgrades a plain database once and sets `GlobalConfig.databaseKey`. Keeps `database-encryption.json` in the data folder (installation id, whether the recovery key was saved; no secrets). Declares the enum `DatabaseLockState` (`Ready`, `Locked`, ...).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DatabaseEncryption.Prepare` | `store` (IDeviceSecrets), `now` | `DatabaseLockState` | New installation: makes a key, stores it, creates an encrypted database. Plain database: copies it to `Backups/Before encryption/`, encrypts a `.encrypting` copy, checks table row counts, swaps it in. Encrypted: reads the stored key; `Locked` when none opens the file |
| `DatabaseEncryption.IsLocked`, `IsEncrypted` | - | `bool` | The page to show (Unlock Database or sign-in); the database file is encrypted |
| `DatabaseEncryption.Unlock` | `recoveryKey` (string?) | `string?` | Parses the key, checks it opens the database, stores it as this computer's device key, raises `Unlocked`; returns the problem text or null |
| `DatabaseEncryption.Unlocked` (event) | - | - | `MainViewModel` goes to sign-in |
| `DatabaseEncryption.RecoveryKeyNeedsSaving`, `MarkRecoveryKeySaved` | - | `bool` / void | True until an administrator has ticked "saved" (kept in the JSON file) |
| `DatabaseEncryption.CurrentRecoveryKey` | - | `string` | The device key as a recovery key |
| `DatabaseEncryption.IsPlainFile`, `CanOpen` | `path`; `path`, `key` | `bool` | Plain SQLite header; the file opens with that key (null = plain) |
| `DatabaseEncryption.EncryptCopy` | `source`, `sourceKey`, `target`, `key` | void | Copies a database into a new file under `key` with the backup API, then checks the target opens |
| `DatabaseEncryption.EncryptPlainBackups` | - | `int` | Encrypts plain backups from before 2.19.0 once, in the background, keeping their dates |
| `DatabaseEncryption.PruneBeforeEncryptionCopies` | `now` | `int` | Deletes before-encryption copies older than `BeforeEncryptionKeep` (7 days) |
| `BeforeEncryptionFolder`, `BeforeEncryptionKeep` | - | `string` / `TimeSpan` | `Backups/Before encryption`; 7 days. Not listed with the backups |
| `TableCounts`, `EncryptInPlace`, `NewKey`, `Use`, `LoadState`, `SaveState`, `DeleteLeftover`, `ResetForTests` | - | private / internal | Helpers for the upgrade and the state file |

### DemoDataService.cs

`Services/DemoDataService.cs` · 438 lines

Main part of the partial static class that adds and removes made-up "demonstration data": the fleet of `DemoDataService.Fleet.cs` (five facilities, about 206 units with photos and reference models), each unit with one to three years of instrument-stamped tests (on a practice suite from a demonstration reading case, `DemoDataService.Practice.cs`; otherwise from the suite sample settings), and synthetic CT/MR image series saved through the real `SeriesSaver`. Everything is marked (serial prefix `DEMO-`, `[Demonstration data]` note marker) so `Remove` can delete exactly what was created. Called by `AdminViewModel.DemoData` on a thread-pool thread; both entry points require `ClientAccess.EnsureCanEdit`. Randomness is seeded (default 20261106) so a run is reproducible; the newer-feature records use a separate stream (seed+1) so tests/images do not change. Tables touched include ReferenceModels, Units, TestSessions/results, TestIssues, image series tables, plus those of the Records and Shielding parts.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DemoDataResult` (record) | Units, Sessions, ReferenceModels (int), Message (string), ImageSeries (int=0), Extras (DemoDataExtras?) | - | Counts and user message of an add/remove. |
| Constants and statics | - | - | `SerialPrefix`, `Marker`, `MainSite`, `SecondSite`, `DemoPhysicist`, scan-setting names, `ImageTempRoot` (temp folder under the OS temp path), `CtImageUnits`, `MrImageUnit`, `DriftUnit`, `ArtifactUnit`. `MainSite` is Cedar Ridge Regional Medical Center, `SecondSite` Summit Outpatient Imaging. |
| `IsInstalled` | - | bool | True when any Units row has a SerialNumber starting `DEMO-`. |
| `Add` | `today` (DateTime? default today), `seed` (int), `includeImages` (bool) | DemoDataResult | `ClientAccess.EnsureAdministrator(AdministratorRefusal)`; resolves sites by trimmed case-insensitive name and adds the missing facilities the fleet uses (`EnsureFacilities`); `EnsureReferenceModels`; `EnsureInstruments`; for each fleet unit not already present adds it (manufacture date and photo from its serial), generates history (`AddHistory`, random stream seeded from the serial) and optionally images (`AddImages`); removes the empty temp folder; for newly added units adds signatures/follow-ups/retests, QC, shielding, dose reports; always adds contacts and calendar tasks; finally `DatabaseSchema.LinkUnitsToReferenceModels()`. Returns the counts and message ("already there" when no unit was added). |
| `Remove` | - | DemoDataResult | `ClientAccess.EnsureAdministrator(AdministratorRefusal)`; finds units with the DEMO- serial prefix, un-signs the demo-signed records (`PrepareDemoRecordsForUnitRemoval`, throws InvalidOperationException if other signed records exist), deletes follow-ups/QC/dose reports/contacts/calendar tasks (`RemoveUnitRecords`), counts sessions and deletes each unit, unlinks and deletes marked reference models, then blanks the reference-model fields it filled (`ClearFilledFields`), removes (or retires if still used) marked instruments, deletes the empty demonstration facilities (`RemoveDemoSites`) and the unused photos (`RemoveDemoPhotos`). Not wrapped in one transaction. |
| `AddImages` | `unit` (Units), `serial` (string) | int - series saved | Only for the CT and MR image units. Per session (oldest first) saves two series (CT: ACR abdomen and Daily water; MR: T1 and T2), the first session's as baselines; DEMO-CT-401's last series drifts +6 HU; DEMO-CT-402 additionally gets a ring-artifact series linked to its first follow-up. |
| `SaveSeries` | `unitId`, `kind`, `scanSetting`, `baseline`, `sessionId`, `issueId`, `description`, `date`, `write` (Action<string> that writes DICOM into a folder) | int - 1 if saved else 0 | Writes the synthetic series to a unique temp folder, scans it with `DicomSeriesLoader`, saves it with `SeriesSaver.SaveAsync` (anonymised) on the thread pool and blocks for it; IO, argument, invalid-operation, DICOM, unauthorised and SQLite errors are logged and give 0; the temp folder is always deleted. |
| `DeleteFolderIfEmpty` / `DeleteFolder` | `folder` (string) | void | Non-recursive / recursive delete swallowing IO and access errors. |
| `AddHistory` | `d` (FleetUnit), `unit` (Units), `random` (Random), `today` (DateTime), `instruments` (name to TestInstrument) | int - sessions saved | Resolves the unit's suite via `ReleaseManager.ResolveFor`; picks the cleanest reading cases (`CasesFor`, `Baselines`); for 1-3 years (original units 3) creates an acceptance test (when fewer than 3) then annual surveys through this year, filled by `FillPractice` (a practice suite) or `MakeInputs` + `FillResults` with a per-test unit bias and an age drift, complete (about 6 % of the latest left as Draft) and stamped with `InstrumentsFor`; overdue/due-soon units skip or shift this year's test (the skip happens after the random draws so other units are unchanged). |
| `FillResults` | `results` (IEnumerable<TestResult>), `resolved` (ResolvedSuite), `inputs` and `otherInputs` (test id to readings), `unitAttributes` (string?), `modality` (string?) | void | Adds demo page-table readings (`PageDemoData.Fill`) to the inputs of the tests that read each page, evaluates the whole suite through `SuiteTestEvaluator.EvaluateSuite` (dependency order, unit attributes, left-out tests, pages) and writes readings, stored value, status, limits and a failure note onto each matching result. Mutates the `inputs` dictionaries. |
| `MakeInputs` | `test` (SuiteTest), `random` (Random), `offset` (double) | Dictionary<string,string?> | Checklist tests get pass/fail items (2.5 % fail); otherwise per input one reading (or fixed/open number of readings, `OpenReadingSamples` = 3) around the nominal using the test's `sample` style (linearity, repeat, absolute or relative bias/spread), rounded to four significant figures and formatted invariant. |
| `Round` | `value` (double) | double | Rounds to four significant figures (clamped 0-6 decimals). |
| `Gaussian` | `random` (Random) | double | Box-Muller normal variate clamped to +/-3. |
| `Same` | `a`, `b` (string?) | bool | Trimmed, case-insensitive equality. |

### DemoDataService.Fleet.cs

`Services/DemoDataService.Fleet.cs` · 525 lines

The demonstration fleet: five facilities, the makes and models (`DemoSpec`: unit type, catalogue make and model, photo set and variants, the reading cases its readings and capability fields come from, other reference values), the 17 original units and the per-facility lines that generate the rest (serials `DEMO-<facility>-<type><nn>`), the photos (embedded `DemoData/photos/*.jpg`, drawn by `DemoData/make-photos.py`), and the reference models.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FullFleet` (internal static bool) | - | - | True in the app; the test run sets it false so Add makes only the original 17 units. |
| `Facilities`, `DemoFacility` | - | - | The five facilities: name, organisation, address, city, state, ZIP, shortcode, serial code, photo file. |
| `Specs`, `DemoSpec`, `FleetUnit` | - | - | About 85 makes and models and one unit record (site, serial, spec, room, department, local id, quality, interval, original). |
| `Fleet` | `full` (bool) | IReadOnlyList<FleetUnit> | The original units, then (full) every facility's lines numbered per facility and unit type. Deterministic. |
| `EnsureFacilities` | `siteIds` (name to id, updated), `needed` (site names) | int | Adds the missing facilities the fleet uses, with their photo; an existing site of the same name is used as it is. |
| `DemoSites`, `RemoveDemoSites` | - | list / int | Sites with a facility's name and demonstration address; deletes those with no units or dose reports. |
| `PhotoFileFor` | `unit` (FleetUnit) | string | `unit-<photo>-<variant>.jpg`, the variant chosen by `StableHash` of the serial. |
| `CopyPhoto` | `file`, `assetFolder` | string? (stored path) | Copies the embedded photo into `<assetFolder>/Demo` once (temp file then move); null and a warning when it can't be written. |
| `RemoveDemoPhotos` | - | void | Deletes the Demo-folder photos no unit or site shows, then the empty folders. |
| `EnsureReferenceModels` | `specs`, out `created` | spec key to model id | Reuses a model of the same group, make and model and fills only its blank `CapabilityValues` (recorded in AppSettings `DemoDataFilledReferenceFields`); creates the missing ones, marked. |
| `CapabilityValues` | `spec` | list | The first reading case's unit fields (made-up ACR MRAP / USAP numbers and phantom serial) plus the spec's extra values. |
| `ClearFilledFields` | - | void | Blanks each recorded field still holding the demonstration value, then removes the record. |
| `StableHash` | `text` | uint | FNV-1a, the same in every run. |

### DemoDataService.Practice.cs

`Services/DemoDataService.Practice.cs` · 324 lines

Readings for the practice suites: each demonstration test starts from a demonstration reading case (embedded `DemoData/demo-readings.json`, built by `DemoData/build-readings.py` from the practice golden fixtures).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FailShare` | - | - | 0.1: the share of practice-suite tests made to fail. |
| `ReadingCase`, `DemoReadings` | - | - | One case (suite, modality, make, model, unit fields, page cells and table columns, Not performed ids) and the lazily loaded set. |
| `CasesFor` | `spec`, `resolved`, `snapshot`, `unitType` | list | The spec's cases whose pages the resolved suite has, those agreeing with the unit attribute snapshot first; empty when the suite is not a practice suite. |
| `Baselines`, `CaseBaseline` | cases, `resolved`, `snapshot`, `unitType` | list | Each case evaluated unchanged: its Incomplete and failing test ids, fewest problems first. |
| `FillPractice` | `session`, `resolved`, `baseline`, `unitType`, `random`, `fail` | void | Up to 12 attempts: readings moved (`Vary`, 0.6 % then 0.2 %), `Spike` (one reading 30-45 % off) when it should fail and the case has no failure of its own, `AnswerChoices`, `Evaluate`; accepts a clean result with the wanted pass/fail, else falls back to the case's own readings. Tests the case lacks (and, for a passing test, fails) are marked Not performed. Writes page keys, checklist answers, `:markedNotPerformed`, value, status, limits and a session comment. |
| `Evaluate` | `resolved`, page entries, answers, marked, unit attributes | test id to SuiteTestResult | `SuiteTestEvaluator.EvaluateSuite` with page slots, as the testing dialog does (also used by the fleet tests). |
| `Measurements`, `IsMeasurement`, `Vary`, `Spike`, `Scaled` | - | - | A measurement is a reading-column or reading-cell number with decimals or of 1000 and more (settings and phantom scores stay); scaled values keep their decimals. |
| `AnswerChoices` | `suite`, entries | void | Answers empty Pass/Fail-style choice cells with Pass / Yes / OK (as the practice harness's sample answers). |

### DemoDataService.Records.cs

`Services/DemoDataService.Records.cs` · 605 lines

Second part of `DemoDataService`: the demonstration records of the newer features. Declares `DemoDataExtras` (counts of what was added plus a `Summary` text) and generates test instruments (with calibration dates and a retired old meter), the instruments each demo test used, signatures, follow-up severity/resolution, retests, daily/weekly QC checks and records, six dosimetry reports, site contacts, calendar-board tasks, and the removal helpers for all of them. Marked records use `Marker` or the `DEMO-` MRN prefix.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DemoDataExtras` (record) | Instruments, SignedTests, ResolvedFollowUps, Retests, QcChecks, QcRecords, DoseReports, ShieldingDesigns, Verifications, Contacts, CalendarTasks (int) | - | Counts; `None` is all zero; `Summary` builds "n instruments, n signed tests, ..." (singular/plural, omits zeros and QcChecks). |
| `DemoInstrument` (private record) + `DemoInstruments` | name, category, make, model, serial, months since calibration, years valid, retired flag, check-source/survey-meter fields | - | The 11 instruments (multi-meter, retired old meter, electrometer, pencil chamber, expired spare chamber, survey meter due in 3 weeks, Cs-137 check source, four phantoms, thermometer). |
| `EnsureInstruments` | `today` (DateTime), `byName` (out Dictionary<string,TestInstrument>) | int - instruments added | Loads marked instruments, then saves each missing demo instrument with calibration date/due, certificate number and marker note. |
| `DemoInstrumentsInDatabase` | - | List<TestInstrument> | Instruments (including retired) whose notes contain the marker. |
| `InstrumentsFor` | `modality`, `testDate`, `today`, `instruments` | List<SessionInstrument> | Picks the instrument set for the modality (CT, MRI, US, NM, mammography, else meter), using the retired meter for tests over three years old; the recorded calibration-due date is the first anniversary after the test date. |
| `AddSignaturesAndFollowUps` | `units`, `random`, `today`, `instruments` | (Signed, Resolved, Retests) | Per unit: re-dates follow-ups from their test date (SQL UPDATE), gives each a random severity/responsible party/notified date, resolves all but the latest test's; for up to two units (not CT image units) whose latest test failed creates a retest and resolves its follow-ups; signs every completed test except, for every third unit, the latest. DEMO-CT-402's follow-ups are untouched. |
| `AddRetest` | `unit`, `latestSummary` (TestSession), `random`, `today`, `instruments` | TestSession? | Rebuilds a retest of the latest test's failed items on its stamped suite version two weeks later, re-measuring (up to 30 attempts) until nothing fails, saves it complete with instruments and links it to the original (`TestIssues.LinkRetest`). Null when the session/version/retest cannot be built or no results. |
| `AddQc` | `units`, `random`, `today` | (Checks, Records) | For the QC units adds the modality's standard checks and about six weeks of daily (weekdays, 4 % missed, last 3 days skipped for lapsed units) or weekly records. |
| `RecordQc` | `checkId` (int), `check` (QcCheck), `day` (DateTime), `random` | int (always 1) | Generates a value with `QcValue` and records it for "Demo Technologist". |
| `QcValue` | `name` (string), `random` | (double Value, string? Note) | Plausible reading chosen by keywords in the check name; 2.5 % are out of limits with a note. |
| `DemoDose` + `DemoDoses` | serial, exam type, method, days ago, patient, age, inputs, notes | - | Definitions of six dose reports. |
| `AddDoseReports` | `siteId` (int), `unitIds` (serial to id), `today` | int | Skips entirely when a DEMO- MRN report exists; otherwise runs `DoseWorksheet.Calculate` for each definition and saves a `DoseReport` with MRN `DEMO-100n`. |
| `DemoContacts` + `AddContacts` | `siteIds` | int | Adds two marked contacts per existing site once; the first is primary only if the site had none. |
| `AddCalendarTasks` | `today` (DateTime) | int | Needs a signed-in user and no existing marked tasks; saves seven tasks across board column kinds (dated/undated, unit-linked, one moved to Done afterwards) via `CalendarTaskRepository`. |
| `DemoCalendarTaskIds` | - | List<int> | IDs of tasks whose description contains the marker (empty if the table does not exist). |
| `PrepareDemoRecordsForUnitRemoval` | `unitIds` (IReadOnlyCollection<int>) | void | In one transaction: throws InvalidOperationException if any signed test or verification on those units was not signed by the demo identity; otherwise clears the demo signatures (tests, and verifications of marked designs, status set back to Complete) so the units can be deleted. |
| `NextWeekday` | `day` (DateTime) | DateTime | Date moved forward past Saturday/Sunday. |
| `RemoveUnitRecords` | `unitIds` | void | Deletes TestIssues, QcRecords and QcChecks of those units, then DEMO- dose reports, marked contacts and marked calendar tasks (with attachments). |
| `RemoveDemoInstruments` | - | int | Deletes each marked instrument with no usage, otherwise marks it retired; returns how many were handled. |
| `TableExists` | `name` (string) | bool | sqlite_master lookup. |
| `Pick<T>` | `random`, `items` | T | Random element. |
| `IndexOf` | `units`, `unit` | int | Reference-equality index in the list. |
| Constants/statics | - | - | `DoseMrnPrefix`, `DemoCredentials`, `DemoTechnologist`, `OverdueUnits`, `DueSoonUnit`, `QcUnits`, `QcLapsedUnits`, `FixDescriptions`, instrument-name constants. |

### DemoDataService.Shielding.cs

`Services/DemoDataService.Shielding.cs` · 280 lines

Third part of `DemoDataService`: builds three drawn demonstration shielding designs (radiographic room for DEMO-XR-101, CT room for DEMO-CT-401, nuclear-medicine room for DEMO-NM-801) with zones, walls and sources in a `FloorplanModel`, works out every barrier with the same calculators as the design editor, specifies the next standard lead sheet at or above the requirement, and saves the design with its floorplan JSON. Also builds two check-source verifications (Room 101 complete and signed with a failing west wall that opens a follow-up; CT room a draft with two barriers surveyed).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BarrierCalculation` (private delegate) | plan, wall, zone?, distance? | BarrierResult | Per-method barrier calculation callback. |
| `AddShielding` | `units`, `random`, `today`, `instruments` | (Designs, Verifications) | For each of the three room units that was just added creates the design; adds verifications for the rad room (40 days ago, complete) and CT room (3 days ago, draft) when the check source and survey meter instruments exist. |
| `AddRadRoom` / `AddCtRoom` / `AddNmRoom` | `unitId` (int), `today` | ShieldingDesign? | Build the floorplan (zones with occupancy/colour, walls with Lead material, sources) and a `ShieldingDesign` (name, revision, status, method, workload/DLP/NM inputs, back-dated CreatedDate) and call `SaveDesign` with the radiographic Archer, CT DLP or NM TG-108 calculator respectively. |
| `SaveDesign` | `design`, `plan` (FloorplanModel), `calculate` (BarrierCalculation) | ShieldingDesign? | For every wall: adjacent zone and distance from the plan, calculation, thickness text of the first standard lead sheet >= requirement (1.2 mm when unknown, 1/4 in when none is thick enough) written to the wall and to a new `ShieldingBarrier`; stores `plan.ToJson()`, adds the design via `ShieldingManager` and re-reads it. |
| `Zone` / `Wall` | plan and geometry/attribute arguments | void | Add a `FloorplanZone` / `FloorplanWall` (ids `demo-w<n>`, Lead, secondary unless primary with use factor 0.25) to the plan. |
| `AddVerification` | `unitId`, `design`, `source`, `meter` (TestInstrument), `date`, `random`, `complete` (bool) | int (always 1) | Builds a check-source `ShieldingVerification` (background 0.12) with inspection items per barrier (west wall penetrations fail) and two survey points per barrier whose readings come from the expected open reading, the specified lead and noise (the failing wall's second point is 45 % thick); runs `ShieldingVerificationCalculator.Evaluate`; when complete sets Complete, saves, signs two days later and dates/assigns the follow-ups it opened; otherwise saves a draft covering the first two barriers. |
| `Initial` | `name` (string?) | string | First letter upper-cased ("P" when blank), used in point labels. |
| Constants/statics | - | - | `RadRoomUnit`, `CtRoomUnit`, `NmRoomUnit`, `FailingWallName`, `LeadSheets`. |

### DesignEnergy.cs

`Services/DesignEnergy.cs` · 100 lines

The design energy of a verification barrier (WP-01c, D125): the energy data its shielding design was calculated with, at which a lead-equivalent specification of a non-lead barrier holds. Also the `VerificationEnergy.FromFits` factory (a partial of the class in `ShieldingVerificationCalculator.cs`). Used by the verification calculator, the survey planner, the void threshold and the verification editor.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `VerificationEnergy.FromFits` (internal) | `label` (string), `note` (string?), `fit` (material → α, β, γ, source or null) | VerificationEnergy | An energy given by one Archer fit per material |
| `DesignEnergy.For` | `design` (ShieldingDesign?), `barrier` (ShieldingVerificationBarrier) | IReadOnlyList<VerificationEnergy> - empty when not known | Radiographic: Table A.1 at exactly `BeamKvp` (no snapping or fallback), else the workload-distribution fit (primary or secondary by the design barrier's type), as `ArcherCalculator.GetFit`; CT: at 120 or 140 kVp only, the CT-scatter fit, else Table A.1 (as `CtShieldingCalculator`); NM: one energy per radionuclide of the barrier's included source locations with activity, patients per week and time at the location above 0; outside design, no design or missing inputs: empty |
| `DesignEnergy.TableA1` / `Distribution` / `Ct` / `Nuclear` (private) | design, barrier / kVp | VerificationEnergy? / VerificationEnergy / list | The three method branches; an NM nuclide without data makes the list empty |

### DocumentReaders.cs

`Services/DocumentReaders.cs` · 635 lines

Everything the document viewer and the shielding drawing importer need to read files: file-kind detection, PDF rendering through PDFium (Docnet.Core), and a dependency-free .docx reader (zip of XML parts) that produces a simple block model (paragraphs with runs, pictures, tables). Declares `DocumentKind`, `DocumentTypes`, `RenderedPage`, `PdfRenderer`, `PdfDrawingImporter`, the Doc* records, `DocxDocument`, `DocxReader` and a private `Numbering` helper. PDFium is not thread-safe, so every native call goes through the shared lock `PdfRenderer.Gate`. Used by `DocumentViewerViewModel` and `DrawingImportViewModel`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DocumentKind` (enum) | - | - | Pdf, Word, Image, Text, Unsupported. |
| `DocumentTypes.KindOf` | `path` (string?) | DocumentKind | By extension: .pdf; .docx/.docm; image set (.png .jpg .jpeg .bmp .gif .webp .ico); text set (.txt .md .csv .log .json .xml .ini .cfg); else Unsupported. |
| `DocumentTypes.Describe` | `kind` (DocumentKind) | string | Display name such as "PDF document". |
| `DocumentTypes.UnsupportedReason` | `path` (string?) | string | Sentence for the viewer: special texts for .doc, .tif/.tiff and no extension, else "<ext> files can't be shown here." |
| `RenderedPage` (record) | Bgra (byte[]), Width, Height (int) | - | A rendered page, BGRA on white. |
| `PdfRenderer` (class, IDisposable) | `path` (string) | - | Constructor opens the PDF under the lock with page dimensions 1700 x 2200 and reads the page count. |
| `PdfRenderer.PageCount` | - | int | Number of pages. |
| `PdfRenderer.RenderPage` | `index` (int, 0-based) | RenderedPage | Throws ArgumentOutOfRangeException outside range; under the lock gets the page image and size, then flattens transparency onto white. |
| `PdfRenderer.FlattenOntoWhite` | `bgra` (byte[]) | void | In place: blends every non-opaque pixel with white and sets alpha 255. |
| `PdfRenderer.Dispose` | - | void | Disposes the reader under the lock. |
| `PdfDrawingImporter.PageCount` | `pdf` (byte[]) | int | Opens the PDF bytes at scale 1.0 under the lock and returns the page count. |
| `PdfDrawingImporter.ScaleFor` | `widthPoints`, `heightPoints` (double), `dpi` (double=200), `maxLongSide` (int=6000) | double | Pixels per PDF point: dpi/72, reduced so the long side stays within maxLongSide. |
| `PdfDrawingImporter.RenderPage` | `pdf` (byte[]), `index` (int), `dpi`, `maxLongSide` | RenderedPage | Under the lock: probes the page size at scale 1.0 (ArgumentOutOfRangeException for a bad index), reopens the PDF at the computed scale, renders the page and flattens onto white. |
| `DocAlignment` (enum) | - | - | Left, Center, Right, Justify. |
| `DocRun` (record) | Text, Bold, Italic, Underline, Strike, SizePt, Color ("#rrggbb"), Superscript, Subscript | - | A stretch of text with one formatting. |
| `DocBlock` / `DocParagraph` / `DocImage` / `DocTable` (records) | paragraph: Runs, HeadingLevel, IsTitle, ListMarker, ListLevel, Alignment; image: Data; table: Rows of cells of blocks | - | Block model; `DocParagraph.Text` concatenates the runs. |
| `DocxDocument` (record) | Blocks | - | Computed `Paragraphs`, `ImageCount`, `TableCount`, `PlainText` (paragraph texts joined with newlines) over `Flatten`, which yields blocks and recurses into table cells. |
| `DocxReader.Read(string)` | `path` (string) | DocxDocument | Opens the file and calls the stream overload. |
| `DocxReader.Read(Stream)` | `stream` (Stream) | DocxDocument | Opens the zip (InvalidDataException with a friendly message if not a zip), finds the main part, loads styles, numbering and relationships and reads the body blocks; throws InvalidDataException if the part or body is missing. Leaves the stream open. |
| `Context` (private record) | Zip, MainPath, Styles, Numbering, Relationships | - | Shared lookups while reading. |
| `ReadBlocks` | `container` (XElement), `context`, `blocks` (List<DocBlock>) | void | Handles w:p, w:tbl, and w:sdt/w:customXml wrappers (recursing). |
| `ReadTable` | `table` (XElement), `context` | DocTable | Rows and cells recursively; empty rows dropped. |
| `ReadParagraph` | `paragraph`, `context`, `blocks` | void | Resolves style name (Title, Heading n, outline level), list marker via `Numbering.Next`, runs and alignment; adds the paragraph and then any pictures found in it as separate blocks. |
| `HeadingLevel` | `styleName` (string) | int | 1-9 for "Heading n" (spaces ignored), else 0. |
| `Alignment` | `jc` (string?) | DocAlignment | Maps w:jc values. |
| `ReadInline` | `parent`, `context`, `runs`, `images` | void | Reads runs inside hyperlinks, insertions, smart tags, simple fields, custom XML, moves, sdt content; deleted text is skipped. |
| `ReadRun` | `run`, `context`, `runs`, `images` | void | Run formatting (bold, italic, underline, strike, size from half-points, colour, super/subscript) and text, tabs, line breaks, no-break hyphens; drawings/pictures/objects become `DocImage`s or the text "[picture]" when unresolved. |
| `Merge` | `runs` (List<DocRun>) | List<DocRun> | Joins adjacent runs with identical formatting. |
| `Picture` | `context`, `relationshipId` (string) | DocImage? | Reads a png/jpg/gif/bmp zip entry through the relationship; null when missing or another type. |
| `On` / `Val` | element | bool / string? | On/off property test (val 0/false/off/none means off) and the w:val attribute. |
| `LoadXml` | `entry` (ZipArchiveEntry) | XDocument | Parses an XML part. |
| `MainDocumentPath` | `zip` | string | Target of the officeDocument relationship in `_rels/.rels`, default `word/document.xml`. |
| `LoadRelationships` | `zip`, `mainPath` | Dictionary<string,string> | Id to target of the main part's non-external relationships. |
| `ResolvePart` | `mainPath`, `target` (string) | string | Relationship target as a zip entry path (handles absolute, ".." and "."). |
| `LoadStyles` | `zip` | Dictionary<string,string> | Style id to style name from styles.xml. |
| `LoadNumbering` | `zip` | Numbering | Parses numbering.xml or an empty numbering. |
| `Numbering` (private class) | `numbering` (XDocument?) | - | Constructor maps each num id to its abstract numbering's levels (format, text, start). |
| `Numbering.Next` | `numId` (string), `level` (int) | string | Increments the counter for the list and level (zeroing deeper levels) and returns the marker: bullet glyph, empty for "none", or the level text with %n replaced by formatted counters. |
| `Numbering.FormatNumber` / `Letters` / `Roman` | value (int) [, format (string)] | string | Decimal, a/A letters (bijective base 26) and i/I roman numerals. |

### DoseReportService.cs

`Services/DoseReportService.cs` · 138 lines

Patient dosimetry report view-model and PDF builder. `DoseReportDisplay` lays a stored `DoseReport` out for reading (site, units list, inputs with labels and units, the worked steps from `DoseWorksheet.Calculate`, results) and exposes display strings used by lists and the PDF. `DoseReportService` renders it with QuestPDF on US Letter in the same style as the test reports, with the optional practice letterhead on the first page.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DoseReportDisplay` (class) | `report` (DoseReport), `siteName` (string?), `units` (IReadOnlyList<Units>) | - | Constructor builds `UnitsText` ("label (modality, S/N x)" joined by "; " or an em dash), `Inputs` (non-blank inputs of the worksheet's fields as "Label: value unit"), `Steps` (recalculated through `DoseWorksheet.Calculate` from the stored inputs), `Results` (stored non-null results as "name: value", through `DoseWorksheet.ResultLines`, so an out-of-range SSDE carries its flag, A04-06) and `RecalculationNote`. |
| State properties | - | - | `Report`, `Letterhead` (settable, default none), `SiteName`, `UnitsText`, `Inputs`, `Steps`, `Results`, `RecalculationNote` (string?) and `HasRecalculationNote`. |
| `DoseReportDisplay.RecalculationNoteFor` | `stored` (name to double?), `recalculated` (DoseCalculation) | string? | A14-09: compares every result as printed (`DoseWorksheet.F`, three significant figures; a missing one is "no value"); null when all agree, else "These steps were recalculated with the current worksheet and give <name value …>; the stored result is <name value …>." for the results that differ. The report keeps printing the stored results; the PDF prints the note under the calculation (red) and `DoseReportPanel` shows it. |
| Display properties | - | string/bool | `ExamDateText` (invariant yyyy-MM-dd), `Title` ("ExamType . yyyy-MM-dd", current culture), `PatientText`, `MethodText`, `PhysicistText`, `HasNotes`, `ResultSummary` (first result or "No result"). |
| `DoseReportService.DefaultFileName` | `d` (DoseReportDisplay) | string | "Site_Dosimetry_Exam_MRN_date.pdf" with each part made file-safe. |
| `GeneratePdf` | `d` (DoseReportDisplay) | byte[] | Configures QuestPDF (`TestReportService.Configure`) and builds one Letter document: letterhead (first page only) and a title block with "PATIENT DOSIMETRY REPORT . CONFIDENTIAL", then facts, results, values used, calculation steps, the recalculation note when there is one, notes, physicist line and an uncertainty disclaimer; footer with generation time and page x / y; sets PDF metadata. |
| `Facts` | `c` (IContainer), `d` | void | Two-column table: Patient, Exam, Exam date (long format), Units, Method. |
| `List` | `c`, `title` (string), `lines` (IEnumerable<string>), `bold` (bool) | void | Upper-case section heading with one text line per item (results semibold 10 pt). |

### ExportService.cs

`Services/ExportService.cs` · 123 lines

Static helpers for save-dialog exports: the PNG, PDF and CSV file-type filters, default file names for floorplan/shielding exports, the generic `SaveAsync` flow, and PNG encoding of the floorplan or any bitmap. Used by view models for floorplan PNG, shielding report PDF and CSV exports; `UnitLabel` is also used by dose reports.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PngFile`, `PdfFile`, `CsvFile` | - | FilePickerFileType | Pattern, UTI and MIME definitions for the save dialog. |
| `UnitLabel` | `unit` (Units) | string | Calls `Units.MakeModelLabel`: "Make Model" without blanks, else the modality, else "Unit". |
| `DefaultFileName` | `site` (Sites), `unit` (Units), `kind` (string), `revision` (int?), `extension` (string) | string | "Site_Unit_Kind_Rev n_yyyy-MM-dd<ext>" with site and unit made file-safe; revision defaults to 1; date is today. |
| `SaveAsync` | `anchor` (Control?), `title`, `suggestedName` (string), `type` (FilePickerFileType), `produce` (Func<Task<byte[]>>) | Task<string?> | Finds a top level (anchor, else the main window; InvalidOperationException if none), shows the save picker with overwrite prompt, returns null on cancel; otherwise awaits `produce`, writes the bytes (truncating an existing file) and returns the local path or file name. |
| `RenderFloorplanPng` | `model` (FloorplanModel), `underlay` (IImage?), `showGrid` (bool), `width`, `height` (int), `markers` | byte[]? | Renders through `FloorplanRenderer.RenderToBitmap` and encodes PNG; null when nothing is drawn. UI thread only. |
| `ToPng` | `bitmap` (Bitmap?) | byte[]? | Optimal-compression PNG bytes or null. |

### ImageService.cs

`Services/ImageService.cs` · 161 lines

Static helpers for photos and PDFs: load a stored asset image, pick an image or PDF with the native file picker, save a bitmap as PNG into an asset folder and return its portable stored path, and delete a stored photo file inside the asset folder. Loaders and pickers log and return null/void on failure; `SavePng` throws. Relies on `GlobalConfig.ResolveAssetPath`, `ToStoredAssetPath`, `SafeFileName` and `assetsRoot`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TryLoad` | `storedPath` (string?) - portable or legacy absolute path | Bitmap? | Resolves the path, only to a file under Assets (`GlobalConfig.ResolveAssetFileIn`: a stored path naming a file elsewhere loads as missing, also in reports; WP-67 review), and decodes a `Bitmap` from a read stream (the file is not left open); null for an unresolvable path or any exception (logged as an error). |
| `PickImageAsync` | `anchor` (Control?), `title` (string) | Task<Bitmap?> | Null when there is no anchor/top level; shows the image open-picker (single file) and decodes the chosen file's stream; null on cancel or decode failure (logged). |
| `PickPdfAsync` | `anchor` (Control?), `title` (string) | Task<byte[]?> | Same flow with a PDF filter; returns the file's bytes copied into memory, or null. |
| `SavePng` | `bitmap` (Bitmap), `assetFolder` (string) - full folder path, `fileNameWithoutExtension` (string) | string - stored path | Creates the folder, writes `<safe name>.png` to a temporary file in the same folder and moves it over the target (an existing file is replaced atomically; no temp file is left behind on failure), and returns the portable stored path. Throws on failure (logged); callers report it with `Attempt` and keep the path they had. |
| `DeleteStored` | `storedPath` (string?), `ownerFolder` (string), `directlyIn` (bool, default false) | void | Resolves the stored path only inside `ownerFolder` (`GlobalConfig.ResolveAssetFileIn`: a file elsewhere is never looked for, a legacy absolute path deletes its local copy; WP-67 second review) and, when `directlyIn`, deletes it only if directly in it (`IsDirectlyIn`; otherwise left with a warning). Callers: site editor (`assetPath_Sites`), unit editor (`assetPath_Units`), new-revision clean-up (`assetPath_Shielding`, directly). IO/Unauthorized failures logged as warnings. |

### LauncherService.cs

`Services/LauncherService.cs` · 124 lines

Opens files, folders and web links with the operating system's default application, first through Avalonia's `ILauncher` of the anchor's top level and then through `Process.Start` with shell execute. Used by view models for "open file", "open log folder" and links. A network or device path (`GlobalConfig.IsNetworkOrDevicePath`) is checked for existence on a pool thread (`CheckAsync`), never on the UI thread (WP-67 second review).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `OpenFileResult` (enum) | - | - | `Opened`, `NotAllowed` (type not in `AttachableFileTypes`), `Failed`. |
| `OpenFileAsync` | `anchor` (Control?), `path` (string), `launch` (Func<Control?, string, Task<bool>>?, tests) | Task<OpenFileResult> | `NotAllowed` for a type outside `AttachableFileTypes` (nothing is launched, no dialog); `Failed` if the file is missing or the launch fails; else tries `LaunchFileInfoAsync`, then `ShellOpen`. Callers offer `ShowInFolderAsync` on anything but `Opened`. |
| `ShowInFolderAsync` | `anchor` (Control?), `path` (string) | Task<bool> | On Windows opens Explorer with the file selected (`explorer.exe /select,`); elsewhere (or if that fails) `OpenFolderAsync`. |
| `OpenFolderAsync` | `anchor` (Control?), `path` (string) | Task<bool> | Uses the path if it is a directory, else its parent; false if none exists; tries `LaunchDirectoryInfoAsync`, then `ShellOpen`. |
| `OpenUrlAsync` | `anchor` (Control?), `url` (string?) | Task<bool> | Validates with `TryMakeWebUri`, then `LaunchUriAsync` or `ShellOpen(AbsoluteUri)`. |
| `TryMakeWebUri` | `text` (string?), `uri` (out Uri) | bool | Trims, prefixes "https://" when no "://" is present, and accepts only absolute http/https URIs whose host contains a dot. |
| `CheckAsync` (private) | `path` (string), `check` (Func<T>) | Task<T> | Runs the existence check on a pool thread for a network or device path, otherwise at once. |
| `ExistsForTests` (internal) | - | AsyncLocal<Func<string,bool>?> | Test seam standing in for the file and folder existence checks. |
| `ShellOpen` | `target` (string) | bool | `Process.Start` with UseShellExecute; false (logged) on any exception. |

### LeadEquivalentReview.cs

`Services/LeadEquivalentReview.cs` · 188 lines

Reviews saved lead equivalents for the A14-21 correction (WP-01a): a non-lead primary barrier of a radiographic design with Custom preshielding had the typed mm of its own material subtracted as mm of lead. Each candidate is recalculated as the design report does it, with the rule in force and with the legacy rule, and compared with the stored value. Nothing here writes; `ShieldingManager.RecalculateLeadEquivalents` stores corrections.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LeadEquivalentReviewState` (enum) | - | - | `Affected` (stored = legacy, the corrected rule differs), `Differs` (stored matches neither). |
| `LeadEquivalentReviewEntry` (record) | DesignId, BarrierKey (verification key), BarrierName, State, Stored, Legacy, Corrected (mm Pb), PossiblyUnderShielded | - | One barrier on the review list. |
| `LeadEquivalentVerificationEntry` (record) | Barrier (entry), VerificationId, SnapshotRequiredLeadEquivalent | - | A verification of an affected design with its snapshot of the barrier's value. |
| `LeadEquivalentDisplay` (record) | Barrier (a copy), Note (string?) | - | What the Shielding page's details pane shows for a barrier. |
| `Tolerance`, `DiffersText` (const) | - | - | 0.005 mm Pb; "Stored value differs from the current calculation". |
| `CorrectedNote` | `recalculated` (DateTime), `approvedValue` (double) | string | "Lead equivalent recalculated <date> (software correction); value when approved: <x> mm Pb". |
| `IsCandidate` | design, barrier | bool | Non-lead, primary, Custom preshielding with an amount, in a radiographic design. |
| `ReviewDesign` / `Rank` / `ScanAllDesigns` | design / entries / - | entry list | One design's listed barriers; possibly under-shielded first; every saved radiographic design, ranked. |
| `ScanVerifications` | - | verification entry list | Every verification of a saved radiographic design whose snapshot of a candidate barrier equals the legacy value where the corrected rule gives another (joined on design id and barrier key), with `DesignCorrected` when the design already holds the corrected value; found from stored data only, empty while no correction is available; read only. |
| `ForDisplay` | design, barrier, `today` (DateTime?) | LeadEquivalentDisplay | A clone: corrected value and `CorrectedNote` when affected, else no note; then any `ThicknessTextReview.NoteFor` lines. Never the loaded barrier. |
| `WithCorrectedValues` (internal) | design | barrier list | The design's barriers with affected ones replaced by corrected copies (verification seeding). |
| `Reviewed` (internal) | design | (Barrier, Entry) list | Each listed barrier with its entry, in barrier order (used by Recalculate and the report notes). |

### LeadSpecification.cs

`Services/LeadSpecification.cs` · 114 lines

The lead-specification rule (WP-01c, M07-1/M07-2; D125): "2 mm Pb" on a non-lead barrier is a requirement at the design energy. The one shared conversion used by the point evaluation, "Meets required", the survey planner and the void threshold. Declares `SpecifiedShielding`, `WallEquivalent` and the static `LeadSpecification`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SpecifiedShielding` (record) | `Material` (string?), `Millimetres` (double), `Note` (string?) | - | The specification as a thickness of one material, to evaluate at the check energy; the note says how a lead specification was converted |
| `WallEquivalent` (record) | `Millimetres` (double), `Governing` (VerificationEnergy) | - | Lead at the design energy as mm of the wall material, and the design energy that governed |
| `LeadSpecification.Hint` | - | string | The editors' hint text |
| `LeadSpecification.IsNonLead` | `material` (string?) | bool | Not blank and not "Lead" (ordinal) |
| `LeadSpecification.Applies` | `material`, `specification` (string?) / `barrier` | bool | Non-lead material and a specification that `ThicknessParser` reads as mm Pb |
| `LeadSpecification.UnknownDesignEnergy` | `material` | string | "The design energy isn't known, so the lead specification on this … barrier can't be converted." |
| `LeadSpecification.Resolve` | `material`, `mm`, `isLead` (parsed), `designEnergies`, `problem` (out) | SpecifiedShielding? | Not mm Pb: unchanged; mm Pb on Lead (or no material): lead; mm Pb on a non-lead barrier: the wall thickness from `ToWallMaterial`, with a note; null with the problem when it can't be converted (never the raw number) |
| `LeadSpecification.ToWallMaterial` | `material`, `leadMm`, `designEnergies`, `what` (string), `problem` (out) | WallEquivalent? | Per design energy: transmission of the lead, then the material thickness with that transmission; the thickest wall (most demanding) governs; null naming the missing data or the unknown energy |
| `LeadSpecification.RequiredAtCheckEnergy` | `material`, `required` (mm Pb at the design energy), `designEnergies`, `check` | double? | A non-lead barrier's required lead equivalent at the check energy (through the wall material); a Lead barrier's unchanged; null when it can't be converted |

### LeadSpecificationReview.cs

`Services/LeadSpecificationReview.cs` · 102 lines

The review of saved verifications for the lead-specification rule (D125), shown in the lead-equivalent review dialog and counted in the Shielding page's banner. Every Complete or Signed verification with a non-lead barrier whose specification reads as mm Pb and that has measured points is evaluated again on a deep copy in memory; nothing is written.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LeadSpecificationReviewEntry` (record) | design and verification id, date, status, barrier key and name, material, specification, stored and new result, new reason | - | One listed barrier; `WrongPass` = stored Pass, new result not Pass |
| `LeadSpecificationReview.Reason` | - | string | "Lead specification on a non-lead barrier" |
| `LeadSpecificationReview.IsCandidate` | `v`, `barrier` | bool | `LeadSpecification.Applies` and a point with both readings |
| `LeadSpecificationReview.Review` | `stored` (ShieldingVerification), `design` (ShieldingDesign?) | List<LeadSpecificationReviewEntry> | Complete or Signed only: evaluates a deep copy with the design and lists each candidate barrier whose result the rule changes, stored beside new |
| `LeadSpecificationReview.Rank` | `entries` | List | Wrong passes first, otherwise in order |
| `LeadSpecificationReview.ScanVerifications` | - | List | Every saved design's Complete and Signed verifications, ranked; read-only |
| `LeadSpecificationReview.DeepCopy` (internal) | `v` | ShieldingVerification | JSON round trip |

### LegacyThicknessParser.cs

`Services/LegacyThicknessParser.cs` · 59 lines

The thickness-text reader as it was before D126 (A15-02), internal and never used to calculate; kept so `ThicknessTextReview` can find saved text the rule reads differently. Pinned by `ThicknessTextRuleTests` to its old output.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LegacyThicknessParser.TryParse` (internal) | `text`, `millimetres` (out), `isLeadEquivalent` (out) | bool | The old rule: a unit that merely starts a word counts ("8 CMU" = 80 mm), text after the match is ignored, "Pb" or "lead" anywhere makes a lead equivalent |

### LengthParser.cs

`Services/LengthParser.cs` · 49 lines

Parses a typed real-world length for the floorplan "Set Scale" tool into metres. Accepts a number with optional unit (mm, cm, m, metre(s), ft/feet/foot/', in/inch/inches/"), and feet plus inches ("12' 6\"", "12 ft 6 in"); a bare number is metres; a comma is accepted as the decimal point. Pure, invariant-culture parsing through a source-generated regex.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LengthParser` (static partial class) | - | - | Holds the regex and the metre-per-foot/inch constants. |
| `Pattern` (GeneratedRegex) | - | Regex | `number [unit] [number [in]]`, case-insensitive. |
| `ParseMetres` | `text` (string?) | double? | Null for blank, non-matching text, trailing inches after a non-feet unit, or a result <= 0; otherwise converts the number by unit, adds trailing inches. |
| `Parse` | `s` (string) | double | Replaces a comma with a point and parses with the invariant culture. |

### LogService.cs

`Services/LogService.cs` · 211 lines

Rolling daily log file `olympus-yyyy-MM-dd.log` in `<appFolder>/Logs` (14 days kept). After `Start()` the console output is tee'd into the log with a `[CONSOLE]` tag; `Info`/`Warn`/`Error` write timestamped lines (exceptions appended with their full `ToString`). All file writes are under one lock and never throw. Used app-wide, including `CrashHandler`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Folder` / `CurrentFile` / `IsStarted` | - | string / string / bool | Logs folder, today's file path, and whether `Start` succeeded. |
| `FileNameFor` | `day` (DateTime) | string | "olympus-yyyy-MM-dd.log" (invariant). |
| `Start` | - | void | Once: creates the folder, prunes old files, replaces `Console.Out` with a `TeeWriter`, logs a start line with the assembly version; any failure is printed to the console only. |
| `Info` / `Warn` / `Error` | `message` (string) [, `error` (Exception?)] | void | Write a line at level INFO/WARN/ERROR. |
| `Time` | `name` (string) | IDisposable | Returns a stopwatch timer that logs "name: N ms" once when disposed. |
| `Timer.Dispose` | - | void | Logs the elapsed milliseconds the first time only. |
| `Write` | `level`, `message`, `error` | void | Builds "timestamp [LEVEL] message(+newline+exception)" and calls `WriteLine`. |
| `Timestamp` | - | string | Local time "yyyy-MM-dd HH:mm:ss.fff" (invariant). |
| `WriteLine` | `line` (string) | void | Under the lock opens (or rolls over to) today's file in append mode with shared read/write/delete and autoflush, writes the line; swallows every exception. |
| `Prune` | `now` (DateTime) | int | Deletes `olympus-*.log` files whose date is before `now.Date - 14 days`; undeletable files are left; unparsable names ignored. |
| `Files` | - | string[] | Log file paths, newest name first. |
| `TeeWriter` (private TextWriter) | `inner` (TextWriter) | - | Passes characters through to the original console (ignoring errors) and buffers them per line. |
| `TeeWriter.Write(char / string / char[],int,int)` | value(s) | void | Per character, under a lock: forwards to the inner writer; on '\n' emits the buffered non-empty line to the log via `WriteLine2`; '\r' is dropped. |
| `TeeWriter.Flush` | - | void | Flushes the inner writer, ignoring errors. |
| `TeeWriter.WriteLine2` | `text` (string) | void | Writes "timestamp [CONSOLE] text" to the log unless empty. |
| `TeeWriter.Encoding` | - | Encoding | The inner writer's encoding. |

### MeasurementUnits.cs

`Services/MeasurementUnits.cs` · 188 lines

Measurement units of meter readings (not equipment units) for meter file import (finding A14-15). Synonyms: kVp = kV, "mm Al" = mmAl, u / μ / µ, "per" = "/", hr / hrs / hour(s) = h, sec(s) / second(s) = s, msec = ms, usec / µsec = µs, min(s) / minute(s) = min, and a dose-area or dose-length unit with any separator (·, *, ., space) and power (², 2, ^2). Families of one quantity: nGy … Gy (with cGy, dGy), µSv … Sv (with cSv, dSv), µR … R, mrem … rem, mrad … rad, each also per s, per min and per h; Gy·m² (dose-area: mGy·cm², µGy·m² …) and Gy·m (dose-length: mGy·cm …); ns … s; V/kV; µA … A; µAs … As; plus min, h, mmAl, mmCu alone. A value moves between prefixes only by a power of ten in `decimal` (2.01 mGy into a µGy field is exactly 2010). The base may differ in case ("GY", "mgy") but a prefix letter never does ("MGy" is not recognised). Pure, no state. Used by `MeterImport.ParseTable` and `TestSessionEditorViewModel.ApplyReadings`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `UnitFit` (enum) | - | - | `Fill` (as is), `Convert` (move the decimal point), `Refuse` (not filled). |
| `UnitCheck` (record struct) | Fit, Shift (int), Reason (string?) | - | The comparison result; `Shift` is the power of ten to multiply by; `Reason` is `NotRecognised` ("unit not recognised"), `OtherSystem` ("different unit system", rem/rad against Sv/Gy) or null (different quantity). |
| `Normalize` | `unit` (string?) | string | Trims brackets, drops spaces and applies the synonyms above. |
| `IsKnown` | `unit` (string?) | bool | True for a unit in the table (brackets allowed); used to recognise a unit row. |
| `LooksLikeUnit` | `text` (string?) | bool | A known unit, or one short word with no spaces or digits; header bracket text such as "(tube 1)" is not a unit. |
| `Compare` | `fileUnit`, `fieldUnit` (string?) | UnitCheck | One side without a unit, or the same unit: Fill. Same quantity, other prefix: Convert. Both given and either not recognised, or different quantities or systems: Refuse. |
| `TryShift` | `value` (double), `shift` (int) | bool, out decimal | Parses the value's round-trip text into a decimal and multiplies or divides by 10^shift; false when it does not fit a decimal. |
| `Format` | `value` (decimal), `provider` | string | No trailing zeros, no exponent. |
| `Reason` | `check`, `fileUnit`, `fieldUnit` | string | "file mrem, field mSv, different unit system, not filled". |
| `Refusal` | `field`, `check`, `fileUnit`, `fieldUnit` | string | "Dose: " + `Reason`. |

### MeterImport.Apply.cs

`Services/MeterImport.Apply.cs` · 62 lines

Partial of `MeterImport`: turns a parsed table import into a plan of cell changes for a page table and then into the cell writes the user ticked. Used by `MeterImportPreviewViewModel`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ApplyToTable` | `result` (TableImportResult), `table` (PageTable), `current` (TableCells) | TableImportPlan | For each imported row picks the target row: next free rows after the highest stored row for an open table, row i+1 for a fixed table, or the row whose normalised label equals the file's label when matching by label (unmatched rows are dropped with a note); rows beyond the table maximum are dropped. For each non-calculated column cell builds a `PlannedChange` (old value = stored or default, new value = the cell's text when it has one (a reading converted to the column's unit, or a choice or text), else the invariant "R" number), skips unchanged values (`SameCellValue`), marks changes that overwrite existing data as "listed" (needing a tick) versus new/default fills, carries the Ambiguous flag; returns the changes with counts of automatic and ticked ones, dropped rows and notes. |
| `SameCellValue` | `column` (PageColumn), `old` (string?), `value` (string) | bool | Reading columns compare parsed numbers; others compare ordinal text. |
| `Apply` | `plan` (TableImportPlan), `tickedLines` (IReadOnlySet<int>) | TableImportApplication | Creates a `CellWrite` for every change that is not listed, or is listed and whose index is ticked; counts the listed ones left out. |

### MeterImport.cs

`Services/MeterImport.cs` · 132 lines

Core of the partial static class `MeterImport` that reads dosimeter-software CSV exports (the table-aware importer is in `MeterImport.Table.cs`, the apply step in `MeterImport.Apply.cs`). Declares `MeterReading` and `MeterImportResult`. This file holds the simple name/value/unit reader and the shared CSV splitting and delimiter detection. (The legacy `Apply(TestSession, …)`, which had no production caller and ignored units, was removed in WP-07m.) Pure parsing, invariant culture.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `MeterReading` (record) | Name (string), Value (double?), Unit (string?) | - | One reading as the meter wrote it. |
| `MeterImportResult` (record) | Readings, Warnings | - | Parsed readings plus lines that could not be read. |
| `Parse` | `text` (string) | MeterImportResult | Strips a BOM, splits into non-blank lines; the first line is the header (split on the delimiter `DetectDelimiter` finds, lower-cased) and must contain a name column (name/parameter/test/quantity) and a value column (value/result/reading/measured), optional unit/units; each later line becomes a reading, with warnings for too few columns, no name, or a non-number (invariant `double.TryParse`); an empty value gives a reading with a null value. |
| `IndexOf` | `header` (List<string>), `candidates` (string[]) | int | Index of the first candidate name found in the header, else -1. |
| `Split` | `line` (string), `delimiter` (char=',') | List<string> | CSV line split honouring double quotes and doubled quotes inside quoted fields. |
| `DetectDelimiter` | `headerLine` (string) | char | Counts comma, semicolon and tab outside quotes; returns the unique most frequent, else comma. |
| Column-name arrays | - | - | `NameColumns`, `ValueColumns`, `UnitColumns`. |

### MeterImport.Table.cs

`Services/MeterImport.Table.cs` · 160 lines

Partial of `MeterImport`: parses a CSV/semicolon/tab file against a page table definition. Detects the delimiter, maps file columns to table columns (explicit mapping aliases, ids, labels, or the row-label column), skips a units row, and parses each cell by column kind (reading numbers with the decimal rule "auto"/"comma"/"point", choice items, text up to 1,000 characters), collecting warnings with line numbers. Each file column keeps its unit (from the header's trailing brackets when they hold a unit, or from a unit row under the header, brackets ( ) or [ ] trimmed); a reading column converts it to the column's unit within one prefix family or refuses the whole column with one warning ("Exposure: file mR/h, field mR, not filled") through `MeasurementUnits`. A cell with its own unit ("2.01 mGy") uses that unit for that cell alone and is converted or refused (a line warning) by the same rules; the ambiguous-value warning names the text actually stored.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `RowLabelColumn` | - | const string ":rowLabel" | Pseudo column id for the row-label column. |
| `ParseTable` | `text` (string), `table` (PageTable), `mapping` (PageImport?), `culture` (CultureInfo?), `importMapping` (TableImportMapping?) | TableImportResult | Strips a BOM, splits lines, takes the header at `SkipRows` (a missing header gives a warning result), builds the initial file-column map (user override from `importMapping` wins), sets `MatchRowsByLabel` for fixed-row tables with a row header, warns about unmapped row labels and duplicate mappings, then reads each data line into an `ImportedRow` (label, file line number, cell values), skipping blank lines and a first row of units (that row sets the file columns' units); reading cells are converted or refused per column by `MeasurementUnits.Compare`, a converted cell carrying its exact text. |
| `Warn` (local function) | `message` (string) | void | Adds "Line n, column header: message" to the warnings. |
| `HeaderUnit` | `header` (string) | string? | The text in a header's trailing brackets when `MeasurementUnits.LooksLikeUnit`, "Exposure (µR)" gives µR, "(tube 1)" gives null. |
| `SplitCellUnit` | `raw` (string) | (string Number, string? Unit) | Splits "2.01 mGy" into the number text and its unit; a bare number, scientific notation ("1.2E-3") or a "%" has no unit, and a unit never starts with e/E plus a sign, digit or the end ("3 E" is not a number). |
| `CleanHeader` | `text` (string) | string | Trims the BOM and a trailing "(unit)" from a header (for matching only; the unit is kept by `HeaderUnit`). |
| `EqualHeader` | `header` (string?), `other` (string) | bool | Case-insensitive equality after `CleanHeader`. |
| `IsUnitRow` | `cells`, `maps`, `table` | bool | True when every non-empty cell (optionally in parentheses) equals its mapped column's unit or is a unit `MeasurementUnits` knows. |
| `ParseTableNumber` | `raw` (string), `unit` (string?), `rule` (string), `culture` (CultureInfo) | ParsedPageNumber | "auto" delegates to `PageClipboard.ParseNumber`; "comma"/"point" strip a trailing unit and %, validate against a strict regex with the chosen decimal and grouping characters, then parse invariantly (finite only); invalid gives an invalid result. |

### NmShieldingCalculator.cs

`Services/NmShieldingCalculator.cs` · 165 lines

Nuclear medicine and PET shielding by the AAPM TG-108 method for one barrier. For each source location it computes the unshielded weekly dose (activity, decay before arrival, body self-attenuation, voiding, dose-rate constant, time at the location with the in-location decay reduction factor R_t, inverse square), solves the thickness numerically with each nuclide's own transmission curve, optionally applies the 0.02 mSv-in-any-hour check (P < 0.1 mSv/wk), and also gives a lead equivalent. Data comes from `RadionuclideDataService`/`Radionuclide`. Pure; returns a `BarrierResult` with the working text.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `NmBarrierInputs` (record struct) | Sources (IReadOnlyList<NmSourceInput>), Material (string?), Occupancy (double?), DesignGoal (double? mSv/wk), HourlyCheck (bool=true) | - | Inputs for one barrier. |
| `HourlyLimitMicroSv`, `VoidingFactor` | - | const double | 20 uSv per hour; 0.85. |
| `ReductionFactor` | `halfLifeHours` (double), `hours` (double) | double | TG-108 R_t = 1.443*(T1/2/t)*(1-exp(-0.693 t/T1/2)); 1 for t <= 0. |
| `Term` (private record) | Source, Nuclide, Weekly (uSv/wk), Hourly (uSv in first hour) | - | Per-source unshielded doses. |
| `Calculate` | `i` (NmBarrierInputs) | BarrierResult | Validates sources, occupancy, goal, material and each source (nuclide, data, dose-rate constant, positive activity/patients/time, non-negative delay, material data) returning failed results with messages; builds the terms; solves weekly thickness (`Solve`) and, when the hourly check applies, the hourly thickness; the larger governs; computes the lead equivalent (for non-lead materials only when every nuclide has lead data); adds notes for air-kerma-based constants; returns required thickness, lead equivalent, B = P/(T*K), total unshielded mSv/wk and the step text. |
| `Fail` (local function) | `problem` (string) | BarrierResult | Failed result with the message. |
| `Weekly` / `Hourly` (local functions) | `material` (string), `x` (double mm) | double | Occupancy-weighted weekly dose and unweighted first-hour dose behind x mm. |
| `Solve` | `dose` (Func<double,double>), `goal` (double) | double? | Smallest thickness >= 0 with dose <= goal: 0 if already met, else doubling to find a bracket up to 2048 mm (null if not met) then bisection. |

### OutsideDesign.cs

`Services/OutsideDesign.cs` · 32 lines

Barrier "calculation" for designs done by someone else: the requirement is the free text the outside designer wrote (for example "1/16 in Pb", "6 in concrete"). Parsed with `ThicknessParser`; a lead-equivalent figure on a non-lead material is kept as the lead equivalent only.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `OutsideDesign.RequirementFrom` | `text` (string?), `material` (string?) | BarrierResult | Blank text: result with only a note. Unparseable: failed result with an example message. Otherwise required thickness = mm unless it is a Pb figure on a non-lead material (then null), lead equivalent = mm when the text is Pb or the barrier is lead (exact name "Lead", `ShieldingMaterials.IsLead`, D130), and a detail line quoting the requirement. |

### PageCsvFiles.cs

`Services/PageCsvFiles.cs` · 87 lines

File naming and disk writing for the CSV export of input pages: names are built from test/page/table ids (made file-safe), clashes inside one export get a number suffix, and `WriteAll` writes the files into a chosen folder, either replacing existing files or numbering around them. It never asks the user; the caller passes `replaceExisting` after asking. Uses `GlobalConfig.SafeFileName`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FileName` | `testId`, `pageId`, `tableId` (string) | string | "<test>-<page>-<table>.csv" with each part file-safe (fallback "item"). |
| `CellsFileName` | `testId`, `pageId` (string) | string | "<test>-<page>-cells.csv". |
| `MakeUnique` | `names` (IReadOnlyList<string>) | IReadOnlyList<string> | Keeps the first of equal names (ignoring case); later ones get "-2", "-3"... before the extension. |
| `Existing` | `folder` (string), `names` | IReadOnlyList<string> | The names that already exist as files in the folder. |
| `WriteAll` | `folder` (string), `files` (list of (Name, Bytes)), `replaceExisting` (bool) | IReadOnlyList<string> - written paths | Throws DirectoryNotFoundException if the folder is missing. When not replacing, each name that clashes with an existing file or an earlier name in this call gets the next free "-n" suffix. Then writes every file with `File.WriteAllBytes` (not atomic; an IO exception stops part-way). |
| `Part` / `Numbered` | id (string) / name, number | string | File-safe id; "<stem>-<n><ext>". |

### PageCsvText.cs

`Services/PageCsvText.cs` · 21 lines

Turns the rows from `PageCsvRows` into CSV text (via `CsvWriter.Build`, which quotes and defuses formulas) and into UTF-8 bytes with a byte order mark so Excel reads special characters.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Build` | `rows` (IReadOnlyList<IReadOnlyList<string>>) | string | First row is the header; the rest are data rows. |
| `ToBytes` | `csv` (string) | byte[] | UTF-8 BOM followed by the UTF-8 bytes. |

### PdfText.cs

`Services/PdfText.cs` · 28 lines

Reads the text of each page of a PDF through PDFium (Docnet), used by the report preview to map document anchors to pages and by tests. Takes `PdfRenderer.Gate` around its PDFium use, like the other PDF readers.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PdfText.PageTexts` | `pdf` (byte[]) | IReadOnlyList<string> | Opens the bytes at scale 1.0 and returns each page's text in order (empty string for an empty page). |

### PhotoLoader.cs

`Services/PhotoLoader.cs` · 287 lines

Static cache of width-limited decoded photos, bounded by entry count (128, enough for a full site picker) and by pixel bytes (160 MB, width x height x 4 per bitmap); the least recently used go first until both hold (LRU via a linked list under a lock; the photo just stored always stays). The key is path (case-insensitive), file mtime, length and requested width, so an edited file is reloaded. Since WP-24 (A14-18) the decode is off the UI thread: a cache miss runs the slot wait, the decode and the slot release all on the pool (two decodes at once, `SemaphoreSlim`; a busy UI thread cannot stall the queue), decoding to raw BGRA pixels with SkiaSharp; only the bitmap creation and the cache update run on the UI thread. A cancelled request still waiting for a slot is dropped without decoding; a decode that finishes after its request was cancelled is still cached and the cancelled caller gets null. Cached bitmaps are never disposed because they may be on screen. A photo that does not decode is remembered by the same key (WP-31), so it is neither decoded nor logged again until the file changes. Used by the equipment manager, `SitePickerCards` / `CardPhotoLoads` (site cards on Equipment and Shielding) and the verification photo thumbnails.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Key` (record struct) / `KeyComparer` | Path, LastWriteUtc, Length, Width | - | Cache key and its comparer (path case-insensitive). |
| `MaxEntries` / `MaxConcurrentDecodes` / `MaxBytes` (internal const) | - | int / int / long | 128 cached bitmaps; 2 decodes at once; 160 MB of pixels. |
| `ByteBudget` / `CachedBytes` (internal static) | - | long | The byte limit in force (starts at `MaxBytes`; tests lower it) and the pixel bytes cached now. |
| `DecodeObserver` (internal static) | - | Action<string>? | Test seam: called on the decoding (pool) thread with the path just before a decode. |
| `InFlight` (internal static) | - | int | Requests waiting for a slot, decoding or creating their bitmap; 0 when idle (baselines and tests). |
| `LoadAsync` | `storedPath` (string?), `width` (int), `cancel` (CancellationToken, optional) | Task<Bitmap?> | Resolves the stored path with `GlobalConfig.ResolveAssetFileIn(…, assetsRoot)` (null if unresolved, outside Assets or cancelled; `TryGetCached` likewise), returns a cached bitmap at once, null at once for a key that failed to decode, otherwise `LoadUncachedAsync`. Never throws for a missing or corrupt file (null; warning logged once per file version). |
| `TryGetCached` (public) | `storedPath` (string?), `width` (int) | Bitmap? | WP-31: the cached bitmap for the file as it is on disk now (time and size read, nothing decoded), else null; lets a site card be built with its photo at once on the UI thread. |
| `Failed` / `HasFailed` / `MarkFailed` (private) | `key` | set / bool / void | Keys whose decode gave null (not a cancellation); cleared by `Clear` and when it reaches `MaxEntries`. |
| `LoadUncachedAsync` | `key`, `path`, `width`, `cancel` | Task<Bitmap?> | Pool: wait for a decode slot (cancellable), `Decode` (a null result marks the key failed), release. UI thread: `CreateBitmap` and `Store`. Returns null when the request was cancelled (even though a finished decode is kept). |
| `Clear` | - | void | Empties the cache, the failed keys and the byte count (nothing is disposed). |
| `TryGetCached` (private) | `key` | Bitmap? | Cache hit moves the entry to the front. |
| `Store` | `key`, `bitmap` | Bitmap | Caches the bitmap (if another caller cached the same key first, disposes ours and returns theirs), adds its bytes and evicts beyond 128 entries or `ByteBudget`. |
| `BytesOf` | `bitmap` | long | Width x height x 4. |
| `Decode` | `path`, `width` | Decoded? | Pool thread: `SKCodec` at the nearest supported scale, resized to the exact width (never enlarged) as BGRA premultiplied pixels; any exception except OutOfMemory is logged as a warning and gives null. |
| `CreateBitmap` | `decoded` | Bitmap | UI thread: pinned copy of the pixels into a new `Bitmap`. |

### RadionuclideData.cs

`Services/RadionuclideData.cs` · 345 lines

Radionuclide data for shielding and verification. `Radionuclide` is the runtime object: the built-in `RadionuclideTable` entry merged with overrides/additions from `radionuclide-data.json` in the app folder (half-life, exposure-rate constant Gamma, lead HVL/QVL/TVL/CVL/MVL layers, Archer fits per material, a tabulated effective dose-rate constant). It provides decay, activity-at-time, air-kerma rates, and broad-beam transmission/thickness for a material (Archer fit, or interpolation of lead layers). `RadionuclideDataService` loads and caches the merged list and the file's status (static `_current`, first-use load, lock-free `Interlocked.CompareExchange`; `Reload` replaces it, also from Settings › About › Reload); the loader writes a JSON template file when none exists. Since A14-22 (`RadionuclideDataService.File.cs`) the file is read tolerantly, like `phantom-materials.json`: names ignore case, comments and trailing commas are allowed, each bad entry is reported and skipped while the rest are kept, unknown members are reported, not rejected. A file that cannot be parsed at all blocks everything that uses radionuclide data (`Get` returns null; NM shielding, NM design reports, NM design saves, check-source evaluation, the survey planner, check-source decay) until it is fixed or removed and reloaded; demo data runs inside `UseBuiltInTable()` and never sees the block. The reader before A14-22 is kept as `LegacyRead` so the nuclides whose values now differ (`FileStatus.Changes`) are computed on every load, never stored. Override DTOs (`RadionuclideOverride`, `RadionuclideFitOverride`, `RadionuclideDataFile`) mirror the JSON.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `NuclideFit` (record) | Alpha, Beta, Gamma (double), Source (string), UserEntered (bool) | - | Archer fit (mm) for one nuclide and material. |
| `Radionuclide` (class) | init-only properties | - | State properties: Name, HalfLifeHours, ExposureRateConstant (R cm2/(mCi h)), Lead layers, Fits (case-insensitive by material), Note, HasUserEnteredValues, TabulatedDoseRateConstant, IsPositronEmitter (`DoseRateConstantSource` was removed, A14-25: nothing printed it); constants `RoentgenToMilligray` 8.76 and `ShortLivedHours` 48. |
| `DoseRateConstant` / `DoseRateFromAirKerma` | - | double? / bool | Tabulated effective constant (uSv m2/(MBq h)) or else the air-kerma constant taken as dose; flag for the fallback. |
| `DefaultBodyTransmission` | - | double | 0.092/0.143 (about 0.64) for positron emitters, else 1. |
| `AirKermaRateConstant` | - | double? | Gamma x 8.76 x 1000 x 1e-4 / 37 = uGy m2/(MBq h). |
| `DecayFactor` | `hours` (double) | double | exp(-ln2 * hours / half-life); negative hours give growth. |
| `IsShortLived` | - | bool | Half-life under 48 h. |
| `ActivityAt` (two overloads) | `activity` (double), `referenceDate`, `at` (DateTime local), optional `zone` (TimeZoneInfo, default local) | double | Activity after decay over the UTC interval between the two local times (DST changes count). |
| `ActivityAtDay` | `activity`, `referenceDate`, `at` | double | Decay over the plain difference of the two values (24 h per day) when a time of day is missing. |
| `ToUtc` | `local` (DateTime), `zone` (TimeZoneInfo) | DateTime | UTC of a local wall-clock time; UTC input is returned as is; a time skipped by the spring change uses the standard offset; an ambiguous autumn time is taken as standard time. |
| `AirKermaRate` | `activityMBq`, `distanceMetres` (double) | double? | k * A / d^2 in uGy/h; null when no constant or distance <= 0. |
| `HasData` | `material` (string?) | bool | An Archer fit exists, or the material is lead and lead layers exist. The material must be a listed name spelled exactly (`ShieldingMaterials.TryGet` / `IsLead`, D130), here and in `DataSource`, `Transmission` and `Thickness`, although `Fits` ignores case for the file reader. |
| `DataSource` | `material` (string?) | string? | Source text of the curve ("(user-entered)" marked), or Smith & Stabin lead layers, or null. |
| `Transmission` | `material` (string?), `thicknessMm` (double) | double? | Null for no material/negative thickness/no data; 1 at zero; Archer transmission, or lead-layer interpolation. |
| `Thickness` | `material` (string?), `b` (double) | double? | Null for b <= 0 or no data; 0 for b >= 1; inverse Archer or inverse lead-layer interpolation. |
| `LeadEquivalent` | `b` (double) | double? | `Thickness("Lead", b)`. |
| `LeadEquivalentOf` | `material`, `thicknessMm` | double? | Lead thickness giving the same transmission as the material at this nuclide's energy. |
| `LayerX` / `LayerLogB` | lead layers | double[] | Thickness nodes (0, HVL, QVL, TVL, CVL, MVL) and ln of the matching transmissions (1, 1/2, 1/4, 1/10, 1/100, 1/1000). |
| `LayerTransmission` | `l` (LeadLayers), `x` (double mm) | double | ln B linear in x between nodes; beyond the MVL the last slope continues. |
| `LayerThickness` | `l`, `b` (double) | double | Inverse of `LayerTransmission`. |
| `RadionuclideOverride` / `RadionuclideFitOverride` / `RadionuclideDataFile` | - | - | JSON DTOs: Name, HalfLifeHours, ExposureRateConstant, DoseRateConstant, Lead, Fits, Note; Alpha, Beta, Gamma, Source; Notes and Nuclides list. |
| `RadionuclideDataService.FilePath` / `FileName` | - | string | `<appFolder>/radionuclide-data.json`. |
| `All` / `Names` | - | IReadOnlyList | Cached merged nuclide list (lazy load) and their names. |
| `Get` | `name` (string?) | Radionuclide? | Case-insensitive, trimmed lookup; null for blank. |
| `Reload` | - | void | Reloads the cache from the file. |
| `Build` | `file` (RadionuclideDataFile) | IReadOnlyList<Radionuclide> | (Was `Load`.) Skips JSON nulls (`Nuclides`, entries, `Fits`, a fit) the old reader keeps. For each built-in entry applies a matching override (positive half-life, constants, lead layers, complete fits, positive dose-rate constant, note) and flags user-entered values; then adds file-only nuclides that have a positive half-life (others logged and skipped). |
| `MergeFits` | `fits` (Dictionary), `overrides` | bool | Adds fits that have non-null alpha, beta, gamma with alpha and gamma non-zero; marks them user-entered; returns whether any was added. |
| `Load` (File.cs) | - | State | Missing file: writes the template (`WriteTemplate`), built-ins only. Unreadable or unparseable: built-ins, status blocked. Otherwise `Build(Read(text).File)`, problems logged, `Changes = Compare(builtIn, LegacyBuild(text), all)`; `LegacyBuild` treats a file the old merge can't use (ArgumentException/InvalidOperationException/OverflowException) as ignored. |
| `Get` | `name` | Radionuclide? | As before, but null for every nuclide while blocked. |
| `UseBuiltInTable` | - | IDisposable | Async-local scope that sees only the built-in table and no block (demo data). |
| `Reload` (File.cs) | - | void | Re-reads the file; the Settings › About Reload button (`SettingsViewModel.ReloadRadionuclideDataCommand`) calls it. |
| `LegacyRead` | `text` (string) | RadionuclideDataFile? | The reader before A14-22 (exact names, strict JSON); null where it ignored the whole file. Used only for the comparison. |
| `Read` (File.cs) | `text` (string) | RadionuclideDataRead | Tolerant reader: `JsonDocument` with comments and trailing commas; each Nuclides entry deserialised on its own (names ignore case, unknown members collected by `[JsonExtensionData]` and reported). Any bad field skips the whole entry (problem): no Name, a repeat, a non-positive HalfLifeHours/ExposureRateConstant/DoseRateConstant, Lead layers not all given, positive and increasing, a new nuclide without HalfLifeHours, a wrong type, a fit that is empty or incomplete, a fit material not in `ShieldingOptions.CalculationMaterials` (keys trimmed), a material repeated in another case, or changing nothing. `BlockReason` set when the text is not JSON, the root is not an object or Nuclides is not a list. |
| `Compare` | `builtIn`, `before`, `after` | IReadOnlyList<RadionuclideDataChange> | Per nuclide, the fields that differ (HalfLifeHours, ExposureRateConstant, DoseRateConstant, Lead, `Fits.<material>`; "new nuclide"), split into `Fields` (the file's value now applied) and `NoLongerApplied` (the old reader's value rejected, built-in again; "the added nuclide"). `AppliedText` names only `Fields`. |
| `FileStatus` | - | RadionuclideDataFileStatus | Exists, BlockReason/Blocked, Problems, AppliedEntries, Changes, LastWriteTime of the last load. |
| `BlockedMessage` | - | string? | Why NM shielding and NM design reports are blocked (`NmShieldingCalculator.Calculate` fails with it; `ShieldingReportService.Generate` throws `InvalidOperationException` with it for an NM design). |
| `Notice` / `StatusText` | - | string? / string | The notice on the NM panel of the design editor, the Shielding page (NM design selected) and Settings › About: block, the nuclides now changed (shown while the file differs from the old reader's result; not one-time, no stored flag), the first 5 problems. `StatusText` is the Settings line. |
| `AffectedNuclides` / `AppliedNoteFor` | - / `nuclides` | IReadOnlySet<string> / string? | Nuclides in `Changes`; the report line "Radionuclide data file applied from <file last-write date>; values from it: <list>" for the nuclides given (applied values only), or null. |
| `RadionuclideDataReview.Scan` (`RadionuclideDataReview.cs`) | - | List<RadionuclideDataReviewEntry> | Approved NM designs whose sources, then Complete or Signed check-source verifications whose check source, use a nuclide in `Changes`; read-only, nothing re-evaluated; a design whose floorplan can't be read is skipped and counted in the log. Section "Radionuclide data file now read" of the lead-equivalent review list and part of the Shielding page banner count. |

### ReferenceTimes.cs

`Services/ReferenceTimes.cs` · 39 lines

Helpers for the optional time of day (local wall-clock "HH:mm") that goes with a check source's reference date and a shielding verification's survey date, so decay of short-lived nuclides is corrected to the hour. Null means not recorded.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DayOnlyWarning` | - | const string | Warning text shown when decay can only be corrected to the day. |
| `Combine` | `date` (DateTime), `time` (TimeSpan?) | DateTime | Date plus the time of day, or the date unchanged. |
| `IsValid` | `time` (TimeSpan?) | bool | True for null or 00:00 up to (not including) 24:00. |
| `Text` | `time` (TimeSpan?) | string? | "HH:mm" (invariant) or null. |
| `Parse` | `text` (string?) | TimeSpan? | Exact "hh:mm" parse (invariant); anything else null. |
| `DayOnlyProblem` | `nuclide` (string?), `referenceDate` (DateTime?), `referenceTime`, `surveyTime` (TimeSpan?) | string? | The warning when a reference date exists, either time is missing and the nuclide is short-lived (`RadionuclideDataService.Get(...).IsShortLived`); else null. |

### ReportLetterhead.cs

`Services/ReportLetterhead.cs` · 91 lines

Immutable data for the practice brand printed at the top of client PDF reports (name, up to three contact lines, logo PNG bytes) plus the QuestPDF drawing code for it. Report services receive it as plain data, never reading the database or disk. The PDF image is created lazily once per letterhead instance (cached in private fields).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReportLetterhead` (record) | Name (string?), ContactLines (IReadOnlyList<string>), Logo (byte[]?) | - | The brand data; `None` is the empty brand. |
| `CreatorName` | - | string | Trimmed name or "Olympus" (PDF Creator metadata). |
| `IsEmpty` | - | bool | No name, no logo bytes and no contact lines. |
| `LogoImage` (private) | - | Image? | Once: checks the bytes decode as an image with SKCodec, then `Image.FromBinaryData`; null when missing/unreadable (exceptions swallowed). |
| `Compose` | `container` (IContainer), `letterhead` (ReportLetterhead) | void | Draws nothing when there is no image, name or non-blank contact line; otherwise a row with the logo (sized by `LogoSize`) and a column with the name (10.5 pt semibold) and the contact lines (joined with " . " in one line when the total is at most 70 characters, else one per line), under a thin rule. Callers use `ShowOnce()`. |
| `LogoSize` | `png` (byte[]?) | (float Width, float Height) | Reads width/height from the PNG header (bytes 16-23) and fits the aspect ratio inside 144 x 36 points; a square 36 pt when the header is unreadable. |
| `ReadInt` | `b` (byte[]), `at` (int) | int | Big-endian 32-bit read. |

### ShieldingConstants.cs

`Services/ShieldingConstants.cs` · 561 lines

Constants and the core NCRP 147 barrier calculation for radiographic shielding. Declares the JSON model of `shielding-constants.json` (`ArcherParameters`, `WorkloadDistributionConstants`, `ShieldingConstants`), `ShieldingConstantsService` (lazy cached load that also tops the file up with missing distributions, materials and preshielding options and writes it back), the calculator input/output records (`BarrierInputs`, `BarrierResult`) and `ArcherCalculator` (Archer transmission/thickness and the barrier calculation, single or multi-source, with preshielding and a lead equivalent). Used by the design editor, reports, demo data and the CT/NM calculators (`ArcherCalculator.Thickness`).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ArcherParameters` | Alpha, Beta, Gamma (double?) | - | Fit parameters per material; `IsComplete` (JsonIgnore) = alpha > 0, beta set, gamma > 0. |
| `WorkloadDistributionConstants` | - | - | State properties: Name, WorkloadPerPatient (W_norm), PrimaryKermaPerPatient, SecondaryKermaPerPatient, Primary and Secondary fit dictionaries by material. |
| `ShieldingConstants` | - | - | State properties: Source, Notes, WorkloadDistributions, Preshielding (option to material to mm). |
| `ShieldingConstantsService.Current` / `Reload` | - | ShieldingConstants / void | Cached load of the constants file (no lock); reload re-reads. |
| `Distribution` | `name` (string?) | WorkloadDistributionConstants? | Case-insensitive lookup; null for blank. |
| `Parameters` | `distribution` (string?), `primary` (bool), `material` (string?) | ArcherParameters? | The primary or secondary fit for the material in that distribution, or null. |
| `PreshieldingFor` | `option` (string?), `material` (string?) | double? | Tabulated x_pre in mm or null. |
| `PreshieldingOptions` | - | string[] | "None", the file's options, "Custom (mm)" (distinct). |
| `Load` | - | ShieldingConstants | Reads the JSON (unreadable gives a fresh template, file left alone); merges the built-in template: missing distributions, missing materials per distribution, missing preshielding options/materials, and a Steel value left null by the older template (D138; logged as INFO; a number in the file wins); writes the file back (temporary file, then moved over it) when anything was added or the file did not exist (failures logged). |
| `Template` | - | ShieldingConstants | Empty fits for every distribution/material plus NCRP 147 Table 4.6 preshielding (table/chest bucky: lead 0.85 mm, concrete 72 mm, steel 7 mm; cross-table: 0.3 mm, 30 mm and 2 mm). Source NCRP 147 Table 4.6 (Dixon 1994); the receptor must be in the beam (D138). |
| `BarrierInputs` (record struct) | WorkloadDistribution, PatientsPerWeek, WorkloadPerPatient, IsPrimary, Material, Distance, Occupancy, UseFactor, DesignGoal, Preshielding, CustomPreshielding, Kvp, TubeOutput, SecondaryComponent, Sources | - | Inputs for one barrier. |
| `BarrierResult` (record) | RequiredThickness, RequiredLeadEquivalent, Transmission, UnshieldedKerma (double?), PreshieldingUsed (double), Problem (string?), Detail (string), Warning (string?) | - | Outcome; `Ok` is Problem is null. Shared by the radiographic, CT, NM and outside-design paths. |
| `ArcherCalculator.Transmission` | `x`, `alpha`, `beta`, `gamma` (double) | double | B(x) = [(1+b/a) e^(a g x) - b/a]^(-1/g). |
| `ArcherCalculator.Thickness` | `b`, `alpha`, `beta`, `gamma` (double) | double | Inverse Archer equation in mm; 0 for b >= 1. |
| `ArcherCalculator.CustomLeadCredit` (internal delegate), `LegacyCustomLeadCredit`, `EqualTransmissionCustomLeadCredit`, `CurrentCustomLeadCredit` | `customMm`, material fit, lead fit | double (mm Pb) | How the lead-equivalent line credits Custom preshielding (typed in mm of the barrier material). Legacy: the typed mm as mm of lead (before A14-21). In force: the lead thickness of equal transmission by the call's own fits (D124). |
| `ArcherCalculator.UseCustomLeadCredit` (internal) | `rule` | IDisposable | Substitutes the rule for the current async flow (AsyncLocal) until disposed: the legacy comparison of `LeadEquivalentReview` and tests. |
| `ArcherCalculator.CalculateLegacy` (internal) | `i` (BarrierInputs) | BarrierResult | `Calculate` under the legacy rule. |
| `Fit` (private record struct) | Alpha, Beta, Gamma, Source | - | Chosen fit. |
| `GetFit` | `i` (BarrierInputs), `material` (string), `problem` (out string?) | Fit? | With a beam kVp uses NCRP Table A.1 (problem text when absent); otherwise the distribution's complete fit from the constants file; otherwise a "missing alpha/beta/gamma" problem. |
| `Calculate` | `i` (BarrierInputs) | BarrierResult | A single entry in `Sources` is folded into the inputs; two or more go to `CalculateCombined`. Validates patients, distance, occupancy, goal, material and use factor; obtains K1 per patient (primary: tube output x W, or Table 4.5/constants file scaled by W/W_norm; secondary: Table 4.7 or constants file scaled by W/W_norm, with a mammography note), K(0) = K1 x U x N / d^2, then `FromKerma`. |
| `CalculateCombined` | `i`, `sources` (IReadOnlyList<SourceContribution>) | BarrierResult | Runs `Calculate` per source to get its unshielded kerma (a failing source gives "label: problem"), sums K(0), then `FromKerma`. |
| `FromKerma` | `i`, `k0` (double), `steps` (List<string>), `mammoNote` (string?) | BarrierResult | Fit lookup, warnings (Table A.1 on a secondary barrier; molybdenum-anode range), B = P/(T K0), thickness, primary-barrier preshielding credit (x - x_pre, min 0), lead equivalent from the same data source (non-lead materials), notes and step text. |
| `PreshieldingAmount` | `option` (string?), `custom` (double?), `material` (string?), `amount` (out double) | string? | Amount in mm: custom value as typed, or the tabulated value for the material, or 0 (note: no credit taken); null note for none. |

### ShieldingReportService.cs

`Services/ShieldingReportService.cs` · 700 lines

Builds the shielding design summary PDF (US Letter landscape, QuestPDF, Lato font) for one design. `ShieldingReportData` carries site, unit, design, optional floorplan model, the rendered floorplan PNG and the practice letterhead; `CreateData` (UI thread) assembles it and `GeneratePdf`/`Generate` (any thread) lay it out. Every barrier is recalculated from the design inputs with the method's calculator (radiographic Archer, CT DLP, nuclear medicine TG-108, or the outside designer's text) and the working text is printed per barrier; an Approved or Archived design prints the values stored with its barriers instead, with a note when today's calculation differs (`ShieldingReportService.Approved.cs`, A14-29). Sections: header with letterhead, title block, info panels (facility, design, method-specific workload), barrier requirements table (14 columns), NM source locations, floorplan image, occupied areas, per-barrier calculation details, notes, and method/assumptions bullet lists. Static state: culture `C` captured from the current culture at type load and a `_configured` flag.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ShieldingReportData` (record) | Site (Sites), Unit (Units), Design (ShieldingDesign), Floorplan (FloorplanModel?), FloorplanImage (byte[]?) | - | Report inputs plus an init-only `Letterhead` (default none). |
| `CreateData` | `site`, `unit`, `design` | ShieldingReportData | Parses the floorplan JSON, loads its underlay bitmap, renders the floorplan PNG (no grid) or falls back to the design's stored floorplan image, passes null for an empty floorplan, and loads the practice letterhead (`PracticeBrandManager.LoadLetterhead`). UI thread. |
| `Configure` | - | void | Once: sets the QuestPDF Community licence and `ThrowOnMissingTextGlyphs = false`. |
| `BarrierLine` (internal record) | Barrier, Result (BarrierResult), Additional (ThicknessParser.Additional?) | - | One barrier as printed: its result, the additional-shielding result and the init-only `ApprovalNote` (A14-29), printed in red under the barrier table and in the barrier's calculation details. |
| `GeneratePdf` | `data` (ShieldingReportData) | byte[] | Generates into a memory stream. |
| `Generate` | `data`, `output` (Stream) | void | Configures QuestPDF, takes the barriers from `ReportLines`, composes the document (header with once-only letterhead, content sections, footer) and writes the PDF with metadata (title, author, subject, creator). |
| `CalculateBarrier` | `d` (ShieldingDesign), `b` (ShieldingBarrier), `plan` (FloorplanModel?) | BarrierResult | Internal test hook: the result the report would use. |
| `Calculate` | `d`, `b`, `plan` | BarrierLine | Chooses the method: outside design (`OutsideDesign.RequirementFrom`), NM (`NmShieldingCalculator` with the wall's or distance-matched sources and the hourly-check flag), CT (`CtShieldingCalculator` with shares from the plan), else `ArcherCalculator` with combined sources, preshielding, kVp/tube output; for a successful result adds `ThicknessParser.AdditionalNeeded` against the existing thickness. |
| `Header` / `Footer` | `c` (IContainer), `data` | void | Page header (title, design name, site and unit, revision and status) and footer ("Generated <date> by Olympus . Method: ..." and "Page n of m"). |
| `TitleBlock` | `c`, `data` | void | Design name, site/modality/unit/room line and the site address. |
| `InfoPanels` | `c`, `data` | void | Facility and design panels plus one method panel: outside designer, NM (source count, nuclides, patients, hourly check, data sources), CT (procedures, DLPs, contrast factor, kerma at 1 m via `WeeklyKermaAt1m`) or radiographic workload (distribution, N, W, total workload, data source, K_P1/K_sec1 sources). |
| `ResultsTable` | `c`, `lines` (IReadOnlyList<BarrierLine>), `design` | void | "Barrier requirements" table: one row per barrier with geometry, T, U (radiographic primary only), P, preshielding/K1sec/method label, existing thickness, required thickness, lead equivalent (dash for lead barriers) and additional shielding; a failed barrier shows "Not calculated" in red and its problem is listed under the table. |
| `FloorplanSection` | `c`, `data` | void | The floorplan image (max 320 pt high) with a caption about distances, or a "no floorplan" note. |
| `NmSourcesTable` | `c`, `fp` (FloorplanModel) | void | Location, nuclide, activity (MBq and mCi), patients/week, delay, time and source description (vial or patient with body transmission and voiding). |
| `ZonesTable` | `c`, `fp` | void | Area name, description, occupancy T, area type and design goal P for each floorplan zone. |
| `CalculationDetails` | `c`, `lines` | void | A bordered block per barrier with the result headline, every step line of the calculator's detail text ("Note" lines muted) and the additional-shielding sentence and barrier notes. |
| `MethodSection` | `c`, `design` | void | Bullet list of method and assumption text chosen by design kind (outside, NM, CT or radiographic). |
| `Section` | `c`, `title`, `body` (Action<IContainer>) | void | Upper-case heading with rule above the body; `EnsureSpace(110)` keeps a heading with its content. |
| `KeyValuePanel` | `c`, `title`, `rows` | void | Shaded bordered panel of key/value rows ("-" for blanks). |
| `HeaderCell` / `Cell` | container / table, shade (bool) | IContainer | Table header cell styling; body cell with bottom rule, optional zebra fill and `ShowEntire` so rows do not split. |
| `PreshieldLabel` | `b` (ShieldingBarrier) | string | "Custom x mm", the option name, or "None". |
| `Num` | `v` (double?), `format` (string), `suffix` (string) | string | Culture-formatted number with suffix or an em dash. |
| Constants/statics | - | - | Palette (`Ink`, `Muted`, `Rule`, `Fill`, `HeaderFill`, `Warn`), `CtMethodLines`, `NmMethodLines`, `OutsideMethodLines`. |

### ShieldingReportService.Approved.cs

`Services/ShieldingReportService.Approved.cs` · 70 lines

A14-29 (WP-72): the report of an approved design prints the values stored at approval. The working printed is today's.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PrintsStoredValues` | `d` (ShieldingDesign) | bool | True for an Approved or Archived design (`ShieldingManager.IsLockedStatus`) that is not an outside design. |
| `ReportLines` | `d`, `plan` (FloorplanModel?) | List of BarrierLine | Today's `Calculate` per barrier; for `PrintsStoredValues`, each barrier's stored `RequiredThickness` and `RequiredLeadEquivalent` replace today's (Ok, with today's detail and warning) and the additional shielding is worked out from them; a lead equivalent the D124 correction changes keeps today's corrected value (its own note stays). A barrier with nothing stored prints today's result with `NoStoredResultNote` (when today's is Ok). |
| `AsStored` / `SamePrinted` (private) | line, corrected flag / two results | BarrierLine / bool | Builds the printed line; compares the required thickness and lead equivalent as printed ("0.##"), a failed calculation never the same. |
| `ConstantsChangedNote` | `today` (BarrierResult), `material` | string | "The calculation has changed since approval: today's calculation gives X mm (Y mm Pb). The values printed are those stored at approval." (no Pb part for a lead barrier; "no shielding required"; "no result (problem)"). |
| `NoStoredResultNote` (const) | - | string | "No result was stored with this barrier at approval: the values printed are today's calculation." |

### ShieldingReportService.LeadEquivalent.cs

`Services/ShieldingReportService.LeadEquivalent.cs` · 31 lines

The shielding report's lead-equivalent correction notes (WP-01a). The report recalculates at print time, so an affected barrier already prints the corrected value; this adds the `LeadEquivalentReview.CorrectedNote` sentence (print date, value when approved) under the barrier table. Pending and differing barriers print nothing new.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LeadEquivalentCorrection` (internal record) | Barrier, Note | - | One note line. |
| `CorrectionNotes` (internal) | design, `today` (DateTime) | LeadEquivalentCorrection list | The design's `Affected` barriers (`LeadEquivalentReview.Reviewed`) with their note, then one "Thickness text re-read …" note per re-read field (`ThicknessTextReview.Reviewed`). |
| `CorrectionLines` (private) | column, notes | void | "<barrier>: <note>" lines in muted 7.5 pt under the barrier requirements table (after any calculation problems). |

### ShieldingVerificationCalculator.cs

`Services/ShieldingVerificationCalculator.cs` · 407 lines

The pure calculation for a shielding verification (no database or UI). It declares `VerificationEnergy` (the photon energy a verification measures at: a check-source nuclide's transmission curves or an NCRP 147 Table A.1 kVp column), the `PointEvaluation` record and the static `ShieldingVerificationCalculator`. It converts open and shielded readings (net of background, with inverse-square correction and Currie detection limit in count mode) into a transmission, infers a lead equivalent at the check energy, compares it with the specified thickness (pass fraction), and rolls points up to barriers (with the inspection and void-test sections from `ShieldingVerificationSections`) and to the verification. `Evaluate` writes results back onto the model objects. Used by the verification editor view model, the survey planner and tests.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `VerificationEnergy` (sealed partial class) | - | - | A check energy: label, optional note, and three delegates (transmission, thickness, data source) per material |
| `VerificationEnergy` ctor (private) | `label` (string), `note` (string?), `transmission`, `thickness`, `source` (delegates) | - | Stores them; use `ForNuclide`/`ForKvp` |
| `VerificationEnergy.Label` / `Note` | - | string / string? | "Cs-137" or "100 kVp"; a note to print with results (user-entered nuclide values, kVp rounded to the table, molybdenum anode, broad-beam fits) |
| `VerificationEnergy.Transmission` | `material` (string?), `mm` (double) - thickness | double? - transmission 0..1 or null without data | Returns 1 for `mm <= 0`, otherwise the delegate |
| `VerificationEnergy.Thickness` | `material` (string?), `b` (double) - transmission | double? - thickness (mm) | 0 when `b >= 1`; null when `b <= 0` or no data; else the delegate |
| `VerificationEnergy.LeadThickness` | `b` (double) | double? | `Thickness("Lead", b)` |
| `VerificationEnergy.LeadEquivalentOf` | `material` (string?), `mm` (double) | double? - mm Pb | Lead is returned as is (exact name, `ShieldingMaterials.IsLead`, D130); otherwise transmission through the material converted to the lead thickness with that transmission |
| `VerificationEnergy.DataSource` | `material` (string?) | string? | Where the curve comes from, for reports |
| `VerificationEnergy.ForNuclide` | `nuclide` (Radionuclide) | VerificationEnergy | Wraps the nuclide's `Transmission`/`Thickness`/`DataSource`; notes user-entered values |
| `VerificationEnergy.ForKvp` | `kvp` (int) | VerificationEnergy | Chooses the nearest tabulated kVp in `NcrpTableA1.KvpValues` (ties go to the lower); a row without a lead fit (40, 45 kVp) moves to the next row with one (50 kVp, M07-4), never the 35 kVp molybdenum row; builds notes (not tabulated, molybdenum anode, broad beams) and Archer-equation delegates using the table's alpha/beta/gamma |
| `PointEvaluation` (record) | - | - | Fields: Result, Reason, Transmission, InferredLeadEquivalent, SpecifiedLeadEquivalent, BelowDetection, MeetsRequired, ExpectedOpenReading, Warnings |
| `ShieldingVerificationCalculator` (static class) | - | - | The calculation entry points |
| `ShieldingVerificationCalculator.EnergyFor` | `v` (ShieldingVerification), `problem` (out string?) | VerificationEnergy? | X-ray: `ForKvp` when `XrayKvp > 0`, else problem "Enter the beam kVp."; check source: needs a nuclide known to `RadionuclideDataService` else a problem message |
| `ShieldingVerificationCalculator.DecayCorrectedActivityMBq` | `v` | double? - MBq at the survey moment | Null without activity; the raw activity without a reference moment; null for an unknown nuclide; time-aware `ActivityAt` when both reference and survey times exist, otherwise date-only `ActivityAtDay` |
| `ShieldingVerificationCalculator.ExpectedOpenReading` | `v`, `distanceMetres` (double), `tubeOutput` (double?) - mGy/(mA·min) | double? - expected unshielded reading in the reading unit | Null for non-positive distance or count units. X-ray: integrated units only, output x mAs/60 x 1000/d² (µGy) converted via `ReadingUnits.FromMicroGray`. Check source: rate units only, nuclide `AirKermaRate(activity, d)` converted |
| `ShieldingVerificationCalculator.CurrieDetectionLimit` | `backgroundCpm` (double), `countTimeSeconds` (double) | double? - cpm | (2.71 + 4.65 sqrt(background counts)) / minutes; null for non-positive time or negative background |
| `ShieldingVerificationCalculator.EvaluatePoint` | `v`, `barrier`, `p` (point), `energy` (VerificationEnergy?), `energyProblem` (string?), `tubeOutput` (double?), `designEnergies` (IReadOnlyList<VerificationEnergy>?, `DesignEnergy.For`) | PointEvaluation | A lead specification on a non-lead barrier, and a non-lead barrier's required lead equivalent, go through `LeadSpecification` (design energy → wall material → check energy; Incomplete when they can't).  Steps: missing/negative readings -> Incomplete; meter-maximum and day-only-reference warnings; net open (must be above background); inverse-square correction of open reading to the shielded distance (needs both distances); cross-check of the net open reading against the expected value (warning only, beyond `ReferenceTolerancePercent`); detection (Currie in count mode with a count time, otherwise net shielded <= 0 bounded by the background); B = net shielded / open at shielded distance, capped at 1; inferred lead thickness at the energy; specification converted to lead (Pb, or material curve); `meetsRequired` against the barrier's required lead equivalent; result Pass when inferred >= `PassFraction` x specified, Inconclusive when below detection, else Fail; Incomplete with reasons when data are missing |
| `EvaluatePoint.Incomplete` (local) | `reason` (string), `b` (double?) | PointEvaluation | Builds an Incomplete evaluation carrying the warnings list |
| `ShieldingVerificationCalculator.Apply` | `p` (point), `e` (PointEvaluation) | void | Copies the evaluation onto the point; warnings are appended to `ResultReason` as " Warning: ...". |
| `ShieldingVerificationCalculator.Evaluate` | `v`, `design` (ShieldingDesign?) - supplies tube output | void; mutates v, barriers, points | Per barrier: evaluates every point; Thickness section = worst point (none = Not tested); Inspection and void-test sections from `ShieldingVerificationSections`; sets `ThicknessResult`, `InspectionResult`, `VoidThreshold`, and the barrier result via `Combine`. Points whose barrier is missing become Incomplete. Verification: no barriers -> Incomplete; else the worst barrier (an untested worst barrier -> Incomplete with a count) with the reason |
| `ShieldingVerificationCalculator.PointName` | `p`, `points` (List) | string | The point's label or "Point n" by its index |
| `ShieldingVerificationCalculator.Fmt` | `d` (double) | string | "0.#" at >= 10, else "0.##", current culture |

### ShieldingVerificationReportService.cs

`Services/ShieldingVerificationReportService.cs` · 173 lines

Builds the shielding verification report PDF (QuestPDF, Letter landscape) from saved values; it does not recalculate. `CreateData` runs on the UI thread and snapshots the floorplan drawing (with result-coloured point markers and void markers) and the photos as PNG bytes; `Generate`/`GeneratePdf` render on any thread. Declares `VerificationReportPhoto`, `ShieldingVerificationReportData` and the static service. Reads the practice letterhead from `PracticeBrandManager`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `VerificationReportPhoto` (record) | `Caption` (string), `Image` (byte[]?) | - | A photo caption and its PNG bytes |
| `ShieldingVerificationReportData` (record) | `Site`, `Unit`, `Design`, `Verification`, `FloorplanImage` (byte[]?), `Photos` | - | Detached inputs; `Letterhead` init property (default `ReportLetterhead.None`); `Floorplan` (the `VerificationFloorplanSnapshot` drawn) and `FloorplanIsSnapshot` (false: drawn from today's design) init properties (D127) |
| `ShieldingVerificationReportService.CreateData` | `site` (Sites), `unit` (Units), `design` (ShieldingDesign), `verification` | ShieldingVerificationReportData | Takes the floorplan snapshot of a Complete or Signed verification (`DrawnFor`), else the design as it is now (D127); parses its floorplan JSON, loads the underlay, makes markers for points (Pass/Fail/Warning/Pending by result) and voids having coordinates, renders the floorplan PNG (falls back to the imported floorplan image), loads each photo (ordered by SortOrder) and builds its caption from owner kind, barrier, owner label/inspection item name and caption; loads the letterhead |
| `CreateData` photo lambda | `p` (photo) | VerificationReportPhoto | Loads the image via `VerificationPhotoStore.Resolve`, resolves barrier/owner names, joins non-empty parts with " · "; the image is converted to PNG |
| `ShieldingVerificationReportService.Text` (private) | `value` (object?) | string | Em dash for null/blank; doubles as "0.#####"; DateTime as "g"; otherwise ToString |
| `ShieldingVerificationReportService.GeneratePdf` | `data` | byte[] | Generates into a memory stream |
| `ShieldingVerificationReportService.Generate` | `data`, `output` (Stream) | void | Sets the QuestPDF community licence and glyph tolerance, then lays out: header (letterhead once, title, site/unit/date), footer (id, version, status, page n / total), summary lines (record, design reference, unit, surveyor, meter snapshot, check-source or x-ray, settings, signature, notes), then per barrier: specification snapshot, result reason, thickness result, a 5-column point table, inspection items, void test and voids; then the floorplan image and photos. Writes PDF metadata |
| `ShieldingVerificationReportService.ReadingUnitNote` | `v` | string? | `ReadingUnits.ComparisonNote` of the verification's reading unit (A04-22); printed in italics under the measurement settings line, on signed verifications too; null for other units. |
| `ShieldingVerificationReportService.TodaysDesignNote` (const) | - | string | "Plan as of today's design: …", printed under the drawing when `FloorplanIsSnapshot` is false; the heading is then "Current design floorplan", else "Floorplan as surveyed" |
| `ShieldingVerificationReportService.Status` | `v` | string | "Signed", "Complete - unsigned" or "Draft" |
| `ShieldingVerificationReportService.Cell` | `c` (IContainer) | IContainer | Table cell style (bottom border, padding 4) |
| `ShieldingVerificationReportService.Line` | `col` (ColumnDescriptor), `label`, `value` | void | One "label: value" text row with a semibold label |

### ShieldingVerificationSections.cs

`Services/ShieldingVerificationSections.cs` · 220 lines

Pure calculations for the per-barrier sections of a verification: the inspection checklist, the void test (baseline, threshold, suggested voids) and the combination of sections into a barrier result. Declares `SectionResult`, `VoidTestEvaluation`, the static `ShieldingVerificationSections` and the internal `VerificationTextFormat`. Called by `ShieldingVerificationCalculator.Evaluate` and by the editor for live previews.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SectionResult` (record) | `Result` (string), `Reason` (string) | - | One section's result; `IsTested` is true unless Not tested |
| `VoidTestEvaluation` (record) | `Result`, `Reason`, `Baseline`, `BaselineFromPoints`, `Threshold`, `ThresholdBasis`, `SuggestedPoints` | - | Void test outcome plus baseline/threshold in use; `Section` property wraps result and reason |
| `ShieldingVerificationSections` (static class) | - | - | Constants `Thickness`, `Inspection`, `VoidTest` (section names), `DefaultThresholdFactor` = 2, `SpecificationMargin` = 1.1 |
| `ShieldingVerificationSections.EvaluateInspection` | `barrier`, `items` (IEnumerable<ShieldingInspectionItem>) | SectionResult | Counts answered items known to `InspectionItems` (one per code); none -> Not tested; any Fail -> Fail listing them; fewer than all -> Incomplete "n of m"; else Pass |
| `ShieldingVerificationSections.Describe` | `item` | string | Lower-cased label with trimmed notes in brackets |
| `ShieldingVerificationSections.MedianShieldedReading` | `points` | double? | Median of the gross shielded readings that exist; null if none |
| `ShieldingVerificationSections.ExpectedShieldedForSpecification` | `v`, `barrier`, `distance` (double, m), `energy`, `tubeOutput`, `designEnergies` (optional; a lead specification on a non-lead barrier is converted by `LeadSpecification.Resolve`, null when it can't be) | double? | Expected open reading at the distance x transmission of the specified thickness (lead when "Pb"); null when anything is unknown |
| `ShieldingVerificationSections.EvaluateVoidTest` | `v`, `barrier`, `points`, `voids`, `energy`, `tubeOutput`, `defaultDistance` (double, default planner source + detector distances), `designEnergies` (optional) | VoidTestEvaluation | Baseline = barrier's entered baseline else median shielded reading; threshold = lower of factor x baseline and expected reading for the specification x 1.1 + background (at the median shielded distance); points above it are suggested; result: any void -> Fail; entered Pass/Fail; else Not tested |
| `EvaluateVoidTest` names lambda | `x` (void), `i` (int) | string | Void display name with description in brackets |
| `ShieldingVerificationSections.Detail` | `b` | string | " (method, coverage coverage)" text for reasons |
| `ShieldingVerificationSections.Combine` | `thickness`, `inspection`, `voidTest` (SectionResult) | SectionResult | Worst tested section (none tested -> Not tested); reason is the worst section's, prefixed with its name when several were tested, or "x, y pass. <thickness reason>" when all Pass |
| `ShieldingVerificationSections.Fmt` | `d` | string | Delegates to `VerificationTextFormat.Show` |
| `VerificationTextFormat.Show` | `v` (double) | string | Three significant figures for messages (0, whole, 0.#, 0.###, or exponent below 0.01), current culture |

### StartupTasks.cs

`Services/StartupTasks.cs` · 90 lines

Start-up and exit housekeeping that scales with database size: SQLite integrity check, scheduled backup and the asset backup. Started by `App` after the first frame; tests call `RunDeferred`. Holds the last integrity finding in a volatile static.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `StartupTasks` (static class) | - | - | Start-up/exit task runner |
| `StartupTasks.IntegrityProblem` | - | string? | First integrity-check finding (volatile read/write), null when sound or unchecked |
| `StartupTasks.RunOnExit` | `now` (DateTime) | AssetBackupResult? | Runs the exit backup; if one was made, runs the asset backup on the pool within `AssetBackupService.ExitBudget` (+5 s wait); returns its result or null (also null on failure, which is logged) |
| `StartupTasks.RecoverFiles` | - | void | Desktop start-up, synchronous before the sign-in window: first `SeriesSaver.RecoverInterruptedSaves` (A15-22), then `SimulationStore.Default.SweepStaging`, in that order so no sweep can remove the only copy of a registered series. Each step's failure is logged; never throws (except OutOfMemory) |
| `StartupTasks.RunDeferred` | `now` (DateTime) | void | Integrity check (serialised with backups, timed in the log), then the scheduled backup if due; if one ran, starts the asset backup without awaiting it. Never throws (logs everything except OutOfMemory) |

### SyncAttachmentHasher.cs

`Services/SyncAttachmentHasher.cs` · 166 lines

Keeps the sync file registry `SyncAttachments` current off the UI thread (D146): registers files named inside `JsonPaths` columns of queued records, prunes entries whose record no longer names the file, hashes new or changed files (SHA-256, size, modified time) resolved only inside Assets (`GlobalConfig.ResolveAssetFileIn`), marks missing ones. Started after start-up and every 10 minutes (`App.axaml.cs`), stopped on exit.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BatchSize` | - | const 200 | Files hashed per pass |
| `Start` / `Stop` | `every` (TimeSpan) / - | void | Background passes on the thread pool; errors logged |
| `RunPass` | `connection`, `assetsRoot`, `cancel` | int | `RegisterJsonPaths`, `Prune`, `Hash`; returns how many it hashed |
| `RegisterJsonPaths` | `connection` | int | Entries for the paths inside JSON columns of records in the outbox |
| `Prune` | `connection` | int | Removes entries whose owner no longer names the path |
| `Hash` | `connection`, `assetsRoot`, `cancel` | int | Hashes entries without a hash or whose file changed; `Missing` when the file can't be resolved |

### SurveyPlanner.cs

`Services/SurveyPlanner.cs` · 283 lines

Guidance-only planner for check-source shielding verifications (nothing stored). For each barrier and check source it predicts the open reading (air kerma rate of the decayed source at source+detector distance), the shielded reading through the specified barrier, whether it exceeds a detection limit, the minimum and maximum useful activity, the minimum counting time and whether the open reading overloads the meter. Declares `PlannerSource`, `PlannerSettings`, `BarrierPlan` and the static `SurveyPlanner`. Used by the verification editor's planner panel.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PlannerSource` (record) | `Name`, `Nuclide`, `ActivityMBq`, `ReferenceDate`, `InstrumentId`, `ReferenceTime` | - | A candidate check source |
| `PlannerSource.From(TestInstrument)` | `source` | PlannerSource | Builds from an inventory instrument |
| `PlannerSource.From(ShieldingVerification)` | `v` | PlannerSource | Builds from a verification's source snapshot |
| `PlannerSource.ReferenceMoment` | - | DateTime? | Reference date combined with time; null without date |
| `PlannerSource.ActivityMBqOn` | `at` (DateTime), `hasSurveyTime` (bool) | double? | Activity at `at`: raw when no reference date, null for unknown nuclide, date-only decay unless both times exist |
| `PlannerSettings` (class) | - | - | Survey conditions: Date, SurveyTime, ReadingUnit, Background, CountTimeSeconds, DetectionLimit, MeterMaxReading, CountsPerMicroSievertPerHour, SourceDistance, DetectorDistance (default 0.3 m each) |
| `PlannerSettings.SurveyMoment` / `IsCount` | - | DateTime / bool | Date with time; whether the unit is counts |
| `PlannerSettings.From` | `v`, `countTimeSeconds`, `detectionLimit`, `countsPerMicroSievertPerHour`, `sourceDistance`, `detectorDistance` | PlannerSettings | Takes date, time, unit, background and meter maximum from a verification, the rest from arguments |
| `BarrierPlan` (class) | - | - | Result for one barrier: energy label, specified lead equivalent, transmission, activity, expected open/shielded readings, detection limit and basis, Detectable, MinimumActivityMBq, MinimumCountTimeSeconds, MaximumActivityMBq, OverMaximum, Problem, Warnings; `IsSuitable` = detectable and not over maximum |
| `SurveyPlanner.PlanAll` | `barriers`, `source`, `settings`, `design` (ShieldingDesign?, optional) | List<BarrierPlan> | Plans each barrier with its `DesignEnergy.For` |
| `SurveyPlanner.StrongEnough` | `barrier`, `candidates` (IEnumerable<PlannerSource>), `settings`, `designEnergies` (optional) | List<BarrierPlan> | Plans per candidate, keeps suitable ones, weakest activity first |
| `SurveyPlanner.FromInventory` | `instruments` | List<PlannerSource> | Non-retired check sources as planner sources |
| `SurveyPlanner.Plan` | `barrier`, `source`, `settings`, `designEnergies` (optional; a lead specification on a non-lead barrier is converted by `LeadSpecification.Resolve`, a Problem when it can't be) | BarrierPlan | Stops with a Problem for missing nuclide/data, activity, distances, exposure-rate constant, meter response (counts) or unsupported unit; computes open reading, max activity, over-maximum, day-only warning, specification transmission and lead equivalent, detection limit (user value, Currie in count mode, or the background in rate mode), shielded reading, detectability, minimum activity and count time |
| `Plan.Stop` (local) | `problem` (string), `energy` (string?) | BarrierPlan | Early-exit plan with only the problem |
| `SurveyPlanner.MinimumCountTimeSeconds` | `netCpm` (double), `backgroundCpm` (double) | double? - seconds | Solves S·t = 2.71 + 4.65·sqrt(B·t) for t (quadratic in sqrt t); null for rate <= 0 or negative background |
| `SurveyPlanner.Fmt` | `d` | string | "#,0" at >= 100, otherwise 3 significant figures |

### TableImportTypes.cs

`Services/TableImportTypes.cs` · 34 lines

Plain data shapes for the table-import feature (importing a delimited file into a test table): parsed rows and cells, column mapping, a preview plan of changes, the writes to apply, and the `TableCells` abstraction over the table being filled.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TableImportResult` (record) | `Rows`, `Warnings`, `Mapping` | - | Parsed file |
| `ImportedRow` (record) | `Label` (string?), `FileLine` (int), `Cells` (dictionary) | - | One file row |
| `ImportedCell` (record) | `Number` (double?), `Text` (string?), `Ambiguous` (bool) | - | One parsed value; Ambiguous when decimal separators were unclear |
| `TableImportMapping` (record) | `Columns`, `Delimiter` (char); `MatchRowsByLabel` | - | How file columns map to table columns |
| `FileColumnMap` (record) | `FileIndex`, `Header`, `ColumnId` (string?) | - | One file column's mapping (null = unmapped) |
| `TableCells` (interface) | - | - | Read access to the target table: `Stored(row, column)`, `Default(row, column)`, `RowUsed(row)`, `HighestStoredRow`, `RowCount`, `IsOpen` |
| `TableImportPlan` (record) | `Changes`, `NewCount`, `ReplaceCount`, `DroppedRows`, `Notes` | - | Preview of an import |
| `PlannedChange` (record) | `Row`, `Label`, `ColumnId`, `Old`, `New`, `IsDefault`, `Ticked`; `Ambiguous` | - | One change; `IsListed` is true when it replaces a value or a default |
| `CellWrite` (record) | `Row`, `ColumnId`, `Value`; `Ambiguous` | - | A write to apply |
| `TableImportApplication` (record) | `Writes`, `LeftUnticked` | - | What to write and how many changes were unticked |

### TempReportFile.cs

`Services/TempReportFile.cs` · 19 lines

Where a generated report is written to be shown in the document viewer (the Testing tab's View Report, the Shielding Designs tab).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TempReportFile.PathFor` | `fileName` | string | A new path under `%TEMP%\Olympus\Reports\<guid>\` ending in the file name; the folder is created. Every call gets its own folder, so the same report shown twice never overwrites a copy the viewer has open |

### TestReportService.cs

`Services/TestReportService.cs` · 120 lines

The entry point for test report PDFs. Resolves a test session's protocol (stamped suite version, or the legacy protocol for the unit type), builds the report context on the calling thread and renders on the pool; also builds the combined site-visit PDF and default file names. Holds a once-only QuestPDF configuration used by the report renderers.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TestReportService` (static class) | - | - | Test report entry points |
| `TestReportService.ProtocolFor` | `session` (TestSession) | TestProtocol? | If the session has a suite version, resolves its assignment (SQLite errors mean suites are not set up and fall through) and maps it to a protocol; otherwise the legacy protocol for the unit type; null if none |
| `TestReportService.ProtocolOf` | `resolved` (ResolvedSuite), `session` | TestProtocol | Maps the resolved suite (equipment, notes, tests with method, formula-uses-targets flag, unit, decimals, inputs, literal limits, criteria, walkthrough) to the legacy protocol shape |
| `TestReportService.LiteralLimits` | `limits` (SuiteLimits?) | TestLimits? | Parses min/max as invariant-culture numbers, ignoring non-numeric (formula) limits; null when neither is numeric |
| `TestReportService.Configure` | - | void | Sets QuestPDF community licence and tolerates missing glyphs, once |
| `TestReportService.DefaultFileName` | `site`, `unit`, `session` | string | "Site_Unit_TestType_yyyy-MM-dd.pdf" with safe file names |
| `TestReportService.GeneratePdfAsync` | `site`, `unit`, `session`, `options` (RenderOptions), `ct` | Task<byte[]> | Looks up the layout for the session's template version, builds the context asynchronously, renders on the pool |
| `TestReportService.GenerateCombinedPdfAsync` | `reports` (list of site/unit/session), `title`, `options`, `ct` | Task<byte[]> | Throws ArgumentException when empty; builds each report's layout and context, then renders them into one PDF on the pool |

### ThemeService.cs

`Services/ThemeService.cs` · 421 lines

Loads colour themes (JSON) from embedded resources `Themes.*.json` and the user's Themes folder, groups them into Mode (Dark/Light/System) and Colour families ("Nord Dark" + "Nord Light" = "Nord"), and applies one by swapping a resource-dictionary overlay into the Avalonia application. Declares `ThemeDefinition` and the static `ThemeService`; its static constructor loads the themes. Apply and `Changed` must run on the UI thread.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ThemeDefinition` (class) | - | - | Name, Description, BaseVariant ("Dark"/"Light"), Colors (resource key -> colour text), Source (not serialised); `IsLight` property |
| `ThemeService` static ctor | - | - | Calls `Reload()` |
| `ThemeService.UserFolder` | - | string | `<app folder>/Themes` |
| `ThemeService.Options` / `Modes` / `ColourOptions` / `Themes` | - | lists | Theme names (Dark, Light, others A-Z, System); modes; colour families (Olympus then A-Z); all theme definitions |
| `ThemeService.Find` | `name` (string?) | ThemeDefinition? | Case-insensitive lookup of the trimmed name |
| `ThemeService.Reload` | - | void | Reads embedded themes then user files (user files replace by name); rebuilds the option lists; IO errors in the user folder are logged |
| `ThemeService.FamilyName` | `name` (string) | string | Name without trailing " Dark"/" Light"; "Dark"/"Light" are Olympus |
| `ThemeService.NormalizeMode` | `mode` (string?) | string | A known mode or Dark |
| `ThemeService.NormalizeColours` | `colours` (string?) | string | A known family or Olympus |
| `ThemeService.Split` | `legacyName` (string?) | (string Mode, string Colours) | Maps an old single theme name to Mode and Colours |
| `ThemeService.ThemeFor` | `themes`, `colours` (string), `light` (bool) | ThemeDefinition? | The family's theme for the variant (prefers "<family> Dark/Light"), else Olympus's |
| `ThemeService.Normalize` | `theme` (string?) | string | A known option or Dark |
| `ThemeService.ToVariant` | `theme` (string?) | ThemeVariant | Default for System; Light/Dark by the theme's base variant |
| `ThemeService.Changed` | - | event Action | Raised after an overlay is swapped in |
| `ThemeService.Apply(string?)` | `theme` | void | Legacy single-name apply (System delegates to the two-argument overload) |
| `ThemeService.Apply(string?, string?)` | `mode`, `colours` | void | Applies mode and colour family; System mode overlays both variants and follows the OS |
| `ThemeService.Overlay` | `requested` (ThemeVariant), `sets` | void | Builds a ResourceDictionary with theme dictionaries per variant, sets `RequestedThemeVariant`, replaces or adds the overlay in the merged dictionaries, raises `Changed`; does nothing without an Application |
| `ThemeService.Build` | `app`, `theme`, `variant` | ResourceDictionary | Parses colours (invalid or unknown keys logged and ignored), derives alpha variants (75/60/50/30/20/10/5) when the base has such keys, logs missing keys, stores Colors where the base uses Color and immutable brushes otherwise |
| `ThemeService.BaseColours` | `app`, `variant` | Dictionary<string,bool> | Colour/brush keys in the app's own theme dictionaries for the variant (true = Color) |
| `ThemeService.IsReserved` | `name` | bool | Dark, Light or System |
| `ThemeService.Parse` | `json`, `source` | ThemeDefinition? | Deserialises (comments and trailing commas allowed); rejects missing names and "System"; logs |
| `ThemeService.Add` | `themes`, `theme` | void | Inserts by name, replacing earlier |
| `ThemeService.IsOverlay` (internal) | `provider` (object) | bool | True for the dictionary holding the theme in use |
| `ThemeService.Reapply` (internal) | - | void | Applies the last applied mode and colours (or theme name) again, looked up afresh (after the Style changes: the overlay carries the Style's materials) |
| `ThemeService.Palette` (internal) | `colours` (string?), `light` (bool) | Func<string, Color> | The colour tokens of a colour family in dark or light as a lookup, with Olympus.Look/Styles/Theme.axaml as fallback; the Style picker's previews use it |
| `ThemeService.Resolve` (private) | `app`, `themed`, `key`, `variant` | Color | A colour token from the theme being built, else from Olympus.Look/Styles/Theme.axaml; transparent if neither has it |

Since 2.10.0 `Overlay` also adds the Style's material tokens for each themed variant (`UiStyleService.AddMaterials`) to the same dictionary, and `BaseColours` skips the material dictionary, so a theme file cannot set a material token.

### ThicknessParser.cs

`Services/ThicknessParser.cs` · 218 lines

Parses the free-text "Existing"/specified barrier thickness ("1.5", "0.8 mm Pb", "1/16 in", "1 1/2\"") into millimetres and a lead-equivalent flag by the rule of D126, and computes the additional shielding needed. A source-generated regex does the matching. Used by the shielding calculators, the barrier rows and the verification calculator.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ThicknessParser` (static partial class) | - | - | Parser |
| `NumberPattern` / `UnitPattern` / `FootMark` / `LeadGroup` / `LeadStart` / `LeadWord` (private) | - | Regex | Generated, ASCII digits only: the number; a unit word or inch mark; a foot mark; the lead group (Pb/lead with eq/equivalent forms, bare or bracketed); pb/lead letters that aren't the group; later in the text any word starting with pb, or lead as a word of its own |
| `ThicknessParser.TryParse` | `text` (string?), `millimetres` (out double), `isLeadEquivalent` (out bool) | bool | The four-argument overload without the reason |
| `ThicknessParser.TryParse` | `text`, `millimetres` (out), `isLeadEquivalent` (out), `problem` (out string?) | bool | D126; never throws. False with the reason for blank or no number, a thousands comma (`UnreadableNumber`), a letter or mark after the number that is no unit, a foot mark, pb/lead letters after the unit that aren't the lead group, a pb/lead word later in the text (`UnreadableUnit`), a bare number followed by anything but the lead group, trailing text holding another number (`MoreThanOneNumber`), zero denominator, "1 5" or a non-finite number (`NotAThickness`); converts to mm (cm x10, m x1000, inch x25.4; default mm); lead flag only from the lead group after the unit |
| `ThicknessParser.UnreadableUnit` / `UnreadableNumber` / `MoreThanOneNumber` / `NotAThickness` | `text` | string | "can't read the unit in '<text>'" / "can't read the number in '<text>'" / "more than one number in '<text>'" / "no thickness in '<text>'" |
| `ThicknessParser.Additional` (readonly record struct) | `Millimetres` (double), `InLead` (bool) | - | Extra shielding needed; mm and whether it is mm Pb |
| `ThicknessParser.AdditionalNeeded` | `existing` (string?), `required` (double?), `requiredLead` (double?), `material` (string?) | Additional? | Null with no requirement or unreadable text; blank existing = none; a Pb-equivalent existing value on a non-lead material is compared with the required lead; otherwise max(0, required - have) |
| `ThicknessParser.Parse` | `s` (string) | double? | Invariant TryParse after replacing a comma decimal; null when not finite |

### ThicknessTextReview.cs

`Services/ThicknessTextReview.cs` · 175 lines

"Thickness text re-read" (A15-02, D126): saved thickness text whose reading by `ThicknessParser` differs from `LegacyThicknessParser`'s, computed from the text as it is now, never stored. Read-only; drafts are not listed.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ThicknessValue` (readonly record struct) | `Millimetres`, `IsLeadEquivalent` | - | A reading; `ToString` "80 mm" / "0.8 mm Pb" |
| `ThicknessTextChange` (enum) | - | - | `Unreadable`, `LeadChanged`, `ValueChanged` |
| `ThicknessTextReviewEntry` (record) | design id, verification id (null for a design field), date, status, barrier key and name, field, text, `Was`, `Now` (null = unreadable) | - | One re-read field; `Change` |
| `ThicknessTextReview.Reason` | - | string | "Thickness text re-read" (review section and note opening) |
| `ExistingField` / `SpecifiedField` / `RequiredField` | - | string | "Existing", "Specified", "Required (designer)" |
| `Read` / `ReadLegacy` (internal) | `text` | ThicknessValue? | The reading by the rule in force / before it (an exception from the old reader counts as unreadable) |
| `IsReRead` | `text`, `was` (out), `now` (out) | bool | Non-blank text whose two readings differ (readable, lead flag or mm) |
| `Note` | `date`, `text`, `was`, `now` (or an entry) | string | "Thickness text re-read <date> (software correction): '<text>' was read as <old>, now <new or unreadable>" |
| `Describe` | `value` | string | The reading, or "unreadable" |
| `Reviewed` (internal) / `ReviewDesign` | design | list | Each re-read Existing, Specified and Required (designer) field of a design that is not a draft, in barrier order |
| `ReviewVerification` | verification | list | Complete or Signed only: each barrier whose Specified is re-read; the stored result is not re-evaluated |
| `NoteFor` | design, barrier, `today` | string? | The barrier's notes, one line per field; null for none or a draft |
| `Scan` | - | list | Every listed design field (design id order), then every listed verification; only reads |

### UiDensityService.cs

`Services/UiDensityService.cs` · 66 lines

The Density (Settings › Appearance › Density): Comfortable is the layout as designed; Compact overlays smaller values for a fixed list of size tokens (row heights, paddings, gaps). Nothing else changes with it.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `UiDensityService.Comfortable` / `Compact` | - | string | The two option names |
| `UiDensityService.CompactTokens` (internal) | - | dictionary | Size token -> Compact value (double or Thickness, reference canvas px) |
| `UiDensityService.Options` / `Current` | - | list / string | The options; the density in use |
| `UiDensityService.Normalize` | `density` (string?) | string | A known density or Comfortable |
| `UiDensityService.Apply` | `density` (string?) | void | Removes the Compact overlay from the app's merged dictionaries, then adds it again for Compact |

### UiScaleService.cs

`Services/UiScaleService.cs` · 280 lines

Computes one uniform UI scale factor so the interface (designed for 2560x1440 DIPs) fills the screen the same way on every monitor, and persists display settings in `display-settings.json` in the app folder. Declares `DisplaySettings` and the static `UiScaleService`. Overrides: `OLYMPUS_UI_SCALE` env var, then `ScaleOverride`, then automatic x multiplier. Secondary windows follow the main window's scale through `FollowScale`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DisplaySettings` (class) | - | - | State properties: ReferenceWidth/Height (2560x1440), MinScale 0.6, MaxScale 2.5, UserScaleMultiplier, ScaleOverride, StartFullScreen, Theme (mode), Colours, Style ("Modern" by default), ReduceTransparency, Density ("Comfortable" by default); `Sanitize` normalises Style and Density |
| `UiScaleService.Settings` | - | DisplaySettings | Loaded once at type initialisation |
| `UiScaleService.SettingsChanged` / `ScaleChanged` | - | events | After Save; when Update records a different scale |
| `UiScaleService.Save` | - | bool | Sanitises, writes the JSON (error logged, false), raises `SettingsChanged` regardless |
| `UiScaleService.EnvironmentOverridesScale` | - | bool | True when OLYMPUS_UI_SCALE holds a usable (positive number) scale |
| `UiScaleService.CurrentScale` / `LastDetection` | - | double / string | Last scale and a description for the log |
| `UiScaleService.ComputeScale` | `logicalArea` (Size) | double | Forced scale if set; the current scale for an empty area; else min(width ratio, height ratio) x multiplier clamped to Min/Max |
| `UiScaleService.LogicalSize` | `screen` (Screen) | Size | Pixel bounds divided by OS scaling |
| `UiScaleService.Update` | `screen` (Screen?), `clientArea` (Size?) | double | Computes the scale from the screen (or the smaller client area, or the client area alone), records the description, and when the scale changes by >= 0.001 invokes each `ScaleChanged` handler separately, logging handler exceptions |
| `UiScaleService.ApplyScale` | `host` (LayoutTransformControl), `scale` | void | Sets a ScaleTransform layout transform |
| `UiScaleService.FollowScale` | `window`, `host`, `onScale` (Action<double>?) | void | Applies the current scale now and on every change (marshalled to the UI thread) until the window closes |
| `FollowScale.Apply` / `OnScaleChanged` (locals) | `scale` (double) / `sender`, `scale` | void | Apply to the host and callback; handler posts to the UI thread when needed |
| `UiScaleService.GetForcedScale` | - | double? | Env var (invariant parse, > 0) or `ScaleOverride`, clamped to 0.25-4 |
| `UiScaleService.LoadSettings` | - | DisplaySettings | Reads and sanitises the file; writes defaults when missing; falls back to defaults on any error |
| `UiScaleService.Sanitize` | `s` | DisplaySettings | Repairs non-positive numbers, converts a legacy full theme name to mode + colours, normalises Theme/Colours |

### UserNotices.cs

`Services/UserNotices.cs` · 25 lines

A static event hub for notices that must outlive the page that raised them; the main window subscribes and shows toasts. Nothing happens when nobody listens.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `UserNotices` (static class) | - | - | Notice hub |
| `UserNotices.Raised` / `InfoRaised` | - | events | Warning (title, message) and information (title, message, optional Open action) notices |
| `UserNotices.Warn` | `title`, `message` | void | Raises `Raised` |
| `UserNotices.Info` | `title`, `message`, `open` (Action?) | void | Raises `InfoRaised`; may be called from any thread |

### VerificationFloorplanFiles.cs

`Services/VerificationFloorplanFiles.cs` · 121 lines

The image files of a verification's floorplan snapshot (D127), copied into `Assets/Shielding/Verifications/<id>/floorplan-<n>/` (inside the photo folder: backups carry them, deleting the verification removes them, photo clean-up never looks into subfolders).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FolderPrefix` (const) | - | string | "floorplan-". |
| `Copy` | `verificationId`, `source` (snapshot) | snapshot | Copies the floorplan image, underlay and inserted images into a new snapshot folder and returns the snapshot naming the copies (missing files, and files outside Assets, become null: resolved only under Assets, so a file elsewhere is never looked for (WP-67, second review); nothing is copied when no file is named); an I/O failure removes the folder and throws `InvalidOperationException`. |
| `RemoveOthers` | `verificationId`, `keep` (snapshot?) | void | Deletes the verification's snapshot folders that `keep` doesn't use (after an unsigned save); `keep`'s paths are resolved only in `VerificationPhotoStore.Root` (WP-67 second review). |
| `Paths` | `snapshot` | file paths | Every path the snapshot names. |
| `PendingCopies` (class) | `Track(snapshot)`, `Keep()`, `Dispose()` | - | The snapshot folders made during one write; deleted on dispose unless `Keep` was called after the commit. |

### VerificationPhotoStore.cs

`Services/VerificationPhotoStore.cs` · 205 lines

The files behind shielding verification photos under `Assets/Shielding/Verifications/<id>/`, with per-editor staging folders (`_staging/<session>`) for photos added before the first save. Imports, moves staged files into place after a save, removes unreferenced files, and cleans staging. Stored paths are portable (`GlobalConfig.ToStoredAssetPath`). File errors are logged, except when importing.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `VerificationPhotoStore` (static class) | - | - | Constants `FolderName`, `StagingFolderName`; `Extensions` list; `AssetSubfolder` and `Root` properties |
| `VerificationPhotoStore.FolderFor` | `verificationId` (int) | string | The verification's photo folder |
| `VerificationPhotoStore.StagingFolder` | `session` (string) | string | The staging folder for an editor session (safe file name) |
| `VerificationPhotoStore.IsSupported` | `path` | bool | Extension in the supported list |
| `VerificationPhotoStore.Import` | `sourceFile`, `verificationId` (int?), `stagingSession` | string - stored path | Copies the image under a new unique name into the verification folder or staging; throws FileNotFound or InvalidOperation |
| `VerificationPhotoStore.NewFileName` | `sourceFile` | string | `yyyyMMdd-HHmmss-<8 hex>.<ext>` |
| `VerificationPhotoStore.Resolve` | `photo` | string? | Machine path of the photo, only inside `Root` (`GlobalConfig.ResolveAssetFileIn`; a file elsewhere is never opened, shown or put in a report through a stored path, WP-67 second review); null if missing |
| `VerificationPhotoStore.MoveIntoPlace` | `v`, `failed` (out int) | List<ShieldingVerificationPhoto> | For a saved verification, moves staged photos (copies other files under Assets, resolved with `ResolveAssetFileIn(…, assetsRoot)`; a photo outside Assets is not looked for and keeps its path, WP-67) into its folder, avoiding name clashes, updates `FilePath`, returns the changed photos and counts failures (IO errors logged) |
| `VerificationPhotoStore.UndoMove` | `photo`, `originalStoredPath`, `originalFile` | void | Puts a moved staged photo back and restores its stored path when the new path could not be saved |
| `VerificationPhotoStore.RemoveUnreferenced` | `v` | int | Deletes files in the verification folder no photo refers to; returns the count |
| `VerificationPhotoStore.DeleteFolder` / `DeleteFolders` | `verificationId` / ids | void | Deletes photo folder(s) |
| `VerificationPhotoStore.DeleteStaging` | `session`, `keepFiles` (IReadOnlySet<string>?) | void | Deletes an editor's staging folder except kept files |
| `VerificationPhotoStore.CleanStaleStaging` | `age` (TimeSpan), `keepFiles` | int | Deletes staging subfolders last written longer ago than `age`; returns the count |
| `VerificationPhotoStore.DeleteStagingFolder` | `folder`, `keepFiles` | void | Deletes everything, or all but kept files (and the folder only if none kept) |
| `VerificationPhotoStore.IsInside` | `path`, `folder` | bool | `GlobalConfig.IsUnder(path, folder)` |

### UiStyleService.cs

`Services/UiStyleService.cs` · 186 lines

The Style (Settings › Appearance › Style, architecture D121): the list of style recipes, the style in use, and the material tokens (`Olympus.Look/UiStyles/StyleRecipe.cs`, `Material`) made from the palette in use. `Install` puts the materials for Olympus.Look/Styles/Theme.axaml's colours into the app's resources at start-up; `ThemeService.Overlay` adds them for the theme in use.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `UiStyleService.ModernName` / `DefaultName` | - | string | "Modern" (the plain style) / "Crystal" (the default, D333; `DesignSystem` moves older settings to it once) |
| `UiStyleService.All` / `Options` / `Current` | - | recipes / names / recipe | The styles in picker order (Modern, Glass, Deep Glass, Crystal, Skeuomorphic, High Contrast, Flat, Classic, Soft, Bold); the one in use |
| `UiStyleService.Find` / `Normalize` | `name` (string?) | StyleRecipe? / string | Case-insensitive lookup; a known style or the default (Crystal) |
| `UiStyleService.TransparencyReduced` | - | bool | The Reduce transparency setting, or a Remote Desktop session (`IsRemoteSession`: `GetSystemMetrics(SM_REMOTESESSION)` on Windows, false elsewhere) |
| `UiStyleService.Changed` (event) | - | - | Raised after `Apply` changed the style |
| `UiStyleService.Install` | `app` | void | Builds the material dictionary (Dark and Light sets from Olympus.Look/Styles/Theme.axaml's colours) and adds or replaces it in the app's merged dictionaries; called from `App.Initialize` |
| `UiStyleService.Apply` | `style` (string?) | void | Sets the recipe, swaps its style sheet in `Application.Styles`, re-installs the materials and has `ThemeService.Reapply` rebuild the theme overlay; no-op when the style is already in use |
| `UiStyleService.Refresh` | - | void | Rebuilds the current style (after Reduce transparency changed) and raises `Changed` |
| `UiStyleService.Resolve` | `recipe`, `palette`, `light` | ResolvedMaterials | The recipe's colours worked out for a palette, then `Legibility.Guard` against Modern's (Modern itself is returned as it is) |
| `UiStyleService.AddMaterials` (internal) | `target`, [`recipe`], `palette`, `light` | void | Writes the resolved brushes, shadows and corner radii into a resource dictionary |
| `UiStyleService.IsMaterialDictionary` (internal) | `provider` | bool | True for the dictionary `Install` added |

## Services/Dicom

| File | Lines |
|---|---|
| [DicomAnonymiser.cs](#dicomanonymisercs) | 225 |
| [DicomBlackout.cs](#dicomblackoutcs) | 170 |
| [DicomDxWriter.cs](#dicomdxwritercs) | 344 |
| [DicomFileReader.cs](#dicomfilereadercs) | 416 |
| [DicomFolderWalker.cs](#dicomfolderwalkercs) | 48 |
| [DicomHeader.cs](#dicomheadercs) | 101 |
| [DicomHeaderSummary.cs](#dicomheadersummarycs) | 173 |
| [DicomImportWarmUp.cs](#dicomimportwarmupcs) | 64 |
| [DicomMrWriter.cs](#dicommrwritercs) | 340 |
| [DicomPixelLoader.cs](#dicompixelloadercs) | 162 |
| [DicomSeriesLoader.cs](#dicomseriesloadercs) | 216 |
| [DicomSetup.cs](#dicomsetupcs) | 49 |
| [DicomSimulationWriter.cs](#dicomsimulationwritercs) | 372 |
| [DicomTagMap.cs](#dicomtagmapcs) | 79 |
| [FastHeaderReader.cs](#fastheaderreadercs) | 358 |
| [NativePixelReader.cs](#nativepixelreadercs) | 107 |
| [PrivateReconstruction.cs](#privatereconstructioncs) | 233 |
| [SeriesPreloader.cs](#seriespreloadercs) | 78 |
| [SimulatedSeriesGuard.cs](#simulatedseriesguardcs) | 18 |
| [SimulationMarkers.cs](#simulationmarkerscs) | 85 |
| [TechniqueFormat.cs](#techniqueformatcs) | 86 |

### DicomAnonymiser.cs

`Services/Dicom/DicomAnonymiser.cs` · 225 lines

Anonymises copies of DICOM datasets before an image series is saved. Uses fo-dicom's PS3.15 basic profile (retaining long full dates and device identity), then restores technique/geometry/date tags from the source, empties or removes identifying attributes, replaces patient name and ID, removes every private tag except Siemens' reconstruction method/strength with their private creator, and removes any text element (including in sequences) that still contains a part of the original patient name or ID. One instance per series keeps the new UIDs consistent; sources are never changed. Declares `AnonymisationPreview` and `DicomAnonymiser`; used by `SeriesSaver` and `SaveSeriesViewModel`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `AnonymisationPreview` (record) | `Changes` (list of (Field, Action)), `LeftoverHits` (list of strings) | - | What a sample file's anonymisation does, and leftover patient text found |
| `DicomAnonymiser` (sealed class) | `patientNameReplacement` (string) | - | Constants `TestSeriesName` "PHANTOM", `ArtifactName` "ANON", `Method` (the de-identification method text) |
| `DicomAnonymiser` ctor | `patientNameReplacement` (string) | - | Ensures fo-dicom is initialised; builds the basic-profile anonymizer retaining long full dates and device identity |
| `DicomAnonymiser.LeftoverHits` | - | IReadOnlyList<string> | Fields removed by the leftover check across every dataset anonymised so far |
| Static tag tables | - | - | `Identifying` (always removed/emptied), `EmptiedNotRemoved` (type 2 tags emptied), `Kept` (dates, device, geometry and technique restored from the source), `TextVrs` (LO, SH, ST, LT, UT, PN, UC searched by the leftover check) |
| `DicomAnonymiser.SourceUidHash` | `seriesInstanceUid` (string) | string - 64 lower-case hex | SHA-256 of the trimmed ASCII UID, stored instead of the UID |
| `DicomAnonymiser.Anonymise` | `source` (DicomDataset) | DicomDataset - anonymised clone | Clones, anonymises in place, removes private tags, puts back the kept Siemens reconstruction elements and `Kept` tags, empties/removes `Identifying` tags, runs the leftover removal (recording hits), then sets PatientName to the replacement, PatientID to "OLY-" + 8 hex of a hash of the (already anonymised) Study UID, PatientIdentityRemoved YES and the method text |
| `DicomAnonymiser.Preview` | `sample` (DicomDataset) | AnonymisationPreview | Runs a throw-away anonymiser on the sample and compares each top-level element: Replaced with name / Replaced / Removed / New UID / Kept (private Siemens elements are named "Reconstruction method (gggg,eeee)"); unchanged elements are omitted; pixel data skipped |
| `DicomAnonymiser.Text` | `ds`, `tag` | string | The string value or empty |
| `DicomAnonymiser.KeptPrivateName` | `tag` | string | Preview label for a kept private creator, method or strength element |
| `DicomAnonymiser.KeepReconstruction` | `source`, `result`, `patterns` | void | Re-adds the Siemens private creator and method/strength elements (creators first); a method containing patient text is not added and is recorded as a leftover hit |
| `DicomAnonymiser.PatientPatterns` (two overloads) | dataset, or `name` (string?), `id` (string?) | List<string> | Name parts of 3+ characters (split on ^ space = ,) and the trimmed patient ID if 3+ characters, distinct, case-insensitive |
| `DicomAnonymiser.ContainsPatientText` | `text`, `patientName`, `patientId` (strings) | bool | True when the text contains any pattern (name parts and ID of 3+ characters anywhere; 2-character name parts as whole words only) (used to avoid defaulting header text into stored values) |
| `DicomAnonymiser.RemovePrivate` | `ds` | void | Removes private tags, recursing into sequence items |
| `DicomAnonymiser.RemoveLeftovers` | `ds`, `patterns` | List<string> | Removes text-VR elements containing a pattern (not PatientName/PatientID), recursing into sequences; returns "(gggg,eeee) Name" per removal |

### DicomBlackout.cs

`Services/Dicom/DicomBlackout.cs` · 170 lines

Covers burned-in text in a saved copy before anonymisation: decides whether a series needs black-out, suggests rectangles for ultrasound, and applies a plan by setting pixels under the rectangles to the minimum stored value. Compressed input is decoded to Explicit VR Little Endian first, uncompressed YBR is converted to RGB, and Burned In Annotation becomes NO. Declares `BlackoutRect`, `BlackoutPlan` and static `DicomBlackout`. Used by `BlackoutEditorViewModel`, `SaveSeriesViewModel` and `SeriesSaver`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BlackoutRect` (readonly record struct) | `X`, `Y`, `Width`, `Height` (int) | - | Pixel rectangle (x = column, y = row) |
| `BlackoutPlan` (record) | `AllFrames`, `PerFrame` (frame index -> rectangles) | - | The plan; `None` is empty |
| `BlackoutPlan.For` | `seriesFrame` (int) | IReadOnlyList<BlackoutRect> | All-frame rectangles plus that frame's own |
| `DicomBlackout.RequiresBlackout(DicomHeader)` / `(DicomDataset)` | header or dataset | bool | Whether the series may carry burned-in text (see `Requires`) |
| `DicomBlackout.Requires` | `burnedIn`, `modality`, `sopClass`, `imageType` (string?) | bool | True for Burned In Annotation YES; modality US always; absent flag with US/XA/RF/SC/OT; Secondary Capture SOP class; Image Type containing SECONDARY or SCREEN |
| `DicomBlackout.SuggestFromUltrasoundRegions` | `ds` | IReadOnlyList<BlackoutRect> | Bounding box of the ultrasound regions; returns up to four rectangles above, below, left and right of it; empty without regions or size |
| `DicomBlackout.Apply` | `source` (DicomDataset), `firstFrameIndex` (int), `plan` | DicomDataset - new copy | Transcodes encapsulated data (or clones), reads pixel format, converts uncompressed YBR to RGB, writes the minimum stored value (signed mono: -2^(bitsStored-1), else 0) into every rectangle for every frame (per-frame rectangles by `firstFrameIndex + frame`), rebuilds the pixel data, updates frame count and photometric interpretation, sets Burned In Annotation NO; throws `DicomPixelException` for unsupported bit depths/YBR |
| `DicomBlackout.ToRgb` | `data` (IByteBuffer), `photometric` (string), `planar` (bool), `cols` (int) | IByteBuffer | Converts a YBR_FULL / YBR_FULL_422 / YBR_PARTIAL_422 frame to interleaved RGB; throws for others |
| `DicomBlackout.Write` | `bytes`, `offset`, `size`, `value` (long) | void | Writes `value` little-endian into `size` bytes |

### DicomDxWriter.cs

`Services/Dicom/DicomDxWriter.cs` · 344 lines

Writes a Sim Rad radiograph (`RadiographResult`) as one study of three series (D14): DX for presentation (12-bit, LOG, inverted), DX for processing (16-bit, LIN) and the X-Ray Radiation Dose SR (TID 10001: DAP, Dose (RP), kVp, exposure, SID, field area, organ and effective doses as `99OLYMPUS` codes, entrance kerma), with the technique tags (EI, DI, grid, filtration), the simulation markers and the burned-in band.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DxDicomRequest(radiograph, unitModelName, studyDescription, outputFolder)` | init: `StudyDateTimeUtc`, `StudyKey`, `FirstSeriesNumber` | record | What to write. |
| `WriteAsync(request)` | | `DxDicomResult` | Writes the three files into an empty folder; returns the UIDs and paths. |

### DicomFileReader.cs

`Services/Dicom/DicomFileReader.cs` · 416 lines

Reads DICOM headers without pixel data and never throws for a bad file (it returns a skip reason). `Read` tries `FastHeaderReader` first and falls back to fo-dicom (`ReadWithFoDicom`); `BuildHeader` turns any dataset into a `DicomHeader`; `ReadTags` lists every element for the header tab. Declares `DicomReadResult`, `DicomTagRow` and static `DicomFileReader`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DicomReadResult` (record) | `Header` (DicomHeader?), `SkipReason` (string?) | - | Exactly one is set |
| `DicomTagRow` (record) | `Tag`, `Name`, `Vr`, `Value`; `Depth`, `Group`, `IsBinary`, `IsSequence`, `IsUnnamed` | - | One header-tab row |
| `DicomFileReader.Read(string)` | `path` | DicomReadResult | Header only (no decode) |
| `DicomFileReader.Read(string, bool, out ImageFrame?)` | `path`, `decode` (bool), `frame` (out) | DicomReadResult | DICOMDIR is skipped with a reason; otherwise the fast reader (optionally decoding a cheap single uncompressed frame), falling back to fo-dicom |
| `DicomFileReader.UseFastReader` | - | bool | Switch off in tests comparing readers |
| `DicomFileReader.ReadWithFoDicom` | `path` | DicomReadResult | Opens with fo-dicom (large values left in file); maps exceptions to "Not a DICOM file", "File is truncated or unreadable" or "Could not open/read: ..."; builds the header |
| `DicomFileReader.IsNotDicom` | `e` (DicomFileException) | bool | Message sniffing for preamble/DICM errors |
| `DicomFileReader.BuildHeader(string, DicomFile)` | `path`, `file` | DicomHeader | Takes transfer syntax and the pixel data position/size of the file buffer |
| `DicomFileReader.BuildHeader(...)` (internal) | `path`, `ds`, `metaSopClass`, `syntax`, `hasPixelData`, `pixelOffset`, `pixelLength`, `simulationCreatorSeen`, `reconstruction` | DicomHeader | Populates every header field (kind Image/Rdsr/Other, identity, device, dose and technique via `DicomTagMap`, image info, native pixel location, simulation flag) |
| `DicomFileReader.IsRdsr` | `ds`, `sop` | bool | RDSR SOP class, or an enhanced/comprehensive SR whose first concept name code is 113701 |
| `DicomFileReader.NativePixelsOf` | `ds`, `syntax`, `offset`, `length` | NativePixels? | Location and layout of uncompressed little-endian pixel data; null when unknown, encapsulated, deflated or big-endian |
| `DicomFileReader.ImageInfo` | `ds`, `reconstruction` | DicomImageInfo | Geometry (pixel or imager spacing), position/orientation, rescale, window, photometric, technique |
| `DicomFileReader.TechniqueTags` | - | (Name, Tag)[] | kVp, mA, Exposure, CTDIvol, Kernel, Slice thickness, Pitch, FOV, TR, TE, TI, Flip angle, Sequence, Coil, Field strength |
| `DicomFileReader.Technique` | `ds`, `reconstruction` | IReadOnlyDictionary<string,string> | Non-empty technique values plus the private-block reconstruction |
| `DicomFileReader.Radionuclide` | `ds` | string? | Code meaning of the first radionuclide, else the radiopharmaceutical name |
| `DicomFileReader.ReadTags` | `path` | IReadOnlyList<DicomTagRow> | Opens skipping large tags and lists meta info and dataset rows; throws on unreadable files |
| `DicomFileReader.AddRows` | `rows`, `ds`, `depth`, `group` | void | One row per element; sequences add a summary row then nested rows |
| `DicomFileReader.GroupOf` | `tag` | string | Heading by group number (Private, File information, Identification, Patient, Acquisition, Position, Image, Pixel data, Other) |
| `DicomFileReader.ValueText` | `ds`, `item`, `isBinary` (out) | string | Text of a value; binary VRs and fragment sequences shown by size; multi-valued numerics joined with backslash |
| `DicomFileReader.BinaryText` | `bytes` (long) | string | "Binary, n bytes" |
| `DicomFileReader.Text` | `ds`, `tag` | string? | Trimmed string value, null when absent, empty or unreadable |
| `DicomFileReader.Int` | `ds`, `tag` | int? | Rounded numeric value |
| `DicomFileReader.Doubles` | `ds`, `tag` | double[]? | Backslash-separated invariant-culture doubles; null if any part fails |
| `DicomFileReader.Date` | `ds`, `tag` | DateTime? | Parses yyyyMMdd |

### DicomFolderWalker.cs

`Services/Dicom/DicomFolderWalker.cs` · 48 lines

Lists the files under a folder for DICOM import with a manual recursive walk. A folder that cannot be read (no permission, vanished, I/O error) is added to the skipped list (path and reason) and the walk continues, so one locked folder no longer fails the import; the import reports it with its skipped files.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FolderUnreadable` | - | string | Start of the skipped reason: "Folder could not be read: ". |
| `Files` | `root` (string), `skipped` (List<SkippedFile>), `ct` | List<string> | All files below `root`, folder by folder; an `UnauthorizedAccessException` or `IOException` from a folder adds a `SkippedFile` and logs a warning. |
| `Files` (internal) | as above plus `enumerateFiles`, `enumerateFolders` (Func<string, IEnumerable<string>>) | List<string> | The same with the two folder reads injected (tests). |

### DicomHeader.cs

`Services/Dicom/DicomHeader.cs` · 101 lines

Plain data records for what Olympus reads from a DICOM header: `DicomHeader` (identity, device, dose and technique values, patient fields held only in memory), `NativePixels` (where uncompressed pixel data sits in a file) and `DicomImageInfo` (geometry, pixel format and technique). Shared by the import plan and the viewer.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DicomHeader` (sealed record) | - | - | Properties: Kind ("Image"/"Rdsr"/"Other"), FilePath, SopClassUid, TransferSyntaxUid/Name, IsLossy, Study/Series/Sop UIDs, Modality, device fields, SeriesDescription, BurnedInAnnotation, ImageType, StudyDescription, IsSimulated, StudyDate, SeriesNumber, InstanceNumber, PatientName, PatientId, FrameCount, dose/technique numbers (Kvp, Mas, ExposureTimeMs, Ctdivol, Dlp, Kap, Kar, OrganDose, EntranceDose, CompressionForce, BodyPartThickness), Radionuclide, AdministeredActivity, Image, NativePixels |
| `NativePixels` (record) | `Offset`, `Length` (long), `BitsAllocated`, `HighBit`, `SamplesPerPixel` (int) | - | Location and layout of uncompressed pixel data |
| `DicomImageInfo` (record) | `Rows`, `Columns`, `RowSpacingMm`, `ColumnSpacingMm`, `Position`, `Orientation`, `SliceThicknessMm`, `SliceLocation`, `Photometric`, `BitsStored`, `Signed`, `RescaleSlope`, `RescaleIntercept`, `RescaleType`, `WindowCentre`, `WindowWidth`, `BurnedInAnnotation`, `Technique`; `PatientOrientation` init property | - | Geometry and display values of an image |

### DicomHeaderSummary.cs

`Services/Dicom/DicomHeaderSummary.cs` · 173 lines

Builds the short, sectioned header summary the DICOM Viewer's Header tab opens on (Series, Device, Technique, Dose, Image). Pure: reads only the in-memory `DicomHeader`, never the file, and never the patient name or ID. Declares `HeaderSummaryRow`, `HeaderSummarySection` and the static `DicomHeaderSummary`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `HeaderSummaryRow` (record) | `Label`, `Value` (string), `IsWarning` (bool) | - | One labelled value; warning for e.g. lossy compression or burned-in text |
| `HeaderSummarySection` (record) | `Title`, `Rows` | - | A titled group |
| `DicomHeaderSummary.Build` | `header`, `sliceNumber` (int, 1-based), `sliceCount` (int), `positionText` (string) | IReadOnlyList<HeaderSummarySection> | Series, Device, Technique, Dose sections, plus Image when the header has image info; empty rows and sections are left out |
| `DicomHeaderSummary.ToText` | `sections` | string | Title lines followed by tab-separated "Label\tValue" lines, a blank line between sections |
| `DicomHeaderSummary.SeriesRows` | `header`, `sliceNumber`, `sliceCount` | List<HeaderSummaryRow> | Description, modality, study date (ISO), study description, series number, "n of m" |
| `DicomHeaderSummary.DeviceRows` | `header` | List<HeaderSummaryRow> | "Manufacturer Model", station, serial number |
| `DicomHeaderSummary.TechniqueRows` | `header` | List<HeaderSummaryRow> | The image's technique entries (except CTDIvol) in `TechniqueFormat.CornerOrder`, values formatted by `TechniqueFormat.Value`; empty without image info |
| `DicomHeaderSummary.DoseRows` | `header` | List<HeaderSummaryRow> | CTDIvol, KAP (Gy·cm²), organ and entrance dose (mGy), exposure time (ms), compression force (N), body part thickness (mm), radionuclide, administered activity (MBq) |
| `DicomHeaderSummary.ImageRows` | `header`, `image`, `positionText` | List<HeaderSummaryRow> | Matrix, pixel spacing, slice position, bits stored, rescale slope/intercept (+type), photometric, transfer syntax (warning when lossy), burned-in annotation (warning when YES) |
| `DicomHeaderSummary.AddSection` / `AddNumber` / `Add` | list and values | void | Helpers that skip empty rows/sections and format numbers with a unit |
| `DicomHeaderSummary.Number` | `value` (double) | string | "0.######" in the current culture |

### DicomImportWarmUp.cs

`Services/Dicom/DicomImportWarmUp.cs` · 64 lines

Runs the import pipeline once on a small synthetic CT series in the background the first time a viewer opens, so the first real import does not pay for JIT compilation. Writes the files to a temp folder, scans and preloads them, loads a frame the on-demand way, clears the frames and deletes the folder. Started by `DicomViewerViewModel`; disabled in tests.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DicomImportWarmUp` (static class) | - | - | Warm-up runner (48 slices of 64 px) |
| `DicomImportWarmUp.Enabled` | - | bool (internal) | Off in the test suite |
| `DicomImportWarmUp.Completion` | - | Task | The warm-up task, completed when not started or disabled |
| `DicomImportWarmUp.Start` | - | Task | Starts it once per session (interlocked flag) on the pool and returns at once |
| `DicomImportWarmUp.RunAsync` | - | Task | Writes a synthetic CT series, scans it, preloads, decodes frame 0 per series via `DicomPixelLoader.Load`, clears the frame store; IO/DICOM/InvalidOperation errors are logged; always deletes the temp folder |

### DicomMrWriter.cs

`Services/Dicom/DicomMrWriter.cs` · 340 lines

Writes a Sim Rad MR study (`MrStudyResult`) as MR Image Storage, one file per slice per series in `<folder>/<series 3 digits>/<instance 4 digits>.dcm`, one study and frame of reference. Magnitudes are scaled so each series' 99.9th percentile is 4000 (12 bits, clipped at 4095, no rescale); the ADC map is stored in 10⁻⁶ mm²/s. Geometry follows the pipeline's slice plane (tilted by the pitch). Technique tags per kind (scanning sequence and variant, TR/TE/TI, flip, echo train, field and frequency, acquisition matrix, phase-encode direction COL for AP and ROW for LR, parallel factor); DWI carries b-value and directionality (NONE at b = 0, ISOTROPIC for trace), ADC and processed SWI are DERIVED. Image Comments hold the scale note, the series' source and its unsourced parameters. Simulation markers and band as for DX. MR Acquisition Type is 3D for a 3D series (the SWI slab; sequence name `*swi3d1`), 2D otherwise. In-plane Phase Encoding Direction is COL for anterior–posterior and ROW for left–right phase, with Acquisition Matrix `freq\0\0\phase` and `0\freq\phase\0`: checked against dcm2niix's reading and real Siemens headers (2026-12-03).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `MrDicomRequest(study, …, outputFolder)` | init: `StudyDateTimeUtc`, `StudyKey`, `FirstSeriesNumber` | record | What to write. |
| `WriteAsync(request)` | | `MrDicomResult(StudyUid, FrameOfReferenceUid, Series)` | Writes every series into an empty folder. |

### DicomPixelLoader.cs

`Services/Dicom/DicomPixelLoader.cs` · 162 lines

Decodes one frame of a DICOM file into an `ImageFrame` (float values in modality units, optional RGB). Uncompressed greyscale is read directly by `NativePixelReader`; everything else goes through fo-dicom (compressed data is transcoded one frame at a time with the native codecs). Declares `DicomPixelException` (message shown to the user) and static `DicomPixelLoader`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DicomPixelException` (class) | `message` (string), `inner` (Exception?) | - | A frame that could not be decoded |
| `DicomPixelLoader.CodecsAvailableProbe` | - | Func<bool> (internal) | Whether native codecs loaded; replaceable by tests |
| `DicomPixelLoader.SingleFrame` | `source` (DicomDataset), `frame` (IByteBuffer) | DicomDataset | Uncompressed one-frame copy of the dataset around a decoded frame (RGB samples interleaved, YBR relabelled RGB) |
| `DicomPixelLoader.Load` | `header` (DicomHeader), `frameIndex` (int) | ImageFrame | Throws when the header has no image; tries the native reader then `LoadWithFoDicom` |
| `DicomPixelLoader.TryLoadFast(header, frameIndex)` | header, int | ImageFrame? | Native-reader frame or null (never throws) |
| `DicomPixelLoader.TryLoadFast(header, info, open)` | header, `info`, `open` (SafeFileHandle) | ImageFrame? | Frame 0 through an already-open file handle |
| `DicomPixelLoader.LoadWithFoDicom` | `header`, `frameIndex` | ImageFrame | Opens the file, decodes just the requested frame for encapsulated syntaxes (codec errors become "Codec not available for ..." or "Could not decode ..."), creates pixel data, builds float values (greyscale: stored x slope + intercept; colour: packed RGB plus luma), throws `DicomPixelException` for a missing frame or file errors |
| `DicomPixelLoader.Frame` | `header`, `info`, `w`, `h`, `values`, `rgb` | ImageFrame | Wraps values with spacing, position, orientation, units ("HU" for CT/HU rescale non-colour), header window and MONOCHROME1 inversion |

### DicomSeriesLoader.cs

`Services/Dicom/DicomSeriesLoader.cs` · 216 lines

Scans files, folders (recursively, through `DicomFolderWalker`: an unreadable folder becomes a skipped entry), a DICOMDIR's folder and ZIP files, reads each header in parallel, groups image files into series (by Series UID, or the file path when it is missing) sorted by slice position (or by instance number when positions are unusable), and optionally decodes uncompressed single-frame images during the scan up to a memory budget. Runs on the pool; bad files become skipped entries. Declares `SkippedFile`, `ImportedSeries`, `SeriesScanResult` and static `DicomSeriesLoader`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SkippedFile` (record) | `Path`, `Reason` | - | A file not imported, with a readable reason |
| `ImportedSeries` (record) | `SeriesUid`, `Modality`, `Description`, `PatientName`, `StudyDescription`, `StudyDate`, `Slices`, `FrameCount`, `Warnings`; `IsSimulated` | - | One series found by an import; constants `SimulatedRefusal`, `SimulatedSaveRefusal` |
| `ImportedSeries.FrameAt` | `index` (int, 0-based) | (DicomHeader, int) | The file and frame at a viewer index, walking the slices (multi-frame objects count all their frames); throws ArgumentOutOfRange |
| `SeriesScanResult` (record) | `Series`, `Skipped`, `TempFolders` | - | Result of a scan, with extracted ZIP folders to delete later |
| `DicomSeriesLoader.SortedByInstance` | - | string | Warning text for the fallback ordering |
| `DicomSeriesLoader.ScanAsync` | `paths`, `filesRead` (IProgress<int>?), `ct`, `preloadBudgetBytes` (long) | Task<SeriesScanResult> | Runs `Scan` on the pool |
| `DicomSeriesLoader.Scan` | same | SeriesScanResult | Wraps `ScanInto`; on cancellation or failure deletes the ZIP folders extracted so far and rethrows |
| `DicomSeriesLoader.ScanInto` | `paths`, `filesRead`, `temps`, `ct`, `preloadBudgetBytes` | SeriesScanResult | Expands paths (folder, DICOMDIR's folder, ZIP extracted to a temp folder, file; "File not found" otherwise), reads headers with `Parallel.For` in file order (optionally decoding frames until the budget is spent), turns results into series or skipped entries ("Not an image (kind)"), groups and orders series by study date then description, and fills the frame store of `SeriesPreloader` |
| `DicomSeriesLoader.Build` | `slices` (List<DicomHeader>) | ImportedSeries | Sorts by position along the slice normal then instance number when positions and orientations are usable, else by instance number then path (adding the warning); description from the header, "Series n" or "Series"; sums frames; flags simulated |
| `DicomSeriesLoader.PositionsUsable` | `slices` | bool | All slices have a 3-value position and the same 6-value orientation (within 0.01) |
| `DicomSeriesLoader.Dot` | `a`, `b` (double[]) | double | 3-vector dot product |

### DicomSetup.cs

`Services/Dicom/DicomSetup.cs` · 49 lines

One-time fo-dicom initialisation. Registers the native transcoder from fo-dicom.Codecs so compressed pixel data can be decoded; if that fails it uses the default services and `CodecsAvailable` is false.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DicomSetup` (static class) | - | - | Initialiser (lock-guarded) |
| `DicomSetup.CodecsAvailable` | - | bool | False when the native codecs could not be registered |
| `DicomSetup.EnsureInitialised` | - | void | Builds the fo-dicom set-up once (double-checked lock); on failure logs and builds without the native transcoder |

### DicomSimulationWriter.cs

`Services/Dicom/DicomSimulationWriter.cs` · 372 lines

Writes a simulated `CtImageVolume` as a CT Image Storage series, one `.dcm` per slice. It is the only class that writes the simulation markers (Synthetic Data YES, Image Type DERIVED\SECONDARY\AXIAL\SIMULATED, patient SIMULATED^PHANTOM, a SIM- device serial, Contributing Equipment sequence, fresh 2.25 UIDs, a burned-in band reading SIMULATED, and a private block "OLYMPUS SIMULATION" at group 0033 with the study fingerprint JSON and, for iterative reconstructions, profile/method/strength). Pixels are unsigned 16-bit with slope 1 and intercept -1024. Declares `SimulationDicomRequest`, `SimulationReconstructionInfo`, `SimulationDoseInfo`, `SimulationDicomResult` and static `DicomSimulationWriter`; called by `SimulationJobs`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SimulationDicomRequest` (record) | `Volume`, `UnitModelName`, `Kv`, `Mas`, `Kernel`, `PatientPosition`, `StudyDescription`, `SeriesDescription`, `FingerprintJson`, `OutputFolder`; `StudyDateTimeUtc`, `Dose`, `ImageComments`, `Reconstruction` | - | What to write and where |
| `SimulationReconstructionInfo` (record) | `Method`, `Profile` (strings), `Strength` (int 1-5) | - | Iterative reconstruction recorded in the private block |
| `SimulationDoseInfo` (record) | `CtdiVol`, `TubeCurrentMa`, `ExposureTimeMs`, `SingleCollimationWidthMm`, `TotalCollimationWidthMm`, `SpiralPitchFactor` | - | Dose and acquisition fields, each written only when set |
| `SimulationDicomResult` (record) | `Folder`, `Files`, `StudyUid`, `SeriesUid`, `PatientId`, `DeviceSerial` | - | Files written and identifiers generated |
| Public constants and tags | - | - | `BurnedInBandRows` 9, `BandTextColumn` 2, `MinimumSize` 12, `RescaleInterceptHu` -1024, default window 40/400 HU, `BandStoredValue` 4095, `PrivateBlockCreator`, `FingerprintTag` (0033,1001), `ReconstructionProfileTag` (0033,1011), `ReconstructionMethodTag` (0033,1012), `ReconstructionStrengthTag` (0033,1043) |
| `DicomSimulationWriter.WriteAsync` | `r` (request), `slicesDone` (IProgress<int>?), `ct` | Task<SimulationDicomResult> | Validates, creates the output folder (throws IOException if it exists and is not empty), generates study/series/frame-of-reference UIDs and patient ID/serial with a shared random suffix, and saves each slice as `NNNN.dcm`, checking cancellation between slices and reporting progress |
| `Identifiers` (private record) | `Study`, `Series`, `FrameOfReference`, `PatientId`, `Serial` | - | Identifiers shared by all slices |
| `DicomSimulationWriter.Uid` | - | string | New 2.25 UUID-derived UID |
| `DicomSimulationWriter.Validate` | `r` | void | Throws ArgumentException for no slices, size outside 12..65535, pixel count mismatch, unknown patient position, empty folder, non-ASCII or over-long kernel, non-ASCII comments, bad reconstruction info |
| `DicomSimulationWriter.IsAscii` | `s` (string?) | bool | All characters printable ASCII |
| `DicomSimulationWriter.BuildSlice` | `r`, `ids`, `whenUtc`, `slice` (int) | DicomDataset | Builds one slice: markers, identity, dates (UTC), technique (kVp, mAs, kernel, comments, dose), geometry (FOV, thickness, spacing, position per slice, orientation 1,0,0,0,1,0), rescale and window, Contributing Equipment, private block, pixels |
| `DicomSimulationWriter.AddDose` | `ds`, `d` (SimulationDoseInfo) | void | Adds tube current, exposure time (rounded), collimation widths, pitch, CTDIvol with its IEC Head/Body phantom code sequence |
| `DicomSimulationWriter.ContributingEquipment` | `whenUtc` | DicomDataset | The "Modifying Equipment" item describing the simulation |
| `DicomSimulationWriter.ProgramVersion` | - | string | "Olympus x.y.z" from the assembly version |
| `DicomSimulationWriter.AddPixels` | `ds`, `v` (CtImageVolume), `slice` | void | 16-bit MONOCHROME2 pixel module; stored = round(HU + 1024) clamped to 0..65535 (NaN becomes 0); burns the band; little-endian bytes into the pixel data |
| `DicomSimulationWriter.BurnBand` | `stored` (ushort[]), `columns` (int) | void | Fills the top 9 rows with 4095 and draws the 5x7 letters of SIMULATED in stored 0, clipped at the right edge |
| `DicomSimulationWriter.Ds` | `value` (double) | string | Invariant "0.######", or G10 when over 16 characters (DICOM decimal string) |

### DicomTagMap.cs

`Services/Dicom/DicomTagMap.cs` · 79 lines

Canonical quantities read from DICOM headers (kVp, mAs, exposure time, CTDIvol, DLP, Ka,r, KAP, organ and entrance dose, administered activity) with their tags and unit conversions to Olympus units (kVp, mAs, ms, mGy, Gy·cm², MBq). DLP and Ka,r always read null from image headers.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DicomTagMap.Quantities` | - | IReadOnlyList<string> | Names of the quantities |
| `DicomTagMap.Factors` | - | dictionary | Unit factors: dGy·cm² to Gy·cm² x0.1, µAs to mAs x0.001, dGy to mGy x100, Bq to MBq x1e-6 |
| `DicomTagMap.Convert` | `value` (double), `fromUnit`, `toUnit` (string) | double | Identity for equal units, factor lookup otherwise; throws ArgumentException for unknown pairs |
| `DicomTagMap.Read` | `ds`, `quantity` (string) | double? | Value of the named quantity in Olympus units or null; mAs falls back to Exposure in µAs; DLP and Ka,r are null; unknown names throw ArgumentException |
| `DicomTagMap.Number` | `ds`, `tag` | double? | First backslash-separated value parsed invariantly whatever the VR; null when absent or unreadable (binary VRs fall back to `TryGetSingleValue<double>`) |
| `DicomTagMap.Scaled` | `ds`, `tag`, `from`, `to` | double? | `Number` converted between units |
| `DicomTagMap.Activity` | `ds` | double? | Radionuclide Total Dose of the first radiopharmaceutical item, Bq to MBq |

### FastHeaderReader.cs

`Services/Dicom/FastHeaderReader.cs` · 358 lines

A fast reader for the header of an ordinary DICOM image file: one open, one 64 KB read (up to 4 MB when the header is longer), a walk over the explicit-VR little-endian elements up to the pixel data, building fo-dicom elements into a dataset that is handed to `DicomFileReader.BuildHeader`. It handles only Part 10 files with explicit VR little endian (compressed syntaxes included), plain ASCII text and none of the sequences the header needs; otherwise it returns null and fo-dicom reads the file. It detects the simulation markers (including the private creator and a Contributing Equipment Sequence containing "Olympus simulation") and collects the private-block reconstruction out of band. With `decode` it also decodes a single-frame uncompressed image through the open handle. Internal; used by `DicomFileReader.Read`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FastHeaderReader.TryRead` | `path` (string), `decode` (bool), `frame` (out ImageFrame?) | DicomHeader? | Opens the file, parses (re-reading a larger prefix once if needed), builds the header, returns null for non-image kinds, unreadable or unsure files (IO, DICOM, format, argument, invalid-operation and overflow errors are swallowed so fo-dicom decides); optionally decodes frame 0 |
| `FastHeaderReader.Fill` | `handle`, `into` (byte[]), `from`, `count` (int) | int | Positional reads until `count` bytes or end of file; returns bytes read |
| `Parsed` (private record struct) | `Items`, `Syntax`, `MetaSopClass`, `PixelOffset`, `PixelLength`, `NeedMore`, `SimulationCreator`, `Reconstruction` | - | Result of one parse; `GiveUp` (default) and `More` are the two non-result values |
| `FastHeaderReader.Parse` | `data` (ReadOnlySpan<byte>), `fileLength` (long) | Parsed | Checks the DICM preamble, reads file meta (transfer syntax and SOP class; gives up on implicit, big-endian or deflated), then walks the dataset: stops at pixel data (recording offset and length), skips sequences (gives up on the needed ones or a simulation Contributing Equipment item), reads simulation creator and reconstruction private elements, never stores private elements or group lengths, creates elements via `Create`; returns More when the buffer is too short |
| `FastHeaderReader.Element` | `data`, `pos`, `tag` (out uint), `vr` (out ushort), `start` (out int), `length` (out uint) | int - Ok, NeedMoreData or Malformed | Decodes one explicit-VR element header (2-byte or 4-byte length by VR); Malformed when the VR is not two capital letters |
| `FastHeaderReader.Vr` / `VrCode` / `LongForm` | chars / code | ushort / string / bool | VR packing helpers and the 4-byte-length VR list |
| `FastHeaderReader.SkipUndefined` | `data`, `pos`, `depth` (int) | int - position after, or NeedMoreData/Malformed | Walks items of an undefined-length sequence to the sequence delimiter, including nested undefined-length items (depth limit 16) |
| `FastHeaderReader.Ascii` | `value` (span) | string | ASCII text with trailing NUL/space trimmed |
| `FastHeaderReader.Create` | `tag`, `vr`, `value`, `unsure` (out bool) | DicomItem? | Builds the fo-dicom element for numeric/code VRs and ASCII text VRs (LO, SH, PN); null for binary and long-text VRs; `unsure` when text is not plain ASCII or the VR is unknown (UN) |
| `FastHeaderReader.PlainText` | `value` (span) | bool | No byte >= 0x80 and no ESC |

### NativePixelReader.cs

`Services/Dicom/NativePixelReader.cs` · 107 lines

Fast path for one frame of uncompressed, little-endian, single-sample MONOCHROME pixel data (8-bit unsigned or 16-bit): reads the bytes straight from the file offset the header scan recorded and converts to modality units (slope and intercept in double, narrowed to float, matching fo-dicom). Returns null for anything else so `DicomPixelLoader` uses fo-dicom.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `NativePixelReader.TryRead` | `header`, `info`, `frameIndex` (int), `open` (SafeFileHandle?) | float[]? | Checks the layout (endianness, samples, photometric, bit depth, high bit, sizes, frame range); reads the frame with a pooled buffer and converts; null when unsupported or the file is short or unreadable |
| `NativePixelReader.ReadExactly` | `open`, `path`, `offset` (long), `into` (Span<byte>) | bool | Positional reads until the span is full through the given or a newly opened handle; false on short read or IO error |
| `NativePixelReader.ConvertUnsigned` | `raw` (ushort span), `values`, `bitsStored`, `slope`, `intercept` | void | Masks to the stored bits then scales |
| `NativePixelReader.ConvertSigned` | `raw` (short span), `values`, `highBit`, `slope`, `intercept` | void | Sign-extends when fewer than 16 bits are stored, then scales |
| `NativePixelReader.ConvertBytes` | `raw` (byte span), `values`, `bitsStored`, `slope`, `intercept` | void | 8-bit unsigned conversion |

### PrivateReconstruction.cs

`Services/Dicom/PrivateReconstruction.cs` · 233 lines

Finds the reconstruction method and strength that a scanner (Siemens: "SAFIRE2" and 3) or Olympus's own simulation block records in a private block and presents it as the technique value `Reconstruction` ("SAFIRE2 3"). Blocks are located by private creator and the elements by offset (method 0x11, strength 0x43), never by a fixed tag. Both header readers feed the same `Collector`. Internal; also used by `DicomAnonymiser` to keep exactly these elements.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PrivateReconstruction.TechniqueName` | - | string | "Reconstruction" |
| `PrivateReconstruction.Source` (record) | `Group`, `Creator`, `MethodOffset`, `StrengthOffset` | - | A private block holding a method and strength |
| `Siemens`, `Olympus`, `Sources` | - | Source / list | Siemens (0029, "SIEMENS CT EXAM IMAGE") and Olympus (0033, simulation creator), offsets 0x11 and 0x43; Siemens first |
| `PrivateReconstruction.SourceOf` | `group` (ushort), `creator` (string?) | Source? | The known source whose group and trimmed creator match |
| `PrivateReconstruction.Text` | `method`, `strength` (string?) | string? | "method strength", the method alone, or null without a method |
| `PrivateReconstruction.Of` | `ds` (DicomDataset) | string? | Scans creator slots then block elements of a fo-dicom dataset through a `Collector`; null when no block holds a method |
| `PrivateReconstruction.ElementsOf` | `ds`, `source` | IReadOnlyList<DicomElement> | The creator element and the method and strength elements of each matching block (what the anonymiser keeps) |
| `PrivateReconstruction.MethodOf` | `e` (DicomElement) | string? | The method text of an element |
| `PrivateReconstruction.IsStringVr` | `vr` (string) | bool | fo-dicom's own text-VR rule |
| `PrivateReconstruction.MethodText` (two overloads) | `vr` and text, or `vr` and bytes | string? | Printable ASCII method from a text VR, or from UN bytes |
| `PrivateReconstruction.StrengthText` (two overloads) | `vr` and text, or `vr` and bytes | string? | Strength from IS/DS/text, or from UL/US/SL/SS/UN little-endian bytes in invariant digits |
| `PrivateReconstruction.IsTextVr` / `IsNumberText` | `vr` / `text` | bool | Helpers (LO, SH, CS, ST, LT, UT; digits . - +) |
| `PrivateReconstruction.CreatorText` / `StringOf` | `DicomElement` | string? | First or whole string value, null when empty |
| `PrivateReconstruction.PrintableText` (two overloads) | bytes (Latin-1) or `text` | string? | Trims NUL/space; null if empty or any non-printable-ASCII character |
| `PrivateReconstruction.Collector` (class) | - | - | Accumulates creators and values while elements are met |
| `Collector.NoteCreator` | `group`, `element` (ushort), `creator` (string?) | void | Remembers a block whose creator is a known source |
| `Collector.Wants` | `group`, `element` | bool | Whether the element is the method or strength of a remembered block |
| `Collector.NoteElement` (text and binary overloads) | `group`, `element`, `vr`, text or bytes | void | Stores the method or strength of the block (first value wins) |
| `Collector.Note` / `IndexOf` | index and values / group, element | void / int | Merge helper; find the block index or -1 |
| `Collector.Result` | - | string? | First block with a method, formatted with its strength |

### SeriesPreloader.cs

`Services/Dicom/SeriesPreloader.cs` · 78 lines

Decodes every frame of imported series ahead of viewing on all cores, up to a memory budget, so panes never wait for a slice. Frames live in a `ConditionalWeakTable` keyed by the `ImportedSeries`, so they are released with it.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SeriesPreloader.FramesOf` | `series` | DecodedFrames | The series' frame store, created empty on first use |
| `SeriesPreloader.DecodedBytes` | `series` | long | Rows x columns x 4 bytes x frames summed over slices |
| `SeriesPreloader.DefaultBudgetBytes` | - | long | Half of the memory currently free according to the last GC info (never negative) |
| `SeriesPreloader.PreloadAsync` | `series`, `budgetBytes` (long), `ct` | Task | Selects series that fit the budget in order and the frames not yet decoded, then decodes them with `Parallel.ForEach` through `DicomPixelLoader.Load`; undecodable frames are left for the pane; cancellation ends quietly |

### SimulatedSeriesGuard.cs

`Services/Dicom/SimulatedSeriesGuard.cs` · 18 lines

Turns simulated series away from places that would make a real record (the DICOM Viewer page's import, Add image series).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SimulatedSeriesGuard.Partition` | `series` (IReadOnlyList<ImportedSeries>) | (IReadOnlyList<ImportedSeries> Allowed, int Refused) | Series that are not simulated, and how many simulated ones were refused |

### SimulationMarkers.cs

`Services/Dicom/SimulationMarkers.cs` · 85 lines

The set of markers that make a DICOM file recognisably simulated, written only by `DicomSimulationWriter` and recognised by any single one: Synthetic Data YES, an Image Type value SIMULATED, patient name SIMULATED^PHANTOM, manufacturer "Olympus simulation", patient ID prefix OLYMPUS-SIM-, a device serial SIM- plus 8 hex digits, a Contributing Equipment item with that manufacturer or model name, and the OLYMPUS SIMULATION private creator.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SimulationMarkers` (static partial class) | - | - | Constants `SyntheticData` tag, `SyntheticDataYes`, `ImageTypeToken`, `PatientName`, `Manufacturer`, `PatientIdPrefix`, `SerialPrefix`, `PrivateCreator` |
| `SimulationMarkers.IsCreatorSlot` | `group`, `element` (ushort) | bool | Odd group and element 0x10..0xFF |
| `SimulationMarkers.IsSimulationCreator` | `value` (string?) | bool | Trimmed ordinal match with the creator |
| `SimulationMarkers.IsSimulated` | `ds` | bool | True when any marker is present (case-insensitive text compares, sequence items and private creator slots included) |
| `SimulationMarkers.IsSimulationSerial` | `serial` (string?) | bool | Matches `^SIM-[0-9A-F]{8}$` (generated regex, case-insensitive) |
| `SimulationMarkers.HasImageTypeToken` | `imageType` (string?) | bool | Any backslash-separated value equals SIMULATED |
| `SimulationMarkers.Text` | `ds`, `tag` | string? | Trimmed string value or null |

### TechniqueFormat.cs

`Services/Dicom/TechniqueFormat.cs` · 86 lines

Pure formatting of the technique values (kVp, mA, TR and so on) shown over an image and in the header summary: display order, units and corner captions.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TechniqueFormat.CornerOrder` | - | IReadOnlyList<string> | Technique names in corner-text order (kVp, mA, Exposure, Sequence, TR, TE, TI, Flip angle, Kernel, Reconstruction, Slice thickness, CTDIvol, Pitch, FOV, Field strength, Coil) |
| `TechniqueFormat.Unit` | `name` (string) | string | Unit after a value (kV, mA, mAs, mGy, mm, ms, °, T) or empty |
| `TechniqueFormat.CtdivolText` | `mgy` (double) | string | Two decimals, invariant, then " mGy" |
| `TechniqueFormat.Value` | `name`, `raw` (strings) | string | Non-numeric text unchanged; CTDIvol via `CtdivolText`; otherwise "0.######" in the current culture with its unit (° without a space) |
| `TechniqueFormat.Corner` | `name`, `raw` | string | `Value` with a caption in front: "Slice" for Slice thickness, "Flip" for Flip angle, the name itself for the others (TR, TE, TI, CTDIvol, Pitch, FOV); no caption for kVp, mA, Exposure (mAs), Kernel, Reconstruction, Sequence, Coil and Field strength |

## Services/Imaging

| File | Lines |
|---|---|
| [ImageRenderer.cs](#imagerenderercs) | 257 |
| [LutFiles.cs](#lutfilescs) | 78 |
| [OverlayColors.cs](#overlaycolorscs) | 11 |
| [PhantomAnalysisStore.cs](#phantomanalysisstorecs) | 82 |
| [ReportImages.cs](#reportimagescs) | 164 |
| [SavedSliceMap.cs](#savedslicemapcs) | 76 |
| [SeriesSaver.cs](#seriessavercs) | 262 |
| [SeriesZipExporter.cs](#serieszipexportercs) | 67 |
| [SyntheticDicom.cs](#syntheticdicomcs) | 246 |

### ImageRenderer.cs

`Services/Imaging/ImageRenderer.cs` · 257 lines

Turns an `ImageFrame` into pixels: premultiplied BGRA bytes for the screen, and a PNG with the same overlays as the screen (annotation shapes, corner text, orientation letters, scale bar, colour bar, measurement labels) for exports and reports. The text layout comes from `ImageTextLayout.Arrange` and the shapes from `OverlayLayout`, so screen and export agree. Uses SkiaSharp; static and stateless.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ImageRenderer.OverlayColour` / `HighlightColour` | - | SKColor | Measurement and selection colours from `OverlayColors` |
| `ImageRenderer.ToBgra` | `f` (ImageFrame), `wl` (WindowLevel), `invert` (bool), `lut` (ColourLut?) | byte[] - BGRA, 4 bytes per pixel | Colour frames are copied (RGB to BGRA) ignoring window and LUT; greyscale is windowed (inverted when `invert` XOR `f.InvertDisplay`), integer-valued frames through a 64 K lookup table, others per pixel; a non-grey LUT then replaces each grey value by its palette colour |
| `ImageRenderer.IsGreyLut` | `lut` | bool | Grey LUT by reference or name |
| `ImageRenderer.RenderPng` | `f`, `wl`, `invert`, `annotations`, `content` (ImageTextContent), `scale` (int, min 1), `lut` | byte[] - PNG | Draws the frame (nearest-neighbour scaled) on black, annotation shapes (unselected then selected), plans and draws text blocks, orientation letters, scale bar, colour bar (not for colour frames), then leaders and labels (unselected then selected); encodes PNG |
| `RenderPng.Measure` (local) | `text`, `size` (double), `semibold` (bool) | (double Width, double Height) | Text measurement callback for the layout |
| `ImageRenderer.AccentColour` | `a` (TextAccent) | SKColor | Selection or measurement colour |
| `ImageRenderer.DrawShape` | `canvas`, `p` (OverlayPrimitive), `scale` | void | Draws a line, ellipse, polygon or cross with a dark under-stroke then the coloured (optionally dashed) stroke |
| `ImageRenderer.DrawBlock` | `canvas`, `block` (TextBlockPlan?), `scale`, `regular`, `bold` | void | Draws the dark rounded box, the accent bar when accented, and the text runs |
| `ImageRenderer.S` | `v` (double), `scale` | float | Scaled coordinate |

### LutFiles.cs

`Services/Imaging/LutFiles.cs` · 78 lines

Loads the four DICOM standard colour palettes (Hot Iron, PET, Hot Metal Blue, PET 20 Step) from the packaged `Assets/Luts/*.lut` text files (256 lines of "r g b") and registers them with `ColourLuts` through a module initializer.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LutFiles.EntryCount` | - | int | 256 |
| `LutFiles.Open` | `name` (string) | Stream | Opens `avares://Olympus_2/Assets/Luts/<name>.lut`; rejects names with / \ or :; a missing file becomes InvalidOperationException |
| `LutFiles.Load` | `name` | uint[] - 256 opaque ARGB entries | Reads and parses the named file |
| `LutFiles.Register` | - | void | Module initializer that sets `ColourLuts.StandardPalettes` to a factory building the four palettes |
| `LutFiles.Parse` | `name`, `text` | uint[] | Requires exactly 256 non-empty rows of three byte values (invariant parse); throws FormatException with row details |

### OverlayColors.cs

`Services/Imaging/OverlayColors.cs` · 11 lines

Two ARGB constants for colours drawn over images, shared by the screen canvas and the PNG export.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `OverlayColors.Measurement` / `Selection` | - | uint | 0xFFFFD400 (yellow) and 0xFF38BDF8 (sky blue) |

### PhantomAnalysisStore.cs

`Services/Imaging/PhantomAnalysisStore.cs` · 82 lines

A saved series' phantom analysis (`StoredPhantomAnalysis`: analyzer, ROI preset, pins, measured and confirmed values, time) kept as `phantom-analysis.json` in the series folder, so it travels with asset backups and is deleted with the series. The stored folder is untrusted (WP-67): it is read from and written to only through `ImageSeriesManager.SeriesFolder`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FileName` / `NotASeriesFolderMessage` (const) | - | string | "phantom-analysis.json" / the refusal the phantom analysis panel shows (`ErrorText`) when the series' folder is not its own |
| `Load` | `series` (ImageSeries) or `path` | `StoredPhantomAnalysis?` | Null when there is none, it is unreadable (warning logged) or the series' folder is not its own |
| `CanKeepWith` | `series` | bool | `SeriesFolder(series)` is not null |
| `Save` | `series`, `analysis` / `path`, `analysis` | bool | Writes beside a temp file and moves it over; false when the folder is missing or the write fails (logged). The series overload refuses (false, nothing written, warning logged) a folder that is not the series' own |

### ReportImages.cs

`Services/Imaging/ReportImages.cs` · 164 lines

Builds the images of a test report: every key image marked "Show in report" on the image series linked to a test session, rendered with its window/level, colour LUT and the slice's measurement annotations like the viewer's PNG export, and capped at 1024 px wide. Database reads happen on the caller's thread; decoding and rendering on the pool. A missing or unreadable file gives a caption-only placeholder; each series and each image is isolated, so one that fails (any error but cancellation) is a placeholder and the others still print. Declares `ReportImage` and static `ReportImages`; used by `ReportContextBuilder`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReportImage` (record) | `Png` (byte[]), `Caption` (string) | - | An image and its caption; empty PNG when the file is missing |
| `ReportImages.MaxWidth` | - | int | 1024 |
| `Wanted` (private record) | `Series`, `Folder`, `Files`, `Keys` | - | A series with key images to render and their slice annotations |
| `ReportImages.ForSessionAsync` | `sessionId` (int), `ct` (internal overload also takes the folder scan, for tests) | Task<IReadOnlyList<ReportImage>> | For each series of the session (oldest first) that has key images shown in report: reads annotations and files from the DB, scans the series folder (only `ImageSeriesManager.SeriesFolder`: a stored folder that is not the series' own is not scanned and its images print as missing, WP-67), builds a `SavedSliceMap` so a missing file does not shift later images, and renders each key image on the pool (a slice once, its oldest ticked key row, even when duplicate key rows were synced in); a failed scan marks only that series' images missing, a failed render only that image; unreachable images become "Image file missing: ..." entries |
| `ReportImages.Missing` | `s` (ImageSeries), `slice` (int) | ReportImage | Placeholder with the scan setting and slice number |
| `ReportImages.Render` | `s`, `series`, `scannedIndex`, `key` (SavedAnnotation), `shapes` | ReportImage? | Loads the frame (IO, argument and fo-dicom errors are logged and give null; the caller also catches anything else but cancellation), applies the saved window or the default, measures the shapes, builds the caption (scan setting, slice n/m, position, measurement values) and the image text content, renders the PNG with the key's LUT and caps its width |
| `ReportImages.WindowText` | `w` (WindowLevel) | string | "W n  L n" |
| `ReportImages.CapWidth` | `png` (byte[]), `maxWidth` (int) | byte[] | Decodes and resamples to `maxWidth` when wider (never up); returns the input otherwise |

### SavedSliceMap.cs

`Services/Imaging/SavedSliceMap.cs` · 76 lines

Maps a saved slice index (position in the series as saved) to the index of the image in the files on disk now, so a missing file never makes a later image take its place. Identity when every registered file is present; otherwise placed by each file's recorded frame count; unplaceable (null) for series saved before frame counts were recorded.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SavedSliceMap` (sealed class) | private ctor `isIdentity`, `toScanned` | - | Holds the mapping function |
| `SavedSliceMap.IsIdentity` | - | bool | True when no registered file is missing |
| `SavedSliceMap.ToScanned` | `savedSlice` (int) | int? | Scanned index, or null when negative, missing or unplaceable |
| `SavedSliceMap.Build` | `files` (IReadOnlyList<ImageSeriesFile>), `scanned` (ImportedSeries?) | SavedSliceMap | Null scan: everything null. Otherwise indexes where each file starts in the scan by file name; no missing files: identity (bounded by frame count); missing and some file lacks a frame count: null for all; else walks the files in saved order adding their frame counts |
| `SavedSliceMap.FileName` | `f` | string | File name of the registered relative path |

### SeriesSaver.cs

`Services/Imaging/SeriesSaver.cs` · 262 lines

Saves an imported series to a unit as a set of anonymised files. Each file is blacked out (when planned), anonymised by one `DicomAnonymiser`, written and hashed in a staging folder (`Assets/Images/.staging/<uid>`) off the UI thread; the series and file rows are registered through `ImageSeriesManager`; then the staging folder is moved to `Assets/Images/<unit>/<uid>`. Any failure or cancel removes staging (and the rows if the move fails). There is no single-instance guard, so start-up recovery leaves recently written staging folders alone and a save whose folder another Olympus already moved into place still succeeds. Refuses simulated series, unknown kinds, missing scan setting, a series needing black-out without a plan, and a series already saved to the unit. Declares `SaveSeriesRequest` and `SaveSeriesResult`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SaveSeriesRequest` (record) | `Series`, `UnitId`, `Kind`, `ScanSetting`, `MarkBaseline`, `TestSessionId`, `TestIds`, `TestIssueId`, `QcRecordId`, `Description`, `Notes`, `Blackout`, `AmendmentReason` | - | What to save and what it links to |
| `SaveSeriesResult` (record) | `SeriesId`, `Files`, `Bytes`, `LeftoverHits` | - | Result including fields the leftover check removed |
| `SeriesSaver.BlackoutMissing` | - | string | Message constant |
| `SeriesSaver.StagingFolderName` / `StagingFolder` (internal) | `uid` | string | `.staging`; the staging folder `Assets/Images/.staging/<uid>` of a series |
| `SeriesSaver.RecoveryQuietTime` | - | TimeSpan | 10 minutes: a staging folder written more recently is left alone at start-up (a save in another Olympus may still be running) |
| `SeriesSaver.RecoverInterruptedSaves` | `utcNow` (DateTime?, now) | int | Start-up (A15-22, through `StartupTasks.RecoverFiles`): lists `Images/.staging` first (missing or empty: returns 0 with no database read), looks up only the series those folder names give (`ImageSeriesManager.WithUids`); a staging folder whose series' own folder (`ImageSeriesManager.SeriesFolder`, exactly Images/<UnitId>/<Uid>) is missing is moved into place and logged, unless written within `RecoveryQuietTime` (newest write of the folder and its files; logged, left for the next start). Never deletes: staging folders with no matching row, or whose series is already in place, are kept and logged in one warning per start; a stored folder that is not a series folder is skipped (warning); a failed move is logged and left. A series with neither folder is not logged (the UI shows files missing). Returns how many were moved |
| `SeriesSaver.LastWrite` (private) | `folder` | DateTime | Newest UTC write time of the folder and its files |
| `SeriesSaver.AlreadyInPlace` (private) | `final`, written files | bool | The final folder holds every written file with its size (another Olympus's recovery moved it) |
| `SeriesSaver.SaveAsync` | `r`, `filesDone` (IProgress<int>?), `ct`, `now` (DateTime?) | Task<SaveSeriesResult> | Checks edit access and the preconditions, stages on the pool, registers rows (`ImageSeriesManager.Register`), moves the folder (if the move fails with an IO/access error but `AlreadyInPlace`, the save is kept and logged; otherwise the rows are rolled back with `DeleteForSeries`), sets the baseline for test series when asked, logs, and deletes staging if not moved, except when the rows are still registered (the roll-back failed too: the staging copy is kept, logged, for `RecoverInterruptedSaves`) |
| `SeriesSaver.MoveFolderAsync` | `from`, `to` (string), `attempts` (int, 10), `firstDelayMs` (int, 20) | Task | `Directory.Move` retried with growing delays (max 250 ms) on IO/access errors while the source exists |
| `SeriesSaver.UnitText` | `unitId` | string | Unit label and serial for the "already saved" message |
| `SeriesSaver.Stage` | `r`, `staging`, `filesDone`, `ct` | Staged | For each slice: reads the whole file, applies black-out at the series frame index, anonymises, saves as `NNNN.dcm`, hashes (SHA-256) and measures it, reports progress; returns the files, the first series description and the leftover hits |
| `WrittenFile`, `Staged` (private records) | - | - | Staged file info and the staging result |

### SeriesZipExporter.cs

`Services/Imaging/SeriesZipExporter.cs` · 67 lines

"Download DICOM (ZIP)": a saved image series as `<scan setting>/0001.dcm...` plus a README, built from the anonymised copies in the asset folder. Access is re-checked through `ImageSeriesManager.Get` (clients cannot export series they may not see).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SeriesZipExporter.NotAvailableMessage` | - | string | Refusal text |
| `SeriesZipExporter.ExportAsync` | `s` (ImageSeries), `destination` (Stream), `filesDone` (IProgress<int>?), `ct` | Task | Throws UnauthorizedAccessException when the series is not visible; reads the file list, then on the pool leaves out (warning logged, counted) every file not strictly inside `ImageSeriesManager.SeriesFolder` (WP-67) and writes each existing file with fastest compression (counting missing ones) and a README; the destination stays open |
| `SeriesZipExporter.SuggestedName` | `s` | string | "<scan setting>_<yyyy-MM-dd>.zip" with a safe name |
| `SeriesZipExporter.Readme` | `s`, `files`, `missing`, `leftOut` (int) | string | CRLF text: anonymisation note, kind, scan setting, modality, acquired date, image count, black-out note, missing-file note, left-out note (files outside the series folder) |
| `SeriesZipExporter.SafeName` | `text` | string | Replaces invalid file name characters and separators with underscores; "Images" when empty |

### SyntheticDicom.cs

`Services/Imaging/SyntheticDicom.cs` · 246 lines

Builds synthetic DICOM datasets and files with known content (fake patient TEST^PHANTOM, SYN-0001, Synthetic Hospital): CT slices from a HU function, CT and MR series written to disk, greyscale/RGB/multi-frame/ultrasound slices and an undecodable JPEG 2000 slice. Used by tests, by `DicomImportWarmUp` and by demo data.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SyntheticDicom.PatientName` / `PatientId` / `Institution` | - | string | The fake identity |
| `SyntheticDicom.CtSlice` | `size`, `spacing`, `z`, `kvp`, `mas`, `ctdivol`, `hu` (Func<double,double,double>?), `slope`, `intercept`, `seriesUid`, `instance`, `transferSyntax`, `studyUid`, `seriesDescription` | DicomDataset | One axial CT slice with technique, geometry, rescale and window; stored = (HU - intercept) / slope clamped to 16 bits; default phantom is a 100 HU disc in water in air |
| `SyntheticDicom.WriteCtSeries` | `folder`, `slices`, `sliceSpacing`, `size`, `spacing`, `hu`, `seriesUid`, `seriesDescription`, `studyDate` | IReadOnlyList<string> - paths | Writes the slices with random file names |
| `SyntheticDicom.WriteMrSeries` | `folder`, `slices`, `size`, `weighting` ("T1"/"T2"), `sliceSpacing`, `studyDate`, `seriesDescription` | IReadOnlyList<string> | Writes an MR series of a signal disc with a grid of low-signal holes over a 250 mm field |
| `SyntheticDicom.Disc` | `halfFov` (double), `discHu`, `waterHu` | Func<double,double,double> | Disc of 10 mm radius in a water body of 80 % of the field, air (-1000) outside |
| `SyntheticDicom.RingArtifact` | `phantom`, `radiusMm`, `widthMm`, `amplitudeHu` | Func<double,double,double> | Adds a ring of the given amplitude to a phantom |
| `SyntheticDicom.SetDates` | `ds`, `date` | void | Study, series and acquisition dates |
| `SyntheticDicom.MonoSlice` | `photometric`, `signed`, `pixels` (int[]?), `rows`, `cols`, `withSpacing`, `modality`, `bitsStored`, `slope`, `intercept` | DicomDataset | A small 16-bit greyscale slice with given stored values |
| `SyntheticDicom.DefaultPhantom` | `halfFov` | Func<double,double,double> | `Disc(halfFov)` |
| `SyntheticDicom.Base` (internal) | `sopClass`, `modality`, `seriesUid`, `studyUid`, `syntax` | DicomDataset | Identity, UIDs, institution, date, device and fake patient |
| `SyntheticDicom.SetGrey16` (internal) | `ds`, `rows`, `cols`, `values` (ushort[]), `signed`, `frames`, `photometric`, `bitsStored` | void | Writes the 16-bit pixel module and frames |
| `SyntheticDicom.Num` | `v` (double) | string | Invariant "0.###" |

Moved to test support (WP-61), unchanged: `RgbSlice`, `MultiFrame`, `UltrasoundSlice` and `UndecodableSlice` (only tests call them) are static extension members in `Tests/Olympus_2.Tests/TestSupport/SyntheticDicomBuilders.cs`; `CtImageStorage`, `Base` and `SetGrey16` are internal for them.

## Services/Reporting

| File | Lines |
|---|---|
| [BlockRenderers.cs](#blockrendererscs) | 17 |
| [IBlockRenderer.cs](#iblockrenderercs) | 20 |
| [PageMap.cs](#pagemapcs) | 121 |
| [PageOverflow.cs](#pageoverflowcs) | 56 |
| [ReportContext.cs](#reportcontextcs) | 100 |
| [ReportContextBuilder.cs](#reportcontextbuildercs) | 572 |
| [ReportRenderer.cs](#reportrenderercs) | 403 |
| [ReportTokens.cs](#reporttokenscs) | 173 |

### BlockRenderers.cs

`Services/Reporting/BlockRenderers.cs` · 17 lines

Static registry of the test report block renderers. It concatenates the `All` lists of `SimpleBlocks`, `PanelBlocks`, `SessionBlocks`, `TableBlocks` and `LayoutBlocks` once at type initialisation and exposes them keyed by block type. `ReportRenderer.Registry` reads `ByType`; a duplicate `Type` across lists would throw at type initialisation (ToDictionary).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BlockRenderers` (static class) | - | - | Holder of the registry. |
| `BlockRenderers.Registered` (private static field) | - | `List<IBlockRenderer>` | Flattened list of every renderer from the five block files. |
| `BlockRenderers.ByType` | - | `IReadOnlyDictionary<string, IBlockRenderer>` | Registered renderers keyed by `IBlockRenderer.Type`; throws `ArgumentException` on a duplicate type. |

### IBlockRenderer.cs

`Services/Reporting/IBlockRenderer.cs` · 20 lines

Contracts for block rendering: the `RenderOptions` record and the `IBlockRenderer` interface.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `RenderOptions` (record) | `ClientCopy` (bool), `Anchors` (bool) | - | Client copy leaves out blocks tagged "internal"; anchors add the hidden page-marker text for the designer preview. |
| `IBlockRenderer` (interface) | - | - | A renderer of one block type. |
| `IBlockRenderer.Type` | - | string | Block type name. |
| `IBlockRenderer.Compose` | container, block, context | void | Draws the block. |
| `IBlockRenderer.IsEmpty` | block, context | bool | Default interface implementation returns false; overridden by blocks that can be empty. |

### PageMap.cs

`Services/Reporting/PageMap.cs` · 121 lines

Maps each top-level body block of a rendered report to the PDF page(s) it starts on, by looking for the hidden white 1 pt marker text `@@id@@` in the per-page text of a PDF rendered with anchors. Used by the report designer canvas for page-break markers. Immutable; never throws.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PageMap` (sealed class) | private ctor (pageCount, pages, order, breakBefore) | - | Holds pages per block id, marked block order and the set of blocks that follow a page break block. |
| `PageMap.PageCount` | - | int | Number of pages. |
| `PageMap.MarkerFor` | `blockId` (string) | string | "@@" + id + "@@". |
| `PageMap.From` | `pageTexts` (IReadOnlyList<string>), `layout` (ReportLayout) | PageMap | Removes all white space from every page text, then for each top-level body block with a non-blank, first-seen id records every page whose squeezed text contains the squeezed marker. Page-break blocks mark `breakBefore` for the next marked block (unmarked blocks in between keep the mark, as `PageOverflow` reads it). Null inputs are treated as empty. |
| `PageMap.FirstPage` | `blockId` (string) | int? | First page (from 1) the marker was found on; null if none. |
| `PageMap.Pages` | `blockId` | IReadOnlyList<int> | All pages where the marker was found; empty if none. |
| `PageMap.LastPage` | `blockId` | int? | Estimated last page: the final marked block ends on `PageCount`; otherwise from the next marked block's first page (same page -> first; after a page break -> next-1; else next). Null if unmarked. |
| `PageMap.SpansPages` | `blockId` | bool | True when LastPage is greater than FirstPage. |
| `PageMap.BlocksStartingOn` | `page` (int) | IReadOnlyList<string> | Marked blocks whose first page is `page`, in layout order. |
| `PageMap.IsFirstOnPage` | `blockId` | bool | True when it is the first marked block starting on its page. |

### PageOverflow.cs

`Services/Reporting/PageOverflow.cs` · 56 lines

Pure calculation of where a PDF page ends by itself (overflow rather than an explicit Page Break) from a `PageMap`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PdfPageEnd` (record) | `AfterBlockId` (string), `PdfPage` (int) | - | A page that ends after the given top-level block. |
| `PageOverflow` (static class) | - | - | Holder of `Compute`. |
| `PageOverflow.Compute` | `layout` (ReportLayout?), `map` (PageMap?) | IReadOnlyList<PdfPageEnd> - empty for null input | Walks the body; for each pair of neighbouring marked blocks adds an end for every page from the first block's first page up to the page before the next block starts, excluding the page ended by a Page Break between them; after the last marked block, pages up to PageCount-1. Unmarked blocks are skipped. |
| `PageOverflow.AddEnds` (private) | `result` (List), `map`, `blockId`, `lastEndingPage` (int), `breakAfter` (bool) | void | Appends `PdfPageEnd` for pages first..last, where last drops by one when a break follows. |

### ReportContext.cs

`Services/Reporting/ReportContext.cs` · 100 lines

The plain-data model a test report is drawn from (no database access) plus small records for printed page tables. Built by `ReportContextBuilder`, consumed by `ReportRenderer`, `ReportTokens` and every block renderer.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReportFollowUp` (record) | Title, Severity, IsOpen | - | A follow-up listed in a report. |
| `ReportHistoryPoint` (record) | Date, Value (double?), Status | - | One point of a reading history for a chart. |
| `ReportPageColumn` (record) | Id, Header, Kind | - | One column of a printed page table. |
| `ReportPageRow` (record) | Label, Cells | - | One used row of a page table. |
| `ReportPageGrid` (record) | Title, RowHeader, Columns, Rows | - | A page table as printed. |
| `ReportPageValue` (record) | Label, Value | - | A page cell as printed. |
| `ReportPageTable` (record) | PageId, PageName, Tables, Cells | - | An input page as printed under a test. |
| `ReportContext` (sealed record) | - | - | Everything one report needs (see state properties). |
| `ReportContext.PagesFor` | `blockId` (string), `testId` (string) | IReadOnlyList<ReportPageTable> | Pages the readings block prints under the test; the inner dictionary is case-insensitive when built by the builder; empty when none. |
| `ReportContext` state properties | - | - | Site, Unit, Session, Suite (null for unlinked legacy session), Protocol, ReleaseName, Previous (previous session), FollowUps, History (by chart block id), Pages (block id -> test id -> pages), KeyImages, Letterhead, UserName, UserCredentials, Now, Bitmaps (PNG bytes keyed formula:/work:/chart:/step:/image:), Layout and Options (set by the renderer). |

### ReportContextBuilder.cs

`Services/Reporting/ReportContextBuilder.cs` · 572 lines

Builds a `ReportContext` for one test session. It reads the database, typesets formula pictures, draws history charts with LiveCharts/SkiaSharp and loads template and step images, but only for the things the layout's blocks need. A failure in an optional part is logged and that part is left out. The doc comment says to call it on the UI thread. Declares nested `ReportSymbols` (formula symbol source).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReportContextBuilder` (static class) | - | - | Holds two `ContentImageStore`s (TestSuites/images, ReportTemplates/images). |
| `ReportContextBuilder.CreateAsync` | `site` (Sites), `unit` (Units), `session` (TestSession), `layout` (ReportLayout), `ct` (CancellationToken) | Task<ReportContext> | Uses `session.Counted()` (and the previous session's), so every block, counter and token reads only the rows that count (WP-69). Resolves the suite via `ReleaseManager.AssignmentFor` (failure -> null suite), loads the previous completed session only if a summary table shows previous/change, key images only if needed (async `ReportImages.ForSessionAsync`), follow-ups, charts, formula pictures, input pages, template images, then assembles the context with protocol, release name, letterhead and current user. |
| `ReportContextBuilder.AllBlocks` (private) | `layout` | List<ReportBlock> | Header, body and footer blocks including those inside columns. |
| `ReportContextBuilder.NeedsKeyImages` (two internal overloads) | blocks or layout | bool | True when a keyImages block exists or a block's `when` mentions `session.imageCount`. |
| `ReportContextBuilder.Optional<T>` (private) | `what` (string), `read` (Func<T?>) | T? | Runs the read; non-cancellation exceptions are logged and give default. |
| `ReportContextBuilder.FollowUpsOf` (private) | `session`, `unit` | IReadOnlyList<ReportFollowUp> | Issues of the unit (including resolved) for this session; title is the test name or id (an issue has no due date). Reads `TestIssues`. |
| `ReportContextBuilder.PrepareCharts` (private) | charts, unit, session, suite, layout, history, bitmaps | void | Loads all stored results of the unit once, then per chart block computes points (pass rate or one test's history, 2..30 sessions), stores them in `history[block.Id]` and a PNG in `bitmaps["chart:"+id]` (height clamped 40..600). Per-block failures are logged. |
| `ReportContextBuilder.RecentSessions` (private) | `stored` (List<ResultPoint>), `session`, `count` | List<(Id, Date, Results)> | Other sessions dated before this one (or the same date with a lower id) plus this session as it is now, ordered by date then id, the newest `count`. |
| `ReportContextBuilder.HistoryPoints` (private) | stored, session, suite, `testId`, `count` | List<ReportHistoryPoint> | One point per recent session for the test (matching current and previous ids); for-each tests pool their instance rows into the mean, Fail if any instance failed. Blank test id -> empty. |
| `ReportContextBuilder.PassRatePoints` (private) | stored, session, count | List<ReportHistoryPoint> | Percent of judged (Pass+Fail) results that passed, per session; sessions with none judged skipped. |
| `ReportContextBuilder.DrawChart` (private) | `points`, `passRate` (bool), `accentHex` (string), `height` (int) | byte[]? PNG | Line chart 480 px wide via `SKCartesianChart` of the points that have values, date labels, y axis 0-100 for pass rate; null when no point has a value. |
| `ReportContextBuilder.PagesOf` (internal) | `blocks`, `session`, `suite` | Dictionary block id -> test id -> pages | For readings blocks with showPages: reads each page's stored entries into `PageSlots`, evaluates every calculated item (`ReportPageData.SlotsOf`, `PageEvaluator` with `everyItem`) with the session's formula rules (`TestSession.Rules`, WP-69), then assigns pages to tests (owned page, or pages the test reads) once per block via `PrintedPage`. |
| `ReportContextBuilder.PrintedPage` (private) | `page` (SuitePage), `slots` (PageSlots) | ReportPageTable | Prints used rows of each table with labels (fixed labels or row number) and cell texts (fixed-row default as fallback), plus page cells. |
| `ReportContextBuilder.WithUnit` (private) | label, unit | string | "label (unit)" or label. |
| `ReportContextBuilder.CellText` (private) | `slot` (CellSlot), `kind`, `decimals` (int?), `fallback` | string | Calculated cells: error code, Yes/No for booleans, number at decimals (default 2), blank when no value; other kinds: stored text or fallback. |
| `ReportContextBuilder.PrepareFormulas` (private) | blocks, session, suite, bitmaps | void | For formula blocks typesets the test's formula (and work); aliases the bitmap under the block's own spelling of testId; for readings blocks typesets formula/work for every suite test in the chosen sections and loads walkthrough step images. |
| `ReportContextBuilder.AddFormula` (private) | bitmaps, suite, session, test, `work` (bool) | void | Typesets with `FormulaTypesetter.TypesetOrRaw` and `MathRenderer.RenderPng`; skips existing keys and blank formulas; failures are logged. |
| `ReportContextBuilder.AddStored` (private) | bitmaps, key, store, storedPath | void | Reads the stored image bytes into the dictionary; missing/unreadable -> no entry. |
| `ReportContextBuilder.ReportSymbols` (internal nested class) | `test`, `suite`, `session` | - | `IFormulaSymbols` for shown-work typesetting. |
| `ReportSymbols.SymbolFor` | `path` (ReferencePath) | string? | Symbol of an input or suite constant; null when blank or other kinds. |
| `ReportSymbols.ReadingText` (private static) | `input` (SuiteInput), `result` (TestResult), `property` (string?) | string? | Number text (invariant "R") for a reading by position, first/last/count, or mean/average/sd/median/min/max/range/sum of all readings; null when not a single number. |
| `ReportSymbols.Text` (two private overloads) | double? or MathResult<double> | string? | Invariant round-trip text, null for null/failed. |
| `ReportSymbols.ValueTextFor` | `path` | string? | Constant value, input reading/target text, or another test's result value as invariant text; null otherwise. |

### ReportRenderer.cs

`Services/Reporting/ReportRenderer.cs` · 403 lines

Makes the PDF of a test report with QuestPDF. A normal pass composes straight through; if that throws, a second "probing" pass draws each block into a throwaway document first and shows a red box for a failing block; if even that fails, a last-resort pass uses no header/footer, clamped margins and a notice. Render state is held in `[ThreadStatic]` fields (renderers, probing, fallback, notice, region, failed header/footer blocks).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReportRenderer` (static class) | - | - | Entry points for single and combined reports. |
| `ReportRenderer.PageRegion` (private enum) | - | - | Body, Header, Footer. |
| `ReportRenderer.Render` (public) | layout, context, `options` | byte[] PDF | Renders with the default registry. |
| `ReportRenderer.RenderCombined` | `reports` (list of layout+context), `title`, `options` | byte[] PDF | One PDF with a page per report, each with its own layout/context; metadata from the first report; throws `ArgumentException` for an empty list. |
| `ReportRenderer.Render` (internal, with registry) | layout, context, options, `renderers` | byte[] | Sets layout/options on the context, builds metadata (title "type – unit label") and calls `RenderDocument`; used by tests to inject renderers. |
| `ReportRenderer.ComposeBlocks` (internal) | container, `blocks`, context | void | Draws the blocks not left out one under the other; a sole block gets the whole container. |
| `ReportRenderer.Registry` (private property) | - | dictionary | The thread's injected renderers or `BlockRenderers.ByType`. |
| `ReportRenderer.RenderDocument` (private) | `pages`, `metadata`, `renderers` | byte[] | Calls `TestReportService.Configure()`, saves/restores the thread-static state, tries the normal pass, then the probing pass, then the fallback pass (only that one may throw), logging a warning at each step. |
| `ReportRenderer.NoticeText` / `ShortMessage` (private) | `failure` (Exception) | string | Notice text for the fallback box; first line of the message, cut at 200 characters. |
| `ReportRenderer.Build` (private) | pages, metadata | byte[] | Creates the QuestPDF document with one `ComposePage` per report and writes the PDF to memory. |
| `ReportRenderer.ComposePage` (private) | `doc`, layout, context | void | Configures the page; unless fallback, composes header and footer (before the body so a probe knows which chrome blocks failed); body in a vertical-padded column with 14 pt spacing (and the fallback notice box; for a session with newer formula rules, `TestSession.HasNewerRules`, a box with `FormulaRuleSets.NewerReportText`, WP-69). |
| `ReportRenderer.InRegion` (private) | region, compose | void | Sets the current page region around an action. |
| `ReportRenderer.ConfigurePage` (private) | `page`, `settings` (PageSettings), `clampMargins` (bool) | void | Paper size and orientation, margin (clamped 18..72 in fallback), white page colour, default text style (resolved font, base size, ink). |
| `ReportRenderer.ResolveFont` (private) | `family` (string?) | string | Template font if installed (cached per name in a ConcurrentDictionary, one log line when missing) else "Lato". |
| `ReportRenderer.DrawBlocks` (private) | `col`, blocks, context | void | For each block not left out (and not a failed header/footer block in a chrome probe) adds a column item; with Anchors in the body, wraps it in Layers with a 1 pt white `@@id@@` text. |
| `ReportRenderer.AnchorFor` (internal) | block | string? | The marker text for a block with an id and not a page break; else null. |
| `ReportRenderer.LeftOut` (internal) | block, context | bool | True when the `when` condition is false, the block is tagged "internal" in a client copy, it is a formula block with no suite, a columns block whose children are all left out (an empty spaced row at the end of a kept-together section made QuestPDF drop the whole section), or hide-when-empty applies (IsEmpty errors keep the block). |
| `ReportRenderer.WhenHolds` (internal) | block, context | bool | Evaluates `block.When` with `FormulaEvaluator.EvaluateBlockWhen`; a non-boolean result or failure logs a warning and keeps the block. |
| `ReportRenderer.SessionScope` (private) | context | FormulaScope | A scope with the session's formula rules (`TestSession.Rules`, WP-69) and the session variables for `when`: overall, testType, status, failCount, passCount, recordedCount, imageCount, instrumentCount, isRetest, isSigned, hasNotes. |
| `ReportRenderer.DrawBlock` (private) | container, block, context | void | Normal pass: composes via the renderer (unknown type throws; a try/catch only rethrows). Probing pass: `Probe` first, on failure logs and draws a red box "This block could not be drawn" (remembering failed header/footer blocks). |
| `ReportRenderer.Probe` (private) | renderer, block, context | Exception? | Generates a throwaway PDF with the block alone (body blocks with the real header, footer and padding); returns the exception or null. |
| `ReportRenderer.Unprobed` (private) | region, compose | void | Temporarily turns probing off and marks "in probe chrome" while composing the real header/footer inside a probe. |

### ReportTokens.cs

`Services/Reporting/ReportTokens.cs` · 173 lines

Expands `{token}` placeholders and `[[optional segments]]` in report template text from a `ReportContext`. A segment is dropped when any token inside is empty or unknown (or a count token is zero). `{page.number}` and `{page.count}` are left in the text and later split out by `Segments`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TextSegmentKind` (enum) | - | - | Text, PageNumber, PageCount. |
| `TextSegment` (record) | Kind, Text | - | A piece of expanded text. |
| `ReportTokens` (static class) | - | - | Holds compiled regexes `\[\[(.*?)\]\]` and `\{([^{}\s]+)\}`, the count-token set and the value table. |
| `ReportTokens.Expand` | `text` (string), `context` | string | Replaces tokens outside and inside `[[ ]]` segments; a segment with a dropped token disappears; unknown tokens outside segments are left as written. |
| `ReportTokens.Segments` | `expanded` (string) | IReadOnlyList<TextSegment> | Splits around the first occurring page tokens into text and page-number/page-count segments. |
| `ReportTokens.ExpandRun` (private) | `run`, context, `inSegment` (bool), `dropped` (out bool) | string | Regex replace of each token via the value table; inside a segment, a "0" count token is blanked and sets `dropped`. |
| `ReportTokens.BuildValues` (private) | - | dictionary name -> Func<ReportContext,string?> | Token table: site.*, unit.* (label via `ExportService.UnitLabel`), session.* (dates in the current culture; pass/fail/recorded/notDone counts), suite.name/version, release.name, user.name/credentials, now. |
| `ReportTokens.Count` (private) | context, `match` (predicate) | string | Number of session results matching, formatted in the current culture. |
| `ReportTokens.Join` (private) | `first`, `second` | string | Non-blank parts joined with ", ". |

## Services/Reporting/Blocks

| File | Lines |
|---|---|
| [LayoutBlocks.cs](#layoutblockscs) | 99 |
| [PageTableLayout.cs](#pagetablelayoutcs) | 134 |
| [PanelBlocks.cs](#panelblockscs) | 133 |
| [ReportStyle.cs](#reportstylecs) | 88 |
| [SessionBlocks.cs](#sessionblockscs) | 187 |
| [SimpleBlocks.cs](#simpleblockscs) | 209 |
| [TableBlocks.cs](#tableblockscs) | 471 |

### LayoutBlocks.cs

`Services/Reporting/Blocks/LayoutBlocks.cs` · 99 lines

Renderers for blocks that lay out other content: `columns` (children side by side), `formula` (pre-rendered typeset formula bitmap) and `chart` (pre-rendered history chart bitmap). Registered through `LayoutBlocks.All`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LayoutBlocks` (static class) | - | - | Declares `All`. |
| `LayoutBlocks.All` | - | `IReadOnlyList<IBlockRenderer>` | The three renderers below. |
| `ColumnsBlockRenderer` (class) | - | - | Renderer for type `columns`. |
| `ColumnsBlockRenderer.Compose` | `container` (IContainer), `block` (ReportBlock) - uses `widths` numbers and `Children`, `context` (ReportContext) | void; adds a QuestPDF Row | Builds a Row with 12 pt spacing and one RelativeItem per width (width floored at 0.01; default widths 1,1 when none). Each cell draws `Children[i]` (empty when the block has fewer children than widths) via `ReportRenderer.ComposeBlocks`; children beyond the number of widths are not drawn. |
| `FormulaBlockRenderer` (class) | - | - | Renderer for type `formula`; constants FormulaPercent 60, PictureMaxHeight 200. |
| `FormulaBlockRenderer.Compose` | as above - uses `testId`, `showWork` | void | Looks up `formula:<testId>` in `context.Bitmaps`; draws nothing when absent. When `showWork` is set and `work:<testId>` exists, draws the shown-work bitmap under it. Both go through `ReportStyle.PictureBox` (60 percent of width, max 200 pt). |
| `ChartBlockRenderer` (class) | - | - | Renderer for type `chart`. |
| `ChartBlockRenderer.Compose` | as above - uses `title` | void | Draws the body directly when the title is blank, else inside `ReportStyle.Section`. |
| `ChartBlockRenderer.Body` (private) | container, block, context | void | If `chart:<blockId>` bitmap exists, draws it in a box of height `max(height, 20)` (default 160) with FitArea; otherwise prints a muted 8 pt "No chart data". |

### PageTableLayout.cs

`Services/Reporting/Blocks/PageTableLayout.cs` · 134 lines

Pure column-planning maths for the input page tables printed under a test in the readings block (spec E section 7.1). Given the table width, the row-label width and a list of column kinds it splits the columns into the fewest groups that fit the page and assigns point widths. No drawing, no IO.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PageColumnKind` (enum) | - | - | Reading, Calculated, Choice, YesNo, Text. |
| `PageColumnSpec` (readonly record struct) | `Kind` (PageColumnKind), `NaturalWidthPt` (double, default 0) | - | One column to lay out; natural width only matters for Choice (width of its longest item in points). |
| `PageColumnGroup` (record) | `ColumnIndexes` (IReadOnlyList<int>), `WidthsPt` (IReadOnlyList<double>) | - | One group: indexes into the input list and their widths. |
| `PageTableLayout` (static class) | - | - | Constants MinColumnPt 60, TextMinFraction 0.12, ChoiceMaxFraction 0.25. |
| `PageTableLayout.Plan` | `widthPt` (double) table width, `labelWidthPt` (double) row label width, `columns` (IReadOnlyList<PageColumnSpec>) | `IReadOnlyList<PageColumnGroup>` - empty for no columns | usable = max(0, width - label). Finds the smallest group count whose even split (larger groups first, e.g. 9 columns -> 5+4) has every group's minimum widths summing within usable; then builds each group with `Widths`. If even one column per group does not fit, ends with one column per group. |
| `PageTableLayout.MinWidth` (private) | `c` (PageColumnSpec), `widthPt` (double) | double | Text columns: max(60, 12 percent of width); all others 60. |
| `PageTableLayout.SizesFit` (private) | `n` (int) columns, `groupCount` (int), `mins` (double[]), `usable` (double) | bool | True when every group of the even split has its minimum widths summing to at most usable (1e-9 tolerance). |
| `PageTableLayout.Widths` (private) | `cols` (PageColumnSpec[]) of one group, `widthPt`, `usable` | `IReadOnlyList<double>` | Text columns start at 0, Choice columns at their natural width clamped to [60, max(60, 25 percent of width)], others at 60. If fixed widths plus text minimums exceed usable, choice columns drop to 60. Remaining space is shared equally among text columns (each at least the text minimum); with no text column the remainder is spread evenly across all columns. |

### PanelBlocks.cs

`Services/Reporting/Blocks/PanelBlocks.cs` · 133 lines

The panel-style blocks of a test report: letterhead, overall-result badge, shaded info panel of label/value rows (with token expansion) and the test equipment table. Registered through `PanelBlocks.All`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PanelBlocks` (static class) | - | - | Declares `All`. |
| `PanelBlocks.All` | - | `IReadOnlyList<IBlockRenderer>` | LetterheadBlock, ResultBadgeBlock, InfoPanelBlock, InstrumentsBlock. |
| `LetterheadBlock` (class) | - | - | Type `letterhead`. |
| `LetterheadBlock.Compose` | container, block, context | void | `ShowOnce()` so only the first page carries it; draws `ReportLetterhead.Compose(context.Letterhead)`. |
| `ResultBadgeBlock` (class) | - | - | Type `resultBadge`. |
| `ResultBadgeBlock.Compose` | container, block (`showCounts` flag), context | void | Right-aligned bordered badge of the session's `OverallResult` (default Incomplete) in upper case, coloured by `ReportStyle.StatusColor`; when `showCounts`, a muted line "N pass · M fail" counted from `session.Results`. |
| `InfoPanelBlock` (class) | - | - | Type `infoPanel`. |
| `InfoPanelBlock.Compose` | container, block (`title`, `rows` array of objects with `label`/`value`), context | void | Shaded padded panel: title in small upper-case caps, then one Row per entry with an 85 pt muted label and the value after `ReportTokens.Expand`; a blank value prints an em dash. |
| `InfoPanelBlock.RowText` (private) | `row` (JsonObject), `name` (string) | string? | The row property as a string (JSON string, or `ToString()` of another value); null when missing. |
| `InstrumentsBlock` (class) | - | - | Type `instruments`. |
| `InstrumentsBlock.IsEmpty` | block, context | bool | True when the session has no instruments (for hide-when-empty). |
| `InstrumentsBlock.Compose` | block (`title`, default "Test equipment") | void | Four-column table (instrument, make/model, serial number, calibration due) with striped rows; missing make/serial print an em dash, a missing calibration date prints "Not recorded"; the date uses the current culture's short format. |

### ReportStyle.cs

`Services/Reporting/Blocks/ReportStyle.cs` · 88 lines

Internal static helper with the fixed report colours (Ink, Muted, Rule, Fill, HeaderFill, FailColor, PassColor), the section wrapper, picture sizing and the table cell helpers used by all block renderers.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReportStyle` (internal static class) | - | - | Colour constants and helpers. |
| `ReportStyle.StatusColor` | `status` (string?) | string hex colour | Pass -> green, Fail -> red, anything else muted grey. |
| `ReportStyle.Section` | `container`, `title` (string), `body` (Action<IContainer>) | void | Column with the title in 8 pt semibold muted upper case above the body. |
| `ReportStyle.PageCapHeight` | `context` | double | Content height of the page (from `ContentSize`) minus 60, never below 60: the height cap for a picture. |
| `ReportStyle.PaperSize` | `page` (PageSettings) | PageSize | A4 else Letter, turned for landscape; the one place the renderer, the picture estimate and the readings block read the paper from. |
| `ReportStyle.ClampedMargin` | `page` | double | The margin clamped to the designer's range (`PropertyRules.MinMargins`..`MaxMargins`, 18..72); NaN -> 36. |
| `ReportStyle.ContentSize` | `page` (PageSettings) | (double Width, double Height) | `PaperSize` less twice `ClampedMargin`; each at least 50. |
| `ReportStyle.PictureBox` | `container`, `png` (byte[]), `context`, `percent` (double) share of content width, `maxHeight` (double), `fixedWidth` (double?) | void; throws `InvalidOperationException` when the bytes cannot be decoded | Reads the PNG header with SkiaSharp to get the aspect ratio, estimates the height, and calls `EnsureSpace(estimate)` so the picture moves to the next page instead of shrinking. With a positive `fixedWidth` the picture is that wide (capped at content width) with FitWidth; otherwise it takes `percent` (1..100) of the width in a Row (spacer item fills the rest), capped at `maxHeight`, FitArea. |
| `ReportStyle.HeaderCell` | `container` | IContainer | Header-fill background with 4/5 pt padding. |
| `ReportStyle.Cell` | `table` (TableDescriptor), `shade` (bool), `context` | IContainer | Adds a table cell with white or (when `shade` and the layout's TableStripe is on) light grey background, a 0.5 pt bottom rule and padding. |

### SessionBlocks.cs

`Services/Reporting/Blocks/SessionBlocks.cs` · 187 lines

Session-level blocks: notes, signature, key images and follow-ups, with their hide-when-empty rules. The registry class `SessionBlocks` is declared at the end of the file.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `NotesBlock` (class) | - | - | Type `notes`. |
| `NotesBlock.Compose` | container, block (`title`, `source`, `pageItem`), context | void | With `source` = "suite", one paragraph per general note of the resolved suite (or the legacy protocol); with "page", one paragraph per entry of the input page item `pageItem` (`ReportPageData.ItemTexts`); otherwise the session notes as a single text. Inside a Section (default title "Notes"), or the practice comments box. |
| `NotesBlock.IsEmpty` | block, context | bool | True when every paragraph of the chosen source is blank. |
| `NotesBlock.IsSuiteSource` (private) | block | bool | True when `source` equals "suite" (ordinal). |
| `NotesBlock.SuiteNotes` (private) | context | IReadOnlyList<string> | Suite general notes, else protocol general notes, else empty. |
| `SignatureBlock` (class) | - | - | Type `signature`. |
| `SignatureBlock.Compose` | container, block (`showSigned` default true, `lines` strings), context | void | For a signed session (and `showSigned`) draws a bordered "ELECTRONICALLY SIGNED" box with "SignedBy, SignedCredentials", the local signing date ("f" format, current culture) and, when version > 1, an "Amended after signing: version N" note. Otherwise draws the sign-off lines: a first flexible line and further 150 pt lines, each a rule with the token-expanded caption beneath; no lines configured draws nothing. |
| `KeyImagesBlock` (class) | - | - | Type `keyImages`. |
| `KeyImagesBlock.Compose` | block (`perRow` clamped 1..3, default 2; `showCaptions` default true; `title` default "Images") | void | Grid of `context.KeyImages`, each row kept together (`ShowEntire`) with 10 pt spacing; short rows are padded with empty items. A picture with zero bytes prints only its caption in the failure colour. |
| `KeyImagesBlock.IsEmpty` | block, context | bool | True when there are no key images. |
| `FollowUpsBlock` (class) | - | - | Type `followUps`. |
| `FollowUpsBlock.Compose` | block (`title`, `filter`) | void | One entry per follow-up: semibold title, then muted "severity" (or "No severity") . |
| `FollowUpsBlock.IsEmpty` | block, context | bool | True when the filter leaves no items. |
| `FollowUpsBlock.Items` (private) | block, context | IReadOnlyList<ReportFollowUp> | All follow-ups when `filter` is "all", otherwise only the open ones. |
| `SessionBlocks` (static class) | - | - | Holds `All`. |
| `SessionBlocks.All` | - | IReadOnlyList<IBlockRenderer> | The four renderers above. |

### SimpleBlocks.cs

`Services/Reporting/Blocks/SimpleBlocks.cs` · 209 lines

The simple blocks: text, heading, spacer, rule, page break and template image, plus two shared helpers for alignment and for writing page-number tokens into a text descriptor.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SimpleBlocks` (static class) | - | - | Registry `All` and helpers. |
| `SimpleBlocks.All` | - | IReadOnlyList<IBlockRenderer> | Text, Heading, Spacer, Rule, PageBreak, Image. |
| `SimpleBlocks.Aligned` | `container`, `align` (string?) | IContainer | "center" -> AlignCenter, "right" -> AlignRight, anything else AlignLeft. |
| `SimpleBlocks.Write` | `text` (TextDescriptor), `expanded` (string), `span` (Action<TextDescriptor,string>) | void | Splits the expanded string with `ReportTokens.Segments`; page-number and page-count tokens become `CurrentPageNumber()` / `TotalPages()`, plain runs go through the `span` callback. |
| `TextBlock` (class) | - | - | Type `text`. |
| `TextBlock.Compose` | block (`text`, `style`, `align`, `size`, `semibold`, `letterSpacing`) | void | Expands tokens, aligns, and writes the text with the default style from `StyleOf`. |
| `TextBlock.StyleOf` (private) | `text` (TextStyle), block, `style` (string) | TextStyle | title (20 pt semibold ink), subtitle (10.5 muted), caption (8 muted), small (7.5 muted), otherwise ink; then optional `size`, `semibold`, `letterSpacing` override. |
| `HeadingBlock` (class) | - | - | Type `heading`. |
| `HeadingBlock.Compose` | block (`text`, `level` default 2) | void | Semibold text at 14/12/11 pt for levels 1/2/other; levels 1 and 2 get a 0.75 pt rule in the layout accent colour 3 pt beneath. |
| `SpacerBlock` (class) | - | - | Type `spacer`. |
| `SpacerBlock.Compose` | block (`height`, default 12) | void | Fixed-height empty container. |
| `RuleBlock` (class) | - | - | Type `rule`. |
| `RuleBlock.Compose` | block (`color` = "accent" or default grey, `thickness` default 0.75) | void | Horizontal line. |
| `PageBreakBlock` (class) | - | - | Type `pageBreak`. |
| `PageBreakBlock.Compose` | container | void | `container.PageBreak()`. |
| `ImageBlock` (class) | - | - | Type `image`. |
| `ImageBlock.Compose` | block (`image` stored path, `caption`, `align`, `width`) | void | Looks up `image:<path>` in the bitmaps. Missing or empty bytes draw "Picture missing: <caption or path>" in the failure colour. Otherwise draws the picture via `ReportStyle.PictureBox` (fixed width when `width` > 0, aligned; else full width) capped at `PageCapHeight`, with an optional aligned 8 pt caption below. |

### TableBlocks.cs

`Services/Reporting/Blocks/TableBlocks.cs` · 471 lines

The summary table (one row per result, configurable columns) and the readings block (per-test criteria, readings table, input page tables, notes, formula and shown-work pictures, step images). `TableBlocks` holds shared formatting helpers; `PageTablesDrawing` draws the printed input pages.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TableBlocks` (static class) | - | - | Registry `All` (SummaryTableBlock, ReadingsBlock) and helpers. |
| `TableBlocks.C` (private property) | - | CultureInfo | `CultureInfo.CurrentCulture`. |
| `TableBlocks.LimitText` | `r` | string | An em dash for a Recorded result, else `r.LimitDisplay`. |
| `TableBlocks.InCulture` | `storedNumber` (string) | string | Trimmed number with "." replaced by the current culture's decimal separator (digits kept as typed). |
| `TableBlocks.FixedCount` | `input` (SuiteInput?) | int | Number of readings of a fixed-count input (rule parses as integer > 1), else 0 for null, "1", "n" or unparsable. |
| `TableBlocks.MultiReadingText` | `r` (TestResult), `inputId` (string), `fixedCount` (int) | string? | Collects stored keys with "#" belonging to the input (via `ReadingKeys.TryParse`), lists readings 1..max(highest index, fixedCount) comma-separated (missing -> em dash, numbers in culture), then "(mean x)" of the parsable ones at the test's decimals. Null when no multi-reading key exists. |
| `TableBlocks.ReadingRows` | `r`, `definition` (TestDefinition?), `suite` (ResolvedSuite?) | List<(Label, Target, Value)> | With a definition: one row per input - value from MultiReadingText (not for checklists) or the stored single value (number in culture, else raw, else em dash), target from `TestEvaluator.Target` when the definition has targets, units appended. Without a definition: one row per stored key/value. |
| `TableBlocks.LimitedImage` | container, `png`, `percent` (int), context | void | `ReportStyle.PictureBox` with max height 200. |
| `TableBlocks.SectionNames` | block, `name` (string) | IReadOnlyList<string>? | A property as a list of section names: an array, or a single string as a one-item list; null when unset. |
| `SummaryTableBlock` (class) | - | - | Type `summaryTable`. |
| `SummaryTableBlock.IsEmpty` | block, context | bool | True when `Rows` is empty. |
| `SummaryTableBlock.Rows` (private) | block (`filter`: all/failed/section, `section`), context | List<TestResult> | Session results filtered to Fail, or to the first named section (case-insensitive), or all. |
| `SummaryTableBlock.Header` / `Width` (private) | `column` (string) [, `cols`] | string / void | Header text and column width definition (number 20 pt constant; others relative weights) per column id; unknown ids act as Notes. |
| `SummaryTableBlock.PreviousOf` (private) | `r`, context | double? | The result's own `PreviousValue`, else the first non-null `ResultValue` of the same test (matching id or previous ids via `Suite.IdsOf`) in the previous session. |
| `SummaryTableBlock.Previous` / `Change` (private) | `r`, context | string | Previous value formatted at the test's decimals, and signed difference (rounded to 0..6 decimals); em dash when either value is missing. |
| `SummaryTableBlock.CellText` (private) | `column`, `r`, `number` (int), context | string | Text of one cell per column id (number, test name, section, "display unit", limits, status, previous, change, notes). |
| `SummaryTableBlock.Compose` | block (`columns`, `groupBySection`, `title`) | void | Keeps known, distinct, lower-cased column ids (default six columns if none), optionally groups rows into section bands (null section -> "Other"), numbers rows continuously, shades alternate rows, colours Number muted, Test semibold, Status coloured by result. |
| `ReadingsBlock` (class) | - | - | Type `readings`. |
| `ReadingsBlock.IsEmpty` | block, context | bool | True when `Entries` is empty. |
| `ReadingsBlock.Entries` (private) | block, context | List<TestResult> | Results that have inputs or notes, limited to the `sections` property if set and (with `skipNotPerformed`) excluding Not performed. |
| `ReadingsBlock.Compose` | block (flags showTargets, showCriteria, showNotes, showFormula, showWork, showStepImages, showPages, groupBySection, title) | void | Column of tests (10 pt spacing, optional section headings). A test is kept whole (`ShowEntire`) unless it has formula/work/step pictures or pages. |
| `ReadingsBlock.PageContentWidth` (private) | context | double | `ReportStyle.PaperSize` width less twice `ReportStyle.ClampedMargin`. |
| `ReadingsBlock.ComposeTest` (private) | `test` (ColumnDescriptor), `r`, context, show flags, `pages`, `contentWidthPt` | void | Test name and coloured status, criteria text, readings table (Reading / Target / Entered), the input pages, notes, then (suite sessions only) formula and work pictures at 60 percent width and step images at 50 percent; a missing step picture prints "Picture missing" in the failure colour. |
| `PageTablesDrawing` (internal static class) | - | - | Draws input pages; constants LabelWidthPt 80, NumberLabelWidthPt 30, CharWidthPt 4.6, CellPaddingPt 10. |
| `PageTablesDrawing.Compose` | container, `page` (ReportPageTable), context, `widthPt` | void | Page name, each grid via `ComposeGrid`, then page cells as a two-column striped table. |
| `PageTablesDrawing.KindOf` (private) | `grid`, `index` | PageColumnKind | calculated -> YesNo when every non-empty printed cell is "Yes"/"No", else Calculated; choice -> Choice; text -> Text; other -> Reading. |
| `PageTablesDrawing.ComposeGrid` (private) | container, `grid` (ReportPageGrid), context, `widthPt` | void | Label column is 30 pt when all row labels are digits (or empty), else 80 pt; choice natural width = longest cell length x 4.6 + 10; plans groups with `PageTableLayout.Plan` and draws one table per group, each repeating the row label column. |

## Services/Simulation

| File | Lines |
|---|---|
| [ComputeSetup.cs](#computesetupcs) | 294 |
| [DiskStageCache.cs](#diskstagecachecs) | 403 |
| [ExportSimulationStudy.cs](#exportsimulationstudycs) | 95 |
| [PhantomMaterialOverrides.cs](#phantommaterialoverridescs) | 315 |
| [SimulationDose.cs](#simulationdosecs) | 47 |
| [SimulationDoseTables.cs](#simulationdosetablescs) | 286 |
| [SimulationEstimates.cs](#simulationestimatescs) | 282 |
| [SimulationJobRecords.cs](#simulationjobrecordscs) | 109 |
| [SimulationJobs.Acquisition.cs](#simulationjobsacquisitioncs) | 201 |
| [SimulationJobs.Background.cs](#simulationjobsbackgroundcs) | 102 |
| [SimulationJobs.cs](#simulationjobscs) | 597 |
| [SimulationJobs.Lifecycle.cs](#simulationjobslifecyclecs) | 98 |
| [SimulationJobs.Reconstruction.cs](#simulationjobsreconstructioncs) | 132 |
| [SimulationNavigator.cs](#simulationnavigatorcs) | 27 |
| [SimulationPhysicsVersion.cs](#simulationphysicsversioncs) | 55 |
| [SimulationRequestMapper.cs](#simulationrequestmappercs) | 244 |
| [SimulationStorageSettings.cs](#simulationstoragesettingscs) | 88 |
| [SimulationStore.cs](#simulationstorecs) | 408 |
| [SimulationThumbnails.cs](#simulationthumbnailscs) | 318 |
| [SimulationThumbnails.Slices.cs](#simulationthumbnailsslicescs) | 83 |
| [SimulationVolumeReader.cs](#simulationvolumereadercs) | 65 |

### ComputeSetup.cs

`Services/Simulation/ComputeSetup.cs` · 294 lines

Static compute set-up of the app: the user's per-computer choice (Auto or CPU only, persisted as `compute-settings.json` in the data folder) and this session's GPU. The GPU is probed lazily through `DeviceProbe` (timeout, crash sentinel file) on the thread pool or on the first acquisition that resolves operators; a device lost mid-job turns the GPU off for the session. All shared state (`_settings`, `_state`, `_status`, `_factory`, `_probing`) is guarded by one `Lock`. `Changed` is raised on any thread outside the lock. `Probe` is a test seam.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `GpuState` (enum) | - | - | NotChecked, Checking, Ready, Unavailable, TurnedOff. |
| `ComputeSettings` (record) | `Policy` (ComputePolicy) | - | The persisted choice. |
| `ComputeSetup` (static class) | - | - | Holder; constants `FileName`, `DefaultProbeTimeout` (20 s), status texts. |
| `ComputeSetup.Probe` | - | `Func<IGpuDevice?>` (internal get/set) | Opens the GPU device (default `DawnGpuDevice.Create`); tests replace it. |
| `ComputeSetup.Changed` | - | event Action | Raised when the choice or GPU state changes. |
| `ComputeSetup.Policy` | - | ComputePolicy | Current choice; loads the file on first read (under lock). |
| `ComputeSetup.State` | - | GpuState | Current GPU state. |
| `ComputeSetup.StatusText` | - | string | CPU-only text under CpuOnly, else the adapter name / reason. |
| `ComputeSetup.Options` | - | ComputeOptions | CpuOnly -> `(CpuOnly, null, 0)`; Auto -> `(Auto, SessionGpu factory, 0)`. |
| `ComputeSetup.SetPolicy` | `policy` (ComputePolicy) | bool - false when the file could not be written | Writes the JSON (IO errors logged), stores the choice, closes the GPU under CpuOnly, raises Changed, starts a probe under Auto. |
| `ComputeSetup.StartProbe` | - | Task | Returns the running probe, or completed when already checked / CPU only; otherwise sets Checking and runs `RunProbe` on the thread pool; raises Changed. |
| `ComputeSetup.TryAgain` | - | Task | Clears the crash sentinel, then (unless a probe runs) closes the GPU, resets to NotChecked and starts a probe. |
| `ComputeSetup.UseForTests` | `folder`, `probe`, `timeout` | void | Resets all state, swaps data folder/probe/timeout. |
| `ComputeSetup.Folder` / `SentinelPath` (private) | - | string | Data folder (test override or `GlobalConfig.appFolder`) and the sentinel file path. |
| `ComputeSetup.CloseLocked` (private) | - | void | Under the lock and not during a probe: detaches and disposes the factory, resets state to NotChecked unless Unavailable/TurnedOff (those keep their reason). |
| `ComputeSetup.WaitForGpu` (private) | - | GpuDeviceFactory? | Starts/awaits the probe (blocking `Wait`), turns the factory off if its device is lost, returns the factory only when available. |
| `ComputeSetup.RunProbe` (private) | - | void | Runs `DeviceProbe.Run`; any failure (not a cancel) becomes a Failed result; logs; under the lock clears `_probing`, disposes the device if CPU only was chosen meanwhile, else creates the `GpuDeviceFactory` (Ready) or sets Unavailable; raises Changed. |
| `ComputeSetup.OnTurnedOff` (private) | `reason` (string) | void | Sets TurnedOff with explanation, logs, raises a user warning notice and Changed. |
| `ComputeSetup.Load` (private) | - | ComputeSettings | Reads the file; unreadable or non-CpuOnly values give Auto. |
| `SessionGpu` (private class, `IGpuDeviceFactory`) | - | - | Adapter handed to the library. |
| `SessionGpu.Name` | - | string | Factory name or "WebGPU". |
| `SessionGpu.IsAvailable` | - | bool | `WaitForGpu() is not null` (may block on the probe). |
| `SessionGpu.Operators` | `cpu` (OperatorSet) | OperatorSet | GPU operators over the CPU ones, or `cpu` when no GPU. |

### DiskStageCache.cs

`Services/Simulation/DiskStageCache.cs` · 403 lines

Content-addressed stage cache on disk under `SimulationCache/.stages/` (implements `IStageCache`). Sinograms and CT volumes go to `.osim`, detector/scatter results to `.ostage`, HU calibration and stage producers to JSON; derived values with no file form live in an `InMemoryStageCache` (512 MB LRU). Files are written to a temp name then renamed; damaged files are deleted and treated as misses; reads refresh the file's write time; after each file write, least recently used files are deleted until the folder is under `GlobalConfig.simulationStageCacheCapBytes`, except keys held by a running job (`Hold`). One shared instance per folder (`For`). Also declares `DiskStageCacheHold`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DiskStageCache` (class) | `folder` (string), `capBytes` (Func<long>?), `memoryCapBytes` (long) | - | Throws on blank folder; resolves the full path; cap defaults to the app setting; creates the memory cache. |
| `DiskStageCache.For` | `store` (SimulationStore) | DiskStageCache | Process-wide cache for `<CacheRoot>/.stages` (ConcurrentDictionary by path). |
| `DiskStageCache.Folder` | - | string | The cache folder. |
| `DiskStageCache.TryGet` | `key` (string, lower-case hex), `value` (out object?) | bool | Validates the key; checks memory, then each file form (osim, ostage, hucal.json, producer.json); a successful read touches the file's write time. |
| `DiskStageCache.Set` | `key`, `value` (object) | void | Writes by type (Sinogram, CtImageVolume -> osim; HuCalibration, StageProducer -> JSON; supported stage results -> ostage; anything else in memory only), then evicts to the cap. |
| `DiskStageCache.Hold` | - | DiskStageCacheHold | One job's view that pins what it reads/writes. |
| `DiskStageCache.SizeBytes` | - | long | Sum of cache file sizes (temp files excluded). |
| `DiskStageCache.MemoryBytes` | - | long | Estimated bytes held in memory. |
| `DiskStageCache.Retain` / `Release` | `key` | void | Increment / decrement the per-key hold count under the gate. |
| `DiskStageCache.EvictToCap` (private) | - | void | Under the gate, lists entries; if over the cap deletes oldest (write time, then name) files whose key is not held until under; logs the count. |
| `DiskStageCache.Entries` (private) | - | List<Entry> | All non-temp files with key (name up to the first dot), size, last-write UTC; locked/deleted files skipped. |
| `DiskStageCache.Touch` (private static) | `file` | void | Sets last-write time to now; failures logged. |
| `SinogramMeta` / `VolumeMeta` / `KindOnly` (private records) | - | - | Metadata JSON of .osim entries. |
| `DiskStageCache.ToOsim` (two private overloads) | `Sinogram` or `CtImageVolume` | OsimData | Sinogram with kind+row Z metadata; volume as slices x rows views of one detector row with geometry metadata. |
| `DiskStageCache.ReadOsim` (private) | `stream` | object | Reads the container, dispatches on metadata kind to a Sinogram or a CtImageVolume (checks slice count x rows equals views and columns equals channels, else `InvalidDataException`); unknown kind throws. |
| `DiskStageCache.ReadCalibration` / `ReadProducer` (private) | `stream` | object | JSON readers; empty entries throw `InvalidDataException`. |
| `DiskStageCache.PathOf` (private) | key, extension | string | Folder + key + extension. |
| `DiskStageCache.CheckKey` (private) | key | void | Throws `ArgumentException` unless non-empty lower-case hex. |
| `DiskStageCache.TryRead` (private) | file, read func, out value | bool | Opens shared read; damaged-file exceptions (Osim/InvalidData/Json/Argument/EndOfStream) delete the file and return false; IO/access errors return false. |
| `DiskStageCache.Write` (private) | file, write action | void | Creates the folder, writes `file.<guid>.tmp`, renames over `file`; any exception but a cancel is logged and the temp deleted. |
| `DiskStageCache.TryDelete` (private) | file | bool | Deletes, logging IO failures. |
| `DiskStageCache.MemoryKeys` | - | IReadOnlyCollection<string> | Keys held in memory only (tests). |
| `DiskStageCacheHold` (class) | `cache` (internal ctor) | - | `IStageCache` + `IDisposable` job view. |
| `DiskStageCacheHold.TryGet` | key, out value | bool | Delegates; a hit is pinned. |
| `DiskStageCacheHold.Set` | key, value | void | Pins the key before writing so the eviction the write triggers can't take it. |
| `DiskStageCacheHold.Dispose` | - | void | Releases every pinned key once. |
| `DiskStageCacheHold.Keep` (private) | key | void | Adds to the held set and retains it (no-op once disposed). |

### ExportSimulationStudy.cs

`Services/Simulation/ExportSimulationStudy.cs` · 95 lines

Export DICOM of a simulated study: copies the files of one reconstruction folder byte for byte into a new `<study> – <reconstruction>` folder under a chosen destination, on the thread pool with progress. Files go to a hidden `.<name>.partial` folder that is renamed on success and deleted on failure or cancel.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ExportProgress` (record struct) | `Done` (int), `Total` (int) | - | Files copied so far and total. |
| `ExportSimulationStudy` (static class) | - | - | Constants `NoFilesMessage`, `PartialSuffix`. |
| `ExportSimulationStudy.FolderName` | `studyName`, `reconstructionName` (string) | string | `SeriesZipExporter.SafeName("study – reconstruction")`. |
| `ExportSimulationStudy.ExportAsync` | `reconstructionFolder`, `destinationFolder`, `folderName` (string), `progress` (IProgress<ExportProgress>?), `ct` | Task<string> - the folder made | Lists the files (ordinal order; none -> `InvalidOperationException(NoFilesMessage)`), picks a free target name (" (2)"...), recreates the partial folder, copies each file with async 80 KB streams reporting progress and honouring `ct`, then `Directory.Move` partial -> target; deletes the partial folder in `finally` unless done. |
| `ExportSimulationStudy.FreeFolder` (private) | parent, name | string | First non-existing `name`, `name (2)`, ... |

### PhantomMaterialOverrides.cs

`Services/Simulation/PhantomMaterialOverrides.cs` · 315 lines

Loader and validator for `phantom-materials.json` in the data folder (decision D19): a qualified user may replace cited values (density, mass fractions, MR relaxation, acoustic values) of built-in phantom materials. Only built-in materials and only cited values may be replaced; every replaced value is marked `SourceId.UserEntered` and the variant name gains "user-entered". A missing file is created from a commented template; an unreadable file gives built-ins plus a problem message. The result is cached per data folder. (At this commit nothing in the app calls it; only tests do.)

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PhantomMaterialsFile` (class) | - | - | JSON root: `Materials` list. |
| `PhantomMaterialOverride` (class) | - | - | One entry: Key, Source, DensityGPerCm3, MassFractions (by atomic number), MrRelaxation list, SpeedOfSoundMPerS, AttenuationDbPerCmPerMHz, AcousticDensityGPerCm3 (all nullable = keep built-in). |
| `MrRelaxationOverride` (class) | - | - | FieldStrengthTesla, T1Ms, T2Ms. |
| `PhantomMaterialOverrideResult` (record) | `Library`, `Overrides`, `Problems`, `SourceNotes` | - | What the file gave. |
| `PhantomMaterialOverrideResult.IsUserEntered` | `key` (string) | bool | True when an accepted override has this key. |
| `PhantomMaterialOverrides` (static class) | - | - | `FileName`, `UserEnteredMark`, JSON options (case-insensitive, comments, trailing commas, unmapped members disallowed). |
| `PhantomMaterialOverrides.FilePath` | `appFolder` | string | Full path of the JSON file. |
| `PhantomMaterialOverrides.Current` | - | PhantomMaterialOverrideResult | Cached result for `GlobalConfig.appFolder`, loaded on first use or after the folder changes (no lock). |
| `PhantomMaterialOverrides.Reload` | - | void | Drops the cache. |
| `PhantomMaterialOverrides.Load` | `appFolder` | PhantomMaterialOverrideResult | Missing file -> writes the template and returns built-ins; read/parse errors -> built-ins + one problem; otherwise `Apply`, logging each problem. |
| `PhantomMaterialOverrides.Apply` | `file` (PhantomMaterialsFile) | PhantomMaterialOverrideResult | For each entry: requires a key that is a built-in, not duplicated; builds the overridden material with `Override`; entries with problems or no change are skipped whole and reported; collects Source notes; builds a library from the accepted overrides (built-in when none). |
| `PhantomMaterialOverrides.Override` (private) | `b` (PhantomMaterial), `e` (entry), `problems` | PhantomMaterial? | Replaces density, mass fractions (keys parsed as atomic numbers), MR T1/T2 at matching field strengths (within 1e-6 T) and acoustic values, all via `Replace`/`Allowed`; null when any problem or nothing changed; the material ctor's `ArgumentException` (e.g. fractions not summing to 1) becomes a problem. |
| `PhantomMaterialOverrides.Replace` (private) | `name`, `builtIn` (Sourced<double>?), `value` (double?), `problems`, `changed` (ref bool) | Sourced<double>? | Returns the built-in when no value given; refuses when the built-in has no value or is not cited or the value is not a positive finite number; else a `UserEntered` value. |
| `PhantomMaterialOverrides.Positive` (private) | name, value, problems | bool | True for finite values > 0, else adds a problem. |
| `PhantomMaterialOverrides.Allowed` (private) | name, source (SourceId), valid (bool), problems | bool | False when invalid or the built-in's source is AssumedStartingValue / FittedCtNumber / UserEntered (adds a problem). |
| `PhantomMaterialOverrides.Template` | - | string | The commented template file text listing the built-in keys. |

### SimulationDose.cs

`Services/Simulation/SimulationDose.cs` · 47 lines

Computes the dose and acquisition fields of a simulated CT acquisition for the DICOM writer.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SimulationDose` (static class) | - | - | Constant `HeadBowtie`. |
| `SimulationDose.PhantomFor` | `bowtie` (string) | CtdiPhantomSize | Delegates to `SimulationDoseTables.PhantomFor`: head bowtie -> Head16, else Body32. |
| `SimulationDose.For` | `request` (CtAcquisitionRequest), `cache` (INormalisedCtdiCache), `options` (CtdiDoseOptions?), `progress` (IProgress<double>?), `cancellationToken` | SimulationDoseInfo | Throws `ArgumentException` for a non-CT unit; resolves the bowtie name, gets the normalised CTDIw (cache or one dose run) via `SimulationDoseTables.Normalised`; returns CTDIvol (axial, pitch 1), tube current = mAs / rotation time, exposure time in ms of one rotation, single collimation (row width at isocentre) and total collimation. |

### SimulationDoseTables.cs

`Services/Simulation/SimulationDoseTables.cs` · 286 lines

The single CTDI table service of the simulation: one cache entry per (unit without rotation time and grid, kV grid point, bowtie), a one-row `NormalisedCtdiTable` from a ~15 s dose run, stored under `SimulationStore.CtdiRoot`. The tube voltage between grid points (20 kV steps) is interpolated linearly, so set-up and DICOM tags agree. Missing entries are made as "Dose table" background simulation jobs, de-duplicated per key in a lock-guarded `Running` dictionary.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SimulationDoseTables` (static class) | - | - | Constants LegacyFolderName "ctdi", AxialPitch 1, KvStep 20, HeadBowtie "head". |
| `SimulationDoseTables.ComputeMissing` | - | bool (internal get/set) | False in tests: missing entries are not made. |
| `SimulationDoseTables.KvsOf` | `unit` | IReadOnlyList<double> | Grid from KvMin in 20 kV steps plus KvMax; throws for non-CT. |
| `SimulationDoseTables.GridKvs` | `unit`, `kv` | IReadOnlyList<double> | The grid voltage(s) whose entries give `kv`: the end when beyond it, the exact point, else the two around it. |
| `SimulationDoseTables.PhantomFor` | `bowtie` | CtdiPhantomSize | Head16 for "head" (case-insensitive), else Body32. |
| `SimulationDoseTables.DoseUnit` | `unit` | SimulatedUnitDefinition | Copy with rotation time 1 s and no anti-scatter grid (what does not change CTDI). |
| `SimulationDoseTables.EntryKey` | `unit`, `kv`, `bowtie`, `options` | string | `NormalisedCtdiTable.KeyFor` of the dose unit, kV, options (default) and bowtie/phantom. |
| `SimulationDoseTables.Cache` | `store` | INormalisedCtdiCache | A `DirectoryNormalisedCtdiCache` over `CtdiRoot`. |
| `SimulationDoseTables.CachedNormalised` | `unit`, `kv`, `bowtie`, `cache` | double? | Normalised CTDIw (mGy/mAs) interpolated from cached entries; null if any needed entry is missing (no work). |
| `SimulationDoseTables.Normalised` | unit, kv, bowtie, cache, options, progress, token | double | Same, but a missing entry is made now via `CtdiTables.GetOrCompute`, progress spread over the grid points. |
| `SimulationDoseTables.Cached` | unit, kv, bowtie, `mAs`, `store` | CtdiVolume? | Instant CTDIvol from the cache, or null. |
| `SimulationDoseTables.Estimate` | `normalised`, `bowtie`, `mAs` | CtdiVolume | `Ctdi.Volume(normalised * mAs, pitch 1)` labelled with the bowtie's phantom. |
| `SimulationDoseTables.EnsureAsync` (public) | unit, kv, bowtie, store | Task<bool> | Makes missing entries as jobs unless `ComputeMissing` is false; true when all are present. |
| `SimulationDoseTables.EnsureAsync` (internal) | unit, kv, bowtie, store, `make` (func) | Task<bool> | Lists missing grid entries; under the gate starts one task per entry not already running (a dropped job is replaced), registers it, and returns a task that completes with all of them; never faults. |
| `SimulationDoseTables.MakeTask` | - | Func (internal get/set) | Default maker: `SimulationJobs.RunBackground(DoseTable, "", JobName, work)` where the work marks the control started and calls `Make`. |
| `SimulationDoseTables.DropWaiting` | `keys` (IEnumerable<string>) | void | Cancels the dose jobs of those keys that have not started (outside the lock). |
| `DoseJobControl` (internal class) | - | - | Per-job handle with a cancellation source. |
| `DoseJobControl.Token` / `HasStarted` / `IsDropped` | - | token / bool / bool | Drop token; whether work started; whether dropped. |
| `DoseJobControl.Start` | - | void | Marks started (interlocked). |
| `DoseJobControl.DropIfWaiting` | - | bool | Cancels unless started; false if already started or disposed. |
| `DoseJobControl.End` | - | void | Disposes the token source. |
| `SimulationDoseTables.JobName` | unit, kv, bowtie | string | "name · 120 kV · body bowtie" (current culture). |
| `SimulationDoseTables.MadeAsync` (private) | `job` (Task<NormalisedCtdiTable?>) | Task<bool> | True when the job produced a table. |
| `SimulationDoseTables.Observed` (private) | job, key, control | Task<bool> | Awaits; exceptions logged and false; in `finally` removes its own `Running` entry (same control) and ends the control. |
| `SimulationDoseTables.Text` | `volume` (CtdiVolume) | string | "CTDIvol,32 13.4 mGy" (current culture). |
| `SimulationDoseTables.Make` (private) | unit, kv, bowtie, store, token | NormalisedCtdiTable? | `CtdiTables.GetOrCompute` for one grid point; Invalid-operation/argument/data/IO/key-not-found logged and null. |
| `SimulationDoseTables.BowtieName` (private) | unit, bowtie | string | The unit's own spelling of the bowtie. |
| `SimulationDoseTables.Interpolate` (private) | values, kv | double | The single value, or linear interpolation between the two grid values. |
| `SimulationDoseTables.BowtiesOf` | `unit` | IReadOnlyList<string> | Bowtie names (empty for non-CT). |

### SimulationEstimates.cs

`Services/Simulation/SimulationEstimates.cs` · 282 lines

The set-up estimate (time, raw-data size, where it runs). A one-off CPU micro-benchmark (small Preview-like pipeline run) gives seconds per unit of work, stored in `simulation-benchmark.json` (keyed by version and processor count). The estimate scales it by views, slices, channels, sub-rays, matrix, iterative backprojections and the scatter model factor. Constants (ProjectionWeight 8, KernelScatterFactor 1.25, MonteCarloScatterFactor 2, IterativeBackprojections 8, AdmireWorkPerSubSlice 0.93, FallbackSecondsPerWork 2e-9) are documented assumptions or measurements.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SetupEstimate` (record) | `Seconds` (double), `RawBytes` (long), `Compute` (string) | - | Estimate shown on the set-up. |
| `SimulationEstimates` (static class) | - | - | Holder. |
| `SimulationEstimates.RunBenchmark` | - | bool (internal get/set) | False in tests: fallback rate is used. |
| `SimulationEstimates.SecondsPerWork` | - | double? | Known rate or null. |
| `SimulationEstimates.EnsureBenchmarkAsync` | - | Task<double> | Known value now; fallback when disabled; otherwise one cached task running `LoadOrMeasure` on the pool. |
| `SimulationEstimates.Work` | `request` | double | views x slices x (channels x subrays x focal subrays x 8 x sub-slices + matrix^2 x (1 + iterative backprojections)). |
| `SimulationEstimates.IterativeBackprojectionsOf` | `request` | double | 8 for SAFIRE-style (and 2D ADMIRE-style), 8 x 0.93 x sub-slices for 3D ADMIRE-style, 0 otherwise. |
| `SimulationEstimates.SubSlicesOf` | `request` | int | For 3D ADMIRE-style, round(thickness / sub-slice size) at least 1; otherwise 1. |
| `SimulationEstimates.ScatterFactor` | `model` | double | 1.25 kernel, 2.0 Monte Carlo, else 1. |
| `SimulationEstimates.Estimate` | `request`, `secondsPerWork` | SetupEstimate | Work x rate x scatter factor, raw bytes and compute text. |
| `SimulationEstimates.RawBytes` | `request` | long | views x slices x sub-slices x channels x 4. |
| `SimulationEstimates.ComputeText` (two overloads) | none / (`policy`, `state`, `adapter`, `threads`) | string | "GPU · adapter + CPU · N threads" when Auto and Ready, else "CPU · N threads". |
| `SimulationEstimates.DurationText` | `seconds` | string | "under 5 s", "about N s", "about N min", "about x h" (current culture). |
| `SimulationEstimates.SizeText` | `bytes` | string | "x MB" (at least 0.1) or "x.y GB". |
| `SimulationEstimates.BenchmarkRequest` | - | CtAcquisitionRequest (internal) | Water cylinder on generic-ct-64@1, 120 kV, 100 mAs, Preview recipe with 90 views and 128 matrix. |
| `SimulationEstimates.LoadOrMeasure` (private) | - | double | Runs the overload below on the app folder's file and publishes `_secondsPerWork`. |
| `SimulationEstimates.LoadOrMeasure` (internal) | `path`, `measure` (Func<double?>) | double | The stored rate, else `measure()`; a real measurement is saved, a failed one (null) gives the fallback rate for this run only and is not saved. |
| `SimulationEstimates.Load` (private) | `path` | double? | Value only if > 0 and version and processor count match; IO/JSON errors logged. |
| `SimulationEstimates.Save` (private) | path, rate | void | Writes `BenchmarkFile`; IO errors logged. |
| `SimulationEstimates.Measure` (private) | - | double? | One warm-up and one timed CPU pipeline run; rate = seconds / `Work`; four exception types give null (a failed benchmark). |
| `BenchmarkFile` (private record) | Version, Processors, SecondsPerWork, MeasuredUtc | - | File content. |

### SimulationJobRecords.cs

`Services/Simulation/SimulationJobRecords.cs` · 109 lines

Types of the job system: job kind and state enums, the immutable snapshot for the UI, the runner abstraction and the app's pipeline runner, and a synchronous progress helper.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SimulationJobKind` (enum) | - | - | Acquisition, Preview, Reconstruction, ReferenceImage, DoseTable. |
| `SimulationJobState` (enum) | - | - | Queued, Running, Paused, Completed, Failed, Cancelled. |
| `SimulationJobInfo` (record) | Id, StudyUid, StudyName, Kind, State, Stage, Progress, StartedUtc, QueuePosition, ReconstructionName, Loop, Loops | - | UI snapshot of a job. |
| `ISimulationRunner` (interface) | - | - | Runs one acquisition for a job. |
| `ISimulationRunner.Backend` | - | ComputeBackend | Where operators work (decides Preview pausing). |
| `ISimulationRunner.Run` | `request`, `progress`, `cancellationToken` | CtAcquisitionResult | Runs; throws `OperationCanceledException` when cancelled. |
| `ISimulationRunner.Dose` | request, progress, token | SimulationDoseInfo? | Default interface member returning null. |
| `PipelineSimulationRunner` (class, primary ctor) | `options` (ComputeOptions), `cache` (IStageCache), `ctdi` (INormalisedCtdiCache?) | - | The app's runner; implements IDisposable. |
| `PipelineSimulationRunner.Dose` | request, progress, token | SimulationDoseInfo? | Null without a CTDI cache; else `SimulationDose.For` with options using `options.MaxThreads`. |
| `PipelineSimulationRunner.Dispose` | - | void | Disposes a disposable cache (the disk-cache hold). |
| `PipelineSimulationRunner.Backend` | - | ComputeBackend | Forward projector's backend once operators are resolved, Cpu before. |
| `PipelineSimulationRunner.Run` | request, progress, token | CtAcquisitionResult | Resolves operators on first call (`ComputeResolver.Resolve`, may probe the GPU), then runs `CtAcquisitionPipeline`. |
| `CallbackProgress<T>` (internal class) | `report` (Action<T>) | - | `IProgress<T>` calling back on the reporting thread. |
| `CallbackProgress<T>.Report` | value | void | Invokes the callback. |

### SimulationJobs.Acquisition.cs

`Services/Simulation/SimulationJobs.Acquisition.cs` · 201 lines

Partial of `SimulationJobs`: one acquisition job. It runs the pipeline, computes the dose fields, writes the raw data (`projections.osim`) and the default reconstruction's DICOM into the study's staging folder, commits the rows, then moves the files into place; a failure marks the study Failed, a cancel returns it to Draft; staging is cleaned either way. An Acquire Again that is cancelled or fails (files not moved into place included) leaves its Complete study exactly as it was (M08-2).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SimulationJobs.RawDataFileName`, `DoseStage`, `RawDataStage`, `ImagesStage` | - | const strings | File and stage names; progress split constants PipelineShare 0.88, DoseProgressEnd 0.9, RawDataProgressEnd 0.92. |
| `SimulationJobs.EstimatedBytes` | `request` | long (internal) | 5 sinogram copies (`SimulationEstimates.RawBytes`: views x slices x sub-slices x channels x 4) plus the volume (matrix^2 x slices x 6 bytes), for the free-space check. |
| `SimulationJobs.WritePreviews` (private) | job, result | void | Writes Primary/Scatter/Noise stage previews; IO/access/argument errors logged. |
| `SimulationJobs.RunAcquisitionAsync` (private) | job, token | Task<Outcome> | Free-space check, pipeline run, dose, raw data, DICOM write with progress, reconstruction row data, last cancel check, `SimulationManager.CompleteAcquisition`, `Publish`, then the stage previews (only after the files are in place). Cancel -> discard staging + `EndStoringNothing` + Cancel outcome; other exceptions -> log, discard staging, try to mark the study Failed with the outcome's text (`Outcome.Fail`) (an Acquire Again: `EndStoringNothing`), Fail outcome. |
| `SimulationJobs.Publish` (private) | job, reconstructionId, reconstructionUid | Outcome? | `store.PublishStaged`; on any error but a cancel discards staging, deletes the reconstruction folder, tries `UndoCompletion` (an Acquire Again: `UndoAcquireAgain` with the new row), returns a Fail outcome with `ImagesNotMovedMessage` (the error is logged); null when fine. |
| `SimulationJobs.EndStoringNothing` (private) | job | void | Via `TryWrite`: an Acquire Again's study back to Complete as it was (`SimulationManager.UndoAcquireAgain` with the job's `Before`), any other acquisition's to Draft (`SimulationManager.ReturnToDraft`). |
| `SimulationJobs.TryWrite` (private) | job, what, write | void | Runs a DB write; invalid-operation/unauthorised/Sqlite errors logged. |
| `SimulationJobs.DefaultReconstruction` (private) | request, volume, iterative fingerprint | SimulationReconstruction | New default reconstruction row: new Uid, name from the iterative series description or "method kernel", `IsDefault`, parameters JSON (method, kernel, matrix, FOV, plus profile/strength when iterative). |
| `SimulationJobs.ReconstructionInfo` | iterative (IterativeFingerprint?) | SimulationReconstructionInfo? | Private-block info for an iterative series; null for FBP/OS-SART. |
| `SimulationJobs.ImageComments` | fingerprint | string? | Kernel note and iterative pixel-limit note joined with "; ", or null. |
| `SimulationJobs.WriteRawData` (private) | file, raw (Sinogram), result | long | Writes the .osim with metadata (kind, row Z, seed, fingerprint); returns file size. |
| `SimulationJobs.PatientPosition` (private) | placement | string | "FFS" for feet-first, else "HFS". |

### SimulationJobs.Background.cs

`Services/Simulation/SimulationJobs.Background.cs` · 102 lines

Partial of `SimulationJobs`: background work as jobs (Ground truth reference image, dose tables) in their own lane, one at a time, paused while a heavy job uses the CPU.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SimulationJobs.IsBackground` | `kind` | bool | True for ReferenceImage and DoseTable. |
| `SimulationJobs.KindLabel` | `kind` | string | Indicator label ("Acquisition", "Reconstruction", "Preview Image", "Reference image", else "Dose table"). |
| `SimulationJobs.RunBackground<T>` | `kind`, `studyUid`, `name`, `work` (Func<IProgress<PipelineProgress>, CancellationToken, T?>), `cancellation` (CancellationToken) | Task<T?> - result, null if cancelled, or the work's exception | Creates a background job (user captured), queues and pumps it, raises Changed, and cancels the job when `cancellation` fires (registration disposed when the job ends). Throws for other kinds. |
| `SimulationJobs.RunWork` (private) | job, token | Outcome | Runs the work; cancel -> Cancel outcome; other exceptions logged -> Fail. |
| `SimulationJobs.HasAcquisitionOrReconstruction` | `studyUid` | bool | True while a heavy job of that study is active and not cancelled. |
| `SimulationJobs.CancelLightJobsOf` | `studyUid` | void | Cancels the study's Preview and background jobs (it was deleted). |

### SimulationJobs.cs

`Services/Simulation/SimulationJobs.cs` · 597 lines

Core of the app-scoped simulation job system (static partial class). One lock `Gate` guards the `Active` list (queued, running, paused jobs). Heavy jobs (acquisition, reconstruction) run one at a time FIFO; Previews run one at a time alongside and pause (cancel and later resume) while a heavy job uses the CPU; background work has its own lane. Jobs run on the thread pool; events (`Changed`, `Completed`, `Failed`) are raised outside the lock on worker threads; progress is coalesced to 10 Hz per job. Each job remembers the signed-in user and the store at creation.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SimulationJobs.Jobs` | - | IReadOnlyList<SimulationJobInfo> | Snapshot of active jobs under the lock. |
| `SimulationJobs.ActiveAcquisitions` | - | int | Heavy jobs not yet asked to cancel. |
| `SimulationJobs.EnqueueAcquisition` (public) | `study`, `request`, `open` | long - job id | Acquire. |
| `SimulationJobs.EnqueueAcquireAgain` | study, request, open | long | Acquire Again from Complete. |
| `SimulationJobs.EnqueueAcquisition` (private) | study, request, open, `again` (bool) | long | Checks free space, creates the runner, marks the study Running for the user (`SimulationManager.Acquire` or `AcquireAgain`, whose `StudyCompletion` the job keeps as `Before`; disposes the runner if that throws), adds the job, pumps, raises Changed. |
| `SimulationJobs.RequestPreview` | study, request | Task<CtAcquisitionResult?> | Creates a Preview job (CPU runner with its own memory cache); cancels older Previews of the same study (latest wins); the task gives the image, or null when replaced/cancelled; a failure faults the task. |
| `SimulationJobs.Cancel` | `jobId` (long) | bool | Marks cancelled; a waiting job ends now (`EndWaiting`), a running one at its next check; false if not active or already cancelling. |
| `SimulationJobs.CancelAll` | - | void | Cancels every job not yet cancelling. |
| `SimulationJobs.WaitForIdle` | `timeout` | bool | Polls/waits on job tasks until none is active; false on timeout. |
| `SimulationJobs.PumpLocked` (private) | - | void | Starts the next heavy job if none runs, then pumps the Preview lane and the background lane with `cpuBusy` = the running heavy job's backend is CPU. |
| `SimulationJobs.PumpLaneLocked` (private) | `inLane` (predicate), `cpuBusy` | void | While CPU busy: asks a running lane job to pause (cancel its token) and marks waiting ones Paused; otherwise starts the first waiting job. |
| `SimulationJobs.StartLocked` (private) | job | void | Marks Running, sets `StartedUtc`, runs `RunAsync` on the pool and tracks the task. |
| `SimulationJobs.CancelLocked` (private) | job | bool | Sets CancelRequested and cancels the token; a non-running job becomes Cancelled and leaves the list (true). |
| `SimulationJobs.EndWaiting` (private) | job | void | A job cancelled before running: acquisition back to Draft (an Acquire Again back to Complete as it was, `EndStoringNothing`), release runner, complete result tasks with null. |
| `SimulationJobs.InfoLocked` (private) | job | SimulationJobInfo | Snapshot including the queue position within its lane. |
| `SimulationJobs.RunAsync` (private) | job, token | Task | Dispatches by kind, last-guard catch converts exceptions to a Fail outcome, then `Finish`. |
| `SimulationJobs.RunPreview` (private) | job, token | Outcome | Runs the pipeline with progress; cancel -> Cancel; other -> logged Fail. |
| `SimulationJobs.Finish` (private) | job, outcome | void | Under the lock: a Preview cancelled by a pause becomes Paused with a fresh token, otherwise the job leaves the list; pumps; then raises Changed, releases the runner, completes the result tasks, raises Completed/Failed and (acquisition/reconstruction) posts a notice. |
| `SimulationJobs.Notify` (private) | job, title, message | void | Raises a user notice according to `NoticeFor`. |
| `SimulationJobs.NoticeFor` | `startedBy`, `signedIn` (User?), `open` | (bool Raise, Action? Open) (internal) | Open button only when the same account is signed in; no notice when nobody is signed in and the job had a user. |
| `SimulationJobs.RaiseChanged` / `Raise` (private) | - / action | void | Raise events; a throwing subscriber is logged. |
| `SimulationJobs.ReportProgress` (private) | job, stage, progress, loop, loops | void | Stores stage/progress (clamped 0-1) under the lock and raises Changed at most every 100 ms. |
| `SimulationJobs.DefaultAcquisitionRunner` (private) | store | ISimulationRunner | `PipelineSimulationRunner` with `ComputeSetup.Options` + kernel cache, a disk-cache hold and the CTDI cache. |
| `SimulationJobs.DefaultPreviewRunner` (private) | store | ISimulationRunner | CPU-only runner with an in-memory cache and the kernel cache. |
| `SimulationJobs.KernelTables` (private) | store | IScatterKernelCache | Directory cache of scatter kernels. |
| `SimulationJobs.UseForTests` | runners, clock, cancel wait | void (internal) | Cancels and waits for jobs (30 s), then swaps runners/clock. |
| `SimulationJobs.Job` (private class, primary ctor) | id, kind, studyId, studyUid, studyName, request, by, store, runner, open | - | Job and mutable state: Work, WorkResult, PreviewResult, Cancellation, State, Stage, Progress, Loop(s), StartedUtc, LastReportMs, CancelRequested, PauseRequested, Reconstruction. |
| `Job` second ctor | id, kind, `study`, request, by, store, runner, open | - | Takes ids/names from a `SimulatedStudy`. |
| `Job.Request` / `Job.Runner` | - | - | Throw `InvalidOperationException` for a background job. |
| `Job.ResetCancellation` | - | void | Disposes and replaces the token source (after a pause). |
| `Job.ReleaseRunner` | - | void | Disposes a disposable runner. |
| `Job.PipelineProgress` | `share` (double) | IProgress<PipelineProgress> | Maps pipeline stage progress onto the first `share` of the job's progress via `ReportProgress`. |
| `Outcome` (private record) | State, Result, Error, ErrorText (+ `Value`) | - | How a run ended. |
| `Outcome.Cancel` / `Done` / `DoneWith` / `Fail` (string / Exception) | - | Outcome | Factories; `Fail(Exception)` sets the text through `UserMessages.For(e, UnexpectedFailureMessage)` (framework text is logged, not shown; WP-74). |
| `SimulationJobs.UnexpectedFailureMessage` / `ImagesNotMovedMessage` / `ReconstructionImagesNotMovedMessage` | - | string | A failed run's text when its error is not Olympus's own; the text when an acquisition's or a reconstruction's images could not leave staging (the disk error and its paths are logged). |
| `SimulationJobs.FailureOf` (internal) | `error` (Exception?), `text` | Exception | What a failed preview's or background job's caller receives: the run's exception, else a `SimulationJobFailedException(text)` (WP-74). |

### SimulationJobs.Lifecycle.cs

`Services/Simulation/SimulationJobs.Lifecycle.cs` · 98 lines

Partial of `SimulationJobs`: how jobs end with the session or the app (sign-out, Exit, database restore, start-up recovery).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `AppLeaveKind` (enum) | - | - | SignOut, Exit. |
| `AppLeavePrompt` (enum) | - | - | None, ConfirmExit, CancelSimulation. |
| `SimulationJobs` constants | - | strings | Question/notice texts (`CancelQuestionTitle`, `CancelBeforeSignOutMessage`, ...). |
| `SimulationJobs.CancelWait` | - | TimeSpan | How long a cancel waits (default 10 s). |
| `SimulationJobs` static constructor | - | - | Subscribes `StopBeforeRestore` to `BackupService.DatabaseRestoring`. |
| `SimulationJobs.StopBeforeRestore` | - | void (internal) | Cancels and waits; throws `InvalidOperationException(StillStoppingMessage)` if a job is still running. |
| `SimulationJobs.PromptBeforeLeaving` (two overloads) | `kind` [, `activeAcquisitions`] | AppLeavePrompt | CancelSimulation when any acquisition/reconstruction is active, else ConfirmExit for Exit, else None. |
| `SimulationJobs.CancelAllAndWait` | - | bool | `CancelAll` then `WaitForIdle(CancelWait)`; warns and returns false on timeout. |
| `SimulationJobs.RecoverAtStartup` | - | int | `SimulationManager.InterruptRunning()`; logs and returns the number marked Interrupted. |

### SimulationJobs.Reconstruction.cs

`Services/Simulation/SimulationJobs.Reconstruction.cs` · 132 lines

Partial of `SimulationJobs`: the Reconstruct... job. A new immutable, never-default reconstruction of a Complete study, run with the study's request and new settings against the disk stage cache, staged, row added and files published; the study stays Complete.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReconstructionJobSpec` (record) | `Name` (string), `Settings` (ReconstructionSettings); `PhysicsNotice` (string?, init) | - | What the job makes; `PhysicsNotice` (set by `EnqueueReconstruction` from the study's fingerprint, `SimulationPhysicsVersion.Notice`) goes into the series' Image Comments. |
| `SimulationJobs.EnqueueReconstruction` | `study`, `request`, `spec`, `open` (Action?) | long - job id | Requires an editing account (`ClientAccess.EnsureCanEdit`), a Complete study with raw data on this computer, enough free space; queues the job with the acquisition runner. Throws `InvalidOperationException` / `SimulationStorageException` / `UnauthorizedAccessException`. |
| `SimulationJobs.IsHeavy` (private) | kind | bool | Acquisition or Reconstruction (the one-at-a-time queue). |
| `SimulationJobs.RunReconstructionAsync` (private) | job, token | Task<Outcome> | Free-space check, pipeline run, DICOM write with progress, parameters JSON, last cancel check, `AddReconstruction`, `PublishStaged` (failure: log, discard staging, delete folder, `UndoReconstruction`, Fail with `ReconstructionImagesNotMovedMessage`). Cancel -> discard staging; other errors -> log, discard, Fail. |

### SimulationNavigator.cs

`Services/Simulation/SimulationNavigator.cs` · 27 lines

Lets a job notice or the jobs flyout open a simulated study from anywhere; the shell registers the handler.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SimulationNavigator` (static class) | - | - | Holder. |
| `SimulationNavigator.OpenHandler` | - | Action<string>? | Set by the shell; called on the UI thread with the study Uid. |
| `SimulationNavigator.Open` | `studyUid` | void | Ignores blank; invokes the handler directly on the UI thread, else posts it. |
| `SimulationNavigator.OpenAction` | `studyUid` | Action | A callback that calls `Open`. |

### SimulationPhysicsVersion.cs

`Services/Simulation/SimulationPhysicsVersion.cs` · 55 lines

The physics version a study was acquired with (its fingerprint's `physicsVersion`) against this copy's `PhysicsDataVersion.PhysicsVersion` (M08-1). Reconstruct... runs the pipeline against the stage cache, whose keys contain the physics version, so after a change it is a new acquisition with the study's seed.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SimulationPhysicsVersion.EarlierMessage`, `UnrecordedMessage` | - | consts | The notice when the versions differ, and when the fingerprint has none. |
| `SimulationPhysicsVersion.Recorded` | `fingerprintJson` | string? | The recorded physics version; null when none or unreadable. |
| `SimulationPhysicsVersion.Notice` | `fingerprintJson` | string? | `EarlierMessage` when it differs, `UnrecordedMessage` when none is recorded, null when equal or no fingerprint. |

### SimulationRequestMapper.cs

`Services/Simulation/SimulationRequestMapper.cs` · 244 lines

The one translation between a simulated study's stored set-up (snapshots, ParametersJson, PhysicsJson, PlacementJson, Quality) and the library's `CtAcquisitionRequest`. Pure apart from the built-in registry.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SimulationRequestMapper` (static class) | - | - | `GenericKernels` list (FBP kernel names) and message constants. |
| `SimulationRequestMapper.Unit` | `study` | SimulatedUnitDefinition | Snapshot, else the built-in unit it names; throws `InvalidOperationException(UnreadableUnitMessage)`. |
| `SimulationRequestMapper.Phantom` | `study` | PhantomDefinition | Same for the phantom. |
| `SimulationRequestMapper.Settings` | `study`, `unitPhysics` | StudySettings | Stored set-up over defaults for the unit/physics/phantom (phantom read failure means no phantom-based slice default). |
| `SimulationRequestMapper.Apply` | `settings`, `study` | void | Writes the four set-up columns into the study object (caller saves). |
| `SimulationRequestMapper.Request` | `study`, `settings`, `preview` (bool) | CtAcquisitionRequest | Refuses iterative-method problems and more than `StudySettings.MaxSlices` slices (`SliceCountProblem`, M08-3); builds unit with set-up, recipe by quality/physics with method and IR strength, kernel, FOV, seed (min 1), slice thickness, noise detector. Throws `InvalidOperationException` with a plain message. |
| `SimulationRequestMapper.WithReconstruction` | study, settings, `reconstruction` (ReconstructionSettings) | CtAcquisitionRequest | Study request with the new kernel, FOV, thickness, increment (slice count recomputed over the same extent with `ReconstructionSettings.SliceCountOver`, refused over the slice cap), matrix, method (OS-SART via the recipe) and OS-SART settings. |
| `SimulationRequestMapper.WithSetup` | unit, settings | SimulatedUnitDefinition | Applies rotation time, rows, row width and anti-scatter grid and validates; invalid data becomes `InvalidOperationException`. |
| `SimulationRequestMapper.RecipeFor` | quality, physics, preview | SimulationRecipe | Preview recipe (noise + bone correction only) or Realistic with scatter model, scatter correction, bone correction, noise. |
| `SimulationRequestMapper.KernelOf` | `name`, `unit` | IReconKernel | Resolves a generic or Siemens-style kernel via the unit's catalogue; unusable name -> `InvalidOperationException` with the reason. |
| `SimulationRequestMapper.CatalogueOf` | unit | KernelCatalogue | Catalogue for the unit; unreadable list -> `InvalidOperationException` carrying Olympus's own reason (`UserMessages.WrittenByOlympus`, without the parameter suffix), else `UnreadableKernelsMessage` with the framework error logged. |
| `SimulationRequestMapper.StoredName` | kernel | string | Siemens-style kernel text without "-style", else the kernel name. |
| `SimulationRequestMapper.ToLibrary` | scatter model | LibraryScatterModel | Enum mapping (unknown -> MonteCarlo). |
| `SimulationRequestMapper.ReadOrBuiltIn<T>` (private) | json, read func, builtInKey, builtIn func | T? | Tries the snapshot, then the built-in; null if neither. |

Moved to test support (WP-61), unchanged: `FromRequest` (the inverse of `Request`) and `ToApp` are static extension members in `Tests/Olympus_2.Tests/TestSupport/SimulationRequestMapperInverse.cs`.

### SimulationStorageSettings.cs

`Services/Simulation/SimulationStorageSettings.cs` · 88 lines

This computer's simulation cache limits (quota for the Studies tab warning, stage cache cap), stored as `simulation-settings.json` in the data folder and applied to `GlobalConfig` at start-up.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SimulationStorageSettings` (record) | `CacheQuotaBytes`, `StageCacheCapBytes` (long) | - | The two limits; constants FileName, MinimumBytes 1 GiB, MaximumBytes 10 TiB, BytesPerGiB. |
| `SimulationStorageSettings.Default` | - | static record | `GlobalConfig` defaults (20 GB / 5 GB). |
| `SimulationStorageSettings.Current` | - | static record | Values now in `GlobalConfig`. |
| `SimulationStorageSettings.LoadAndApply` | - | SimulationStorageSettings | Loads from the data folder and applies to `GlobalConfig`. |
| `SimulationStorageSettings.Load` | `appFolder` | SimulationStorageSettings | Reads and clamps; missing/unreadable file gives defaults (logged). |
| `SimulationStorageSettings.Save` | `settings` | bool | Clamps, writes the file (false and logged on IO failure), applies. |
| `SimulationStorageSettings.Apply` (private) | settings | void | Assigns the two `GlobalConfig` fields. |
| `SimulationStorageSettings.Clamped` | - | SimulationStorageSettings | Both values within 1 GiB to 10 TiB. |

### SimulationStore.cs

`Services/Simulation/SimulationStore.cs` · 408 lines

Where simulation files live and how they move. Raw data and stage results: `<appFolder>/SimulationCache/<study Uid>/`; reconstructions (immutable DICOM): `Assets/Simulation/Studies/<reconstruction Uid>/`; work in progress: `SimulationCache/.staging/<study Uid>/` (raw/ and reconstructions/<Uid>/), moved into place after the rows commit and swept at start-up. Also free-space check, quota warning, cache clearing. File clean-up after DB changes is logged, never thrown. Also declares `SimulationStorageException`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SimulationStorageException` (class) | `message` | - | `InvalidOperationException` with a user sentence. |
| `SimulationJobFailedException` (class) | `message` | - | `InvalidOperationException` carrying a job's failure text when the run had no exception of its own (`SimulationJobs.FailureOf`); an Olympus type, so `UserMessages.For` shows it (WP-74). |
| `SimulationStore` (class) | `appFolder`, `assetsRoot`, `freeBytes` (Func<string,long?>?) | - | Roots at the full paths; free-space reader defaults to `DriveInfo`. |
| `SimulationStore.Default` | - | SimulationStore | A new store for the current data folder and assets root (honours the test override `CacheParentOverride`). |
| `SimulationStore` path properties | - | string | `CacheRoot`, `StagingRoot`, `StudiesRoot`, `StagesRoot`, `ThumbnailsRoot`, `ScatterKernelsRoot`, `CtdiRoot`. |
| `SimulationStore.StoredReconstructionPath` | `reconstructionUid` | string | "Simulation/Studies/<Uid>" (Uid checked). |
| `SimulationStore.ReconstructionFolder` / `RawDataFolder` / `PreviewsFolder` | Uid | string | Full folders (Uid checked as one path segment of letters, digits, '-'; else `ArgumentException`). |
| `SimulationStore.RawDataNotOnThisComputer` | `studyUid` | bool | True when the cache folder has no `projections.osim`. |
| `SimulationStore.StagingFolder` / `StagingRawFolder` / `StagingReconstructionFolder` | study (+ reconstruction) Uid | string | Creates and returns the staging folders. |
| `SimulationStore.PublishStaged` | `studyUid` | IReadOnlyList<string> - Uids moved | Moves each staged reconstruction under Assets (never over an existing folder: `SimulationStorageException`), replaces the raw data folder with the staged one (`ReplaceFolder`: the earlier folder is never lost), then deletes staging. |
| `SimulationStore.ReplaceFolder` (private) | source, target, what | void | Renames the earlier folder aside ("<name>.previous-<UTC time>"), moves the new one in, deletes the aside folder only then; on a failed move puts it back and rethrows; if that fails too, keeps both, logs, and throws `SimulationStorageException` naming the aside folder. |
| `SimulationStore.BeforeMoveForTests` (internal) | - | Action<string, string>? | Test hook called before every folder move (throwing stands for a refused move). |
| `SimulationStore.DiscardStaged` | studyUid | void | Deletes the study's staging folder (logged on failure). |
| `SimulationStore.ScatterKernelsSizeBytes` | - | long | Folder size. |
| `SimulationStore.SweepStaging` | - | int | Start-up: deletes everything in staging and `*.tmp` files in the stage, kernel and CTDI folders; returns the count. |
| `SimulationStore.EnsureFreeSpace` | `neededBytes` | void | Creates the cache root; throws `SimulationStorageException` with figures when free space minus need is under the 2 GB margin; unknown free space passes. |
| `SimulationStore.CacheSizeBytes` / `StagesSizeBytes` | - | long | Recursive folder sizes. |
| `SimulationStore.QuotaWarning` | `quotaBytes` | string? | Text when the cache exceeds the quota, else null. |
| `SimulationStore.DeleteStudyFiles` | studyUid, reconstructionUids | void | Deletes raw data, staging, previews, thumbnail and the reconstruction folders. |
| `SimulationStore.ClearCache` | - | long - bytes freed | Refused (`SimulationStorageException`) while any job exists; deletes stages, thumbnails, previews, kernel tables, CTDI tables and the legacy folder; logs. |
| `SimulationStore.DeleteRawData` | studyUid | void | Deletes the raw data folder and previews. |
| `SimulationStore.DeleteReconstructionFolder` | reconstructionUid | void | Deletes that folder. |
| `SimulationStore.CheckUid` (private) | uid | string | Validates as one path segment. |
| `SimulationStore.MoveDirectory` / `CopyDirectory` (private) | source, target | void | Move; across different drive roots falls back to copy then delete. |
| `SimulationStore.TryDelete` / `TryDeleteFile` (private) | path, what | bool | `Cleanup.TryDeleteFolder` / `TryDeleteFile` with "the simulation" in the log text. |
| `SimulationStore.DriveFreeBytes` (private) | folder | long? | Free bytes of the folder's drive; errors give null. |
| `SimulationStore.FolderBytes` (private) | folder | long | Sum of file sizes under the folder. |
| `SimulationStore.Gb` (private) | bytes | string | "x.y GB" (binary, invariant culture). |

### SimulationThumbnails.cs

`Services/Simulation/SimulationThumbnails.cs` · 318 lines

The Simulation page's small greyscale PNG pictures (at most 256 x 256) in the simulation cache: study thumbnail (middle slice of the default reconstruction), phantom slice, and pipeline stage previews. Drawn on the thread pool with SkiaSharp and redrawn when missing; stage previews that leave nothing on disk are written by the job.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `StagePreviewSource` (record) | `StudyUid`, `PhantomJson`, `ReconstructionFolder` | - | What a preview can be redrawn from. |
| `SimulationThumbnails.StageNames` | - | IReadOnlyList<string> | The pipeline stage names. |
| `SimulationThumbnails.FitWithin` | `width`, `height`, `maxSize` | (int, int) | Size scaled down to fit the box, aspect kept, never enlarged; throws for non-positive size. |
| `SimulationThumbnails.ToGrey` | `values` (ReadOnlySpan<float>), `width`, `height`, `centre`, `windowWidth`, `maxSize` | (byte[] grey, int w, int h) | Box-averages down to fit and maps through the window (non-finite = black); throws for too few values or a non-positive window. |
| `SimulationThumbnails.RenderPng` | values, width, height, centre, windowWidth, maxSize | byte[] | `ToGrey` then 8-bit greyscale PNG. |
| `SimulationThumbnails.AutoWindow` | `values` | (double centre, double width) | Window spanning the finite min to max (width at least 1e-6; (0, 1) when none finite). |
| `SimulationThumbnails.PhantomAxialSlice` | `phantom`, `materials`, `size` | float[] | Mass density of the winning region at each pixel centre through the middle of the first module, over the square holding all regions plus a margin. |
| `SimulationThumbnails.Bounds` (private) | regions, transform | Box3 | Union of the regions' solid bounds. |
| `SimulationThumbnails.SinogramRow` | `data` (OsimData), `row` | (float[] values, int width, int height) | One detector row (views down, channels across); throws for a row out of range. |
| `SimulationThumbnails.EncodeGrey` (private) | grey, width, height | byte[] | Gray8 bitmap to PNG. |
| `SimulationThumbnails.StudyThumbnailPath` | store, studyUid | string | `thumbnails/study-<uid>.png` (Uid validated through the previews folder name). |
| `SimulationThumbnails.PhantomThumbnailPath` | store, phantomJson | string | `thumbnails/phantom-<sha256>.png`. |
| `SimulationThumbnails.StagePreviewPath` | store, studyUid, stage | string | `previews/<uid>/<stage>.png`; unknown stage -> `ArgumentException`. |
| `SimulationThumbnails.WriteStagePreview` | store, studyUid, stage, values, width, height, centre, windowWidth | string | Renders and saves a stage preview. |
| `SimulationThumbnails.WriteStagePreviews` | store, studyUid, `projections` (dictionary stage -> Sinogram) | IReadOnlyList<string> | For each known stage writes its middle detector row auto-windowed; returns the stages written. |
| `SimulationThumbnails.StudyThumbnailAsync` | store, studyUid, reconstructionFolder, token | Task<string?> | Existing file, or draws the middle DICOM slice of the folder; null when none/unreadable. |
| `SimulationThumbnails.PhantomThumbnailAsync` | store, phantomJson, token | Task<string?> | Existing file or draws the phantom's axial slice with the density window. |
| `SimulationThumbnails.StagePreviewAsync` | store, source, stage, token | Task<string?> | Existing file, or redraws: rasterise from the phantom JSON, detector from the raw data, reconstruct from the default reconstruction; null for other stages. |
| `SimulationThumbnails.Make` (private) | path, draw func | string? | Draws and saves; IO/DICOM/format/argument/JSON errors logged and null. |
| `SimulationThumbnails.Save` (private) | path, png | void | Writes a temp file and moves it into place. |
| `SimulationThumbnails.PhantomPng` (private) | json | byte[] | Axial density slice (built-in materials) as PNG. |
| `SimulationThumbnails.ReconstructionPng` (private) | folder | byte[]? | Middle .dcm in name order through the soft-tissue window (centre 40, width 400 HU). |
| `SimulationThumbnails.RawDataPng` (private) | file | byte[]? | Middle detector row of the raw data file, auto-windowed. |

### SimulationThumbnails.Slices.cs

`Services/Simulation/SimulationThumbnails.Slices.cs` · 83 lines

Partial of `SimulationThumbnails`: phantom slice pictures in the three planes for the Phantoms tab preview.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PhantomSliceOrientation` (enum) | - | - | Axial, Coronal, Sagittal. |
| `SimulationThumbnails.PhantomSlice` | `phantom`, `materials`, `orientation`, `size` | float[] (size x size mass density, g/cm3) | Axial delegates to `PhantomAxialSlice`; coronal (x across, z down) and sagittal (y across, z down) through the centre of all regions over a square with a 5 percent margin; empty phantom gives zeros. |
| `SimulationThumbnails.PhantomSlicePath` | store, phantomJson, orientation | string | Axial uses the phantom thumbnail path; others add "-coronal"/"-sagittal" to the SHA-256 name. |
| `SimulationThumbnails.PhantomSliceAsync` | store, phantomJson, orientation, token | Task<string?> | Returns the existing file or draws one on the thread pool (built-in materials); null when the JSON can't be read. |

### SimulationVolumeReader.cs

`Services/Simulation/SimulationVolumeReader.cs` · 65 lines

Reads a simulated reconstruction's DICOM folder back into a `CtImageVolume` (HU, scanner frame) for the Ground truth tab, off the UI thread.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SimulationVolumeReader` (static class) | - | - | Holder; spacing tolerance 1e-6 mm. |
| `SimulationVolumeReader.Read` | `folder` (string), `cancellationToken` | CtImageVolume | Opens every file (non-DICOM skipped), takes files with pixel data, reads rows, columns, position, spacing, rescale slope/intercept, thickness and decodes frame 0 as unsigned 16-bit to HU; sorts by Z; throws `InvalidDataException` when there are no images or they differ in size or spacing; builds the volume (Method and Kernel empty). |

## Services/Sync

The sync engine (D154; OLY-19 §6, §7, §11). It reads only its `SyncContext`, never `GlobalConfig`, and writes without managers. Up to the Stage 3a checkpoint: records without file paths; files, deletes by group and the keyed settings rows come next.

| File | Lines |
|---|---|
| [SyncApplier.cs](#syncappliercs) | 309 |
| [SyncClient.cs](#syncclientcs) | 152 |
| [SyncContext.cs](#synccontextcs) | 86 |
| [SyncEngine.cs](#syncenginecs) | 320 |
| [SyncPacker.cs](#syncpackercs) | 109 |
| [SyncTranslator.cs](#synctranslatorcs) | 374 |

### SyncApplier.cs

`Services/Sync/SyncApplier.cs` · 309 lines

Writes pulled changes and the winners of lost pushes (internal). Transactions of at most 100 changes or 1 s, each under `SyncApplying` (`SyncStore.Untracked`), with `SyncContext.ApplyPause` between them so a manager's save is not starved.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `MaxChangesPerTransaction`, `MaxTransactionTime` | - | 100, 1 s | Caps of one apply transaction (§6.3) |
| `Applied` | - | int | Changes applied by this applier |
| `ApplyAsync` | `changes`, `cancel` | Task | One pull page in as many transactions as it takes, then the inbox; a change of the wrong shape is undone (savepoint), kept as an `invalid` conflict and skipped |
| `Run` | `work` (transaction) | void | One immediate transaction with `SyncApplying` set |
| `Upsert` | `transaction`, `translator`, `table`, `uid`, `row`, `children`, `seq`, `changedAt`, `changedBy` | `WriteOutcome` | Writes a payload, records unresolved links, resolves links waiting for it, recomputes derived columns, sets `SyncRowState` with the hash of the record as it now reads |
| `RetryInbox` | - | void | Applies waiting changes whose parent has arrived, until a pass applies none |
| `HasPendingChange` | `transaction`, `table`, `uid` | bool | An outbox row or an unpushed delete marker |
| `SetRowState`, `Hash` | … | void / string? | `SyncRowState` upsert; hash of a record's payload |

### SyncClient.cs

`Services/Sync/SyncClient.cs` · 152 lines

The engine's HTTP calls. Declares `SyncHello` (the `/sync/hello` answer) and `SyncRefusedException` (the service's error code).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SignInAsync` | `username`, `password`, `deviceName`, `cancel` | Task | `/auth/login` with `databaseEncrypted` from the context; keeps the refresh token |
| `HelloAsync` / `PushAsync` / `PullAsync` | … | `SyncHello` / `PushResponse` / `PullResponse` | Signed-in calls; a 401 refreshes once and repeats |
| `DeviceUid` | - | string? | From the last sign-in or refresh |
| `Describe` | `code` | string | The sentence for a service error code |

### SyncContext.cs

`Services/Sync/SyncContext.cs` · 86 lines

`SyncContext` (record: `ConnectionString`, `AssetsRoot`, `Http`, `Tokens`, `DatabaseEncrypted`, `LocalAccessLevel`, `AppVersion`, `Notifier`, `Time`, `Log`, `ApplyPause`; `PullPageSize` init, default 500; `DefaultApplyPause` 30 ms; `ToString` hides the connection string), `ISyncTokenStore`, `ISyncNotifier`, `ISyncLog`, `MemoryTokenStore`, `NoSyncNotifier`.

### SyncEngine.cs

`Services/Sync/SyncEngine.cs` · 320 lines

`SyncRunResult` (`Pushed`, `Pulled`, `Conflicts`, `Error`, `ErrorCode`, `Succeeded`) and the static `SyncEngine`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SignInAsync` | `context`, `username`, `password`, `deviceName`, `cancel` | Task | Signs in and stores the device Uid in `SyncState` |
| `RunAsync` | `context`, `cancel` | `SyncRunResult` | Refuses with demonstration data present or below the minimum app version; stores the clock offset; push rounds (a kept batch first; batch ids `<device>:<random Uid>`), then pull pages; records `LastRun` or `LastError`; any failure ends the run with a result |
| `GetState` | `context`, `key` | string? | A `SyncState` value of the context's database |
| `DeviceUidKey`, `LastPulledSeqKey`, `ClockOffsetKey`, `LastRunKey`, `LastErrorKey`, `PendingBatchKey`, `PullLimit` | - | const | `SyncState` keys; 500 changes per pull page |

### SyncPacker.cs

`Services/Sync/SyncPacker.cs` · 109 lines

`PackedChange`, `PackedBatch` (a push request with the outbox version and hash each change was packed at) and the internal static `SyncPacker`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PushOrder` / `RankOf` | - / `table` | list / int | Record tables ordered so required links (also children's) come first |
| `Pack` | `transaction`, `batchId`, `clockOffset` | `PackedBatch?` | Next batch of pending upserts; drops outbox rows whose record is gone or unchanged since accepted |

### SyncTranslator.cs

`Services/Sync/SyncTranslator.cs` · 374 lines

Internal: a record between its local rows and its wire payload, in one transaction. Declares `WriteOutcome` (`Written`, `MissingParent`).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `IsSent` | `column` | bool | Columns the wire carries in this build: synced (no transform), links, embedded links inside a value |
| `EmbeddedPattern` | rule | record | Parsed embedded-link rule (`lead:{Table}…`, or a column it is computed from) |
| `Read` | `table`, `uid` | `JsonObject?` | `SyncPayload.Compose` of the row and its children, links as `{"uid": …}` |
| `LocalId` | `table`, `uid` | object? | The local row ID or key |
| `Write` | `table`, `uid`, `row`, `children`, out `localId` | `WriteOutcome` | Insert or update by Uid, children replaced whole, placeholders for local-only NOT NULL columns, `AuditLog.EntityID` computed |
| `Unresolved`, `MissingUid` | - | list / string? | What the last write could not resolve |
| `ToJson` / `FromJson` | value / node | JSON / value | Database value to JSON (a BLOB as `{"blob": base64}`) and back |

## Olympus.Look/UiStyles

Added in version 2.10.0 (architecture D121): the Style recipes and what they are made of.

| File | Lines |
|---|---|
| [Bold.cs](#boldcs) | 40 |
| [Classic.cs](#classiccs) | 48 |
| [Crystal.cs](#boldcs-classiccs-crystalcs-deepglasscs-flatcs-glasscs-highcontrastcs-skeuomorphiccs-softcs) | 79 |
| [DeepGlass.cs](#boldcs-classiccs-crystalcs-deepglasscs-flatcs-glasscs-highcontrastcs-skeuomorphiccs-softcs) | 56 |
| [Flat.cs](#flatcs) | 23 |
| [Glass.cs](#glasscs) | 53 |
| [HighContrast.cs](#highcontrastcs) | 46 |
| [Legibility.cs](#legibilitycs) | 135 |
| [Paint.cs](#paintcs) | 141 |
| [Skeuomorphic.cs](#skeuomorphiccs) | 50 |
| [Soft.cs](#softcs) | 47 |
| [StyleRecipe.cs](#stylerecipecs) | 151 |

### Bold.cs, Classic.cs, Crystal.cs, DeepGlass.cs, Flat.cs, Glass.cs, HighContrast.cs, Skeuomorphic.cs, Soft.cs

`Olympus.Look/UiStyles/<Name>.cs` · 23 to 79 lines each

One sealed `StyleRecipe` per file. Each overrides `Name`, `Description` and `Define(StyleMaterials m, bool light)`, which sets only what differs from Modern, as mixes of colour tokens.

| Recipe | What `Define` sets |
|---|---|
| `Flat` | No panel or inset edges, lighter dividers, raised-colour buttons and fields, a 1 px underline on fields (inset shadow), no card shadow, smaller radii |
| `HighContrast` | Solid surfaces at the dark (or white) end of the window colour, text-colour edges with a second inset line, tinted rows and headers, no shadows, small radii |
| `Glass` | A diagonal backdrop tinted by the accent and info colours, translucent panel, sidebar, dialog and wells (solid when `UiStyleService.TransparencyReduced`), a light edge and top highlight, larger radii; `Translucent` |
| `DeepGlass` | Glass with clearer panels, a large two-layer panel and dialog shadow and lighter glass wells (`InsetSurface`); `Translucent` |
| `Crystal` | A radial backdrop glowing from the accent (top left) to the info colour (bottom right), clearer panels with a sheen in the top-left corner (`Paint.At(45, …)`), a gradient frosted rim (`PanelEdge`), lit top and dark bottom inset rims on panels and controls, glossy buttons, larger radii; `Translucent` |
| `Skeuomorphic` | Vertical gradients on the window, panels, headers, buttons and the primary button, darker wells, a lit top line and drop shadows, small radii |
| `Classic` | One face colour, two-tone bevels as inset shadows, sunken wells, a tinted horizontal header gradient, zero radii |
| `Soft` | Every surface in the window colour, paired light and dark shadows (raised panels and buttons, pressed fields), no edges; `Sheet` = `Olympus.Look/Styles/StyleSheets/Soft.axaml` |
| `Bold` | Text-colour edges with a spread line, hard offset shadows (accent under panels, text colour under buttons), accent-tinted headers and selection; `Sheet` = `Olympus.Look/Styles/StyleSheets/Bold.axaml` |

### Legibility.cs

`Olympus.Look/UiStyles/Legibility.cs` · 135 lines

Keeps a style readable in every palette. Declares `ResolvedMaterials` (brush fills, shadows and radii with colours worked out) and the static `Legibility`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Legibility.Text` / `NonText` | - | double | 4.5 and 3.0 (WCAG 1.4.3 AA, 1.4.11) |
| `Legibility.Lerp` / `Over` / `Luminance` / `Contrast` | colours | Color / double | Channel blend; alpha-over-opaque; WCAG relative luminance; WCAG contrast ratio |
| `Legibility.Window` / `Panel` | `m`, `palette` | List<Color> | The backdrop over the window colour; the panel surface over each of those |
| `Legibility.FieldBoundary` | `m`, `panel` | double | The best contrast of a field's boundary: its edge against the panel, or a hard inset line against both the panel and the field's own fill |
| `Legibility.Guard` | `m`, `modern`, `palette` | void | For the window, panel, header, sidebar, dialog, menu, body-text surfaces and the primary face: blends the fill toward Modern's in steps of 25 % until text (4.5:1), status colours and accent on a panel (4.5:1) and the focus ring (3:1) pass. Order: window, panel, then the field's fill, edge and (last) the panel until a field's boundary reaches 3:1, then everything that sits on a panel or the window (header, sidebar and its current page, dialog, menu, card hover, rows, wells, button faces, primary) |

### Paint.cs

`Olympus.Look/UiStyles/Paint.cs` · 141 lines

The colour vocabulary of a recipe.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Mix` (sealed class) | - | - | A colour token or literal plus ordered steps: `Of`, `None`, `To` (blend toward a token, literal or mix), `Away` (blend toward black or white, whichever is farther from a text token), `A` (multiply alpha), `Resolve(palette)` |
| `Paint` (record) | `Stops`, `Angle`, `Glow` | - | A solid, linear or radial fill of mixes: `Solid`, `Vertical`, `Horizontal`, `Diagonal`, `At(angle, stops)` (stops at chosen offsets), `Radial(glow, colours)`, `Resolve(palette)` -> `Fill` |
| `Glow` (record struct) | `X`, `Y`, `Radius` | - | Centre (relative, 0 to 1) and radius (1 = the surface's size) of a radial `Paint` |
| `Fill` (record) | `Stops`, `Angle`, `Glow` | - | Resolved colours: `IsSolid`, `Select`, `Over(under)` (every stop over every colour behind it), `ToBrush()` (immutable solid, linear or, with a `Glow`, radial gradient brush with relative points) |
| `Shade` (record struct) | `X`, `Y`, `Blur`, `Spread`, `Colour`, `Inset` | - | One shadow: `Resolve(palette)` -> BoxShadow; `Build(list)` -> BoxShadows |

### StyleRecipe.cs

`Olympus.Look/UiStyles/StyleRecipe.cs` · 139 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Material` (static class) | - | - | The material token keys: 21 brushes (with `CardHover`), 5 shadows (`PanelShadow` apart: Modern leaves it to Olympus.Look/Styles/Theme.axaml) the 5 corner radius tokens and `PanelHeaderRadius` (worked out from the panel radius, for the style sheets); lists `Brushes`, `Shadows`, `Radii` |
| `StyleMaterials` | - | - | What a recipe set for one variant: `Brush`, `Shadow`, `Radius`, `Radiuses` (fluent) |
| `StyleRecipe` (abstract) | - | - | `Name`, `Description`, `Sheet` (optional avares URI), `Define` (abstract), `Materials(light)` = Modern's values, then `Define` |
| `Modern` | - | - | Sets nothing in `Define`; `Fill` maps each brush material to the colour token `Controls.axaml` used before styles and every listed shadow to none |

## Services (Sim Med)

| File | What it holds |
|---|---|
| SimMedRigLink.cs | `SimMedRigLink`: the TCP link to one Meadow rig board (D156): connect, HELLO check, replay of every setting, changes as they come, PING every second, reconnect, STOP on close; `State`, `Hello`, `Problem`. `MeadowInfusionDevice` and `MeadowBloodValves` turn engine commands into its lines. |
| SimMedRemoteServer.cs | The bedside remote's server (D157): `TcpListener` on 5160 (dual-stack), local-network check, read with size and time limits, routes `/`, `/api/pair`, `/api/state`, `/api/action`; `Snapshot` (set by the console), `TryTake` (queued requests), `LanAddresses`. |
| SimMedRemotePage.cs | The one HTML page the bedside remote serves (pair, then vitals, buttons and an order box; polls `/api/state` every second). |
| SimMedVoice.cs | Voice orders (D158): `SimMedVoice` (model path, `DownloadModelAsync` with SHA-1 check, the drug-name prompt, factories), `IVoiceRecorder` / `WinMmVoiceRecorder` (NAudio WinMM, 16 kHz mono), `ISpeechToText` / `WhisperSpeechToText` (Whisper.net). |
| SimMedDebriefService.cs | `GeneratePdf(run, letterhead)`: the debrief of a saved sim run (D152) with QuestPDF, laid out like the dose report: team and trainees, the patient, expected actions (met, late, missed), the range of the vitals, the phases, assessments and decisions with the vitals at each, the notes, and every event. |

## Services/SimRad (DX and MR)

| File | What it holds |
|---|---|
| SimRadDx.cs | `SimRadDx` (D183): `ViewsFor(study)` (cxr: portable AP; cxr-pa-lat: PA and lateral; pelvis-xr: AP; else the region's view or none), `UnitFor(view)` (mobile or room), `Request(job, view, index, cache)` (the job's anatomy, a seed per view from the order, and on chest views `ChestLesionsFor(order)`: a tension pneumothorax right, a haemothorax left at 500 mL, D223), `Findings(order)` (the baseline note, or which chest lesions the films show), `FolderFor(view, index)`; `ScatterHistoriesFor(transport)` (the pipeline's 600k on the GPU, `CpuScatterHistories` 300k on the CPU so a PA and lateral fits the DX wait, 5 min since D243; scatter mottle in the lungs at 1 cm 0.35 % against 0.25 %, explicit `DxScatterHistoriesPhysicsTests`); `MakeAsync` runs each view through `RadiographPipeline` with the compute choice's photon transport and writes it with `DicomDxWriter` into its own sub-folder, one study. |
| SimRadMr.cs | `SimRadMr` (D183): heads only; `MakeAsync` loads the brain (`SimRadBrainWeb` by default; null means no images yet), runs `Request(head, order)` (`MrProtocols.Stroke1p5T`, noise seeded by the order; with `IschaemicStroke` among the complications, `MrLesions.WithMcaInfarct` on the side `InfarctOnLeft(order)` gives (opposite the contract v2 weak side; left when none) and its hyperacute overrides, slices centred on the brain as without it) through `MrStudyPipeline` and writes it with `DicomMrWriter`; with an intracranial haemorrhage, `BleedFor(order)` (the CT head's bleed when `MrLesions.Draws` it: every kind CT paints, D196/D199/D206/D210; the CSF kinds with `BloodyCsfOverride`, intraparenchymal clots and contusions with `WithParenchymal`, CT's painter with its oedema, D214) pushed aside by `MrLesions.WithMassEffect` (CT's push, D204) then painted by `MrLesions.WithBleed` with `HyperacuteClot` overrides (plus `PerihaematomalOedema` for the brain bleeds, D205), and `BleedNote(bleed)`; `Findings(order)` says whose brain it is, that the stroke is shown, and what is not (the bleed, injuries, head size). |
| SimRadBrainWeb.cs | `SimRadBrainWeb` (D183): BrainWeb subject 04's eleven class files in `<data folder>/RealAnatomy/brain` (`SubjectFiles`: name, size, SHA-256, BrainWeb URL from `UrlOf`); `Missing()`, `LoadOrStartDownload(ct)` (`BrainWebModel.Load` when all are intact, else starts the download), `StartDownload()` (one at a time per folder), `DownloadAsync(ct)` (each missing file through `SimRadVoxelPhantoms.DownloadAsync`'s checked download). |
