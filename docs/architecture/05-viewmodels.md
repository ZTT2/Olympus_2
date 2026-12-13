# View models

Part of the [Olympus architecture](../../architecture.md) file and function reference (§14). Written from the source at commit `0d8c37f` (version 2.9.3) on 20 November 2026.

One view model per page, tab, pane and dialog: page state, commands, validation and dialog wiring. Sub-folders: `Boards`, `Designer` (Test Suites), `Reporting` (Report Templates), `Simulation`.

Every file has an overview and a table of its members with inputs, outputs and behaviour. Views (`.axaml`) list their regions and controls instead.

## Contents

- [ViewModels](#viewmodels) (139 files)
- [ViewModels/Boards](#viewmodelsboards) (5 files)
- [ViewModels/Designer](#viewmodelsdesigner) (43 files)
- [ViewModels/Reporting](#viewmodelsreporting) (13 files)
- [ViewModels/Simulation](#viewmodelssimulation) (39 files)
- [ViewModels/Simulation/Workspaces](#viewmodelssimulationworkspaces) (11 files)
- [ViewModels (Sim Med console)](#viewmodels-sim-med-console) (7 files)

## ViewModels

| File | Lines |
|---|---|
| [AdminRows.cs](#adminrowscs) | 103 |
| [AdminViewModel.Backups.cs](#adminviewmodelbackupscs) | 259 |
| [AdminViewModel.cs](#adminviewmodelcs) | 320 |
| [AdminViewModel.DemoData.cs](#adminviewmodeldemodatacs) | 101 |
| [AssetBackupViewModel.cs](#assetbackupviewmodelcs) | 182 |
| [BackupRecoveryKeyViewModel.cs](#backuprecoverykeyviewmodelcs) | 68 |
| [BarrierRowViewModel.cs](#barrierrowviewmodelcs) | 326 |
| [BlackoutEditorViewModel.cs](#blackouteditorviewmodelcs) | 195 |
| [BulkObservableCollection.cs](#bulkobservablecollectioncs) | 23 |
| [CalendarDayCell.cs](#calendardaycellcs) | 40 |
| [CarriedResultViewModel.cs](#carriedresultviewmodelcs) | 34 |
| [CardPhotoLoads.cs](#cardphotoloadscs) | 71 |
| [ClientReportViewerViewModel.cs](#clientreportviewerviewmodelcs) | 111 |
| [CtProtocolsViewModel.cs](#ctprotocolsviewmodelcs) | 123 |
| [DashboardViewModel.Boards.cs](#dashboardviewmodelboardscs) | 82 |
| [DashboardViewModel.Calendar.cs](#dashboardviewmodelcalendarcs) | 153 |
| [DashboardViewModel.cs](#dashboardviewmodelcs) | 680 |
| [DashboardViewModel.Worklist.cs](#dashboardviewmodelworklistcs) | 162 |
| [DashboardWorklist.cs](#dashboardworklistcs) | 199 |
| [DesignReturnToDraftViewModel.cs](#designreturntodraftviewmodelcs) | 57 |
| [DicomViewerViewModel.cs](#dicomviewerviewmodelcs) | 556 |
| [DicomViewerViewModel.Header.cs](#dicomviewerviewmodelheadercs) | 296 |
| [DicomViewerViewModel.Host.cs](#dicomviewerviewmodelhostcs) | 28 |
| [DicomViewerViewModel.Panels.cs](#dicomviewerviewmodelpanelscs) | 266 |
| [DicomViewerViewModel.Presets.cs](#dicomviewerviewmodelpresetscs) | 115 |
| [DicomViewerViewModel.Saved.cs](#dicomviewerviewmodelsavedcs) | 409 |
| [DicomViewerViewModel.Sync.cs](#dicomviewerviewmodelsynccs) | 237 |
| [DocumentViewerViewModel.cs](#documentviewerviewmodelcs) | 312 |
| [DosimetryViewModels.cs](#dosimetryviewmodelscs) | 474 |
| [DrawingImportViewModel.cs](#drawingimportviewmodelcs) | 182 |
| [EquipmentManagerViewModel.cs](#equipmentmanagerviewmodelcs) | 558 |
| [EquipmentManagerViewModel.ReportsAndDesigns.cs](#equipmentmanagerviewmodelreportsanddesignscs) | 147 |
| [EquipmentManagerViewModel.SiteCards.cs](#equipmentmanagerviewmodelsitecardscs) | 206 |
| [EquipmentManagerViewModel.SiteTools.cs](#equipmentmanagerviewmodelsitetoolscs) | 153 |
| [EquipmentManagerViewModel.UnitSelection.cs](#equipmentmanagerviewmodelunitselectioncs) | 151 |
| [ExistingFileChoice.cs](#existingfilechoicecs) | 9 |
| [ExistingFilesViewModel.cs](#existingfilesviewmodelcs) | 49 |
| [FollowUpViewModels.cs](#followupviewmodelscs) | 274 |
| [FollowUpViewModels.Images.cs](#followupviewmodelsimagescs) | 101 |
| [GridColumns.cs](#gridcolumnscs) | 84 |
| [GroupedRows.cs](#groupedrowscs) | 130 |
| [HomeViewModel.cs](#homeviewmodelcs) | 377 |
| [ImageSeriesDetailsViewModel.cs](#imageseriesdetailsviewmodelcs) | 72 |
| [ImageSeriesPicker.cs](#imageseriespickercs) | 104 |
| [InputPageViewModel.cs](#inputpageviewmodelcs) | 265 |
| [InstrumentChoiceViewModel.cs](#instrumentchoiceviewmodelcs) | 80 |
| [IPageLeaveGuard.cs](#ipageleaveguardcs) | 17 |
| [LeadSpecificationReviewRow.cs](#leadspecificationreviewrowcs) | 28 |
| [Loader.cs](#loadercs) | 37 |
| [LoadState.cs](#loadstatecs) | 146 |
| [LoginViewModel.cs](#loginviewmodelcs) | 129 |
| [MainViewModel.cs](#mainviewmodelcs) | 344 |
| [MeterImportPreviewViewModel.cs](#meterimportpreviewviewmodelcs) | 116 |
| [MeterReadingFill.cs](#meterreadingfillcs) | 93 |
| [PageCellViewModel.cs](#pagecellviewmodelcs) | 81 |
| [PageCsvRows.cs](#pagecsvrowscs) | 56 |
| [PageNavigation.cs](#pagenavigationcs) | 52 |
| [PageRowViewModel.cs](#pagerowviewmodelcs) | 14 |
| [PageTableViewModel.cs](#pagetableviewmodelcs) | 130 |
| [PageViewModel.cs](#pageviewmodelcs) | 9 |
| [PerformanceAveragesViewModel.cs](#performanceaveragesviewmodelcs) | 220 |
| [PracticeBrandViewModel.cs](#practicebrandviewmodelcs) | 181 |
| [QcGridRows.cs](#qcgridrowscs) | 138 |
| [QualityControlViewModels.cs](#qualitycontrolviewmodelscs) | 491 |
| [QualityControlViewModels.Grid.cs](#qualitycontrolviewmodelsgridcs) | 272 |
| [QualityControlViewModels.Images.cs](#qualitycontrolviewmodelsimagescs) | 60 |
| [RadiographicWorkloadViewModel.cs](#radiographicworkloadviewmodelcs) | 113 |
| [ReadingViewModel.cs](#readingviewmodelcs) | 59 |
| [ReferenceComponentEditorViewModel.cs](#referencecomponenteditorviewmodelcs) | 144 |
| [ReferenceComponentLinks.cs](#referencecomponentlinkscs) | 20 |
| [ReferenceDataEditorViewModels.cs](#referencedataeditorviewmodelscs) | 418 |
| [ReferenceFieldEditors.cs](#referencefieldeditorscs) | 197 |
| [RecoveryKeyViewModel.cs](#recoverykeyviewmodelcs) | 199 |
| [ReleaseNotesViewModel.cs](#releasenotesviewmodelcs) | 217 |
| [RequiredFields.cs](#requiredfieldscs) | 30 |
| [ResourceViewModels.Components.cs](#resourceviewmodelscomponentscs) | 122 |
| [ResourceViewModels.cs](#resourceviewmodelscs) | 603 |
| [SaveSeriesViewModel.cs](#saveseriesviewmodelcs) | 467 |
| [SelectedUnitDetails.cs](#selectedunitdetailscs) | 22 |
| [SeriesPickerRow.cs](#seriespickerrowcs) | 13 |
| [SessionEquipmentViewModel.cs](#sessionequipmentviewmodelcs) | 77 |
| [SessionSummaryViewModel.cs](#sessionsummaryviewmodelcs) | 50 |
| [SetPasswordViewModel.cs](#setpasswordviewmodelcs) | 81 |
| [SettingsViewModel.Compute.cs](#settingsviewmodelcomputecs) | 128 |
| [SettingsViewModel.cs](#settingsviewmodelcs) | 368 |
| [SettingsViewModel.Simulation.cs](#settingsviewmodelsimulationcs) | 58 |
| [SettingsViewModel.SimulationStorage.cs](#settingsviewmodelsimulationstoragecs) | 147 |
| [ShieldingDesignEditorChoices.cs](#shieldingdesigneditorchoicescs) | 49 |
| [ShieldingDesignEditorViewModel.CalculationMethod.cs](#shieldingdesigneditorviewmodelcalculationmethodcs) | 147 |
| [ShieldingDesignEditorViewModel.cs](#shieldingdesigneditorviewmodelcs) | 355 |
| [ShieldingDesignEditorViewModel.Exports.cs](#shieldingdesigneditorviewmodelexportscs) | 235 |
| [ShieldingDesignEditorViewModel.FloorplanSync.cs](#shieldingdesigneditorviewmodelfloorplansynccs) | 226 |
| [ShieldingDesignEditorViewModel.LeadSpecification.cs](#shieldingdesigneditorviewmodelleadspecificationcs) | 20 |
| [ShieldingDesignEditorViewModel.Page.cs](#shieldingdesigneditorviewmodelpagecs) | 213 |
| [ShieldingDesignEditorViewModel.Revision.cs](#shieldingdesigneditorviewmodelrevisioncs) | 46 |
| [ShieldingDesignEditorViewModel.State.cs](#shieldingdesigneditorviewmodelstatecs) | 312 |
| [ShieldingDesignEditorViewModel.Tools.cs](#shieldingdesigneditorviewmodeltoolscs) | 367 |
| [ShieldingLeadEquivalentReviewViewModel.cs](#shieldingleadequivalentreviewviewmodelcs) | 176 |
| [ShieldingMethodInputsViewModel.cs](#shieldingmethodinputsviewmodelcs) | 64 |
| [ShieldingRows.cs](#shieldingrowscs) | 90 |
| [ShieldingVerificationEditorViewModel.Calculation.cs](#shieldingverificationeditorviewmodelcalculationcs) | 194 |
| [ShieldingVerificationEditorViewModel.cs](#shieldingverificationeditorviewmodelcs) | 392 |
| [ShieldingVerificationEditorViewModel.Saving.cs](#shieldingverificationeditorviewmodelsavingcs) | 220 |
| [ShieldingVerificationEditorViewModel.Setup.cs](#shieldingverificationeditorviewmodelsetupcs) | 151 |
| [ShieldingVerificationEditorViewModel.SourcesAndPoints.cs](#shieldingverificationeditorviewmodelsourcesandpointscs) | 146 |
| [ShieldingVerificationEditorViewModel.StoredResults.cs](#shieldingverificationeditorviewmodelstoredresultscs) | 83 |
| [ShieldingVerificationRows.cs](#shieldingverificationrowscs) | 361 |
| [ShieldingVerificationSections.cs](#shieldingverificationsectionscs) | 652 |
| [ShieldingVerificationStartViewModel.cs](#shieldingverificationstartviewmodelcs) | 74 |
| [ShieldingViewModel.cs](#shieldingviewmodelcs) | 731 |
| [ShieldingViewModel.LeadEquivalentReview.cs](#shieldingviewmodelleadequivalentreviewcs) | 69 |
| [ShieldingViewModel.Revisions.cs](#shieldingviewmodelrevisionscs) | 81 |
| [ShieldingViewModel.SitePicker.cs](#shieldingviewmodelsitepickercs) | 252 |
| [ShieldingViewModel.Verifications.cs](#shieldingviewmodelverificationscs) | 209 |
| [SiteCard.cs](#sitecardcs) | 43 |
| [SiteEditorViewModel.cs](#siteeditorviewmodelcs) | 193 |
| [SitePickerCards.cs](#sitepickercardscs) | 131 |
| [SiteSummaryViewModel.cs](#sitesummaryviewmodelcs) | 231 |
| [SiteViewModels.cs](#siteviewmodelscs) | 279 |
| [StepImageLoader.cs](#stepimageloadercs) | 108 |
| [SuiteTestSymbols.cs](#suitetestsymbolscs) | 55 |
| [SuiteViewerViewModel.cs](#suiteviewerviewmodelcs) | 475 |
| [TaskEditorViewModel.cs](#taskeditorviewmodelcs) | 544 |
| [TestEntryViewModel.cs](#testentryviewmodelcs) | 266 |
| [ThicknessTextReviewRow.cs](#thicknesstextreviewrowcs) | 27 |
| [TestEquipmentViewModels.cs](#testequipmentviewmodelscs) | 469 |
| [TestInputViewModel.cs](#testinputviewmodelcs) | 205 |
| [TestSessionEditorViewModel.cs](#testsessioneditorviewmodelcs) | 791 |
| [TestSessionEditorViewModel.ForEach.cs](#testsessioneditorviewmodelforeachcs) | 37 |
| [TestSessionEditorViewModel.FormulaRules.cs](#testsessioneditorviewmodelformularulescs) | 211 |
| [TestSessionEditorViewModel.Groups.cs](#testsessioneditorviewmodelgroupscs) | 137 |
| [TestSessionEditorViewModel.Images.cs](#testsessioneditorviewmodelimagescs) | 277 |
| [TestSessionEditorViewModel.MeterImport.cs](#testsessioneditorviewmodelmeterimportcs) | 46 |
| [TestSessionEditorViewModel.Navigation.cs](#testsessioneditorviewmodelnavigationcs) | 124 |
| [TestSessionEditorViewModel.Pages.cs](#testsessioneditorviewmodelpagescs) | 388 |
| [TestSessionEditorViewModel.Previous.cs](#testsessioneditorviewmodelpreviouscs) | 88 |
| [TrimmedGridColumns.cs](#trimmedgridcolumnscs) | 95 |
| [UnlockDatabaseViewModel.cs](#unlockdatabaseviewmodelcs) | 42 |
| [UntouchedNumbers.cs](#untouchednumberscs) | 63 |
| [UnitComponentEditorViewModel.cs](#unitcomponenteditorviewmodelcs) | 77 |
| [UnitComponentsViewModel.cs](#unitcomponentsviewmodelcs) | 168 |
| [UnitDesignsViewModel.cs](#unitdesignsviewmodelcs) | 102 |
| [UnitEditorViewModel.cs](#uniteditorviewmodelcs) | 382 |
| [UnitImagesViewModel.cs](#unitimagesviewmodelcs) | 355 |
| [UnitReportEditorViewModel.cs](#unitreporteditorviewmodelcs) | 121 |
| [UnitReportsViewModel.cs](#unitreportsviewmodelcs) | 117 |
| [UnitServiceLogViewModel.cs](#unitservicelogviewmodelcs) | 189 |
| [UnitTabViewModel.cs](#unittabviewmodelcs) | 104 |
| [UnitTestingViewModel.Columns.cs](#unittestingviewmodelcolumnscs) | 70 |
| [UnitTestingViewModel.cs](#unittestingviewmodelcs) | 782 |
| [UnitTestingViewModel.Reports.cs](#unittestingviewmodelreportscs) | 97 |
| [UnitTestingViewModel.Suites.cs](#unittestingviewmodelsuitescs) | 170 |
| [UserEditorViewModel.cs](#usereditorviewmodelcs) | 240 |
| [UserMessages.cs](#usermessagescs) | 69 |
| [ViewerContextMenu.cs](#viewercontextmenucs) | 71 |
| [ViewerPaneViewModel.Annotations.cs](#viewerpaneviewmodelannotationscs) | 302 |
| [ViewerPaneViewModel.cs](#viewerpaneviewmodelcs) | 389 |
| [ViewerPaneViewModel.Saved.cs](#viewerpaneviewmodelsavedcs) | 95 |
| [ViewerPaneViewModel.Slider.cs](#viewerpaneviewmodelslidercs) | 23 |
| [ViewerShortcuts.cs](#viewershortcutscs) | 63 |
| [ViewModelBase.cs](#viewmodelbasecs) | 107 |
| [WalkthroughEntryViewModel.cs](#walkthroughentryviewmodelcs) | 204 |
| [WalkthroughStepDisplay.cs](#walkthroughstepdisplaycs) | 104 |
| [WeakThemeSubscription.cs](#weakthemesubscriptioncs) | 33 |

### AdminRows.cs

`ViewModels/AdminRows.cs` · 103 lines

Small row/helper types for the Admin page: a record for system counts, a checklist item for the account editor's site list, and a modality-interval row that saves as soon as the user picks a standard interval. Used by `AdminViewModel` (SystemCount, ModalityIntervalRow) and `UserEditorViewModel` (SiteChoice).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SystemCount` (record) | `Label` (string), `Value` (string) | - | One label/value pair in the Admin system panel (table row counts). |
| `SiteChoice` (class) | `site` (Sites) - the site; `selected` (bool) - initial checked state | - | Wraps a site for the checklist: SiteId (0 when null), Name ("Unnamed site" fallback), Detail (facility, city, state joined with " · ", blanks dropped). State property: `IsSelected` (checked). |
| `ModalityIntervalRow` (class) | `modality` (string), `months` (int) - current interval, `changed` (Action<ModalityIntervalRow,int>) - save callback | - | Builds `Options` from `TestSchedule.ModalityChoices(months)` and selects the matching choice with `_loading` set so no save is fired. |
| `ModalityIntervalRow.IsCustom` | - | bool | True when the selected `Choice` is the "Custom..." entry (months field and Apply are shown). |
| `ModalityIntervalRow.HasCustomProblem` | - | bool | True when `CustomProblem` is non-null. |
| `ModalityIntervalRow.OnChoiceChanged` | `value` (IntervalChoice?) | void | Clears `CustomProblem`; unless loading/null/custom, calls `_changed(this, months)` so a standard choice is saved immediately. |
| `ModalityIntervalRow.ApplyCustom` (command) | - | void | Parses `CustomMonths` with `TestSchedule.TryParseCustom`; on failure sets `CustomProblem` and stops. On success calls `_changed`, rebuilds `Options` for the new month count with `_loading` set, selects it and clears `CustomMonths`. |
| State properties | - | - | `Modality` (read-only name), `Options` (choices), `Choice` (selected), `CustomMonths` (typed text), `CustomProblem` (validation message). |

### AdminViewModel.Backups.cs

`ViewModels/AdminViewModel.Backups.cs` · 259 lines

Automatic and manual database backups and restore for the Admin page: list of backups, backup settings (automatic, on exit, keep count, interval hours), integrity warning, restore from list or file with confirmation, audit trail and log folder commands. Uses `BackupService` and `SimulationJobs`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Backups`, `SelectedBackup`, `HasSelectedBackup`, `HasBackups`, `BackupFolder`, `LogFolder`, `BackupSummary`, `KeepCountOptions`, `IntervalOptions`, `AutomaticBackups`, `BackupOnExit`, `KeepCount`, `IntervalHours`, `IsStoppingSimulation` | - | - | State properties for the backups panel (options 5-90 backups, 4-168 hours). |
| `IntegrityWarning` / `HasIntegrityWarning` | - | string? / bool | Warning text from `StartupTasks.IntegrityProblem`, or null/false. |
| `OnAutomaticBackupsChanged`, `OnBackupOnExitChanged`, `OnKeepCountChanged`, `OnIntervalHoursChanged` | value | void | Each calls `SaveBackupSettings`. |
| `SaveBackupSettings` | - | void | Unless loading, writes the four settings to `BackupService.Settings`, saves (toast on failure), updates the summary. |
| `LoadBackups` | - | void | Reloads settings (keep count/interval fall back to 10 / 24 when not in the option lists), calls `AssetBackup.Load`, `Loading.Run("the backups")` over `BackupService.GetBackups()` restoring selection by path, refreshes integrity properties and summary. |
| `UpdateBackupSummary` | - | void | Sets `BackupSummary`: off / none yet / last automatic backup time and keep count. |
| `BackupNow` (command) | - | void | `Try` `BackupService.CreateBackup(ManualPrefix, now)`; then `LoadBackups`, selects the new backup, toasts. |
| `RestoreSelectedBackup` (command) | - | void | Confirms restoring the selected backup. |
| `RestoreFromFile` (command) | `anchor` (Control?) | Task | Open-file picker (*.db), then `ConfirmRestore`. |
| `ConfirmRestore` | `path`, `description` (string) | void | `BackupService.Validate(path)`; if invalid toasts; else a destructive confirm dialog that closes and fires `RestoreNow`. A backup that `Validate` says `NeedsRecoveryKey` first opens `BackupRecoveryKeyViewModel` ("Recovery Key Needed"); the key it returns goes to `Restore`. |
| `RestoreNow` (internal) | `path` (string) | Task | Ignores re-entry; if simulation jobs exist, cancels and waits via `Loader.Heavy(SimulationJobs.CancelAllAndWait)` showing "Stopping"; if still running, toasts and reloads; otherwise `Try(BackupService.Restore(path, now))`, reloading backups on failure (success signs everybody out via DatabaseRestored). |
| `ShowRecoveryKey` (command) | - | void | Administrators only (D148): asks for the administrator's password inside `RecoveryKeyViewModel.ForAdministrator`, then shows the recovery key; a toast when the database is not encrypted. |
| `OpenBackupFolder`, `OpenLogFolder` (commands) | `anchor` (Control?) | Task | Create the folder if needed and open it; toast on failure. |
| `ShowAuditTrail` (command) | - | void | Dialog with `AuditLogViewModel`. |

### AdminViewModel.cs

`ViewModels/AdminViewModel.cs` · 320 lines

Main part of the Admin page view model (access level 0 only). Owns the Dialog/Toast managers, the user accounts grid (a `FlatTreeDataGridSource<User>` over the filtered `VisibleUsers`), the account filter, system info (database size and per-table row counts), account commands and the per-modality test intervals. Other partials add backups, demo data and practice brand; the asset backup section is the child `AssetBackupViewModel` (property `AssetBackup`). Registered transient in DI. If `HomeViewModel.CanOpenAdmin` is false nothing is loaded (`IsAuthorised` false). Reads go through `Loading.Run`; writes through `Try`/`Attempt`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `AdminViewModel` (class) | - | - | Page view model (PageViewModel). |
| `AdminViewModel()` ctor | - | - | Creates the DialogManager (registers UserEditor, SetPassword, AuditLog views), ToastManager and `AssetBackup` (an `AssetBackupViewModel` that toasts through the page and shows read problems on the page's load banner), builds the grid columns (Username, Name, Title/role, Access, Sites, Last sign-in, template "Password" badge column), hooks row selection to `SelectedUser`, sets `IsAuthorised` and, if authorised, calls `Refresh()` and `LoadPracticeBrand()`. |
| `AssetBackup` | - | AssetBackupViewModel | Admin › Backups › Asset backup: the child view model the Backups tab binds to. |
| `PracticeBrand` | - | PracticeBrandViewModel | Admin › Practice Brand: the child view model the Practice tab binds to; loaded with the page, disposed by the page's `Dispose`. |
| `Toasts` (override) | - | ToastManager | Returns the page's `Toast`. |
| `SitesText` | `u` (User) | string | "All sites" for physicists/admins; otherwise "None assigned", "1 site" or "N sites" from `_clientSiteCounts`. |
| `TitleAndRole` | `u` (User) | string | Title and Role joined by " · ", blanks dropped. |
| `OnUserFilterChanged` | `value` (string?) | void | Re-applies the filter. |
| `ApplyUserFilter` | - | void | Replaces `VisibleUsers` with users matching the trimmed filter (empty = all), then reselects the previously selected user. |
| `UserMatches` | `u` (User), `filter` (string) | bool | Case-insensitive (current culture) contains over username, display name, title/role and access level name. |
| `PasswordCell` | `user` (User?) | Control | Grid cell: empty TextBlock, or a "Must change" warning badge with tooltip when `PasswordResetRequired`. |
| `Refresh` (command, public) | - | void | If authorised: `LoadAccounts`, `LoadSystemInfo`, `LoadBackups` (which also reloads asset-backup settings), `LoadIntervals`. |
| `LoadAccounts` | - | void | `Loading.Run("the accounts")` reading `UserManager.GetUsers()` and `ClientAccess.CountSitesByUser()`; applies: stores counts, replaces `Users`, builds the "N accounts · M administrators" summary, re-filters and restores selection by UserId. |
| `LoadSystemInfo` | - | void | `Loading.Run("the database information")`: file size of the DB (or "Not created yet") and row counts for Sites, Units, ShieldingDesigns, ReferenceUnitModels, Resources, TestSessions, Users via `CountRows`; sets `DatabaseSize` and `Counts`. |
| `CountRows` | `table` (string) | string | `Db.TryCountRows` formatted "N0", or "-" when it cannot be counted. |
| `FormatSize` | `bytes` (long) | string | "B", "KB" or "MB" text (one decimal). |
| `Select` | `user` (User?) | void | Within `Attempt`, finds the grid row whose model is the same instance and selects its index; no-op when null or not present. |
| `AddUser` / `EditUser` (commands) | - | void | Open the editor for a new / the selected user. |
| `OpenEditor` | `existing` (User?) | void | Shows `UserEditorViewModel` in a dismissible dialog; on success refreshes, reselects the saved user, toasts, and calls `UserAuthentication.NotifyCurrentUserUpdated()` if the current user was edited. |
| `ResetPassword` (command) | - | void | Opens `SetPasswordViewModel` for the selected user; toast on success. |
| `DeleteUser` (command) | - | void | Confirm dialog; Delete calls `UserManager.DeleteUser(id, currentUserId)` through `Try`, refreshes on success, closes the dialog either way. |
| `OpenDataFolder` (command) | `anchor` (Control?) | Task | Opens the app data folder via `LauncherService.OpenFolderAsync`; toast on failure. |
| `BackupDatabase` (command) | `anchor` (Control?) | Task | Save-file picker (suggested name from `DefaultBackupName`), then `Try(BackupTo(path))` synchronously on the UI thread. |
| `LoadIntervals` | - | void | `Loading.Run("the test intervals")` over `TestSchedule.GetIntervals()`; rebuilds `Intervals` ordered by `Modalities.All`. |
| `OnIntervalChanged` | `row`, `months` (int) | void | `Try` `TestSchedule.SetInterval(modality, months)` with a toast. |
| State/derived properties | - | - | `Dialog`, `Toast`, `SeedBanner`, `IsAuthorised`, `Users`, `VisibleUsers`, `UserFilter`, `UserSource`, `SelectedUser` (notifies HasSelectedUser/CanDeleteSelected/SelectedIsYou), `HasSelectedUser`, `SelectedIsYou`, `CanDeleteSelected`, `UserSummary`, `DataFolder`, `DatabasePath`, `AppState`, `AppStateLabel`, `DatabaseSize`, `Counts`, `Intervals`. |

### AdminViewModel.DemoData.cs

`ViewModels/AdminViewModel.DemoData.cs` · 101 lines

Demonstration-data add/remove commands for Admin, plus two small backup helpers (default backup file name and a static `BackupTo` wrapper).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `IsWorkingOnDemoData` / `CanChangeDemoData` | - | bool | Busy flag and its inverse. |
| `AddDemoData` (command) | - | Task | Sets busy; runs `DemoDataService.Add()` on the pool inside `Attempt`; toasts the result message (failure style when no units added); reloads system info. |
| `RemoveDemoData` (command) | - | void | Confirmation dialog listing what is removed; Remove closes it and fires `RemoveDemoDataNow`. |
| `RemoveDemoDataNow` | - | Task | As Add but with `DemoDataService.Remove()`. |
| `DefaultBackupName` (internal static) | `now` (DateTime) | string | "Olympus backup yyyy-MM-dd HHmm.db" (invariant culture). |
| `BackupTo` (public static) | `path` (string) | void | Delegates to `BackupService.BackupTo`. |

### AssetBackupViewModel.cs

`ViewModels/AssetBackupViewModel.cs` · 182 lines

Asset backup section of Admin (property `AdminViewModel.AssetBackup`, a `ViewModelBase`): chosen backup folder, "run after automatic backups" flag, a manual "Back up assets now" command with progress, a last-run summary and a storage-used text. It holds no reference to the page: toasts go through the `notify` action and storage read problems show on the page's `LoadState`. Settings live in `BackupService.Settings` (persisted by `BackupService.SaveSettings`); the copy is done by `AssetBackupService.RunAsync`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `AssetBackupViewModel(notify, pageLoading)` | `notify` (Action<string,string,bool>) - title, message, success; `pageLoading` (LoadState) | - | Keeps both; `NotifyUser` calls `notify`. |
| `AssetBackupFolderText` / `HasAssetBackupFolder` | - | string / bool | Folder text or "No folder chosen"; whether a non-blank folder is set. |
| `AssetBackupSummary` | - | string | "Last asset backup <local time>" or "No asset backup yet.", plus the last problem if any. |
| `OnAssetBackupFolderChanged` / `OnAssetBackupAfterAutomaticChanged` | value | void | Both call `SaveAssetBackupSettings`. |
| `SaveAssetBackupSettings` | - | void | Unless loading, writes trimmed folder (null when blank) and the flag into `BackupService.Settings` and saves; toasts on failure. |
| `Load` (internal) | - | void | Called by `AdminViewModel.LoadBackups`. Copies settings into properties with `_loadingAssetBackup` set, raises the summary, starts `RefreshAssetStorageAsync` (kept in `AssetStorageRefresh`). |
| `AssetStorageRefresh` | - | Task | The last started storage refresh (tests await it). |
| `RefreshAssetStorageAsync` | - | Task | Walks the asset root, simulation studies root and cache root on the pool (`FolderSize`), then runs `ImageSeriesManager.TotalSizeBytes()` through the page's `LoadState.Run` and sets `AssetStorageText`. |
| `FolderSize` | `folder` (string) | long | Sum of file lengths recursively; 0 if missing or on IO/access errors. |
| `ChooseAssetBackupFolder` (command) | `anchor` (Control?) | Task | Folder picker; sets `AssetBackupFolder` (which saves). |
| `CanBackUpAssets` | - | bool | Folder chosen and not running. |
| `BackUpAssetsNow` (command) | - | Task | Sets running/progress, runs `AssetBackupService.RunAsync(folder, progress, CancellationToken.None)` in `AttemptAsync`; records `_lastAssetProblem`, toasts success/failure; finally resets running flag, progress text and summary. |
| State properties | - | - | `AssetBackupFolder`, `AssetBackupAfterAutomatic`, `IsAssetBackupRunning`, `AssetBackupProgress` (0-100), `AssetBackupProgressText`, `AssetStorageText`. |

### BackupRecoveryKeyViewModel.cs

`ViewModels/BackupRecoveryKeyViewModel.cs` · 68 lines

Dialog "Recovery Key Needed" (D148): asks for the recovery key of the computer that made a backup when Administration › Backups restores one this computer's device key does not open.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BackupRecoveryKeyViewModel(dialog, path, description)` | `dialog`, `path`, `description` | - | Sets `Lead` to the sentence naming the backup |
| `DialogTitle`, `Lead`, `RecoveryKeyText`, `ValidationMessage` | - | string | Text and the typed key; the message clears when the text changes |
| `Open` (command) | - | void | Parses the key, checks `DatabaseEncryption.CanOpen`; on success sets `Key` and `Contents` and closes with success, else sets `ValidationMessage` |
| `Key`, `Contents` | - | `DatabaseKey?` / `string?` | The key that opened the backup; what the backup holds |
| `Cancel` (command) | - | void | Closes the dialog |

### BarrierRowViewModel.cs

`ViewModels/BarrierRowViewModel.cs` · 326 lines

One editable barrier row of the shielding design editor (typed by hand or generated from a floorplan wall). It holds string-typed inputs (distance, occupancy, use factor, design goal, thickness, preshielding, K_sec component), method flags (CT / nuclear medicine / outside design) that decide which inputs apply, read-only/linked state, and the calculated outputs (required and additional shielding display strings). Converts to and from the `ShieldingBarrier` model and validates its own inputs. Used by `ShieldingDesignEditorViewModel`, which feeds it `BarrierResult`s from the shielding calculators. Display numbers use the current culture; inputs are parsed by `ShieldingDesignEditorViewModel.ParseNumber`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BarrierRowViewModel` (class) | - | - | ObservableObject row. |
| `HasLeadSpecificationHint` / `SpecifiedThicknessTip` | - | bool / string | The specification a verification takes (specified, else existing) reads as mm Pb on a non-lead barrier (`LeadSpecification.Applies`, D125); the specified box's tooltip then adds `LeadSpecification.Hint`. Raised on Material, Thickness and SpecifiedThickness changes. |
| `HidesRadiographicInputs` / `ShowMethodCellText` / `ShowCalculatedRequired` / `MethodCellText` | - | bool / string | Derived UI flags: CT, NM or outside method hides radiographic inputs; method text is "TG-108 sources", "CT scatter (DLP)" or empty; Required cell is calculated unless outside design. |
| `ShowPreshielding` / `ShowSecondaryKerma` / `UsesUseFactor` | - | bool | Primary-only (preshielding, use factor) or secondary-only (K_sec) inputs shown when the method is radiographic. |
| `SecondaryKermaEditable` / `PreshieldingEditable` / `SpecEditable` | - | bool | Editable unless `IsSpecReadOnly` (and primary/secondary as appropriate). |
| `IsCustomPreshielding` | - | bool | Preshielding equals the "custom" option. |
| `IsInputProperty` (static) | `name` (string?) | bool | True when a property change affects the calculation (type, material, distance, occupancy, use factor, goal, preshielding, custom preshielding, name, K_sec, RequiredByDesigner). |
| `ApplyResult` | `result` (BarrierResult) | void | Stores the result, updates the required display, then recomputes additional shielding. |
| `CorrectionNote` | - | string? | The loaded barrier's lead-equivalent review note (`LeadEquivalentReview.ForDisplay`, set by the editor on load); shown first in `RequiredDetail` (the Required tooltip). Never saved. |
| `OnThicknessChanged` | `value` (string?) | void | Recomputes additional shielding. |
| `UpdateAdditional` | - | void | From the stored result and `ThicknessParser.AdditionalNeeded(Thickness, required, leadEquivalent, Material)` sets AdditionalDisplay/LongDisplay/Detail and `NeedsAdditional`; handles "no calculated result" and "thickness not understood" cases; detail text shows max(0, required - existing). |
| `ApplyRequired` | `result` (BarrierResult) | void | Stores `_result`, sets problem flag/detail; sets RequiredDisplay ("-", "None" or "x mm" plus lead equivalent) and RequiredLongDisplay. |
| `IsPrimary` / `IsSecondary` / `IsLinked` / `IsEditable` / `CanRemove` / `UseFactorEditable` | - | bool | Primary when BarrierType is "Primary" (anything else counts as secondary); linked when WallId set; removable when not read-only and not linked. |
| `SecondaryKermaOptions` / `PreshieldingOptions` / `BarrierTypeOptions` / `MaterialOptions` | - | string[] | Option lists from `NcrpTable47`, `ShieldingConstantsService`, `ShieldingOptions`. |
| `From` (static) | `b` (ShieldingBarrier) | BarrierRowViewModel | Builds a row from a stored barrier; numbers shown with `ShieldingDesignEditorViewModel.Format` through the `Show*` methods, which keep the stored numbers (`UntouchedNumbers`), preshielding defaults to "none", K_sec normalised. |
| `Distance` / `Occupancy` / `UseFactor` / `DesignGoal` / `PreshieldingCustom` | - | double? | The number a box stands for: the stored or drawn one, bit for bit, while its text is untouched; else the text parsed as typed (A17-07). Used by the calculation, `ToModel`, `Validate` and the wall write-back. |
| `ShowDistance` … `ShowPreshieldingCustom` / `SyncNumber` (internal) | `value` (double?) / `property`, `value` | void | Show a number rounded and keep it; `SyncNumber` (floorplan sync) goes through `UntouchedNumbers.Sync` (a drawing change below the display precision still reaches the stored number). |
| `ToModel` | - | ShieldingBarrier | Builds the model: trims text, takes the numbers the boxes stand for (untouched = stored), use factor / preshielding only for primary, K_sec only for secondary, copies required thickness and lead equivalent from the last OK result. |
| `Validate` | - | string? | First problem found (name required, distance > 0, occupancy 0-1, use factor 0-1 for primary, goal >= 0, custom preshielding >= 0) or null. Ranges are checked on the number that is saved (a stored 1.0004 shown as "1" is out of range); the text only says whether there is a number. |
| `CheckNumber` (private static) | `text`, `min`, `max` (double), `bad` (out string?) | bool | `text`, `value` (double?), `min`, `max`, `bad`: true for a blank box or one whose saved number is in range; `bad` is the full number. |
| State properties | - | - | `Name`, `BarrierType`, `IsCtMethod`, `IsNmMethod`, `IsOutsideMethod`, `SpecifiedThickness`, `RequiredByDesigner`, `AdjacentArea`, `Material`, `DistanceText`, `OccupancyText`, `UseFactorText`, `DesignGoalText`, `Thickness`, `Notes`, `SecondaryKerma`, `Preshielding`, `PreshieldingCustomText`, `RequiredDisplay`, `RequiredLongDisplay`, `RequiredDetail`, `HasCalculationProblem`, `AdditionalDisplay`, `AdditionalLongDisplay`, `AdditionalDetail`, `NeedsAdditional`, `WallId`, `IsReadOnly`, `IsSpecReadOnly`. |

### BlackoutEditorViewModel.cs

`ViewModels/BlackoutEditorViewModel.cs` · 195 lines

Dialog view model for the DICOM black-out editor (rectangles that cover burned-in text in a saved copy of a series). Declares a region item type and the editor; hosts a `ViewerPaneViewModel` with the rectangle tool, converts drawn rectangles into pixel regions (all images or one image), can suggest regions outside ultrasound image areas, requires an explicit "no identifying text remains" confirmation, and produces a `BlackoutPlan` for `SeriesSaver`. Opened by `SaveSeriesViewModel.OpenBlackoutEditor`, which disposes it on close.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BlackoutRegionItem` (class) | `rect` (BlackoutRect), `allFrames` (bool), `frameIndex` (int) | - | Display item: `Text` ("W x H px at (x, y)") and `ScopeText` ("All images" or "Image n"). |
| `BlackoutEditorViewModel` (class) | `dialog` (DialogManager), `series` (ImportedSeries) | - | Builds the title and pane (active), subscribes to pane `AnnotationCompleted` and `PropertyChanged`, refreshes preview when `Regions` change, loads the series into the pane. |
| `Tool` / `HasRegions` / `IsMultiImage` | - | ViewerTool / bool | Always Rectangle; any regions; series has more than one frame. |
| `OnPreviewBlackoutChanged` | `value` (bool) | void | Sets `Pane.BlackoutFill`. |
| `OnIsConfirmedChanged` | `value` (bool) | void | Clears the validation message when ticked. |
| `OnPanePropertyChanged` | `sender`, `e` | void | Refreshes the preview when the pane's `SliceIndex` changes. |
| `OnShapeDrawn` | `sender`, `a` (Annotation) | void | Removes the drawn annotation from the pane; if it is a rectangle, converts to pixels with `ToRect` and adds a region scoped to all images or the current slice. |
| `ToRect` (internal static) | `a`, `b` (PixelPoint) corners; `width`, `height` (int) | BlackoutRect? | Floors min and ceils max coordinates, clamps to the image; null when less than 1 px wide or tall. |
| `RefreshPreview` | - | void | Sets `Pane.BlackoutPreview` to rectangles for all images or the current slice, and the fill mode. |
| `SuggestFromRegions` (command) | - | void | Opens the current frame's DICOM file, asks `DicomBlackout.SuggestFromUltrasoundRegions`; a file that cannot be read gives "Could not read the image file to suggest rectangles from." (via `Attempt`, logged) and adds nothing; otherwise adds missing all-image rectangles and sets `StatusText`. |
| `RemoveRegion` (command) | `region` (BlackoutRegionItem?) | void | Removes one region. |
| `ClearRegions` (command) | - | void | Clears all regions. |
| `Apply` (command) | - | void | If not confirmed, sets the validation message; else builds `Result` (distinct all-image rects, per-frame dictionary) and closes the dialog with success. |
| `Cancel` (command) | - | void | Clears `Result` and closes with failure. |
| `Dispose` | - | void | Unsubscribes pane events and disposes the pane. |
| State properties | - | - | `Title`, `Pane`, `Regions`, `ApplyToAll`, `PreviewBlackout`, `IsConfirmed`, `ValidationMessage`, `StatusText`, `Result`, const `ConfirmMessage`. |

### BulkObservableCollection.cs

`ViewModels/BulkObservableCollection.cs` · 23 lines

`ObservableCollection<T>` subclass used app-wide for list pages.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BulkObservableCollection<T>` (class) | - | - | Sealed observable collection. |
| `ReplaceAll` | `items` (IEnumerable<T>) | void | Copies the items first (so a source derived from this collection is safe), checks reentrancy, clears and refills the inner list, raises Count, Item[] and one Reset notification. |

### CalendarDayCell.cs

`ViewModels/CalendarDayCell.cs` · 40 lines

One day cell in the dashboard's month grid.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `CalendarDayCell` (class) | `date` (DateTime), `isCurrentMonth` (bool) | - | Stores the date (time dropped) and month membership. |
| `IsToday` / `DayNumber` / `HasTasks` / `HasManyTasks` / `ToolTipText` | - | bool / string | Today comparison (evaluated on read), day number text, task markers (more than 0 / more than 1), tooltip "dddd, MMMM d" plus task count. |
| State properties | - | - | `TaskCount` (notifies HasTasks, HasManyTasks, ToolTipText), `IsSelected`. |

### CarriedResultViewModel.cs

`ViewModels/CarriedResultViewModel.cs` · 34 lines

A result a retest reads from the original test session, shown read-only with the date of that test. Moved out of `TestSessionEditorViewModel.cs` unchanged (code review WP-36).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `CarriedResultViewModel` | `result` (TestResult), `fromDate` (DateTime?) | - | Read-only line of an original result for a retest: `Name`, `ResultText`, `Status`, `FromText`, `Text` |

### CardPhotoLoads.cs

`ViewModels/CardPhotoLoads.cs` · 71 lines

The photo decodes of a page's site cards, used by `SitePickerCards` (WP-24; reworked in WP-31, A17-19): starts a background decode through `PhotoLoader` for each shown card that has no photo yet and hands the bitmap to the cards of that path when it arrives; the card shows its placeholder until then. A card that goes away has its decode cancelled so it does not stay queued. It keeps no bitmaps: they are only in `PhotoLoader`'s cache, keyed by path, file time and size, so a photo overwritten on disk is decoded again.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `CardPhotoLoads` (ctor) | `width` (int), `apply` (Action<string, Bitmap>) | - | Width the photos are decoded to; the callback puts an arrived bitmap on the cards of a stored path (UI thread). |
| `Cached` | `path` (string?) | Bitmap? | `PhotoLoader.TryGetCached(path, width)`: the photo as it is on disk now, when already decoded; else null. |
| `Load` | `cards` ((string? Path, bool HasPhoto) sequence) | void | Cancels and forgets the decodes of paths no shown card has, then starts a decode for each shown card without a photo whose path is not already being decoded. |
| `LoadAsync` | `path` | Task | Registers a `CancellationTokenSource`, awaits `PhotoLoader.LoadAsync`; unless cancelled, forgets the load and calls `apply` for a bitmap. |

### ClientReportViewerViewModel.cs

`ViewModels/ClientReportViewerViewModel.cs` · 111 lines

The Client Report Viewer: a read-only subclass of `EquipmentManagerViewModel` for clients (limited to assigned sites via `ClientAccess.VisibleSiteIds`) and for staff checking what clients see. Chooses unit-tab indexes, adds a Units / Dose reports mode switch and the selected site's dose reports (read through `DoseReports.ForSites`) with export.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ClientReportViewerViewModel` (class) | - | - | Sealed read-only equipment page. |
| `IsReadOnly` / `DesignsTabIndex` / `ReportsTabIndex` / `ServiceLogTabIndex` / `ComponentsTabIndex` / `TasksTabIndex` (overrides) | - | bool / int | Read-only; designs tab 4, reports tab 5, other tabs -1 (hidden). |
| `VisibleSiteIds` (override) | - | IReadOnlySet<int>? | `ClientAccess.VisibleSiteIds(currentUser)`. |
| `IsClient` / `ScopeText` | - | bool / string | Client account check; sentence explaining how many sites are shown. |
| `ShowUnits` / `ShowDosimetry` / `HasSelectedDoseReport` / `HasNoDoseReports` | - | bool | Mode and selection helpers. |
| `OnSiteSelected` (override) | `site` (Sites?) | void | Clears dose reports when the site changes; forgets the load if no site; else `Loading.Run("the dose reports")` and, when the selection is still that site, fills `DoseReports` (each with the unit rows linked to it) and selects the first. |
| `ExportDoseReport` (command) | `anchor` (Control?) | Task | Exports the selected dose report through `DosimetryViewModel.ExportDoseReport`; the toast is a success toast when the report was saved. |
| `Reload` (command) | - | void | `LoadSource()`. |
| `OnLoaded` (override) | - | void | Raises `ScopeText`. |
| State properties | - | - | `ViewModes`, `ViewMode`, `DoseReports`, `SelectedDoseReport`, consts `UnitsMode`, `DosimetryMode`. |

### CtProtocolsViewModel.cs

`ViewModels/CtProtocolsViewModel.cs` · 123 lines

View models for the "Default Manufacturer Protocols" tab of a CT reference model: one card per ACR CT protocol (editable in the reference-model editor, read-only in the resource details panel) with a live CTDIvol status check against the ACR reference and pass/fail limits.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `CtProtocolCard` (class) | `protocol` (AcrCtProtocol), `model` (ReferenceModel?), `editable` (bool) | - | When editable builds `ReferenceFieldEditor`s per parameter and watches the CTDIvol and phantom editors; otherwise builds read-only `DetailRow`s ("-" when blank). |
| `Ctdi` / `Phantom` (private) | - | string? | Effective editor value (editable) or stored model value. |
| `PhantomText` / `ReferenceText` / `PassFailText` | - | string | Limits for the phantom from `Protocol.LimitsFor`, formatted in mGy. |
| `Status` / `StatusText` / `IsBelowReference` / `IsAboveReference` / `ExceedsPassFail` / `IsNotEntered` | - | CtdiStatus / string / bool | `CtProtocols.Evaluate` of CTDIvol and phantom, with description and flags. |
| `OnCheckedFieldChanged` | `sender`, `e` | void | When the CTDIvol or phantom editor value/option changes raises all status and limit properties. |
| `ApplyTo` (internal) | `model` (ReferenceModel) | void | Writes each field's effective value into the model by key. |
| `Validate` (internal) | - | IEnumerable<string> | `ReferenceModelSchema.Validate` per field, prefixed by protocol name. |
| `IsReadOnly` / `Name` / `Patient` / `Fields` / `Rows` / `Protocol` / `IsEditable` | - | - | Plain properties. |
| `CtProtocolsViewModel` (class) | `model` (ReferenceModel?), `editable` (bool) | - | Builds a card for each `CtProtocols.All` protocol. |
| `CtProtocolsViewModel.IsEmpty` / `Intro` / `Footnote` | - | bool / string | Empty check and explanatory texts. |
| `CtProtocolsViewModel.ApplyTo` / `Validate` (internal) | `model` / - | void / IEnumerable<string> | Apply or validate every card. |

### DashboardViewModel.Boards.cs

`ViewModels/DashboardViewModel.Boards.cs` · 82 lines

The Schedule's links to the Boards page: a board filter and the count of tasks with no date, plus an Open Boards callback.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BoardFilterChoice` (record) | `BoardId` (int?), `Label` (string) | - | A filter entry; null id is "All boards". `ToString` returns the label. |
| `HasBoardFilters` | - | bool | True when more than one board exists (more than 2 entries including "All boards"). |
| `BoardFilterId` (private) | - | int? | Selected board id. |
| `OnSelectedBoardFilterChanged` | `value` | void | Unless loading, reloads month, week and day tasks. |
| `UnscheduledText` | - | string | Sentence about tasks without a date. |
| `OpenBoards` | - | Action? | Callback set by the shell. |
| `OpenBoardsPage` (command) | - | void | Invokes `OpenBoards`. |
| `LoadBoardFilters` | - | void | `Loading.Run("the boards")` of `TaskBoardManager.GetBoards()` and `CalendarTaskRepository.CountUnscheduled(user)`; rebuilds choices keeping the selection; if the chosen board is gone shows all boards and reloads the schedule; sets `UnscheduledCount`. |
| State properties | - | - | `BoardFilters`, `SelectedBoardFilter`, `UnscheduledCount`. |

### DashboardViewModel.Calendar.cs

`ViewModels/DashboardViewModel.Calendar.cs` · 153 lines

Day/Week/Month zoom of the Dashboard calendar and the week strip. Also declares the `CalendarZoom` enum.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Zoom` / `IsDayZoom` / `IsWeekZoom` / `IsMonthZoom` | - | CalendarZoom / bool | Selected zoom (default Week) and flags. |
| `OnZoomChanged` | `value` (CalendarZoom) | void | Week: builds the week strip; Month: moves the display month to the selected day's month. |
| `SetZoom` (command) | `zoom` (CalendarZoom) | void | Sets the zoom. |
| `WeekStart` | - | DateTime | Sunday starting the selected day's week. |
| `WeekSummary` / `PeriodTitle` / `PeriodSummary` / `PreviousPeriodTip` / `NextPeriodTip` | - | string | Texts depending on zoom. |
| `PreviousPeriod` / `NextPeriod` (commands) | - | void | Move a day, a week (7 days) or a month by zoom. |
| `BuildWeek` | - | void | Only in Week zoom: clears the strip when the week changed; `Loading.Run("the week")` task counts for the 7 days; fills `WeekDays` and `WeekTaskCount`. |
| `CalendarZoom` (enum) | - | - | Day, Week, Month. |
| State properties | - | - | `WeekDays`, `WeekTaskCount`. |

### DashboardViewModel.cs

`ViewModels/DashboardViewModel.cs` · 680 lines

Core of the Dashboard page view model (partial class, PageViewModel; registered transient). It declares the chart carousel (pie, column, row and line charts built from `DashboardCharts` with LiveCharts), the Equipment-by-Modality strip, site/unit counts, the schedule (month grid, selected day's tasks, selected task, attachments), the due-tests and due-calibration lists, the QC and follow-up summary and the task commands (add, edit, delete, complete, approve, schedule a due test). `Refresh()` starts every read through `Loading.Run`; schedule reads use `CalendarTaskRepository`. Writes go through `Try`. Colours of slices come from the theme's ChartSeries1..8 resources (gray fallback) and are rebuilt on theme change via `WeakThemeSubscription`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ChartSlice` (record) | `Name` (string), `Count` (int), `Color` (string hex) | - | One chart slice/legend entry; `Brush` is parsed from the colour once. |
| `DashboardViewModel()` ctor | - | - | Registers the TaskEditor dialog, runs `Refresh()`, `RefreshSchedule()`, `LoadBoardFilters()` and subscribes (weakly) to theme changes to redraw charts. |
| `SliceColor` (private static) | `index` (int) | string | Theme resource `ChartSeries{index % 8 + 1}` colour string, else a gray fallback ramp entry. |
| `SliceSeparatorColor` | - | string | `ChartStyle.Background`. |
| `Charts`, `ChartTitles`, `ChartSeries`, `ChartXAxes`, `ChartYAxes`, `ChartLegend`, `ModalityBreakdown` | - | collections | Current chart data (replaced wholesale; changes raised manually). |
| `OnChartIndexChanged` | `value` (int) | void | Calls `ShowChart`. |
| `CurrentChart` / `ChartTitle` / `ChartPosition` / `CanStepCharts` / `HasChartData` / `ChartEmptyText` / `IsPieChart` / `IsColumnChart` / `ChartNote` | - | various | Derived from the chart at `ChartIndex`. |
| `ModalityMax` / `HasModalityBreakdown` | - | int / bool | Largest modality count (min 1) and whether the strip has slices. |
| `GoToChart` (command) | `index` (int) | void | Selects the chart at that index if valid. |
| `NextChart` / `PreviousChart` (commands) | - | void | Step the chart index with wraparound. |
| `CountAxis` (private static) | - | Axis | Integer count axis from 0 with step 1. |
| `Slices` (private static) | `chart` (DashboardChart) | IReadOnlyList<ChartSlice> | Slices with theme colours by position. |
| `ShowCharts` | `charts` (IReadOnlyList<DashboardChart>) | void | Stores the charts, replaces the dropdown titles only when they changed, rebuilds the modality breakdown, resets the index if out of range, calls `ShowChart` and raises dependent properties. |
| `ShowChart` | - | void | Builds the legend/series/axes for the current chart (pie with stroke only when more than one non-empty slice; columns or line with category axis; rows reversed with shortened names), rebuilds `ChartDots`, raises the chart properties. |
| `UnitsAndSitesText` / `UpToDateText` | - | string | "N units · M sites" and the tooltip with the up-to-date count. |
| `MonthSummary` / `MonthTitle` / `SelectedDateTitle` / `ScheduleTitle` / `SelectedDateIsToday` / `HasTasksForSelectedDate` / `ScheduleScopeText` / `IsAdmin` | - | string / bool | Schedule display texts; admins see all team tasks, others their own. |
| `HasSelectedTask` / `HasSelectedTaskAttachments` / `CanEditSelectedTask` / `CanCompleteSelectedTask` / `CanApproveSelectedTask` | - | bool | Permission/state flags: edit only for admins, complete only when assigned to the current user and not completed, approve only for admins on completed unapproved tasks. |
| `HasUnits` / `HasDueUnits` / `HasDueCalibrations` / `DueSummary` | - | bool / string | List/summary helpers. |
| `ScheduleDueTest` (command) | `item` (DueItem?) | void | If the test is already on the schedule toasts; else opens the task editor pre-filled with an all-day "test due" task (due date or today) assigned to the current user. |
| `LoadDueCalibrations` | - | void | `Loading.Run` of `InstrumentManager.GetCalibrationsDue(today)`, fills `DueCalibrations`, rebuilds the worklist. |
| `LoadDueUnits` | - | void | `Loading.Run` of `TestSchedule.GetSchedule(units, sites, today)`; sets overdue/due soon/up-to-date counts, fills `DueUnits` with items needing attention, rebuilds worklist. |
| `LoadQcAndFollowUps` | - | void | `Loading.Run`: QC summary for today, open `TestIssues.Get()`, units by id; builds the QC line, follow-up counts and worklist rows, rebuilds worklist. |
| `RedrawChartsForTheme` (public) | - | void | Rebuilds charts from the loaded data after a theme change. |
| `CurrentUser` / `CurrentUserId` (private static) | - | User / int | Signed-in user (empty User when none) and its id (-1 when none). |
| `OnSelectedDateChanged` | `value` (DateTime) | void | Switches the display month if needed, else updates cell selection; updates or rebuilds the week strip; reloads the day's tasks. |
| `OnDisplayMonthChanged` | `value` (DateTime) | void | Rebuilds the month grid. |
| `OnSelectedTaskChanged` | `value` (CalendarTask?) | void | Updates per-task selection flags and reloads the task's attachments. |
| `SelectTask` / `SelectDay` (commands) | task / cell | void | Select the task / the day. |
| `RefreshSchedule` (public) | - | void | `BuildMonth`, `BuildWeek`, `RefreshTasks`. |
| `BuildMonth` | - | void | Clears the grid when the month changed; `Loading.Run("the calendar")` task counts for the 42 cells (Sunday first) under the current user and board filter; fills `CalendarDays` and `MonthTaskCount`. |
| `RefreshTasks` | - | void | When the day changed clears the list and selection (remembering the selected task id); `Loading.Run("the day's tasks")` and restores the selection by id or selects the first; sets the summary. |
| `TasksChanged` | - | void | After a change: month, week, tasks and board filters reload. |
| `LoadSelectedTaskAttachments` | - | void | Clears `SelectedTaskAttachments`, then `Loading.Run("the task's images")` reads `CalendarTaskRepository.GetAttachments` for the selected task into it (ignored when another task was selected meanwhile); a failed read shows the page's load error with Retry. |
| `PreviousMonth` / `NextMonth` / `GoToToday` (commands) | - | void | Move the display month / return to today. |
| `AddTask` / `EditSelectedTask` (commands) | - | void | Open the task editor for a new task / the selected task (admins only). |
| `OpenEditor` | `task` (CalendarTask?), `successMessage` (string), `draft` (CalendarTask?), `day` (DateTime?) | void | Shows `TaskEditorViewModel` in a dialog; on success selects the saved start date, reloads, reselects the saved task and toasts. |
| `DeleteSelectedTask` (command) | - | void | Admin-only confirm dialog; `Try(CalendarTaskRepository.DeleteTask(id, user))`, then reload and toast. |
| `MarkSelectedComplete` (command) | - | void | `Try(CalendarTaskRepository.MarkComplete(id, userId))`; toast says whether it was approved and removed or waits for approval. |
| `ApproveSelected` (command) | - | void | `Try(CalendarTaskRepository.Approve(id, CurrentUser))` (the repository refuses a non-administrator too, and a task approved or deleted elsewhere) then reload and toast; on a refusal or failure it reloads too (WP-74). |
| `Refresh` (command) | - | void | Reads sites and units (counts, "Last updated"), charts, due units, due calibrations and QC/follow-ups. |
| State properties | - | - | `ChartIndex`, `SiteCount`, `UnitCount`, `LastUpdated`, `Dialog`, `Toast`, `SelectedDate`, `DisplayMonth`, `TaskSummary`, `MonthTaskCount`, `SelectedTask`, `CalendarDays`, `TasksForSelectedDate`, `SelectedTaskAttachments`, `WeekdayNames`, `OverdueCount`, `DueSoonCount`, `UpToDateCount`, `DueUnits`, `DueCalibrations`, `QcSummary`. |

### DashboardViewModel.Worklist.cs

`ViewModels/DashboardViewModel.Worklist.cs` · 162 lines

The Dashboard's attention tiles and the single worklist they filter (units overdue/due soon, test equipment calibration, open follow-ups).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `OverdueTile`, `DueSoonTile`, `FollowUpsTile`, `CalibrationExpiredTile`, `CalibrationDueTile` | - | AttentionTile | The tiles; the last is not shown on the page. |
| `Tiles` / `AllTiles` | - | IReadOnlyList / IEnumerable<AttentionTile> | The four page tiles (cached) / those plus the calibration-due tile. |
| `ExpiredCalibrationCount` / `CalibrationDueCount` | - | int | Counts of `DueCalibrations` expired / not expired. |
| `ActiveFilter` / `IsFiltered` | - | AttentionKind? / bool | Tile the worklist is filtered to. |
| `OnActiveFilterChanged` | `value` | void | Rebuilds the worklist. |
| `ToggleFilter` (command) | `tile` (AttentionTile?) | void | Filters to the tile's kind; clicking the active tile clears. |
| `ClearFilter` (command) | - | void | Clears the filter. |
| `WorklistGroups` / `HasWorklistItems` | - | collection / bool | Shown groups (each with its rows). |
| `WorklistTitle` / `WorklistHint` / `WorklistEmptyTitle` / `WorklistEmptyHint` | - | string | Texts depending on filter. |
| `OpenRequested` | - | event Action<DashboardDestination> | Asks the shell to open a page. |
| `RunWorkAction` (command) | `item` (WorkItem?) | void | Schedule action opens the task editor for the unit; otherwise raises `OpenRequested` with the row's destination. |
| `GroupOf` (private static) | `kind` | AttentionKind | Maps CalibrationDue into the CalibrationExpired group. |
| `RebuildWorklist` | - | void | Updates tile counts/hints/active flags, builds rows (due units, calibrations with failures first, follow-ups), regroups in the fixed order honouring the filter, drops empty groups and raises dependent properties. |
| State properties | - | - | `OpenFollowUpCount`, `UnreportedFollowUpCount`. |

### DashboardWorklist.cs

`ViewModels/DashboardWorklist.cs` · 199 lines

Types for the Dashboard worklist: kinds, actions, shell destination, tiles, rows and groups.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `AttentionKind` (enum) | - | - | Overdue, DueSoon, CalibrationExpired, CalibrationDue, FollowUp. |
| `WorkAction` (enum) | - | - | StartTest, Schedule, Open. |
| `DashboardDestination` (record) | `Page` (ApplicationPageNames), `SiteId`, `UnitId`, `UnitTab` (int?) | - | Where the shell should navigate; const `TestResultsTab` = 1. |
| `AttentionTile` (class) | `kind`, `label`, `hint`, `groupTitle` | - | A tile with count, hint, active flag. Derived: `HasItems`, `IsSevere` (overdue / expired calibration), `IsUrgent`, `IsWarning`, `AccessibleName`. State properties: `Hint`, `Count`, `IsActive`. |
| `WorkItem` (record) | `Kind`, `Title`, `Detail`, `StateText`, `IsFail`, `DueText`, optional `Unit`, `Calibration`, `FollowUp` | - | One row; derived `CanSchedule`, `HasScheduleShortcut`, `HasDueText`, `IsWarning`, `Action`, `ActionLabel`, `ActionTip`, `Destination`. |
| `WorkItem.For(DueItem)` | `item` | WorkItem | Overdue or due-soon unit row with "Due <date>". |
| `WorkItem.For(CalibrationDueItem)` | `item` | WorkItem | Calibration row; detail includes serial number when present. |
| `WorkItem.For(TestIssue, Units?, DateTime)` | `issue`, `unit`, `today` | WorkItem | Open follow-up row with days open or "site told <date>"; critical issues are flagged as failures. |
| `WorkGroup` (record) | `Kind`, `Title`, `Items` | - | Group with `Header` "Title (n)". |

### DesignReturnToDraftViewModel.cs

`ViewModels/DesignReturnToDraftViewModel.cs` · 57 lines

The Return to Draft dialog (`DesignReturnToDraftView`, D127): an administrator gives the reason for taking an approved shielding design back to Draft.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| constructor | `dialog` (DialogManager), `designId`, `designLabel` | - | `Summary` is the design label ("Rad Room · Revision 2"). |
| `Reason`, `ReasonError`, `ValidationMessage` | - | string? | The reason box, its message (cleared when it changes) and the footer message. |
| `ReturnToDraft` (command) | - | void | Blank reason: field and footer message; else `Attempt(ShieldingManager.ReturnToDraft(id, trimmed))`, the message on failure, close with Success when it worked. |
| `Cancel` (command) | - | void | Closes the dialog. |

### DicomViewerViewModel.cs

`ViewModels/DicomViewerViewModel.cs` · 556 lines

Main part of the DICOM Viewer page view model (sealed partial, PageViewModel + IDisposable; also constructed by hosts). It imports files/folders/DICOMDIR/ZIPs (off the UI thread via `DicomSeriesLoader.ScanAsync`), keeps an `ImportedSeriesItem` list, thumbnails (drawn from a downsampled middle frame with the LUT of the pane showing it), the series picker with expandable slice rows, panes (1/2/4), active-pane tracking and tool/LUT commands. Owns temporary folders from ZIPs (deleted on dispose), a cancellable import, a preload task and a subscription to the static `WindowPresetManager.Changed`. Dispose must be called by whoever creates it (HomeViewModel for the page, the viewer window when hosted).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ImportedSeriesItem` (class) | `series` (ImportedSeries) | - | List item: title, detail (frame count and study date), group (patient and study), warning text, tooltip. State: `Thumbnail`, `IsExpanded`; internal `ThumbnailFrame` and `ThumbnailWindow` keep the downsampled frame for redraws. |
| `DicomViewerViewModel()` ctor | - | - | Creates the first active pane, wires events, registers the SaveSeries dialog, starts the import warm-up, reloads window presets and subscribes to `WindowPresetManager.Changed`. |
| `OnCustomPresetsChanged` | `sender`, `e` | void | Refreshes presets on every pane. |
| `OnActivePaneChanged` | `oldValue`, `newValue` | void | Moves the active flag and LUT watcher, refreshes header/profile/preset state and `SelectedLut`. |
| `ImportPathsAsync` | `paths` (IReadOnlyList<string>) | Task | Cancels a running import, scans the paths with progress (never stepping back), deletes temp folders if cancelled, adds the temp folders, refuses simulated series unless hosted, adds or replaces series by SeriesUid, adds skipped files, sets the status text, starts preload and thumbnail tasks and opens the first series in an empty active pane; unexpected errors show "Could not read the files" and are logged. |
| `ImportDroppedAsync` | `paths` (IEnumerable<string>) | Task | Imports dropped paths unless read-only or none. |
| `RenderThumbnailsAsync` | `items` | Task | For each item decodes (or takes the preloaded) middle frame on the pool, downsamples to 64 px, keeps it and redraws on the UI thread; decode errors skip the thumbnail. |
| `RefreshThumbnail` (public) | `item` | void | Renders the kept frame with the LUT of the first pane showing the series into a new `WriteableBitmap`. |
| `PickThumbnailLut` (internal static) | `series`, `panes` | ColourLut | LUT of the first pane showing the series, else Grey. |
| `OnPanesCollectionChanged` / `WatchPane` / `UnwatchPane` | pane(s) | void | Add/remove thumbnail watching; an unwatched pane's series gets its thumbnail redrawn. |
| `OnThumbnailPanePropertyChanged` | `sender`, `e` | void | On a pane's Series or Lut change redraws the thumbnails of the old and new series. |
| `RefreshThumbnailsOf` | `series` | void | Redraws all list items for the series. |
| `ToBitmap` (internal static) | `width`, `height`, `bgra` (byte[]) | WriteableBitmap | Copies premultiplied BGRA rows into a locked bitmap. |
| `OpenInPane` | `item`, `pane` (optional) | void | Flushes annotations, loads the series into the pane (default active) and makes it active. |
| `DropSeries` | `item`, `pane` | bool | Opens a dragged series; false if the series or pane is no longer present. |
| `OnSeriesCollectionChanged` | `sender`, `e` | void | Collapses removed items and rebuilds `PickerRows` (series rows plus slice rows of expanded series); raises ActiveSeriesItem and HasNoSeries. |
| `ActiveSeriesItem` / `HasNoSeries` | - | ImportedSeriesItem? / bool | Item shown in the active pane; whether the list is empty. |
| `ToggleSeriesExpanded` (command) | `item` | void | Inserts or removes the item's slice rows in `PickerRows`. |
| `SliceRowsOf` (private static) | `item` | IEnumerable<SliceRow> | Rows "n / N · position mm" from already-loaded headers (position omitted for multi-frame files). |
| `OpenSlice` (command) | `row` (SliceRow?) | void | Opens the row's series in the active pane if needed and shows the slice. |
| `OpenSelected` (command) | - | void | Opens the selected series in the active pane. |
| `CancelImport` (command) | - | void | Cancels the running import; `ImportPathsAsync` then sets `StatusText` to "Import cancelled." (unless a newer import replaced it). |
| `SaveToUnit` (command) | - | void | Opens the SaveSeries dialog listing all imported series with the active (or selected) one ticked; success updates the status text. |
| `ImportFiles` / `ImportFolder` (commands) | - | Task | File or folder pickers (multiple) then `ImportPathsAsync`. |
| `ClearSkipped` (command) | - | void | Clears the skipped list. |
| `SetTool` (command) | `name` (string) | void | Parses a `ViewerTool` name and sets `Tool`. |
| `ApplyPreset` (command) | `preset` (WindowPreset?) | void | Applies a preset to the active pane. |
| `ToggleInvert` / `ResetView` / `ToggleCine` (commands) | - | void | Active-pane invert, reset, cine toggle. |
| `SelectedLut` / `SetLut` | `lut` | ColourLut / void | Get or set the active pane's LUT. |
| `OnActivePaneLutChanged` | `sender`, `e` | void | Raises `SelectedLut` when the active pane's Lut changes. |
| `TopLevelOrNull` (private static) | - | TopLevel? | Main window's TopLevel for pickers. |
| `Dispose` | - | void | Once only: unsubscribes from presets, closes a popped-out side panel, cancels import/preload, clears decoded frames of listed series, flushes annotations, detaches and disposes panes, deletes temp folders. |
| `DeleteFolders` (private static) | `folders` | void | Deletes each existing folder, logging IO/access failures. |
| State properties | - | - | `Dialog`, `Series`, `Skipped`, `Panes`, `PickerRows`, `ActivePane`, `SelectedSeries`, `IsImporting`, `ImportProgress`, `StatusText`, `Tool`, `TempFolders`, `HasSkipped`, `SkippedHeader`, `ThumbnailsTask`, `PreloadTask`, `LutOptions`, `IsDisposed`, const `ThumbnailSize`. |

### DicomViewerViewModel.Header.cs

`ViewModels/DicomViewerViewModel.Header.cs` · 296 lines

Side-panel Header tab: the header summary of the slice shown and an on-demand DICOM tag list with filter, group collapsing and sequence expansion. Declares `HeaderItem`, `HeaderGroupItem` and `HeaderTagItem` records. Tag reads run on the pool after a 150 ms pause so fast scrolling reads one file.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `HeaderItem` / `HeaderGroupItem` / `HeaderTagItem` (records) | `Title`, `Count`, `IsExpanded` / `Row`, `IsExpanded` | - | Group heading line and tag line of the tag list. |
| `HeaderSummary` | - | IReadOnlyList<HeaderSummarySection> | Summary sections of the slice shown (private setter, raises HasHeaderSummary and HeaderSummaryText). |
| `HasHeaderSummary` / `HeaderSummaryText` / `IsTagListShown` / `IsTagListOnScreen` / `HeaderCountText` / `HasNoHeaderRows` | - | bool / string | Summary and tag-list display state; count text "N tags" or "m of N tags". |
| `HeaderReader` | - | Func<string, IReadOnlyList<DicomTagRow>> | Replaceable reader (default `DicomFileReader.ReadTags`). |
| `NotifySummaryCopied` | `copied` (bool) | void | Status line text. |
| `ToggleAllTags` (command) | - | void | Flips `ShowAllTags`. |
| `ToggleHeaderGroup` (command) | `item` (HeaderGroupItem?) | void | Collapses/expands a group (ignored while filtering). |
| `ToggleHeaderSequence` (command) | `item` (HeaderTagItem?) | void | Opens/closes a sequence by tag path (ignored while filtering). |
| `RefreshHeader` | - | void | Builds the summary (Header tab only) and, if the tag list is on screen and the file changed, starts a delayed read. |
| `DelayedHeaderAsync` | `path`, `ct` | Task | Waits 150 ms (cancellable) then `LoadHeaderAsync`. |
| `LoadHeaderAsync` | `path` (string?) | Task | Reads the tags on the pool (error row on failure); ignores stale results; stores rows and tag paths and applies the filter. |
| `OnHeaderFilterChanged` / `OnShowAllTagsChanged` | value | void | Raise display flags and refresh. |
| `Matches` (private static) | `r` (DicomTagRow), `f` (string) | bool | Case-insensitive match on tag, name or value. |
| `ApplyHeaderFilter` | - | void | Refills `HeaderRows` with matches and rebuilds items. |
| `RebuildHeaderItems` | - | void | Builds group and tag lines: filtered flat groups, or groups honouring collapsed groups and expanded sequences. |
| `PathOf` / `ComputePaths` | row / rows | string / Dictionary | Tag path of each row (parent tags joined by "/", repeated sequences numbered "#n"). |
| `HeaderViewChanged` | - | void | Called on side-tab change. |
| State properties | - | - | `HeaderRows`, `HeaderItems`, `HeaderFilter`, `ShowAllTags`, `HeaderTask`. |

### DicomViewerViewModel.Host.cs

`ViewModels/DicomViewerViewModel.Host.cs` · 28 lines

Host-controlled layout flags of the viewer (used when the Simulation console carries the ribbon tabs itself).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| State properties | - | - | `IsRibbonHostedOutside` (hides the viewer's ribbon; notifies ShowsRibbon, ShowsSidePanel), `IsSidePanelOpen`, `EmptyPaneText`. |
| `OnEmptyPaneTextChanged` | `value` (string) | void | Copies the text to every pane. |

### DicomViewerViewModel.Panels.cs

`ViewModels/DicomViewerViewModel.Panels.cs` · 266 lines

Ribbon tools, ribbon state, side panel tab/mode handling, pane event wiring and the Profile tab. Declares `ToolOption`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ToolOption` (record) | `Tool`, `Label`, `Tip`, `Icon`, `StartsGroup`, `Shortcut` | - | Tool definition shared by ribbon and context menu; `ToolTipText` adds the shortcut. |
| `ToolOptions` | - | IReadOnlyList<ToolOption> | The 11 tools in order. |
| `RibbonToggleTip` / `OnIsRibbonMinimisedChanged` / `OnSelectedRibbonTabChanged` | - | string / void | Tooltip; choosing a ribbon tab un-minimises the ribbon. |
| `ToggleImageText` / `ToggleRibbon` (commands) | - | void | Flip the flags. |
| `SideTabOrder` / `SelectedSideTabIndex` | - | list / int | Tab order and index mapping. |
| `OnSelectedSideTabChanged` | `value` | void | A hosted viewer redirects Series to Measurements; otherwise raises the index and refreshes the header. |
| `IsSidePanelDocked` / `IsSidePanelExpanded` / `IsSidePanelPoppedOut` / `OnSidePanelModeChanged` | - | bool / void | Mode flags. |
| `ToggleExpandSidePanel` / `PopOutSidePanel` / `DockSidePanel` (commands) | - | void | Change the side-panel mode; pop-out raises `SidePanelWindowRequested`, dock raises `SidePanelWindowCloseRequested`. |
| `SidePanelWindowTitle` | - | string | Title for the side-panel window. |
| `OnSelectedToolOptionChanged` / `OnToolChanged` | value | void | Keep `Tool` and `SelectedToolOption` in sync; a tool change cancels pending shapes in every pane. |
| `Attach` / `Detach` | `pane` | void | Subscribe / unsubscribe the pane's events (including saved-annotation handlers). |
| `OnPanePropertyChanged` | `sender`, `e` | void | For the active pane only: refreshes header, preset state and profile on slice, position, series, window, presets, selected profile or annotation changes. |
| `OnActivePaneSwitched` | - | void | Refreshes header, profile, title and preset state. |
| `DeleteAnnotation` (command) | annotation | void | Remove from the active pane. |
| `RefreshProfile` | - | void | Builds the line-profile chart, axes and summary (FWHM and length) or the placeholder text. |
| State properties | - | - | `SelectedToolOption`, `SelectedRibbonTab`, `IsRibbonMinimised`, `ShowImageText`, `SelectedSideTab`, `SidePanelMode`, `ProfileSeries`, `ProfileXAxes`, `ProfileYAxes`, `ProfileSummary`. |

### DicomViewerViewModel.Presets.cs

`ViewModels/DicomViewerViewModel.Presets.cs` · 115 lines

Ribbon Window group: preset dropdown (built-in presets with keys 1-6 and the account's custom window/level presets), nudge buttons and saving/deleting custom presets. Declares `PresetChoice`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PresetChoice` (record) | `Preset`, `Key`, `IsCurrent` | - | A dropdown row. |
| `CurrentPreset` / `PresetButtonText` | - | WindowPreset? / string | Preset equal to the active pane's window (computed), button text "Presets" / name / "Custom". |
| `BuiltInPresets` / `CustomPresets` / `HasBuiltInPresets` / `HasCustomPresets` / `HasNoPresets` | - | lists / bool | Dropdown rows. |
| `RefreshCurrentPreset` | - | void | Raises current preset/button text; rebuilds rows only when presets or the current one changed. |
| `ActivePaneHasSeries` | - | bool | CanExecute for saving. |
| `NudgeWindow` (command) | `which` (string?) | void | "W-", "W+", "L-", "L+" fine-tune the active pane's window. |
| `SavePreset` (command) | - | void | Saves the active pane's window as a custom preset for the series modality via `WindowPresetManager.Save`; stores any error in `PresetError`, clears the name on success. |
| `DeletePreset` (command) | `preset` | void | Deletes a custom preset via `WindowPresetManager.Delete`. |
| State properties | - | - | `NewPresetName`, `PresetError`. |

### DicomViewerViewModel.Saved.cs

`ViewModels/DicomViewerViewModel.Saved.cs` · 409 lines

Saved image series in the viewer (hosted viewers): opening them, debounced saving of annotations and key images, baselines and comparison, plus host options. Reads/writes via `ImageSeriesManager` (image series, annotations tables). Declares `ViewerHostOptions` and `ViewerChrome`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ViewerHostOptions` (record) | `ReadOnly` (bool), `SaveAnnotations` (bool); init `InPage`, `Chrome` | - | Host behaviour; static `Page` allows everything. |
| `ViewerChrome` (enum) | - | - | Full or Compact. |
| `DicomViewerViewModel(ViewerHostOptions)` ctor | `options` | - | Hosted viewer: sets options, `IsHosted`, Measurements tab. |
| `OpenedBySignedInAccount` | - | bool | True if the current user is the one who opened the viewer; otherwise sets the signed-out message. |
| `Options` / `IsHosted` / `IsReadOnly` / `CanEdit` / `ShowsRibbon` / `ShowsSidePanel` / `CanPopOutSidePanel` / `ShowsPopOut` / `CanSaveAnnotations` | - | bool | Derived host flags. |
| `OpenSavedAsync` | `s` (ImageSeries), `pane` (optional) | Task | Flushes pending saves; sets the host title only when the series loads (on the not-a-series-folder and missing-files returns the pane and title keep what they showed; WP-67 review); a stored folder that is not the series' own (`ImageSeriesManager.SeriesFolder`) shows nothing and sets `NotASeriesFolderMessage` (WP-67); otherwise scans the series folder (file rows outside it count as missing), loads the series with most frames, restores saved annotations, key images and slice map, sets missing-file/shifted-slice status. |
| `OpenSimulatedAsync` | `paths`, `pane` | Task | Read-only hosted only (else InvalidOperationException): scans, keeps temp folders, opens the series with most frames and a "SIMULATED" title. |
| `TitleFor` (private static) | `s` | string | "Make Model (serial) · scan setting", looked up from all units. |
| `AttachSaved` / `DetachSaved` | `pane` | void | Subscribe annotation events for saving. |
| `OnSavedAnnotationChanged` / `OnSavedAnnotationRemoved` | `sender`, `a` | void | Mark the annotation's slice dirty (mirrors ignored). |
| `WatchLabel` / `OnAnnotationLabelChanged` | annotation | void | Mark a slice dirty when a label is edited. |
| `MarkDirty` | `pane`, `slice` | void | Records a dirty slice and restarts the 500 ms debounce (refused with a status when slices are shifted). |
| `SaveAfterDelayAsync` | `ct` | Task | Waits then flushes. |
| `FlushAnnotations` (public) | - | void | Saves every dirty slice now. |
| `SaveSlice` | `pane`, `slice` | void | Writes the slice's measurements through `ImageSeriesManager.SaveAnnotations` (never its key image: the pane's copy may be stale, A04-23), if the opening account is still signed in and slices are not shifted; errors go through `TryWrite`. |
| `TryWrite` (private) | `write`, `statusPrefix`, `logMessage` | bool | Runs one image-series write; InvalidOperation/Unauthorized/Sqlite errors go to the status line and log and return false. |
| `MarkAsKeyImage` (command) | - | void | Toggles the key image on the current slice (blocked for signed sessions): flushes pending measurements, writes through `ImageSeriesManager.SetKeyImage`, and updates the pane's copy only when the write succeeded. |
| `MarkAsBaseline` (command) | - | void | Sets the saved test series as baseline for its scan setting. |
| `CompareWithBaseline` (command) | - | Task | Opens the baseline beside the current series, forcing 2 panes and slice sync. |
| State properties | - | - | `HostTitle`, `AnnotationSaveTask`, `AnnotationSaveDelay` (static), consts `MissingFilesMessage`, `NotASeriesFolderMessage`, `ShiftedSlicesMessage`, `SignedOutMessage`, `NoSimulatedImagesMessage`. |

### DicomViewerViewModel.Sync.cs

`ViewModels/DicomViewerViewModel.Sync.cs` · 237 lines

Pane layouts (1, 2, 4), cross-pane synchronisation of slice, window, pan and zoom, mirrored ROIs between panes and PNG export.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PaneColumns` / `IsLayout1` / `IsLayout2` / `IsLayout4` | - | int / bool | Layout helpers. |
| `OnLayoutChanged` | `value` (int) | void | Adds or removes (and disposes) panes to match 1, 2 or 4, flushing annotations first when shrinking; fixes the active pane. |
| `SetLayout` (command) | `value` (string) | void | Parses the invariant integer and sets `Layout`. |
| `OnPaneViewChanged` | `sender`, `kind` (ViewChangeKind) | void | Re-entrancy guarded: copies slice (by patient position when available, else by offset), window, pan, zoom to the other panes according to the sync flags. |
| `OnAnnotationCompleted` | `sender`, `a` | void | Switches the side tab (Profile or Measurements) and creates mirrored ROIs in other panes when slices are synced. |
| `OnPaneFrameChanged` | `sender`, `e` | void | Refreshes the delta of mirrors when a pane's slice arrives. |
| `OnAnnotationMoved` | `sender`, `a` | void | Moves mirrors of a moved original, or refreshes the delta when a mirror is moved. |
| `OnAnnotationRemoved` | `sender`, `a` | void | Removes the mirrors of a removed original. |
| `MapPoints` (private static) | `source`, `target`, `a` | IEnumerable<PixelPoint> | Maps points through patient coordinates, same pixels when geometry is missing. |
| `UpdateMirror` (private static) | `original`, `target`, `mirror` | void | Remeasures the mirror and appends the difference of means. |
| `BuildPng` | - | byte[]? | Renders the active pane's slice with annotations and corner text at scale 2. |
| `ExportImageText` (internal) | - | ImageTextContent | Active pane image text without the zoom line. |
| `SuggestedPngName` | - | string | "Modality_Description_slice.png" with invalid characters replaced. |
| `ExportPng` (command) | - | Task | Save dialog via `ExportService.SaveAsync`; IO errors go to the status line. |
| State properties | - | - | `Layout`, `SyncSlices` (default true), `SyncWindow`, `SyncZoom`. |

### DocumentViewerViewModel.cs

`ViewModels/DocumentViewerViewModel.cs` · 312 lines

Dialog view model that shows a resource or report file: PDF (one page at a time, rendered off the UI thread by `PdfRenderer`), Word (.docx via `DocxReader`), image, plain text (cut off at 2 MB), or a message for unsupported types with "Open in app". It may own a temporary file (a generated report preview) and deletes it on dispose. Implements IDisposable; the dialog's creator disposes it. A render version number discards stale page renders.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DocumentViewerViewModel` (class) | `dialog` (DialogManager), `title` (string), `filePath` (string), `ownsTemporaryFile` (bool, default false) | - | Stores the inputs and the `DocumentKind` from the extension. |
| `FileName` / `KindText` / `Subtitle` / `IsPdf` / `IsWord` / `IsImage` / `IsText` | - | string / bool | Display helpers. |
| `HasMessage` / `ShowContent` / `HasPages` / `PageText` / `CanGoBack` / `CanGoForward` | - | bool / string | Derived UI state ("Page n of N"). |
| `PreviousPage` / `NextPage` (commands) | - | Task | `GoToPage(PageNumber -/+ 1)`. |
| `GoToPage` | `number` (int) | Task | Ignored without a PDF or out of range; sets the page and renders it. |
| `PageStepForWheel` | `wheelDelta`, `offset`, `extent`, `viewport` (double) | int | +1 when scrolling down past the end of a page, -1 when scrolling up above the top, else 0 (also at first/last page). |
| `ZoomText` / `ZoomTransform` | - | string / ITransform | "n %" and a new `ScaleTransform` per read. |
| `ZoomIn` / `ZoomOut` / `ResetZoom` (commands) | - | void | Zoom by 25 within 25-300, or 100. |
| `LoadAsync` | - | Task | Starts `LoadCoreAsync` and stores it in `LoadTask`. |
| `LoadCoreAsync` | - | Task | Does nothing if disposed; shows a message for a missing or unsupported file; otherwise sets `IsLoading` and, by kind, opens the PDF on the pool (releasing it if closed meanwhile) and renders page 1, reads the docx, decodes the image, or reads the text; errors are logged and shown as a message with the exception text; finally clears loading and deletes the temp file if disposed. |
| `RenderPdfPage` | - | Task | Renders the current page on the pool, drops the result if a newer page was requested or the VM was disposed, swaps `Picture` and disposes the old bitmap; errors become a message. |
| `ToBitmap` (internal static) | `page` (RenderedPage) | Bitmap | Opaque BGRA bitmap from the page bytes through a pinned handle (also used by `DrawingImportViewModel`). |
| `ReadText` (internal static) | `path` (string) | (string Text, bool Truncated) | Reads up to 2 MB as UTF-8 (BOM detection). |
| `OpenExternally` (command) | `anchor` (Control?) | Task | Opens the file in the default application (only types in `AttachableFileTypes`); if it is not allowed or fails, sets the message when none is set and `CanShowInFolder`. |
| `CanShowInFolder`, `ShowInFolder` (command) | `anchor` (Control?) | bool, Task | Shows the "Show in folder" button in the message panel after a failed open; the command reveals the file in its folder. |
| `Close` (command) | - | void | Closes the dialog. |
| `Dispose` | - | void | Once: bumps the render version, disposes the PDF and picture, deletes an owned temp file unless a load is still running (the load deletes it then). |
| `DeleteTemporaryFile` (private) | - | void | Deletes the owned temp file; IO errors are logged. |
| State properties | - | - | `Title`, `FilePath`, `Kind`, `IsLoading`, `Message`, `Picture`, `WordDocument`, `Text`, `TextTruncated`, `PageNumber`, `PageCount`, `Zoom`, `LoadTask`, consts `MaxTextBytes`, `MinZoom`, `MaxZoom`. |

### DosimetryViewModels.cs

`ViewModels/DosimetryViewModels.cs` · 474 lines

The Dosimetry page (patient dose estimates for radiography, fluoroscopy, CT and fetal dose, filed by site) and its report editor. Declares `DosimetryViewModel` (page, grouped grid by exam type, site selector, text filter, add/edit/delete, PDF export), `DoseFieldViewModel`, `DoseUnitChoice` and `DoseReportEditorViewModel` (worksheet with live calculation). Reads go through `Loading.Run` (`EquipmentManager.GetSites/GetUnits`, `DoseReports.ForSites`), writes through `Try`/`Attempt` (`DoseReports.Save/Delete`). Editing needs `HomeViewModel.CanOpenPhysicistApplications`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DosimetryViewModel()` ctor | - | - | Registers the editor dialog, builds the grouped grid (MRN, Patient, Result, Physicist), hooks selection and item-count changes, loads the sites (selecting the first). |
| `CanEdit` / `HasSite` / `HasNoItems` / `NoMatches` / `IsFiltering` / `HasSelected` / `SelectedHeading` | - | bool / string | Derived state. |
| `OnSelectedSiteChanged` | `value` | void | Calls `Refresh`. |
| `ClearFilter` (command) | - | void | Clears the filter text. |
| `OnFilterTextChanged` | `value` | void | `ApplyFilter`. |
| `Refresh` (command, public) | - | void | When the site changed clears reports/selection; with no site shows "Choose a site"; else `Loading.Run("the dose reports")` of the site's units and `DoseReports.ForSites`; fills `Items`, summary, filter, and reselects the previous report. |
| `ReportsLoaded` (private) | - | bool | Setter re-evaluates `NewCommand`. |
| `CanNew` | - | bool | Can edit, site chosen and reports loaded. |
| `ApplyFilter` | - | void | Filters by MRN, name or exam type, regroups by exam type (date text as row text), expands, restores selection, sets "n shown". |
| `Matches` / `Select` | row / filter | bool / void | Filter match; select a report in the grid. |
| `New` / `Edit` (commands) | - | void | Open the editor for a new or the selected report (physicist applications only). |
| `Open` | `existing` (DoseReport?) | void | Shows `DoseReportEditorViewModel` for the site; on success refreshes, selects the saved report and toasts. |
| `Delete` (command) | - | void | Confirm dialog; `Try(DoseReports.Delete(id))` then refresh. |
| `ExportPdf` (command) | `anchor` (Control?) | Task | Exports the selected report; the toast style follows the success flag `ExportDoseReport` passes. |
| `ExportDoseReport` (internal static) | `anchor` (Control?), `d` (DoseReportDisplay), `notify` (Action<string, bool> message, success) | Task | Save-file dialog; PDF built on the pool with the practice letterhead; notifies (success true for the saved message, false for the failure) "Report saved to ..." or "Could not export the report: ..." (also used by `ClientReportViewerViewModel`). |
| State properties | - | - | `Dialog`, `Toast`, `Sites`, `Items`, `Groups`, `Source`, `SelectedSite`, `FilterText`, `Selected`, `ShownText`, `Summary`. |
| `DoseFieldViewModel` (class) | `field` (DoseField), `value` (string?), `changed` (Action) | - | One worksheet input; label gets " *" when required; `OnValueChanged` calls `changed`. Properties: `Field`, `Label`, `Unit`, `Hint`, `HasHint`, `Value`. |
| `DoseUnitChoice` (class) | `unit` (Units), `selected` (bool) | - | Tickable unit; `Label` "unit label · modality", `Detail` serial and room, `IsSelected`. |
| `DoseReportEditorViewModel` (class) | `dialog`, `site` (Sites), `siteUnits` (IReadOnlyList<Units>), `existing` (DoseReport?) | - | Loads patient, exam, physicist, notes, saved inputs and ticked units, then builds the worksheet fields. |
| `OnExamTypeChanged` | `value` | void | Reloads the available methods and selects the first. |
| `OnMethodChanged` | `value` | void | `BuildFields`. |
| `OnPatientMrnChanged` / `OnPatientDobChanged` / `OnExamDateChanged` | value | void | Clear that field's error message. |
| `BuildFields` | - | void | Keeps typed values by field key, rebuilds `Fields` for exam type and method, recalculates. |
| `CurrentInputs` | - | Dictionary<string,string?> | Non-blank trimmed field values. |
| `Recalculate` | - | void | `DoseWorksheet.Calculate`, updates steps, result lines (`DoseWorksheet.ResultLines`, so an out-of-range SSDE shows its flag, A04-06) and problem. |
| `Save` (command) | - | void | Requires an exam date and a complete calculation; builds the `DoseReport`; `DoseReports.Problem` validation maps to per-field errors; `Attempt(DoseReports.Save)`; closes with success and `SavedId`. |
| `Cancel` (command) | - | void | Closes the dialog. |
| State properties | - | - | `Site`, `DialogTitle`, `ExamTypes`, `Units`, `HasNoUnits`, `PatientMrn`, `PatientName`, `PatientDob`, `ExamDate`, `Physicist`, `Notes`, `ExamType`, `Methods`, `Method`, `Fields`, `Steps`, `ResultLines`, `Problem`, `HasProblem`, `ValidationMessage`, `HasValidationMessage`, `PatientMrnError`, `PatientDobError`, `ExamDateError`, `SavedId`, `Calculation`. |

### DrawingImportViewModel.cs

`ViewModels/DrawingImportViewModel.cs` · 182 lines

Child view model of the shielding design editor for the floorplan drawing import: Set Scale (two measured points plus the real distance) and importing a page of a PDF drawing as the underlay. It holds no reference to the editor: everything arrives as delegates, and `Changed` tells the editor to redraw.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DrawingImportViewModel` (class) | `isReadOnly` (Func<bool>), `underlayWidth` (Func<double>), `rescale` (Action<double>), `showPage` (Action<Bitmap>), `setTool` (Action<FloorplanTool>), `showError` (Action<string>) | - | Stores the delegates. |
| `Changed` | - | event EventHandler | Raised after a rescale or a different PDF page is shown. |
| `HasScaleMessage` / `IsScaleMeasured` / `MeasuredScaleDisplay` / `ScalePreviewDisplay` | - | bool / string | Set Scale display: measured length ("0.00 m on the drawing") and a preview "x factor, drawing becomes N m wide" from `LengthParser.ParseMetres`. |
| `ApplyScale` (command) | - | void | Unless read-only or unmeasured: parses the real distance (message on failure), calls `rescale(real / measured)`, clears the scale fields, selects the Select tool and raises `Changed`. |
| `CancelScale` (public command) | - | void | Clears the scale fields and selects the Select tool. |
| `HasPdfPages` / `PdfPageDisplay` | - | bool / string | Page stepper state ("Page n of N"). |
| `ImportFloorplanPdf` (command) | `anchor` (Control?) | Task | PDF picker then `LoadPdfDrawingAsync`. |
| `LoadPdfDrawingAsync` | `pdf` (byte[]) | Task<bool> | Counts pages on the pool (fixed error text on failure or zero pages), keeps the bytes, shows page 1 and switches to the Set Scale tool. |
| `NextPdfPage` / `PreviousPdfPage` (commands) | - | Task | Show the next/previous page. |
| `ShowPdfPageAsync` | `number` (int) | Task<bool> | Renders the page on the pool and hands the bitmap to `showPage`; updates the page number and raises `Changed`; failure shows a fixed sentence. |
| `ForgetPdfDrawing` | - | void | Forgets the PDF bytes and page counts. |
| State properties | - | - | `MeasuredScaleLength`, `ScaleRealDistanceText`, `ScaleMessage`, `PdfPageCount`, `PdfPageNumber`. |

### EquipmentManagerViewModel.cs

`ViewModels/EquipmentManagerViewModel.cs` · 558 lines

Core of the Equipment Manager page view model (partial, PageViewModel). The page has a site picker (cards plus a hidden grouped grid used for selection), a site band and units grid (grouped by modality) and a unit workspace of tabs. The Client Report Viewer subclasses it read-only (`IsReadOnly`, `VisibleSiteIds`, tab-index overrides, `OnSiteSelected`, `OnLoaded`). Creates the child tab view models (testing, images, reports, service log, components, tasks, designs) with the dialog manager, read-only flag and toast callback; none holds a reference back. `LoadSource` reads visible sites and units through `Loading.Run` and rebuilds the grids wholesale (`ShowLoaded`).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `EquipmentManagerViewModel()` ctor | - | - | Registers the page's dialogs, creates the toast manager and child view models, wires `Testing.Changed` to status refresh, visit continuation and image refresh, shows an empty page and starts `LoadSource`. |
| `Toasts` (override) | - | ToastManager | The page's toast manager. |
| `IsReadOnly` (virtual) / `CanEdit` | - | bool | False here; true in the Client Report Viewer. |
| `VisibleSiteIds` (virtual) | - | IReadOnlySet<int>? | Sites this page may show (null = all). |
| `IsVisible` (private) | `siteId` (int?) | bool | Whether a site id is permitted. |
| `SiteList` / `SiteGroups` / `UnitGroups` / `UnitList` / `SiteCards` | - | collections | Site and unit lists and grouped rows (replaced on every load). |
| `HasSites` / `HasNoSites` / `SiteHasNoUnits` / `NoSitesMatch` / `NoUnitsMatch` / `SiteImageExists` / `UnitImageExists` / `IsSiteOpen` | - | bool | Derived state for empty/no-match states. |
| `SiteFilterString` / `UnitFilterString` (properties) | `value` (string) | string | Setters store the text, update filter flags, rebuild site groups / apply the unit filter. |
| `SiteMatchesFilter` / `UnitMatchesFilter` / `Matches` | - | bool | Case-insensitive contains over name, shortcode, facility, state / modality, make, model, serial, local id, room. |
| `SelectedSite` / `SelectedSiteId` (private) | - | Sites? / int? | From the site grid's selection. |
| `UnitLabel` (private static) | `u` (Units) | string | "Make Model". |
| `RebuildSiteGroups` | - | void | `Picker.Rebuild(SiteList, SiteMatchesText)` (cards, states, summary, photos; returns the sites shown), then the grouped rows (state, facility, site) for them while `_rebuilding`, keeps the selection, and updates the selected site if it disappeared. |
| `SelectSite` / `SelectUnit` | `siteId` / `unitId` (int?) | bool | Select by id in the grouped rows. |
| `ApplyUnitFilter` | - | void | Shows only the selected site's units matching the filter, grouped by normalised modality; keeps selection. |
| `OpenSelectedSite` / `ShowSitePicker` (commands) | - | void | Leave/enter the picker. |
| `SwitcherSite` | `value` (Sites?) | Sites? | Choosing another site reveals it. |
| `ClearFilter` / `ClearSiteFilter` / `ClearUnitFilter` (commands) | - | void | Clear filter text and state. |
| `AddNewSite` / `EditSelectedSite` (commands) | - | void | Site editor dialog (blocked read-only); success refreshes sites and toasts. |
| `DeleteSelectedSite` (command) | - | void | Confirm; `Try(EquipmentManager.DeleteSite)` (refuses a site with units or dose reports); removes it from the list on success. |
| `LoadSource` (public command) | - | void | `Loading.Run("the sites and units")` filtering by `VisibleSiteIds`; apply = `ShowLoaded` then `LoadDueIntervals`. |
| `ShowLoaded` | `visible`, `sites`, `units` | void | Replaces the lists, builds new grid sources (site columns: Name, Shortcode, Address, Units; unit columns: Unit, Serial, Room, Status), clears selections and filters, rebuilds groups, updates site/unit selection and calls `OnLoaded`. |
| `SiteAddressLine` / `StretchedGrouped` (private static) | site / rows, header, width | string / HierarchicalTreeDataGridSource | Address text; grouped grid whose first column has a given width. |
| `OnLoaded` / `OnSiteSelected` (virtual) | - | void | Hooks for the Client Report Viewer. |
| `UpdateSelectedSite` | - | void | Sets site band texts, address, contacts, photo, re-filters units keeping the selected unit when it is one of this site's (a saved unit or site, A17-21; a re-read unit is shown again through `UpdateSelectedUnit`), counts units per modality (14 count properties) and calls `OnSiteSelected`. |
| `ShowSitePhotoAsync` | `path` (string?) | Task | Loads the photo at 960 px through `PhotoLoader` (decoded in the background); the latest selection wins and cancels the earlier decode. |
| `Reveal` | `siteId` (int?), `unitId` (int?), `unitTab` (int?) | void | Clears filters, selects the site (opening it), optionally a unit and a unit tab (used by search and visits). |
| State properties | - | - | `Dialog`, `Toast`, `Source`, `SourceUnit`, `FacilitySelected`, `UnitSelected`, `IsFiltering`, `IsUnitFiltering`, `IsSitePickerOpen`, `SiteName`, `Shortcode`, `ParentFacility`, `SiteOwner`, `SiteAddress`, `TestStatus`, `SitePhoto`, `UnitPhoto`, and per-modality counts (`CTCount`, `MRICount`, `UltrasoundCount`, `XRayRoomCount`, `XRayPortableCount`, `FluoroRoomCount`, `FluoroCArmCount`, `FluoroMiniCArmCount`, `FluoroCathLabCount`, `MammoRoomCount`, `MammoStereotacticCount`, `MammoMonitorCount`, `NMGammaCameraCount`, `NMPETCount`, `TotalUnitCount`). |

### EquipmentManagerViewModel.ReportsAndDesigns.cs

`ViewModels/EquipmentManagerViewModel.ReportsAndDesigns.cs` · 147 lines

The unit workspace's Reports, Shielding Designs, Service Log, Components and Tasks tabs and the unit add/edit/delete commands.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReportsTab`, `DesignsTab`, `ServiceLogTab`, `Components`, `TasksTab` | - | child view models | The tab view models. |
| `ComponentsTabIndex` / `TasksTabIndex` / `ReportsTabIndex` / `ServiceLogTabIndex` / `DesignsTabIndex` (virtual) | - | int | Tab positions (7, 8, 4, 6, -1); -1 means none. |
| `VisibleSelectedSite` | - | Sites? | The selected site if visible. |
| `ShowReportsAndDesigns` | `unit` (Units?) | void | For each tab: loads it if it is the shown tab, else only tells it the unit (lazy load later). |
| `SelectedUnitItem` | - | Units? | Selected unit of the grid. |
| `AddNewUnit` / `EditSelectedUnit` (commands) | - | void | Open the unit editor (blocked read-only). |
| `OpenUnitEditor` | `site`, `unit` (Units?) | void | Dialog; success refreshes units and toasts. |
| `DeleteSelectedUnit` (command) | - | void | Confirm; `Try(EquipmentManager.DeleteUnit)` (refused for units with signed tests); refreshes. |
| `RefreshSites` | - | void | Reads sites, replaces the visible ones, rebuilds groups and updates the selected site. |
| `RefreshUnits` | - | void | Reads units, replaces the visible ones, rebuilds groups and updates the selected site. |

### EquipmentManagerViewModel.SiteCards.cs

`ViewModels/EquipmentManagerViewModel.SiteCards.cs` · 206 lines

The site picker's cards (through `SitePickerCards`; this page builds the card with its overdue chip), the unit status column and the site band's address and contact.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Picker` (private) | - | SitePickerCards | Lazily created with `BuildCard` and `OnSitePickerChanged`. |
| `SiteCards` / `SiteStates` / `SelectedSiteState` / `SiteSummaryText` | - | collection / list / string? / string | Forward to `Picker` (names kept for the view and the tests); setting `SelectedSiteState` rebuilds the site groups when it changed. |
| `OnSitePickerChanged` | `property` (string) | void | Raises the page's name for the picker's `States`, `SummaryText`, `SelectedState`; for the state also re-sets `IsFiltering` and raises `NoSitesMatch` (a state dropped on reload included). |
| `HasSiteFilter` / `SiteMatchesText` / `SiteIsShown` (private) | site | bool | Filter active; text test; text and state test. |
| `OpenSite` (command) | `card` (SiteCard?) | void | Selects the site and leaves the picker. |
| `FullAddress` (internal static) | `s` (Sites) | string | One-line address. |
| `BuildCard` | `s` (Sites), `photo` (IImage?) | SiteCard | Card with unit count and an overdue/up-to-date chip from `TestSchedule.Evaluate` for each unit, and the photo the picker passes. |
| `LoadDueIntervals` | - | void | `Loading.Run("the test intervals")`; then rebuilds groups, unit filter and selected unit status. |
| `UnitStatusCell` / `UnitStatusText` / `UnitStatusClass` | unit / due | Control / string | Status badge of a unit in the grid. |
| `RaiseSelectedUnitStatus` / `OnSelectedUnitStatusTextChanged` / `OnSelectedUnitStatusClassChanged` | - | void | Raise pass/warning/fail/neutral flags. |
| `UpdateSelectedUnitStatus` | `unit` (Units?) | void | Sets the status text and class of the selected unit from the intervals. |
| `SelectedUnitContext` / `OnSelectedUnitChanged` | - | string? / void | "modality · site" header line. |
| `UpdateBandContact` | - | void | Sets band contact, tooltip and phone from the primary contact. |
| State properties | - | - | `IsSelectedUnitPass/Warning/Fail/Neutral`, `SelectedUnitStatusText`, `SelectedUnitStatusClass`, `BandAddress`, `BandContact`, `BandContactTip`, `BandPhone`. |

### EquipmentManagerViewModel.SiteTools.cs

`ViewModels/EquipmentManagerViewModel.SiteTools.cs` · 153 lines

Site points of contact, CSV exports and the site-visit plan loop.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Contacts` / `PrimaryContact` / `HasContact` / `HasNoContact` / `OtherContactsText` | - | collection / bool / string | Contacts of the selected site (primary first). |
| `LoadContacts` | `site` (Sites?) | void | Clears contacts when the site changed; `Loading.Run("the site's contacts")` of `SiteContacts.ForSite`. |
| `ShowContacts` | - | void | Sets the primary contact (flagged or first), "+N more" text, and band contact. |
| `ManageContacts` (command) | - | void | Opens `SiteContactsViewModel` (read-only for clients); reloads contacts on success. |
| `ExportUnitsCsv` / `ExportResultsCsv` (commands) | `anchor` (Control?) | Task | CSV of the site's units / all completed results for the site or the selected unit. |
| `ExportCsv` | `anchor`, `title`, `fileName`, `build` (Func<string>) | Task | `TryAsync` save dialog; builds the bytes with a UTF-8 BOM on the pool. |
| `PlanSiteVisit` (command) | - | void | Opens today's visit plan (blocked read-only). `_visitSiteId` is set only when the plan starts a test and cleared when a plan is shown or the started test is cancelled (`Testing.EditorCancelled`), so a plan closed without a test stays closed (A17-20). |
| `ShowVisit` | `site` | void | Dialog with `SiteVisitViewModel`; picking a unit reveals it on its Test Results tab and starts a new test. |
| `ContinueVisit` | - | void | After a testing change of the visit site (selected site): once per started test, reports completion if no units remain due, else re-posts the plan dialog at background priority. |

### EquipmentManagerViewModel.UnitSelection.cs

`ViewModels/EquipmentManagerViewModel.UnitSelection.cs` · 151 lines

Unit selection, unit tabs and the unit workspace header state.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Testing` / `Images` | - | child view models | Testing/Performance/Reference tabs and the Images tab. |
| `SelectedUnitTabIndex` + `OnSelectedUnitTabIndexChanged` | `value` | int / void | Sets the active testing tab and lazily loads the shown Reports/Designs/Service Log/Components/Tasks tab. |
| `SelectedUnit` | - | SelectedUnitDetails? | Details tab record for the selected unit. |
| `RefreshSelectedUnitStatus` | - | void | After a test saves: `Loading.Run("the unit's last test")` of `EquipmentManager.GetUnit`; updates last tested, status and header chips of the unit still selected. |
| `UpdateSelectedUnitDue` | `unit` (Units?) | void | Clears another unit's due text; `Loading.Run("the test schedule")` of intervals; sets interval and next-due text. |
| `ShowSiteSummary` (command) | - | void | Opens `SiteSummaryViewModel` for the site's units. |
| `UpdateSelectedUnit` | - | void | Updates selection state, details, due text, status, photo and hands the unit to Reports/Designs/Service Log/Components/Tasks/Testing/Images. |
| `ShowUnitPhotoAsync` | `path` | Task | Loads the unit photo (960 px, decoded in the background); the latest selection wins and cancels the earlier decode. |

### ExistingFileChoice.cs

`ViewModels/ExistingFileChoice.cs` · 9 lines

Enum `ExistingFileChoice` with members ReplaceAll, KeepBoth, Cancel: the answer to the existing files prompt of a CSV folder export.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ExistingFileChoice` (enum) | - | - | ReplaceAll, KeepBoth, Cancel. |

### ExistingFilesViewModel.cs

`ViewModels/ExistingFilesViewModel.cs` · 49 lines

View model of the "files already exist" prompt shown by the testing dialog's CSV page export: lists the names and offers Replace All, Keep Both or Cancel. The choice is reported once through a callback.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ExistingFilesViewModel` (class) | `existingNames` (IReadOnlyList<string>), `chosen` (Action<ExistingFileChoice>) | - | Stores the names and callback. State: `Prompt`, `FileNames`, `Result`. |
| `Choose` (private) | `choice` | void | Ignores a second choice; sets `Result` and invokes the callback. |
| `ReplaceAll` / `KeepBoth` / `Cancel` (commands) | - | void | Choose the matching option. |

### FollowUpViewModels.cs

`ViewModels/FollowUpViewModels.cs` · 274 lines

Follow-ups page (physicist applications) and the Admin audit-trail dialog. `IssueRow` wraps a `TestIssue` with its unit, site name and linked artifact count and exposes display strings and badge classes. `FollowUpsViewModel` (partial; the artifact-link half is in `FollowUpViewModels.Images.cs`) loads open (optionally resolved) follow-ups through `Loading.Run`, groups them site > severity in a `HierarchicalTreeDataGridSource`, filters by text, and lets a user with physicist access edit severity / responsible / notified date and resolve with a resolution text (table `TestIssues` via `TestIssues.Update/Resolve`). `AuditLogViewModel` reads the latest 2000 `AuditTrail` entries synchronously and filters them by AND-ed words.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `IssueRow` (class) | `issue` (TestIssue), `unit` (Units?), `siteName` (string?), `artifactCount` (int) | - | Display wrapper of one follow-up for the grid. |
| `IssueRow.UnitText` | - | string | "(deleted unit)" when the unit is gone, otherwise `ExportService.UnitLabel(unit) · Modality`. |
| `IssueRow.Opened` / `Notified` | - | string | Opened date converted to local time as ISO day; notified date as ISO day or an em dash. |
| `IssueRow.IsCritical` / `IsMajor` / `IsMinor` / `SeverityBadgeClass` | - | bool / string | Severity flags (minor = neither) and badge class Fail / Warning / Neutral. |
| `IssueRow.Status` / `StatusBadgeClass` | - | string | "Open", "Open · retested" (retest session linked) or "Resolved"; badge Neutral for open, Pass for resolved. |
| `IssueRow.DaysOpen` | - | int | Whole days from OpenedDate to ResolvedDate (or UtcNow), truncated. |
| `FollowUpsViewModel()` | - | - | Creates a `ToastManager`, builds the grouped grid source (columns: Site/severity/unit, Failed test, Opened, Days, Site told, Responsible, Status badge, Images), hooks `RowSelection.SelectionChanged` to set `Selected`, then calls `Refresh()`. |
| `FollowUpsViewModel.Toasts` | - | ToastManager? | Override giving `PageViewModel` the page's toast manager. |
| State properties | - | - | `Toast`, `FilterText` (-> IsFiltering), `ShowResolved`, `Summary`, `Selected` (-> HasSelected, CanChange), `Severity`, `Responsible`, `NotifiedDate`, `Resolution`, `ValidationMessage` (-> HasValidationMessage); `Items`, `Groups`, `Source`, `Severities`, `CanEdit`, `HasNoItems`, `NoMatches` are derived/read-only. |
| `FollowUpsViewModel.OnFilterTextChanged` | `value` (string) | void | Re-applies the filter. |
| `FollowUpsViewModel.OnShowResolvedChanged` | `value` (bool) | void | Calls `Refresh()` (re-reads with or without resolved issues). |
| `FollowUpsViewModel.OnSelectedChanged` | `value` (IssueRow?) | void | Clears the validation message, copies the issue's severity (default Major), responsible, notified date and resolution into the edit fields, then `LoadArtifacts()`. |
| `FollowUpsViewModel.ClearFilter` (command) | - | void | Sets `FilterText` to empty. |
| `FollowUpsViewModel.Refresh` (command, public) | - | void | `Loading.Run("the follow-ups")`: reads units, sites, issues (`TestIssues.Get(includeResolved)`) and per-issue artifact counts; apply builds `IssueRow`s, stores `_all`, builds the open / critical / not-yet-reported summary and calls `ApplyFilter(keep)` with the previously selected issue id. |
| `FollowUpsViewModel.ApplyFilter()` / `ApplyFilter(int? keep)` | `keep` (int?) - issue id to reselect | void | Filters `_all` into `Items` (`ReplaceAll`), rebuilds `Groups` (site, then severity ordered Critical > Major > Minor), expands all, clears selection and reselects the kept issue via `GroupedRows.Select` (falls back to a direct `Items` lookup); raises HasNoItems / NoMatches. The parameterless form (the filter box) also puts back the unsaved Severity, Responsible, NotifiedDate and Resolution of a kept selection. |
| `FollowUpsViewModel.Matches` | `row` (IssueRow), `text` (string) | bool | Case-insensitive substring match (`ContainsText`) on site, unit text, test name, responsible and severity. |
| `FollowUpsViewModel.SaveDetails` (command) | - | void | When `CanChange`, `Attempt`s `TestIssues.Update(id, Severity, Responsible, notified)`; on success toasts "Follow-up saved" and refreshes; failure message goes to `ValidationMessage`. |
| `FollowUpsViewModel.NotifiedToday` (command) | - | void | Sets `NotifiedDate = DateTime.Today` and calls `SaveDetails`. |
| `FollowUpsViewModel.Resolve` (command) | - | void | Requires a non-blank `Resolution` (else a validation message); in one `Attempt` calls `TestIssues.Update` then `TestIssues.Resolve(id, Resolution, UtcNow)`; toasts and refreshes. |
| `AuditLogViewModel(dialog)` | `dialog` (DialogManager) | - | Loads `AuditTrail.Recent(2000)` inside `Attempt` (message on failure) and applies the empty filter. |
| `AuditLogViewModel` state | - | - | `Entries`, `HasNoEntries`, `FilterText`, `Message`, `CountText` ("n of the latest m changes"). |
| `AuditLogViewModel.OnFilterTextChanged` | `value` (string?) | void | Re-applies the filter. |
| `AuditLogViewModel.ApplyFilter` | - | void | Splits the filter on spaces; keeps entries whose "user entity id action field old new" text contains every word (ordinal ignore-case); raises CountText and HasNoEntries. |
| `AuditLogViewModel.Close` (command) | - | void | `_dialog.Close(this)`. |

### FollowUpViewModels.Images.cs

`ViewModels/FollowUpViewModels.Images.cs` · 101 lines

Partial of `FollowUpsViewModel`: artifact image series linked to a selected follow-up (test issue). Reads `ImageSeriesManager` (image series linked by TestIssueID).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LinkedArtifacts` / `ArtifactCandidates` / `SelectedArtifactCandidate` | - | collections / ImageSeries? | Records linked to the follow-up and the unit's unlinked artifact records. |
| `HasLinkedArtifacts` / `HasArtifactCandidates` / `CanLinkArtifact` | - | bool | Derived state. |
| `ArtifactCounts` (private static) | `unitIds` (IEnumerable<int>) | Dictionary<int,int> | One read of every given unit's visible series (`ImageSeriesManager.ForUnitsWithoutFileCheck`, no missing-files probe; WP-23, A17-23) and counts those with a TestIssueId, per issue. |
| `LoadArtifacts` | - | void | Clears lists when another follow-up is selected; `Loading.Run("the artifact records")` for linked and candidate records. |
| `RaiseArtifactStates` | - | void | Raise the three derived flags. |
| `LinkArtifact` / `UnlinkArtifact` (commands) | `series` (ImageSeries?) | void | `Try(ImageSeriesManager.LinkIssue(...))` (audited) then `Refresh()`. |
| `OpenArtifact` (command) | `series` | Task | Opens the series in a viewer window. |

### GridColumns.cs

`ViewModels/GridColumns.cs` · 84 lines

Static extension helpers that build TreeDataGrid columns for list pages: plain read-only sortable text columns for flat and hierarchical sources, and the grouped-list grid (a first column showing group headers / item labels with an expander, plus item text and template columns that are empty on header rows). Used by FollowUps, QC grid, Resources and other grouped pages.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `GridColumns` (static class) | - | - | Holder of the column helpers. |
| `GridColumns.WithReadOnlyText<T,TValue>(FlatTreeDataGridSource)` | `source`, `header` (string), `value` (Expression<Func<T,TValue?>>) | the same source | Adds a text column that is resizable, read-only and sortable; the expression must be plain property access. |
| `GridColumns.WithReadOnlyText<T,TValue>(HierarchicalTreeDataGridSource)` | same for a hierarchical source | the same source | Identical column for a hierarchical grid. |
| `GridColumns.Grouped<T>` | `rows` (IEnumerable<GroupRow<T>>), `header` (string) | HierarchicalTreeDataGridSource<GroupRow<T>> | Creates a source whose expander column renders `GroupHeaderCell` from `Label`/`IsHeader`, sorts by Label case-insensitively (current culture), children from `row.Children`. |
| `GridColumns.WithItemText<T,TValue>` | `source`, `header`, `value` (Func<T,TValue?>) | source | Read-only sortable text column using `row.Get(value)` (null on header rows). |
| `GridColumns.WithItemTemplate<T>` | `source`, `header`, `cell` (Func<T,Control>), `sortText` (Func<T,string?>?) | source | Adds a template column rendering `cell(item)` (an empty `TextBlock` on header rows); sortable only when `sortText` is given (culture-insensitive string compare of that text). Local `Compare` does the comparison. |

### GroupedRows.cs

`ViewModels/GroupedRows.cs` · 130 lines

Data structure and helpers behind every grouped list: `GroupRow<T>` is either a header (children) or an item row; `GroupedRows` builds one or two levels of groups, enumerates items, finds an item's `IndexPath` and selects it in a `HierarchicalTreeDataGridSource`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `GroupRow<T>` (class) | - | - | Tree row: `Item` (null for a header), `Children`, `IsHeader`. |
| `GroupRow(T item, string label)` | `item`, `label` (first-column text) | - | Item row. |
| `GroupRow(string header, IEnumerable<GroupRow<T>> children)` | `header`, `children` | - | Header row; copies the children into `Children`. |
| `GroupRow.Header` / `Count` / `Label` | - | string / int / string | Header name (empty for items); number of items below (recursive); "Name (count)" for headers, the item's own text otherwise. |
| `GroupRow.Get<TValue>` | `value` (Func<T,TValue?>) | TValue? | Column value of the item; default on a header row. |
| `GroupRow.ToString` | - | string | Returns `Label`. |
| `GroupedRows.NoValue` | - | const "Unspecified" | Name of the group for blank keys, always sorted last. |
| `GroupedRows.Build<T>` | `items`, `label`, `key`, optional `subKey`, `order`, `subOrder` | List<GroupRow<T>> | One- or two-level grouping; groups named in `order` first (in that order), then alphabetical; items keep input order; no empty groups. |
| `GroupedRows.Level<T>` (private) | `items`, `key`, `order`, `children` | List<GroupRow<T>> | Groups by trimmed key (blank becomes "Unspecified"; case-insensitive), ranks via local `Rank` and orders, builds header rows. |
| `GroupedRows.Items<T>` | `rows` | IEnumerable<T> | Flattens a group tree to its items in display order. |
| `GroupedRows.PathOf<T>` | `rows`, `match` (Func<T,bool>) | IndexPath? | Depth-first index path of the first matching item, null if none. |
| `GroupedRows.Select<T>` | `source`, `rows`, `match` | bool | Expands the groups on the path and sets `RowSelection.SelectedIndex`; clears selection and returns false when nothing matches. |

### HomeViewModel.cs

`ViewModels/HomeViewModel.cs` · 377 lines

The shell's page host. Holds `CurrentView` (a transient page view model made by `PageFactory`), the title, the sidebar route, the simulation jobs indicator, the test-suite seed banner and the global Ctrl+K search state. Every `GoTo*` command checks access (`CanOpenPhysicistApplications` for physicist pages, `CanOpenAdmin` for admin pages) and then calls `Open`, which first asks the current page whether it may be left (`IPageLeaveGuard`) and, after the page is shown, runs the shell's wiring for it (an `opened` callback). A change the guard defers re-runs the same `Open`, wiring included (A18-01). Disposes the old page, once, when it is an `IDisposable`; every visit gets a new page.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `HomeViewModel(PageFactory)` | `pageFactory` | - | Creates the `JobsIndicatorViewModel` (excludes the study currently on screen), registers `SimulationNavigator.OpenHandler`, shows the start page. |
| State properties | - | - | `CurrentView`, `ViewTitleName`, `CurrentPageName` (-> CurrentRoute), `SearchText`, `SelectedHit`, `IsSearchOpen`; `SeedBanner`, `Jobs`, `SearchResults`, `HasNoSearchResults` read-only. |
| `HomeViewModel.OpenSimulationStudy` | `studyUid` (string) | void | Needs physicist access; looks the study up (`SimulationManager.GetByUid`), warns "not found" via `UserNotices` if missing; on the Simulation page calls `page.Open(study.Id)`; on another page opens the Simulation page through `OpenSimulation` with `page.Open(study.Id)` as its wiring, so the study also opens when the leave guard defers the change. |
| `HomeViewModel.CurrentRoute` | - | string | Page name as string for the sidebar highlight. |
| `HomeViewModel.MayLeaveCurrentPage` | `retry` (Action) | bool | True when no guard or `_leaveConfirmed`; otherwise `guard.TryLeave` with a wrapper that sets `_leaveConfirmed` while running `retry`. |
| `HomeViewModel.Open` (private) | `page` (ApplicationPageNames), `title`, `opened` (Action<PageViewModel>?, default null) - the shell's wiring for the new page | void | Leave-guard check (retry = `Open(page, title, opened)`, so a deferred change runs the same wiring), sets the title, creates the page via `PageFactory` timed by `LogService.Time`, sets `CurrentPageName`, then runs `opened` on `CurrentView`. |
| `HomeViewModel.Open<TPage>` (private) | `page`, `title`, `opened` (Action<TPage>) | void | `Open` with wiring for the page's own type; a page of another type (a test factory's plain page) is shown without it. |
| `HomeViewModel.CanOpenPhysicistApplications` | - | static bool | `GlobalConfig.currentUser?.CanUsePhysicistApplications`. |
| `HomeViewModel.ShowStartPage` | - | void | With `_leaveConfirmed` set: Dashboard for physicists/admins, Client Report Viewer for clients, Settings when nobody is signed in. |
| `GoToClientReportViewer` (command) | - | void | Requires a signed-in user; opens the Client Report Viewer. |
| `GoToDashboard` (command) | - | void | Physicist access; opens Dashboard with `dashboard.OpenBoards = GoToBoards` as its wiring. It also subscribes `OpenDashboardDestination` to the dashboard's `OpenRequested`. |
| `OpenDashboardDestination` | `destination` (DashboardDestination) | void | Internal. Opens a worklist row's page the way a search hit is opened: `EquipmentManager` via `GoToEquipmentManager()` then `Reveal(SiteId, UnitId, UnitTab)`; `TestEquipment` and `FollowUps` via their page commands (access checked there); other pages ignored. |
| `GoToBoards` (command) | - | void | Physicist access; opens Boards with `boards.OpenUnit` as its wiring: `OpenEquipmentManager` with `Reveal(siteId, unitId)`. |
| `HomeViewModel.OpenEquipmentManager`, `OpenSimulation` (private) | `opened` (Action<EquipmentManagerViewModel> / Action<SimulationViewModel>) | void | Physicist access, then `Open` with `opened` as the wiring; `GoToEquipmentManager` and `GoToSimulation` call them with no wiring. |
| `GoToEquipmentManager`, `GoToShielding`, `GoToTestEquipment`, `GoToQualityControl`, `GoToDosimetry`, `GoToDicomViewer`, `GoToSimulation`, `GoToFollowUps`, `GoToResources` (commands) | - | void | Each requires physicist access, then `Open(page, title)`. |
| `GoToAdmin`, `GoToTestSuites`, `GoToReportTemplates` (commands) | - | void | Each requires `CanOpenAdmin` (access level 0), then opens the page. |
| `GoToSettings` (command) | - | void | Opens Settings with no access check. |
| `CanOpenAdmin` | - | static bool | `currentUser.IsAdministrator`. |
| `HomeViewModel.OnCurrentViewChanged` | `oldValue`, `newValue` (PageViewModel) | void | Unsubscribes from the old Simulation page's PropertyChanged, disposes the old page if `IDisposable` and different (the only owner: the app creates disposable pages outside the container; a page kept by the leave guard's Stay is never left, so never disposed), subscribes to the new Simulation page, refreshes the jobs indicator. |
| `HomeViewModel.OnSimulationPageChanged` | `sender`, `e` | void | Refreshes the jobs indicator when the page's `OpenStudy` changes. |
| `HomeViewModel.RefreshSearchIndex` | - | void | `Loading.Run("the search index", GlobalSearch.BuildIndex, ...)`; drops the result if `ResetSearch` ran meanwhile, otherwise stores it and re-runs the search for the current text. |
| `HomeViewModel.ResetSearch` | - | void | Bumps the generation, drops the index, closes the search, clears results and selection (on sign-in / sign-out). |
| `HomeViewModel.OnSearchTextChanged` | `value` (string?) | void | Clears results; loads the index if missing and no load error (an index built at once has already searched the text through its apply step: returns, A18-02); fills up to 12 `GlobalSearch.Find` hits; selects the first; opens the popup when text is non-blank. |
| `HomeViewModel.MoveSearchSelection` | `step` (int) | void | Moves the highlighted hit, clamped to the list. |
| `HomeViewModel.OpenSearchHit` (command, public) | `hit` (SearchHit?) - defaults to the selected hit | void | Leave-guard check; opens Equipment Manager (physicists) or Client Report Viewer and calls `page.Reveal(siteId, unitId, tab 1 for test hits)`; closes the search. |
| `HomeViewModel.CloseSearch` | - | void | Closes the popup and clears the text. |

### ImageSeriesDetailsViewModel.cs

`ViewModels/ImageSeriesDetailsViewModel.cs` · 72 lines

Dialog view model for editing an image series' scan setting, description and notes (audit is done inside `ImageSeriesManager.UpdateDetails`). Opened from `UnitImagesViewModel`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ImageSeriesDetailsViewModel(dialog, series)` | `dialog` (DialogManager), `series` (ImageSeries) | - | Copies the editable fields, reads the unit's other series (`ImageSeriesManager.ForUnit`) to offer distinct scan settings, builds the subtitle "kind · date · n images". |
| State properties | - | - | `Subtitle`, `ScanSettingOptions`, `ScanSetting`, `Description`, `Notes`, `ValidationMessage`, `ScanSettingError`; `ShowAmendmentReason` (the series is on a signed test, read once in the constructor, and the scan setting differs from the stored one), `AmendmentReason`, `AmendmentReasonError` (cleared when the reason changes). |
| `OnScanSettingChanged` | `value` | void | Clears the scan-setting error. |
| `Save` (command) | - | void | Rejects a blank scan setting, and a blank amendment reason while `ShowAmendmentReason` (M03-4); calls `ImageSeriesManager.UpdateDetails(id, trimmed, blank->null, blank->null, reason when shown)`, showing `e.Message` for InvalidOperation / UnauthorizedAccess / Argument / Sqlite exceptions; on success sets `Saved` and closes the dialog with Success. |
| `Cancel` (command) | - | void | Closes the dialog with Success = false. |
| `Blank` (private static) | `s` (string?) | string? | Trimmed text or null when blank. |

### ImageSeriesPicker.cs

`ViewModels/ImageSeriesPicker.cs` · 104 lines

Static helper for "Add image series..." on pages other than the DICOM Viewer: picks files/ZIP/folder with the platform storage provider, scans them with `DicomSeriesLoader.ScanAsync`, refuses simulated series, and shows `SaveSeriesViewModel` in a dialog. Temp folders from extracted ZIPs are deleted when the dialog closes.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ImageSeriesPicker.MainTopLevel` | - | TopLevel? | The main window's top level from the classic desktop lifetime, null otherwise. |
| `ImageSeriesPicker.PickAsync` | `folder` (bool) | Task<IReadOnlyList<string>?> | Opens a folder picker or a multi-file picker (DICOM, DICOMDIR, ZIP, any); returns local paths or null when cancelled or no top level. |
| `ImageSeriesPicker.AddAsync` | `dialog`, `context` (SaveSeriesContext), `folder`, `saved` (Action<IReadOnlyList<int>>), `notify` (Action<title,message,success>) | Task | Picks, scans (IO / access / invalid-operation errors reported through `notify`), reports "no DICOM images", drops simulated series through `SimulatedSeriesGuard.Partition`, shows the save dialog; success callback deletes temp folders, calls `saved(editor.Result)` and notifies; cancel deletes temp folders. |
| `ImageSeriesPicker.DeleteFolders` (private) | `folders` | void | Best-effort recursive delete, logs IO / access failures. |

### InputPageViewModel.cs

`ViewModels/InputPageViewModel.cs` · 265 lines

View model of one suite input page (a shared or per-test `SuitePage`): a dictionary of persisted string values keyed by `PageKeys`, a `PageCellViewModel` per page cell and per table cell (through `PageTableViewModel`), edit/paste/import/undo, text-size limits (1,000 chars per cell, 100,000 per table) and display of calculated results (`Show`) and formula errors (`Mark`). Raises `Changed` after every mutation and `UndoRecorded` so the owning session can keep a unified undo.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `InputPageViewModel(definition, values, isReadOnly)` | `definition` (SuitePage), `values` (keys -> text, optional), `isReadOnly` (bool) | - | Copies values, builds the table view models and page cells (cell factories bind to `_values` with a fallback default) and refreshes. |
| State properties | - | - | `Definition`, `Name`, `IsShared`, `Tables`, `Cells`, `IsReadOnly`, `Toast`, `Changed`, `UndoRecorded`, `SessionUndo`. |
| `OnIsReadOnlyChanged` | `value` | void | Refreshes all cells. |
| `Default` (private static) | `table`, `column`, `row` | string? | Demo default for a fixed-row table column at a row, else null. |
| `MakeCell` | `key`, `label`, `kind`, `unit`, `items`, `fallback` | PageCellViewModel | Creates and registers a cell whose text is `_values[key] ?? fallback()` and whose edit goes to `Edit`. |
| `ToKeys` | - | Dictionary<string,string?> | Non-empty values of known, non-calculated keys (what is persisted). |
| `KnownKey` | `key` | bool | True when the key parses, belongs to this page, is not a revision key and names an editable cell or an in-range row/column. |
| `Entries` | - | PageEntries | Converts `ToKeys` into cell / table-cell entries for the formula engine. |
| `Edit` (private) | `key`, `text` | void | Ignored when read-only. Blank removes the value; otherwise normalises newlines, parses readings with the current culture (invalid -> keeps a draft), matches choices, enforces text limits, stores, stores row defaults, clears draft, refreshes and raises `Changed`. |
| `StoreRowDefaults` | `key` | void | When any reading in the row differs from its default, fills the row's missing reading cells with their defaults. |
| `Refresh` (internal) | - | void | Recomputes displayed row counts of each table (fixed labels or `PageRowRule.DisplayedRows`) and refreshes all cells. |
| `Replace` | `keys`, `emptyOnly` (bool) | void | Applies known keys (optionally only where empty) and raises `Changed`; no-op when read-only. |
| `SetContent` | `keys` | void | Replaces the whole value set. |
| `ClearRow` | `table`, `row` (int) | void | Records undo, removes the row's cells. |
| `Undo` | - | void | Calls `SessionUndo` when set, else `UndoLocal`. |
| `UndoLocal` (private) | - | void | Restores the snapshot taken before the last row clear / paste / import and clears drafts. |
| `PasteText` | `table`, `text`, `row`, `column` | void | Parses clipboard text with the current culture, applies it to the table through `PageClipboard.ApplyTo` and `ApplyPaste`. |
| `ApplyImport` (private) | `table`, `writes` (IReadOnlyList<CellWrite>) | (int Written, int Refused) | Meter-import write: skips unknown/empty cells, refuses text above the 100,000-char table limit, snapshots for undo, applies, restores drafts / ambiguity flags. |
| `PasteCellText` | `text`, `cell` (int) | void | Same as `PasteText` for page-level cells. |
| `ApplyPaste` (private) | `result` (PagePasteResult), `table` (string?) | void | Snapshots for undo, writes pasted entries, stores row defaults for all known keys, sets drafts and ambiguity flags, builds a toast of dropped / invalid / ambiguous / truncated notes, raises `Changed`. |
| `Show` | `slots` (PageSlots) | void | Pushes calculated slot values into table rows and page cells (decimals per column, default 2) and marks all formula errors. |
| `Mark` | `error` (FormulaError?) | void | Puts a tip "CODE: message" on tables (E316), rows (E318) or cells (E314/E315/E319) matched through quoted labels and a parsed "row N" number. |

### InstrumentChoiceViewModel.cs

`ViewModels/InstrumentChoiceViewModel.cs` · 80 lines

One test instrument offered on the Equipment tab of the testing dialog. Moved out of `TestSessionEditorViewModel.cs` unchanged (code review WP-36); its owner is now `SessionEquipmentViewModel`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `InstrumentChoiceViewModel` | `owner` (SessionEquipmentViewModel), `instrument`, `recorded`, `testDate`, `keepRecorded` | - | A tickable instrument; shows recorded snapshot for completed/removed instruments, else the current instrument; state: `InstrumentId`, `Name`, `Detail`, `IsSelected`, `IsExpired`, `IsDueSoon`, `IsCurrent`, `IsPending`, `StatusText`, `CanSelect` |
| `InstrumentChoiceViewModel.Evaluate` | `testDate` | void | Recomputes calibration state and status text against the test date |
| `InstrumentChoiceViewModel.OnIsSelectedChanged` | `value` | void | Calls the owner's `InstrumentsChanged`, which raises its summary |
| `ToSessionInstrument` | - | `SessionInstrument` | The snapshot to save |

### IPageLeaveGuard.cs

`ViewModels/IPageLeaveGuard.cs` · 17 lines

Interface for a page that can hold unsaved work (implemented by `ShieldingViewModel`). The shell asks before navigating away.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `IPageLeaveGuard` (interface) | - | - | Contract for pages with unsaved work. |
| `IPageLeaveGuard.TryLeave` | `leave` (Action) - the navigation to run | bool | True when the page may be left at once; false when it is asking the user and will run `leave` itself on save / discard. |

### LeadSpecificationReviewRow.cs

`ViewModels/LeadSpecificationReviewRow.cs` · 28 lines

One row of the lead-equivalent review dialog's "Lead specification on a non-lead barrier" section (D125): a Complete or Signed verification's barrier with its stored and new result. Read-only.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LeadSpecificationReviewRow` (record) | `Entry` (LeadSpecificationReviewEntry), `DesignName` | - | `WrongPass` (label `WrongPassText` "Stored Pass no longer holds: review"), `Title` ("Verification <date> (#id, status) · design · barrier"), `SpecificationText` ("2 mm Pb on Concrete"), `StoredText`, `NewText`, `NewReason`. |

### Loader.cs

`ViewModels/Loader.cs` · 37 lines

Static switch deciding where view-model reads run. `RunInline` (default true; only tests set it false) makes `Read` execute synchronously; otherwise on the thread pool. `Heavy` is for the sign-in password check and is inline only when no desktop lifetime exists.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Loader.RunInline`, `Loader.RunHeavyInline` | - | static bool | Switches for `Read` and `Heavy`. |
| `Loader.Read<T>` | `read` (Func<T>) | Task<T> | Inline result (or faulted task) or `Task.Run`. |
| `Loader.Heavy<T>` | `work` (Func<T>) | Task<T> | Same for slow work. |
| `Loader.RunNow<T>` (private) | `work` | Task<T> | Runs synchronously, wrapping exceptions into a faulted task. |

### LoadState.cs

`ViewModels/LoadState.cs` · 146 lines

Per-view-model load tracker (`ViewModelBase.Loading`). Runs a read, applies its result on the calling thread, supersedes older loads with the same label, remembers failed loads with their rerun closures, exposes `IsLoading`, `Error`, `HasError` and a `RetryCommand`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LoadState` (class) | - | - | Observable load state. |
| `LoadState()` | - | - | Creates the `RetryCommand`. |
| `IsLoading`, `Error`, `HasError`, `RetryCommand` | - | - | State properties; `Error` raises `HasError`. |
| `LoadState.Run<T>` | `what` (string), `read` (Func<T>), `apply` (Action<T>) | Task | Validates arguments and starts `RunAsync`; never throws. |
| `LoadState.Forget` | `what` | void | Invalidates a running load of that label and clears its failure. |
| `LoadState.RunAsync<T>` (private) | `what`, `read`, `apply` | Task | Version-stamps the load, reads through `Loader.Read`, drops stale results, applies, records failure with a rerun, adjusts the running count / `IsLoading`. |
| `LoadState.IsCurrent` | `what`, `version` | bool | Whether the version is still the latest for that label. |
| `LoadState.Fail` | `what`, `e`, `rerun` | void | Logs, maps the exception through `UserMessages.For`, records it (newest last) and sets `Error`. |
| `LoadState.Succeed` | `what` | void | Clears a recorded failure; `Error` becomes the newest remaining failure or null. |
| `LoadState.RetryAsync` | - | Task | Reruns each failed load oldest first, skipping ones replaced meanwhile. |

### LoginViewModel.cs

`ViewModels/LoginViewModel.cs` · 129 lines

View model of the login screen (a `PageViewModel` shown by `MainViewModel` as `CurrentPage`). Two steps: sign in (username / password) and, for an account that must change its password (new account, admin reset, default administrator), choose a new password. The sign-in check itself is run by `MainViewModel.Login`; this class holds the typed values, the pending account and the password-change step.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| State properties | - | - | `UsernameText`, `PasswordText` (both raise `LoginParameters`), `IsCheckingPassword`, `PendingAccount` (raises IsPasswordChangeRequired / IsSigningIn / Title / Description), `NewPassword`, `ConfirmNewPassword`, `PasswordChangeMessage` (-> HasPasswordChangeMessage). |
| `LoginParameters` | - | string[] | New `[username, password]` array each read; the Sign In command parameter. |
| `IsPasswordChangeRequired`, `IsSigningIn`, `Title`, `Description`, `PasswordRules` | - | bool / string | Derived texts for the two steps. |
| `BeginPasswordChange` | `account` (User) - account whose password was accepted | void | Clears the new-password fields and message and enters the change step. |
| `TryCompletePasswordChange` | - | User? | Returns null when no pending account or a save is running. Validates the new password (`UserManager.PasswordProblem`) and the confirmation; then, synchronously on the UI thread with `IsCheckingPassword` set, calls `UserAuthentication.CompletePasswordChange(account, PasswordText, NewPassword)` (re-checks the typed password, saves the new one, records the sign-in); clears the form and returns the signed-in user. ArgumentException / InvalidOperationException messages are shown; `SqliteException` is logged with a generic message. |
| `CancelPasswordChange` (command) | - | void | Returns to the sign-in step via `Clear`. |
| `Clear` (private) | - | void | Drops the pending account, the typed password, new-password fields and message. |

### MainViewModel.cs

`ViewModels/MainViewModel.cs` · 344 lines

The root shell view model (window DataContext). Owns the `DialogManager` and `ToastManager`, the signed-in `CurrentUser` and the `CurrentPage` (Login or the singleton `HomeViewModel`). Handles sign-in (password check on the pool via `Loader.Heavy`, then `UserAuthentication.CompleteSignIn`), the forced password change, sign-out and Exit with their guards (unsaved page work via `IPageLeaveGuard`, running simulations via `SimulationJobs`), release notes after sign-in and global toasts (`UserNotices`). Subscribes to static events `UserAuthentication.CurrentUserUpdated`, `BackupService.DatabaseRestored` (forces sign-out), `UserNotices.Raised` and `UserNotices.InfoRaised` (posted to the UI thread).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| First page (D148) | - | - | The first page is Unlock Database when `DatabaseEncryption.IsLocked`, else Login; `DatabaseEncryption.Unlocked` goes to Login. After an administrator's sign-in, when `RecoveryKeyNeedsSaving`, the `RecoveryKeyViewModel.ForNewKey` dialog opens (view registered with the dialog manager). |
| `MainViewModel(PageFactory)` | `pageFactory` | - | Creates the dialog manager (registers the release-notes dialog) and toast manager, subscribes to the static events and opens the login page. |
| State properties | - | - | `CurrentPage`, `CurrentUser` (raises UsersName, AccessLevelName, AccountTooltip, IsAdministrator, CanUsePhysicistApplications, IsSignedIn), `Dialog`, `ToastManager`, `IsStoppingSimulation`; consts `OpenNoticeLabel` ("Open") and `StoppingDetail`. |
| `ShowInfo` (internal) | `title`, `message`, `open` (Action?) | void | Shows an info toast with an optional "Open" action button. |
| `UsersName`, `AccessLevelName`, `AccountTooltip`, `IsSignedIn`, `IsAdministrator`, `CanUsePhysicistApplications` | - | string / bool | Derived account text and access flags for the top bar and sidebar. |
| `RefreshCurrentUser` | - | void | Re-reads the signed-in account (`UserManager.GetUser`), updates `GlobalConfig.currentUser` and `CurrentUser`; logs a failure. |
| `GoToLogin` (command) | - | void | Sets `CurrentPage` to the login page. |
| `GoToHome` (command) | - | void | Gets the home page, resets its search, shows its start page and makes it current. |
| `ShowReleaseNotes` (private) | - | void | Shows the release-notes dialog (from `ReleaseNotesViewModel.CreateFor`) when there is something unseen; closing it any way calls `MarkSeen`. |
| `Logout` (command) | - | void | Asks the open page (`MayLeaveOpenPage`), then asks about running simulations; otherwise `SignOut`. |
| `SignOut` (private) | - | void | Cancels all simulation jobs, closes DICOM viewer windows, `UserAuthentication.Logout`, clears `CurrentUser`, goes to login. |
| `Exit` (command) | - | void | Page leave check, simulation question, then a confirm dialog "Exit Olympus?" whose primary button calls `CloseApplication`. |
| `AskToCancelSimulation` (private) | `message`, `proceed` (Action) | void | Destructive "Cancel the running simulation?" dialog; Yes starts `StopSimulationThen(proceed)`. |
| `StopSimulationThen` (internal) | `proceed` (Action) | Task | Ignored while already stopping; shows a "Stopping" toast, waits `SimulationJobs.CancelAllAndWait` through `Loader.Heavy`, resets the flag, then runs `proceed`. |
| `MayLeaveOpenPage` (private) | `retry` (Action) | bool | True unless the current page is `HomeViewModel` whose current page vetoes leaving. |
| `CloseApplication` (internal property) | - | Action | What Exit confirms (replaceable in tests); defaults to `ExitApplication`. |
| `ExitApplication` (private static) | - | void | `TryShutdown` on the classic desktop lifetime, `Environment.Exit(0)` otherwise or when shutdown is cancelled. |
| `Login` (command, async) | `Parameters` (object? - string[] username, password) | Task | In the password-change step: `TryCompletePasswordChange`, then sign-in, release notes and a toast. Otherwise validates blanks, runs `UserAuthentication.CheckPassword` via `Loader.Heavy` while `IsCheckingPassword` is set, calls `CompleteSignIn` on success (a failure to record gives Unavailable), then Succeeded -> `CurrentUser`, home, release notes; PasswordChangeRequired -> `BeginPasswordChange`; Unavailable -> a "Login failed" toast saying to try again (`SignInUnavailableMessage`); else a "Login failed" toast (incorrect username or password). |
| `LoginFailed` (private) | `message`, `seconds` | void | Bottom-right "Login failed" toast. |

### MeterImportPreviewViewModel.cs

`ViewModels/MeterImportPreviewViewModel.cs` · 116 lines

Dialog view model that previews importing a meter file (CSV-like text) into one input-page table: shows the detected column mapping (editable per file column) and the list of planned changes with tick boxes, then returns the writes the user accepted. Declares `ColumnChoice`, `MeterImportMappingRow`, `MeterImportChangeRow` and `MeterImportPreviewViewModel`. Used by `PageTableViewModel.ImportMeterFile`. Pure in-memory; no DB access.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ColumnChoice` (record) | `Id` (string?), `Label` (string) | - | A target-column option; `Id` null means "Ignore". |
| `MeterImportMappingRow(mapping, choices, changed)` | `mapping` (FileColumnMap), `choices`, `changed` (Action) | - | One file column with its selectable target; initial choice from the detected mapping (falls back to Ignore). |
| `MeterImportMappingRow` state | - | - | `FileIndex`, `Header`, `Choices`, `Selected`. |
| `MeterImportMappingRow.OnSelectedChanged` | `value` | void | Calls the `changed` callback (replan). |
| `MeterImportChangeRow(index, change, column, changed)` | `index` (int) position in the plan, `change` (PlannedChange), `column` (string), `changed` | - | One listed change; initial tick from `change.Ticked`. |
| `MeterImportChangeRow` state | - | - | `Index`, `Change`, `Row`, `Column`, `Old`, `New`, `Cue` ("default" or "entered value"), `Ambiguous`, `IsTicked`. |
| `MeterImportChangeRow.OnIsTickedChanged` | `value` | void | Calls `changed` (updates counts). |
| `MeterImportPreviewViewModel(text, table, current, culture, dialog)` | `text` (file text), `table` (PageTable), `current` (TableCells - the existing cells), `culture` (CultureInfo?), `dialog` (DialogManager?) | - | Parses the file once with `MeterImport.ParseTable`, builds the target choices (Ignore, row-label column for fixed tables, all non-calculated columns), creates the mapping rows and plans. |
| `Dialog` (internal property) | - | DialogManager? | Set to close the dialog. |
| State properties | - | - | `Mappings`, `Changes`, `Warnings`, `NewCount`, `ReplaceCount` (ticked listed changes), `DroppedRows`, `DroppedNote`, `HasChanges`, `ApplyText`, `Result` (CellWrite list or null), `LeftUnticked`. |
| `Replan` (private) | - | void | Re-parses with the current mapping, rebuilds the plan (`MeterImport.ApplyToTable`), keeps earlier tick states by (row, column, new value), rebuilds `Changes` and notifies counts. |
| `Changed` (private) | - | void | Raises NewCount / ReplaceCount / ApplyText. |
| `SelectAll`, `SelectNone` (commands) | - | void | Tick / untick every listed change. |
| `SortByColumn` (command) | - | void | Reorders `Changes` by column label then row. |
| `Apply` (command) | - | void | `MeterImport.Apply(plan, ticked indices)` -> sets `Result` and `LeftUnticked`, closes the dialog with Success. |
| `Cancel` (command) | - | void | Clears `Result`, closes the dialog with Success = false. |

### MeterReadingFill.cs

`ViewModels/MeterReadingFill.cs` · 93 lines

Static helper for the testing dialog's meter file import (Data menu › Import meter file…): matches a meter file's readings to the test entries it is given and fills them (moved out of the dialog's view model, which keeps the file picker). Declares `MeterFill`. Units are compared by `MeasurementUnits`: a reading converts within one prefix family (2.01 mGy into a µGy field is 2010) or, for a different quantity, another unit system or a unit not recognised (both sides having a unit), is refused, leaving the field unchanged, and listed in `InfoMessage` with the reason.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `MeterFill` (record) | Filled (int), Unmatched, Refused (IReadOnlyList<string>) | - | What a fill did; also deconstructs into (filled, unmatched). |
| `Message` (static) | `tests` (IReadOnlyCollection<TestEntryViewModel>), `text`, `fileName` (string) | string | Parses with `MeterImport.Parse`, fills via `Apply`, returns "Filled n readings from file." plus the file's warnings, "Not matched: …" and each refusal ("Dose: file mGy/s, field mGy/min, not filled.") |
| `Apply` (static) | `tests` (IReadOnlyCollection<TestEntryViewModel>), `readings` (IEnumerable<MeterReading>) | `MeterFill` | Matches each reading name to a numeric input label, else a test name with exactly one numeric input; compares the reading's unit with the input's; refuses a different quantity; writes into the first empty reading (or the only reading): converted values as decimal text, others as before (current-culture text) |

### PageCellViewModel.cs

`ViewModels/PageCellViewModel.cs` · 81 lines

One input cell (page cell or table cell) of an input page: label, kind (reading / calculated / choice / text), unit, choice items, current text (value, uncommitted draft or calculated result), read-only state, ambiguity flag and formula error. Reads and writes go through callbacks owned by `InputPageViewModel`. Also holds the small `PageChoiceItems.ContainsOrdinal` extension.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PageCellViewModel(key, label, kind, unit, items, read, write, readOnly)` | `key` (PageKeys string), `label`, `kind`, `unit` (string?), `items` (choice list?), `read` (Func<string?>), `write` (Action<string?>), `readOnly` (Func<bool>) | - | Stores identity and callbacks. |
| `Key`, `Label`, `Kind`, `Unit`, `Items`, `IsReading`, `IsChoice`, `IsText`, `IsCalculated`, `IsReadOnly`, `CanEdit`, `ChoiceItems`, `HasError`, `HasDraft` | - | - | Identity and derived flags (read-only = page read-only or calculated). |
| `NotInList` / `ChoiceNotice` | - | bool / string | For a choice cell: stored value non-empty and not in the items (ordinal) -> "not in list". |
| `SelectedChoice` | get/set string? | string? | Get: stored value unless not in list. Set: non-null value is written through `Text`. |
| `Text` | get/set string? | string? | Get: calculated text, else draft, else stored value. Set: writes unless read-only, then refreshes bindings. |
| State properties | - | - | `Draft` (uncommitted text; raises Text/HasDraft), `Ambiguous`, `Error` (raises HasError), `CalculatedText` (raises Text). |
| `Leave` | - | void | Drops the draft and refreshes. |
| `Clear` | - | void | When editable, drops the draft, writes null and refreshes. |
| `Pick` | `prefix` (string) | void | Sets the text to the first item starting with the prefix (ignore case). |
| `Refresh` (internal) | - | void | Raises change notifications for Text, NotInList, ChoiceNotice, SelectedChoice, IsReadOnly, CanEdit. |
| `Show` (internal) | `slot` (CellSlot), `decimals` (int) | void | Sets `Error` to "code: message" and `CalculatedText` to the error code, "Yes"/"No" or the number formatted with `TestFormat.Number`. |
| `PageChoiceItems.ContainsOrdinal` | `items`, `value` | bool | Ordinal membership test. |

### PageCsvRows.cs

`ViewModels/PageCsvRows.cs` · 56 lines

Builds the string rows of the input-page CSV exports exactly as shown on screen: a table (header row, then displayed rows; a row-label column for fixed-row tables) or the list of page cells ("Cell", "Value"). Calculated cells are re-formatted with the invariant culture at the column's decimals so the CSV is culture-neutral. Quoting and formula protection are left to `CsvWriter.Field`. Depends on the page view models (`PageTableViewModel`, `InputPageViewModel`, `PageCellViewModel`).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Table` | `table` (PageTableViewModel) | IReadOnlyList<IReadOnlyList<string>> | Header: optional row-label heading plus each column's label (or id) with "(unit)"; then one row per displayed row with the label (fixed rows) and each cell's shown text. |
| `PageCells` | `page` (InputPageViewModel) | IReadOnlyList<IReadOnlyList<string>> | Header ("Cell", "Value") then one row per page cell: label with unit and the shown value. |
| `Heading` | `label` (string), `unit` (string?) | string | "label (unit)" or just the label. |
| `Shown` | `cell` (PageCellViewModel), `decimals` (int?) | string | Cell text as displayed; for a calculated, non-empty cell whose text parses as a number in the current culture re-formats it invariantly with `decimals` (default 2, clamped 0-6) places; other text unchanged. |

### PageNavigation.cs

`ViewModels/PageNavigation.cs` · 52 lines

Pure keyboard-navigation logic for input pages. Records describe the page shape (tables with row counts and entry columns, page cells), a position (table index or -1 for a page cell, one-based row, column) and the result (target, row limit, move to next / previous input). `PageNavigation.Move` is called by `Views/InputPageEntryView.axaml.cs`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PageNavigationTable`, `PageNavigationShape`, `PagePosition`, `PageMove`, `PageNavigationResult` | - | - | Records / enum: `PageNavigationTable(Open, RowCount, MaxRows, HighestStoredPosition, EntryColumns)`, `PageNavigationShape(Tables, PageCells)`, `PagePosition(Table, Row, Column)`, `PageMove` = Tab, BackTab, Enter, BackEnter, Up, Down, NewRow, `PageNavigationResult(Target, RowLimit, NextInput, PreviousInput)` with `Stay` (no target and no leave). |
| `PageNavigation.Move` | `shape`, `current` (PagePosition), `move` (PageMove) | PageNavigationResult | Builds the tab order (tables row by row, then page cells). Unknown position -> stay. NewRow: only in open tables, targets the row after the highest stored one, flags `RowLimit` past MaxRows. Tab / BackTab and page cells step through the order (leaving at either end). Enter / Up / Down move within the column; past an open table's end they stay (RowLimit when Enter at full table); past a fixed table's end Enter goes to the next table's first cell or next input, Down stays. |

### PageRowViewModel.cs

`ViewModels/PageRowViewModel.cs` · 14 lines

Row of an input-page table.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PageRowViewModel(position, label, cells)` | `position` (int, one-based), `label` (string), `cells` (IReadOnlyList<PageCellViewModel>) | - | Holds the row; properties `Position`, `Label`, `Cells`, `Error` (row-level formula error text). |

### PageTableViewModel.cs

`ViewModels/PageTableViewModel.cs` · 130 lines

View model of one table of an input page. Builds its rows and cells through the owner's cell factory, exposes the table label / note / import and export notices, implements `TableCells` so the meter-import planner can read stored and default values, and offers two commands: import a meter file (pick file, preview dialog, write through the owner callback) and export the table to CSV.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PageTableViewModel(definition, cell, paste, clear, entries, import, isReadOnly)` | `definition` (PageTable), `cell` (Func<row,column,PageCellViewModel>), `paste` (Action<text,row,column>), `clear` (Action<row>), `entries` (Func<PageEntries>?), `import` (Func<writes,(Written,Refused)>?), `isReadOnly` (Func<bool>?) | - | Stores callbacks (read-only when no callback is given). |
| State properties | - | - | `Definition`, `Label`, `RowLabel`, `Columns`, `Rows`, `Note` (-> ShowNote), `ImportNotice`, `ExportNotice`, `RowCount`, `IsOpen`, `CanImport`, `HighestStoredRow`, view hooks `PickImportFile`, `ReadImportText`, `ShowImportPreview`, `SavePathPicker`, session ids `ExportTestId`, `ExportPageId`. |
| `ShowNote` | - | bool | Non-blank note that does not start with "No rows entered". |
| `ReadFileText` (private static) | `path` | Task<string> | Reads the whole file as text. |
| `Stored` / `Default` / `RowUsed` | `row` (int), `column` (string) | string? / string? / bool | `TableCells` implementation: stored value (from the snapshot taken during import, else live entries), demo default for fixed tables, whether the row has data (computed through `PageSlots.From`). |
| `Slots` (private) | `entries` | TableSlots | Computes slots for this table alone. |
| `ImportMeterFile` (command, async) | - | Task | When allowed, picks a file, reads it, snapshots entries / slots, shows the preview, writes the accepted cells through the owner callback and sets `ImportNotice` (values imported, left unchanged, dropped-rows note, text-limit note); errors via `AttemptAsync`. |
| `ExportCsv` (command, async) | - | Task | Asks for a path, writes the table CSV (`PageCsvText`) in UTF-8 bytes, sets `ExportNotice` and toasts success or failure; works read-only, no audit. |
| `PasteText` / `ClearRow` | `text`, `row`, `column` / `row` | void | Forward to the owner callbacks. |
| `Refresh` (internal) | `count` (int) | void | Trims or grows `Rows` to `count` (fixed tables use the labels, open ones the position number), refreshes all cells and the import command's CanExecute. |

### PageViewModel.cs

`ViewModels/PageViewModel.cs` · 9 lines

Base class of every page view model shown in the shell; adds the `PageName` property (`ApplicationPageNames`) that some pages set and tests use.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PageViewModel` (class) | - | - | Base of pages; `PageName` is an observable property. |

### PerformanceAveragesViewModel.cs

`ViewModels/PerformanceAveragesViewModel.cs` · 220 lines

Read-only "Performance Averages" tab of a reference model: tabulates the completed tests of every unit of the same make / model (or reference model id) across all sites through `PerformanceAverages.Tabulate`, and exposes headline tiles, a per-test metrics table, a yearly trend line chart and a horizontal pass-rate bar chart (LiveCharts series built with `ChartStyle`). Created through the static factory `For`, which loads immediately via `Loading.Run`. Chart colours come from the theme, so a `WeakThemeSubscription` rebuilds them on theme change. Declares the `StatTile` record.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `StatTile` (record) | `Label`, `Value`, `Caption` (strings) | - | A headline number tile. |
| `PerformanceAveragesViewModel(modality, make, model, referenceModelId)` (private) | `modality` (string), `make`, `model` (string?), `referenceModelId` (int?) | - | Stores the query and subscribes weakly to theme changes. |
| `PerformanceAveragesViewModel.For` | `modality`, `make`, `model`, `referenceModelId` | PerformanceAveragesViewModel | Creates the view model and loads it. |
| `Load` (private) | - | void | Without a reference model id and without both make and model shows an "enter make and model" message; otherwise `Loading.Run("the averages")` of `PerformanceAverages.Tabulate` with the history-join function from `PublishedIdsOf` (limited to suites of the same modality group); a load error with nothing shown becomes the empty message. |
| `PublishedIdsOf` (internal static) | `includeModality` (Func<string,bool>) | Func<string, IReadOnlyList<string>>? | Reads every non-draft version of every matching suite plus each override layer, resolves them, and returns a function giving a test id plus its previous ids (sets that join something first, distinct, case-insensitive). Null when no suite versions exist or JSON / SQLite errors occur (logged as warnings). |
| `Apply` (private) | `summary` (PerformanceSummary) | void | Chooses the empty message (no units / no completed tests) or shows the summary. |
| `Show` (private) | `summary`, `emptyMessage` | void | Resets tiles, metrics and chart arrays, builds the four tiles (units, tested units, sessions, overall pass rate), metrics and both charts when a summary exists, then raises PropertyChanged for everything. |
| `RedrawChartsForTheme` | - | void | Rebuilds both charts from the loaded summary and raises all properties. |
| State properties | - | - | `Summary`, `HasSummary`, `IsEmpty`, `EmptyMessage`, `Title` (make + model), `SourceText`, `Tiles`, `Metrics`, `TrendTitle`, `TrendSeries`, `TrendXAxes`, `TrendYAxes`, `TrendKey`, `PassRateTitle`, `PassRateSeries`, `PassRateXAxes`, `PassRateYAxes`. |
| `BuildTrendChart` (private) | `summary` | void | Line of yearly means of the headline metric (rounded to decimals + 1) with limit lines; year labels on the X axis; nothing when there is no headline or trend. |
| `BuildPassRateChart` (private) | `summary` | void | Horizontal bars of the pass rate (percent, 1 decimal) of each test that has one, reversed so the table order reads top to bottom; X axis fixed 0-100 with " %" labels. |
| `ShortName` (internal static) | `name` | string | Delegates to `ChartStyle.ShortName`. |
| `Plural` (private static) | `n`, `word` | string | Adds "s" unless n = 1. |

### PracticeBrandViewModel.cs

`ViewModels/PracticeBrandViewModel.cs` · 181 lines

Admin › Practice Brand as a child view model of `AdminViewModel` (`PracticeBrand`): name, up to three contact lines and logo, with letterhead preview properties. It holds no reference to the page: toasts go through `notify`, the read reports on the page's `LoadState`. Implements `IDisposable` for the logo bitmap (the page's `Dispose` calls it). Persists through `PracticeBrandManager`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PreviewName` / `PreviewContact` / `HasPreviewContact` / `HasPreview` / `HasLogo` | - | string / bool | Derived preview values (trimmed name, non-empty lines joined by " · ", whether any logo or name exists). |
| `BrandLines` | - | string[] | The three trimmed contact lines. |
| `PracticeBrandViewModel(notify, pageLoading)` | `notify` (Action<string,string,bool>); `pageLoading` (LoadState) | - | Keeps both; `NotifyUser` goes to `notify`. |
| `Load` | - | void | `pageLoading.Run("the practice brand")` reading brand and logo bytes; fills fields, shows logo, sets `_brandLoaded`. |
| `ShowLogo` | `png` (byte[]?) | void | Decodes a new Bitmap from bytes (warns and shows none on failure), assigns it, then disposes the old one. |
| `SavePracticeBrand` (command) | - | void | Refuses with a toast if the brand never loaded; else `Try(PracticeBrandManager.Save(name, lines))`. |
| `ChooseLogo` (command) | `anchor` (Control?) | Task | Picker (png/jpg); inside `TryAsync` copies a stream-only file to a temp file, runs `PracticeBrandManager.SetLogo` on the pool, reloads and shows the logo; deletes the temp file. |
| `CanRemoveLogo` / `RemoveLogo` (command) | - | bool / void | Enabled when a logo exists; `Try(PracticeBrandManager.RemoveLogo)` then `ShowLogo(null)`. |
| `Dispose` | - | void | Disposes and clears the logo bitmap. |
| State properties | - | - | `BrandName`, `BrandLine1-3`, `BrandLogo`. |


### QcGridRows.cs

`ViewModels/QcGridRows.cs` · 138 lines

Row and unit view models plus data records for the QC page's day grid. `QcGridRow` is one check's row (name, frequency and limits, a cell per day, status); `QcGridUnit` is one unit's bar with its rows and bar commands. Both forward their commands to delegates passed in by `QualityControlViewModel`. Also declares the internal read records `QcUnitData`, `QcSiteData` and the drop-down entry `QcUnitChoice`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `QcUnitData` (record) | `Unit` (Units), `Items` (List<QcDueItem>), `Due`, `Missed`, `Failed` (int) | - | One unit as read: its checks' standing and counts. |
| `QcSiteData` (record) | `Today` (DateTime), `Units` (List<QcUnitData>), `Records` (List<QcRecord>) | - | A site as read: its units and all records in the grid's widest range. |
| `QcUnitChoice` (record) | `Label` (string), `Unit` (QcUnitRow?) | - | Unit drop-down entry; null unit means "All units". |
| `QcGridRow(item, outOfLimit, cells, today, select)` | `item` (QcDueItem), `outOfLimit` (bool), `cells` (IReadOnlyList<QcDayCell>), `today` (DateTime), `select` (Action<QcGridRow, QcDayCell?>) | - | Builds the row. |
| `QcGridRow` read-only properties | - | - | `Item`, `Check`, `CheckId` (0 when unsaved), `UnitId`, `Name`, `Detail` ("Frequency · limits"), `Cells`, `Today`, `IsOutOfLimit`, `StateText` (via `QcDayGrid.StateText`), `IsDoneInLimit`, `IsDoneOutOfLimit`, `IsMissed`, `IsDue`. |
| `QcGridRow` state | - | - | `IsSelected` (row's check is the page's selected check), `SelectedDay` (day of the selected record, null otherwise). |
| `QcGridRow.Select` (command) | - | void | Selects the row's check (`select(this, null)`). |
| `QcGridRow.SelectCell` (command) | `cell` (QcDayCell?) | void | Selects the row's check and the record's day of the cell. |
| `QcGridUnit(unit, rows, showsBar, canEdit, canAddStandard, open, addCheck, addStandard)` | unit row, rows, flags and three delegates | - | Builds the unit group. |
| `QcGridUnit` read-only properties | - | - | `Unit`, `Rows`, `ShowsBar`, `CanEdit`, `CanAddStandard`, `Name` (unit label), `Detail` (modality, room, S/N), `HasNoChecklist`, `ShowsNoChecklistLine`, `StatusText` ("No checklist" or unit status), `IsUpToDate`, `NeedsAttention`, `IsDueOnly`, `IsNoChecklist`. |
| `QcGridUnit.Open` (command) | - | void | Opens the single-unit view of this unit. |
| `QcGridUnit.AddCheck` (command) | - | void | Opens the Add QC Check dialog for the unit. |
| `QcGridUnit.AddStandardChecks` (command) | - | void | Adds the standard checks for a unit without a checklist. |

### QualityControlViewModels.cs

`ViewModels/QualityControlViewModels.cs` · 491 lines

Main QC page (physicist applications): site picker, the site's units with due / missed / out-of-limit standing, the selected unit's checklist, a detail pane to record today's value and the selected check's history; add / edit / retire / standard checks. Declares `QcUnitRow`, `QcCheckRow`, `QualityControlViewModel` (partial; grid in the other files) and the check editor dialog `QcCheckEditorViewModel`. Data comes from `EquipmentManager` and the `QualityControl` model (tables QcChecks, QcRecords; writes audited and access-checked there). Loads use `Loading.Run` with "keep the previous selection" logic and parent-id tracking so a failed load never shows one parent's rows under another.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `QcUnitRow(unit, due, missed, failed)` | `unit` (Units), counts | - | Unit with counts; derived `Label`, `Detail` (room, S/N), `StatusText` ("Up to date" or "n due · n missed · n out of limit"), `Line`, `NeedsAttention`, `IsUpToDate`, `IsDueOnly`. |
| `QcCheckRow(owner, item)` | `owner` (QualityControlViewModel), `item` (QcDueItem) | - | One check of the checklist; derived texts (`Name`, `FrequencyText`, `LimitText`, `StateText`, `ValueLabel`, `ValuePlaceholder`, `ValueColumnTitle`, `RecordHint`, `LastText`, `UnitsText`, `LastRecordedText`) and flags (`IsDone`, `IsMissed`, `IsDue`, `IsDoneInLimit`, `IsDoneOutOfLimit`); state `IsOutOfLimit` and `Value` (text to record). |
| `QcCheckRow.Record` (command) | - | void | `owner.RecordCheck(this)`. |
| `QualityControlViewModel()` | - | - | Hooks collection changes (history and units), creates dialog and toast managers (registers the check editor and save-series dialogs) and loads the sites, selecting the first. |
| State properties | - | - | `Dialog`, `Toast`, `Sites`, `Units`, `Checks`, `History`, `SelectedSite` (-> HasNoSite, SiteHasNoUnits), `SelectedUnit` (-> HasUnit, CanAddStandard), `SelectedCheck` (-> HasCheck, HasNoHistory), `SiteSummary`, `UnitSummary`, `CanEdit`, `HasNoChecks`, `CanAddStandard` (needs a loaded empty checklist and standard checks for the modality). |
| `OnSelectedSiteChanged`, `OnSelectedUnitChanged`, `OnSelectedCheckChanged` | `value` | void | Cascade the loads: units, checks, history (the check change also runs `OnGridCheckChanged`). |
| `LoadUnits` (command, public) | - | void | When the site changed clears units, summary, grid and selection; `Loading.Run("the units")` of `ReadUnits`; apply replaces units, builds the site summary, applies the grid data and re-selects the previous unit (else the first needing attention, else the first), keeping the selected check across the reload. |

| `ReadUnits` (internal static) | `siteId` (int), `today` (DateTime) | QcSiteData | The site's units (ordered by modality, room), then `QualityControl.StandingFor` for all of them in three queries whatever the number of units (WP-23, A04-11): each unit's checklist with its standing, out of limit = the unit's active checks for which `QcStanding.IsOutOfLimit` holds (Q18, WP-34b; the grid's rule), and the grid's records (the site's units' records in its four weeks). |
| `LoadChecks` | - | void | Clears rows when the unit changed; `Loading.Run("the checklist")` of `SiteReadItems` (the unit's items from the site read while the units load applies it, copies of the checks; A18-14), else `QualityControl.DueFor` (a unit the user selects is read fresh); builds `QcCheckRow`s (with out-of-limit from the cached site records), updates the summary and selects the pending / previous / first check. |
| `SiteReadItems` (private) | `unitId` | List<QcDueItem>? | While `_applyingSiteRead` (the units load applying the read it just made): the unit's checklist from it, with each check copied (`QcCheck.Copy`) so the editor's changes stay on the checklist row; null otherwise. |
| `LoadHistory` | - | void | Clears history when the check changed; reads the check's last 60 records and the unit's series linked to a record of the check (`ImageSeriesManager.ForQcCheck`, WP-23); builds `QcHistoryRow`s highlighting the selected day. |
| `RecordCheck` (internal) | `row` (QcCheckRow) | void | Needs edit rights and a saved check. Parses the value with `DoseWorksheet.TryNumber` (message if not a number); a blank value is refused for a check with limits; `Try` of `QualityControl.Record(id, today, value, current user)`; toasts recorded / out of limit; reloads the units. |
| `AddStandardChecks` (command) | - | void | When allowed, adds each standard check of the unit's modality via `QualityControl.AddChecks` inside one `Try` (one transaction: all or none); reloads on success. |
| `AddCheck`, `EditCheck` (commands) | - | void | Open the editor for a new check on the selected unit / the selected check. |
| `OpenEditor` (private) | `check` (QcCheck) | void | Shows `QcCheckEditorViewModel` in a dialog; success reloads units. |
| `RetireCheck` (command) | - | void | Confirmation dialog; Retire calls `QualityControl.Retire(id)` inside `Try`, then reloads. |
| `QcCheckEditorViewModel(dialog, check)` | `dialog`, `check` (QcCheck) | - | Copies name, frequency, limits (formatted in the current culture) and units into the form. |
| `QcCheckEditorViewModel` state | - | - | `DialogTitle`, `Frequencies`, `Name`, `Frequency`, `LowText`, `HighText`, `Units`, `ValidationMessage` (-> HasValidationMessage), `NameError`, `LowLimitError`, `HighLimitError`. |
| `OnNameChanged`, `OnLowTextChanged`, `OnHighTextChanged` | `value` | void | Clear the matching field error. |
| `QcCheckEditorViewModel.Save` (command) | - | void | Parses both limits (culture then invariant), copies the form into the `QcCheck`, validates with `QualityControl.Problem` (field error on name or limit), then `AddCheck` or `UpdateCheck` inside `Attempt`; closes with Success. The editor works on a copy of the check it was opened on, so a refused save leaves the checklist row unchanged. |
| `QcCheckEditorViewModel.Limit` (private static) | `text`, `value` (out double?) | bool | Blank is accepted as null; otherwise `DoseWorksheet.TryNumber`. |
| `QcCheckEditorViewModel.Cancel` (command) | - | void | Closes the dialog. |

### QualityControlViewModels.Grid.cs

`ViewModels/QualityControlViewModels.Grid.cs` · 272 lines

Partial of `QualityControlViewModel` holding the QC day grid ("two weeks at a glance"), the single-unit view (four weeks) and the selected check's trend. The grid is another view of the page state: picking a row or mark sets `SelectedUnit`, `SelectedCheck` and `SelectedDay`. Caches the last-read site (`_site`, records lookup by check, items per unit).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| State properties | - | - | `GridUnits`, `UnitChoices`, `GridDays`, `GridToday`, `SiteDue`, `SiteMissed`, `SiteFailed`, `SelectedUnitChoice` (raises IsSingleUnit, IsAllUnits, GridDayCount), `ShownUnit` (raises ShownUnitHasNoChecks), `SelectedDay`, `TrendRecords` (raises HasNoTrend, TrendCaption). |
| `IsSingleUnit`, `IsAllUnits`, `GridDayCount`, `GridHint`, `ShownUnitHasNoChecks`, `HasNoTrend`, `TrendCaption` | - | bool / int / string | Derived view state (14 or 28 days; hints; trend caption). |
| `ShowAllUnits` (command) | - | void | Selects the "All units" choice. |
| `OnSelectedUnitChoiceChanged` | `value` | void | Unless choices are being replaced: rebuilds the grid and selects the chosen unit as `SelectedUnit`. |
| `OnSelectedDayChanged` | `value` (DateTime?) | void | Highlights history rows of that day and re-marks the grid. |
| `OnGridCheckChanged` | `value` (QcCheckRow?) | void | A selection change not from the grid forgets the picked day; raises trend flags and re-marks the grid. |
| `OnHistoryChanged` | - | void | Recomputes `TrendRecords` through `QcTrend.Points`. |
| `ClearGrid` | - | void | Drops the cached site, zeroes the band totals, clears the drop-down choices (selection changes ignored) and rebuilds an empty grid. |
| `TakeSiteRead` | `loaded` (QcSiteData) | void | Stores the read (site, records by check, items by unit) before `Units` is replaced, so a selection the reset triggers never sees the previous read (WP-23). |
| `ApplyGridData` | `loaded` (QcSiteData) | void | Sets totals from `Units`, replaces the drop-down (keeping the single unit when it still exists) and rebuilds the grid. |
| `RebuildGrid` | - | void | Sets `GridDays` (14 or 28), builds `GridUnits` for all units or the chosen one, sets `ShownUnit`, marks the selection. |
| `BuildGridUnit` | `unit` (QcUnitRow), `today`, `days` (int), `showsBar` (bool) | QcGridUnit | Builds a row per check: the check's records from the cached lookup, out-of-limit flag and day cells from `QcDayGrid`; computes whether standard checks may be offered. |
| `IsOutOfLimitNow` | `item` (QcDueItem) | bool | `QcStanding.IsOutOfLimit` over the cached site records: done, and the latest value of the current period out of limit. |
| `MarkGridSelection` | - | void | Sets `IsSelected` / `SelectedDay` of every grid row from the selected check and day. |
| `SelectFromGrid` (internal) | `row` (QcGridRow), `cell` (QcDayCell?) | void | Selects the row's unit (remembering the check as pending), check and the record's day, with `_pickingFromGrid` set. |
| `OpenUnit` (private) | `unit` (QcGridUnit) | void | Switches the drop-down to that unit. |
| `AddCheckFor` (private) | `unit` | void | With edit rights opens the check editor for a new check on that unit. |
| `AddStandardChecksFor` (private) | `unit` | void | Selects the unit and runs `AddStandardChecksCommand`. |

### QualityControlViewModels.Images.cs

`ViewModels/QualityControlViewModels.Images.cs` · 60 lines

Daily QC image attachment. `QcHistoryRow` is a history entry (record plus its image series) with attach / open commands; the partial of `QualityControlViewModel` adds `AttachImageSeries`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `QcHistoryRow(record, images, owner)` | `record` (QcRecord), `images` (IReadOnlyList<ImageSeries>), `owner` (QualityControlViewModel?) | - | History row; properties `Record`, `Images`, `ImageCount`, `HasImages`, `IsPass`, `IsFail`, `IsOtherStatus`, `CanAttach` (owner can edit and no images), `IsHighlighted`. |
| `QcHistoryRow.AttachFiles` / `AttachFolder` (commands) | - | Task | Ask the owner to attach an image series from files or a folder. |
| `QcHistoryRow.OpenImages` (command) | - | Task | Opens the first attached series in the DICOM viewer window. |
| `QualityControlViewModel.AttachImageSeries` (internal) | `row` (QcHistoryRow), `folder` (bool) | Task | With edit rights, runs `ImageSeriesPicker.AddAsync` with a `SaveSeriesContext` (unit, no session, kind Test, QC record id); on save reloads the history; messages go to `NotifyUser("QC", ...)`. |

### RadiographicWorkloadViewModel.cs

`ViewModels/RadiographicWorkloadViewModel.cs` · 113 lines

The shielding design editor's radiographic workload (NCRP 147) as a child view model (`Workload`): workload distribution, patients per week, workload per patient, beam kVp and tube output, with the untouched-number tracking that keeps stored values bit for bit until their text changes (A17-07). It holds no reference to the editor; the editor recalculates its barriers on `Changed`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Changed` (event) | - | - | Raised from each input's property-changed hook, before its own PropertyChanged. |
| State properties | - | - | `WorkloadDistribution`, `PatientsPerWeekText`, `WorkloadPerPatientText` (both -> TotalWorkloadDisplay), `BeamKvpChoice` (-> BeamKvp, TransmissionSourceHint; default "Workload distribution fits"), `TubeOutputText` (-> TubeOutputHint). |
| `PatientsPerWeek`, `WorkloadPerPatient`, `TubeOutput` | - | double? | The numbers the boxes stand for: stored while untouched, else the text parsed (`ShieldingDesignEditorViewModel.ParseNumber`). |
| `BeamKvp` | - | int? | Parses the choice ("n kVp", invariant culture); null for "Workload distribution fits". |
| `TransmissionSourceHint` | - | string | Says where alpha, beta, gamma come from (NCRP 147 Table A.1 at the kVp, with a Mo-anode note, or the constants-file fits). |
| `UseDistributionFits`, `LowTubeOutput` | const | string / double | "Workload distribution fits"; 0.5 mGy/mA·min. |
| `TubeOutputHint` | - | string? | Soft warning when the tube output is above 0 and below `LowTubeOutput` (most likely a value in mGy/mAs); never blocks saving. |
| `TotalWorkloadDisplay` | - | string | Patients per week x workload per patient, "0.##" mA·min/wk, or "—". |
| `WorkloadDistributionOptions`, `BeamKvpOptions` | - | string[] | `ShieldingOptions.WorkloadDistributions`; "Workload distribution fits" then the Table A.1 kVp labels. |
| `ShowStored` | `design` (ShieldingDesign) | void | Shows a saved design's workload (numbers rounded for display, stored values kept). |
| `FillFromSource` | `patientsPerWeek`, `workloadPerPatient` (double) | void | With one source location, its non-zero workload fills in the boxes (`UntouchedNumbers.Sync`). |


### ReadingViewModel.cs

`ViewModels/ReadingViewModel.cs` · 59 lines

One reading box of a test input. Moved out of `TestSessionEditorViewModel.cs` unchanged (code review WP-36).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReadingViewModel` | `input`, `index`, `value` | - | One reading box: `Input`, `Index`, `CanEdit`, `IsReadOnly`, `Placeholder`, observable `Value`, `IsEmpty`, `IsInvalid` |
| `ReadingViewModel.OnValueChanged` | `value` | void | Tells the input a reading changed |

### ReferenceComponentEditorViewModel.cs

`ViewModels/ReferenceComponentEditorViewModel.cs` · 115 lines

Dialog view model to create or edit a component catalogue entry (X-ray detector, ultrasound transducer or NM collimator; `ReferenceComponent`): make, model, notes and the kind's schema fields split into Core/Recommended sections and Optional "More details" sections. Link fields get options from the component catalogues. Saves through `ReferenceComponents.AddComponent/UpdateComponent`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReferenceComponentEditorViewModel(dialog, kind, existing)` | `dialog` (DialogManager), `kind` (ReferenceComponentKind), `existing` (ReferenceComponent?) | - | Copies make / model / notes and builds the Core/Recommended and Optional sections of the kind's schema fields with `ReferenceFieldSections.Build` (links from `ReferenceModelEditorViewModel.DefaultLinkSource`, a `SqliteException` giving an empty list). |
| State properties | - | - | `Kind`, `IsNew`, `Title`, `Subtitle`, `Sections`, `MoreSections`, `HasMoreSections`, `Make`, `Model`, `Notes`, `ValidationMessage` (-> HasValidationMessage), `MakeError`, `ModelError`, `Result`. |
| `OnMakeChanged`, `OnModelChanged` | `value` | void | Clear the field error. |
| `BuildComponent` | - | ReferenceComponent? | Requires make and model (field errors), validates every field with `ReferenceModelSchema.Validate`, then clones the existing entry (or creates one) and writes kind, trimmed make / model / notes and all field values; null with `ValidationMessage` on error. |
| `Save` (command) | - | void | `BuildComponent`, then `Attempt` of add or update; on success sets `Result` and closes with Success. |
| `Cancel` (command) | - | void | Closes the dialog. |

### ReferenceComponentLinks.cs

`ViewModels/ReferenceComponentLinks.cs` · 20 lines

Static helper giving link options and names for fields that point at a component catalogue.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReferenceComponentLinks.OptionsFor` | `target` (ReferenceLinkTarget) | IReadOnlyList<LinkOption> | Reads the catalogue of that kind (`ReferenceComponents.GetComponents`) and returns (Uid, display name) for entries that have a Uid; empty when the target is not a component kind. |
| `ReferenceComponentLinks.NameOf` | `target`, `uid` (string) | string? | Display name of the component with that Uid (`GetComponentByUid`), null when none or the target is not a component kind. |

### ReferenceDataEditorViewModels.cs

`ViewModels/ReferenceDataEditorViewModels.cs` · 418 lines

Two editor dialogs of the Resources page. `ReferenceModelEditorViewModel` creates or edits a reference unit model (make, model, unit type, modality field sections, notes, a Performance Averages tab and, for CT, `CtProtocolsViewModel` protocols) and upgrades values stored under retired keys. `ResourceEditorViewModel` adds or edits a resource (title, sub-type, publisher, year, description, web address and a file that is copied into the library or linked). Saves go through `ReferenceDataManager`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReferenceModelEditorViewModel(dialog, modality, existing, linkSource)` | `dialog`, `modality` (string), `existing` (ReferenceModel?), `linkSource` (optional link-option function) | - | Reads unit type options of the modality group, copies fields and existing values (plus values upgraded from replaced keys via `ReferenceModelSchema.Upgrade`), builds the sections and, for CT, the protocols view model. |
| `DefaultLinkSource` (public static) | `target`, `unitType` (string?) | IReadOnlyList<LinkOption> | Component catalogue options, or for the Hybrid target the CT reference models (plus MRI models for NM PET). |
| `BuildSections` (private) | - | void | Stores the values typed so far, then rebuilds `Sections` (Core / Recommended) and `MoreSections` (Optional) for the modality and chosen unit type with `ReferenceFieldSections.Build`; links come from the link source with the current unit type. |
| `OnUnitTypeChanged` | `value` | void | Rebuilds the sections. |
| State properties | - | - | `Modality`, `IsCt`, `Protocols`, `SelectedTabIndex`, `Performance`, `Title`, `Subtitle`, `IsNew`, `UnitTypeOptions`, `HasUnitTypeChoice`, `Sections`, `MoreSections` (-> HasMoreSections), `Make`, `Model`, `UnitType`, `Notes`, `ValidationMessage`, `MakeError`, `ModelError`, `Result`; consts `BasicDetailsTab` 0, `PerformanceTab` 1, `ProtocolsTab` 2. |
| `OnSelectedTabIndexChanged` | `value` | void | Loads the performance view model when the Performance tab opens. |
| `OnMakeChanged`, `OnModelChanged` | `value` | void | Clear the field error and refresh (when the Performance tab is shown) or drop the performance view model. |
| `PerformanceInputsChanged` (private) / `RefreshPerformance` | - | void | `Performance = PerformanceAveragesViewModel.For(Modality, Make, Model, existing id)`. |
| `BuildModel` | - | ReferenceModel? | Validates make / model (back to the Basic tab), every field, and the CT protocols (to the Protocols tab); clones or creates the model, sets modality, make, model, unit type, notes, removes replaced (retired) keys, writes upgrade values and field values, applies the protocols; null with `ValidationMessage` on error. |
| `Save` (command) | - | void | `BuildModel`, then `Attempt` of `AddReferenceModel` / `UpdateReferenceModel`; sets `Result` and closes with Success. |
| `Cancel` (command) | - | void | Closes the dialog. |
| `ResourceEditorViewModel(dialog, modality, existing)` | `dialog`, `modality`, `existing` (ResourceItem?) | - | Copies the item's fields; sub-type defaults to the modality's first sub-type. |
| `ResourceEditorViewModel` state | - | - | `Modality`, `IsNew`, `DialogTitle`, `Subtitle`, `SubTypeOptions`, `Title`, `SubType`, `Publisher`, `Year`, `Description`, `Url`, `NewFile` (-> FileDisplay, HasFile, HasNewFile), `StoredPath`, `CopyIntoLibrary`, `ValidationMessage`, `TitleError`, `UrlError`, `HasFile`, `HasNewFile`, `FileDisplay`, `Result`. |
| `OnTitleChanged`, `OnUrlChanged` | `value` | void | Clear the field error. |
| `UseFile` | `path` (string) | void | Sets the new file; fills a blank title from the file name. |
| `BrowseFile` (command, async) | `anchor` (Control?) | Task | Opens the platform file picker (documents, images, all) and calls `UseFile` with the chosen local path. |
| `ClearFile` (command) | - | void | Forgets the new and stored file. |
| `Save` (command) | - | void | Validates title, file-or-URL, URL syntax (`LauncherService.TryMakeWebUri`) and that the new file exists; clones the item and sets the fields; inside `Attempt` sets `FilePath` (stored path, copy into the library via `ReferenceDataManager.CopyIntoLibrary`, or the original path) and calls `AddResource` / `UpdateResource`; closes with Success. |
| `Cancel` (command) | - | void | Closes the dialog. |
| `Blank` (private static) | `s` | string? | Trimmed text or null when blank. |

### ReferenceFieldEditors.cs

`ViewModels/ReferenceFieldEditors.cs` · 197 lines

Building blocks of the reference-data editors: one `ReferenceFieldEditor` per schema field (text / number, choice, yes-no, choice list chips, free list chips, single or multi link), the chip types and `ReferenceFieldSection`. `EffectiveValue` yields the string that is stored.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LinkOption` (record) | `Uid` (stored sync id), `Name` (shown) | - | A record a link field can point at; `ToString` returns the name. |
| `ListChoiceChip(text, isOn, changed)` | `text`, `isOn` (bool), `changed` (Action) | - | Toggle chip of a fixed-choice list; `OnIsOnChanged` calls `changed`. |
| `ListItemChip` (record) | `Value`, `Text` (strings), `IsUnresolved` (bool), `IsCheck` (bool, default false) | - | Chip of a free-list item or picked link; `Tip` explains an unresolved link or a chip to check; `CheckText` ("check: 7,5 may be one number") marks a stored number list that may hold a decimal comma (`NumberText.IsAmbiguousStoredList`: "7,5", "70 / 80 / 7,5"; WP-07), shown in place of the text. |
| `NumberCheck`, `HasNumberCheck` | - | string?, bool | Number fields (WP-07): unedited stored text with a "," that formulas do not read (`NumberText.NeedsCheck`), or typed text that `ParseTyped` finds ambiguous with a mark that is not the computer's decimal mark ("1.500" in German: "check: 1.500 is read as 1,5"). Shown under the field with a warning triangle. |
| `ReferenceFieldEditor(field, value, linkOptions)` | `field` (ReferenceField), `value` (string?), `linkOptions` (IReadOnlyList<LinkOption>?) | - | Sets up options ("—" first), selected option, choice chips or chip items (split by `ReferenceModelSchema.SplitList`) and the selected link. |
| Display properties | - | - | `Field`, `Label`, `Placeholder`, `Help`, `IsChoice`, `IsTextEntry`, `IsChoiceList`, `IsFreeList`, `IsLinkMany`, `IsLinkOne`, `HasChips`, `Options`, `ChoiceChips`, `Items`, `LinkOptions` (options not yet picked), `AllLinkOptions`, `HasNoLinkOptions`, `NoLinkOptionsText`. |
| State properties | - | - | `Value`, `SelectedOption`, `NewItem`, `SelectedLink`, `LinkToAdd`. |
| `OnValueChanged`, `OnSelectedOptionChanged`, `OnSelectedLinkChanged` | value | void | Raise `EffectiveValue`. |
| `OnLinkToAddChanged` | `value` (LinkOption?) | void | Adds the picked link as a chip, resets the picker, updates `LinkOptions` / `EffectiveValue`. |
| `AddItem` (command) | - | void | Adds the typed items that are not already present. Number lists: `NumberText.SplitTypedList` (";", new lines, and "," unless it is the computer's decimal mark), each item `NumberText.NormaliseTyped` (stored with a point); other lists split on ";" and new lines. |
| `RemoveItem` (command) | `chip` (ListItemChip?) | void | Removes the chip. |
| `ItemsChanged` (private) | - | void | Raises `LinkOptions` and `EffectiveValue`. |
| `ChipFor` (private) | `item` (string) | ListItemChip | Plain chip (number-list items shown with `NumberText.ForDisplay`), or for link fields the option's name (unresolved when the Uid is unknown). |
| `EffectiveValue` | - | string? | Choice-list: ticked chips joined; chip lists: items joined (a stored "7,5" is one chip, so it is written back unchanged); single link: selected Uid (else the typed value); Number: the stored text as it was while the shown text is unedited (the constructor shows it with `NumberText.ForDisplay`), else `NumberText.NormaliseTyped`; otherwise the trimmed value or option, null when empty or "—". |
| `ReferenceFieldSection` (record) | `Name`, `Fields` | - | Group of editors; `Header` = upper-case name. |

### ReferenceFieldSections.cs

`ViewModels/ReferenceFieldSections.cs` · 70 lines

Static helper shared by the reference model editor and the component editor (WP-32): the field sections and the check of every field. Change tracking and tab switching stay in `ReferenceModelEditorViewModel`. The templates the editors draw the sections with are `Styles/ReferenceFieldTemplates.axaml`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Build` | `fields`, `valueOf` (starting value of a field), `linksFor` (records of a link target) | (Sections, MoreSections) | Groups Core and Recommended fields (first list) and Optional fields (second list) by section into `ReferenceFieldSection`s of `ReferenceFieldEditor`s; `linksFor` is asked once per link target. |
| `All` | `sections`, `moreSections` | IEnumerable<ReferenceFieldEditor> | Every field editor in the order shown. |
| `ValidateFields` | `sections`, `moreSections` | string? | Each field's `ReferenceModelSchema.Validate` message on its `EffectiveValue`, joined by a space; null when all are valid. |
| `SafeLinks` | `source`, `target`, `unitType` | IReadOnlyList<LinkOption> | Calls the link source; a `SqliteException` is logged and gives an empty list. |

### RecoveryKeyViewModel.cs

`ViewModels/RecoveryKeyViewModel.cs` · 199 lines

Shows the recovery key to an administrator (D148), with Copy and Save to File. Two ways in: `ForNewKey` (after the first administrator signs in, the key shows at once and Done waits for "I have saved the recovery key somewhere safe") and `ForAdministrator` (Administration › Backups › Show Recovery Key…: the administrator's password first).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ForNewKey`, `ForAdministrator` | `dialog` | `RecoveryKeyViewModel` | The two entry points |
| State properties | - | - | `DialogTitle`, `Lead`, `RecoveryKey`, `IsKeyVisible`, `IsAskingForPassword`, `Password`, `HasSaved`, `IsNewKey`, `IsPrimaryEnabled`, `PrimaryText`, `CancelText`, `ValidationMessage`, `Status` |
| `Primary` (command) | - | Task | Password step: checks the password and an administrator, then reveals the key. Key step: for a new key marks it saved (`MarkRecoveryKeySaved`) and closes |
| `Copy`, `SaveToFile` (commands) | `anchor` (Control?) | Task | Clipboard; save-file picker writing `FileText` |
| `FileText` | `recoveryKey`, `computer`, `saved` | `string` | The saved file: the key and how to use it |
| `Cancel` (command) | - | void | Closes the dialog |

### ReleaseNotesViewModel.cs

`ViewModels/ReleaseNotesViewModel.cs` · 217 lines

The "What changed in your tests" panel shown after sign-in when the user's effective release differs from the one they last saw. `ReleaseNoteRow` is one modality's entry (suite version change, then the changes and change notes as bullets); `ReleaseNotesViewModel` is the read-only dialog and its factory `CreateFor`, which also decides whether to show anything. Reads `ReleaseManager` (effective release, notice-seen record, release items), `SuiteManager` versions and `SuiteDiff` / `ReleaseDiff`; writes only the "notice seen" record (`ReleaseManager.SetNoticeSeen`).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReleaseNoteRow(modality, versionChange, changes, notes)` | strings, `changes` and `notes` (IReadOnlyList<string>) | - | Row data: `Modality`, `VersionChange` ("v1 → v3", "New suite", "Suite unchanged"), `Changes` (`SuiteDiffBullets`), `Notes`, `Bullets` (changes then notes; the view draws one bullet each). |
| `ReleaseNotesViewModel(dialog, userId, releaseId, releaseName, rows)` | dialog, user id, release id / name, rows | - | Creates the panel; const `PanelTitle`, `ReportLayoutLine`; properties `Title`, `ReleaseName`, `Intro`, `Rows`, `ReleaseId`, `IsStored`. |
| `MarkSeen` | - | void | Once: `ReleaseManager.SetNoticeSeen(user, release)` and remembers it; DB / invalid-operation / IO failures are logged only (dismissing never fails). |
| `GotIt` (command) | - | void | `MarkSeen`, then closes the dialog with Success. |
| `CreateFor` (static) | `dialog`, `user` (User?), `units` (IEnumerable<Units>? default all units) | ReleaseNotesViewModel? | Returns null without a user, without an effective release, when the notice already names it, and (after storing it as seen) when there is no earlier notice, the user cannot edit (client) or no changed suite row applies to the user's modalities; otherwise returns the panel (release not stored until dismissed). Failures are logged and give null. |
| `Failed` (private static) | `e` | ReleaseNotesViewModel? | Logs a warning and returns null. |
| `BuildRows` (private static) | `oldReleaseId`, `newReleaseId`, `modalities` | List<ReleaseNoteRow> | Per modality present in the new release: skips unchanged suites (unless only the report template changed), "New suite" when there was no old version, otherwise the suite diff bullets (`SuiteDiffBullets.Build`) and the non-draft change notes of versions in between plus the report-layout line. |
| `NoteText` (private static) | `version` (SuiteVersion) | string | "Version n: note". |

### RequiredFields.cs

`ViewModels/RequiredFields.cs` · 30 lines

An editor's required-field check, used by the site and unit editors (WP-65): the footer message names every blank field in form order, and each blank field gets "Required: <label>" under it. No persistence.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `RequiredFields` (internal sealed class) | - | - | Collects the blank fields |
| `Need` | `label`, `value` (string?), `showError` (Action<string>) | `RequiredFields` (this) | Notes the field when the value is blank |
| `Message` | - | string? | "Required: " and the blank fields' labels joined with ", "; null when none |
| `ShowFieldErrors` | - | void | Calls each blank field's `showError` with "Required: <label>" (the editors call it after setting the footer message) |

### ResourceViewModels.Components.cs

`ViewModels/ResourceViewModels.Components.cs` · 122 lines

Partial of `ModalityResourcesViewModel`: the component catalogue view (X-ray detectors, transducers, collimators) of a Resources tab.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| State properties | - | - | `ComponentKind`, `ComponentsViewLabel`, `ComponentTitle`, `ComponentLower`, `ComponentPlural`, `IsComponentsView`, `Components`, `ComponentSource`, `ComponentCount`, `SelectedComponent`, `ComponentSections`, `HasSelectedComponent`, `ComponentHeader`. |
| `BuildComponentSource` | - | FlatTreeDataGridSource<ReferenceComponent> | Grid with read-only sortable Make, Model and Filled (completeness) columns. |
| `ComponentMatches` | `c`, `text` | bool | Empty text matches; otherwise make, model or any stored value contains the text. |
| `UpdateSelectedComponent` | - | void | Copies the grid selection to `SelectedComponent` and rebuilds the detail sections. |
| `BuildComponentSections` (public static) | `component` | IReadOnlyList<DetailSection> | "Component" section (make, model, type, last modified), one section per schema field section (link values shown by name) and "Other" for stored keys no longer in the schema. |
| `OpenComponentEditor` | `existing` (ReferenceComponent?) | void | Opens `ReferenceComponentEditorViewModel`; on success replaces / adds the row, selects it, updates the details and toasts. |
| `DeleteComponent` | `component` | void | Confirmation, then `ReferenceComponents.DeleteComponent(id)` and removal from the list. |

### ResourceViewModels.cs

`ViewModels/ResourceViewModels.cs` · 603 lines

The Resources page. `ResourceViewModel` hosts one `ModalityResourcesViewModel` tab per resource modality group, loading all reference models, resources and component entries in one `Loading.Run` and splitting them per tab. Each tab has a view selector (Reference Models / component catalogue / Resources), a filter box (and resource type filter), a grid, a detail pane (sections, performance averages, CT default protocols, file / URL actions) and create / edit / delete dialogs. Also declares `DetailRow` and `DetailSection`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ResourceViewModel()` | - | - | Creates dialog and toast managers (registers the editors and the document viewer), builds the tabs, selects the first and reloads. |
| `ResourceViewModel.Reload` (command, public) | - | void | `Loading.Run` of `GetReferenceModels`, `GetResources`, `GetComponents`; applies each tab's share (matched by modality name and component kind). |
| `ResourceViewModel` state | - | - | `Dialog`, `Toast`, `SelectedTab`, `Tabs`; consts `ModelsView`, `ResourcesView`. |
| `DetailRow` (record) | `Label`, `Value`, `IsEmpty` | - | A label / value pair of the detail pane. |
| `DetailSection` (record) | `Name`, `Rows` | - | Titled group; `Header` upper-cases the name. |
| `ModalityResourcesViewModel(group, page)` | `group` (ModalityGroup), `page` (ResourceViewModel) | - | Chooses the view options (General: resources only; with a component catalogue: three views), builds the three grid sources and hooks their selection events. |
| `Toasts` | - | ToastManager? | The page's toast manager. |
| View properties | - | - | `Group`, `Name`, `ModelHeader`, `ResourceHeader`, `IsGeneral`, `HasViewChoice`, `ViewOptions`, `SelectedView` (raises about 15 dependent properties), `IsModelsView`, `IsResourcesView`, `Summary`, `ListTitle`, `CreateTip`, `EditTip`, `DeleteTip`, `FilterPlaceholder`, `CreateText`, `EmptyListText`, `NoSelectionText`, `DetailTitle`, `ShowEmptyList`, `ShowNoSelection`, `CanEdit`, `NoMatches` (scans the current list), `IsCt`. |
| List / selection state | - | - | `Models`, `Resources`, `ModelSource`, `ResourceSource`, `ModelCount`, `ResourceCount`, `SubTypeFilterOptions`, `AllTypes`, `SubTypeFilter`, `FilterText` (custom property), `SelectedModel`, `SelectedResource`, `ModelSections`, `HasSelectedModel`, `HasSelectedResource`, `DetailsTabIndex`, `SelectedModelPerformance`, `SelectedModelProtocols`, `CanOpenFile`, `CanView`, `CanOpenUrl`, `FileStatus`; consts `BasicDetailsTab`, `PerformanceTab`. For a network link (`ResourceItem.IsNetworkLink`) `CanOpenFile`/`CanView` are true and `FileStatus` is "Linked from a network location" without looking for the file (WP-67 review). |
| `ClearFilter` (command) | - | void | Clears the text and resets the type filter to "All types". |
| `OnSubTypeFilterChanged`, `OnSelectedViewChanged` | `value` | void | Re-apply the filters. |
| `Load` (internal) | `models`, `resources`, `components` | void | Replaces the three lists, counts, filters and refreshes the three selections. |
| `ApplyFilters` | - | void | Sets / clears the grid filter of models, components and resources (text and sub-type) and raises `NoMatches`. |
| `ModelMatches`, `ResourceMatches`, `Matches` | model/resource, text, type | bool | Case-insensitive contains tests on the listed fields (models also on every stored value). |
| `BuildModelSource`, `BuildResourceSource` | - | FlatTreeDataGridSource | Model grid: Make, Model, Type, Filled; resource grid: Title, Type (trimmed shares), Year, File type. |
| `DeleteMessage` (public static) | `item` (ResourceItem) | string | Confirmation text depending on whether the resource has a file and whether it is in the library. |
| `OnDetailsTabIndexChanged`, `EnsurePerformance` | `value` | void | Loads the selected model's performance averages when the Performance tab opens and none is loaded. |
| `UpdateSelectedModel` | - | void | Copies the grid selection, builds the detail sections, CT read-only protocols, resets and (if that tab is open) reloads performance. |
| `UpdateSelectedResource` | - | void | Copies the grid selection. |
| `BuildSections` (public static) | `model` (ReferenceModel) | IReadOnlyList<DetailSection> | "Unit" section, one section per schema section of the model's modality / unit type, "Other" for unknown, non-protocol keys. |
| `DisplayValue` (private static) | `field`, `value` | string? | Replaces link Uids by the linked record's name (hybrid links look up reference models, others the component catalogue). Numbers: `NumberText.ForDisplay`; number lists: as stored where the decimal mark is a point, else items joined "; " with the computer's mark; a stored "7,5" list gets "(check: may be one number)" (WP-07). |
| `Row` (private static) | `label`, `value` | DetailRow | Row with an em dash and `IsEmpty` when blank. |
| `Create`, `Edit`, `Delete` (commands) | - | void | Dispatch on the current view to the model / component / resource editor or delete confirmation. |
| `ResolveSelectedFileAsync` (private) | - | Task<string?> | The selected resource's resolved file; a network link is resolved on a pool thread. |
| `OpenFile`, `OpenFolder`, `OpenUrl` (commands, async) | `anchor` (Control?) | Task | Open the resolved file (`ResolveSelectedFileAsync`), its folder or the URL through `LauncherService`; failure toasts. A file that is not an attachable type or fails to open gets a toast with a "Show in folder" button. |
| `View` (command, async) | - | Task | Resolves the file (`ResolveSelectedFileAsync`), shows it in `DocumentViewerViewModel` in a dialog and starts its load; "could not be found" toast otherwise. |
| `Confirm` (private) | `title`, `message`, `success`, `failure`, `action` | void | Destructive confirmation dialog; the Delete button runs `action` through `Try` and closes. |
| `OpenModelEditor`, `OpenResourceEditor` (private) | `existing` | void | Open the editor dialog; on success replace / add the row, update counts, select it and toast. |
| `ReplaceOrAdd` (internal static) | `list`, `existing`, `saved` | void | Replaces the edited item in place (so the row refreshes) or appends. |
| `Select` (private static) | `source`, `item` | void | Selects the row whose model is the item; errors are logged. |

### SaveSeriesViewModel.cs

`ViewModels/SaveSeriesViewModel.cs` · 467 lines

Dialog behind "Save to unit..." (DICOM Viewer) and "Add image series..." (testing dialog, Daily QC, unit Images tab). The user chooses site / unit (or the caller locks them through `SaveSeriesContext`), the series kind (test series needing a phantom confirmation, or artifact record needing a description and optionally a follow-up), a scan setting per series (with baseline marking), an optional test session and its tests, an amendment reason for a signed session, and, per series, a black-out of burned-in text. It previews what anonymisation will change and saves each ticked series through `SeriesSaver.SaveAsync` with progress and cancellation. Declares `SaveSeriesContext`, `SaveSeriesRow`, `SelectableTest`, `SessionOption`, `IssueOption`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SaveSeriesContext` (record) | `UnitId` (int), `TestSessionId` (int?), `Kind` (string?), `QcRecordId` (int?) | - | Pre-fills and locks unit, session and kind. |
| `SaveSeriesRow(series, include)` | `series` (ImportedSeries), `include` (bool) | - | One imported series row: title "modality · description", image count, `NeedsBlackout` (any slice may have burned-in text), scan setting pre-filled from the description unless it contains patient text (`DicomAnonymiser.ContainsPatientText`). |
| `SaveSeriesRow` state | - | - | `Include`, `ScanSetting`, `MarkBaseline`, `ReplacesBaselineText`, `Status`, `Blackout` (-> BlackoutDone, BlackoutText), `Title`, `Detail`, `Series`. |
| `SelectableTest(id, name)` | strings | - | Protocol test the series can be linked to; `IsSelected`. |
| `SessionOption`, `IssueOption` (records) | `(Id, Text, IsSigned, UnitType)`, `(Id, Text)` | - | Entries of the session and follow-up drop-downs (Id null = None). |
| `SaveSeriesViewModel(dialog, series, context, chosen)` | `dialog`, `series` (IReadOnlyList<ImportedSeries>), `context` (SaveSeriesContext?), `chosen` (ImportedSeries?) | - | Builds the rows (only `chosen` is ticked when given), reads all units and sites, picks the unit from the context or by matching the first slice's device serial / station name (`MatchUnit`), selects the context session and builds the preview. |
| State properties | - | - | `SelectedSite`, `SelectedUnit`, `IsTestSeries` (-> IsArtifactRecord), `IsPhantomConfirmed`, `Description`, `Notes`, `SelectedSession` (-> ShowAmendmentReason), `SelectedIssue`, `AmendmentReason`, `DescriptionError`, `AmendmentReasonError`, `PreviewText`, `ValidationMessage`, `IsSaving` (-> CanSave), `Progress`, `ProgressMaximum`; read-only `DialogTitle`, `Subtitle`, `Rows`, `Sites`, `Units`, `ScanSettingOptions`, `Sessions`, `Tests`, `Issues`, `IsContextLocked`, `CanChooseUnit`, `CanChooseKind`, `CanChooseSession`, `Kind`, `HasTests`, `Result` (ids of saved series), `InnerDialog`, `BlackoutEditor`, `CanBlackOut`; const `WaterScanSetting`. |
| `IsArtifactRecord` | get/set bool | bool | Inverse of `IsTestSeries` (radio button pair). |
| `BlackoutEditor` | get/set Func<SaveSeriesRow, Task<BlackoutPlan?>>? | - | Hook that opens the black-out editor; setting it raises `CanBlackOut`. |
| `OpenBlackoutEditor` (private) | `row` | Task<BlackoutPlan?> | Default editor: shows `BlackoutEditorViewModel` in the inner dialog and completes with its plan (null on cancel); disposes the editor. |
| `SessionOptionFor` (private static) | `s` (TestSession) | SessionOption | "date · type · Signed/status". |
| `MatchUnit` (private) | `h` (DicomHeader) | Units? | Unit whose serial equals the device serial, else whose serial or room equals the station name (trimmed, ignore case). |
| `OnSelectedSiteChanged` | `value` | void | Refills `Units` of the site (ordered) and clears an unavailable selected unit. |
| `OnSelectedUnitChanged` | `value` | void | Rebuilds scan-setting options (ACR protocol names and "Daily water" for CT, plus settings already used for the unit), sessions (drafts plus ten latest, plus the context session) and open follow-ups; resets session / issue and baseline texts. |
| `OnSelectedSessionChanged` | `value` | void | Loads the session's protocol tests (stamped suite version first, else the legacy protocol of the unit type). |
| `OnIsTestSeriesChanged` | `value` | void | Raises Kind / ShowAmendmentReason and rebuilds the preview. |
| `OnDescriptionChanged`, `OnAmendmentReasonChanged` | `value` | void | Clear the field error. |
| `OnRowChanged` (private) | `sender`, `e` | void | A scan-setting / baseline change updates the baseline text; an Include change rebuilds the preview. |
| `UpdateBaselineText` | `row` | void | Shows whether marking this row as baseline replaces an existing one (`ImageSeriesManager.BaselineFor`) or is the first. |
| `UpdatePreview` | - | void | Opens the first ticked series' first file and shows the anonymiser's removed / replaced / new-UID fields and any patient text found; read errors are shown as text. |
| `BlackOut` (command, async) | `row` (SaveSeriesRow?) | Task | Runs the editor and stores the returned plan on the row. |
| `Problem` (private) | `included` | string? | First blocking problem: no unit, nothing ticked, phantom not confirmed, artifact without description, blank scan setting, black-out missing, missing amendment reason. |
| `Save` (command, async) | - | Task | Validates, then saves each ticked series in turn through `SeriesSaver.SaveAsync` (progress by slice count, cancellable); a saved row is unticked so a retry does not repeat it; cancellation or an expected error stops with a message; success closes the dialog with `Result` set. |
| `Cancel` (command) | - | void | Cancels a running save, otherwise closes the dialog (Success when anything was saved). |

### SelectedUnitDetails.cs

`ViewModels/SelectedUnitDetails.cs` · 22 lines

Record of what the unit tabs' Details tab shows about the selected unit.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SelectedUnitDetails` (record) | `Modality`, `Make`, `Model`, `SerialNumber`, `ModelNumber`, `LocalID`, `Department`, `LastTestDate`, `CurrentTestStatus`, `NextDue`, `TestInterval`, `Notes`, `RoomNumber`, `Owner`, `Photopath`; `ServiceStatus`, `IsOutOfService`, `Location`, `SoftwareVersion`, `Manufactured`, `Installed`, `AcceptanceTest`, `ServiceContact`, `ServiceContract`; `ReferenceModelName`, `ReferenceCompleteness`, `ModelSpecs` (`WorkspaceSpecSection` list), `HasModelSpecs` | - | Display data; `NextDue` and `TestInterval` are filled in later, and so are the reference model's name, completeness and sections (`EquipmentManagerViewModel.UpdateSelectedUnitModel`, read off the UI thread). |
| `SelectedUnitDetails.For` | `unit` (Units) | SelectedUnitDetails | Copies the unit's fields with no next-due text or interval yet. |
| `SelectedUnitDetails.LastTestDateText` | `unit` | string | Last tested date in the current culture's short format, "Never" when none. |

### SeriesPickerRow.cs

`ViewModels/SeriesPickerRow.cs` · 13 lines

Row types of the series picker's flat, virtualised list.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SeriesPickerRow` (abstract record) | - | - | Base of the picker rows. |
| `SeriesRow` (record) | `Item` (ImportedSeriesItem) | - | An imported series. |
| `SliceRow` (record) | `Item`, `Index` (0-based), `Label` ("n / N · position mm") | - | A slice under an expanded series. |

### SessionEquipmentViewModel.cs

`ViewModels/SessionEquipmentViewModel.cs` · 77 lines

The testing dialog's Test Equipment tab (property `TestSessionEditorViewModel.SessionEquipment`, a `ViewModelBase`): the instruments to choose from and which were used. It holds no reference to the dialog; the dialog passes a `canEdit` function that is asked each time.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SessionEquipmentViewModel(canEdit)` | `canEdit` (Func<bool>) | - | Keeps the function. |
| `Instruments` | - | ObservableCollection<InstrumentChoiceViewModel> | Active instruments to choose from, plus any the session recorded (as they were then). |
| `HasInstruments` | - | bool | The list is not empty. |
| `InstrumentsSummary` | - | string | "No test equipment recorded for this test", "1 instrument used" or "N instruments used". |
| `CanEdit` (internal) | - | bool | Asks the dialog's function; used by `InstrumentChoiceViewModel.CanSelect`. |
| `Load` | `existing` (TestSession?), `readOnly` (bool), `testDate` (DateTime) | void | Reads `InstrumentManager.GetInstruments` through `Attempt` (a failure is logged and leaves the list empty). Adds each active instrument with its recorded snapshot (when viewing only used ones); a completed session keeps its recorded calibration. Then adds recorded instruments since retired or deleted. Raises `HasInstruments` and `InstrumentsSummary`. |
| `Evaluate` | `testDate` (DateTime) | void | Re-checks every instrument's calibration against the date. |
| `SelectUsed` | `instrumentIds` (IReadOnlySet<int>) | void | Ticks the listed instruments unless already ticked or expired (Copy previous readings). |
| `Selected` | - | List<SessionInstrument> | The ticked instruments as the session stores them. |
| `InstrumentsChanged` (internal) | - | void | Raises `InstrumentsSummary` (called when a tick changes). |

### SessionSummaryViewModel.cs

`ViewModels/SessionSummaryViewModel.cs` · 50 lines

The testing dialog's result counts (property `TestSessionEditorViewModel.Summary`, an `ObservableObject`): the Summary tab's tiles, the overall result badge and the footer's progress. The dialog hands it every test's status; it holds no reference back.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| Observable properties | - | - | `PassCount`, `FailCount`, `IncompleteCount`, `NotPerformedCount`, `RecordedCount` (tests with a value and no pass/fail judgement), `TotalCount` (notifies `DoneCount`, `ProgressText`), `OverallResult` (starts Incomplete; notifies the three `OverallIs...` flags). |
| `OverallIsPass` / `OverallIsFail` / `OverallIsIncomplete` | - | bool | `OverallResult` is Pass / is Fail / is neither. |
| `DoneCount` | - | int | `TotalCount` minus `IncompleteCount`: the footer progress bar value. |
| `ProgressText` | - | string | "<done> of <total> tests done". |
| `Update` | `statuses` (IReadOnlyCollection<string>) | void | Recounts each status, sets `TotalCount` and `OverallResult` (`TestStatus.Overall`), raises `DoneCount` and `ProgressText`. |

### SetPasswordViewModel.cs

`ViewModels/SetPasswordViewModel.cs` · 81 lines

Dialog for an administrator to set a temporary password for another account (opened by `AdminViewModel`).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SetPasswordViewModel(dialog, user)` | `dialog`, `user` (User) | - | Stores the target account. |
| State properties | - | - | `DialogTitle`, `Subtitle`, `Password`, `ConfirmPassword`, `RequirePasswordChange` (default true), `ValidationMessage`, `PasswordError`, `ConfirmPasswordError`. |
| `OnPasswordChanged`, `OnConfirmPasswordChanged` | `value` | void | Clear the field error. |
| `Save` (command) | - | void | Checks the rules (`UserManager.PasswordProblem`) and that both entries match, then `Attempt`s `UserManager.SetPassword(userId, password, requireChange)` (administrators only; hashes and updates `Users`); sets `Saved` and closes with Success. |
| `Cancel` (command) | - | void | Closes the dialog. |

### SettingsViewModel.Compute.cs

`ViewModels/SettingsViewModel.Compute.cs` · 128 lines

Settings > Compute: choose where simulation acquisitions run (Auto = GPU when available, or CPU only) and show the GPU state with "Try the GPU again". Follows `ComputeSetup.Changed` while the page is open; `Dispose` (called by `HomeViewModel` when the page is left) unsubscribes. Declares `ComputeOption`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ComputeOption` (record) | `Policy` (ComputePolicy), `Label`, `Description` | - | A menu choice; `ToString` returns the label. |
| State properties | - | - | `ComputeChoices`, `ComputeChoice` (-> ComputeChoiceDescription), `GpuStatusText`, `CanTryGpuAgain` (refreshes `TryGpuAgainCommand`), `ComputeProbeTask`. |
| `Dispose` | - | void | Stops following `ComputeSetup.Changed`. |
| `LoadComputeSettings` | - | void | Subscribes to changes, selects the current policy without saving, refreshes and, for Auto, starts the GPU probe. |
| `OnComputeChoiceChanged` | `value` | void | Unless loading: `ComputeSetup.SetPolicy` (toast on save failure), refreshes, starts the probe for Auto. |
| `TryGpuAgain` (command) | - | Task | `ComputeSetup.TryAgain()`, refresh, waits for the probe and refreshes again. |
| `RefreshWhenDone` | `probing` (Task) | Task | Awaits the probe then refreshes. |
| `OnComputeChanged` | - | void | Refreshes on the dispatcher captured when the page started following (`Dispatcher.UIThread` then; posts when called from another thread), so a page from an earlier headless test session never writes into a view another thread owns. |
| `RefreshCompute` | - | void | Sets the status text ("GPU: name" when ready) and whether Try again is allowed (unavailable or turned off, policy Auto). |

### SettingsViewModel.cs

`ViewModels/SettingsViewModel.cs` · 368 lines

The Settings page (per computer: appearance and display; per account: profile and password) plus the `ColourSwatch` card type. Appearance (mode Dark / Light / System and colour family) is applied and saved at once through `ThemeService.Apply` and `UiScaleService.Save` (display-settings.json). Display scale settings wait for Apply. The profile and password sections read and write the signed-in `User` through `UserManager`. The other partials add the Compute and Simulation sections.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SettingsViewModel()` | - | - | Reads the saved display settings into the fields (mode, colours, scale mode, size adjustment %, fixed scale %, full screen), builds the swatches and loads profile and simulation settings. |
| State properties | - | - | `Toast`, `Mode` (-> IsModeDark / IsModeLight / IsModeSystem), `Colours`, `Swatches`, `ScaleMode` (-> IsAutomaticScale, IsFixedScale, HasDisplayChanges, TextSize*), `SizeAdjustment`, `FixedScale`, `StartFullScreen`, `Username`, `AccessLevelName`, `FirstName`, `LastName`, `UserTitle`, `Role`, `Email`, `Phone`, `Office`, `PasswordChangeRequired`, `HasAccount`, `ProfileMessage`, `CurrentPassword`, `NewPassword`, `ConfirmPassword`, `PasswordMessage`; const `AutomaticScaleMode`, `FixedScaleMode`. |
| `ScaleModes`, `ThemeHint`, `Version`, `DataFolder`, `DatabasePath`, `SettingsFile` | - | - | Read-only lists and texts (version from the assembly informational version without build metadata). |
| `SetMode` (command) | `mode` (string?) | void | Sets the mode from a segment name (normalised). |
| `SelectColours` (command) | `colours` (string?) | void | Sets the colour family from a swatch card (ignored when blank). |
| `RebuildSwatches` | - | void | Recreates one `ColourSwatch` per colour family in the variant being shown. |
| `OnModeChanged`, `OnColoursChanged` | `value` | void | Rebuild / re-select swatches and `ApplyAppearance`. |
| `ApplyAppearance` | - | void | Applies the theme and stores mode and colours in the display settings file. |
| `TextSize` / `TextSizeMinimum` / `TextSizeMaximum` / `TextSizeText` | get/set | double / string | The one Text size slider: size adjustment 70-150 % (automatic scale) or fixed scale 50-200 %. |
| `SizeAdjustmentText`, `FixedScaleText`, `CurrentScaleText` | - | string | Percent texts; current scale notes an `OLYMPUS_UI_SCALE` override. |
| `HasDisplayChanges` | - | bool | True when the scale mode, either scale value (tolerance 0.004) or the full-screen choice differs from the saved settings. |
| `ApplyDisplay` (command) | - | void | Writes the clamped scale override / multiplier and full-screen choice, saves the file, refreshes the change flags and toasts. |
| `ResetDisplay` (command) | - | void | Back to automatic, 100 %, full screen on; then `ApplyDisplay`. |
| `LoadProfile` (private) | - | void | `Loading.Run("your account")` of `UserManager.GetUser`, filling the profile fields (falling back to the current user). |
| `SaveProfile` (command) | - | void | `Attempt`: re-reads the account, sets name, title, role, email, phone and office (blank -> null) and `UserManager.UpdateUser`; on success raises `UserAuthentication.NotifyCurrentUserUpdated` and toasts. |
| `ChangePassword` (command) | - | void | Requires the current password, a valid new password (`UserManager.PasswordProblem`) and a matching confirmation; `Attempt` of `UserManager.ChangePassword`; clears the fields and the reset flag. |
| `OpenDataFolder` (command, async) | `anchor` (Control?) | Task | Opens the data folder through `LauncherService`; failure toast. |
| `Notify` (private) | `message`, `success` | void | `NotifyUser("Settings", ...)`. |
| `Blank` (private static) | `s` | string? | Trimmed text or null when blank. |
| `ColourSwatch(name, background, surface, accent, selected)` | name and three brushes, `selected` (bool) | - | Card of one colour family; `IsSelected` outlines it. |
| `ColourSwatch.For` (internal static) | `family`, `theme` (ThemeDefinition?), `selected` | ColourSwatch | Builds the swatch from the theme's WindowBackground, SurfaceRaised and Accent / Primary colours. |
| `ColourSwatch.Pick` (private static) | `theme`, `keys` | IBrush | First key that parses as a colour, else transparent. |

### SettingsViewModel.Simulation.cs

`ViewModels/SettingsViewModel.Simulation.cs` · 58 lines

Settings > Simulation workspace: which workspace layout a study opens in (saved at once per account through `UserSimulationSettingsManager`). Shown for non-client accounts. Declares `WorkspaceOption`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `WorkspaceOption` (record) | `Layout` (SimulationLayout) | - | Menu entry with `Label` and `Description` from `SimulationLayouts`. |
| State properties | - | - | `CanUseSimulation`, `WorkspaceOptions`, `DefaultWorkspace` (-> DefaultWorkspaceDescription). |
| `LoadSimulationSettings` | - | void | For non-client accounts loads the storage and compute sections and reads the saved layout via `Loading.Run`. |
| `OnDefaultWorkspaceChanged` | `value` | void | Unless loading, `Try`s `UserSimulationSettingsManager.SetLayout` with a toast. |

### SettingsViewModel.SimulationStorage.cs

`ViewModels/SettingsViewModel.SimulationStorage.cs` · 147 lines

Settings > Simulation storage: shows the simulation cache folder and its size (computed on the pool), edits the cache quota and stage-cache cap in GB (saved at once to simulation-settings.json through `SimulationStorageSettings`) and clears the cache after a confirmation.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| State properties | - | - | `SimulationDialog`, `SimulationCacheFolder`, `SimulationCacheSizeText`, `SimulationQuotaGb`, `SimulationStageCapGb`, `IsClearingSimulationCache` (refreshes the clear command), `SimulationLimitMinimumGb`, `SimulationLimitMaximumGb`, `SimulationStorageTask`. |
| `LoadSimulationStorage` | - | void | Reads the settings into the two GB fields (without saving) and starts the size refresh. |
| `Gb` (private static) | `bytes` (long) | decimal | Bytes to GiB rounded to one decimal. |
| `RefreshSimulationStorageAsync` | - | Task | Works out the cache and stage-results sizes on the pool and shows "total, of which stage results" or an error text. |
| `CacheSizes` (private static) | `store` | (long, long) | Sizes, or (-1, 0) after a logged IO / access error. |
| `OnSimulationQuotaGbChanged`, `OnSimulationStageCapGbChanged` | `value` | void | Save the settings. |
| `SaveSimulationStorage` | - | void | When both values are set and not loading, converts GB to bytes and saves; toast on failure. |
| `OpenSimulationCacheFolder` (command, async) | `anchor` (Control?) | Task | Creates and opens the folder; failure toast. |
| `CanClearSimulationCache` | - | bool | Not already clearing. |
| `ClearSimulationCache` (command) | - | void | Confirmation dialog; the primary button starts `ClearSimulationCacheNowAsync`. |
| `ClearSimulationCacheNowAsync` (internal) | - | Task | Clears the cache on the pool through `TryAsync`, toasts the freed size and refreshes the size text. |

### ShieldingDesignEditorChoices.cs

`ViewModels/ShieldingDesignEditorChoices.cs` · 49 lines

Small record and item types used by the shielding design editor's drop-downs, menus and source checklist.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ZoneChoice` (record) | `Id` (string?), `Name` (string) | - | Entry of a wall's "adjacent area" drop-down; null Id = detect automatically. |
| `SymbolMenuItem` (record) | `Kind`, `Name`, `Icon` (LucideIconKind) | - | A symbol in the Symbols menu. |
| `SymbolMenuGroup` (record) | `Title`, `Items` | - | A section of the Symbols menu. |
| `SourceChoice(id, label, included, toggled)` | `id`, `label` (strings), `included` (bool), `toggled` (Action<SourceChoice>) | - | One source in the selected barrier's "Sources" checklist; `IsIncluded` is observable and `OnIsIncludedChanged` calls `toggled(this)`. |

### ShieldingDesignEditorViewModel.CalculationMethod.cs

`ViewModels/ShieldingDesignEditorViewModel.CalculationMethod.cs` · 147 lines

Partial of the shielding design editor: the calculation method (NCRP 147 radiographic, CT DLP, nuclear medicine TG-108, or outside designer / no calculation) and the inputs that depend on it. Exposes method flags, column headers, nuclide and source-transmission helpers, the beam kVp choice and tube output, and switches defaults when the method changes. `MethodInputs` (`ShieldingMethodInputsViewModel`) holds the CT / NM / outside-designer inputs and recalculates the barriers when one changes.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `MethodInputs` | - | ShieldingMethodInputsViewModel | CT, NM and outside-designer inputs (created in the constructor). |
| `Workload` | - | RadiographicWorkloadViewModel | The radiographic workload (created in the constructor; `Changed` recalculates). |
| `IsOutsideMethod`, `IsNmMethod`, `IsCtMethod`, `IsRadiographicMethod` | - | bool | Effective method (`ShieldingOptions.EffectiveCalculationMethod`) equals outside / nuclear medicine / CT / radiographic. |
| `MethodColumnHeader`, `RequiredColumnHeader`, `DesignGoalHeader` | - | string | Barrier table headings that depend on the method ("SPECIFIED", "METHOD", "PRESHIELDING / K1 SEC", "REQUIRED (DESIGNER)", "P (mSv/wk)" or "P (mGy/wk)"). |
| `NuclideOptions`, `DefaultNuclide` | - | list / string | Nuclide names; "F-18" for PET units, "Tc-99m" otherwise. |
| `SelectedSourceBodyTransmissionText` | get/set string? | string? | Selected source's body transmission as text; the setter keeps a number in (0, 1] and otherwise stores null (the nuclide's default) and, for a typed value, shows `BodyTransmissionProblem` in the footer (a valid value or a blank box clears it), then raises the property. |
| `SelectedSourceBodyTransmissionHint` | - | string | "0.64 (F-18 default)" or "Nuclide default". |
| `SelectedSourceActivityMciDisplay` | - | string | "= n mCi" from MBq / 37 for a source with activity. |
| `OnCalculationMethodChanged` | `value` | void | For CT (not read-only) fills blank head / body DLP, contrast repeat % and kVp with NCRP 147 typical values; pushes the method flags to every barrier row; for NM fills default nuclides; recalculates. |
| `FillDefaultNuclides` (private) | - | void | Sets the default nuclide on source locations that have none. |
| State properties | - | - | `Status` (-> IsStatusApproved), `Designer`, `Notes`, `ValidationMessage`. |
| `KvpLabel` (static) | `kvp` (int) | string | "100 kVp". |

### ShieldingDesignEditorViewModel.cs

`ViewModels/ShieldingDesignEditorViewModel.cs` · 355 lines

Main partial: the `ShieldingEditorMode` enum, the editor class declaration (derives `PageViewModel`), core fields and observable properties, the barrier/tool/symbol commands, validation and the CT/NM calculation adapters plus number helpers. The editor is a full-page two-tab editor (Floorplan tab 0, Details tab 1) opened by `ShieldingViewModel`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ShieldingEditorMode` | - | - | enum: Create, View, Edit. |
| `ShieldingDesignEditorViewModel` (class) | - | - | The editor view model (partial across State/Tools/Exports/FloorplanSync/CalculationMethod/Page files). |
| State properties | - | - | `Mode` (notifies read-only/title/button flags), `Name`, `RevisionText`, `DesignType`, `CalculationMethod` (notifies method flags and notes), `SelectedTabIndex`, `FloorplanPreview`, `UnderlayImage`, `Tool`; constants `FloorplanTab`=0, `DetailsTab`=1; `IsSetScaleTool`. |
| `AddBarrier` (command) | - | void | Adds a manual secondary lead barrier named "Barrier N" with design goal 0.02; `UpdateRowLocks()`. |
| `RemoveBarrier` (command) | `row` (BarrierRowViewModel?) | void | Removes the row only when it is not linked to a drawn wall. |
| `SwitchToEdit` (command) | - | void | Not for a locked (Approved) design (`CanSwitchToEdit`); Mode = Edit and `MarkSaved()` so dirty tracking restarts. |
| `CancelTool` | - | bool | Escape handler: Set Scale -> `DrawingImport.CancelScale()`, other tools -> Select; false when already on Select. |
| `SetTool` (command) | `tool` (string?) | void | Parses the enum name; in view mode only Pan is allowed (otherwise Select). |
| `DeleteSelectedItem` (command) | - | void | Edit mode: removes the selected wall/zone (clearing `AdjacentZoneId` on walls pointing at it)/source (via `RemoveSource`)/item, then clears selection. |
| `InsertSymbol` (command) | `kind` (string?) | void | Arms the Insert tool with a catalogue kind. |
| `InsertImage` (async command) | `anchor` (Control?) | Task | Picks an image, saves it as PNG to `GlobalConfig.assetPath_Shielding` (`item_<guid>`), sets `InsertImagePath`, `InsertKind=Image`, Insert tool; shows a validation message when copying fails. |
| `RotateSelected` (command) | `degrees` (string?) invariant number | void | `FloorplanCanvas.RotateBy(item, d)`. |
| `MirrorSelected`, `DuplicateSelected` (commands) | - | void | Toggle `Mirrored`; clone offset by 0.5 m and select the copy. |
| `AlignWallLabel`, `LevelWallLabel`, `ResetWallLabel` (commands) | - | void | Set wall label rotation to along-wall angle / 0 / reset. |
| `ArrangeSelected` (command) | `where` (string?) "Back" or front | void | Moves the selected item to the start or end of `Floorplan.Items`. |
| `OpenFloorplanTab` (command) | - | void | Selects the floorplan tab. |
| `Validate` | `revision` (out int?), `patients`, `workload` (out double?) | string? - first error or null | Checks name, revision (whole number >= 0), patients/workload/tube output/CT inputs non-negative numbers, contrast percent 0-100, then each barrier's own `Validate()`. |
| `OnBarriersChanged` | `sender`, `e` | void | Unsubscribes removed rows, pushes method flags (CT/NM/Outside) to and subscribes new rows, raises count properties, recalculates. |
| `CalculateCt` | `row`, `wall` (FloorplanWall?) | BarrierResult | `CtShieldingCalculator.Calculate` with the CT workload inputs, kVp, the row's material/distance/occupancy/goal/primary flag and the floorplan CT shares. |
| `CalculateNm` | `row`, `wall` | BarrierResult | `NmShieldingCalculator.Calculate`; drawn walls use per-source distances, hand-entered rows put all sources at the row's distance. |
| `ParseNumber` (internal static) | `text` (string?) | double? | Current culture then invariant culture; null when blank or unparsable. |
| `Format` (internal static) | `value` (double?) | string? | "0.###" in current culture. |
| `DefaultDistributionFor` | `modality` (string?) | string | Default workload distribution name per modality (mammo, cath lab, fluoro, X-ray room, else Other). |

### ShieldingDesignEditorViewModel.Exports.cs

`ViewModels/ShieldingDesignEditorViewModel.Exports.cs` · 235 lines

Partial of the shielding design editor: exports (floorplan PNG, PDF report), the design snapshot, floorplan image import / removal, and Save / Cancel.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ExportFloorplanPng` (command, async) | `anchor` (Control?) | Task | Renders the floorplan (with the underlay, grid per the Grid toggle) and saves it via `ExportService.SaveAsync`; message when nothing is drawn; failures go to `ValidationMessage` through `AttemptAsync`. |
| `GenerateReport` (command, async) | `anchor` (Control?) | Task | Ignored while exporting. Takes the current snapshot and a grid-free image on the UI thread, then builds the PDF on the pool (`ShieldingReportService.GeneratePdf` with the practice letterhead) and saves it; sets `IsExporting` around it; message on success or failure. |
| `CurrentRevision` (private) | - | int? | Parsed revision text (current culture), else the stored revision. |
| `CurrentDesignSnapshot` (internal) | - | ShieldingDesign | Syncs barriers from the floorplan when editable, then builds a new `ShieldingDesign` (id, unit and dates from the live design) with `ApplyTo` and the lenient numbers: name default "Untitled design", a revision that is not a number keeps the stored one, a number that is not one is null. Carries no floorplan files. Does not touch the live design. |
| `ApplyTo` (private) | `ShieldingDesign target, string? name, int? revision, double? patients, double? workload` | void | The one mapping from the form to a design, used by `Save` (validated values, onto a copy) and `CurrentDesignSnapshot` (lenient values, onto a fresh instance): every design field and the barrier models. Leaves id, dates and floorplan files as `target` has them. |
| `ImportFloorplanImage` (command, async) | `anchor` | Task | Picks an image through `ImageService`, forgets any PDF drawing, sets it as the underlay and refreshes the preview. |
| `RemoveFloorplanImage` (command) | - | void | Removes the underlay and stored image and refreshes the preview. |
| `Save` (command) | - | void | Validates (`Validate`), syncs the barriers, writes the form onto `_design.Clone()` with `ApplyTo`, refuses with `ShieldingManager.ApprovedLockMessage` when the stored design is Approved (D127, before any file is written), writes the floorplan files onto the copy (`SaveFloorplanFiles`), then `Attempt`s `ShieldingManager.AddDesign` / `UpdateDesign` with the copy. On success the copy replaces the live design (`_design`), the header line is refreshed, the state is marked saved and the editor closes with saved = true. On any failure the live design and the form stay as they were and `UndoFloorplanFiles` puts the files back. |
| `Cancel` (command) | - | void | `RequestClose()` (asks first when there are unsaved changes). |

### ShieldingDesignEditorViewModel.FloorplanSync.cs

`ViewModels/ShieldingDesignEditorViewModel.FloorplanSync.cs` · 226 lines

Partial of the shielding design editor: keeps the barrier table in step with the drawn floorplan and handles floorplan files. Each wall of the drawing maps to a `BarrierRowViewModel` (matched by `WallId`); distance, adjacent area, occupancy and goal come from the drawing, while hand-entered rows are untouched.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `OnFloorplanChanged` (private) | - | void | Handler of the floorplan change tracker (any change of any wall, zone, item, source or setting). Unless re-entrant: syncs linked sources, default nuclides, zone and wall-source choices, barrier rows, and raises about 15 dependent properties and the result card / link state notifications. |
| `SyncBarriersFromFloorplan` (private) | - | void | Creates or updates one row per wall (name, type, material, thickness, use factor, preshielding, secondary kerma, notes, distance, adjacent zone area / occupancy / goal), removes rows whose wall is gone, copies a single source's workload into the workload fields, updates read-only locks and recalculates. |
| `RebuildZoneChoices` (private) | - | void | "Auto-detect" plus the drawn zones; replaces the list only when it differs. |
| `UpdateRowLocks` (private) | - | void | Row read-only = editor read-only or row linked to a wall; spec read-only = editor read-only. |
| `RefreshPreview` (private) | - | void | Renders the floorplan bitmap (`FloorplanRenderer.RenderToBitmap`) or falls back to the underlay / stored image; render errors are logged. |
| `SaveFloorplanFiles` (private) | `ShieldingDesign target, List<WrittenFile> written` | string? | Null when it worked, else the message `Save` shows (and stops). When the underlay changed writes it to Assets/Shielding and stores its path on the drawing (a failed underlay write keeps the old path and leaves the underlay-changed flag set, reported through `Attempt`); refreshes the preview and writes the floorplan image path onto `target` (a failure also stops the save); sets `target.FloorplanData` to the floorplan JSON unless there is neither drawing nor underlay. Every file written is noted in `written` through `WritePng`. |
| `WritePng` (private static) | `Bitmap, string name, List<WrittenFile>` | string | `ImageService.SavePng` into Assets/Shielding, first keeping the bytes of a file of that name so a failed save can restore it. |
| `UndoFloorplanFiles` (private) | `List<WrittenFile>, string? underlayPath, bool underlayChanged` | void | After a failed save: deletes the files the save created, restores the bytes of those it overwrote (never deletes a file that existed before), and gives the drawing its underlay path and changed flag back. |
| `ReuseName` (private static) | `storedPath` (string?), `prefix` (string) | string | File name stem of an existing stored path (so re-saving overwrites), else `prefix_<guid>`. |

### ShieldingDesignEditorViewModel.LeadSpecification.cs

`ViewModels/ShieldingDesignEditorViewModel.LeadSpecification.cs` · 20 lines

Partial of the design editor: the hint under the barrier table for a lead specification on a non-lead barrier (D125).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LeadSpecificationHintText` | get | string? | "<barrier names>: " + `LeadSpecification.Hint` for the rows with `HasLeadSpecificationHint`; null when none. Raised by `OnRowPropertyChanged` and `OnBarriersChanged`. |

### ShieldingDesignEditorViewModel.Page.cs

`ViewModels/ShieldingDesignEditorViewModel.Page.cs` · 213 lines

Partial of the shielding design editor: the editor as a page of the Shielding page (header title / line, status chip, delete button text, selected barrier verdict) and leaving with unsaved changes (Save, Discard, Cancel), which implements the page's leave guard.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| State properties | - | - | `Closed` (Action<bool>? set by the page), `IsClosed`, `IsConfirmingClose`, `DesignId`, `HeaderTitle`, `HeaderLine`, `IsStatusApproved`, `DeleteItemText`, `IsSelectedWallNotEnough`, `IsSelectedWallSufficient`, `HasSelectedWallVerdict`, `SelectedWallVerdict`, `HasUnsavedChanges`, `CloseSaveText`. |
| `HeaderLine` | - | string | "Revision n · method · saved <local time>" with what is known. |
| `DeleteItemText` | - | string | "Delete Door / Window / Barrier / Area / Source / Text / Image / Symbol" for the selected floorplan item. |
| `SelectedWallRow` (private) | - | BarrierRowViewModel? | The barrier row of the selected wall. |
| `NotifyResultCard` (private) | - | void | Raises the four verdict properties. |
| `HasUnsavedChanges` | - | bool | Editable, not closed and `_savedState` differs from `CurrentState()`. |
| `RequestClose` | `afterClose` (Action?) | void | Closes at once without changes; otherwise shows "Save your changes?" with Save / Discard / Cancel; while the question is up a later request only replaces the after-close action. |
| `SaveAndClose` (internal) | - | void | Runs `Save`; if it did not close (validation), drops the pending after-close action. |
| `DiscardAndClose` (internal) | - | void | Closes without saving. |
| `KeepEditing` (internal) | - | void | Stays in the editor; forgets the pending action. |
| `MarkSaved` (private) | - | void | Takes the current state as the saved state. |
| `Close` (private) | `saved` (bool) | void | Once: marks closed, calls `Closed(saved)` (or closes the dialog), then runs the after-close action. |
| `CurrentState` (private) | - | string | Comparable text: the design snapshot without dates as JSON (named float literals allowed), the floorplan JSON and a "drawing changed" marker. |

### ShieldingDesignEditorViewModel.Revision.cs

`ViewModels/ShieldingDesignEditorViewModel.Revision.cs` · 46 lines

Partial of the shielding design editor: the lock on an Approved design (D127).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `IsLocked` | - | bool | The design was stored as Approved or Archived when the editor opened it (set in the constructor). |
| `ShowEditButton` | - | bool | View mode and not locked (the header's Edit button). |
| `RevisionCreated` | - | Action<int>? | Set by the Shielding page: opens the new revision in place of this editor. |
| `IsStoredApproved` (private static) | `design` | bool | Stored (has an ID) and status Approved. |
| `CanSwitchToEdit` / `CanStartNewRevision` (private) | - | bool | Not locked / locked. |
| `NewRevision` (command) | - | void | Locked only; `Attempt(ShieldingManager.NewRevision)` (message on failure), then `RevisionCreated(newId)`, or an info message naming the new revision when nothing is set. |

### ShieldingDesignEditorViewModel.State.cs

`ViewModels/ShieldingDesignEditorViewModel.State.cs` · 312 lines

One partial of `ShieldingDesignEditorViewModel`: the constructor, the floorplan/CAD selection state, display strings and option lists. The constructor builds the draft `ShieldingDesign` (new or loaded), the `FloorplanModel`, `MethodInputs`, `DrawingImport`, loads barrier rows (with `_suppressSync` set), loads the underlay and stored images, creates the `FloorplanChangeTracker`, then rebuilds zone choices, syncs barriers from the drawing, recalculates, refreshes the preview and calls `MarkSaved()`. A stored Approved design sets `IsLocked`, opens in View mode even when Edit was asked, and shows `ShieldingManager.ApprovedLockMessage` as the info message (D127). Used by `ShieldingViewModel` when a design is opened. Nothing is persisted here.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ShieldingDesignEditorViewModel` (ctor) | `mode` (ShieldingEditorMode), `site` (Sites), `unit` (Units), `design` (ShieldingDesign?) - null for a new design, `dialog` (DialogManager) | - | Builds `UnitDisplay`; creates `_design` (new design bound to the unit when null); `Floorplan` from `design.FloorplanData` JSON; `MethodInputs` (Changed -> Recalculate); `DrawingImport` with callbacks (read-only check, underlay width, rescale, showPage that sets `UnderlayImage` and `_underlayChanged`, setTool, showError into `ValidationMessage`); subscribes `Barriers.CollectionChanged`. New design: revision 1, status Draft, first design type, designer = current user's name, default workload distribution and calculation method for the unit modality. Existing: copies every field into the text/choice properties (BeamKvpChoice falls back to `UseDistributionFits` when kVp is not an NCRP table value; CT kVp falls back to NCRP default) and adds `BarrierRowViewModel.From` rows with `_suppressSync`. Loads underlay (`ImageService.TryLoad(Floorplan.UnderlayPath)`) and stored floorplan image; creates `_tracker`; then `RebuildZoneChoices`, `SyncBarriersFromFloorplan`, `UpdateRowLocks`, `Recalculate`, `RefreshPreview`, `MarkSaved`. |
| `OnToolChanged` | `value` (FloorplanTool) | void | Leaving the Set Scale tool clears `DrawingImport.MeasuredScaleLength` and `ScaleMessage`. |
| `OnDrawingImportPropertyChanged` | `sender`, `e` (PropertyChangedEventArgs) | void | Raises `ToolHint` change when `DrawingImport.IsScaleMeasured` changes. |
| `RebuildWallSourceChoices` | - | void | Builds the (Id, Label, Included) list of all floorplan sources for the selected wall (empty when no wall is selected); returns without touching the collection when it equals the current choices; else `ReplaceAll` with new `SourceChoice` items wired to `OnSourceChoiceToggled`. |
| `OnSourceChoiceToggled` | `choice` (SourceChoice) | void | No-op without a selected wall or in read-only mode. If every box would be unticked, re-ticks the one just toggled (a barrier needs one source). Otherwise sets `wall.SourceIds` to the ticked ids, or null when all sources are ticked, and raises `SelectedWallSourcesDisplay`. |
| `SelectedSourceKindName` | get/set string? | string? | Getter: display name of the selected source's kind. Setter: maps the display name back to a kind and assigns `SelectedSource.Kind` when different, then raises change. |
| `SelectedWallSourcesDisplay` | get | string | "All sources (k)" or "k of n sources" for the selected wall; "—" with no wall. |
| `NewSourceKind` | get | string | Source kind the Source tool adds: CT isocentre for CT, NM source location for nuclear medicine, otherwise X-ray tube. |
| `ShowWallSourceChoices`, `HasSeveralSources` | get | bool | True when a wall is selected and more than one source exists / more than one source exists. |
| `Title`, `Description`, `PrimaryButtonText`, `CancelButtonText` | get | string | Mode-dependent header strings (Create/Edit/View; Close vs Cancel). |
| Derived flags | get | bool | `HasBarriers`, `BarrierCountDisplay`, `IsReadOnly` (Mode==View), `IsEditable`, `IsViewMode` (same as IsReadOnly), `HasValidationMessage`, `HasInfoMessage` (info present and no validation message), `HasFloorplanPreview`, `HasUnderlay`, `CanRemoveFloorplanImage`, `HasFloorplanContent`, `ShowCalculationMethod`. |
| Option arrays | get | string[] | `DesignTypeOptions`, `CalculationMethodOptions`, `StatusOptions`, `BarrierTypeOptions`, `MaterialOptions` (from `ShieldingOptions`), `AreaTypeOptions` (Controlled/Uncontrolled), `SourceKindNames`. |
| State properties | - | - | `DrawingImport`, `Floorplan`, `Barriers`, `ZoneChoices`, `SelectedWallSourceChoices`, `UnitDisplay`; observable: `InsertKind`, `InsertImagePath`, `SelectedFloorplanItem` (notifies ~25 dependent selection/display properties), `SnapToGrid`, `ShowDistances`, `ShowGrid`, `InfoMessage`, `IsExporting`, `CursorText`. |

### ShieldingDesignEditorViewModel.Tools.cs

`ViewModels/ShieldingDesignEditorViewModel.Tools.cs` · 367 lines

Partial of the design editor holding CAD tool flags, selection-dependent display strings, source-location linking, the calculation driver and the barrier-row/wall write-back. `Recalculate` runs for every input change and recalculates all barrier rows with the method for the design (outside / nuclear medicine / CT / NCRP 147 Archer). No DB access.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `IsSelectTool`, `IsWallTool`, `IsDoorTool`, `IsWindowTool`, `IsZoneTool`, `IsSourceTool`, `IsPanTool`, `IsInsertTool` | get | bool | One flag per `FloorplanTool` for toolbar toggle state. |
| `SetGridSize` (command) | `metres` (string?) - invariant-culture number | void | Parses; ignores invalid or <= 0; sets `Floorplan.GridSize` and turns `SnapToGrid` on. |
| `SymbolGroups` (static) | - | IReadOnlyList<SymbolMenuGroup> | Symbols menu built once from `FloorplanSymbols.All` (excluding group "Annotation"), grouped, with the Lucide icon parsed from the symbol's icon name (fallback Shapes). |
| `InsertDisplay` | get | string | Name of the symbol selected for Insert, or "Insert". |
| `CanUseAsSourceLocation`, `IsSourceLocation`, `SelectedSourceLinkDisplay`, `IsSelectedSourceLinked` | get | bool/string? | Whether the selected symbol can/does carry a linked source; text "Moves with the X" for a selected linked source. |
| `UseAsSourceLocation` (command) | - | void | Edit mode only: `Floorplan.LinkSource(selected symbol)` then `NotifyLinkState`. |
| `UnlinkSource` (command) | - | void | Edit mode: clears `LinkedItemId` on the selected source (or the selected symbol's linked source). |
| `NotifyLinkState` | - | void | Raises the four link-related property changes. |
| `SelectedElement` and `IsElementSelected`/`IsSymbolSelected`/`IsTextSelected`/`IsImageSelected`/`SelectedElementTitle` | get | FloorplanItem? / bool / string | Typed views of `SelectedFloorplanItem`. |
| `OnSelectedFloorplanItemChanged` | `value` (object?) | void | Turns on AutoFit for a selected text box in edit mode; rebuilds the wall source checklist; raises source-related and link-state notifications. |
| `ToolHint` | get | string | Hint text for the active tool (Set Scale text depends on `DrawingImport.IsScaleMeasured`; Insert text depends on `InsertKind`). |
| `SelectedWall`/`SelectedZone`/`SelectedSource`, `IsWallSelected`/`IsZoneSelected`/`IsSourceSelected`/`IsNothingSelected` | get | typed / bool | Type tests on the selection. |
| `SelectedWallZoneChoice` | get/set ZoneChoice? | ZoneChoice? | Adjacent-area choice of the selected wall (falls back to first choice "Auto-detect"); setter writes `wall.AdjacentZoneId`. |
| `SelectedWallDistanceDisplay`, `SelectedWallLengthDisplay`, `SelectedWallAreaDisplay`, `SelectedZoneGoalDisplay`, `SelectedSourceWorkloadDisplay` | get | string | Formatted strings for the properties pane (distance incl. occupied point offset; wall length; adjacent zone with T and P; zone design goal; source workload patients x workload). |
| `SelectedWallAdditionalDisplay`, `SelectedWallRequiredDisplay` | get | string | Looks up the barrier row linked to the selected wall and shows its long additional/required display, else "—". |
| `OnModeChanged` | `value` | void | `UpdateRowLocks()`. |
| `CalculationStatus`, `HasCalculationStatus` | - | string? / bool | Summary of rows that failed to calculate. |
| `ConstantsFilePath`, `BarrierMethodNote`, `PreshieldingOptions`, `SecondaryKermaOptions` | get | string / string[] | Constants file path; method-specific note under the barrier table; option lists from `ShieldingConstantsService` and `NcrpTable47`. |
| `ReloadConstants` (command) | - | void | `ShieldingConstantsService.Reload()`, raises `PreshieldingOptions`, recalculates. |
| `Recalculate` | - | void | Re-entrancy guarded (`_recalculating`). Parses patients/workload; for each barrier row finds its wall and computes the result: outside design -> `OutsideDesign.RequirementFrom`; NM -> `CalculateNm`; CT -> `CalculateCt`; else `ArcherCalculator.Calculate(BarrierInputs ...)` with the row's parsed distance/occupancy/use factor/goal/preshielding, `BeamKvp`, tube output and the floorplan's combined sources. Calls `row.ApplyResult`, counts failures, sets `CalculationStatus` ("n of m barrier(s) not calculated - first problem"), raises the selected-wall displays and `NotifyResultCard()`. |
| `OnRowPropertyChanged` | `sender`, `e` | void | For linked rows writes the edited field back to the wall; recalculates when the property is an input property. |
| `WriteBackToWall` | `row` (BarrierRowViewModel), `property` (string?) | void | Skipped in read-only mode or while `_suppressSync`. Finds the row's wall and, with `_suppressSync` set, copies Thickness / Material / Preshielding / PreshieldingCustomText / SecondaryKerma to the wall. |
| `OnSelectedTabIndexChanged` | `value` (int) | void | Refreshes the floorplan preview when the Details tab is shown. |

### ShieldingLeadEquivalentReviewViewModel.cs

`ViewModels/ShieldingLeadEquivalentReviewViewModel.cs` · 176 lines

The lead-equivalent review list dialog (a viewer, Close only), opened from the Shielding page's banner: the listed barriers (possibly under-shielded first), the designs with affected barriers (Recalculate for a draft, the reason otherwise) and the verifications whose snapshot is a lead equivalent the correction changes. Loads with `Loading.Run`; a failed load shows the load error, not the empty list.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ShieldingLeadEquivalentReviewViewModel` (ctor) | `dialog` (DialogManager), `recalculated` (Action?) | - | Loads the list; `recalculated` runs after a Recalculate that changed something (the page refreshes). |
| State properties | - | - | `Barriers`, `Designs`, `Verifications`, `LeadSpecifications` (row collections; read-only, D125), `RadionuclideData`, `ThicknessTexts` (read-only, "Thickness text re-read", D126), `HasBarriers`, `HasDesigns`, `HasVerifications`, `HasLeadSpecifications`, `HasRadionuclideData`, `HasThicknessTexts`, `ShowEmpty`, `Message` (footer). |
| `NotDraftReason` (static) | `status` (string?) | string | "<Status> designs change only through the normal edit". |
| `Read` / `Apply` (private) | - / snapshot | - | `LeadEquivalentReview.ScanAllDesigns`, `ScanVerifications`, `LeadSpecificationReview.ScanVerifications`, `RadionuclideDataReview.Scan`, `ThicknessTextReview.Scan` and the designs they name; then the row lists. |
| `Recalculate` (command) | `row` (LeadEquivalentReviewDesignRow?) | void | Drafts only: `Attempt`s `ShieldingManager.RecalculateLeadEquivalents`; failure shows the message; success reports "n barriers recalculated in <design>", calls back and reloads. |
| `Close` (command) | - | void | Closes the dialog. |
| `LeadEquivalentReviewRow` (record) | Entry, DesignName | - | `BarrierName`, `PossiblyUnderShielded` (label `UnderShieldedText` "Possibly under-shielded: review"), `StoredText`, `CorrectedText` (corrected value or `DiffersText`). |
| `LeadEquivalentReviewDesignRow` (record) | DesignId, DesignName, Status, AffectedCount, CanRecalculate | - | `Summary` ("Approved · 1 barrier to correct"), `Reason`, `ShowReason`. |
| `LeadEquivalentVerificationRow` (record) | Entry, DesignName | - | `Title` ("Verification <date> (#id) · design · barrier"), `SnapshotText`, `CorrectedText` ("Design value since corrected to …" when the design holds the corrected value). |

### ShieldingMethodInputsViewModel.cs

`ViewModels/ShieldingMethodInputsViewModel.cs` · 64 lines

Small view model owned by the design editor (`MethodInputs`) holding the inputs specific to one calculation method: the outside designer's record (designer, company, report reference), the nuclear medicine hourly-check flag, and the CT workload text boxes plus kVp choice. It raises `Changed` (before its own PropertyChanged) whenever an NM/CT input changes so the editor recalculates its barriers; the outside-design fields do not raise it. It does not persist anything; the editor copies the values to/from `ShieldingDesign`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ShieldingMethodInputsViewModel` (class) | - | - | Sealed `ViewModelBase` with the inputs above. |
| `Changed` (event) / `OnChanged` | - | void | Raised from each NM/CT property-changed hook. |
| State properties | - | - | `OutsideDesigner`, `OutsideCompany`, `OutsideReportReference`, `NmHourlyCheck` (default true), `HeadProceduresText`, `BodyProceduresText`, `HeadDlpText`, `BodyDlpText`, `CtContrastPercentText` (the five CT text inputs also notify `CtWeeklyKermaDisplay`), `CtKvpChoice` (label string, default `NcrpCtData.DefaultKvp`, notifies `CtKvp`). |
| `CtKvpOptions` | get | string[] | kVp labels of `NcrpCtData.KvpValues`. |
| `CtKvp` | get | int? | The kVp whose label equals `CtKvpChoice`; null when none matches (0). |
| `HeadProcedures` / `BodyProcedures` / `HeadDlp` / `BodyDlp` / `CtContrastPercent` | get | double? | The number each CT box stands for: stored bit for bit while its text is untouched, else the text as typed (A17-07). |
| `ShowStored` | `design` (ShieldingDesign) | void | Shows a saved design's CT workload rounded and keeps the stored numbers (`UntouchedNumbers`). |
| `CtWeeklyKermaDisplay` | get | string | `CtShieldingCalculator.WeeklyKermaAt1m` from the CT numbers above, shown "{0:0.###} mGy/wk at 1 m" (current culture), or "—". |
| `OnNmHourlyCheckChanged`, `OnHeadProceduresTextChanged`, `OnBodyProceduresTextChanged`, `OnHeadDlpTextChanged`, `OnBodyDlpTextChanged`, `OnCtContrastPercentTextChanged`, `OnCtKvpChoiceChanged` | `value` | void | Each calls `OnChanged()`. |

### ShieldingRows.cs

`ViewModels/ShieldingRows.cs` · 90 lines

Row types for the Shielding page: `VerificationListRow` (display wrapper for one verification in the details pane list) and `ShieldingDocumentRow` (a design row or a verification child row in the designs grid). Pure projection of models; no persistence.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `VerificationListRow` (class) | `verification` (ShieldingVerification) | - | Observable display projection of a verification. |
| `VerificationListRow.DateText`, `.MethodText`, `.StatusText`, `.StatusIsFinal`, `.ResultText`, `.ResultReason`, `.State`, `.ResultBrush`, `.Surveyor` | get | string/bool/brush | Date display; "Check source · nuclide" or "X-ray beam · N kVp" or the method; "Signed" (+ " · vN" for version > 1) or status; non-Draft flag for the badge; result or "—"; marker state from `VerificationText.StateFor`; brush from `FloorplanMarkerRenderer.BrushFor`. |
| `VerificationListRow.RefreshThemeBrushes` | - | void | Re-raises `ResultBrush` after a theme change. |
| `ShieldingDocumentRow` (class) | design ctor: `design`, `verifications` (IEnumerable<ShieldingVerification>?); private ctor: `design`, `verification` | - | Public ctor makes a design row with child verification rows; the private one makes a verification row wrapping a `VerificationListRow`. |
| `ShieldingDocumentRow` display properties | get | string?/bool | `Design`, `Verification`, `IsVerification`, `Children` (ObservableCollection), `Label` ("Verification · date · method" for children), `Revision`, `Status`, `StatusBadgeClass` (design: `ShieldingViewModel.DesignStatusBadgeClass`; verification: Accent when not Draft else Neutral), `Result`, `DateText` (design: modified date). |
| `ShieldingDocumentRow.Key` / `KeyOf` | `v` (ShieldingVerification) | string | "id\|date\|method\|status\|result" signature used to decide whether child rows need replacing; empty for design rows. |
| `ShieldingDocumentRow.ReplaceChildren` | `verifications` | void | `Children.Clear()` then adds one child row per verification (one change event per row). |

### ShieldingVerificationEditorViewModel.Calculation.cs

`ViewModels/ShieldingVerificationEditorViewModel.Calculation.cs` · 194 lines

Partial of the verification editor: the live recalculation pipeline. Any edit goes through `Changed`, which copies the Setup fields and the barrier sections onto the working `ShieldingVerification` (`_v`), runs `ShieldingVerificationCalculator.Evaluate`, refreshes each point/void test/barrier display, and rebuilds the floorplan markers. It also builds the instrument summary texts and the survey planner. No DB access here.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Changed` | `setup` (bool) - true when a Setup field changed | void | Skips while `_loading`; marks `IsDirty`; `Recalculate()`; when `setup`, `UpdatePlanner()`. |
| `ApplySetup` | - | void | Copies Setup fields (date, surveyor, method, reading unit, detection mode, background, tolerance, pass percent as fraction, X-ray kVp/mAs/filtration, notes) onto `_v` (unreadable tolerance/pass values leave the old value; blank tolerance = 0; background, tolerance, pass percent and mAs whose box reads the text `Load` showed keep the stored number, `UntouchedNumbers`, A19-09); renumbers all points across barriers (SortOrder, BarrierKey, display Number) into a new `_v.Points`; collects inspection items and voids from the barrier sections into `_v.InspectionItems`/`_v.Voids`. |
| `Recalculate(evaluate)` (private) | `evaluate` (bool) | void | `false` (a Complete or Signed verification as opened, D125): no `Evaluate`; points show `StoredEvaluation` and the void test `StoredVoidTest`. Otherwise as `Recalculate()`; `EvaluatePoint`, `EvaluateVoidTest` and the planner get `DesignEnergy.For(_design, barrier)`. |
| `Recalculate` (public) | - | void | `Recalculate(evaluate: true)`. Skips while loading. `ApplySetup`, `Evaluate(_v, _design)`, energy text (`EnergyFor`); per point `EvaluatePoint` plus an expected open reading when distances exist, `point.Show`; per barrier `EvaluateVoidTest` (planner distances or defaults) and `VoidTest.Show`, `barrier.Refresh()`; then `OverallResult/Reason/State` and rebuilds `Markers` (points with coordinates plus voids on the floorplan). |
| `UpdateInstrumentTexts` | - | void | Builds `CheckSourceText` (name, nuclide, activity, decayed activity on the verification date), `MeterText` (name, S/N, calibration due, max reading) and `InstrumentWarning` for expired meter calibration or check-source certificate. |
| `UpdatePlanner` | - | void | Skips while loading. Clears `PlannerRows` and plan texts; for check-source methods, applies setup, builds `PlannerSettings` and, per barrier, `SurveyPlanner.Plan`, adds a `PlannerRow` (with `StrongEnough` candidates from `_inventory`) and sets `barrier.PlanText`; sets `PlannerMessage` for missing source or count-mode response. |

### ShieldingVerificationEditorViewModel.cs

`ViewModels/ShieldingVerificationEditorViewModel.cs` · 392 lines

Main partial: the verification editor view model (a dialog opened from the Shielding page) and the `VerificationPrimaryStage` enum. It owns the working `ShieldingVerification` (`_v`), a nested `DialogManager` for check-source and signing dialogs, the barrier/point/void view models, floorplan markers, the instrument inventory and the editor state (dirty, amending, messages). Access: editing needs `ClientAccess.CanEdit(user)`; a signed verification is read-only unless amending.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ShieldingVerificationEditorViewModel` (ctor) | `pageDialog` (DialogManager), `site` (Sites), `unit` (Units), `design` (ShieldingDesign), `existing` (ShieldingVerification?) | - | Creates the nested dialog host (registers instrument editor and sign dialogs), display strings, access flag, floorplan model and underlay from the design, tube-output text, NM flag; uses `existing` or creates a new verification from the design's barriers (surveyor = current user); creates the section context (staging session guid); subscribes a weak theme-change handler; `LoadInventory()` then `Load(_v)`. |
| `Floorplan`, `UnderlayImage`, `FloorplanIsSnapshot`, `ShowFloorplanFor` (private) | observable / `v` | FloorplanModel, Bitmap?, bool | The plan drawn: the verification's floorplan snapshot when it is Complete or Signed (`DrawnFor`), else the design's current plan (D127); set at the start of every `Load`, so completing switches the drawing; unchanged snapshots don't redraw. |
| `VerificationPrimaryStage` | - | - | enum: None, SaveDraft, Complete, Sign, SaveAmendment (which footer action is emphasised). |
| `PrimaryStage` | get | VerificationPrimaryStage | Amending -> SaveAmendment; `CanSign` -> Sign; not completable -> None; unsaved -> SaveDraft; else Complete. |
| Access/state flags | get | bool | `IsSigned`, `IsEditable` (access and (unsigned or amending)), `IsReadOnly`, `CanSaveDraft`, `CanComplete`, `CanSign` (saved, status Complete, not dirty), `CanAmend`, `IsSaveDraftPrimary`, `IsCompletePrimary`, `IsSignPrimary`, `HasValidationMessage`, `HasInfoMessage`, `HasSelectedBarrier`, `CanAddPoint`, `CanRemovePoint`, `CanAddVoid`, `HasFloorplan`. |
| `Title`, `Description`, `StatusText`, `PointHint` | get | string | Header text; status line ("Signed by X, creds on date", "Not saved yet" or status, plus version when > 1); mode-dependent hint for placing points/voids. |
| State properties | - | - | `Dialog`, `UnitDisplay`, `DesignDisplay`, `Floorplan`, `UnderlayImage`, `TubeOutputDisplay`, `CanEditAccess`, `IsNew`, `HasSaved`, `Verification`, `SelectedTabIndex`, `IsAmending`, `IsDirty`, `AmendmentReason`, `ValidationMessage`, `InfoMessage`, `Barriers`, `SelectedBarrier`, `SelectedPoint`, `SelectedMarkerTag`, `Markers`, `IsPlacingPoints`, `IsPlacingVoids`, `BarrierTabIndex`, tab constants (0 Thickness, 1 Inspection, 2 Void Test, 3 Notes), `VerificationPhotos`, `OverallResult/Reason/State`, `EnergyText`. |
| `OnValidationMessageChanged` | `value` | void | Raises `HasInfoMessage`. |
| `OnIsPlacingPointsChanged` / `OnIsPlacingVoidsChanged` | `value` (bool) | void | Mutually exclusive modes; turning voids on switches to the Void Test tab. |
| `OnSelectedMarkerTagChanged` | `value` (object?) | void | A selected point or void marker selects its barrier and the point/void (void also opens the Void Test tab). |
| `OnSelectedPointChanged` | `value` | void | Mirrors the point into `SelectedMarkerTag`. |
| `OnSelectedBarrierChanged` | `value` | void | Clears the selected point if it belongs to another barrier; raises `CanAddVoid`. |
| `OverallBrush`, `OverallForegroundBrush` | get | IBrush | Theme brushes for the overall state. |
| `RefreshThemeBrushes` | - | void | Re-raises the brush properties on the editor and each barrier (called by the weak theme subscription). |
| `LoadInventory` | - | void | `Loading.Run` reading `InstrumentManager.GetInstruments()`; applies: stores inventory, fills `CheckSources` (check-source instruments) and `Meters` (reading categories) with selection events suppressed, re-selects the verification's source/meter by id, and (after construction) refreshes instrument texts and planner. |
| `Load` | `v` (ShieldingVerification) | void | Sets `_loading`; adopts `v`; for non-complete verifications adds barriers newly present in the design; gives old verifications a default inspection height; copies fields into Setup properties (pass percent = fraction x 100 rounded to 4 places); re-selects source/meter; rebuilds `Barriers` from `v.Barriers` with point view models ordered by `SortOrder` (a barrier is "on floorplan" when its key is a wall id); keeps the selected barrier by key; new `VerificationPhotos`; ends loading, refreshes texts, recalculates, updates planner, clears dirty and raises state changes. |
| `RaiseStateChanged` | - | void | Raises ~18 state/Can* property notifications and refreshes access on barriers and photos. |

### ShieldingVerificationEditorViewModel.Saving.cs

`ViewModels/ShieldingVerificationEditorViewModel.Saving.cs` · 220 lines

Partial of the verification editor: input validation, the Save / Complete / Sign / Amend lifecycle, closing, and cleanup of unsaved photos. Persistence goes through `ShieldingVerificationManager` (Save, Get, Sign; the manager checks edit access and audits) and `VerificationPhotoStore`. Status flow Draft -> Complete -> Signed; a signed verification is edited only through an amendment with a reason (new version).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `InputProblem` | - | string? - first problem or null | Checks that background, reference tolerance, pass percentage, kVp and mAs texts are numbers (blank allowed); pass percentage within (0,100]; a date is chosen; then the first invalid field of any point (`InvalidField`) and any barrier section. |
| `SaveDraft` (command) | - | void | `Save(Draft)`. |
| `Complete` (command) | - | void | `Save(Complete)`. |
| `SaveShortcut` (command, CanExecute `CanSaveShortcut`) | - | void | Ctrl+S: saves the amendment while amending, else a draft when allowed. Never completes or signs. |
| `CanSaveShortcut` | - | bool | `IsAmending \|\| CanSaveDraft`. |
| `SaveAmendment` (command) | - | void | Requires a non-blank `AmendmentReason` (else sets `ValidationMessage`), then `Save(Signed)`. |
| `Save` (public) | `status` (string) - target status | bool - true when stored | Clears messages; refuses when not editable or when `InputProblem` finds one (sets `ValidationMessage`). Recalculates, sets `_v.Status` (Signed while signed) and the amendment reason, calls `ShieldingVerificationManager.Save(_v)` through `Attempt` (returns count of photos not moved into the verification folder; counts failed barriers for completed ones, which the manager turns into follow-ups). On failure restores the previous status. On success: marks `HasSaved`, clears `IsNew` and `_context.Imported`, reloads the stored verification (`Load`), clears dirty, builds the info message (amendment version / draft saved / completed with failed-barrier count, plus a note for unmoved photos) and raises state changes. |
| `Sign` (command) | - | void | Needs `CanSign` and a saved id, else a message ("Save your changes before signing" / "Complete the verification before signing it"). Opens a `SignTestViewModel` dialog in the editor's own `Dialog`; its callback calls `ShieldingVerificationManager.Sign(id, by, credentials, DateTime.UtcNow)`; success callback runs `Signed`. |
| `Signed` (public) | - | void | Marks `HasSaved`, reloads the locked verification, shows "Signed and locked". |
| `Amend` (command) | - | void | When `CanAmend`: enters amending mode and shows guidance. |
| `CancelAmendment` (command) | - | void | Leaves amending mode, clears messages and reloads the stored verification (discarding edits). |
| `Close` (command) | - | void | If dirty and editable asks "Discard unsaved changes?" (Discard closes the dialog then `CloseNow`; Keep Editing returns); else `CloseNow`. |
| `CloseNow` | - | void | `DiscardUnsavedPhotos()` then closes the page dialog with `Success = HasSaved`. |
| `DiscardUnsavedPhotos` (public) | - | void | Deletes the files of photos imported since the last save (unless a stored photo of the verification still refers to the path; only files inside `VerificationPhotoStore.Root`, the only folder the path is resolved in (WP-67 second review); IO/permission errors logged as warnings), clears `Imported`, and deletes the photo staging folder via `VerificationPhotoStore.DeleteStaging`. |

### ShieldingVerificationEditorViewModel.Setup.cs

`ViewModels/ShieldingVerificationEditorViewModel.Setup.cs` · 151 lines

Partial of the verification editor for the Setup tab: method, check source and meter pickers, reading unit and detection mode, background/tolerance/pass percentage and x-ray beam text fields, and the survey-planner inputs. The change hooks route into `Changed` (recalculation) or `UpdatePlanner`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| Option lists | get | IReadOnlyList<string> | `MethodOptions`, `DetectionModeOptions`, `ReadingUnitOptions` (integrated units for X-ray beam, rate/count units otherwise). |
| `IsCheckSourceMethod`, `IsXRayMethod`, `IsCountMode`, `ShowPlanner`, `CanEditCheckSource`, `HasInstrumentWarning`, `HasPlannerMessage` | get | bool | Derived flags from `Method`, `DetectionMode`, selections and messages. |
| `ReadingUnitNote` | get | string? | `ReadingUnits.ComparisonNote(ReadingUnit)`: the µSv-compared-as-µGy note, raised with `ReadingUnit` (A04-22); shown read-only for signed verifications too. |
| State properties | - | - | `Date`, `Surveyor`, `Method`, `SelectedCheckSource`, `SelectedMeter`, `CheckSourceText`, `MeterText`, `InstrumentWarning`, `ReadingUnit`, `DetectionMode`, `BackgroundText`, `TolerancePercentText`, `PassPercentText`, `XrayKvpText`, `XrayMasText`, `XrayFiltration`, `Notes`, planner texts (`PlannerSourceDistanceText`, `PlannerDetectorDistanceText`, `PlannerCountTimeText`, `PlannerDetectionLimitText`, `PlannerCountsPerUnitText`, `PlannerMessage`), collections `CheckSources`, `Meters` (BulkObservableCollection<TestInstrument>) and `PlannerRows`. |
| `OnDateChanged` | `value` (DateTime?) | void | `UpdateInstrumentTexts()` then `Changed(setup: true)`. |
| `OnSurveyorChanged`, `OnTolerancePercentTextChanged`, `OnPassPercentTextChanged`, `OnXrayKvpTextChanged`, `OnXrayMasTextChanged`, `OnXrayFiltrationChanged`, `OnNotesChanged` | `value` | void | `Changed()`. |
| `OnBackgroundTextChanged`, `OnDetectionModeChanged` | `value` | void | `Changed(setup: true)` (also refreshes planner). |
| `OnMethodChanged` | `value` (string) | void | Unless loading: keeps the reading unit valid for the method (X-ray -> µGy when not integrated; check source -> µSv/h when integrated), then `Changed(setup: true)`. |
| `OnReadingUnitChanged` | `value` (string) | void | Unless loading: sets `DetectionMode` from the unit, re-snapshots the selected meter on the verification (`UseMeter`) and `Changed(setup: true)`. |
| `OnSelectedCheckSourceChanged` | `value` (TestInstrument?) | void | Unless loading/suppressed/null: `_v.UseCheckSource(value)` (snapshot), instrument texts, `Changed(setup: true)`. |
| `OnSelectedMeterChanged` | `oldValue`, `newValue` (TestInstrument?) | void | Unless loading/suppressed/null: rejects a meter whose calibration expired on the survey date (message, selection reverted with `_suppressSelection`); else clears the message, snapshots the meter with the current reading unit, texts, `Changed(setup: true)`. |
| `OnPlannerSourceDistanceTextChanged`, `OnPlannerDetectorDistanceTextChanged`, `OnPlannerCountTimeTextChanged`, `OnPlannerDetectionLimitTextChanged`, `OnPlannerCountsPerUnitTextChanged` | `value` | void | `UpdatePlanner()` only. |

### ShieldingVerificationEditorViewModel.SourcesAndPoints.cs

`ViewModels/ShieldingVerificationEditorViewModel.SourcesAndPoints.cs` · 146 lines

Partial of the verification editor: check-source add/edit dialogs and the add/remove commands for measurement points and voids, plus handling of clicks on the floorplan (`Pick`).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `AddCheckSource` (command) | - | void | `OpenCheckSourceEditor(null)`. |
| `EditCheckSource` (command) | - | void | Opens the editor for the selected check source. |
| `OpenCheckSourceEditor` | `existing` (TestInstrument?) | void | When editable, opens `InstrumentEditorViewModel.ForCheckSource` in the nested dialog; success callback runs `CheckSourceSaved(editor.Result)`. |
| `CheckSourceSaved` (public) | `saved` (TestInstrument?) | void | Reloads the inventory; selects the saved source. If it was already selected, takes a new snapshot (`_v.UseCheckSource`), re-selects it with selection events suppressed, refreshes texts and recalculates. |
| `Pick` (command) | `pick` (FloorplanPick?) - clicked wall and world point | void | Ignores null. No wall: hint when placing. A wall with no matching barrier key: explains the design must be saved first. Otherwise selects the barrier and, in place-points/place-voids mode (editable), adds a point or void at the click. |
| `AddVoid` (command) | - | void | Adds a void without a floorplan position to the selected barrier. |
| `AddVoidTo` (public) | `barrier` (VerificationBarrierViewModel), `x`, `y` (double?) | VoidViewModel | `barrier.VoidTest.AddVoid`, selects the barrier, switches to the Void Test tab, clears the info message. |
| `RemoveVoid` (command) | - | void | Removes the selected void of the selected barrier. |
| `AddPoint` (command) | - | void | Adds a point without position to the selected barrier. |
| `AddPointTo` (public) | `barrier`, `x`, `y` (double?) | VerificationPointViewModel | Creates a `ShieldingVerificationPoint` labelled "<barrier> n" with source/detector distances from the planner texts (or defaults), wraps it in a view model, adds it, `Changed()`, selects barrier and point, clears info. |
| `RemovePoint` (command) | - | void | When editable and a point is selected: removes its photos from the verification, removes the point, clears selection, `Changed()`. |

### ShieldingVerificationEditorViewModel.StoredResults.cs

`ViewModels/ShieldingVerificationEditorViewModel.StoredResults.cs` · 83 lines

Partial of the verification editor: saved results on opening (WP-01c, D125). `Load` shows a Complete or Signed verification's stored results (never re-evaluated by a later rule; the first edit re-evaluates as usual) and recalculates a Draft, setting `InfoMessage` to the notice when the lead-specification rule changed a stored result.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LeadSpecificationRecalculatedNotice` (const) | - | string | "Results recalculated: a lead specification on a non-lead barrier is now converted to the check energy." |
| `ReevaluationNotice` (private) | - | string? | On opening a Complete or Signed verification: "Saving or amending this verification re-evaluates it: … (<barrier>: <stored> → <new>; …)." from `LeadSpecificationReview.Review` of a deep copy; null when nothing would change. |
| `StoredEvaluation` (private) | point | PointEvaluation | The point's stored result, lead equivalents and reason, with the expected open reading. |
| `StoredVoidTest` (private static) | current evaluation, barrier, points | VoidTestEvaluation | The stored `VoidThreshold` (and the points above it) when the current calculation gives another. |
| `LeadSpecificationResults` (private static) | `v` | dictionary | Stored results of the barriers and points `LeadSpecification.Applies` to. |
| `LeadSpecificationChanged` (private) | before | bool | A stored (non-null) result, specified lead equivalent or Meets required that differs now. |

### ShieldingVerificationRows.cs

`ViewModels/ShieldingVerificationRows.cs` · 361 lines

Row view models of the verification editor plus the number helper `VerificationText`. A point row mirrors a `ShieldingVerificationPoint` as text boxes and live results; a barrier row groups a design barrier's points, inspection, void test and notes; `PlannerRow` is one line of the survey planner table (display only, nothing stored).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `VerificationText` (static class) | - | - | Number entry/display helpers for the verification editor. |
| `VerificationText.Parse` | `text` (string?), `valid` (out bool) | double? | Trimmed; blank -> null (valid); tries current culture then invariant (Float style); sets `valid` false and returns null when unparsable. Overload without `valid`. |
| `VerificationText.Format` | `value` (double?) | string? | "0.####" in current culture; null -> null. |
| `VerificationText.Show` | `value` (double?), `unit` (string?) | string | Display with about 3 significant figures (thousand separators >= 1000; scientific below 0.01), "—" for null, optional unit suffix. |
| `VerificationText.StateFor` | `result` (string?), `hasReadings` (bool) | FloorplanMarkerState | Pass/Fail by result; Pending when no readings; Inconclusive/Incomplete -> Warning; else Pending. |
| `VerificationPointViewModel` (class) | ctor: `point` (ShieldingVerificationPoint), `barrier` (VerificationBarrierViewModel), `changed` (Action), `isReadOnly` (Func<bool>?) | - | Fills the text fields from the point (loading flag on) and creates the point's `PhotoListViewModel`. |
| Text-change hooks `OnLabelChanged`, `OnSourceDistanceTextChanged`, `OnDetectorDistanceTextChanged`, `OnOpenDistanceTextChanged`, `OnOpenReadingTextChanged`, `OnShieldedReadingTextChanged`, `OnPointBackgroundTextChanged`, `OnCountTimeTextChanged`, `OnNotesChanged` | `value` (string?) | void | A number box that reads the text it was shown with writes back the stored value, bit for bit (also after an edit undone); other text is parsed as typed (`UntouchedNumbers`, A19-09). Label and notes are not written while loading. All call `Edited()`. |
| `VerificationPointViewModel.Edited` | - | void | Raises `DisplayName`; calls the editor's changed callback unless loading. |
| `VerificationPointViewModel.InvalidField` | - | string? | First of source/detector/open distance, open/shielded reading, point background, count time whose text is not a number, as a message; else null. |
| `VerificationPointViewModel.Show` | `e` (PointEvaluation), `readingUnit` (string?), `energyLabel` (string?) | void | Displays expected open reading, transmission (with "≤" below detection), inferred and specified lead equivalents (mm Pb, with energy), result, reason, warnings, marker state. |
| `VerificationPointViewModel.RefreshAccess`, `.RefreshThemeBrushes` | - | void | Re-raise `IsReadOnly` (and photo access) / brush properties. |
| Point display properties | get | various | `IsReadOnly`, `ResultBrush`, `ResultForegroundBrush`, `HasWarnings`, `IsOnFloorplan`, `HasReadings`, `DisplayName`, `PositionText`, plus `OnNumberChanged`, `OnWarningsTextChanged`, `OnStateChanged` hooks. |
| Point state properties | - | - | `Number`, `Label`, distance/reading/background/count-time texts, `Notes`; live results `ExpectedOpenText`, `TransmissionText`, `InferredText`, `SpecifiedText`, `Result`, `ResultReason`, `WarningsText`, `State`. |
| `VerificationBarrierViewModel` (class) | ctor: `barrier` (ShieldingVerificationBarrier), `onFloorplan` (bool), `context` (VerificationSectionContext?) | - | Builds the inspection and void-test section view models (detached context when none given) and loads the notes. |
| `VerificationBarrierViewModel` properties | get | various | `Barrier`, `Context`, `Points`, `Inspection`, `VoidTest`, `IsReadOnly`, `SectionsText`, `IsOnFloorplan`, `Label`, `Key`, `KindText`, `SpecificationText` (specified thickness, material, design required Pb), `PointCountText`, `HasPlan`, `ResultBrush`; observable `Result`, `ResultReason`, `State`, `PlanText`, `Notes`. |
| `HasLeadSpecificationHint` / `LeadSpecificationHint` | get | bool / string | `LeadSpecification.Applies(Barrier)` and `LeadSpecification.Hint`: the Hint line under the selected barrier's specification on the Measurements tab (D125). |
| `OnNotesChanged`, `OnStateChanged`, `OnPlanTextChanged` | `value` | void | Write trimmed notes to the model and notify the context unless loading; raise `ResultBrush` / `HasPlan`. |
| `VerificationBarrierViewModel.Refresh` | - | void | Copies the barrier result/reason, derives the marker state (readings, inspection or void test done), refreshes the inspection and raises point count / sections text. |
| `RefreshThemeBrushes`, `RefreshAccess` | - | void | Propagate theme/access refresh to points, inspection and void test. |
| `VerificationBarrierViewModel.InvalidField` | - | string? | Inspection's or void test's first invalid field. |
| `PlannerRow` (record) | `Barrier`, `Specified`, `ExpectedOpen`, `ExpectedShielded`, `DetectionLimit`, `Detectable`, `MinimumNeeded`, `MaximumActivity`, `StrongEnough` (string), `Notes` (string?) | - | One display row of the planner table; `HasNotes`. |
| `PlannerRow.From` | `plan` (BarrierPlan), `readingUnit` (string), `suitable` (IReadOnlyList<BarrierPlan>) | PlannerRow | Problem-only plans give a row of dashes with the problem as notes; otherwise formats expected readings, detection limit, detectability (with "over meter max"), minimum counting time or activity (MBq converted to µCi), maximum activity, names of strong-enough inventory sources, and joined notes/warnings. |

### ShieldingVerificationSections.cs

`ViewModels/ShieldingVerificationSections.cs` · 652 lines

View models for the per-barrier sections of the verification editor: the shared `VerificationSectionContext`, combo-box helpers, photo items and lists, inspection checklist, and void test. All edit the `ShieldingVerification` object graph in memory (photos, inspection items, voids and barrier fields); persistence is done by the editor's Save. Photo files are copied by `VerificationPhotoStore` into a staging session folder and remembered in `Context.Imported` until the save.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `VerificationSectionContext` (class) | ctor: `verification` (Func<ShieldingVerification>), `stagingSession` (string), `changed` (Action), `isReadOnly` (Func<bool>) | - | What sections need from the editor: current verification (replaced on reload), photo staging session id, change callback, lock state, and `Imported` (stored paths imported since the last save). |
| `VerificationSectionContext.Detached` | `v` (ShieldingVerification?) | VerificationSectionContext | Context for rows built outside an editor (tests): fixed verification, never locked. |
| `SectionChoices` (static) | - | - | "—" placeholder helpers: `WithNone(options)` (list with "—" first), `FromChoice` ("—"/blank -> null), `ToChoice` (blank -> "—"). |
| `PhotoItemViewModel` (class) | ctor: `photo` (ShieldingVerificationPhoto), `list` (PhotoListViewModel) | - | One photo with caption editing (`OnCaptionChanged` trims onto the model and notifies the context), `FullPath` (resolved asset path), `IsMissing`, `FileName`, `ToolTipText`, `IsReadOnly`. |
| `PhotoItemViewModel.Thumbnail` | get | Bitmap? | Null (the frame without a picture) until the background decode is done; the first read starts `EnsureThumbnailAsync`, and `Thumbnail` changes when the bitmap arrives. Stays null when the file is missing or not an image. |
| `PhotoItemViewModel.EnsureThumbnailAsync` | - | Task | Starts the thumbnail load once (`PhotoLoader.LoadAsync` at 192 px); finishes when it has arrived or failed. |
| `PhotoItemViewModel.CancelThumbnail` | - | void | Drops the decode when still waiting; called by `PhotoListViewModel.Remove` and `RemoveAll`. |
| `PhotoItemViewModel.RefreshAccess` | - | void | Raises `IsReadOnly`. |
| `PhotoListViewModel` (class) | ctor: `context`, `kind` (string), `barrierKey`, `ownerKey` (string?) | - | Photos of one owner (verification, point, inspection item or void), loaded from `Verification.PhotosFor`. |
| `PhotoListViewModel.AddFiles` | `paths` (IEnumerable<string>) | int - number added | Read-only: 0. For each path `VerificationPhotoStore.Import` into staging, records it in `Context.Imported`, adds a `ShieldingVerificationPhoto` (owner kind/keys, UTC date, sort order) to the verification and an item; IO/permission/invalid-operation errors are logged and joined into `Message`. Notifies the context when any were added. |
| `PhotoListViewModel.AddPhotos` (async command) | `anchor` (Control?) | Task | Opens a multi-select image picker (top level of the anchor or the main window) and calls `AddFiles` with local paths. |
| `PhotoListViewModel.Remove` (command) | `item` (PhotoItemViewModel?) | void | Removes the item and the photo from the verification; notifies. |
| `PhotoListViewModel.Open` (async command) | `item` | Task | Opens the file in the OS viewer, or sets a "missing from the data folder" message. |
| `PhotoListViewModel.RemoveAll` | - | void | Removes all of this owner's photos from the verification (its point or void was deleted). |
| `PhotoListViewModel.RefreshAccess`, `.Raise` | - | void | Raise access / count properties. |
| `PhotoListViewModel` display properties | get | various | `IsReadOnly`, `CanAdd`, `HasPhotos`, `CountText`, `Items`, `Message`. |
| `InspectionItemViewModel` (class) | ctor: `item` (ShieldingInspectionItem), `definition` (InspectionItems.Item), `inspection`, `context` | - | One checklist item: result choice (Pass/Fail/N/A or "—"), notes, photos. |
| `InspectionItemViewModel` members | - | - | `Name`, `Hint` (height item shows the barrier's inspection height text), `IsReadOnly`, `ResultBrush` (pass/fail/pending), `ResultOptions`; hooks `OnResultChoiceChanged`, `OnNotesChanged` write to the item and notify the context unless loading; `RefreshThemeBrushes`, `RefreshHint`, `RefreshAccess`. |
| `BarrierInspectionViewModel` (class) | ctor: `barrier` (ShieldingVerificationBarrier), `context` | - | Builds an item view model for every definition in `InspectionItems.All` (stored item or a new empty one) and loads stage, full-height flag and height text (default 2.1 m). |
| `BarrierInspectionViewModel` hooks | `value` | void | `OnStageChoiceChanged`, `OnFullHeightChanged`, `OnHeightTextChanged` (height > 0 else null; the stored height while the box reads as shown, a missing one takes the default shown, A19-09) write the barrier and call `Edited()` (refresh hints; notify context unless loading). |
| `BarrierInspectionViewModel.StoredItems` | get | IEnumerable<ShieldingInspectionItem> | Items with an answer or note. |
| `BarrierInspectionViewModel.InvalidField` | - | string? | Message when the height is unreadable or <= 0 (not checked when full height). |
| `BarrierInspectionViewModel.Refresh` | - | void | Copies the barrier's inspection result and the reason from `ShieldingVerificationSections.EvaluateInspection`. |
| `BarrierInspectionViewModel.RefreshThemeBrushes`, `.RefreshAccess` | - | void | Propagate to items. |
| `VoidViewModel` (class) | ctor: `gap` (ShieldingVoid), `barrier` (VerificationBarrierViewModel), `context` | - | One void: label, height above floor, description, reading, approximate size, notes, photos; `Number`, `DisplayName`, `IsOnFloorplan`, `PositionText`. |
| `VoidViewModel` hooks / `Clean` | `value` | void / string? | `OnLabelChanged`, `OnHeightTextChanged`, `OnDescriptionChanged`, `OnReadingTextChanged`, `OnApproximateSizeChanged`, `OnNotesChanged` write to the model (numbers: the stored value while the box reads as shown, else `VerificationText.Parse`; text fields not while loading, A19-09) and call `Edited()`; `Clean` trims blank to null. |
| `VoidViewModel.InvalidField`, `.RefreshAccess`, `.Edited` | - | string? / void | First unreadable height/reading; raise access; notify the context unless loading. |
| `SuggestedVoidViewModel` (record) | `Text` (string), `Record` (IRelayCommand) | - | A point above the void threshold offered as a void. |
| `BarrierVoidTestViewModel` (class) | ctor: `barrier` (VerificationBarrierViewModel), `context` | - | Loads the barrier's voids (numbered) and result, method, coverage, baseline and threshold factor. |
| `BarrierVoidTestViewModel` hooks | `value` | void | `OnResultChoiceChanged` (Not tested -> null), `OnMethodChoiceChanged`, `OnCoverageChoiceChanged`, `OnBaselineTextChanged` (> 0 else null), `OnThresholdFactorTextChanged` (> 1 else null) write to the barrier (the stored value while the box reads as shown, A19-09) and notify the context unless loading; `OnSelectedVoidChanged` raises `CanRemoveVoid`. |
| `BarrierVoidTestViewModel.AddVoid` | `x`, `y` (double?), `reading` (double?), `description` (string?) | VoidViewModel | Creates and adds a void, renumbers, forces the result to Fail, selects it and notifies the context. |
| `BarrierVoidTestViewModel.RemoveVoid` | `row` (VoidViewModel?) | void | Removes the void's photos and the void, clears selection, renumbers, notifies. |
| `BarrierVoidTestViewModel.Renumber` | - | void | Sets `Number` and `SortOrder` from list position. |
| `BarrierVoidTestViewModel.InvalidField` | - | string? | Baseline not a number; factor not a number or <= 1; first void's invalid field. |
| `BarrierVoidTestViewModel.Show` | `e` (VoidTestEvaluation), `readingUnit` (string?), `points` (IReadOnlyList<VerificationPointViewModel>) | void | Shows result, reason, baseline placeholder, threshold text/basis; rebuilds `Suggestions` from points above the threshold that are not already recorded as voids (each with a Record command that calls `AddVoid`). |
| `BarrierVoidTestViewModel.RaiseVoids`, `.RefreshAccess`, `.Edited` | - | void | Raise `HasVoids`/`VoidCountText`; access; notify context unless loading. |

### ShieldingVerificationStartViewModel.cs

`ViewModels/ShieldingVerificationStartViewModel.cs` · 74 lines

Small dialog view model that starts a shielding verification: shows site, unit, design name and barrier count and asks for the survey date and surveyor. Nothing is saved; the Shielding page opens the full editor with `ChosenDate`/`ChosenSurveyor` after Start.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ShieldingVerificationStartViewModel` (ctor) | `dialog` (DialogManager), `siteName`, `unitTitle`, `designName` (string), `barrierCount` (int) | - | Stores display values; date defaults to today and surveyor to the current user's display name. |
| State properties | - | - | `SiteName`, `UnitTitle`, `DesignName`, `BarrierCount`, `BarrierSummary` ("n barriers to survey"), `Date`, `Surveyor`, `DateError`, `ValidationMessage`, `HasValidationMessage`, `ChosenDate`, `ChosenSurveyor`. |
| `OnDateChanged` | `value` (DateTime?) | void | Clears `DateError`. |
| `Validate` (static) | `date` (DateTime?) | string? | "Choose the date of the verification." when null, else null. |
| `Start` (command) | - | void | Validates; on error sets `ValidationMessage` and `DateError`; else stores the date (date part) and trimmed surveyor (null if blank) and closes the dialog with Success. |
| `Cancel` (command) | - | void | Closes the dialog without success. |

### ShieldingViewModel.cs

`ViewModels/ShieldingViewModel.cs` · 731 lines

Main partial of the Shielding page: pick a site, then a unit, then manage the unit's shielding designs and their verifications. Declares the grids (sites, units, designs), selection state, the design summary (details pane), verification list, loading chains and the commands to create/view/edit/delete designs. Reads `EquipmentManager`, `ShieldingManager`, `ShieldingVerificationManager` and `TestSchedule`; design editing happens in the full-page `ShieldingDesignEditorViewModel` (`DesignEditor`).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ShieldingViewModel` (ctor) | - | - | Weak theme subscription refreshing verification row brushes; creates the dialog manager (verification editor, start dialog, document viewer registered) and toast manager; `BuildSources()`; `LoadSource()`. |
| State properties | - | - | `Dialog`, `Toast`, `Source`, `SourceUnit`, `SourceDesign` (grids), selection flags (`FacilitySelected`, `UnitSelected`, `DesignSelected`, `IsFiltering`), site/unit summary fields and photos, counts, design summary fields (`DesignName`, `DesignRevision(Text)`, `DesignStatus`, `DesignType`, `DesignDesigner`, `DesignWorkloadDistribution`, `DesignWorkload`, `DesignModified`, `DesignNotes`, `DesignBarriers`, `DesignGoals`, `DesignFloorplan`), `ShieldedModalitiesOnly` (default true), `DesignEditor`, `SelectedVerification`, `ShowEmptyUnits`, `EmptyUnitsText`; collections `SiteList`, `UnitList`, `SiteGroups`, `UnitGroups`, `DesignList`, `DesignRows`, `VerificationList`. |
| Derived properties | get | various | `SiteImageExists`, `UnitImageExists`, `SiteUnitCountText`, `SiteDesignCountText`, `DesignIsApproved`, `DesignGoalsTitle` ("DESIGN GOALS" title converted to sentence case), `DesignGoalsLine`, `HasDesignFloorplan`, `IsDesignEditorOpen`, `VerificationSelected`, `CanDeleteVerification`, `HasVerifications`, `ShowNoVerificationsHint`, `HasDesignBarriers`, `ShowEmptyDesigns`. |
| `Plural` (static) | `n` (int), `one`, `many` (string) | string | "n word" with current-culture number. |
| `IsApprovedStatus`, `DesignStatusBadgeClass` (static) | `status` (string?) | bool / string | "Approved" (case-insensitive) -> Accent badge, else Neutral. |
| `GoalValue` | `value` (string?) | string? | Strips a leading "P = ". |
| `OnDesignBarriersChanged` | `value` | void | Raises `HasDesignBarriers` and `ShowNoVerificationsHint`. |
| `OnShieldedModalitiesOnlyChanged` | `value` | void | Clears unit selection and re-applies the unit filter. |
| `Matches` (static) | `field`, `filter` (string?) | bool | Case-insensitive contains. |
| `LoadSource` (command) | - | void | `Loading.Run` reading sites, units, design counts by unit and test intervals; applies: replaces lists, keeps the selected unit, re-filters sites (or rebuilds), `UpdateSelectedSite(keepUnit)`. |
| `BuildSources` | - | void | Builds the three grids once (sites: grouped State/facility/site + shortcode; units: expander column with sortable name + Serial, Room, status chip; designs: Design, Rev, Status badge, Verification chip, Modified) and hooks their selection-changed events. |
| `ApplyUnitFilter` | - | void | Rebuilds `UnitGroups` for the selected site (shielded modalities only when ticked), expands all and sets the empty-state flag/text. |
| `UpdateSelectedSite` | `keepUnitId` (int?) | void | Fills site band (facility, shortcode, status, owner, photo via `ImageService.TryLoad`, contact, name, address, unit/design counts), clears unit selection, re-filters units, re-selects the kept unit and runs `UpdateSelectedUnit`. Reopens the picker when no site is selected (unless the grid is being rebuilt). |
| `UpdateSelectedUnit` | - | void | Sets unit summary fields and photo, then `RefreshDesigns`. |
| `RefreshDesigns` | - | void | When the unit changed, clears designs and what hangs off them; then `Loading.Run` of the unit's designs plus all their verifications; applies: rows with child verifications, count, re-selects the saved design after the editor, `UpdateSelectedDesign`. |
| `UpdateSelectedDesign` | - | void | Sets `DesignSelected`, loads the detail and refreshes verifications. |
| `ShowVerificationRows` | `designId` (int), `verifications` | void | Replaces the design row's child rows only when their keys differ. |
| `LoadDesignDetail` | - | void | `Loading.Run` of `ShieldingManager.GetDesign` into `ShowDesign` (clears when the design changed). |
| `ShowDesign` | `design` (ShieldingDesign?) | void | Fills the details pane (revision, status, workload "0.##" mA·min/wk, modified, notes, floorplan image via `ImageService.TryLoad`, barriers, design-goal summary by calculation method). |
| `RefreshVerifications` (internal) | `designId` (int?), `select` (int?) | void | Clears the list when the design changed; `Loading.Run` of the design's verifications; applies: replaces rows, updates the design row's children, selects the requested or the user's chosen verification. |
| `NotifyVerificationsChanged` | - | void | Raises `HasVerifications` and `ShowNoVerificationsHint`. |
| `RefreshCountsAndDesigns` | - | void | Reloads design counts (updates the site's design count) and the designs. |
| `NewDesign`, `ViewDesign`, `EditDesign` (commands) | - | void | Open the design editor (Create / View / Edit) for the selected site and unit (view/edit load the full design first). |
| `DeleteDesign` (command) | - | void | Confirmation dialog; `ShieldingManager.DeleteDesign` via `Try`; closes dialog; refreshes counts and designs. |
| `GenerateReport` (async command) | `anchor` (Control?) | Task | Saves the PDF design report via `ExportService.SaveAsync`; shows a notice with the path. |
| `UnitName`, `UnitNameCell`, `BoldCell`, `Embolden` (static) | various | string / Control | Grid cell builders: "Make Model", group header or bold name, bold trimmed text with tooltip. |
| `VerificationCell` | `row` (ShieldingDocumentRow?) | Control | Status badge host showing `VerificationSummary` of the row's children; subscribes to children changes while attached to the visual tree. |
| `VerificationSortText` | `row` | string? | Summary text used as the sort key. |
| `VerificationSummary` (public static) | `newestFirst` (IReadOnlyList<ShieldingVerification>) | (Text, BadgeClass, ToolTip) | Latest verification decides: Verified date / failed / inconclusive / incomplete / "Not verified" (none or no result yet). |
| `ResultBadgeClass` (static) | `result` (string?) | string | Badge class for Pass, Fail, Warning, Pending. |
| `VerificationResultChip` (static converter) | `VerificationListRow?` | Control? | Result badge for a verification row. |
| `LoadSelectedDesign` | - | ShieldingDesign? | Loads the selected design's full record inside `Try`; null on failure. |
| `OpenEditor` | `mode`, `site`, `unit`, `design`, `successMessage` | void | Creates the editor and sets `DesignEditor`; its `Closed` callback clears it and, after a save, remembers the design id, reloads counts/designs and shows a notice; its `RevisionCreated` callback is `OpenRevision`. |
| `UnitStatusCell`, `UnitStatusText`, `UnitStatusClass` | `unit` (Units) / `state` | Control / string? / string | Unit due-state chip (from `TestSchedule.Evaluate` and cached intervals) and its class (Overdue/NeverTested -> Fail, DueSoon -> Warning, UpToDate -> Pass). |

### ShieldingViewModel.LeadEquivalentReview.cs

`ViewModels/ShieldingViewModel.LeadEquivalentReview.cs` · 69 lines

The Shielding page's lead-equivalent review: the banner count (scanned on page load and reload, not on selection), the review dialog and the display copies of the details pane.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LeadEquivalentReviewCount`, `ShowLeadEquivalentReview`, `LeadEquivalentReviewText` | - | int / bool / string | The review list's size; the banner shows while it is above 0, never for a client (`ClientAccess.CanEdit`); "n barriers need a lead-equivalent review". |
| `BarriersForDisplay` (internal static) | design | LeadEquivalentDisplay list | `LeadEquivalentReview.ForDisplay` for each barrier: the details pane's `DesignBarriers` (copies, never saved). |
| `RefreshLeadEquivalentReview` (private) | - | void | `Loading.Run("the lead-equivalent review", ScanAllDesigns().Count + LeadSpecificationReview.ScanVerifications().Count + RadionuclideDataReview.Scan().Count + ThicknessTextReview.Scan().Count)`; a failure shows the page's load error and keeps the count. |
| `OpenLeadEquivalentReview` (command) | - | void | Opens `ShieldingLeadEquivalentReviewViewModel`. |
| `AfterLeadEquivalentsRecalculated` (private) | - | void | Rescans and reloads the designs, keeping the selected design. |

### ShieldingViewModel.Revisions.cs

`ViewModels/ShieldingViewModel.Revisions.cs` · 81 lines

Partial of the Shielding page: approved designs (D127).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `CanReturnDesignToDraft` | - | bool | The selected design is approved or archived and the signed-in account is an administrator; raised when `DesignStatus` changes. |
| `CanArchiveDesign` | - | bool | The selected design is approved and the account may edit. |
| `ArchiveDesign` (command) | - | void | Asks "Archive …?", then `ShieldingManager.ArchiveDesign` through `Try` (toast), reselects and reloads. |
| `ReturnDesignToDraft` (command) | - | void | Shows `DesignReturnToDraftViewModel` for the selected design; on success reselects it, reloads and toasts. |
| `OpenRevision` (private) | `approved` (editor), `site`, `unit`, `revisionId` | void | Clears the approved design's editor, reloads with the revision selected, opens the revision in Edit mode and toasts "Revision n created as a draft." |
| `LoadDesign` (private) | `designId` | ShieldingDesign? | `GetDesign` through `Try` (toast on failure). |

### ShieldingViewModel.SitePicker.cs

`ViewModels/ShieldingViewModel.SitePicker.cs` · 252 lines

Partial of `ShieldingViewModel` for the page's site picker (cards) and site band: opening/closing the picker, site/state filter, card building (cards, states, summary and photos through `SitePickerCards`), grouped sites grid rebuild, site contact, the site switcher and the unsaved-changes leave guard (`IPageLeaveGuard`). Reads `SiteList`, `UnitList` and `_designCounts` already loaded by `LoadSource`; the contact comes from `SiteContacts.ForSite`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TryLeave` | `leave` (Action) | bool | True (may leave) unless the design editor has unsaved changes; then asks the editor to confirm (`RequestClose(leave)`) and returns false. |
| State properties | - | - | `IsSitePickerOpen` (default true; notifies `IsSiteOpen`), `ParentFacility`, `Shortcode`, `TestStatus`, `SiteOwner` (each notifies `SiteFactsTip`), `ContactText`, `ContactPhone`, `NoSitesMatch`; `SiteCards`, `SiteStates`, `SiteSummaryText` forward to `Picker` (lazily created `SitePickerCards`). |
| `IsSiteOpen`, `SiteFactsTip`, `HasNoSites` | get | bool/string | Opposite of picker open; tooltip text with shortcode, test status, primary physicist; no sites and no filter match. |
| `LoadContact` | `site` (Sites?) | void | Clears the shown contact when the site changed; `Loading.Run` of `SiteContacts.ForSite` showing the primary (else first) contact; `Loading.Forget` for no site. |
| `ShowContact` | `contact` (SiteContact?) | void | Sets `ContactText` ("Name, Role") and `ContactPhone`. |
| `OnNoSitesMatchChanged` | `value` | void | Raises `HasNoSites`. |
| `ClearSiteFilter` (command) | - | void | Resets state filter then the filter text. |
| `SelectedSiteState` | get/set string? | string? | `Picker.SelectedState`; a change (blank is null) re-runs the filter via `SiteFilterString`. |
| `OnSitePickerChanged` | `property` (string) | void | Raises the page's name for the picker's `States`, `SummaryText`, `SelectedState`; for the state also re-sets `IsFiltering` and `NoSitesMatch` (a state dropped on reload included). |
| `HasSiteFilter`, `SiteMatchesText`, `SiteIsShown` | - | bool | Filter active; whether a site passes the text (name, shortcode, facility, state); text and state. |
| `OpenSite` (command) | `card` (SiteCard?) | void | Selects the card's site in the sites grid and closes the picker when found. |
| `BuildCard` | `s` (Sites), `photo` (IImage?) | SiteCard | Count text "n shielded units · m designs" from `UnitList` and `_designCounts`; the photo the picker passes; address from `EquipmentManagerViewModel.FullAddress`; no chip. |
| `SiteFilterString` | get/set string | string | Setter stores the text, sets `IsFiltering`, rebuilds the sites, sets `NoSitesMatch`, raises change. |
| `SiteMatchesFilter` | `x` (Sites), `filter` (string) | bool | Case-insensitive contains on name, shortcode, facility, state. |
| `RebuildSites` | - | void | No-op before the grid exists. `Picker.Rebuild(SiteList, SiteMatchesText)` (cards, states, summary, photos; returns the sites shown), replaces `SiteGroups` (State/Facility/Site), expands all, re-selects the previously selected site while `_rebuildingSites` is set, refreshes the selection if it changed, and reopens the picker when no site is selected. |
| `OpenSelectedSite` (command) | - | void | Closes the picker when a site is selected. |
| `ShowSitePicker` (command) | - | void | Opens the picker. |
| `SwitcherSite` | get/set Sites? | Sites? | Getter: selected site. Setter: for another site clears any filter and selects it, closing the picker. |

### ShieldingViewModel.Verifications.cs

`ViewModels/ShieldingViewModel.Verifications.cs` · 209 lines

Partial of `ShieldingViewModel` for the verifications of the selected design: report preview/save, new/open/delete verification and opening the verification editor dialog. Data via `ShieldingManager.GetDesign`, `ShieldingVerificationManager.Get/Delete`, report services and `ExportService`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ViewDesignReport` (command, CanExecute `DesignSelected`) | - | Task | Previews the design PDF report in the viewer dialog. |
| `ViewVerificationReport` (command, CanExecute `CanUseVerification`) | `row` (VerificationListRow?) | Task | Makes the row the selection, previews the verification report. |
| `CanUseVerification` | `row` | bool | The row or the selected verification exists. |
| `Choose` | `row` | void | Selects the row when it is not already selected. |
| `RowOf` | `parameter` (object?) | VerificationListRow? | Row from the parameter itself or from a control's DataContext. |
| `CreateDesignReportPreviewAsync` | - | Task<DocumentViewerViewModel?> | Null without selection; loads the design, checks it belongs to the unit (throws InvalidOperationException otherwise), builds report data and a preview PDF. |
| `CreateVerificationReportPreviewAsync` | - | Task<DocumentViewerViewModel?> | Same for the selected verification: loads design and verification, checks they match design and unit, builds data and PDF titled with date and version. |
| `CreateReportPreviewAsync` | `title` (string), `generate` (Func<byte[]>) | Task<DocumentViewerViewModel?> | Generates the PDF on a background thread into a temp file under `Olympus/Reports` and returns a viewer that owns the temp file; on failure deletes the file (warns on cleanup error) and rethrows. |
| `ShowReportPreview` | `create` (Func<Task<DocumentViewerViewModel?>>) | Task | Runs creation and showing in `TryAsync`; disposes the viewer when that failed. |
| `GenerateVerificationReport` (command, CanExecute `CanGenerateVerificationReport`) | `parameter` (object?) - row or anchor control | Task | Saves the verification report as PDF through `ExportService.SaveAsync`, after matching design/unit; shows a "Saved to path" notice. |
| `CanGenerateVerificationReport` | `parameter` | bool | Row or selected verification exists. |
| `NewVerification` (command) | - | void | Needs site, unit and a design with barriers (else a notice); shows the start dialog, then opens the editor with the chosen date and surveyor. |
| `OpenVerification` (command) | `row` | void | Loads the verification and opens the editor. |
| `DeleteVerification` (command) | `row` | void | Refuses signed ones with a notice; confirmation dialog, then `ShieldingVerificationManager.Delete(id)` through `Try`, closes the dialog and refreshes the list. |
| `OpenVerificationEditor` | `site`, `unit`, `design`, `verification` (ShieldingVerification?), `prepare` (Action<editor>?) | void | Creates the editor, applies `prepare`, shows it in the page dialog; on success refreshes verifications selecting the saved one. |

### SiteCard.cs

`ViewModels/SiteCard.cs` · 43 lines

Display record for one card of the shared site picker, plus the chip-kind enum.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ChipKind` | - | - | enum: None, Pass, Warning, Error. |
| `SiteCard` (record) | `Id`, `Name`, `Address`, `State`, `Facility`, `Shortcode`, `Photo` (IImage?), `CountText`, `ChipText`, `ChipKind` | - | Immutable card data; the page builds cards and replaces one with `with { Photo = ... }` when its photo loads. |
| `SiteCard` derived flags | get | bool | `HasPhoto`, `HasNoPhoto`, `HasAddress`, `HasChip`, `IsPass`, `IsWarning`, `IsError`. |

### SiteEditorViewModel.cs

`ViewModels/SiteEditorViewModel.cs` · 193 lines

The Add Site / Edit Site dialog view model (opened by `EquipmentManagerViewModel.AddNewSite` / `EditSelectedSite`, which pass the live selected `Sites` object for an edit). Validates the required fields, mutates the `Sites` object, saves the photo as a PNG in the sites asset folder and writes through `EquipmentManager.AddSite` / `EditSite` (which check edit access and audit). Also declares `SiteValidation`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SiteEditorViewModel` (ctor) | `dialog` (DialogManager), `site` (Sites?) - null to add | - | For an edit copies the site's fields into the backing fields (state normalised by `UsStates.Normalize`), keeps its current test status and loads its photo with `ImageService.TryLoad`. |
| Header properties | get | string / icon | `IsNew`, `IsEditing`, `DialogTitle`, `DialogDescription`, `SaveText`, `SaveIcon`, `StateOptions`, `isPhoto`, `HasValidationMessage`. |
| State properties | - | - | `Name`, `Al1`, `Al2`, `City`, `State`, `Zip`, `Shortcode`, `FacilityName`, `Owner`, `Photo`, `ValidationMessage` and per-field `<Field>Error` strings. |
| `On<Field>Changed` hooks (FacilityName, Name, Al1, City, State, Zip, Shortcode) | `value` | void | Clear that field's error message. |
| `Save` (command) | - | void | Clears field errors; a `RequiredFields` check of the seven NOT NULL fields -> footer message, then the per-field "Required: ..." messages, and return. Otherwise writes trimmed values onto a clone of the existing site (`Sites.Clone`) or a new `Sites` object, keeps the test status on edit, and when a new photo was chosen saves it with `ImageService.SavePng` as `<name>_<state>_<8 hex>` (a photo that cannot be saved stops the save); then `Attempt` calls `AddSite` or `EditSite`; when either returns false (the name is another site's) shows "A site named X already exists." as the footer message and the name error; on error shows the message and deletes the new photo file, leaving the site in the list unchanged; on success copies the clone back into the listed site (`CopyFrom`), removes the replaced photo file unless another site shows it, and closes with Success. |
| `Cancel` (command) | - | void | Closes without success. |
| `LoadImage` (async command) | `anchor` (Control?) | Task | Image picker; sets the photo through `SetPhoto`. |
| `SetPhoto` (internal) | `bitmap` | void | Sets `Photo` (disposing the bitmap it replaces unless it is the same one) and marks it changed, as the unit editor does (A20-24). |

### SitePickerCards.cs

`ViewModels/SitePickerCards.cs` · 131 lines

The site picker's cards of a page (WP-31, A19-04): the Equipment Manager (and the Client Report Viewer through it) and Shielding each own one, built with the page's card builder; the page keeps its filter text, access rules, card content, unit header and open / switch logic, and forwards its bound names (`SiteCards`, `SiteStates`, `SelectedSiteState`, `SiteSummaryText`). No reference to its owner: a builder delegate in, a property-name callback out. Keeps no photos of its own (A17-19): cards are built with `PhotoLoader.TryGetCached` and the rest decode through `CardPhotoLoads`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PhotoWidth` (internal const) | - | int | 640 px, the width the card photos are decoded to. |
| `SitePickerCards` (ctor) | `buildCard` (Func<Sites, IImage?, SiteCard>), `changed` (Action<string>) | - | The page's card builder (given the cached photo or null) and the callback told `States`, `SelectedState` or `SummaryText` when one changes. |
| `Cards` | - | BulkObservableCollection<SiteCard> | The sites shown, in name order. |
| `States` / `SelectedState` / `SummaryText` | - | list / string? / string | States that have sites; the state chosen (null for all); "state · facility · N sites". |
| `SetState` | `value` (string?) | bool | Blank is null; false when already chosen; else stores it and reports `SelectedState` (the page then rebuilds). |
| `IsInState` | `s` (Sites) | bool | True for every state, or when the site's trimmed state matches (culture, case-insensitive). |
| `Rebuild` | `sites` (IReadOnlyList<Sites>), `matchesText` (Func<Sites, bool>) | IReadOnlyList<Sites> | Recomputes the states (replaced only when changed); drops a chosen state no site has any more (A03-01: the drop-down's "All states" and the cards agree after a reload); filters by text and state; builds the cards with their cached photos, the summary, and starts the missing photo decodes; returns the sites shown. |
| `Plural` (internal static) | `n`, `word` | string | "1 site" / "N sites". |
| `ApplyPhoto` (private) | `path`, `photo` | void | Puts an arrived bitmap on every card whose site has that stored path. |

The Site Workspace (`SiteWorkspaceViewModel.SitePicker.cs`) also owns one: its cards show units (retired ones left out), open follow-ups and an overdue chip, and a card calls `Show(siteId)`.

### SpecSheetViewModel.cs

`ViewModels/SpecSheetViewModel.cs`

The large Expand dialog of a unit's details (Site Workspace Unit details card, Equipment Manager details card): the unit's own facts, the reference model's line and the model's sections, over a dimmed page.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SpecSheetViewModel` (ctor) | `dialog` (DialogManager), `title`, `hint`, `sections` (IReadOnlyList<WorkspaceSpecSection>), `actions` ((label, Action) list) | - | Each action closes the sheet first, then runs (Edit Unit…, Open in Resources). |
| `Title` / `Hint` / `Sections` / `Actions` / `HasActions` | - | - | What `SpecSheetView` binds. |
| `CloseCommand` | - | void | Closes the dialog (also Esc). |

### UnitSpecs.cs

`ViewModels/UnitSpecs.cs`

Builds a unit's facts and its reference model's values as titled sections (`WorkspaceSpecSection`: `Title`, `Facts`, optional `Note`), shared by the Site Workspace and the Equipment Manager so both show the same thing.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `UnitSection` | `unit`, `due` (DueItem?), `nextDueText`, `intervalText` | WorkspaceSpecSection | "This unit": make and model, serial, service status (alert when not in service), room, location, department, local ID, model no., software, physicist, last tested, next due, interval, manufactured, installed, acceptance test, service contact and contract. |
| `ModelSections` | `model` (ReferenceModel), `linkName` (Func<ReferenceField, string, string?>) | list | The model's fields for its modality and unit type, core fields and filled ones, grouped by section in field order, plus "Model notes". |
| `Completeness` | `model` | string | "N of M core fields filled". |
| `Format` | `field`, `raw`, `linkName` | string? | Lists joined with ", ", links resolved to names, the field's unit appended. |
| `DatabaseLinkName` | `field`, `raw` | string? | A link's display name from the database (hybrid links to reference models, else components); null when it cannot be read. |

### SiteSummaryViewModel.cs

`ViewModels/SiteSummaryViewModel.cs` · 231 lines

Dialog view model summarising test performance for every unit of one modality at a site: tiles, a per-test table (limits, site average, each unit's average or latest), a per-unit chart for a chosen numeric test and a pass-rate chart. Reads results with `TestManager.GetResults(unitIds)` and due dates with `TestSchedule.GetSchedule`; nothing is written.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SiteSummaryViewModel` (ctor) | `dialog` (DialogManager), `site` (Sites), `units` (IReadOnlyList<Units>), `modality` (string?) | - | Keeps units with an id; modality options are those present at the site; selects the given (or first) modality, which triggers `Build()`; subscribes (weakly) to theme changes. |
| `RedrawChartsForTheme` | - | void | Rebuilds the test chart and pass-rate chart so colours follow the theme. |
| Display properties | get | various | `Site`, `Title`, `Subtitle`, `ModalityOptions`, `HasUnits`, `HasNoUnits`, `HasResults`, `ShowNoResults`; observable `SelectedModality`, `ShowLatest`, `Tiles`, `TableSource`, `ResultCount`, `ChartTests`, `SelectedChartTest`, chart series/axes/key properties. |
| `OnSelectedModalityChanged` | `value` | void | `Build()`. |
| `OnShowLatestChanged` | `value` | void | `BuildTable()`. |
| `Build` | - | void | Orders the modality's units by `UnitName`; reads all results for them in `Attempt` (errors are logged, results stay empty); sets the result count; computes per-test averages (renamed tests joined through `PerformanceAveragesViewModel.PublishedIdsOf`); builds the five tiles (units, sessions, within limits, last tested, next due), the table, chart test list (numeric tests) and pass rates. |
| `DueTile` | `c` (CultureInfo) | StatTile | "Next due" from `TestSchedule.GetSchedule`: "Now" when any unit was never tested, else earliest next-due date, with overdue and due-soon counts; "Due dates unavailable" on failure. |
| `BuildTable` | - | void | One row per site test: summarises each unit's results separately, builds a read-only `FlatTreeDataGridSource` with Test, Limits, Site average, Within limits and one column per unit. |
| `Cell` | `a` (TestAverage) | string | Latest value with status when `ShowLatest`; else mean with pass rate (numeric) or the pass-rate text. |
| `OnSelectedChartTestChanged` | `value` | void | `BuildTestChart(value)`. |
| `BuildTestChart` | `test` (TestAverage?) | void | Clears the chart, then one column per unit with its mean (rounded to decimals + 1) over pass/fail/recorded results, plus limit lines and key entries. |
| `BuildPassRates` | - | void | Horizontal bars of each unit's pass rate (percent, 1 decimal, units reversed), x axis 0-100 %. |
| `UnitName` (public static) | `u` (Units) | string | "<local id or Room x or serial> · <unit label>". |
| `Percent` (static) | `rate` (double?) | string | "n %" or "—". |
| `Close` (command) | - | void | Closes the dialog. |
| `SiteSummaryRow` (record) | `Test` (TestAverage), `UnitValues` (string[]) | - | Table row; `SiteValue` = "mean ± SD" for numeric tests else "—". |

### SiteViewModels.cs

`ViewModels/SiteViewModels.cs` · 279 lines

Two dialog view models for a site: `SiteContactsViewModel` (list/edit/delete the site's points of contact; physicists edit, clients read-only) and `SiteVisitViewModel` (today's visit plan: units overdue, never tested or due soon; start a test; export the plan CSV and the combined visit PDF).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SiteContactsViewModel` (ctor) | `dialog` (DialogManager), `site` (Sites), `readOnly` (bool) | - | Loads the contacts, selects the first (or starts a new one when editable and none exist). |
| Contacts properties | - | - | `Site`, `IsReadOnly`, `CanEdit`, `Title`, `Contacts`, `Changed`, `Selected`, `HasSelected`, `CanDelete`, `SaveText`, `HasNoContacts`, `FooterSaveCommand` (Save command for editors, null for read-only), `Name`, `Role`, `Phone`, `Email`, `Notes`, `IsPrimary`, `ValidationMessage`, `NameError`, `PhoneError`, `EmailError`. |
| `OnNameChanged`, `OnPhoneChanged`, `OnEmailChanged` | `value` | void | Clear the field's error. |
| `OnSelectedChanged` | `value` (SiteContact?) | void | Clears messages and copies the contact's fields into the edit boxes. |
| `Reload` | - | void | `Attempt` around `SiteContacts.ForSite`; failure goes to `ValidationMessage` and keeps rows; else replaces the list; raises `HasNoContacts`. |
| `New` (command) | - | void | Editable only: selects a new empty contact (primary when it is the first). |
| `Save` (command, CanExecute `HasSelected`) | - | void | Builds a `SiteContact` from the boxes, validates with `SiteContacts.Problem` (the offending field is found by re-validating partial contacts in the order name, email, phone), saves through `Attempt(SiteContacts.Save)`, marks `Changed`, reloads and selects the saved contact. |
| `Delete` (command) | - | void | Editable and saved contact only: asks first in `InnerDialog` ("Delete the contact \"name\"?", destructive Delete and Cancel, like the other site deletes); the Delete button runs `DeleteSelected`. A19-18. |
| `DeleteSelected` (public) | - | void | Editable and saved contact only: `Attempt(SiteContacts.Delete)`, marks `Changed`, reloads, selects the first. |
| `InnerDialog` | - | DialogManager | Host of the delete confirmation, shown over the contacts dialog (`DialogHost` in `SiteContactsView`). |
| `Close` (command) | - | void | Closes with `Success = Changed`. |
| `SiteVisitViewModel` (ctor) | `dialog`, `site` (Sites), `startTest` (Action<Units>), `day` (DateTime?) | - | Stores the callback, day (default today) and loads the plan. |
| Visit properties | get | various | `Site`, `Day`, `Title`, `DayText`, `Items` (VisitItem), `DoneToday`, `HasItems`, `HasDoneToday`, `Summary` ("n units to test · m completed today"; empty text mentions 30 days), `Message`, `HasMessage`. |
| `Reload` (public) | - | void | `Attempt` reading `SiteVisit.Plan(siteId, day)` and `SiteVisitReport.CompletedOn`; on failure shows the message, else replaces `Items` and `DoneToday`; raises summary flags. |
| `StartTest` (command) | `item` (VisitItem?) | void | Closes the dialog, then posts (background priority) the start-test callback for the item's unit. |
| `ExportPlan` (async command) | `anchor` (Control?) | Task | Saves the plan as a UTF-8 (with BOM) CSV via `ExportService.SaveAsync`; success or failure goes to `Message`. |
| `ExportVisitReport` (async command) | `anchor` | Task | Needs tests completed that day (else a message); saves one combined client-copy PDF of them. |
| `CreateVisitPdfAsync` (internal) | `done` (IReadOnlyList<(Units, TestSession)>) | Task<byte[]> | `TestReportService.GenerateCombinedPdfAsync` with client-copy render options and a "Site visit – site – date" title. |
| `Close` (command) | - | void | Closes the dialog. |

### StepImageLoader.cs

`ViewModels/StepImageLoader.cs` · 108 lines

Loads walkthrough step pictures for the View Suite dialog and the testing walkthrough (code review WP-64, S12-4; both used to hold their own copy). Owned by composition: each view model keeps one and forwards its test counters.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LoadAsync` | `steps` (IEnumerable<WalkthroughStepDisplay>), `store` (Func<ContentImageStore>) | Task | Collects the steps with images; reads their files on the thread pool through `LatestOnly` (a newer call supersedes an older one); on the UI thread shows each picture if still current; cancellations and superseded loads return quietly. |
| `Cancel` | - | void | Bumps the load version and cancels the running load. |
| `PoolRead`, `Requests`, `Applied` | get | Task / int | The latest pool read, the calls to `LoadAsync`, the loads that showed their pictures (for tests). |
| `Show` (private) | `steps`, `bytes`, `version` | void | If still current, gives each step its bitmap. |
| `PictureOf` (internal static) | `bytes` (byte[]?) | Bitmap? | Decodes the bytes; null for null or undecodable data (ArgumentException, InvalidOperationException, NotSupportedException, as typed catches). Also used by the designer's `WalkthroughStepsPanel`. |

### SuiteTestSymbols.cs

`ViewModels/SuiteTestSymbols.cs` · 55 lines

Symbols of a suite test for the typeset formula. Moved out of `TestSessionEditorViewModel.cs` (code review WP-36); since WP-64 (S20-2) the one implementation for the View Suite dialog, the testing walkthrough and the test designer (which passes its pages).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SuiteTestSymbols` | `inputs`, `constants`, `pages` (IReadOnlyList<SuitePage>?, default null) | - | `IFormulaSymbols` giving typeset formulas the input/constant symbols and nominal/constant values, and page symbols when pages are given |
| `SuiteTestSymbols.SymbolFor` / `ValueTextFor` | `path` (ReferencePath) | `string?` | Symbol field (blank is null) or invariant "R" value text for Input and Const references; `SymbolFor` of a Data reference is `PageSymbol` |
| `SuiteTestSymbols.PageSymbol` (private) | `path` | `string?` | Symbol of the page cell (`page.cell`) or column (`page.table.column`) as written (not blank-checked); null without pages |

### SuiteViewerViewModel.cs

`ViewModels/SuiteViewerViewModel.cs` · 475 lines

The read-only "View Suite" dialog: shows the resolved test suite (suite version plus make/model override layers) for a unit's `SuiteAssignment` - sections, tests with inputs, typeset formula symbols, limits, criteria, walkthrough steps (with images loaded lazily off the UI thread) and manufacturer notes. Holds no readings and writes nothing. Declares three display classes (`SuiteViewerInput`, `SuiteViewerTest`, `SuiteViewerSection`) and the dialog view model (`IDisposable`; releases step images on close).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SuiteViewerInput` (class) | ctor: `input` (SuiteInput) | - | One input line: label (id fallback), unit, target (nominal, "G" current culture), readings text ("1" -> none, "n"/"N" -> "as many readings as are taken", else "<n> readings") and combined `Text` "Label (unit) · target x · readings". Properties `Label`, `Unit`, `TargetText`, `ReadingsText`, `Text`. |
| `SuiteViewerTest` (class) | ctor: `number` (int), `resolved` (ResolvedTest), `constants` (IReadOnlyList<SuiteConstant>), `make`, `model` (string?), `store` (Func<ContentImageStore>?), `suite` (ResolvedSuite?), `pageSet` (SuiteViewerPageSet?), `pages` (IReadOnlyList<SuitePage>?: the suite's pages for the Symbol of page variables in the typeset formula, default the pages of `suite`; A20-08) | - | Builds a test entry: number, name, id, kind (Checklist / Informational), override-layer text, reference, inputs, formula and symbols, result unit, limits (`LimitsOf`), criteria (hidden when equal to the limit text), walkthrough (purpose, equipment, steps with images attached to the store, notes) and the manufacturer notes that apply to make/model. `Pages` come from `pageSet.PagesFor(Id)`; when only `suite` is given (no `pageSet`), a page set is built for this one test. |
| `SuiteViewerTest` display properties | get | string/bool/list | `Test`, `Pages`, `Number`, `Name`, `Id`, `IdText`, `IsInformational`, `KindText`/`HasKindText`, `LayerText`/`HasLayerText`, `Reference`/`HasReference`, `Inputs`/`HasInputs`, `Formula`/`HasFormula`, `FormulaSymbols`, `ResultUnit`/`ResultUnitText`/`HasResultUnit`, `LimitText`/`LimitsLine`/`HasLimits`, `CriteriaText`/`HasCriteria`, `Purpose`/`HasPurpose`, `EquipmentText`/`EquipmentLine`/`HasEquipment`, `Steps`/`HasSteps`, `Notes`/`HasNotes`, `UnitNotes`/`HasUnitNotes`. |
| `SuiteViewerTest.LimitsOf` (internal static) | `test` (SuiteTest) | string | Checklist -> "All items pass"; informational -> empty; no limits -> `TestFormat.Limits(null, null, ...)`; a pass formula -> the criteria text or "Pass when: ..."; plain numeric min/max -> formatted limits; otherwise "minimum <expr> · maximum <expr>" (formulas). |
| `SuiteViewerTest.TryLiteral` (private static) | `text` (string?), `value` (out double?) | bool | True for empty (value null) or an invariant-culture number. |
| `SuiteViewerSection` (class) | ctor: `name` (string), `tests` | - | A heading (`Heading` upper-case) and its tests. |
| `SuiteViewerViewModel` (ctor) | `dialog` (DialogManager), `assignment` (SuiteAssignment), `assignmentText`, `noticeText` (string), `stepImageStore` (ContentImageStore?) | - | Sets title, version, release, equipment, general notes and constants lines; groups the resolved tests by section (case-insensitive, first-appearance order) and numbers them in display order; wires the image opener to every step. Builds one `SuiteViewerPageSet` for the whole dialog and gives every test its pages from it. |
| `SuiteViewerPageSet` (class, `ViewModels/SuiteViewerPageSet.cs`) | ctor: `suite` (ResolvedSuite) | - | Once per dialog: `PageReadAnalysis.Analyze`, builds every page read-only with `PageDemoData`, `PageEvaluator.Evaluate`, shows the results. `PagesFor(testId)` (IReadOnlyList<InputPageViewModel>) returns, in suite order, the pages the test owns plus the shared pages it reads; a shared page is the same view model under every test that reads it. |
| Header properties | get | string/bool/list | `Assignment`, `Title`, `VersionText`, `ReleaseName`, `HasRelease`, `SubtitleText`, `AssignmentText`, `NoticeText`, `HasNotice`, `Equipment`/`EquipmentLine`/`HasEquipment`, `GeneralNotes`/`HasGeneralNotes`, `Constants`/`ConstantsLine`/`HasConstants`, `Sections`, `TestCount`, `CountText`. |
| `Close` (command) | - | void | `ReleaseImages()` then closes the dialog. |
| `StepImageStore` (internal) | get/set ContentImageStore | - | Where step images are read from (tests point it at a temp folder). |
| `SuitePages` (internal) | get | IReadOnlyList<SuitePage> | The resolved suite's pages, for the walkthrough's typeset-formula symbols (A20-08). |
| `AllSteps` | get | IEnumerable<WalkthroughStepDisplay> | Every step of every test shown. |
| `ImageOpener` | get/set Action<string,string>? | - | How a step picture opens full size (default `OpenStepImage`); setting it re-wires all steps. |
| `InnerDialog`, `CreateInnerDialog` | - | DialogManager | Nested dialog host with the document viewer registered. |
| `OpenStepImage` (internal) | `title`, `file` (string) | void | Opens `DocumentViewerViewModel` on `InnerDialog` and starts its load (not awaited). |
| `EnsureImagesLoading` | - | void | First call starts `LoadImagesAsync` (kept in `ImagesLoad`); later calls do nothing. |
| `LoadImagesAsync` | - | Task | Sets the requested flag and loads the pictures of `AllSteps` with the dialog's `StepImageLoader`. Counters `ImageLoadRequests`/`ImageLoadsApplied` (from the loader) exist for tests. |
| `ReleaseImages` / `Dispose` | - | void | Clears the requested flag, cancels the running load (`StepImageLoader.Cancel`) and releases each step's image. |

### TaskEditorViewModel.cs

`ViewModels/TaskEditorViewModel.cs` · 544 lines

Create/edit dialog for a calendar task (used by the Dashboard calendar, the Boards page and a unit's task list): name, description, notes, all-day or timed dates, undated tasks, assignee, board column, site/unit/follow-up links, image attachments (stored as blobs) and, for existing tasks, an audit history. Saving goes through `CalendarTaskRepository.SaveTask` (checks edit access and assignee) and, for a changed column of an existing task, `MoveTask`. Also declares `TimeOption`, `BoardColumnChoice` and `LinkChoice` records.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TimeOption` (record) | `Value` (TimeSpan) | - | A time of day; `Label` "h:mm tt". |
| `BoardColumnChoice` (record) | `Id`, `BoardId` (int), `Label` (string), `Type` (BoardColumnType) | - | Column choice "Board · Column". |
| `LinkChoice` (record) | `Id` (int?), `Label` (string) | - | A link target; `None` has null id. |
| `TaskEditorViewModel` (ctor, short) | `task` (CalendarTask?) - null to add, `defaultDay` (DateTime), `dialogManager`, `draft` (CalendarTask?) | - | Delegates to the long constructor with column 0 and dated. |
| `TaskEditorViewModel` (ctor, long) | plus `newTaskColumnId` (int), `startUndated` (bool) | - | Uses the task, the draft or a new task (9:00-10:00 on the day, assigned to the current user); locks the name for "Test due" tasks; admins can pick any user (others only themselves; an unavailable current assignee is kept); loads attachments for existing tasks; builds 15-minute time options; copies fields; detects an all-day task (midnight to midnight, end after start); sets `CanSave` (new, or `BoardRules.CanChange`) and `HasDate`; `LoadBoardsAndLinks`. |
| State properties | - | - | `Name`, `Description`, `Notes`, `IsAllDay`, `HasDate`, `SelectedColumn`, `SelectedSite`/`SelectedUnit`/`SelectedFollowUp`, `StartDate`, `StartTime`, `EndDate`, `EndTime`, `AssignedUser`, `ErrorMessage`, `NameError`, `AssignedUserError`. |
| Derived/display properties | get | various | `SavedStartAt`, `SavedTaskId`, `IsNew`, `IsNameLocked`, `NameLockedHint`, `Title`, `Subtitle`, `SaveText`, `SaveIcon`, `ShowTimes`, `CanSave`, `ReadOnlyHint`, `AllowDelete` (init), `CanDelete` (host allows, existing task, admin), `DeleteRequested`, `ColumnChoices`, `HasColumnChoices`, `SiteChoices`, `UnitChoices`, `FollowUpChoices`, `History`, `HasHistory`, `HasErrorMessage`, `HasAttachments`, `CanChangeAssignee`, `AssigneeHint`, `Users`, `Attachments`, `TimeOptions`. |
| `StartTimeOption`, `EndTimeOption` | get/set TimeOption? | TimeOption? | Map between the combo boxes and `StartTime`/`EndTime`. |
| `OnNameChanged`, `OnAssignedUserChanged` | `value` | void | Clear the field's error. |
| `RequestDelete` (command) | - | void | When allowed, marks `DeleteRequested` and closes with success so the host deletes the task. |
| `LoadBoardsAndLinks` | `newTaskColumnId` (int) | void | In `Attempt` (failure leaves the lists empty): fills column choices (new tasks never start in a Done column), selects the task's/requested column, loads all sites and units, selects site/unit/follow-up, and for existing tasks adds the 25 latest audit entries. |
| `FillUnits` | - | void | Unit choices for the chosen site (all units without a site), "label · S/N serial". |
| `FillFollowUps` | - | void | Open follow-ups of the chosen unit (plus the task's own, even when resolved) from `TestIssues.Get`. |
| `OnSelectedSiteChanged` | `value` (LinkChoice) | void | Unless loading: refills units (keeping the unit when still listed), refills follow-ups and clears the follow-up. |
| `OnSelectedUnitChanged` | `value` | void | Unless loading: refills follow-ups and clears the follow-up. |
| `AddTimeOption` | `time` (TimeSpan) | void | Inserts an off-grid time into the sorted option list. |
| `OnStartDateChanging`, `OnStartTimeChanging` | `oldValue`, `newValue` | void | Call `ShiftEnd` so moving the start keeps the task length. |
| `ShiftEnd` | old/new date and time | void | Guarded by `_adjustingEnd`; all-day/untimed: keeps the day count; timed: keeps the duration (default 1 h when the old end was not after the start), adding the new end time to the options. |
| `AddImage` (async command) | `topLevel` (TopLevel?) | Task | Multi-select image picker; skips files over 10 MB or unreadable (IO/permission errors), reads bytes, sets content type from the extension, loads the thumbnail and adds the attachment; `ErrorMessage` lists skipped files. |
| `RemoveAttachment` (command) | `attachment` (TaskAttachment?) | void | Removes it from the list and remembers saved ones (Id != 0) for deletion on Save. |
| `Save` (command) | - | void | Validates name, assignee, `CanSave` and dates (end after start; all-day last day not before first); writes the fields onto `_task` (a copy of the edited task, `new CalendarTask(task)`) (unit link replaces site link; follow-up only with a unit); refuses a column move that `BoardRules.PlanMove` forbids; saves via `Attempt(CalendarTaskRepository.SaveTask(...))` with new attachments (Id == 0; `SaveTask` gives them their ids once committed, so pressing Save again after a failed card move does not add them twice) and removed ids; as soon as it succeeds copies `_task` back into the listed task (`CopyFrom`), so a refused or failed save, or Cancel, leaves the listed task unchanged; for an existing task with a changed column calls `MoveTask(taskId, columnId, -1, user)` (reports "saved, but card not moved" on failure/refusal and stays open); records `SavedStartAt` and closes with success. |
| `Cancel` (command) | - | void | Closes without success. |
| `ContentTypeFor` (static) | string | string | Image MIME type by extension (default octet-stream). The trim-or-null of the description and notes is `TextTools.NullIfBlank`. |

### TestEntryViewModel.cs

`ViewModels/TestEntryViewModel.cs` · 266 lines

One test card of the testing dialog: its inputs, evaluation, previous value and result. Moved out of `TestSessionEditorViewModel.cs` unchanged (code review WP-36).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TestEntryViewModel` (class) | `owner`, `definition`, `index`, `stored`, `isFirstInSection`, `previous`, `suiteTest`, `notPerformed` | - | One test card: inputs, live evaluation, limits, notes, previous value |
| `TestEntryViewModel` ctor | as above | - | Creates input view models (target shown wherever an input has a nominal on a non-checklist suite test), previous value/status, then evaluates |
| Test card state | - | - | `PreviousValue/PreviousStatus/HasPrevious/PreviousText/PreviousShortText`, `IsSingleRow`, `HasReadingLines`, `Definition`, `Index`, `IsFirstInSection`, `Section`, `SectionHeader`, `Name`, `Number`, `Criteria`, `Reference`, `HasReference`, `IsInformational`, `HasLimits`, `SuiteTest`, `SuiteResult`, `IsChecklist`, `HasTargets`, `CanEdit`, `IsReadOnly`, `Inputs`, `Status`, `IsPass`, `IsFail`, `IsRecorded`, `IsPending`, `ResultText`, `Detail`, `HasDetail`, observable `Notes`, `NotPerformed`, `Evaluation` |
| `IsSharpChange` / `ChangeText` | - | `bool` / `string` | Result moved more than the drift threshold from the previous value; text "Changed +x% since the previous test..." |
| `LimitText` | - | `string` | Evaluated limits for a suite test, else the criteria when the pass rule is a formula, else the definition's text (empty for informational) |
| `IsPropagatedNotPerformed` / `NotPerformedReason` | - | `bool` / `string` | True when Not performed because a needed test was not performed or the Applies condition failed; the reason text |
| `FillFrom` | `earlier` (TestResult) | `int` | Copies earlier readings (by input id and reading index; "n" inputs grow) into empty boxes, and the earlier target; returns count |
| `ApplySuiteResult` | `result` (SuiteTestResult) | void | Stores the engine result and raises dependent properties |
| `OnNotPerformedChanged` | `value` | void | Refresh page homes/visibility and re-evaluate |
| `Evaluate` | - | void | Suite: `ReevaluateFrom`; protocol: `TestEvaluator.Evaluate` then update summary |
| `Values` | - | `Dictionary<string,string?>` | Flat key/value inputs of the test (readings, targets) plus page keys |
| `ShowWalkthrough` ([RelayCommand]) | - | void | Jump to this test's walkthrough |
| `ToResult` | - | `TestResult` | Suite: from the engine's stored value/status/limits; protocol: re-evaluates and rounds to decimals+2 (max 8) |

### TestEquipmentViewModels.cs

`ViewModels/TestEquipmentViewModels.cs` · 469 lines

Two view models for test instruments (meters, chambers, phantoms, check sources). `TestEquipmentViewModel` is the Test Equipment page (physicist applications): a grouped grid by category with a text filter, a detail pane, retire/delete and an editor dialog. `InstrumentEditorViewModel` is the add/edit dialog (also opened as the check-source dialog from a shielding verification). Data via `InstrumentManager` (GetInstruments, Save, UsageCount, Delete); the page loads through `Loading.Run`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TestEquipmentViewModel` (ctor) | - | - | Creates dialog/toast managers (instrument editor registered), builds the grouped grid (Instrument, Type, Serial number, Calibration due, Status chip), keeps `Selected` in sync with the grid, sets `CanEdit` from `HomeViewModel.CanOpenPhysicistApplications` and calls `Refresh()`. |
| State properties | - | - | `Dialog`, `Toast`, `Items`, `Groups`, `Source`, `FilterText`, `Selected`, `ShowRetired`, `Summary`, `CanEdit`; derived `HasNoItems`, `IsFiltering`, `NoMatches`, `HasSelected`, `SelectedIsRetired`, `RetireText`, `SelectedHeading`, `SelectedType`, `SelectedStatusChip`. |
| `OnFilterTextChanged` | `value` | void | Rebuilds groups; clears `Selected` when it no longer appears in the groups. |
| `ClearFilter` (command) | - | void | Empties the filter. |
| `MatchesFilter`, `Contains` | `instrument` / `value`, `text` | bool | Case-insensitive contains over name, category, make/model, serial. |
| `StatusBadgeClass` (public static) | `instrument` | string | Retired -> Neutral; Expired -> Fail; DueSoon -> Warning; Current -> Pass; else Neutral (as of today). |
| `TypeText` (public static) | `i` (TestInstrument) | string | Category or "Uncategorized". |
| `OnShowRetiredChanged` | `value` | void | `Refresh()`. |
| `Refresh` (command, public) | - | void | `Loading.Run` of `InstrumentManager.GetInstruments(showRetired)`; applies: replaces items, rebuilds groups, summary "n in use · n calibration expired · n due within N days", re-selects the previously selected instrument. |
| `Select` | `instrument` (TestInstrument?) | void | Sets `Selected` and selects its grid row. |
| `BuildGroups` | - | void | Groups matching items by category in `TestInstrument.Categories` order, expands all, raises `NoMatches`. |
| `Add`, `Edit` (commands), `OpenEditor` | `existing` (TestInstrument?) | void | Open `InstrumentEditorViewModel` (when `CanEdit`); on success refresh, select the saved instrument and show a notice. |
| `ToggleRetired` (command) | - | void | Flips `IsRetired` on the selected instrument and saves via `Try` (flips back on failure); notice and refresh on success. |
| `Delete` (command) | - | void | Counts uses (`UsageCount`); refuses with a notice (retire instead) when used; else a confirmation dialog, `InstrumentManager.Delete` via `Try`, clears selection and refreshes. |
| `InstrumentEditorViewModel` (ctor) | `dialog` (DialogManager), `existing` (TestInstrument?) | - | For an edit copies all fields (activity/max reading as "0.######" text, activity unit default µCi, reading unit default µSv/h; dates to date part). |
| `ForCheckSource` (static) | `dialog`, `existing` | InstrumentEditorViewModel | Editor with the category fixed to Check source (`IsCheckSourceDialog`). |
| Editor header/option properties | get | various | `IsNew`, `IsCheckSourceDialog`, `CanChooseCategory`, `DialogTitle`, `SaveText`, `Categories`, `NuclideOptions`, `ActivityUnitOptions`, `ReadingUnitOptions`, `IsCheckSource`, `ShowMeterFields`, `Today` (settable for tests), `Result`, `HasValidationMessage`. |
| Editor state properties | - | - | `Name`, `Category`, `Nuclide`, `ActivityText`, `ActivityUnit`, `ActivityReferenceDate`, `MaxReadingText`, `ReadingUnit`, `Make`, `Model`, `SerialNumber`, `CalibrationDate`, `CalibrationDue`, `CalibratedBy`, `CertificateNumber`, `Notes`, `ValidationMessage`, `NameError`, `ActivityError`, `MaxReadingError`. |
| `ActivityTodayDisplay` | get | string | Guidance text or "Activity today: x unit (y MBq)" using the instrument's decay-corrected activity for `Today`. |
| `OnNameChanged`, `OnActivityTextChanged`, `OnMaxReadingTextChanged` | `value` | void | Clear the field's error. |
| `OnCalibrationDateChanged` | `value` (DateTime?) | void | Fills an empty due date with the calibration date plus one year. |
| `Save` (command) | - | void | Requires a name; for check sources parses activity (> 0, optional); for meters the maximum reading (> 0, optional); writes all fields onto a clone of the instrument (`TestInstrument.Clone`; nuclide/reference only for check sources); `Attempt(InstrumentManager.Save)`; on success copies the clone back into the listed instrument (`CopyFrom`), sets `Result` and closes with success; a refused or failed save, or Cancel, leaves the listed instrument unchanged. |
| `Cancel` (command) | - | void | Closes without success. |
| `Clean`, `NumberText`, `TryParseNumber` (internal static) | string? / double? | string? / string / bool | Trim-or-null; "0.######" text; parse in current culture then invariant. |

### TestInputViewModel.cs

`ViewModels/TestInputViewModel.cs` · 205 lines

One input of a test card with its readings. Moved out of `TestSessionEditorViewModel.cs` unchanged (code review WP-36).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TestInputViewModel` | `entry`, `test`, `input`, `stored`, `isFirst`, `hasTarget`, `suiteInput` | - | One input (readings or checklist item); creates reading boxes from stored values (multi-reading inputs via `ReadingKeys.ReadList`; "n" inputs keep one empty box) and target default from nominal |
| Input state | - | - | `Input`, `SuiteInput`, `Readings`, `IsMultiReading`, `IsOpenEnded`, `Entry`, `IsFirst`, `Label`, `Unit`, `LabelWithUnit`, `IsChecklist`, `IsNumeric`, `IsSingleNumeric`, `HasTarget`, `CanEdit`, `IsReadOnly`, `Choices`, `ValuePlaceholder`, `Value` (first reading get/set), `Target`, `IsInvalid`, `NeedsReading` |
| `HasHole` | - | `bool` | True when an "n" input has an empty box before its last filled one |
| `TestInputViewModel.FirstEmptyReading` | - | `ReadingViewModel?` | First empty box |
| `ReadingAt` | `index` (int, 1-based) | `ReadingViewModel?` | Reading box by index; grows an "n" input up to the max |
| `EarlierReading` | `earlier` (TestResult), `index` | `string?` | Stored text of that reading in an earlier result (plain id or `id#n`) |
| `ReadingChanged` | `reading` | void | Keeps one trailing empty box for "n" inputs, raises Value/IsInvalid/NeedsReading, evaluates the test |
| `KeepOneEmptyReading` | - | void | Trims extra trailing empty boxes and appends one empty box when the last is filled |
| `OnTargetChanged` | `value` | void | Re-evaluates the test |
| `WriteTo` | `values` | void | Writes non-empty readings under `id` or `id#n` (numbers normalised), and the target only when it differs from the nominal |
| `NormalizeNumber` | `text` (string) | `string` | Text kept when it already reads the same invariantly; else the current-culture number written with "R" invariant; non-numbers kept as typed |

### TestSessionEditorViewModel.cs

`ViewModels/TestSessionEditorViewModel.cs` · 791 lines

The testing dialog: the main partial of `TestSessionEditorViewModel`. Its card, input, reading, walkthrough, symbol and instrument types each have their own file (`CarriedResultViewModel.cs`, `TestEntryViewModel.cs`, `TestInputViewModel.cs`, `ReadingViewModel.cs`, `WalkthroughStepDisplay.cs`, `WalkthroughEntryViewModel.cs`, `SuiteTestSymbols.cs`, `InstrumentChoiceViewModel.cs`). The Test Equipment tab and the result counts are child view models (`SessionEquipmentViewModel.cs`, `SessionSummaryViewModel.cs`); moving around the dialog (Enter between readings, step images, closing, scrolling) is in `TestSessionEditorViewModel.Navigation.cs`. The dialog has tabs (Tests, Walkthrough, Summary, Equipment, Images). Two construction paths: the legacy `TestProtocol` path (results from `TestEvaluator`) and the suite path (`ResolvedSuite`, results from `SuiteTestEvaluator` with a dependency graph, carried results for retests, input pages). Reads: previous completed test (`TestManager.GetPreviousCompleted`), instruments (through `SessionEquipment`, from `InstrumentManager.GetInstruments`), carried results for stored retests. Writes via `TestManager.SaveSession` (tables of test sessions/results/instruments) and `TestIssues.LinkRetest`. Registers a draft saver with `CrashHandler` so an unexpected error saves a draft. Trial mode never writes. Unsaved-change detection compares a JSON snapshot (`CurrentState`).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TestSessionEditorViewModel` (class) | - | - | The testing dialog view model |
| `TestSessionEditorViewModel(dialog, site, unit, protocol, existing, readOnly, retestOf)` | `dialog` (DialogManager), `site` (Sites), `unit` (Units), `protocol` (TestProtocol), `existing` (TestSession?), `readOnly` (bool), `retestOf` (TestSession?) | - | Protocol path constructor. Read-only if requested or the current user cannot edit client data. Sets date (yyyy-MM-dd), type (Post-repair for a retest), physicist; a retest shows only the failed tests (or the ones it holds on reopen); loads the previous completed test; builds one `TestEntryViewModel` and `WalkthroughEntryViewModel` per test; keeps results for tests no longer in the protocol in `_archived`; loads instruments, summary, images; snapshots state; registers the crash draft saver unless read-only |
| `TestSessionEditorViewModel(dialog, site, unit, resolved, session, readOnly, mode)` | `resolved` (ResolvedSuite), `session` (TestSession), `mode` (SessionMode Normal/Trial) | - | Suite path constructor. Builds a protocol view of the suite (`ProtocolOf`), unit attributes from the session snapshot, start notice and suite notices, dependency graph, previous test, carried results, per-test entries (marks tests Not performed from stored status/`:markedNotPerformed`, propagated Not performed handled via graph and left-out ids), for-each headers, carried result rows, input pages, evaluates every test in graph order, then archive, instruments, summary, images, state snapshot; no crash draft saver in trial |
| Mode/state properties | - | - | `Site`, `Unit`, `Protocol`, `IsReadOnly`, `CanEdit`, `IsNew`, `Mode`, `IsTrial`, `ShowSessionActions`, `ShowSaveDraft`, `ShowComplete`, `CanLinkImages`, `Title`, `IsRetest`, `RetestText`, `IsSigned`, `CanSaveDraft`, `NeedsAmendmentReason`, `CompleteText`, `SignedText`, `StartNotice`/`HasStartNotice`, `SuiteNotices`/`HasSuiteNotices`, `CarriedResults`/`HasCarriedResults`, `Result` (saved session), `HasPrevious`, `PreviousText`, `CanFillFromPrevious`, `Subtitle`, `ProtocolText`, `ProtocolProblem`/`HasProtocolProblem`, `ProtocolFile`, `TestTypes`, `Tests`, `Walkthrough`, `SessionEquipment`, `Summary`, `ProtocolDescription`, `Equipment`, `GeneralNotes`, `HasEquipment`, `HasGeneralNotes`, `IsClosed`, `IsConfirmingClose`, `CloseSaveText`, `HasUnsavedChanges`, `SuiteConstants` |
| Observable properties | - | - | `AmendmentReason`, `InfoMessage` (notifies `HasInfoMessage`), `SelectedTabIndex`, `TestDateText`, `TestType`, `Physicist`, `SessionNotes`, `ValidationMessage` (notifies `HasValidationMessage`) |
| `SessionEquipment` | - | `SessionEquipmentViewModel` | The Test Equipment tab, created in both constructors with `() => CanEdit`; the dialog binds `SessionEquipment.Instruments`, `HasInstruments`, `InstrumentsSummary`. |
| `Summary` | - | `SessionSummaryViewModel` | The result counts, overall result and progress (Summary tab and footer). |
| `ReevaluateFrom` | `changed` (TestEntryViewModel) | void | Suite path only (and not while loading): re-evaluates the test and its transitive dependants in order, then updates page display and summary |
| `EvaluateSuiteEntry` | `id` (string) | void | Evaluates one suite test: an "Resolve the page conflict" Incomplete result when a conflicted page is read by it, else `SuiteTestEvaluator.Evaluate` with the dialog's `Rules` and the entry's values, constants, results so far, Not performed flag, unit attributes, left-out ids and page slots; stores in `_suiteResults` and applies to the entry |
| `EarlierResult` | `earlier` (dictionary of TestResult), `ids` (ids to try) | `TestResult?` | First result found for the test id or its previous ids |
| `ReadsLeftOut` | `test` (SuiteTest), `leftOutIds` | `bool` | Parses the test's formula/limits/when and reports whether any references a test left out by a condition |
| `Comparable` | `earlier` (TestResult), `test` (SuiteTest) | `bool` | True when the earlier result is of the same kind (checklist or not) and has the same result unit |
| `CarriedFor` | `session`, `resolved`, `fromDate` (out) | `List<TestResult>` | The session's carried results, or (for a reopened stored draft retest) re-reads them along the retest chain (`TestSessionFactory.CarriedForStoredRetest`); SqliteException is logged and gives an empty list |
| `ProtocolOf` | `resolved`, `session` | `TestProtocol` | Maps the resolved suite to the protocol shape the dialog/report use (method "checklist"/"informational"/"formula", literal numeric limits only) |
| `LiteralLimits` | `limits` (SuiteLimits?) | `TestLimits?` | Parses min/max with invariant culture; null when neither is a plain number |
| `TestDate` | get/set `DateTime?` | `DateTime?` | Parses `TestDateText` (yyyy-MM-dd exact, else current culture); setter writes the invariant text |
| `LoadInstruments` | `existing` (TestSession?) | void | Calls `SessionEquipment.Load(existing, IsReadOnly, TestDate or today)` |
| `OnTestDateTextChanged` | `value` | void | Raises `TestDate` and calls `SessionEquipment.Evaluate` for the new day |
| `UpdateSummary` | - | void | Calls `Summary.Update` with every test's status, then refreshes groups |
| `BuildSession` | `status` (string) | `TestSession` | Builds the session as entered: ids/stamps/signature of the existing session, `FormulaRules` of the dialog's `Rules`, results of every entry plus archived ones, selected instruments (`SessionEquipment.Selected`), overall result over `CountedResults` (as the summary: not rows kept for left-out tests) |
| `SaveDraft` / `Complete` ([RelayCommand]) | - | void | Save as Draft / Complete (Complete is disabled while page conflicts exist) |
| `Save` | `status` (string) | `bool` | Persists, `FinishClosing`, closes the dialog with Success; no-op in trial |
| `Persist` | `status` (string) | `bool` | Refuses read-only/trial and (Complete or signed) with conflicts; flushes page timer; validates unit saved, date, amendment reason and, for a retest, `TestIssues.RetestLinkProblem` (before anything is saved); builds the session (a signed one through `BuildAmendment`, which may reopen the dialog instead: false), `PreparePageSave`, `TestManager.SaveSession` (the save and, when complete, its follow-ups commit together; WP-68), `Stored`, then the retest link (the only step after the commit); Sqlite/UnauthorizedAccess/InvalidOperation errors become `ValidationMessage`: before the commit the dialog goes back to the stored rules (`RestoreStoredRules`), after it `StoredButFailed` keeps it on what was saved; the amendment rules are cleared however the save ends |
| `SaveDraftAfterError` | - | `string?` | Crash handler callback: saves a draft (never for completed, signed, read-only or trial sessions); returns a description or null |
| `ExportPdf` ([RelayCommand], async) | `anchor` (Control?) | `Task` | Builds the current session and saves a client-copy PDF via `ExportService.SaveAsync`; shows a message |
| `CreateExportPdfAsync` | `session` | `Task<byte[]>` | Client-copy PDF on the session's stamped template |
| `Cancel` / `RequestClose` | `afterClose` (Action?) | void | Close; with unsaved changes asks Save / Discard / Cancel in an inner dialog; `afterClose` runs after closing |
| `SaveAndClose`, `DiscardAndClose`, `KeepEditing`, `CloseWithoutSaving` | - | void | Answers of the unsaved-changes question and the plain close (stops the timer, unregisters the crash saver, closes the dialog) |
| `CurrentState` | - | `string` | JSON snapshot of date text, type, physicist, notes, reason, each test's non-empty values/notes/Not performed, selected instruments |

### TestSessionEditorViewModel.ForEach.cs

`ViewModels/TestSessionEditorViewModel.ForEach.cs` · 37 lines

Two small partials: `TestSessionEditorViewModel.ApplyForEachHeaders` and the `ForEachHeader` property of `TestEntryViewModel`. A for-each test (one instance per detector/transducer/collimator, ids "base@key") gets one heading above the first instance of each consecutive run.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TestSessionEditorViewModel.ApplyForEachHeaders` | - | void | Walks `Tests`; for the first instance of each run counts the consecutive instances with the same base id and sets `ForEachHeader` to "<base name> — for each <singular kind> (<count>)" (base name = name before the last " — "; singular = plural kind with trailing 's' trimmed). |
| `TestEntryViewModel.ForEachHeader` | get / internal set string? | - | The heading text or null. |
| `TestEntryViewModel.HasForEachHeader` | get | bool | True when a heading is set. |

### TestSessionEditorViewModel.FormulaRules.cs

`ViewModels/TestSessionEditorViewModel.FormulaRules.cs` · 211 lines

Formula rules in the testing dialog (WP-69; architecture.md D139): a Complete or signed test session opens with the rules it was saved with, a draft, a new session and a trial run with the newest; saving an amendment of an older-rules session re-evaluates it with the newest rules (reopening the dialog on the revised test list first when they change it; back to the stored rules when the save fails), and on opening a notice names the tests added or left out and the results and calculated page cells that would change (as D125). A session with newer rules (`TestSession.HasNewerRules`) opens read-only with a notice.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Replaced` (event) | `TestSessionEditorViewModel` | - | Raised in place of a save when the newest rules change an amendment's test list: the dialog to show instead (this one has closed); `UnitTestingViewModel.ShowEditor` shows it. |
| `IsReplaced` | - | bool | True once this dialog closed for the one raised by `Replaced` (its cancel callback then does not raise `EditorCancelled`). |
| `Rules` (internal) | - | `FormulaRuleSet` | The rules the dialog evaluates with: the newest while an amendment is saved, else those of the record it last saved (`_savedRules`), else the stamped session's `TestSession.Rules`, else the newest. |
| `Stored` | `session` | void | Once a save has committed: `RecordPageSave`, the id, `_savedRules`, `Result` and the saved-state snapshot. |
| `StoredButFailed` | `error` | `string` | The message when the step after the commit (the retest link) failed ("The test was saved, but Olympus could not finish: ..."); for a signed session clears the amendment reason (and the snapshot), so saving again needs a new reason and never repeats the amendment. |
| `EvaluateOnOpen` | - | void | Evaluates every suite test in graph order (the constructor's first evaluation); for a session with newer rules sets `InfoMessage` to `FormulaRuleSets.NewerRulesText`, else for an editable signed session with older rules to `FormulaRulesNotice`. |
| `FormulaRulesNotice` | - | `string?` | Evaluates the suite with the session's rules and the revised suite (`RevisedSuite`) with the newest (`EvaluateAll`, nothing shown changes) and names the tests added or left out (`ListChangeText`), each test whose status or stored value differs ("Less than: 1.000 Pass → 1.000 Fail") and each calculated page cell that differs (`CellChanges`, "Page › C: 10.00 → 5.00"); null when nothing does. |
| `Shown` (static) | `entry`, `result` | `string` | Formatted value and status of one result, for the notice. |
| `CellChanges` / `CellText` (static) | page slots before and after / a cell and its decimals | lines / `string` | The calculated page cells and table cells whose shown value (error code, Yes / No, number to its decimals, 2 by default) differs. |
| `EvaluateAll` | `rules`, `suite` | results and page slots | Every suite test's result on `suite`'s test list, conditions and constants, on fresh page slots (conflicted pages left out), carried results of a retest included, in dependency order. |
| `RevisedSuite` | - | `ResolvedSuite?` | `ReleaseManager.AssignmentFor(stamp, rules: Newest)`: the tests an amendment holds; null on the protocol path. |
| `ListChangeText` / `SameTests` | `revised` | `string?` / bool | "leaves out A, B and adds C" (a retest adds none); whether the test list and left-out ids are the same. For each test left out that has an open follow-up on the stored session (`TestIssues.OpenTestIds`) it adds "X's open follow-up stays open" (nothing is closed). |
| `BuildAmendment` | - | `TestSession?` | For a session with older rules: when the revised suite has another test list, `ReplaceWith` and null (nothing saved); else `UseRules(Newest)`; then `BuildSession(Complete)`. |
| `RestoreStoredRules` / `UseRules` | - / `rules` | void | After a failed save, back to the stored rules; sets the amendment rules, rebuilds page slots, re-evaluates every test, the pages and the summary. |
| `KeepStoredRowsOfLeftOutTests` | `session`, `revised` | void | Each shown test `revised` leaves out keeps its row from the stored record (`_existing`), copied unchanged and marked `LeftOutByRules` (an entry made here for it is dropped); recomputes the overall result over `CountedResults`. |
| `ReplaceWith` | `revised` | void | Builds the session as entered with `FormulaRules` 2 and `KeepStoredRowsOfLeftOutTests`, opens a new dialog on `revised` with the amendment reason, a notice of the change and unsaved state, closes this one and raises `Replaced`. |

### TestSessionEditorViewModel.Groups.cs

`ViewModels/TestSessionEditorViewModel.Groups.cs` · 137 lines

Partial of the testing dialog: group tabs for the Tests tab (one per suite section, none when only one group), the "Go to test" jump drop-down, per-card notes toggle and the `TestGroupViewModel` class.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TestGroups`, `HasGroupTabs`, `SelectedGroup`, `JumpTarget`, `GroupJumpPlaceholder`, `VisibleTests` | - | - | Group list; more than one group; selected tab (notifies visible tests/placeholder); drop-down choice; placeholder text; the selected group's tests, or all tests without tabs. |
| `OnSelectedGroupChanged` | `value` | void | Updates each group's `IsSelected`; clears the jump target. |
| `OnJumpTargetChanged` | `value` (TestEntryViewModel?) | void | Scrolls to the test (`ShowTest(index)`) and clears the drop-down. |
| `BuildGroups` | - | void | Groups `Tests` by section (blank -> "Tests"), builds the group view models, selects the first. |
| `RefreshGroups` | - | void | Builds groups once (when tests exist), then refreshes each group's progress. |
| `FirstEmptyShownReading` | - | ReadingViewModel? | First reading still to enter among the visible tests that are not "Not performed". |
| `GroupOf` (internal) | `entry` | TestGroupViewModel? | The group containing the test card. |
| `SelectGroupOf` (internal) | `entry` | bool | Selects the entry's group when tabs are shown and it is not selected; true when changed. |
| `TestEntryViewModel.ShowSectionHeader` | get | bool | First card of a section and no group tabs. |
| `TestEntryViewModel.NotesOpen`, `ShowNotes`, `ShowAddNote` | - | - | Notes box visibility: opened by Add Note or when notes exist; Add Note shown when closed and not read-only. |
| `TestEntryViewModel.AddNote` (command) | - | void | Opens the notes box. |
| `TestGroupViewModel` (class) | ctor: `owner`, `name` (string), `tests` | - | One tab: `Name`, `Tests`, `IsSelected`. |
| `TestGroupViewModel.ProgressText`, `HasFail`, `IsDone` | get | string/bool | "done / total" (not Incomplete), any Fail, all not Incomplete. |
| `TestGroupViewModel.Select` (command) | - | void | Makes this the owner's selected group. |
| `TestGroupViewModel.Refresh` (internal) | - | void | Re-raises the three progress properties. |

### TestSessionEditorViewModel.Images.cs

`ViewModels/TestSessionEditorViewModel.Images.cs` · 277 lines

Partial of the testing dialog for the Images tab: image series linked to this test session and to its tests, key images with a "Show in report" tick, and the add/link/unlink commands. Uses `ImageSeriesManager` (reads ForSession, Annotations, LinkedTests, ForUnit; writes LinkSession, SetShowInReport) and the picker/viewer services. Also declares `KeyImageRow` and `ImageSeriesLinkViewModel`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| State properties | - | - | `InnerDialog`, `LinkedSeries`, `HasLinkedSeries`, `KeyImages`, `HasKeyImages`, `SavedAsDraftMessage` (const); `ReasonForLinks` (amendment reason when signed). |
| `InitImages` | - | void | Registers the series dialogs (editable sessions) and loads. |
| `RefreshImages` (public) | - | void | Clears and reloads the linked series, their key-image annotations and linked test ids (two queries per series); a `SqliteException` becomes a validation message; then gives each test card its series. |
| `EnsureSessionSaved` | - | bool | New sessions are saved once as a draft (so images can be linked); false for read-only or save failure. |
| `SetShowInReport` (internal) | `row` (KeyImageRow), `show` (bool) | bool | Saves the tick (with the amendment reason); on InvalidOperation/Unauthorized/Sqlite errors sets the message and returns false. |
| `LibraryCandidates` | - | List<ImageSeries> | The unit's Test series not linked to any session. |
| `LinkFromLibrary` | `seriesId` (int), `testIds` | void | Links a library series to this session and tests (same error handling), then refreshes. |
| `AddImageSeries` (command) | `source` (string?) "folder" or files/ZIP | Task | Saves the session as draft if needed and runs the series picker; on success refreshes, on error shows the message. |
| `AddFromUnitLibrary` (command) | - | void | Requires an amendment reason when signed; message when no candidates; opens the link dialog and links the chosen series. |
| `Unlink` (command) | `series` (ImageSeries?) | void | Removes the session link, clears the message, refreshes. |
| `OpenSeries` (command) | `series` | Task | Opens the DICOM viewer window. |
| `TestEntryViewModel.SetImages` (internal) | `images` | void | Stores the linked series and sets `ImageCount`. |
| `TestEntryViewModel` image properties | - | - | `ImageCount`, `HasImages`, `ImageChipText` ("🖼 n"). |
| `TestEntryViewModel.OpenImages` (command) | - | Task | Opens the first linked series. |
| `KeyImageRow` (class) | ctor: `owner`, `series` (ImageSeries), `key` (SavedAnnotation) | - | One key image row: `AnnotationId`, `Caption` ("scan setting · slice n"), `CanEdit`, `ShowInReport`. |
| `KeyImageRow.OnShowInReportChanged` | `value` | void | Saves through the owner; reverts the tick when saving failed. |
| `KeyImageRow.Open` (command) | - | Task | Opens the viewer at the key slice. |
| `ImageSeriesLinkViewModel` (class) | ctor: `dialog`, `candidates` (IReadOnlyList<ImageSeries>), `tests` (IReadOnlyList<(Id, Name)>) | - | Dialog to choose a candidate series and tests: `Candidates`, `HasNoCandidates`, `Tests` (selectable), `Selected`, `SelectedTestIds`. |
| `ImageSeriesLinkViewModel.Link`, `.Cancel` (commands) | - | void | Link closes with success when a series is selected; Cancel closes with failure. |

### TestSessionEditorViewModel.MeterImport.cs

`ViewModels/TestSessionEditorViewModel.MeterImport.cs` · 46 lines

The testing dialog's meter file import command (Data menu › Import meter file…). The matching and filling are `MeterReadingFill`; the dialog keeps the file picker and two forwarders the tests call.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ImportMeterFile` ([RelayCommand], async) | `anchor` (Control?) | `Task` | Opens a CSV file picker, reads the file and sets `InfoMessage` from `MeterImportMessage`; IO errors set `ValidationMessage` |
| `MeterImportMessage` | `text`, `fileName` (string) | string | `MeterReadingFill.Message(Tests, text, fileName)`. |
| `ApplyReadings` | `readings` (IEnumerable<MeterReading>) | `MeterFill` | `MeterReadingFill.Apply(Tests, readings)`. |

### TestSessionEditorViewModel.Navigation.cs

`ViewModels/TestSessionEditorViewModel.Navigation.cs` · 124 lines

Partial of the testing dialog view model, moved out of `TestSessionEditorViewModel.cs`: moving around the dialog. Enter from reading to reading, the Walkthrough tab's step images, scrolling the view to a test or step, and what every way of closing does first.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ActiveReadings` (private) | - | `List<ReadingViewModel>` | Every reading box in display order, skipping tests marked Not performed. |
| `NextReading` | `current` (ReadingViewModel) | `ReadingViewModel?` | The reading box after this one (next reading of the input, then the first of the next input); null after the last. Enter in a reading moves here. |
| `StepImageFolder` (internal const) | - | string | "TestSuites/images", the Assets subfolder of step images. |
| `StepImageStore` (internal) | get/set `ContentImageStore` | - | Where step images are read from (tests point it at a temp folder); read each time pictures are loaded. |
| `WalkthroughImagesLoad` (internal) | - | `Task` | The load the first showing of the Walkthrough tab started (completed when none has). |
| `RegisterDocumentViewer` | - | void | Registers the document viewer view/view model on `InnerDialog` (a step image opens in it) |
| `OnSelectedTabIndexChanged` | `value` (int) | void | First time the Walkthrough tab is selected, starts loading step images |
| `LoadWalkthroughImagesAsync` | - | `Task` | Loads step images of every walkthrough entry in parallel |
| `ReleaseWalkthroughImages` | - | void | Releases every loaded step image |
| `FinishClosing` | - | void | What Save and the plain close both do first: raises `Closing`, stops the page timer, unregisters the crash saver, marks the dialog closed, releases the step images |
| `Closing` (event) | - | `Action?` | Raised as the dialog closes (every way of closing), before it leaves the screen. |
| `OpenStepImage` | `title`, `file` | void | Opens the picture in `DocumentViewerViewModel` over the dialog |
| `ScrollRequested` (event) | - | `Action<int,int>?` | Asks the view to scroll a tab to an entry (the tab and the entry's index). |
| `ShowWalkthrough` | `index` (int) | void | Selects the Walkthrough tab and requests scroll to the entry |
| `ShowTest` | `index` (int) | void | Selects Tests tab, selects the entry's group, requests scroll to its position among visible tests |

### TestSessionEditorViewModel.Pages.cs

`ViewModels/TestSessionEditorViewModel.Pages.cs` · 388 lines

Partial of the testing dialog view model that owns the "input pages" feature of suite-based test sessions: free-form pages of cells and tables (declared by the suite) whose values are stored in `TestResults.Inputs` under keys starting with `@`, are revision-tracked per page, and feed formulas through `PageSlots`. It also declares `RecordedPageData`, `PageConflictViewModel`, `PageConflictVersion`, `SharedPageLink`, and the page-related half of `TestEntryViewModel` (a second partial). State: `_pageRevisions` (loaded revision/conflict info per page id), `_pageSlots` (evaluated page data per page id), `_pageReaders` (which tests read a page), `_pageHomes` (the card on which a shared page is drawn), a debounce timer (`_pageTimer`, 100 ms) and a pending flag. Used by `TestSessionEditorViewModel` and its view/test card.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TestSessionEditorViewModel` (partial, page half) | - | - | Page state, conflict handling, page save bookkeeping, CSV export of pages |
| State fields/properties | - | - | `TimerFactory` (static factory of the debounce timer, tests override it), `InputPages` (page view models), `PageConflicts` (unresolved conflicts), `HasPageConflicts`, `HasInputPages`, `FolderPicker` / `ExistingFilesChooser` (view-supplied export callbacks), `_previewPagesReadOnly`, `_staticSuiteNotices`, `_pageUndo` |
| `ArchivedPageData` | - | `IEnumerable<RecordedPageData>` | For archived results (tests no longer in the suite; not rows kept for tests the session's rules leave out, `LeftOutByRules`, D139) that hold `@` keys: one entry per test with the `key: value` lines |
| `CanCompletePages` | - | `bool` | CanExecute of Complete: false while any page conflict is unresolved |
| `InitPages` | `session` (TestSession) - the session being opened | void | Returns at once when the suite has no pages and no test has an `Applies` condition. Otherwise: remembers the static suite notices, analyses which tests read which pages (`PageReadAnalysis`), copies stored `@` keys into each entry's `StoredPageKeys`, creates an `InputPageViewModel` per page from `PageRevisions.Load` (read-only when the dialog is read-only or the page is in conflict), registers readers (owner test for an owned page, else analysed readers), wires `Changed`/`UndoRecorded`/`SessionUndo`, creates a `PageConflictViewModel` per conflicted page, refreshes homes and visibility, sets export ids, creates the debounce timer, builds the slots, and clears Not performed on tests whose `Applies` now evaluates as not applicable (unless the stored row was explicitly marked), then refreshes locks |
| `HomeOf` | `page` (InputPageViewModel) | `TestEntryViewModel?` | The card that draws a shared page |
| `RefreshPageHomes` | - | void | Recomputes `_pageHomes`: for each shared page, the first reading test not marked Not performed, else the first reader |
| `RefreshAllPageVisibility` | - | void | Called when a test is marked/unmarked Not performed: recompute homes, raise visibility change on every entry, refresh page locks |
| `ExportTestId` | `page` (InputPageViewModel) | `string` | Test id used in CSV file names: the owner test, else the first reader, else "page" |
| `ExportInputPages` ([RelayCommand], async) | - | `Task` | Asks the view for a folder, builds one CSV per table and one per page's cells (`PageCsvRows`/`PageCsvText`/`PageCsvFiles`), makes names unique, asks once about existing files (replace all / skip / cancel), writes one file per call so a failure reports earlier files, sets `InfoMessage` and notifies the user. Works read-only; writes no audit row. Does nothing when no folder picker or no pages |
| `PageChanged` | - | void | A page edit: marks pending and starts the 100 ms timer (or runs the tick directly if no timer) |
| `PageTimerTick` | - | void | Stops the timer; if pending, rebuilds slots, re-evaluates every graph entry (ordered then unordered), updates page display and summary. Also called by `Persist` to flush a pending edit |
| `RebuildPageSlots` | - | void | Clears and rebuilds `_pageSlots` from non-conflicted pages (`PageSlots.From`) and runs `PageEvaluator.Evaluate` over the suite tests, constants and unit attributes |
| `UpdatePageDisplay` | - | void | Pushes slots to each page (`Show`), marks each page with each reading test's error, and rebuilds `SuiteNotices` (static notices plus each test's notice, distinct) raising property changes |
| `ResolvePageConflict` | `page` (InputPageViewModel), `versionIndex` (int) - the version to keep | void | When editable and the page is in conflict: resolves in `PageRevisions`, loads the chosen keys into the page, removes the conflict item, applies the page locks again (`RefreshPageLocks`: Not performed, preview), notifies and re-evaluates |
| `AppendPageValues` | `entry` (TestEntryViewModel), `values` (Dictionary) - the entry's input values being built | void | Adds stored page keys, then for each non-conflicted page of the entry replaces its keys by the page's current keys; adds `:markedNotPerformed` when the entry is Not performed and has pages or an Applies condition |
| `RefreshPageLocks` | - | void | Sets each page read-only when the dialog is read-only, in preview-read-only mode, in conflict, or its owner test is Not performed |
| `MakePreviewPagesReadOnly` | - | void | Used by previews: locks every page |
| `PreparePageSave` | `session` (TestSession) - about to be saved | void | Not for trial runs. For every non-conflicted page writes its keys into each reader's result (removing old keys of that page) and, unless the owner is Not performed, the next revision number key |
| `RecordPageSave` | `session` (TestSession) - the saved session | void | After a save: tells each page's `LoadedPage` what was written, and refreshes every entry's `StoredPageKeys` from the saved result |
| `FillPreviousPages` | `latest` (LatestResults) | `(int Count, string Notice, IReadOnlyList<TestSession> Sources)` | Copies page data into empty page cells via `TestSessionFactory.CopyPages` (each page from `LatestResults.PageSources`) into a scratch session; returns how many keys were newly filled, the factory's start notice and the sessions of the pages that filled anything |
| `StopPageTimer` | - | void | Stops the timer and unsubscribes the tick |
| `RecordedPageData` (record) | `Name`, `Text` | - | Name of an archived test and its recorded page text |
| `PageConflictViewModel` | `page`, `loaded` (LoadedPage), `resolve` (Action<int>) | - | One conflicted page: the versions (labelled "Keep This"/"Keep Other" for two, else "Keep Version n") ; exposes `Page`, `Name`, `Versions` |
| `PageConflictVersion` | `index`, `version` (PageVersion), `label`, `resolve` | - | One version of a conflict: `Label`, `Source` (time in current culture and computer name), `Content` (non-revision `key: value` lines), `KeepCommand` |
| `TestEntryViewModel` (partial, page half) | - | - | Page-related members of a test card |
| Page state properties | - | - | `Pages` (pages this test reads), `StoredPageKeys` (stored `@` keys), `VisiblePages`, `MarkedSharedPages`, `ShowMarkedSharedPages`, `SharedPagesElsewhere`, `HasSharedPagesElsewhere`, `RecordedPageText`, `RecordedPageData`, `HasRecordedPageData` (stored keys that no loaded page knows), `AppliesNotice` |
| `TestEntryViewModel.Draws` | `page` | `bool` | True for an owned page, or a shared page when this card is its home |
| `TestEntryViewModel.ReadablePageKey` | `key` (string) | `string` | "@page.table.value#1" becomes "page › table › value (row 1)" |
| `TestEntryViewModel.RefreshPageVisibility` | - | void | Refresh locks of the owner then raise visibility changes |
| `TestEntryViewModel.RaisePageVisibility` | - | void | Raises property changed for all the page visibility properties |
| `TestEntryViewModel.ShowTestCard` | - | void | Asks the owner to scroll to this card (target of a shared-page link) |
| `SharedPageLink` | `pageName`, `home` (TestEntryViewModel) | - | A line "Readings on "X" are entered under "Y"." with a `GoToCommand` that shows the home card; exposes `PageName`, `HomeName`, `Text` |

### TestSessionEditorViewModel.Previous.cs

`ViewModels/TestSessionEditorViewModel.Previous.cs` · 88 lines

The previous test of the testing dialog (moved out of `TestSessionEditorViewModel.cs` in WP-09a): the Previous values still come from the unit's newest other Complete test session (`TestManager.GetPreviousCompleted`, decision Q11 (b)); Copy previous readings uses the Start from last walk (`LatestResults`).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LoadPrevious` | `unit`, `existing`, `suite` (ResolvedSuite?), `latest` (out LatestResults?) | `TestSession?` | Previous completed test of the unit on or before the session's date, and the walk (`LatestResults.For`, leaving out the session itself, same day bound); errors logged (`LogService.Warn`) and both null The previous session is `Counted()`. |
| `HasPrevious`, `PreviousText`, `CanFillFromPrevious` | - | various | Whether there is a previous test, its caption, and whether copying is offered (editable, unsigned, a previous test) |
| `FillFromPrevious` ([RelayCommand]) | - | void | Copies into empty fields of comparable tests each test's newest stored result from the walk (by id history), copies page data (`FillPreviousPages`), ticks the in-calibration instruments of every session a copied value came from (`SessionEquipment.SelectUsed`), and sets `InfoMessage` with the count, each date copied from and any notice |
| `DateList` | `sessions` | string | The distinct test dates, "a", "a and b" or "a, b and c" |

### ThicknessTextReviewRow.cs

`ViewModels/ThicknessTextReviewRow.cs` · 27 lines

One row of the lead-equivalent review dialog's "Thickness text re-read" section (A15-02, D126): a design barrier's field, or a Complete or Signed verification barrier's Specified, with what it was read as and what it reads as now. Read-only.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ThicknessTextReviewRow` (record) | `Entry` (ThicknessTextReviewEntry), `DesignName` | - | `Title` ("Verification <date> (#id, status) · design · barrier" or "design (status) · barrier"), `FieldText` ("Specified: '<text>'"), `WasText`, `NowText` ("unreadable" when it can't be read) |

### TrimmedGridColumns.cs

`ViewModels/TrimmedGridColumns.cs` · 95 lines

Static extension helpers that add text/template columns to TreeDataGrid sources so a column can take a star width, trim long text with an ellipsis and show the full text in a tooltip. Used by list pages in this folder.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TrimmedGridColumns` (static class) | - | - | Column helpers; constant `TextMinWidth` (120 px) |
| `TextMinWidth` | - | `double` | Narrowest a trimmed text column gets (and a grouped list's first column where passed), so star columns never collapse at a narrow window |
| `Share` | `weight` (double, default 1) | `GridLength` | A star width |
| `WithItemTrimmedText<T>` | `source` (HierarchicalTreeDataGridSource<GroupRow<T>>), `header`, `value` (Func<T,string?>), `width` | the same source | Adds a resizable, sortable template column showing the item's text trimmed with a tooltip; sorts case-insensitively in the current culture; group rows show nothing |
| `WithItemTemplate<T>` | `source`, `header`, `cell` (Func<T,Control>), `sortText` (Func<T,string?>), `width` | the same source | Adds a template column whose cell is built by `cell` for item rows (an empty TextBlock for group rows), sorted by `sortText` |
| `WithTrimmedText<T>` | `source` (FlatTreeDataGridSource<T>), `header`, `value`, `width` | the same source | Flat-list equivalent of `WithItemTrimmedText` |
| `TrimmedCell` | `text` (string?) | `Control` | A vertically centred TextBlock with character-ellipsis trimming and a tooltip when text is non-blank |

### UnlockDatabaseViewModel.cs

`ViewModels/UnlockDatabaseViewModel.cs` · 42 lines

The Unlock Database page (D148; `ApplicationPageNames.UnlockDatabase`), shown instead of sign-in when this computer has no key that opens the database.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Title`, `Description`, `RecoveryKeyText`, `ValidationMessage` | - | string | Page text and the typed key |
| `Unlock` (command) | - | void | `DatabaseEncryption.Unlock(RecoveryKeyText)`; a problem goes to `ValidationMessage`, success raises `DatabaseEncryption.Unlocked` and the window shows sign-in |

### UntouchedNumbers.cs

`ViewModels/UntouchedNumbers.cs` · 63 lines

The stored numbers behind a form's number boxes (A17-07, A19-09). A box shows its number rounded; while it reads exactly the text it was shown with (also after an edit undone or the same text retyped) it stands for the stored number, bit for bit, so opening and saving a record never rewrites it. Any other text stands for itself, parsed as typed. Used by `BarrierRowViewModel`, `ShieldingDesignEditorViewModel` (workload, tube output), `ShieldingMethodInputsViewModel` (CT workload), `ShieldingVerificationEditorViewModel` (Setup numbers), `VerificationPointViewModel`, `VoidViewModel`, `BarrierInspectionViewModel` (height) and `BarrierVoidTestViewModel`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `UntouchedNumbers` (internal sealed class) | - | - | Per box: the number and the text it was shown with; per box fed by the drawing: the drawing's last number. |
| `Show` | `property`, `value` (double?), `text`, `setText` | void | Keeps (`value`, `text`) for the box, then writes `text`. |
| `Sync` | `property`, `value`, `text`, `shown`, `setText` | void | A number from the floorplan: the first after loading is only remembered (the stored number stays) unless the box reads differently; later the box takes the drawing's number whenever it changes bit for bit, also below the display precision. |
| `IsUntouched` | `property`, `text`, `stored` (out double?) | bool | The box reads the text it was shown with; `stored` is its number. |
| `Value` | `property`, `text`, `parse` | double? | The stored number while untouched, else `text` parsed. |

### UnitComponentEditorViewModel.cs

`ViewModels/UnitComponentEditorViewModel.cs` · 77 lines

Dialog view model for fitting a catalogue component (X-ray detector, transducer or collimator) to a unit, or editing a fitted component's serial number, label and notes. Writes through `ReferenceComponents.Fit` / `UpdateFitted`. Opened by `UnitComponentsViewModel`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `UnitComponentEditorViewModel` (class) | `dialog` (DialogManager), `unit` (Units), `kind` (ReferenceComponentKind), `catalogue` (IReadOnlyList<ReferenceComponent>), `existing` (UnitComponent?) | - | Constructor: for a new fit the options are the catalogue; for an edit only the fitted component's own catalogue entry; seeds fields from the existing row |
| Display properties | - | - | `Kind`, `IsNew`, `Options`, `KindLabel`, `DialogTitle`, `SaveText`, `ComponentLabel`, `ComponentPlaceholder`, `Subtitle` (text built from the kind label) |
| Observable properties | - | - | `SelectedComponent`, `SerialNumber`, `Label`, `Notes`, `ValidationMessage` (+`HasValidationMessage`), `ComponentError` |
| `OnSelectedComponentChanged` | `value` | void | Clears `ComponentError` |
| `Save` ([RelayCommand]) | - | void | New fit without a selection: sets the "Choose the ..." message and error. Otherwise `Attempt`s `UpdateFitted` or `Fit`; on failure keeps the dialog open with the message; on success closes with Success |
| `Cancel` ([RelayCommand]) | - | void | Closes the dialog |

### UnitComponentsViewModel.cs

`ViewModels/UnitComponentsViewModel.cs` · 168 lines

The Components tab of the Equipment Manager's selected unit: a flat grid of fitted components with Add, Edit and Remove. The hosting page tells it the unit (`SetUnit`/`Load`) and it reads fitted components plus the catalogue lazily through `Loading.Run`. Toasts are routed to the host via a callback. Reads `ReferenceComponents.GetFitted` / `GetComponents`; writes `RemoveFitted` (editor writes the rest).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `UnitComponentsViewModel` (class : `UnitTabViewModel`) | `dialog`, `readOnly` (bool), `notify` (Action<title,message,success>) | - | Builds the grid source (Type, Make and model, Serial number, Label, Notes) and keeps `SelectedComponent` in sync with the row selection |
| State properties | - | - | `CanEdit`, `Components`, `ComponentSource`, `Kind`, `IsAvailable`, `SelectedComponent`, `ComponentCount`, `HasCatalogue`, `UnitSelected`, `HasSelectedComponent`, `CanChangeComponent`, `CanAddComponent`, `ShowNone`, and text properties `KindPlural`, `KindSingular`, `AddText`, `ToolbarHint`, `EmptyText`, `EmptyHint` |
| `ShowUnitSelected` / `ClearRows` (overrides) | - | void | Set `UnitSelected`; empty the list, count and selection |
| `OnUnitSet` (override) | `unit` (Units?) | void | Works out the unit's component kind and availability and raises the dependent text properties, before the base drops another unit's rows |
| `KindFor` | `unit` | `ReferenceComponentKind?` | Null for no unit or a PET scanner; otherwise the kind for the unit's modality group |
| `ReadFor` (override) | `unitId` | `Func<(Fitted, Catalogue)>?` | Null when the unit has no catalogue kind (nothing is read); otherwise reads the fitted components and the kind's catalogue |
| `ShowRows` (override) | `data` | void | Keeps the catalogue (`HasCatalogue`), replaces the list and count, clears the selection |
| `AddComponent` / `EditComponent` ([RelayCommand]) | - | void | Open `UnitComponentEditorViewModel` (new / for the selected row) when editable and the unit is saved |
| `ShowEditor` | `editor`, `unit`, `done` (toast text) | void | Shows the dialog; on success reloads the unit and toasts |
| `RemoveComponent` ([RelayCommand]) | - | void | Confirmation dialog; Remove runs `ReferenceComponents.RemoveFitted` through `Try`, closes, reloads |

### UnitDesignsViewModel.cs

`ViewModels/UnitDesignsViewModel.cs` · 102 lines

The selected unit's Shielding Designs tab on the Client Report Viewer: a read-only flat grid of the unit's shielding designs and a command that renders the selected design's PDF report in the document viewer. Reads `ShieldingManager.GetDesignsForUnit` via `Loading.Run` only while the tab is shown. Toasts are forwarded to the host page; the host also supplies the selected site.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `UnitDesignsViewModel` (class : `UnitTabViewModel`) | `dialog`, `readOnly`, `notify`, `site` (Func<Sites?>) | - | Builds the grid (Design, Revision, Type, Status, Updated) and syncs `SelectedDesign` with row selection |
| State properties | - | - | `Designs`, `DesignSource`, `SelectedDesign`, `DesignCount`, `UnitSelected`, `HasSelectedDesign`, `ShowNoDesigns`, `SelectedDesignSummary` (type, status, designer, patients per week joined with dots) |
| `ShowUnitSelected` / `ClearRows` / `ReadFor` / `ShowRows` (overrides) | - | - | Set `UnitSelected`; empty the list, count and selection; read `GetDesignsForUnit(id)`; replace the list and count and clear the selection |
| `ViewDesignReport` ([RelayCommand], async) | - | `Task` | Needs a selected design, a unit and a site. Inside `TryAsync`: re-reads the design (error if gone), builds report data, writes the PDF (generated on the thread pool) to `%TEMP%/Olympus/Reports/<default file name>.pdf`, shows it via `UnitReportsViewModel.ShowDocument` |

### UnitEditorViewModel.cs

`ViewModels/UnitEditorViewModel.cs` · 382 lines

Dialog view model to add a unit to a site or edit one. Make and model are chosen from the reference unit models (filtered by modality group and unit type) so every unit is linked to a known model; an older unit whose make/model are not a reference model is kept as an "unlinked legacy" until changed. Also owns the test-interval override (standard interval of the modality, unit-only intervals, or a custom months value) and the unit photo (saved as PNG under the units asset folder). Reads reference models and test intervals through `Loading.Run`; writes through `EquipmentManager.AddUnit` / `EditUnit` (table Units).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `UnitEditorViewModel` (class) | `dialog`, `site` (Sites), `existing` (Units?), `referenceModels` (IReadOnlyList<ReferenceModel>?) | - | Constructor: uses supplied models or loads them asynchronously (sets `_referenceModelsLoaded`), loads intervals, builds interval choices, shows a read failure as the validation message, and for an edit copies the unit's fields and photo into the editor |
| `ReadFailedMessage` | - | `string` | Loading error plus "Close this dialog and open it again." |
| `UseIntervals` | `intervals` (dictionary modality to months) | void | Stores standard intervals and rebuilds the choices |
| `UseReferenceModels` | `models` | void | Stores models; for an existing unit decides whether its make/model is a legacy (not in the models); refreshes makes, models and hints |
| `StandardInterval` | - | `int?` | Standard months for the modality, else the default |
| `RefreshIntervalChoices` | `months` (int?) | void | Rebuilds `IntervalOptions` from `TestSchedule.UnitChoices` and selects the choice for `months` (else the first) |
| Observable properties | - | - | `IntervalOptions`, `SelectedInterval`, `CustomIntervalMonths`, `Modality`, `Make`, `Model`, `SerialNumber`, `ModelNumber`, `LocalID`, `Department`, `Room`, `Notes`, `Owner`, `ManufactureDate`, `Photo`, `ValidationMessage`, per-field errors (`ModalityError`, `MakeError`, `ModelError`, `SerialNumberError`, `CustomIntervalError`), `MakeOptions`, `ModelOptions` |
| Display properties | - | - | `IsCustomInterval`, `IsNew`, `DialogTitle`, `Description`, `SiteDisplayName`, `SaveText`, `SaveIcon`, `ModalityOptions`, `HasPhoto`, `HasValidationMessage`, `HasMakes`, `ReferenceHint`, `ShowReferenceHint` |
| `ReferenceHint` | - | `string` | Why the make list is empty, that the unit is unlinked legacy, or empty |
| `IsUnlinkedLegacy` | - | `bool` | True when the current make/model equal the legacy pair and match no reference model |
| `ModelsFor` | `modality` | `IEnumerable<ReferenceModel>` | Reference models of the modality's group, with a matching unit type when one is set |
| `FindReference` | `modality`, `make`, `model` | `ReferenceModel?` | The reference model matching make and model (trimmed, case-insensitive) |
| `SameText` | `a`, `b` | `bool` | Trimmed, case-insensitive equality |
| `RefreshMakes` / `RefreshModels` | - | void | Distinct, sorted make options (plus legacy make) / model options for the current make (plus legacy model) |
| `OnModalityChanged` | `value` | void | Clears its error, refreshes interval choices and makes; drops a make no longer offered, else refreshes models; hints |
| `OnMakeChanged` | `value` | void | Clears its error; normalises spelling to the option's; refreshes models and drops an unlisted model |
| `OnModelChanged` | `value` | void | Clears error; normalises spelling to the option's |
| `OnSerialNumberChanged` / `OnCustomIntervalMonthsChanged` | `value` | void | Clear their field error |
| `Hints` | - | void | Raises `ReferenceHint`/`ShowReferenceHint` |
| `Save` ([RelayCommand]) | - | void | Refuses without reference models; checks required fields with `RequiredFields` (footer message, then per-field errors); requires a reference model unless legacy-unlinked; parses a custom interval; copies fields onto a clone of the existing unit (`Units.Clone`) or a new `Units` object; saves a new photo PNG (new file name per photo); calls `AddUnit` or `EditUnit` (each returns false for another unit's serial; the same "A unit with serial number X already exists." message) through `Attempt`; on failure deletes the new photo and leaves the listed unit unchanged; on success copies the clone back into the listed unit (`CopyFrom`), removes the replaced photo file unless another unit shows it, sets `Result` (the listed unit) and closes with Success |
| `Result` | - | `Units?` | The saved unit |
| `Cancel` ([RelayCommand]) | - | void | Closes the dialog |
| `LoadImage` ([RelayCommand], async) | `anchor` (Control?) | `Task` | Picks an image file and sets it as the photo |
| `SetPhoto` | `bitmap` | void | Sets `Photo` (disposing the one it replaces) and marks it changed |

### UnitImagesViewModel.cs

`ViewModels/UnitImagesViewModel.cs` · 355 lines

The Images tab of the selected unit (Equipment Manager; read-only in the Client Report Viewer). Declares `ImageSeriesRow` (row wrapper), `ImageSeriesGroup` and `UnitImagesViewModel`. The tab lists the unit's saved image series grouped by scan setting (artifact records last) with baseline status, the linked test session, the baseline history of the selected test series, and commands to open in the DICOM viewer window, compare with baseline, mark baseline, edit details, delete, download as ZIP and add series. Reads `ImageSeriesManager.ForUnit`, `TestManager.GetSessions`, `ImageSeriesManager.BaselineHistory` through `Loading.Run`; writes via `ImageSeriesManager.SetBaseline`/`Delete`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ImageSeriesRow` | `series` (ImageSeries), `groupTitle`, `isFirstInGroup`, `sessionText` | - | Display wrapper: `Series`, `GroupTitle`, `IsFirstInGroup`, `SessionText`, `Title` (description or scan setting), `DateText`, `KindText`, `ImagesText`, `SizeText`, `IsBaseline`, `BaselineText` ("Baseline" / "Baseline until date"), `BaselineWeight`, `FilesMissing` |
| `ImageSeriesGroup` (record) | `Title`, `Items` | - | A group of rows under one scan setting |
| `UnitImagesViewModel` (class) | `dialog`, `readOnly`, `notify` | - | Registers the series details and save-series dialog views when editable |
| State properties | - | - | `IsReadOnly`, `CanEdit`, `Groups`, `Rows`, `BaselineHistory`, `Selected`, `StorageText`, `HasSeries`, `UnitSelected`, `IsBusy`, `HasSelected`, `CanEditSelected`, `SelectedIsTestSeries`, `HasBaselineHistory`, `ShowEmpty`, `EmptyText` |
| `Load` | `unit` (Units?), `site` (Sites?) | void | Stores the unit and reloads (the site is not used) |
| `Refresh` | - | void | Reload keeping the selection |
| `Reload` | `selectId` (int?), `keepSelection` (bool) | void | Clears rows when the unit changed; `Loading.Run` reads the unit's series and sessions; builds rows grouped by scan setting then an Artifact records group, replaces rows/groups, sets storage text, and re-selects `selectId` or the current selection (a selection made meanwhile wins); refreshes baseline history |
| `OnSelectedChanged` | `value` | void | Refreshes the baseline history |
| `RefreshBaselineHistory` | - | void | For a selected test series, loads the baseline history of its unit and scan setting (clearing it when the scan setting changed); otherwise clears it |
| `NotifyUser` (override) | `title`, `message`, `success` | void | Forwards to the host |
| `Open` ([RelayCommand]) | - | `Task` | Opens the selected series in the DICOM viewer window |
| `CompareWithBaseline` ([RelayCommand], async) | - | `Task` | For a test series: finds the scan setting's baseline; notifies when none or when it is the baseline itself, else opens the viewer in compare mode |
| `MarkAsBaseline` ([RelayCommand]) | - | void | Test series only; `SetBaseline(id, UtcNow)` through `Try`, then reload keeping selection |
| `EditDetails` ([RelayCommand]) | - | void | Opens `ImageSeriesDetailsViewModel`; on success toasts and reloads |
| `Delete` ([RelayCommand]) | - | void | Confirmation dialog then `DeleteSeries` |
| `DeleteSeries` | `row` (ImageSeriesRow) | `bool` | `ImageSeriesManager.Delete` through `Try` (a series linked to a signed test is refused with a message); reloads on success |
| `DownloadZip` ([RelayCommand], async) | - | `Task` | Save-file picker; writes the series ZIP to `<path>.partial`, moves it over the target, deletes the partial on failure, logs a client download; sets `IsBusy` meanwhile |
| `AddImageSeries` ([RelayCommand]) | `source` (string?) - "folder" to pick a folder, else files/ZIP | `Task` | Runs `ImageSeriesPicker.AddAsync` for the unit; reloads and selects the first new series |

### UnitReportEditorViewModel.cs

`ViewModels/UnitReportEditorViewModel.cs` · 121 lines

Dialog view model to attach a report file (survey, acceptance test and so on) to a unit; the file is copied into Olympus by `UnitReportManager.AddReport`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `UnitReportEditorViewModel` (class) | `dialog`, `unit` (Units) | - | Holds the target unit |
| Display/state properties | - | - | `DialogTitle`, `Subtitle`, `ReportTypes`, `Title`, `ReportType`, `ReportDate` (default today), `Notes`, `File`, `HasFile`, `FileDisplay`, `ValidationMessage`, `HasValidationMessage`, `FileError`, `TitleError`, `Result` (saved report) |
| `OnFileChanged` / `OnTitleChanged` | `value` | void | Clear the field's error |
| `UseFile` | `path` (string) | void | Sets the file (picker, drag and drop, tests) and defaults a blank title to the file name |
| `BrowseFile` ([RelayCommand], async) | `anchor` (Control?) | `Task` | Opens a file picker (documents, images, all) and uses the chosen local path |
| `Save` ([RelayCommand]) | - | void | Requires a file; builds the `UnitReport` and calls `AddReport` through `Attempt`; a failure with a blank title is also shown under the title; success sets `Result` and closes with Success |
| `Cancel` ([RelayCommand]) | - | void | Closes the dialog |

### UnitReportsViewModel.cs

`ViewModels/UnitReportsViewModel.cs` · 117 lines

The Reports tab of the selected unit (Equipment Manager editable; view only in the Client Report Viewer): a flat grid of report files attached to the unit with View, Add and Delete. The host page selects the unit; reports are read via `Loading.Run` only while the tab is shown. Reads `UnitReportManager.GetReports`; writes `DeleteReport` (the editor writes `AddReport`).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `UnitReportsViewModel` (class : `UnitTabViewModel`) | `dialog`, `readOnly`, `notify` | - | Builds the grid (Date, Report, Type, File) and syncs `SelectedReport` with row selection |
| State properties | - | - | `CanEdit`, `Reports`, `ReportSource`, `SelectedReport`, `ReportCount`, `UnitSelected`, `HasSelectedReport`, `CanDeleteReport`, `ShowNoReports` |
| `ShowUnitSelected` / `ClearRows` / `ReadFor` / `ShowRows` (overrides) | - | - | Set `UnitSelected`; empty the list, count and selection; read `GetReports(id)`; replace the list and count and clear the selection |
| `ViewReport` ([RelayCommand]) | - | void | Opens the selected report's resolved file in the document viewer; toasts a failure when the file cannot be found |
| `AddReport` ([RelayCommand]) | - | void | Opens `UnitReportEditorViewModel`; on success reloads and toasts |
| `DeleteReport` ([RelayCommand]) | - | void | Confirmation dialog; Delete runs `UnitReportManager.DeleteReport` through `Try`, closes and reloads |
| `ShowDocument` (internal static) | `dialog`, `title`, `file` | void | Shows a file in `DocumentViewerViewModel` in a dismissible dialog and starts loading it; also used by the Shielding Designs tab |

### UnitServiceLogViewModel.cs

`ViewModels/UnitServiceLogViewModel.cs` · 189 lines

The Service Log tab of the selected unit (Equipment Manager) plus the dialog view model `ServiceCallEditorViewModel`. A service call with no closed date sets the unit's work state to Awaiting service, so the tab raises `Changed` after every add, edit and delete so the page can refresh the unit. Reads `ServiceCalls.Get`; writes `ServiceCalls.Add`/`Update`/`Delete`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `UnitServiceLogViewModel` (class : `UnitTabViewModel`) | `dialog`, `readOnly`, `notify` | - | Builds the grid (Opened, Closed, Vendor, Description) and syncs `SelectedCall` with row selection |
| `Changed` (event) | - | `Action` | Raised after a call is added, changed or deleted |
| State properties | - | - | `CanEdit`, `Calls`, `CallSource`, `SelectedCall`, `CallCount`, `UnitSelected`, `HasSelectedCall`, `CanChangeCall`, `ShowNoCalls` |
| `ShowUnitSelected` / `ClearRows` / `ReadFor` / `ShowRows` (overrides) | - | - | Set `UnitSelected`; empty the list, count and selection; read `ServiceCalls.Get(id)`; replace the list and count and clear the selection |
| `AddCall` / `EditCall` ([RelayCommand]) | - | void | Open `ServiceCallEditorViewModel` (new / the selected call) when editable and the unit is saved |
| `ShowEditor` | `editor`, `unit`, `done` | void | Shows the dialog; on success reloads, raises `Changed` and toasts |
| `DeleteCall` ([RelayCommand]) | - | void | Confirmation dialog; Delete runs `ServiceCalls.Delete` through `Try`, closes, reloads, raises `Changed` |
| `ServiceCallEditorViewModel` | `dialog`, `unit`, `existing` (ServiceCall?) | - | Dialog to add or change a service call: seeds opened date (default today), closed date, vendor, description |
| Editor properties | - | - | `IsNew`, `DialogTitle`, `SaveText`, `Subtitle`, `OpenedDate`, `ClosedDate`, `Vendor`, `Description`, `ValidationMessage`, `HasValidationMessage`, field errors `OpenedDateError`, `VendorError`, `ClosedDateError` |
| `OnOpenedDateChanged` / `OnVendorChanged` / `OnClosedDateChanged` | `value` | void | Clear that field's error |
| `ServiceCallEditorViewModel.Save` ([RelayCommand]) | - | void | Requires an opened date and a vendor; closed date must not precede opened; calls `ServiceCalls.Update` or `Add` through `Attempt`; closes with Success |
| `ServiceCallEditorViewModel.Cancel` ([RelayCommand]) | - | void | Closes the dialog |

### UnitTabViewModel.cs

`ViewModels/UnitTabViewModel.cs` · 104 lines

The base of the four lazily read unit tabs (`UnitReportsViewModel`, `UnitDesignsViewModel`, `UnitComponentsViewModel`, `UnitServiceLogViewModel`; WP-65): the selected unit, whether its rows were read since it was selected, and the read through `Loading.Run`. Each tab keeps its own rows, count, selection and `UnitSelected` (each raises its own empty-state property) and says how to read and show its rows. `UnitTestingViewModel` and `UnitImagesViewModel` are not built on it.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `UnitTabViewModel<TData>` (abstract class : ViewModelBase) | `what` (load-state name), `dialog`, `readOnly`, `notify` | - | Stores them; `Dialog`, `Unit` (protected), `IsReadOnly`, `IsLoaded` |
| `NotifyUser` (override) | `title`, `message`, `success` | void | Forwards to the host's notifier |
| `ShowUnitSelected` / `OnUnitSet` / `ClearRows` / `ReadFor` / `ShowRows` | - | - | The tab's hooks: set its `UnitSelected`; run after the unit is stored (virtual, empty); empty the rows; the read for a unit id (null: nothing to read); show what was read |
| `SetUnit` | `unit` (Units?) | void | Stores the unit, sets `UnitSelected`, clears `IsLoaded`, runs `OnUnitSet`; when the unit id changed clears the rows and forgets any pending load; with no unit forgets it too; does not read |
| `Load` | `unit` | void | `SetUnit` then `Read` |
| `EnsureLoaded` | - | void | Reads unless read since the unit was selected |
| `Read` (private) | - | void | With a unit and a read, `Loading.Run` of it; shows the rows and sets `IsLoaded` |

### UnitTestingViewModel.Columns.cs

`ViewModels/UnitTestingViewModel.Columns.cs` · 70 lines

Partial of `UnitTestingViewModel` that builds the Test Results tab's grid columns: Date, Type, Physicist as read-only text, Result and Signed as chip/template columns, Retest and Report as narrow text.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BuildSessionSource` | - | `FlatTreeDataGridSource<TestSession>` | Builds the table source over `Sessions` with the columns above (not resizable, sortable except Retest) |
| `ResultChip` (public static) | `session` (TestSession) | `Control` | Neutral "Draft" chip for a draft, else a Pass/Fail/neutral chip of the overall result |
| `SignedCell` (public static) | `session` | `Control` | Warning "Not signed" chip, or the signer's name with "(vN)" once amended |
| `AddChipColumn` | `source`, `header`, `cell` (Func<TestSession,Control>), `sortText` | void | Adds a template column with auto width and case-insensitive current-culture sorting by `sortText` |

### UnitTestingViewModel.cs

`ViewModels/UnitTestingViewModel.cs` · 782 lines

The selected unit's testing in the Equipment Manager and Client Report Viewer: the Test Results tab (sessions grid with open/continue, retest, sign, mark sent/acknowledged, delete), the Performance tab (per-test averages, stat tiles, history and pass-rate charts) and the Reference Comparisons tab (this unit against all units of the same reference model, only those at its own sites for a client account (D298): rows, tiles, deviation and yearly trend charts). Other partials add columns, reports and suite assignment. Also declares `SignTestViewModel`; `ComparisonRow` is in `ComparisonRow.cs`. Reads `TestManager.GetSessions/GetSession/GetResults`, `ReportDeliveries`, `PerformanceAverages.FindUnits`; writes `ReportDeliveries.MarkSent/MarkAcknowledged`, `TestManager.DeleteSession/Sign`. Charts use LiveCharts series styled by `ChartStyle` (colours read from the theme at build time). The analysis tabs are built lazily when first shown for a unit; loads go through `Loading.Run`. Toasts go to the host page via the `notify` callback.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `UnitTestingViewModel` (class) | `dialog`, `readOnly`, `notify` | - | Registers the View Suite dialog, builds the session grid and selection sync, subscribes weakly to theme changes |
| `NotifyUser` (override) | `title`, `message`, `success` | void | Forwards to the host |
| `RedrawChartsForTheme` | - | void | Rebuilds the history chart, the trend chart, the comparison tab's deviation chart (if built) and the pass-rate chart (if built) from the loaded data |
| `Changed` (event) | - | `Action` | Raised after a session is saved/deleted/signed/marked (unit status changes) |
| `EditorCancelled` (event) | - | `Action` | Raised when the testing dialog closes without saving (its cancel callback); ends a site visit's plan loop (A17-20) |
| State properties | - | - | `IsReadOnly`, `CanEdit`, `HasUnit`, `ShowNoUnit`, `Protocol`, `ActiveTab`, `Sessions`, `SessionSource`, `SelectedSession`, `SessionCount`, `HasSelectedSession`, `CanDeleteSession`, `ShowNoSessions`, `OpenText`, `NoSessionsText`, `CanMarkSent`, `CanMarkAcknowledged`, `CanSign`, `CanRetest`, performance properties (`PerformanceTests`, `PerformanceTiles`, `InSuiteTests`, `NoLongerInSuiteTests`, `HasNoLongerInSuite`, `HasPerformance`, `ShowNoPerformance`, `ChartTests`, `SelectedChartTest`, history/pass-rate series and axes, `HistoryKey`) and comparison properties (`ComparisonMessage`, `ShowComparisonMessage`, `ComparisonNeedsTests`, `ComparisonRows`, `HasComparison`, `ComparisonSummary`, `ComparisonTiles`, deviation and trend series/axes, `SelectedComparison`, `TrendKey`); tab index constants `TestingTab`=1, `PerformanceTab`=2, `ComparisonTab`=3 |
| `Load` | `unit` (Units?), `site` (Sites?) | void | Sets the unit (null if unsaved) and site, clears Internal Copy, loads the legacy protocol and assignment, discards pending analysis loads and cached results, clears both analysis tabs, reloads sessions and rebuilds whichever analysis tab is showing |
| `OnActiveTabChanged` | `value` | void | Builds the Performance or Comparison tab on first show |
| `MarkSent` / `MarkAcknowledged` ([RelayCommand]) | - | void | Record today as the report sent / acknowledged date for the selected session through `Try` (toast); refresh on success |
| `LoadSessions` | - | void | Clears rows when the unit changed; `Loading.Run` reads delivery records and sessions (clients see completed only), attaches the delivery to each, replaces the list, count, clears selection |
| `OpenTest` ([RelayCommand]) | - | void | Re-reads the selected session (toasts and reloads if it vanished) and opens the editor |
| `Retest` ([RelayCommand]) | - | void | For a failed completed test: on a suite-stamped session builds a retest via `TestSessionFactory.CreateRetest` on the suite resolved with the newest formula rules (a new session, WP-69) (toast when no failed items), else opens the legacy protocol retest; a session with newer formula rules toasts `FormulaRuleSets.NewerRulesText` instead |
| `Sign` ([RelayCommand]) | - | void | Opens `SignTestViewModel` for the selected completed, unsigned test (`CanSign` is false for one with newer formula rules, `HasNewerRules`); on success refreshes and toasts |
| `OpenEditor` | `session` (TestSession?), `retestOf` (TestSession?) | void | Chooses read-only mode, handles unlinked/old sessions and protocol absence, opens the suite editor for suite-stamped sessions or the protocol editor (with the protocol problem) otherwise |
| `OpenSuiteEditor` | `session`, `assignment`, `readOnly` | void | Shows a `TestSessionEditorViewModel` on the resolved suite |
| `ShowEditor` | `editor` | void | Shows the dialog; on success refreshes and toasts (amendment saved / test completed with failed-items count / draft saved); shows the dialog an amendment is reopened in (`Replaced`, WP-69), and raises `EditorCancelled` only for a dialog that was not replaced |
| `Refresh` | - | void | `Load` again for the same unit, keeping the Internal Copy tick and re-selecting the selected test by id, then raise `Changed` |
| `DeleteSession` ([RelayCommand]) | - | void | Confirmation dialog; Delete runs `TestManager.DeleteSession` through `Try` (toast), closes and refreshes; signed tests cannot be deleted |
| `ClearPerformance` | - | void | Empties all performance state |
| `EnsurePerformance` | - | void | Builds from cached results or reads this unit's results (`GetResults`) via `Loading.Run`; not marked built until the read worked |
| `HistorySuite` | get/set `ResolvedSuite?` | `ResolvedSuite?` | Suite used to join previous test ids (the unit's current assignment unless a test set one) |
| `IdsOf` | - | `Func<string, IReadOnlyList<string>>?` | The suite's previous-id joiner or null |
| `IsInSuite` | `suite`, `testId` | `bool` | True when the suite lists the test or left it out by a condition |
| `BuildPerformance` | `results` (List<ResultPoint>) | void | Summarises per-test averages, splits in-suite and no-longer-in-suite, builds the four stat tiles, chart tests and selection, and the pass-rate chart |
| `OnSelectedChartTestChanged` | `value` | void | Rebuilds the history chart |
| `BuildHistory` | `test` (TestAverage?) | void | Line series of this unit's numeric results over time with limit lines; month labels |
| `BuildUnitPassRate` | `tests` | void | Bar chart of within-limits percent per test (0-100 axis) |
| `ClearComparison` | - | void | Empties comparison state |
| `EnsureComparison` | - | void | Explains when the modality has no reference models or the unit is unlinked; otherwise reads the model's units and everyone's results via `Loading.Run` and builds |
| `BuildComparison` | `unit`, `fleet`, `unitResults`, `fleetResults` | void | Summary sentence, rows for tests the unit has, tiles (units, pass rates, unusual results at 2 or more SD), deviation chart and first numeric selection |
| `BuildDeviationChart` | - | void | Bar chart of z-scores per test, symmetrical axis of at least 3 SD |
| `OnSelectedComparisonChanged` | `value` | void | Rebuilds the trend chart |
| `BuildTrend` | `row` (ComparisonRow?) | void | Yearly mean of this unit and the model with limit lines |
| `Percent` / `Plural` | rate / (n, word) | `string` | Formatting helpers |
| `ComparisonRow` (record) | `Unit`, `Fleet` (TestAverage) | - | One comparison row: names, limit text, unit and fleet means, fleet SD, pass rates, `ZScore`, `DifferenceText`, `IsUnusual` (2 or more SD), `Flag` |
| `SignTestViewModel` | `dialog`, `session` (TestSession) / `dialog`, `title`, `summary`, `defaultSigner`, `sign` (Action<string,string>) | - | Dialog to sign a test or any signed record; name and credentials default from the current user account |
| `SignTestViewModel` state | - | - | `Title`, `Summary`, `SignedBy`, `Credentials`, `ValidationMessage`, `HasValidationMessage`, `SignedByError`, `CredentialsError` (cleared by `OnSignedByChanged` / `OnCredentialsChanged`) |
| `SignTestViewModel.Sign` ([RelayCommand]) | - | void | Requires name and credentials; runs the sign callback through `Attempt` (it may throw to refuse); closes with Success |
| `SignTestViewModel.Cancel` ([RelayCommand]) | - | void | Closes the dialog |

### UnitTestingViewModel.Reports.cs

`ViewModels/UnitTestingViewModel.Reports.cs` · 97 lines

Partial of `UnitTestingViewModel` holding View Report and Export PDF of the selected test session and the Internal Copy option (physicists and administrators may include internal report blocks; clients always get a client copy). Writes the viewer PDF to `%TEMP%/Olympus/Reports`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `CanChooseInternalCopy` | - | `bool` | True when the signed-in user can use physicist applications |
| `InternalCopy` (observable) | - | `bool` | Ticked to include internal blocks; default off |
| `CurrentRenderOptions` | - | `RenderOptions` | Render options for the current user and tick |
| `RenderOptionsFor` (static) | `user` (User?), `internalCopy` (bool) | `RenderOptions` | Client copy unless the user is a physicist/admin and ticked Internal Copy |
| `ViewReport` ([RelayCommand], async) | - | `Task` | Builds the PDF (`CreateReport`), writes it to a new path from `TempReportFile.PathFor`, shows it in the document viewer; failures are toasted |
| `ExportReport` ([RelayCommand], async) | `anchor` (Control?) | `Task` | Re-reads the selected session (inside the guard; "The test no longer exists." when it is gone) and saves the PDF through `ExportService.SaveAsync`; toasts the saved path or the error |
| `CreateReportPdfAsync` | `site`, `unit`, `session` | `Task<byte[]>` | PDF via `TestReportService.GeneratePdfAsync` with the current render options |
| `CreateReport` | - | `Task<(Title, FileName, Pdf)?>` | Reads the selected session (error if it no longer exists) and builds the PDF and file name; null with a toast on failure |

### UnitTestingViewModel.Suites.cs

`ViewModels/UnitTestingViewModel.Suites.cs` · 170 lines

Partial of `UnitTestingViewModel` for the suite assignment of the loaded unit: resolving the assignment for the signed-in user, deciding whether New Test / Start from last / Retest / View Suite are available and what their tooltips say, starting new tests and opening the read-only View Suite dialog. Reads `ReleaseManager.ResolveFor` and `TestManager.GetLatestCompleted`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LoadAssignment` | - | void | Resolves the assignment for the unit and sets `HasLastCompleted` (false on a SqliteException) |
| `Assignment` (observable) | - | `AssignmentResult?` | The resolution; changing it raises many dependent properties |
| `SuitesNotSetUp`, `RetestTip`, `OpenTip`, `CanAddTest`, `CanStartFromLast`, `AssignmentText`, `NoticeText`, `HasNotice`, `NewTestTip`, `StartFromLastTip`, `CanViewSuite`, `ViewSuiteTip`, `HasLastCompleted` | - | various | State and tooltip text derived from the assignment, edit rights and `HasLastCompleted` |
| `OpensReadOnly` | `session` (TestSession?) | `bool` | True for a client, when suites are not set up, or for an unlinked old session |
| `IsUnlinked` | `session` | `bool` | A session with no suite version whose unit type is not a known modality |
| `NoSuiteText` | `session` | `string` | "This test session's unit type '..' has no test suite." |
| `DescribeAssignment` | `a` (SuiteAssignment) | `string` | "Suite vN . release 'x' (pinned / practice default) . overrides: make, model" |
| `ResolveNow` | - | `SuiteAssignment?` | Resolves again for the unit (so a changed pin applies), stores it, toasts when there is none |
| `CurrentPhysicist` | - | `string?` | Current user's display name |
| `NewTest` ([RelayCommand]) | - | void | Resolves, builds a session via `TestSessionFactory.NewFromSuite` and opens the editor |
| `StartFromLast` ([RelayCommand]) | - | void | Resolves, builds a session via `TestSessionFactory.StartFromLast` (toast when none) and opens the editor |
| `RegisterSuiteViewer` | - | void | Registers the View Suite dialog, ignoring an already-registered one (ArgumentException) |
| `OnAssignmentChanged` | `value` | void | Raises View Suite properties and re-evaluates its command |
| `ViewSuite` ([RelayCommand], CanExecute `CanViewSuite`) | - | void | Resolves again and opens `SuiteViewerViewModel` in a dismissible dialog |

### UserEditorViewModel.cs

`ViewModels/UserEditorViewModel.cs` · 240 lines

Dialog view model to create or edit a user account: username, names, title, role, contact details, access level, an initial password (new accounts only), the sites a client account may view, and (administrators only) the account's test-suite release pin. Reads `ClientAccess.GetSiteIds`, `EquipmentManager.GetSites`, `ReleaseManager.GetReleases/GetPin/GetRelease`; writes through `UserManager.SaveAccount` (account, client sites and release pin in one transaction).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `UserEditorViewModel` (class) | `dialog`, `existing` (User?) | - | Copies the account's fields into the editor, then loads site choices (async) and the release pin (synchronously) |
| State properties | - | - | `SiteChoices`, `IsClient`, `HasSiteChoices`, `SitesHint`, `ReleasePinOptions`, `ReleasePinName`, `CanPinRelease`, `IsNew`, `DialogTitle`, `Subtitle`, `AccessLevelOptions`, `Username`, `FirstName`, `LastName`, `UserTitle`, `Role`, `Email`, `Phone`, `Office`, `AccessLevelName`, `Password`, `ConfirmPassword`, `RequirePasswordChange` (default true), `ValidationMessage`, `HasValidationMessage`, `PasswordError`, `ConfirmPasswordError`, `Result` |
| `OnAccessLevelNameChanged` | `value` | void | Raises `IsClient` |
| `OnPasswordChanged` / `OnConfirmPasswordChanged` | `value` | void | Clear the field's error |
| `LoadSiteChoices` | `userId` (int?) | void | `Loading.Run` reads the account's assigned site ids and all sites; fills `SiteChoices` (sorted by name, ticked when assigned) and sets `_siteChoicesLoaded` |
| `SelectAllSites` / `SelectNoSites` ([RelayCommand]) | - | void | Tick / untick every site |
| `LoadReleasePin` | `userId` (int?) | void | Builds the pin picker (the read runs in `Loading.Run("the release pin")`, so a failed read shows the load error banner instead of stopping the dialog from opening) ("None" plus published releases; a pin to a retired release stays listed) and selects the user's current pin; nothing beyond "None" for non-administrators |
| `PickedReleasePin` | - | (int? ReleaseId, bool Changed) | The pin as `Save` passes it to `UserManager.SaveAccount`. Administrators only: "None" is a change (to null) when a pin was loaded; a chosen release is a change when it differs from the loaded one |
| `Save` ([RelayCommand]) | - | void | For a new account validates password problems and confirmation; refuses a client account before sites loaded; builds the `User` (clone of existing), then inside `Attempt` one `UserManager.SaveAccount` call (password for a new account, client sites cleared for non-clients, `PickedReleasePin`); a failure saves nothing, so Save can be pressed again; success sets `Result` and closes with Success |
| `Cancel` ([RelayCommand]) | - | void | Closes the dialog |
| `Blank` | `s` | `string?` | Trimmed text or null when blank |

### UserMessages.cs

`ViewModels/UserMessages.cs` · 69 lines

Static helper that turns an exception into the sentence shown to the user (used by `ViewModelBase.Attempt`/`AttemptAsync`).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `UserMessages` (static class) | - | - | Exception-to-message mapping; constant `DatabaseBusy` ("The database is busy. Try again in a moment.") |
| `For` | `e` (Exception), `fallback` (string) | `string` | The one rule for every screen (A20-20, WP-74; the WP-09f strict rule, formerly `ForOwn`, now the default): `e.Message` for `SuiteLifecycleException`, `TemplateLifecycleException` and any UnauthorizedAccess (a refused action; framework file-access text such as "Access to the path … is denied" is not shown)/InvalidOperation/Argument exception whose throwing method (`TargetSite`) is in an `Olympus*` namespace or whose type Olympus declares (for example `SimulationStorageException`); an Argument exception's text is shown without the framework's " (Parameter 'x')" suffix (`TextOf`); an ArgumentNull/ArgumentOutOfRange/ObjectDisposed exception with the framework's default text gets `fallback` even when Olympus threw it; `DatabaseBusy` when busy; everything else (framework-thrown text such as "Sequence contains no elements", or an exception never thrown) gets `fallback`, and the replaced text is logged as a warning |
| `WrittenByOlympus` (internal) | `e` | bool | Thrown by Olympus code or of an Olympus type, and not framework default text (any exception type; `SimulationRequestMapper.CatalogueOf` uses it to rewrap) |
| `TextOf` (internal) | `e` | string | The message without the " (Parameter 'x')" suffix and what follows it |
| `HasFrameworkDefaultText` (private) | `e` | bool | The message equals the framework's default for ArgumentNull/ArgumentOutOfRange/ObjectDisposed (compared with freshly made instances, so it holds in any UI language) |
| `ThrownByOurCode`, `IsOurType`, `IsOlympus` (private) | `e` / `type` | bool | The namespace tests behind `For` |

### ViewerContextMenu.cs

`ViewModels/ViewerContextMenu.cs` · 71 lines

Data description of the DICOM viewer's right-click context menu, built from the viewer and pane state; the canvas control turns the entries into an Avalonia menu. Declares the record `ViewerMenuEntry` and the static `ViewerContextMenu`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ViewerMenuEntry` (record) | `Label`, `Icon` (LucideIconKind), `Run` (Action), `IsChecked`, `StartsGroup`, `Shortcut` (KeyGesture?), `Children`, `IsDestructive` | - | One menu line: label, icon, action, tick, separator above, shortcut hint, optional submenu, destructive flag |
| `ViewerMenuEntry.Submenu` | `label`, `icon`, `children` | `ViewerMenuEntry` | A submenu entry whose `Run` does nothing |
| `ViewerContextMenu` (static class) | - | - | Menu builder; constants `ToolsLabel` ("Choose tool"), `ColourLabel` ("Choose colour"), `ResetLabel` ("Reset view"), `DeleteLabel` ("Delete measurement") |
| `ViewerContextMenu.Build` | `viewer` (DicomViewerViewModel), `pane` (ViewerPaneViewModel), `under` (Annotation?) - measurement under the pointer | `IReadOnlyList<ViewerMenuEntry>` | Entries: Choose tool submenu (from the viewer's `ToolOptions`, current tool ticked, sets `viewer.Tool`), Choose colour submenu (from `LutOptions`, the pane's LUT ticked, runs `SetLutCommand`), Reset view (`pane.ResetView`), and after a separator "Delete measurement" (`pane.Remove`) when a measurement is under the pointer |

### ViewerPaneViewModel.Annotations.cs

`ViewModels/ViewerPaneViewModel.Annotations.cs` · 302 lines

Partial of `ViewerPaneViewModel` for the measurements drawn on a pane. Each slice keeps its own `ObservableCollection<Annotation>` in `_bySlice`; `Annotations` is the current slice's list. Drawing is a begin/update/end stroke protocol driven by the canvas; angle annotations take two strokes (the first draws one arm, the next click places the other arm). Raises events so the canvas redraws and mirrored panes follow.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| State and events | - | - | `Annotations` (current slice list, observable), `HasNoAnnotations`, `Selected`, `SelectedProfile`, `SelectedFwhm`; events `AnnotationsChanged` (redraw), `AnnotationCompleted`, `AnnotationMoved`, `AnnotationRemoved`; private `_bySlice`, `_drawing`, `_pendingAngle` |
| `OnAnnotationsChanged` | `oldValue`, `newValue` | void | Moves the collection-changed subscription to the new list and raises `HasNoAnnotations` |
| `OnAnnotationCountChanged` | `sender`, `e` | void | Raises `HasNoAnnotations` |
| `AnnotationsOf` | `index` (int) | `ObservableCollection<Annotation>` | The slice's list, created on demand |
| `ShowAnnotationsOf` | `index` | void | Drops any pending angle and in-progress drawing, switches `Annotations` to the slice's list and clears a selection not on it |
| `ClearAnnotations` | - | void | Removes every annotation (when another series loads), announcing each removal so mirrors go too |
| `CancelPendingShape` | - | void | Removes a half-drawn angle (fewer than 3 points) and forgets it |
| `OnSelectedChanged` | `oldValue`, `newValue` | void | Updates `IsSelected` flags, raises measure properties and redraws |
| `RaiseSelectedMeasures` | - | void | Raises `SelectedProfile` and `SelectedFwhm` |
| `KindFor` | `tool` (ViewerTool) | `AnnotationKind?` | Maps a drawing tool to its annotation kind (null for pointer/pan/zoom) |
| `BeginShape` | `tool`, `p` (PixelPoint, image pixels) | `Annotation?` | Needs the slice's own frame. For an angle with a pending first arm adds the third point; otherwise creates an annotation (one point for probe/text/freehand, else two), adds and selects it and measures it without ROI stats |
| `UpdateShape` | `p` | void | Follows the mouse: freehand appends points at least 1 px apart, probe/text move, others move the last point; remeasures while drawing |
| `EndShape` | `p` | void | Finishes the stroke: a too-small shape is removed; a first angle arm becomes the pending angle; otherwise measures fully and raises `AnnotationCompleted` |
| `CancelShape` | - | void | Drops the stroke in progress without finishing it (the canvas lost the pointer): a new shape is removed; an angle's second arm is taken back, leaving the first arm pending |
| `TooSmall` | `a` | `bool` | Size test per kind (distance/profile under 1 px, ellipse/rectangle degenerate, freehand under 3 points) |
| `HitTest` | `p`, `tolerance` | `Annotation?` | Topmost annotation within the tolerance (image pixels) |
| `Hits` | `a`, `p`, `tol` | `bool` | Segment distance for lines/angles, 3x tolerance around probe/text, bounding box for the rest |
| `SegmentDistance` | `p`, `a`, `b` | `double` | Distance from a point to a segment |
| `MoveAnnotation` | `a`, `dx`, `dy`, `final` (bool) | void | Offsets the annotation and either finishes (measure + `AnnotationMoved`) or only remeasures while dragging |
| `FinishMove` | `a` | void | Measures the moved annotation and raises `AnnotationMoved` |
| `CancelMove` | `a`, `from` (its points before the move) | void | Puts the points back and measures again; no `AnnotationMoved` (mirrors never saw the drag) |
| `DeleteSelected` | - | void | Removes the selected annotation |
| `Remove` | `a` | void | Removes it from every slice's list, clears selection/pending angle, raises `AnnotationsChanged` and `AnnotationRemoved` |
| `Remeasure` | `a`, `whileDrawing` | void | Measures against the current frame (clears the measurement if the frame is not the slice's own, or for ROI statistics while drawing), refreshes selected measures and redraws |

### ViewerPaneViewModel.cs

`ViewModels/ViewerPaneViewModel.cs` · 389 lines

One DICOM viewer pane: the series shown, current slice, window/level, zoom, pan, invert, colour LUT, cine playback and the image text (corner text, orientation letters, scale). Frames are decoded off the UI thread through `FrameCache` (budgeted, prefetching around the current slice) with `LatestOnly` so only the newest slice request shows; while a new slice decodes, the previous image stays and `IsFrameCurrent` is false. Also declares the enums `ViewerTool` and `ViewChangeKind`. Hosts (the DICOM viewer view model, simulation study screen) subscribe to `FrameChanged` and `ViewChanged` to synchronise panes. The pane is `IDisposable` (stops cine, disposes the cache).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ViewerTool` (enum) | - | - | Pointer, Pan, Zoom, Distance, Angle, Ellipse, Rectangle, Freehand, Profile, Probe, Text |
| `ViewChangeKind` (enum) | - | - | Slice, Window, Zoom, Pan |
| `ViewerPaneViewModel` (class) | - | - | The pane view model |
| Observable state | - | - | `Series`, `SliceIndex`, `SliceCount`, `Frame`, `Window`, `Invert`, `Lut`, `Zoom`, `PanX`, `PanY`, `IsPlaying`, `FrameError`, `SliceText`, `PositionText`, `IsActive`, `BlackoutPreview`, `BlackoutFill`, `EmptyText` |
| Derived state | - | - | `ImageText`, `CineFps` (default 10), `PreviousSliceIndex`, `HasSlicePositions`, `LoadTask`, `Presets`, `WindowText`, `WindowWidthEditor`, `WindowLevelEditor`, `Title`, `HasSeries`, `FrameIndex`, `IsFrameCurrent`, const `DefaultEmptyText`; events `FrameChanged`, `ViewChanged` |
| `OnPropertyChanged` (override) | `e` | void | After the normal notification, rebuilds `ImageText` when Series, SliceIndex, SliceCount, SliceText, PositionText, Window, Zoom, IsKeyImage, SavedSeries, Title or Presets changed |
| `BuildImageText` | - | `ImageTextContent` | Builds the corner text of the slice shown: title, study date, key image/baseline markers, slice counter, position, technique values in corner order, window text and matching preset name, zoom percent, orientation letters, mm per pixel; default content when there is no series |
| `SlicePositionOf` | `index` | `double?` | Position (mm) of a slice along its normal, from its header |
| `NearestSliceTo` | `positionMm` | `int` | Slice whose position is closest |
| `RefreshPresets` | - | void | Raises `Presets` (a custom preset was saved/deleted) |
| `Load` | `series` (ImportedSeries), `loader` (Func<int,CancellationToken,ImageFrame>?) | void | Forgets the saved series, stops cine, cancels pending shapes, replaces the frame cache (preloaded frames shown at once, others decoded by `DicomPixelLoader`), resets window choice, view, invert and LUT, recomputes slice positions (null for multi-frame objects), clears annotations and shows slice 0 |
| `Step` | `delta` (int) | void | Moves by delta slices, clamped, with notification |
| `ShowSlice` | `index`, `notify` (bool) | void | Clamps the index, shows that slice's annotations, applies the cached frame at once or starts an async decode (`ShowAsync`), and raises `ViewChanged(Slice)` when it changed and `notify` is true |
| `ShowAsync` | `index` | `Task` | Awaits the latest-only decode (a cancelled, superseded request ends quietly); ignores a superseded request or a changed cache/slice; applies the frame (or the failure message) and prefetches neighbours |
| `PositionLabel` (internal static) | `frame` | `string` | Slice position label from `ImageGeometry.PositionLabel` |
| `ApplyFrame` | `index`, `frame`, `error` | void | Stores the frame and error, picks the default window on the first frame (unless the user chose one), sets position text, measures that slice's annotations on it, raises `FrameChanged` |
| `ApplyPreset` | `number` (1-based) | void | Applies the preset; ignored when out of range |
| `AdjustWindow` | `dx`, `dy` | void | Window drag: width by dx and centre by dy, scaled to the current width, with notification |
| `NudgeWindow` | `widthSteps`, `levelSteps` | void | Keyboard fine-tuning in 1 % of the width (at least 1) steps |
| `SetWindow` | `value` (WindowLevel), `notify` | void | Marks the window as chosen, sets it, optionally raises `ViewChanged(Window)` |
| `WindowWidthEditor` / `WindowLevelEditor` | get/set `decimal` | `decimal` | Numeric editor bindings for width and level |
| `Pan` | `dx`, `dy`, `notify` | void | Moves the image by screen pixels |
| `SetZoom` | `zoom`, `notify` | void | Clamps to 0.1 to 20 and sets |
| `ResetView` | - | void | Zoom 1, no pan, no invert, grey LUT and the default window of the current frame; raises `ViewChanged(Zoom)` |
| `ToggleCine` / `StopCine` | - | void | Starts a dispatcher timer at `CineFps` that steps with wrap-around, or stops it |
| `OnWindowChanged` | `value` | void | Raises `WindowText`, `WindowWidthEditor`, `WindowLevelEditor` |
| `Dispose` | - | void | Stops cine and disposes the frame cache |

### ViewerPaneViewModel.Saved.cs

`ViewModels/ViewerPaneViewModel.Saved.cs` · 95 lines

Partial of `ViewerPaneViewModel` for a pane that shows a saved image series: which series it is, its key images, how saved slice indexes map to the loaded files (`SavedSliceMap`, non-identity when a file is missing, in which case changes are not saved) and restoring its saved annotations.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| State properties | - | - | `SavedSeries` (observable), `HasSavedSeries`, `KeyImages`, `IsKeyImage`, `SliceMap`, `HasShiftedSlices` |
| `OnSliceIndexChanged` | `value` | void | Raises `IsKeyImage` |
| `ScannedSliceOf` | `savedSlice` (int) | `int?` | The pane's slice index for a saved slice (identity without a map; null when the image is missing) |
| `RestoreSaved` | `s` (ImageSeries), `saved` (IEnumerable<SavedAnnotation>), `map` (SavedSliceMap?) | void | Sets the saved series and map, refills key images, converts each stored annotation to an `Annotation` on its mapped slice (skipping missing/out-of-range ones) and measures those on the current frame; raises `IsKeyImage` and `AnnotationsChanged` |
| `SetKeyImage` | `sliceIndex`, `key` (SavedAnnotation?) | void | Sets or clears a slice's key image |
| `SliceOf` | `a` (Annotation) | `int?` | The slice that holds the annotation, or null |
| `AllAnnotations` | - | `IEnumerable<(int Slice, Annotation Annotation)>` | Snapshot list of every annotation with its slice |
| `ForgetSaved` | - | void | Clears the saved series, map and key images (before another series is loaded) |

### ViewerPaneViewModel.Slider.cs

`ViewModels/ViewerPaneViewModel.Slider.cs` · 23 lines

Partial of `ViewerPaneViewModel` with the slice slider bindings used under the image in the Teaching notebook.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SliderSlice` | get/set `int` | `int` | Gets the slice index; setting a different value shows that slice with notification (linked panes follow) |
| `LastSliceIndex` | - | `int` | Last slice index (0 with no series): the slider maximum |
| `HasManySlices` | - | `bool` | More than one slice |

### ViewerShortcuts.cs

`ViewModels/ViewerShortcuts.cs` · 63 lines

The DICOM Viewer's keyboard shortcuts as data, for hints only (ribbon tooltips and the context menu's shortcut column); `DicomViewerView.OnKeyDown` handles the keys using the same maps.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| Gesture constants | - | `KeyGesture` | `ChooseSelectTool` (Esc), `DeleteMeasurement` (Delete), `ToggleCine` (Space), `ToggleImageText` (T) |
| `ToolKeys` | - | `IReadOnlyDictionary<ViewerTool, KeyGesture>` | The single map from tool to its key: Esc pointer, P pan, Z zoom, D distance, A angle, E ellipse, R rectangle, F freehand, L profile, X probe, N text |
| `ForTool` | `tool` | `KeyGesture?` | The tool's shortcut |
| `ToolFor` | `key` (Key), `modifiers` (KeyModifiers) | `ViewerTool?` | The tool a key chooses; null when any modifier is held |
| `Text` | `gesture` | `string` | "Esc" for Escape, else the gesture text |
| `WithShortcut` | `tip`, `shortcut` | `string` | The tooltip with " (shortcut)" appended, or the tip alone |

### ViewModelBase.cs

`ViewModels/ViewModelBase.cs` · 107 lines

Abstract base of every page, dialog and child view model. Gives one error path: `Loading` (a `LoadState` for reads, shown by LoadErrorBanner, with Retry) and `Attempt`/`Try`/`AttemptAsync`/`TryAsync` for actions (log the exception through `LogService`, return a user message from `UserMessages.For`), and a `NotifyUser` toast hook.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ViewModelBase` (abstract class) | - | - | Base of all view models; extends `ObservableObject` |
| `Loading` | - | `LoadState` | This view model's load state |
| `Toasts` (protected virtual) | - | `ToastManager?` | Where toasts show; null by default so none are shown |
| `NotifyUser` (protected virtual) | `title`, `message`, `success` (bool, default true) | void | Shows a success toast (or plain toast when `success` is false) if `Toasts` exists; children override to hand the toast to their page |
| `NotifyUser` (protected, overload) | `title`, `message`, `actionLabel`, `action` (Action) | void | A failure toast with one button (for example "Show in folder") that runs `action`; nothing without `Toasts` |
| `Attempt` | `action` (Action), `fallback` (string) | `string?` | Runs the action; null on success, else logs and returns the user message |
| `Try` | `title`, `action`, `success` (string?), `failure` (string?) | `bool` | `Attempt` plus a failure toast always and a success toast when `success` is given; true when it worked |
| `AttemptAsync` | `action` (Func<Task>), `fallback` | `Task<string?>` | Awaitable `Attempt`; cancellation is caught as an error unless the action handles it |
| `TryAsync` | `title`, `action`, `success`, `failure` | `Task<bool>` | Awaitable `Try` |

### WalkthroughEntryViewModel.cs

`ViewModels/WalkthroughEntryViewModel.cs` · 204 lines

The Walkthrough tab entry of one test: its steps and their pictures. Moved out of `TestSessionEditorViewModel.cs` unchanged (code review WP-36).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `WalkthroughEntryViewModel` | `owner`, `test`, `unit` (public) / private full ctor | - | Walkthrough of one test (steps, notes for this unit's make/model and other makes, purpose, calculation block, limits); also built for previews |
| `WalkthroughEntryViewModel` private ctor | owner, test, preview, walkthrough, suiteTest, unit, constants, store, imageOpener, pages (the suite's pages for the symbols of page variables; A20-08) | - | Builds step displays, unit/other manufacturer notes, symbol source; subscribes to the test's `LimitText` change to refresh the limits line |
| `ForPreview` | `test` (SuiteTest), `unit`, `constants`, `store`, `number`, `showSectionHeader`, `pages` (IReadOnlyList<SuitePage>?, default null: page variables show as written) | `WalkthroughEntryViewModel` | Entry for designer preview / View Suite with no dialog |
| Walkthrough state | - | - | `Test`, `CanGoBack`, `ImageOpener`, `Number`, `Name`, `IsFirstInSection`, `SectionHeader`, `Purpose`, `Equipment`, `EquipmentText`, `Steps`, `Notes`, `UnitNotesHeader`, `UnitNotes`, `OtherNotes`, `CriteriaText`, `HasCriteria`, `Reference`, `HasCalculation`, `CalculationFormula`, `CalculationSymbols`, `CalculationResultUnit`, `CalculationLimits` and their `Has...` flags, `PoolRead`, test counters |
| `BackToTest` ([RelayCommand]) | - | void | Scroll the Tests tab to this test |
| `LoadImagesAsync` | - | `Task` | Loads the step pictures with the entry's `StepImageLoader` (pool read, latest wins, bitmaps on the UI thread); missing/undecodable pictures show "Image missing" |
| `ReleaseImages` | - | void | Cancels any load (`StepImageLoader.Cancel`) and releases all pictures |

### WalkthroughStepDisplay.cs

`ViewModels/WalkthroughStepDisplay.cs` · 104 lines

One walkthrough step as shown in the testing dialog and the suite viewer, with its picture. Moved out of `TestSessionEditorViewModel.cs` unchanged (code review WP-36).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `WalkthroughStepDisplay` | `number`, `text`, `imagePath`, `caption` | - | One walkthrough step with lazily loaded bitmap; state: `Number`, `Text`, `ImagePath`, `Caption`, `HasText`, `HasImage`, `HasCaption`, `Image`, `IsImageMissing`, `IsImageLoading`, `HasBitmap` |
| `Attach` / `SetOpener` | store func, opener | void | Wire where images are found and how they open full size |
| `ShowImage` | `picture` (Bitmap?) | void | Shows the picture (or "Image missing"), disposing the old bitmap |
| `ReleaseImage` | - | void | Drops and disposes the bitmap |
| `OpenImage` ([RelayCommand]) | - | void | Resolves the file in the store and opens it in the viewer |

### WeakThemeSubscription.cs

`ViewModels/WeakThemeSubscription.cs` · 33 lines

Generic helper that calls a callback on a target whenever the colour theme changes without keeping the target alive: it subscribes to the static `ThemeService.Changed` with a weak reference and unsubscribes itself at the first change after the target has been collected.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `WeakThemeSubscription<T>` (class) | `target` (T), `onChanged` (Action<T>) | - | Weakly references the target and subscribes to `ThemeService.Changed` |
| `Dispose` | - | void | Unsubscribes |
| `Handle` | - | void | On a theme change calls `onChanged` with the live target, or disposes if it was collected |

## ViewModels/Boards

| File | Lines |
|---|---|
| [BoardEditorViewModel.cs](#boardeditorviewmodelcs) | 162 |
| [BoardsViewModel.cs](#boardsviewmodelcs) | 711 |
| [BoardViewModel.cs](#boardviewmodelcs) | 167 |
| [TaskCards.cs](#taskcardscs) | 72 |
| [UnitTasksViewModel.cs](#unittasksviewmodelcs) | 163 |

### BoardEditorViewModel.cs

`ViewModels/Boards/BoardEditorViewModel.cs` · 162 lines

Dialog view model for adding a task board or editing its name, archive period and columns (administrators only in practice; the rules live in `BoardRules` and `TaskBoardManager.SaveBoard`). It declares two helper types used by the dialog: `ColumnTypeChoice` (combo item) and `BoardColumnRow` (one editable column row, holding text as typed). The dialog works on its own copy of the board, so Cancel leaves the page untouched. On a successful save it records `SavedBoardId` and closes the dialog with `Success = true`; the owning page then reloads. Writes to TaskBoards / TaskBoardColumns happen inside `TaskBoardManager.SaveBoard`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ColumnTypeChoice` (record) | `Type` (BoardColumnType), `Label` (string) | - | Combo-box item for a column type; `ToString()` returns the label. |
| `BoardColumnRow` (class) | `column` (TaskBoardColumn), `types` (IReadOnlyList<ColumnTypeChoice>) | - | Editable row: copies Id, name, the matching type choice (`First`, throws if the type is not in the list) and the limit as a CurrentCulture string (empty for no limit). |
| `BoardColumnRow` state properties | - | - | `Id` (stored column id, 0 if new), `Name`, `Type` (ColumnTypeChoice), `LimitText` (limit as typed). |
| `BoardEditorViewModel` (class) | `board` (TaskBoard), `dialogManager` (DialogManager) | - | Page-level VM of the dialog. Sets IsNew from `board.Id == 0`, name, archive days text (CurrentCulture), the type choices and help lines from `BoardRules`, and one `BoardColumnRow` per column ordered by `SortOrder`. |
| `BoardEditorViewModel.CurrentUser` | - | `User` | Signed-in user or an empty `User` after sign-out. |
| `BoardEditorViewModel` read-only display | - | - | `IsNew`, `Title` ("New board" / "Edit columns: name"), `Subtitle`, `SaveText`, `SaveIcon`, `SavedBoardId` (set by Save), `Types`, `TypeHelp`, `Columns`. |
| `BoardEditorViewModel` state properties | - | - | `Name`, `ArchiveDaysText`, `ErrorMessage` (notifies `HasErrorMessage`). |
| `BoardEditorViewModel.HasErrorMessage` | - | `bool` | True when `ErrorMessage` is non-empty. |
| `BoardEditorViewModel.AddColumn` ([RelayCommand]) | - | void | Appends an empty In progress row (id 0). |
| `BoardEditorViewModel.RemoveColumn` ([RelayCommand]) | `row` (BoardColumnRow?) | void | Removes the row from the list; whether a stored column that still holds tasks may go is decided on Save. |
| `BoardEditorViewModel.MoveColumnUp` / `MoveColumnDown` ([RelayCommand]) | `row` (BoardColumnRow?) | void | Calls `MoveColumn` with step -1 / +1. |
| `BoardEditorViewModel.MoveColumn` | `row`, `step` (int) | void | Moves the row within `Columns`; no-op for null, unknown row or out of range. |
| `BoardEditorViewModel.Save` ([RelayCommand]) | - | void | Clears the error; parses archive days and each non-blank limit with `int.TryParse` (CurrentCulture) and shows a sentence on failure; builds `TaskBoardColumn`s (list order only; SortOrder is left for the manager); validates with `BoardRules.ValidateBoard` then `ValidateColumns`; builds a `TaskBoard` keeping Id, IsDefault, SortOrder; calls `TaskBoardManager.SaveBoard(board, CurrentUser)` through `Attempt`, storing the returned id in `SavedBoardId`; on success closes the dialog with Success. |
| `BoardEditorViewModel.Cancel` ([RelayCommand]) | - | void | Closes the dialog without success. |

### BoardsViewModel.cs

`ViewModels/Boards/BoardsViewModel.cs` · 711 lines

The Boards page (physicist applications). Tabs: one per open `TaskBoard`, My tasks (by column type), Unit pipeline (read-only) and Archive (list). Task cards come from `CalendarTaskRepository`; drag moves a card between columns (`MoveTask`), onto a day of the week strip schedules it (`SetSchedule`); cards open `TaskEditorViewModel`; administrators add boards, edit columns, close boards, approve and reopen archived tasks. Keeps the last tab per sign-in in a static `ConditionalWeakTable<User,string>` and the week-strip open state in a static field. All reads use `Loading.Run`, writes `Try`. Owns the page's `DialogManager` and `ToastManager`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BoardTabKind` (enum) | - | - | Board, MyTasks, UnitPipeline, Archive. |
| `BoardTab` (record) | `Kind`, `Title`, `BoardId` (0) | - | Tab; `Key` is "board:id" or the kind name, used to restore selection. |
| `AssigneeChoice` (record) | `UserId` (int?), `Label` | - | Assignee filter item; null id = Everyone. |
| `BoardsViewModel` ctor | - | - | Registers TaskEditorView and BoardEditorView dialogs, sets `Board.Move = MoveCard`, builds the week strip and calls `Reload`. |
| `LastTab` / `RememberTab` | `key` (string) | `string?` / void | Read/write the per-sign-in tab key in `LastTabs`. |
| `CurrentUser`, `CurrentUserId`, `IsAdmin` | - | `User`, `int`, `bool` | Signed-in user (empty User after sign-out), id or -1, administrator flag. |
| Tab state | - | - | `SelectedTab` (notifies IsTaskBoard, IsMyTasks, IsUnitPipeline, IsArchive, ShowsBoard, ShowsTaskTools, CanEditBoard, CanCloseBoard, BoardHint), `Tabs`, `Dialog`, `Toast`. |
| `IsTaskBoard`, `IsMyTasks`, `IsUnitPipeline`, `IsArchive`, `ShowsBoard`, `ShowsTaskTools`, `CanEditBoard`, `CanCloseBoard` | - | `bool` | Derived from the selected tab kind and the admin flag; CanCloseBoard needs a non-default selected board. |
| `SelectedBoard` | - | `TaskBoard?` | The `_boards` entry of the selected Board tab. |
| `BoardHint` | - | `string` | One-line help per tab kind. |
| `OnSelectedTabChanged` | `value` (BoardTab?) | void | Unless `_settingTabs` or null: remembers the tab and calls `LoadSelected`. |
| `Reload` ([RelayCommand]) | - | void | Loading.Run reading `TaskBoardManager.GetBoards()` (open boards), then rebuilds the tabs (boards + My tasks + Unit pipeline + Archive), restores the selection by key (selected tab, else last tab, else first), calls `LoadSelected` and `LoadWeek`; also calls `LoadFilters`. |
| `LoadSelected` | - | void | Switch on tab kind: Board -> `GetBoardTasks`, MyTasks -> `GetTasksAssignedTo`, UnitPipeline -> `UnitPipeline.Load(Today)`, Archive -> `LoadArchive`. Each apply ignores a result whose tab is no longer selected. |
| `ShowTasks` | - | void | Applies the filter and fills `Board`: for a board tab one column per board column (kind text, Tag = column, Add command except on Done columns, count text/limit from `BoardRules` over the unfiltered count); for My tasks one column per type via `TaskCards.ByType`. Sets `HasNoCards` and the Summary (open, awaiting approval, shown). |
| `TaskCard` | `task`, `showBoard` | `BoardCardViewModel` | `TaskCards.Create` with the page's open and approve commands. |
| `ShowPipeline` | - | void | Marks the board read-only and builds one non-droppable column per pipeline state; each unit card carries serial/modality/site detail, due-state chip or flag, the linked task footnote, a "Schedule Task..." action when the user may edit clients, the unit can be scheduled and has no task. Sets the unit count summary. |
| Filter state | - | - | `Assignees`, `SelectedAssignee`, `FilterText`, `IsFiltering`, `Summary`, `HasNoCards`. |
| `OnSelectedAssigneeChanged`, `OnFilterTextChanged` | value | void | Call `ApplyFilter`. |
| `ClearFilter` ([RelayCommand]) | - | void | Clears text and selects the first (Everyone) assignee. |
| `ApplyFilter` | - | void | Re-runs `ShowTasks` when the tab shows task tools. |
| `LoadFilters` | - | void | Loading.Run `CalendarTaskRepository.GetUsers`; rebuilds the assignee list with Everyone first, keeping the selected user id. |
| `Matches` | `task` | `bool` | Assignee filter (ignored on My tasks) and case-insensitive (current culture) contains on name, description, link text, assignee, notes. |
| `MoveCard` | `card`, `column`, `index` | `bool` | Board.Move delegate. Resolves the target column id (`TaskCards.TargetColumnId`), refuses with a toast when none, ignores same-type drops on My tasks, converts the visible drop index to an index among all unfiltered cards of the column, calls `CalendarTaskRepository.MoveTask` via `Try`, toasts refusals and a "completed" note, then `TasksChanged`. |
| `ApproveCard` ([RelayCommand]) | `card` | void | Admin-only (VM check); `CalendarTaskRepository.Approve(task.Id, CurrentUser)` (also refused there for a non-administrator, and for a task approved or deleted elsewhere), toast, `TasksChanged`; a refusal or failure also calls `TasksChanged` so the stale card updates (WP-74). |
| `ArchiveDaysText` | `days` (int) | `string` | "1 day" / "N days" (CurrentCulture). |
| `TasksChanged` | - | void | Reloads the selected tab and the week strip. |
| `AddTask` ([RelayCommand]) | `column` | void | Opens the editor for a new undated task in the column whose Add button was used, else the board's first To do column (0 if none). |
| `OpenCard` ([RelayCommand]) | `card` | void | Task card -> editor; unit card -> `OpenUnit` callback. |
| `OpenUnit` | - | `Action<Units>?` | Set by the shell to open Equipment Manager. |
| `ScheduleUnit` ([RelayCommand]) | `card` | void | For a pipeline unit: refuses if `TestSchedule.HasOpenTask`; otherwise opens the editor with a draft all-day task on the due date (or today), assigned to the current user and linked to the unit. |
| `OpenEditor` | task, draft, `columnId`, `startUndated`, `successMessage` | void | Creates `TaskEditorViewModel` (AllowDelete = true), shows it dismissible; on success either confirms deletion (`DeleteRequested`) or reloads and toasts. |
| `ConfirmDelete` | `task` | void | Destructive confirmation dialog; on Delete calls `CalendarTaskRepository.DeleteTask(id, user)` via `Try`, reloads, toasts, closes. |
| `AddBoard` ([RelayCommand]) | - | void | Admin only; opens the board editor with a new board holding `BoardRules.StarterColumns()`. |
| `EditColumns` ([RelayCommand]) | - | void | Re-reads the selected board (`GetBoard`) as a private copy and opens the editor. |
| `OpenBoardEditor` | `board`, `successMessage` | void | Shows the editor; on success remembers the saved board's tab, clears the selection and reloads. |
| `CloseBoard` ([RelayCommand]) | - | void | Confirmation dialog; `TaskBoardManager.SetClosed(id, true, user)`, reload, toast. |
| Archive state | - | - | `ArchivedTasks`, `HasNoArchivedTasks`, `ArchiveSearch`, `ArchiveLimit` (default `CalendarTaskRepository.DefaultArchiveLimit`, 500), `ArchiveCapped` (the list hit the limit), `ArchiveCapNote` ("Showing the latest 500 tasks.", shown in the Archive header only when capped; A03-11). |
| `OnArchiveSearchChanged` | `value` | void | Reloads the archive when its tab is selected. |
| `LoadArchive` | - | void | Loading.Run `GetArchivedTasks(null, search, now, ArchiveLimit)`; drops stale results; sets list, `ArchiveCapped`, empty flag and summary. |
| `OpenArchivedTask` ([RelayCommand]) | `task` | void | Opens it in the editor. |
| `ReopenArchivedTask` ([RelayCommand]) | `task` | void | Admin only: reads the task's board, reopens a closed board, finds its first To do column, `MoveTask` there (re-opens and clears approval), toasts and reloads (all tabs if the board was reopened, else archive + week). |
| Week-strip state | - | - | `WeekStart`, `WeekDays`, static `_weekStripOpen`, `IsWeekStripOpen`, `UnscheduledCount`, derived `WeekTitle`, `WeekStripToggleTip`, `HasUnscheduled`, `UnscheduledText`. |
| `ToggleWeekStrip` ([RelayCommand]) | - | void | Flips the strip and stores it in the static. |
| `MondayOf` | `day` | `DateTime` | Monday of that week. |
| `OnWeekStartChanged` | `value` | void | `BuildWeek` + `LoadWeek`. |
| `PreviousWeek`, `NextWeek`, `ThisWeek` ([RelayCommand]) | - | void | Change `WeekStart` by -7 / +7 days / to this Monday. |
| `BuildWeek` | - | void | Replaces `WeekDays` with seven fresh cells. |
| `LoadWeek` | - | void | Loading.Run `GetTasksInRange(first, first+6, user)` and `CountUnscheduled(user)`; ignores stale weeks; gives each day the tasks overlapping it. |
| `CanDropOnDay` | `card` | `bool` (static) | Task card the user may move whose task is not completed. |
| `DropOnDay` | `card`, `day` | `bool` | Computes new start/end with `BoardRules.MoveToDay`, `CalendarTaskRepository.SetSchedule` via `Try`, toast, `TasksChanged`. |
| `WeekDayCell` (class) | `date` (DateTime) | - | One strip day: `Date`, `IsToday`, `Title`, `AccessibleName`, `CountText`, `FirstTask`, `IsDropTarget`. |
| `WeekDayCell.Show` | `tasks` | void | Sets the count text (empty for none) and the first task name with "+n". |

### BoardViewModel.cs

`ViewModels/Boards/BoardViewModel.cs` · 167 lines

Generic, task-agnostic board model: cards, columns and a board holding columns plus one operation (drop/move a card). The owning page fills the texts, commands and `Tag`s and supplies the `Move` delegate, so the board holds no reference to its page. Used by the Boards page and the unit Tasks tab; the views bind to the display flags and drag/drop code-behind calls `CanDrop`/`Drop`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BoardCardViewModel` (class) | `key` (string) stable identity, `title` (string) | - | One card. Init-only display data: `Detail`, `Chip`, `Flag`/`FlagKind`, `Initials`/`PersonName`, `Footnote`, `ActionText`/`ActionCommand`, `OpenCommand`, `CanMove`, `Tag`. |
| `BoardCardViewModel` derived flags | - | `bool` | `HasDetail`, `HasChip`, `HasFlag`, `FlagIsFail/Warning/Pass/Neutral` (flag present and of that kind), `HasPerson` (initials non-blank), `HasFootnote`, `HasAction` (command present and text non-blank). |
| `BoardCardViewModel.AccessibleName` | - | `string` | Title, detail, chip, flag and person name joined by ", ", skipping blanks. |
| `BoardFlagKind` (enum) | - | - | Neutral, Pass, Warning, Fail (map to StatusBadge classes). |
| `BoardColumnViewModel` (class) | `key` (string), `name` (string) | - | One column; `Kind`, `AcceptsDrops` (default true), `AddCommand`, `AddText` ("Add task"), `Tag` are init-only. |
| `BoardColumnViewModel` state properties | - | - | `CountText` (header count, default "0"), `LimitReached`, `IsDropTarget`; `Cards` (BulkObservableCollection). |
| `BoardColumnViewModel.HasKind` / `HasAdd` | - | `bool` | Kind non-blank / AddCommand set. |
| `BoardColumnViewModel.AccessibleName` | - | `string` | "Name, CountText card(s)"; the plural uses `Cards.Count`, not CountText. |
| `BoardViewModel` (class) | - | - | Holds `Columns`, `IsReadOnly` and the `Move` delegate (card, target column, index; -1 = end) returning whether it moved. |
| `BoardViewModel.CanDrop` | `card`, `column` | `bool` | True when the board is not read-only, the card is `CanMove`, the column `AcceptsDrops` and `Move` is set. |
| `BoardViewModel.Drop` | `card`, `column`, `index` (int) | `bool` | `CanDrop` and then `Move`; false when refused. |
| `BoardViewModel.ColumnOf` | `card` | `BoardColumnViewModel?` | Linear search of the column holding the card (reference equality). |
| `BoardViewModel.Find` | `key` (string) | `BoardCardViewModel?` | First card over all columns whose Key matches. |
| `BoardViewModel.MoveSideways` | `card`, `direction` (int) | `bool` | Drops the card at the end of the column to the left/right (sign of direction); false at the edges or when the card is not on the board. |
| `BoardViewModel.ClearDropTargets` | - | void | Sets IsDropTarget false on every column. |
| `BoardViewModel.Show` | `columns` | void | `Columns.ReplaceAll` in one notification. |

### TaskCards.cs

`ViewModels/Boards/TaskCards.cs` · 72 lines

Static helpers shared by every view that shows tasks as cards: building a `BoardCardViewModel` from a `CalendarTask`, laying tasks out as one column per column type, and resolving a drop on a type column to a stored column id.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TaskCards` (static class) | - | - | Holder of the helpers below. |
| `TaskCards.Create` | `task` (CalendarTask), `user` (User), `showBoard` (bool), `open` (ICommand?), `approve` (ICommand?), `showLink` (bool, true) | `BoardCardViewModel` | Key "task:id"; detail "Board: Column" and/or the link text; flag Approved / Awaiting approval / Overdue (checked in that order) else none; Approve action only for an administrator on a task awaiting approval; `CanMove` from `BoardRules.CanChange(user, task.AssignedUserId)`; Tag = the task. |
| `TaskCards.ByType` | `tasks` (IReadOnlyList<CalendarTask>), `card` (Func building a card) | `IEnumerable<BoardColumnViewModel>` | One column per `BoardRules.Types` entry (key "type:X", Tag = type) filled with that type's tasks; lazy (a new column set is built per enumeration). |
| `TaskCards.TargetColumnId` | `column`, `task`, `boards` | `int` | A stored column's id, or for a type column the first column of that type on the task's own board; 0 when none. |

### UnitTasksViewModel.cs

`ViewModels/Boards/UnitTasksViewModel.cs` · 163 lines

The Tasks tab of the Equipment Manager unit view: the unit's non-archived tasks as a small board grouped by column type. Child of the Equipment Manager page without a reference to it: the page passes the dialog manager, read-only flag and a toast callback. Lazy: `SetUnit` selects, `EnsureLoaded` reads on first view. Raises `Changed` after add/move/edit so the page can refresh the unit's work state.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `UnitTasksViewModel` ctor | `dialog` (DialogManager), `readOnly` (bool), `notify` (Action<title,message,success>) | - | Stores them, sets board read-only and `Move`, registers the task editor dialog unless read-only. |
| `NotifyUser` (override) | title, message, success | void | Forwards to the page's callback. |
| State | - | - | `IsReadOnly`, `CanEdit`, `IsLoaded`, `Board`, `TaskCount`, `UnitSelected`, derived `ShowNoTasks`, event `Changed`. |
| `SetUnit` | `unit` (Units?) | void | Remembers the unit, resets IsLoaded; when the unit id changes clears the board and count and forgets the load state. |
| `Load` | `unit` | void | `SetUnit` then `Read`. |
| `EnsureLoaded` | - | void | `Read` unless already loaded. |
| `Read` | - | void | Loading.Run reading all boards (including closed) and `GetTasksForUnit`; the apply step ignores results for a unit no longer selected, rebuilds the board with `TaskCards.ByType`, sets count and IsLoaded. |
| `MoveCard` | `card`, `column`, `index` (ignored) | `bool` | Board.Move delegate: refuses when read-only, resolves the target column, toasts when the board has none, no-op for the same column, `MoveTask(..., -1, user)` via `Try`, toast on refusal, then `Read` and raise `Changed`. |
| `AddTask` ([RelayCommand]) | - | void | Opens the task editor with an unsaved draft linked to the unit (today 09:00-10:00, unscheduled, assigned to the current user). |
| `OpenCard` ([RelayCommand]) | `card` | void | Opens the card's task in the editor unless read-only. |
| `OpenEditor` | task, draft, `successMessage` | void | Shows the editor; on success `Read`, `Changed`, toast. |

## ViewModels/Designer

| File | Lines |
|---|---|
| [BreadcrumbItem.cs](#breadcrumbitemcs) | 10 |
| [DraftEditorViewModel.cs](#drafteditorviewmodelcs) | 231 |
| [FormulaDialogViewModel.cs](#formuladialogviewmodelcs) | 71 |
| [InputPagesCardViewModel.cs](#inputpagescardviewmodelcs) | 404 |
| [InputRowViewModel.cs](#inputrowviewmodelcs) | 107 |
| [IPageScope.cs](#ipagescopecs) | 12 |
| [LeaveChoice.cs](#leavechoicecs) | 9 |
| [LeaveScreenViewModel.cs](#leavescreenviewmodelcs) | 50 |
| [LibraryViewModel.cs](#libraryviewmodelcs) | 503 |
| [LivePreviewViewModel.cs](#livepreviewviewmodelcs) | 540 |
| [LivePreviewViewModel.ForEach.cs](#livepreviewviewmodelforeachcs) | 93 |
| [MakeModelChoices.cs](#makemodelchoicescs) | 60 |
| [ManufacturerNoteRowViewModel.cs](#manufacturernoterowviewmodelcs) | 124 |
| [NewTestPatternViewModel.cs](#newtestpatternviewmodelcs) | 343 |
| [OutlineViewModel.cs](#outlineviewmodelcs) | 629 |
| [PageCellEditorViewModel.cs](#pagecelleditorviewmodelcs) | 174 |
| [PageColumnEditorViewModel.cs](#pagecolumneditorviewmodelcs) | 334 |
| [PageEditorViewModel.cs](#pageeditorviewmodelcs) | 504 |
| [PageEditorViewModel.FormulaScope.cs](#pageeditorviewmodelformulascopecs) | 98 |
| [PageOrigin.cs](#pageorigincs) | 2 |
| [PagePickerViewModel.cs](#pagepickerviewmodelcs) | 222 |
| [PageTableEditorViewModel.cs](#pagetableeditorviewmodelcs) | 478 |
| [PublishSuiteViewModel.cs](#publishsuiteviewmodelcs) | 334 |
| [ReleasesViewModel.cs](#releasesviewmodelcs) | 701 |
| [ScopeViewModel.cs](#scopeviewmodelcs) | 653 |
| [SuiteDiffViewModel.cs](#suitediffviewmodelcs) | 160 |
| [SuiteDraftViewModel.cs](#suitedraftviewmodelcs) | 764 |
| [SuiteDraftViewModel.Samples.cs](#suitedraftviewmodelsamplescs) | 53 |
| [SuiteDraftViewModel.Toolbar.cs](#suitedraftviewmodeltoolbarcs) | 64 |
| [SuiteEditSource.cs](#suiteeditsourcecs) | 9 |
| [SuiteFormulaGraph.cs](#suiteformulagraphcs) | 144 |
| [SuiteListViewModel.cs](#suitelistviewmodelcs) | 451 |
| [SuitePageScope.cs](#suitepagescopecs) | 43 |
| [SuiteSampleResults.cs](#suitesampleresultscs) | 64 |
| [SuiteScreen.cs](#suitescreencs) | 15 |
| [SuiteSeedBannerViewModel.cs](#suiteseedbannerviewmodelcs) | 66 |
| [TestEditorViewModel.cs](#testeditorviewmodelcs) | 660 |
| [TestEditorViewModel.Code.cs](#testeditorviewmodelcodecs) | 14 |
| [TestEditorViewModel.Contexts.cs](#testeditorviewmodelcontextscs) | 82 |
| [TestEditorViewModel.ForEach.cs](#testeditorviewmodelforeachcs) | 65 |
| [TestEditorViewModel.Id.cs](#testeditorviewmodelidcs) | 151 |
| [TestEditorViewModel.PagePicker.cs](#testeditorviewmodelpagepickercs) | 13 |
| [TestEditorViewModel.Pages.cs](#testeditorviewmodelpagescs) | 100 |
| [TestSuitesViewModel.cs](#testsuitesviewmodelcs) | 627 |
| [TestSuitesViewModel.Navigation.cs](#testsuitesviewmodelnavigationcs) | 481 |
| [TestSuitesViewModel.Preview.cs](#testsuitesviewmodelpreviewcs) | 199 |
| [TestSuitesViewModel.Problems.cs](#testsuitesviewmodelproblemscs) | 88 |
| [TestSuitesViewModel.Toolbar.cs](#testsuitesviewmodeltoolbarcs) | 68 |
| [TestSuitesViewModel.Views.cs](#testsuitesviewmodelviewscs) | 181 |
| [TryDraftViewModel.cs](#trydraftviewmodelcs) | 145 |
| [VersionListViewModel.cs](#versionlistviewmodelcs) | 282 |
| [WalkthroughEditorViewModel.cs](#walkthrougheditorviewmodelcs) | 523 |
| [WalkthroughStepViewModel.cs](#walkthroughstepviewmodelcs) | 209 |

### BreadcrumbItem.cs

`ViewModels/Designer/BreadcrumbItem.cs` · 10 lines

Positional record for one crumb of the Test Suites breadcrumb trail. A crumb either opens a `SuiteScreen` (Target) or returns to a page tab (PageTab, the "Test Library" crumb).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BreadcrumbItem` (record) | `Text` (string) - crumb label; `Target` (SuiteScreen?) - screen it opens or null; `PageTab` (int?) - page tab index it returns to or null | - | Immutable crumb data; no logic. |

### DraftEditorViewModel.cs

`ViewModels/Designer/DraftEditorViewModel.cs` · 231 lines

Generic draft-editing core (`DraftEditorViewModel<T>`) plus the `IDraftTimer` abstraction. It holds a working copy of type T, tracks dirty state, keeps an undo list (max 100) and redo stack of serialised snapshots, coalesces same-field edits within one second, and autosaves every 2 minutes while dirty via an injected timer. It knows nothing about test suites (report templates reuse it). The owner mutates `Working` then calls `Edited`. Not thread-safe; expected on the UI thread. No persistence of its own: persistence is the injected `save` delegate.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `IDraftTimer` (interface) | - | - | Timer abstraction: `Tick` event, `Start(TimeSpan)`, `Stop()`. View layer supplies a dispatcher timer; tests supply a fake. |
| `DraftEditorViewModel<T>` ctor | `working` (T) - loaded copy; `snapshot` (Func<T,string>) - serialiser; `restore` (Func<string,T>) - deserialiser; `save` (Func<T,string?>) - returns null on success or error text; `clock` (Func<DateTime>?) - defaults to UtcNow; `timer` (IDraftTimer?) - null disables autosave | - | Stores delegates, takes the initial snapshot as `_current`, subscribes `OnTick` to the timer. |
| `MaxUndo` / `AutosaveInterval` | - | const 100 / TimeSpan 2 min | Limits. |
| State properties | - | - | `Working` (private set, raises change), `IsDirty` (private set), `SaveError` (private set), `CanUndo`, `CanRedo` (computed from stacks, raised via RaiseUndoRedo). |
| `Restored` (event) | - | EventHandler | Raised at the end of Undo/Redo after `Working` was replaced. |
| `Edited` | `field` (string?) - name of edited field for coalescing | void | Snapshots `Working`; returns if identical to current. If same field as last edit and < 1 s since, joins the undo entry; otherwise pushes the previous snapshot onto undo (dropping the oldest past 100). Clears redo, marks dirty, clears SaveError, starts timer, raises CanUndo/CanRedo. |
| `Undo` | - | void | No-op if empty. Pushes current to redo, pops undo to current, calls AfterRestore. |
| `Redo` | - | void | No-op if empty. Pushes current to undo (capped), pops redo to current, calls AfterRestore. |
| `Flush` | - | bool - true when clean afterwards | If not dirty returns true. Calls `_save(Working)`; on non-null error sets SaveError and returns false (stays dirty); otherwise clears dirty/error and stops timer. Exceptions from `_save` are not caught. |
| `Stop` | - | void | Stops the timer and unsubscribes `OnTick`; owner calls on dispose. |
| `AfterRestore` (private) | - | void | Rebuilds `Working` from `_current` via `_restore`, resets `_lastField`, sets dirty, starts timer, raises undo/redo, raises `Restored`. |
| `OnTick` (private) | - | void | Timer handler: Flush if dirty, else stop timer. |
| `StartTimer` / `StopTimer` (private) | - | void | Idempotent start (2-minute interval) / stop guarded by `_timerRunning`. |
| `RaiseUndoRedo` (private) | - | void | Raises PropertyChanged for CanUndo and CanRedo. |

### FormulaDialogViewModel.cs

`ViewModels/Designer/FormulaDialogViewModel.cs` · 71 lines

Dialog view model for the Edit Formula dialog. Holds a working copy of the formula text, recomputes the problem list on every edit through `FormulaEditorModel.ErrorsOf`, and exposes the formula-language guide for a reference panel. Apply hands the text to a callback and closes the dialog; Cancel just closes.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FormulaDialogViewModel` ctor | `dialog` (DialogManager), `title` (string), `text` (string) - initial formula, `context` (ValidationContext?) - null = syntax-only check, `apply` (Action<string>) - receives accepted text | - | Stores args, seeds `_text` (null becomes empty) and computes the initial `Errors`. |
| State properties | - | - | `Title`, `Context` (read-only); `Text` ([ObservableProperty]); `Errors` (IReadOnlyList<FormulaError>, private set); `GuideMarkdown`, `Examples` (from `FormulaGuide`); `GuideSections` (parsed once from the guide markdown). |
| `OnTextChanged` (partial) | `value` (string) | void | Recomputes `Errors` for the new text and raises PropertyChanged(Errors). |
| `Apply` ([RelayCommand]) | - | void | Calls the apply callback with `Text` and closes the dialog with Success=true. Not gated on Errors being empty. |
| `Cancel` ([RelayCommand]) | - | void | Closes the dialog with Success=false. |

### InputPagesCardViewModel.cs

`ViewModels/Designer/InputPagesCardViewModel.cs` · 404 lines

The "Input Pages" card of the suite designer for one scope (base suite or a make/model override layer). Declares the row record `PageCardRow`, the picker record `ScopeChoice`, and `InputPagesCardViewModel`, which lists the scope's pages with owner/reader/count data, validation problems of the selected page, and commands to add, open, duplicate, remove, make shared, make owned by a test and revert to base. Writes go through `IPageScope.Write`; reads of stored result counts go to `TestManager.CountStoredResults` (or an injected `CountPageResults`). Reads validation via `SuiteValidator.Validate` on every detail refresh. An edit in the open page editor is written at once; the list, the detail's Problems strip and the editor's own strip refresh after the validation pause when the card was given timers (D129).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PageCardRow` (record) | `Item` (ScopedPage), `Name`, `Owner` ("Shared" or test id), `Readers` (list of test ids), `TableCount`, `CellCount`, `OriginTag`, `IsRemoved` (bool, default false) | - | One list row. |
| `PageCardRow.TableText` / `CellText` / `CountText` | - | string | "1 table"/"n tables", "1 cell"/"n cells", and "tables · cells". |
| `PageCardRow.IsShared` / `OwnerText` / `HasNoCells` / `ReaderCount` | - | bool/string/int | Shared when Owner == "Shared"; "Shared" or "Owned by X"; CellCount == 0; Readers.Count. |
| `ScopeChoice` (record) | `Name` (string), `Layer` (OverrideLayer?) - null means base suite | - | One scope-picker entry. |
| `InputPagesCardViewModel()` | - | - | Empty card without scope (design time). |
| `InputPagesCardViewModel(scope, definition, layers, modality, timers)` | `scope` (IPageScope) - base scope; `definition` (SuiteDefinition) - gives tests; `layers` (ScopeViewModel?) - override layers; `modality` (string?) - the suite's, passed to the page editor for unit attribute keys; `timers` (Func<IDraftTimer?>?) - the validation-pause timers (null: refresh after every edit) | - | Stores them, takes the card's refresh timer, adds "Base suite" plus one choice per layer ("Make" or "Make / Model"), selects the first and calls `Refresh`. |
| State properties | - | - | `Scope`, `ScopeChoices`, `SelectedScopeChoice`, `BackToSuiteCommand`, `OpenProblemsCommand`, `PageProblems`, `Pages`, `Rows`, `SelectedPage`, `Editor`, `IsConfirmingRemove`, `RemoveConfirmText`, `Notice`, `CountPageResults`, `OpenTestRequested` event. |
| Derived properties | - | - | `SelectedRow` (row whose Item is the SelectedPage), `HasPageProblems`, `PageProblemText` (messages joined with codes), `ShowDetail`, `ShowNoCells`, `ShowNoSelection`, `HasNoPages`, `PageCountText`, `OwnerChoices` (Scope.TestIds). |
| `OnEditorChanging` | `oldValue`, `newValue` (PageEditorViewModel?) | void | Disposes the replaced page editor (its Problems timer stops). |
| `OnEditorChanged` | `value` (PageEditorViewModel?) | void | A refresh waiting for the pause runs now (`Refresh`); else `NotifyDetail`. |
| `Published` | - | IReadOnlyCollection<SuiteDefinition>? | The suite's published versions, oldest first (`SuiteDraftViewModel.PublishedDefinitions`); handed to the page editor for the id lock and W512. |
| `DraftProblems` | - | Func<IReadOnlyList<SuiteProblem>>? | The draft's `CurrentProblems`: `NotifyDetail` filters them instead of validating (null: validates `definition`). |
| `Stop` | - | void | Stops and unhooks the refresh timer and disposes the open editor; the page calls it when it replaces or drops the card. |
| `OnRefreshTick` (private) | - | void | Stops the timer; when a refresh waits (and the card is not stopped) runs `Refresh`. |
| `WriteFromEditor` (private) | `id` (string), `edited` (SuitePage) | void | The page editor's write: `Scope.Write` (refusal to `Notice`), then `Refresh` at once without a timer, else marks a refresh pending and starts the pause. A refused write also drops the layer scope's cache (`ForgetResolved`). |
| `NotifyDetail` (private) | - | void | Clears `PageProblems`; for the selected page runs `SuiteValidator.Validate(_definition)`, keeps page problems whose message mentions the page id (regex word match) or whose TestId equals the page's owner, errors first; swallows InvalidOperationException/ArgumentException. Raises PropertyChanged for the detail-state properties. |
| `OnSelectedScopeChoiceChanged` | `value` (ScopeChoice?) | void | Switches `Scope` to the layer view model (setting `_layers.SelectedLayer`) or the base scope; closes editor and remove confirmation, clears notice and selection, refreshes. |
| `SelectPage` | `pageId` (string) | void | Switches to the base scope when the id is not in the current scope, then selects that page. |
| `Count` (private) | `ids` (IReadOnlyCollection<string>) | (int Results, int Units) | Uses `CountPageResults` if set, else `TestManager.CountStoredResults` (DB). |
| `Refresh` | - | void | Rebuilds `Pages` and `Rows` from `Scope.Pages` (owner = page.Test or "Shared"; readers = owner or `PageReadAnalysis` readers sorted ordinal; tag from origin), restores selection by page id, raises OwnerChoices, calls `NotifyDetail`. Returns early (leaving old selection) when Scope is null. |
| `Tag` (private static) | `origin` (PageOrigin) | string | "Added in this layer" / "Removed in this layer" / empty. |
| `Readers` (private) | `page` (SuitePage) | IReadOnlyCollection<string> | Re-runs `PageReadAnalysis.Analyze` over the scope's pages and returns the test ids that read the page. |
| `Write` (private) | `id` (string), `edited` (SuitePage?) - null removes | bool | Calls `Scope.Write`; on UnauthorizedAccessException puts the message in `Notice` and returns false; otherwise clears the notice, refreshes, returns true. |
| `HasSelection` / `CanChangeOwner` / `CanRevert` (private) | - | bool | CanExecute guards: page and scope present; additionally scope is not a layer; additionally scope is a layer. |
| `OnSelectedPageChanged` | `value` (ScopedPage?) | void | Calls `NotifyDetail` and re-evaluates CanExecute of Remove, Duplicate, Open, MakeShared, MakeOwnedBy, RevertToBase. |
| `AddInputPage` ([RelayCommand]) | - | void | Creates a shared page "New input page" with a unique id ("page..." via `TestPageCopier.Unique`), writes it and selects it. |
| `Open` ([RelayCommand]) | - | void | Owned page: raises `OpenTestRequested(owner)`. Shared page: creates a `PageEditorViewModel` (context: the definition, the suite's modality, a Problems timer from `timers` and `DraftProblems`) whose save callback writes the page back through `WriteFromEditor`; in a layer passes removed-flag, base page and layer flag. |
| `Duplicate` ([RelayCommand]) | - | void | Clones the page under a unique id, names it "<name> copy", rewrites `data.<oldId>` references to the new id via `TestPageCopier.Rewrite`, writes and selects it. |
| `Remove` ([RelayCommand]) | - | void | Collects the tests that read or own the page and their id sets, counts stored results/units; when results exist, sets the confirmation text and `IsConfirmingRemove`; otherwise removes directly via `Write(id, null)`. |
| `ConfirmRemove` / `CancelRemove` ([RelayCommand]) | - | void | Yes: clears the prompt and removes the remembered page id. No: clears the prompt. |
| `MakeShared` ([RelayCommand]) | - | void | Clones the page with `Test = null` and writes it (not in layers). |
| `MakeOwnedBy` ([RelayCommand]) | `testId` (string?) | void | Refuses with the F221 message in `Notice` when another test reads the page; otherwise clones with `Test = testId` and writes. |
| `RevertToBase` ([RelayCommand]) | - | void | In a layer: writes a clone of the base page over the layer's change. |

### InputRowViewModel.cs

`ViewModels/Designer/InputRowViewModel.cs` · 107 lines

Editable row view model wrapping one `SuiteInput` in the test form's inputs grid. Each setter normalises the value, writes it to the underlying input, raises PropertyChanged and calls the `changed` callback (the owner then marks the draft edited).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `InputRowViewModel` ctor | `input` (SuiteInput), `changed` (Action) | - | Stores both. |
| `Input` | - | SuiteInput | The wrapped model. |
| `Id`, `Label` | `value` (string) | string | Write-through to Input.Id / Input.Label (null becomes empty); no-op when unchanged. |
| `Unit`, `Symbol` | `value` (string) | string | Blank/whitespace stores null, otherwise trimmed; getter returns empty for null. |
| `Readings` | `value` (string) | string (Input.ReadingRule) | Trims; empty or "1" stores null; "n" (any case) stores "n"; anything else stored as typed. Also raises `ReadingsProblem`. |
| `ReadingsChoices` (static) | - | IReadOnlyList<string> | "1","2","3","5","10","n". |
| `ReadingsProblem` | - | string | Empty when the input is open-ended or FixedReadingCount is 1..20; otherwise an explanatory message with the offending rule. |
| `Nominal` | `value` (string) | string | Getter formats the target with invariant culture. Setter parses with invariant culture; unparsable text stores null (clears the target). |

### IPageScope.cs

`ViewModels/Designer/IPageScope.cs` · 12 lines

Declares `ScopedPage` and `IPageScope`, the abstraction that lets the page editors work either on a suite's own pages or on a "layer" of overrides over a base. Implemented elsewhere (e.g. SuitePageScope).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ScopedPage` (record) | `Page` (SuitePage), `Origin` (PageOrigin) | - | A page together with where it came from. |
| `IPageScope.IsLayer` | - | bool | True when the scope is an override layer. |
| `IPageScope.Pages` | - | IReadOnlyList<ScopedPage> | Pages visible in the scope. |
| `IPageScope.BasePage` | `id` (string) - page id | SuitePage? | The underlying base page for an id, or null. |
| `IPageScope.Write` | `pageId` (string), `edited` (SuitePage?) | void | Writes an edited page into the scope (null presumably removes/reverts). |
| `IPageScope.TestIds` | - | IReadOnlyList<string> | Ids of the tests in scope. |

### LeaveChoice.cs

`ViewModels/Designer/LeaveChoice.cs` · 9 lines

Enum for the answer to the leave-check prompt.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LeaveChoice` (enum) | - | - | Members: Save, Discard, Stay. |

### LeaveScreenViewModel.cs

`ViewModels/Designer/LeaveScreenViewModel.cs` · 50 lines

View model of the "Save changes?" leave prompt. Records the first choice only and invokes the callback once.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LeaveScreenViewModel()` | - | - | Listener-less instance for design time/registration. |
| `LeaveScreenViewModel(prompt, chosen)` | `prompt` (string) - question text; `chosen` (Action<LeaveChoice>) | - | Stores prompt and callback. |
| State properties | - | - | `Prompt` (string), `Result` (LeaveChoice?, null while open). |
| `Choose` (private) | `choice` (LeaveChoice) | void | Ignored when a result already exists; otherwise sets `Result` and invokes the callback. |
| `Save` / `Discard` / `Stay` ([RelayCommand]) | - | void | Each calls `Choose` with the matching value. |

### LibraryViewModel.cs

`ViewModels/Designer/LibraryViewModel.cs` · 503 lines

View model of the Test Library tab of the Test Suites page (spec stage B 8.4). It lists `TestLibrary` entries (table TestLibrary, via `TestLibrary.List/Save/Update/Rename/Delete/CopyIntoWithPages`, administrator-only writes) with name/test-id and modality filters, edits the selected entry's test in a `TestEditorViewModel` on a JSON-cloned copy, and saves it back after 1 second of inactivity (via an `IDraftTimer`), on selection change, on refresh and on dispose. It also copies a suite test into the library (`SaveToLibrary`) and a library test into the open draft (`AddToSuite`). Holds a leave-check baseline (JSON) for the Edit Test screen. UI-thread only; DB access is synchronous.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LibraryViewModel()` | - | - | Uses `SuiteDraftViewModel.TimerFactory` to create the delayed-save timer (null in tests/headless). |
| `LibraryViewModel(timer)` | `timer` (IDraftTimer?) | - | Subscribes `OnTimerTick`, builds `AddToSuiteCommand`, builds `ModalityOptions` ("All modalities" + `Modalities.All`) and calls `Refresh`. |
| `AllModalities` (const) | - | string | "All modalities". |
| State properties | - | - | `Entries` (filtered list), `ModalityOptions`, `Selected`, `Editor`, `FilterText`, `ModalityFilter`, `RenameText`, `Notice`, `ConfirmationText`; derived `IsLibraryEmpty`, `HasNoMatches`, `HasSelection`, `HasConfirmation`, `HasUnsavedChanges`, `HasDraft`, `CanAddToSuite` (a readable entry and a draft), `CanEditSelected` (a readable entry is selected), `IsSelectedUnreadable` (the selection is an unreadable placeholder, A08-17: only Delete is offered), `HasPendingEdits`; `AddToSuiteCommand`; `CurrentDraft` (Func providing the open draft). |
| `CurrentDraft` setter | `value` (Func<SuiteDraftViewModel?>?) | - | Stores the provider and calls `RefreshDraftState`. |
| `OnEditorChanging` | `oldValue`, `newValue` (TestEditorViewModel?) | void | Disposes the editor being replaced. |
| `ClearFilter` ([RelayCommand]) | - | void | Empties the filter text and resets modality to All. |
| `RefreshDraftState` | - | void | Raises HasDraft/CanAddToSuite and re-evaluates AddToSuiteCommand. |
| `OnFilterTextChanged` / `OnModalityFilterChanged` | `value` (string) | void | Call `ApplyFilter`. |
| `OnConfirmationTextChanged` | `value` (string) | void | Raises HasConfirmation. |
| `OnSelectedChanged` | `value` (LibraryEntry?) | void | Raises HasSelection, re-evaluates Rename/Delete/AddToSuite; unless a rebuild is running calls `SelectionChanged(value)`. |
| `OnRenameTextChanged` | `value` (string) | void | Re-evaluates RenameSelectedCommand. |
| `Refresh` ([RelayCommand], public) | - | void | Flushes pending edit first (on failure warns and returns). Reads `TestLibrary.List()` via `Attempt` (error goes to `Notice`), replaces `_all`, clears `_editingEntry`, rebuilds the list keeping the selection by id. |
| `ApplyFilter` (private) | - | void | Rebuilds the list unless a rebuild is in progress. |
| `Rebuild` (private) | `keepId` (int?) - entry id to reselect | void | Filters `_all` by modality (entries with null modality always match) and by name/test id contains (ignore case); keeps an unsaved edited entry visible; refills `Entries` under the `_rebuilding` guard; reselects keepId; calls `SelectionChanged`. |
| `SelectionChanged` (private) | `value` (LibraryEntry?) | void | No-op if already editing that entry. Flushes the old edit (on failure warns and reselects the old entry); clears confirmation; sets `_editingEntry`, `RenameText`, and creates a new `TestEditorViewModel` over a clone of the entry's test with a `TestEditorContext{Modality}` and a new timer from `SuiteDraftViewModel.TimerFactory`; an unreadable entry gets no editor (so Edit Test refuses it). |
| `OnEditorChanged` (private) | - | void | Editor callback: sets `_dirty`, raises HasUnsavedChanges, starts the 1 s save timer. |
| `OnTimerTick` (private) | - | void | Stops the timer and flushes. |
| `Flush` | - | bool - true when nothing is left unsaved | Stops the timer; if dirty, clones the editor's test and calls `TestLibrary.Update(id, name, modality, edited, entry.Pages)` through `Attempt`; on error sets `Notice` and returns false; otherwise stores the copy in the entry and clears dirty. |
| `EditorJson` (private) | - | string? | Serialises the editor's test with the shared options; null without editor. |
| `MarkEditBaseline` | - | void | Stores the current editor JSON as the leave-check baseline. |
| `SaveEditor` | - | bool | `Flush`; on success takes a new baseline. |
| `DiscardEditor` | - | bool | Writes the baseline test back with `TestLibrary.Update` (pages kept), resets dirty and editing entry, reloads the entry into the editor via `SelectionChanged` and re-baselines. False (with `Notice`) when the restore failed; true when nothing to do. |
| `WarnUnsaved` (private) | - | void | Raises a persistent `UserNotices.Warn("Test Library", ...)`. |
| `Dispose` | - | void | Flushes (warning if refused), unsubscribes the timer tick and disposes the open entry's `Editor` (its timers and picture reads). |
| `SaveToLibrary` | `test` (SuiteTest), `modality` (string?), `definition` (SuiteDefinition?) - for the pages the test owns/reads | LibraryEntry? - the new selected entry or null on failure | Flushes (a failed flush stops here: warns, keeps the unsaved edit, returns null), names the entry after the test, copies owned pages plus independent copies of shared pages via `PageGuard.OwnedBy`/`TestPageCopier.Copy`, calls `TestLibrary.Save`, clears the filters, reloads the list, selects the new entry and sets a success `Notice`. |
| `AddToSuite` | `entry` (LibraryEntry), `draft` (SuiteDraftViewModel) | SuiteTest? - the added copy or null | An unreadable entry is refused with a notice; otherwise Flushes (a failed flush warns; the edit stays); `TestLibrary.CopyIntoWithPages` (unique id); appends the pages to the draft definition; defaults the section to "General"; inserts after the last test of that section in both `draft.Definition.Tests` and `draft.Tests`; clears the outline filter, rebuilds the outline, selects the copy, calls `draft.MarkChanged`; sets a notice. |
| `AddSelectedToSuite` (private) | - | void | Command body: adds the selected entry to the current draft if both exist. |
| `CanRename` / `HasSelected` (private) | - | bool | CanExecute guards (Rename needs a readable entry; Delete any selection). |
| `RenameSelected` ([RelayCommand]) | - | void | Flushes, calls `TestLibrary.Rename(id, trimmed name)`, notices and `Refresh`. |
| `DeleteSelected` ([RelayCommand]) | - | void | Sets a confirmation question and a deferred action that clears dirty, calls `TestLibrary.Delete`, notices, deselects and refreshes. |
| `Confirm` / `CancelConfirmation` ([RelayCommand]) | - | void | Yes: clears the question and runs the deferred action. No: clears it and sets "Nothing was changed." |
| `ClearConfirmation` (private) | - | void | Clears the deferred action and text. |
| `Clone` (private static) | `test` (SuiteTest) | SuiteTest | Deep copy through JSON round trip. |

### LivePreviewViewModel.cs

`ViewModels/Designer/LivePreviewViewModel.cs` · 540 lines

The live preview pane of the test designer: it builds the real testing-dialog test card (`TestEntryViewModel`) for the test being edited by creating a throwaway `TestSessionEditorViewModel` in Trial mode over a synthetic `TestSession` (retest with carried results standing in for other tests, unit attributes as snapshot, sample readings). Sample inputs: readings default to each input's nominal or 1 (Pass for checklist items), typed-over readings are kept; other tests read as `{test.id}` get editable sample results; unit attributes get editable samples that a real unit picker can fill. Also declares `OtherResultRow`, `UnitSampleRow` and `UnitChoice`. Never throws to the page: failures become the card's status or `SummaryText`. No persistence. Reads units via `EquipmentManager.GetUnits` and reference makes/models via `MakeModelChoices`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LivePreviewViewModel` ctor | `test` (SuiteTest) - edited live; `definition` (SuiteDefinition?) - for constants, pages, other tests; `modality` (string?) | - | Creates a `UnitSampleRow` for each key of `UnitAttributeReader.KeysFor(modality)`, loads make/model choices (errors via Attempt), finds the make and model rows (null if no makes), fills dropdown options and calls `Refresh`. |
| `Card` | - | TestEntryViewModel? | Current card; setter moves the PropertyChanged subscription and raises HasCard/SummaryText. |
| State properties | - | - | `HasCard`, `OtherResults`, `HasOtherResults`, `UnitSamples`, `HasUnitSamples`, `HasUnitChoices`, `SelectedUnit` ([ObservableProperty]). |
| `UnitChoices` | - | IReadOnlyList<UnitChoice> | Lazily loaded (`LoadUnitChoices`) on first read. |
| `SummaryText` | - | string | "Preview not available[: error]" without card; "Result {text} — {status}" for numeric non-checklist; otherwise status plus evaluation detail. |
| `Refresh` | - | void | Runs `Rebuild` through `Attempt`; on error clears Card and owner; raises SummaryText. |
| `OnSelectedUnitChanged` | `value` (UnitChoice?) | void | Reads the unit's attributes (`UnitAttributeReader.ValuesFor`) and writes them as text into every `UnitSamples` row (blank when absent) under `_suspend`, resyncs make/model options, refreshes. |
| `OnSampleChanged` (private) | - | void | Row edit callback: ignored while `_suspend`; otherwise resyncs make/model options (clearing a model not belonging to a newly chosen make) and refreshes. |
| `SyncChoiceOptions` (private) | `clearStaleModel` (bool) | void | Sets the Make options to all makes and Model options to the chosen make's models; clears a stale model after a make change when requested. No-op without make/model rows. |
| `OnCardPropertyChanged` (private) | `sender`, `e` (PropertyChangedEventArgs) | void | Raises SummaryText when the card's Status, ResultText or Evaluation changes. |
| `Rebuild` (private) | - | void | Captures typed readings; syncs other results, unit samples and for-each samples; builds sample readings; assembles a `ResolvedSuite` with the test plus Informational stand-ins for other tests; builds a retest `TestSession` (RetestOfSessionId = 1) with carried results; fills page demo data into the readings; creates the Trial `TestSessionEditorViewModel`, makes pages read-only, unregisters it from `CrashHandler`; stores owner/defaults; sets `Card` to its first test. |
| `CaptureReadings` (private) | - | Dictionary<string,string?> | Current text of every reading box of the card keyed by `id` or `id#n`. |
| `SampleReadings` (private) | `typed` (IReadOnlyDictionary), `defaults` (out Dictionary) - sample given per key | Dictionary<string,string?> | For each input builds the keys (1 reading, fixed count, or 3 for "n", clamped); sample is nominal (current culture) or 1, or Pass for checklists; a typed text that differs from the earlier default is kept. |
| `ReadTestIds` (private) | - | List<string> | Parses formula, limit min/max/pass and collects `{test.id}` ids that exist in the definition and are not the test itself, in order of appearance. |
| `SyncOtherResults` (private) | - | void | Removes rows no longer read, adds rows with value "1", updates names. |
| `SyncUnitSamples` (private) | - | void | Marks each unit sample row `IsUsed` by `UnitAttributeReader.UsedKeys`. |
| `UnitValues` (private) | - | Dictionary<string, UnitAttributeValue> | Rows converted via `ValueOf`. |
| `ValueOf` (private static) | `row` (UnitSampleRow) | FormulaValue? | Blank gives null; Number uses `NumberOf`; List uses `ReferenceModelSchema.NumbersOf`; Boolean accepts yes/true/y and no/false/n; else text. |
| `NumberOf` (private static) | `text` (string?) | double? | Invariant parse, falling back to `TestFormat.TryParse`; only finite numbers. |
| `TextOf` (private static) | `value` (FormulaValue?) | string | Yes/No, text, or number with current culture. |
| `LoadUnitChoices` (private) | - | IReadOnlyList<UnitChoice> | Units of the same normalised modality from `EquipmentManager.GetUnits`, sorted by label; empty on error. |
| `OtherResultRow` | `id` (string), `name` (string), `value` (string, "1"), `changed` (Action?) | - | Sample result of another test. State: `Id`, `Name`, `Value`. `OnValueChanged` invokes `changed`. |
| `UnitSampleRow` | `key`, `label`, `kind` (UnitAttributeKind, Text), `changed` (Action?) | - | One editable unit/component/hybrid attribute. State: `Key`, `Label`, `Kind`, `Options`, `IsChoice`, `IsText`, `IsUsed`, `Value`, `Placeholder` (by kind). |
| `UnitSampleRow.SelectedOption` | `value` (string?) | string? | Reads `Value`; setter ignores null (dropdown clearing while rebuilt). |
| `UnitSampleRow.SetOptions` | `options` (IEnumerable<string>) | void | Marks the row a dropdown, keeps the current value in the list when missing, replaces `Options` only when different, raises SelectedOption. |
| `UnitSampleRow.OnValueChanged` | `value` (string?) | void | Raises SelectedOption and invokes `changed`. |
| `UnitChoice` | `unit` (Units) | - | Picker item: `Unit`, `Label` = "make model S/N serial" or "Unit {id}"; `ToString` returns the label. |

### LivePreviewViewModel.ForEach.cs

`ViewModels/Designer/LivePreviewViewModel.ForEach.cs` · 93 lines

Partial class of `LivePreviewViewModel` that handles for-each tests: it holds the one sample component (probe/detector/collimator style kind) and the sample hybrid-model fields a for-each test reads as `{probe.key}` / `{hybrid.key}`, and expands the preview's resolved suite to the single sample instance (`testId@sample`).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `_componentKind` (field) | - | string? | Kind for which `ComponentSamples` was last built. |
| `ComponentSamples`, `HybridSamples` | - | ObservableCollection<UnitSampleRow> | Editable sample fields of the sample component / hybrid model; `HasComponentSamples`, `HasHybridSamples` are the matching non-empty flags. |
| `ForEachKind` (private) | - | string? | The test's `ForEach` value when `ForEachKinds.IsKnown`, else null. |
| `SyncForEachSamples` (private) | - | void | Under `_suspend`: when the kind changed rebuilds `ComponentSamples` from `ForEachExpander.ComponentKeys(kind)` (make "Sample", model "Probe"/"Detector"/"Collimator", others empty); removes hybrid rows no longer read and adds rows (IsUsed) for hybrid keys the test reads (`ForEachExpander.UsedHybridKeys`, filtered by `HybridKeys(_modality)`, ordinal sorted). Raises the Has* flags. |
| `ValuesOf` (private static) | `rows` (IEnumerable<UnitSampleRow>) | Dictionary<string, FormulaValue?> | Key-to-typed-value map using `ValueOf`. |
| `ExpandSample` (private) | `resolved` (ResolvedSuite), `snapshot` (string?) - unit-attribute snapshot, `expanded` (out ResolvedSuite) | string? - snapshot with the sample component/hybrid values added | Returns input unchanged when the test is not for-each and no hybrid rows exist; otherwise builds `ForEachExpander.SampleSnapshot` and `ForEachExpander.Expand`. |

### MakeModelChoices.cs

`ViewModels/Designer/MakeModelChoices.cs` · 60 lines

Immutable list of (make, model) pairs offered in Make/Model dropdowns of suite screens (scope layers, manufacturer notes, live-preview unit attributes). Built from the Resources page's reference models of a modality (`ReferenceDataManager.GetReferenceModels`). Pairs are trimmed, empty makes dropped, de-duplicated and sorted case-insensitively.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `MakeModelChoices(pairs)` | `pairs` (IEnumerable<(string Make, string Model)>) | - | Trims, drops empty makes, `Distinct`, orders by make then model (ordinal ignore case). |
| `AllModels` (const) | - | string | "All models": the model value meaning every model of a make. |
| `ForModality` (static) | `modality` (string?) - unit modality such as "CT" | MakeModelChoices | Resolves the modality group via `ModalityGroup.ForModality`; empty choices when none; otherwise reads that group's reference models (DB) whose UnitType is blank or equals the modality. |
| `Makes` | - | IReadOnlyList<string> | Distinct makes (ignore case), recomputed on every access. |
| `ModelsOf` | `make` (string?) | IReadOnlyList<string> | Non-empty models of the make (ignore case); empty for blank/unknown make. |
| `ModelsOfWithAll` | `make` (string?) | IReadOnlyList<string> | "All models" followed by `ModelsOf(make)`. |
| `HasMake` | `make` (string?) | bool | True when the trimmed make is one of the makes (ignore case). |

### ManufacturerNoteRowViewModel.cs

`ViewModels/Designer/ManufacturerNoteRowViewModel.cs` · 124 lines

Editable row of the manufacturer notes list in the walkthrough editor: wraps a `ManufacturerNote` (Make, Model or null for all models, Note) and exposes dropdown lists. Edits write straight to the note and call the owner's `changed` callback. Dropdown data comes from a `WalkthroughEditorContext` (`Choices` or `MakeModelChoices.ForModality`, loaded lazily on first use).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ManufacturerNoteRowViewModel` ctor | `note` (ManufacturerNote), `changed` (Action), `context` (WalkthroughEditorContext?) | - | Null note/callback throw ArgumentNullException; null context becomes an empty context. |
| `Entry` | - | ManufacturerNote | The edited note. |
| `Make` | `value` (string) | string | Setter writes `Entry.Make`, clears the model (back to all models) when choices are loaded and the model does not belong to the new make, drops cached model choices, raises Make-related properties and calls `changed`. |
| `ModelText` | `value` (string) | string | Getter shows "All models" when no model. Setter ignores null (dropdown clearing), maps empty or "All models" to null, else stores the trimmed text. |
| `Note` | `value` (string) | string | Write-through to `Entry.Note`. |
| `MakeChoices` | - | IReadOnlyList<string> | Reference makes plus the note's own make if missing; cached. |
| `ModelChoices` | - | IReadOnlyList<string> | "All models" plus reference models of the make, plus the current model text if missing; cached until the make changes. |
| `Choices` (private) | - | MakeModelChoices | Lazy: `context.Choices` or `MakeModelChoices.ForModality(context.Modality)`. |
| `WithCurrent` (private static) | `list`, `current` (string?) | IReadOnlyList<string> | Appends the trimmed current value when absent (ignore case). |

### NewTestPatternViewModel.cs

`ViewModels/Designer/NewTestPatternViewModel.cs` · 343 lines

Dialog view model for "Suggest From Pattern" (spec 8.3): the administrator chooses one of eight `TestPattern`s, fills the fields that pattern uses, sees the resulting formula and limits, and creates a ready `SuiteTest` via `TestPatterns.Create`. Declares `PatternChoice`. The test id follows the name until edited by hand and is made unique among the draft's existing ids. No persistence; the created test is handed to a callback.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PatternChoice` (record) | `Pattern` (TestPattern), `Name`, `Description` | - | One list line. |
| `NewTestPatternViewModel` ctor | `dialog` (DialogManager), `sections` (IEnumerable<string>), `existingTestIds` (IEnumerable<string>), `created` (Action<SuiteTest>) | - | Stores ids (ignore case), distinct non-blank sections, builds the pattern list, selects the first pattern, default section = first section or "General". |
| State properties | - | - | `SelectedPatternItem`, `Name`, `TestId`, `Section`, `InputId` ("x"), `InputLabel`, `Unit`, `Target`, `Percent` ("5"), `Limit`, `ResultUnit`, `Decimals` ("2"), `SecondInputId`; read-only `Title`, `Patterns`, `Sections`. |
| `SelectedPattern` | `value` (TestPattern) | TestPattern | Getter: pattern of the selected item (first pattern as fallback); setter selects the matching item (`First`, throws if not found). |
| Visibility/label properties | - | bool/string | `ShowInputId`, `ShowInputLabel`, `ShowUnit`, `ShowTarget`, `ShowPercent`, `ShowLimit`, `ShowSecondInput`, `ShowResultUnit`, `ShowDecimals`, `InputIdLabel`, `SecondInputLabel`, `PercentLabel`, `LimitLabel`, `LimitHint`: which fields and labels apply to the selected pattern. |
| `Preview` | - | string | Empty when options are invalid; "Checklist test with n placeholder items." for checklists; else "Formula: ..." plus Minimum/Maximum (or "No limits: the result is Recorded."). |
| `ValidationMessage` | - | string | The problem text from `TryBuildOptions`, or empty. |
| `CanCreate` | - | bool | True when `TryBuildOptions` succeeds. |
| `OnPropertyChanged(e)` (override) | `e` (PropertyChangedEventArgs) | void | When an input property in `InputNames` changes, raises Preview, ValidationMessage, CanCreate and re-evaluates CreateCommand. |
| `OnSelectedPatternItemChanged` | `value` (PatternChoice?) | void | Resets `SecondInputId` to "setting"/"reading"/empty, raises all pattern-dependent properties, refreshes the auto id when not manual. |
| `OnNameChanged` | `value` (string) | void | Refreshes the auto id unless the id was typed by hand. |
| `OnTestIdChanged` | `value` (string) | void | Unless updating automatically, marks the id manual when non-blank (blank returns to automatic). |
| `UpdateAutoId` (private) | - | void | Sets `TestId` to a unique id derived from the name (empty for blank name) under the `_updatingId` guard. |
| `DerivedId` (private) | `name` (string) | string | Id `TestPatterns.Create` derives for the name (lower camel case). |
| `MakeUnique` (private) | `id` (string) | string | `SuiteIds.FreeTestId` against the existing ids (and previous ids). |
| `TryBuildOptions` (private) | `problem` (out string?) | PatternOptions? | Validates name, input/second ids (letter then letters/digits; second must differ from first), target, percent (>= 0), limit (>= 0) via `TestFormat.TryParse` and finiteness, decimals (0-10 digits); returns null with a message, else the options (Section defaults to "General"). |
| `Shown` (private static) | `limit` (string?) | string | "none" when empty. |
| `Create` ([RelayCommand], CanExecute CanCreate) | - | void | Rebuilds options, takes the typed id (or derived), makes it unique, creates the test, invokes `created` and closes the dialog with success. |
| `Cancel` ([RelayCommand]) | - | void | Closes with Success=false. |

### OutlineViewModel.cs

`ViewModels/Designer/OutlineViewModel.cs` · 607 lines

The outline pane of the test designer. Declares `OutlineSectionViewModel` (one group with its filtered tests and expand/rename state), `FindTestRow` (a row of the Find Tests table) and `OutlineViewModel`, which groups the tests of a `SuiteDefinition` by section (null/blank = "General"), filters them, and performs structure edits (add, duplicate, remove, move test, move group, rename group) directly on the definition, then calls the owner's `changed` action. Expanded/collapsed state is view state kept per group name, never saved. Not persisted by itself; the owner saves the draft.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `OutlineSectionViewModel` ctor | `name` (string), `tests` (IEnumerable<SuiteTest>), `isExpanded` (bool, true), `expandedChanged` (Action<string,bool>?) | - | Creates the group row with its own `Tests` collection. |
| `OutlineSectionViewModel` properties | - | - | `Name`, `TestCount`, `Tests`, `IsExpanded` (setter reports to `expandedChanged`), `IsRenaming`, `EditName`. |
| `FindTestRow` | `test` (SuiteTest), `group` (string), `problemCount` (int) | - | Row data: `Test`, `Name`, `Id`, `Group`, `KindText` (via `OutlineViewModel.KindWord`), `ProblemCount`, `HasProblems`, `HasNoProblems`. |
| `OutlineViewModel` ctor | `definition` (SuiteDefinition), `changed` (Action) | - | Creates the commands (AddTest, ToggleGroup, BeginRename, CommitRename, CancelRename, AddGroup, RenameSelectedGroup) and calls `Rebuild`. |
| Commands (manual) | - | IRelayCommand | `AddTestCommand`, `ToggleGroupCommand`, `BeginRenameCommand`, `CommitRenameCommand`, `CancelRenameCommand` (group parameter; null ignored), `AddGroupCommand`, `RenameSelectedGroupCommand` (enabled with selection). |
| State properties | - | - | `RenameMessage`, `SelectedTest` (notifies Duplicate/Remove/RenameSelectedGroup commands), `Filter`, `FindFilter`, `Sections` and `FindRows` (BulkObservableCollection), `TestCount`, `HasNoTests`, `GroupCount`, `CountText` ("N tests · N groups"), `FindCountText`, `HasNoFindRows`, `VisibleTests` (tests of expanded groups), `RemoveRequested` event. |
| `FilterActive` / `IsGroupExpanded` (private) | `name` (string) | bool | A group is expanded when a filter is active, when never toggled, or when stored as open. |
| `OnGroupExpandedChanged` (private) | `name`, `expanded` | void | Stores the expanded state by group name. |
| `ToggleGroup` | `group` (OutlineSectionViewModel) | void | Flips `IsExpanded`. |
| `GroupOfSelected` (private) | - | OutlineSectionViewModel? | Section containing `SelectedTest`. |
| `CollapseSelectedGroup` / `ExpandSelectedGroup` | - | bool | Left/Right key: collapse/expand the selected test's group; false when nothing selected or no change. |
| `RenameSelectedGroup` | - | bool | Starts renaming the selected test's group; false when none. |
| `BeginRename` | `group` | void | Cancels other renames, clears the message, seeds `EditName` and sets `IsRenaming`. |
| `CancelRename` | `group` | void | Ends renaming, clears the message. |
| `CommitRename` | `group` | bool | Trims `EditName`; empty or duplicate name sets `RenameMessage` and returns false; same name cancels; otherwise rewrites `Section` of every test of the group (including filter-hidden), moves the expanded state to the new name, rebuilds and calls `changed` once. |
| `AddGroup` | - | SuiteTest? | Adds a new test in a new group "New group n" (first free n) through `AddTest`. |
| `OnFilterChanged` / `OnFindFilterChanged` | `value` (string) | void | `Rebuild` / `RebuildFindRows`. |
| `SetProblems` | `problems` (IEnumerable<SuiteProblem>) | void | Counts problems per TestId (case-insensitive; problems without a test id ignored) and rebuilds Find rows. |
| `KindWord` (static) | `kind` (string?) | string | Capitalises the first letter; empty for blank. |
| `RebuildFindRows` (private) | - | void | Builds a row per test whose name, id or group contains the Find filter (ignore case), replaces `FindRows` in one change, raises count properties. |
| `OriginOf` | `testId` (string?) | string | Origin value for the test (layer tinting) or "base". |
| `SetOrigins` | `origins` (IReadOnlyDictionary<string,string>?) | void | Stores a case-insensitive copy (null clears) and rebuilds. |
| `Reload` | `definition` (SuiteDefinition) | void | Swaps the definition (Undo/Redo), keeps the selection by test id when still present, rebuilds. |
| `Rebuild` | - | void | Rebuilds sections from definition + filter, remembers `_shownKey`, replaces `Sections` in one change, rebuilds Find rows. |
| `RebuildIfChanged` | - | bool | Rebuilds only if the section/id/name key of the shown tests differs from the last build; returns whether it did. |
| `BuildSections` (private) | - | List<OutlineSectionViewModel> | One section per group that has tests matching the filter. |
| `KeyOf` (private static) | `sections` | string | Concatenation of section names and test id+name used to detect visible changes. |
| `MoveTest` | `id` (string), `section` (string), `index` (int) | bool | Moves a test into a section at an index (clamped, counted after removal); a new section name becomes the last group; rewrites `_definition.Tests` group by group; false when unknown id or nothing changes; else rebuild and `changed`. |
| `MoveGroup` | `name` (string), `index` (int) | bool | Moves a whole group to a position among the groups; false when unknown or no change. |
| `AddTest` | `section` (string?) | SuiteTest? | Adds numeric test "testN"/"New test N" at the end of the section (default: selected test's section or "General"), clears a filter that would hide it, selects it, calls `changed`. |
| `DuplicateSelected` | - | SuiteTest? | Copies the selected test with `TestPageCopier.Copy` (owned pages plus copies of other pages it reads), gives it a free id (`SuiteIds.FreeTestId`: the id with 2, 3 ... appended), name + " (copy)", no previous ids, owned pages retargeted to the copy; inserts after the original, adds pages, selects, `changed`. Null with no selection. |
| `RemoveSelected` | - | bool | Removes the selected test and its owned pages, rebuilds, selects the next shown (else previous) test, `changed`. |
| `MoveSelected` | `delta` (int) - only the sign is used | bool | Moves the selected test one place up/down within its group; at an edge it crosses into the previous/next expanded group; false at the suite's ends. |
| `HasSelection` (private) | - | bool | Selection guard. |
| `Duplicate` / `Remove` ([RelayCommand]) | - | void | Duplicate calls `DuplicateSelected`; Remove raises `RemoveRequested` when subscribed (owner asks about stored results) else removes directly. |
| `Group` (private class) | `name` | - | Name plus test list used while regrouping. |
| `NormalizeSection` (private static) | `section` (string?) | string | "General" for blank. |
| `Groups` (private) | - | List<Group> | Tests grouped by section in order of first appearance. |
| `Matches` (private) | `test` | bool | Filter match on name or id (ignore case). |

### PageCellEditorViewModel.cs

`ViewModels/Designer/PageCellEditorViewModel.cs` · 174 lines

Editor view model for one standalone page cell (a reading or calculated cell outside a table) in the input-page editor. It writes straight into the wrapped `PageCell`, applying the same kind rules as the column editor (unit only for reading/calculated, decimals and formula only for calculated, demo value only for reading) and tells the owning `PageEditorViewModel` after each edit. The id is changed only through `PageEditorViewModel.Rename`. Also holds card view state (expanded, problems, origin tag); nothing here is persisted except what is written into the model.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PageCellEditorViewModel` ctor (internal) | `model` (PageCell), `idLocked` (bool), `owner` (PageEditorViewModel?) | - | Stores model, lock flag and owner. |
| `From` (internal static) | `cell`, `idLocked`, `owner` | PageCellEditorViewModel | Factory wrapper over the constructor. |
| State properties | - | - | `OriginTag` ([ObservableProperty]), `Model`, `Id`, `Kind`, `IsCalculated`, `CanEditUnit`, `CanEditDecimals`, `CanEditFormula`, `IsReadOnly` (owner read-only), `ReadOnly` (private), `CardProblems`, `ProblemCount`, `HasProblems`, `ProblemCountText` ("1 problem"/"n problems"). |
| `IsLayer` / `OnOriginTagChanged` | `value` (string) | bool | True when an origin tag exists; the partial raises `IsLayer`. |
| `Label` | `value` (string) | string | Getter falls back to the id. Setter trims (blank = null), ignored when read-only or unchanged; calls `Changed`. |
| `Unit` | `value` (string?) | string? | Setter ignored when read-only, kind cannot have a unit, or unchanged. |
| `Decimals` | `value` (int?) | int? | Calculated cells only; ignored when read-only/unchanged. |
| `Formula` | `value` (string?) | string? | Calculated cells only; blank = null; `Changed`, whose `owner.Edited()` raises `FormulaContext` and `FormulaProblemText` again. |
| `Demo` | `value` (double?) | double? | Reading cells only; also raises `DemoText`. |
| `DemoText` | `value` (string) | string | Getter formats the demo with the current culture. Setter: blank clears; a parsable number (current culture) sets `Demo`; otherwise raises PropertyChanged so the box returns to the stored value. |
| `FormulaContext` | - | ValidationContext? | For calculated cells `owner.CellFormulaContext()` (the cached `FormulaContextFor(PageCell)`); null otherwise. |
| `FormulaProblemText` | - | string | First formula error as "code message" from `FormulaValidator.Validate(Model.Formula, ctx)`, else empty. |
| `RefreshFormulaContext` (internal) | - | void | Raises `FormulaContext` and `FormulaProblemText` (the owner dropped its cached context). |
| `Refresh` (internal) | - | void | Raises PropertyChanged for all properties (after a rename or revert). |
| `IsExpanded` | `value` (bool) | bool | Card open state kept in the owner by cell key; the first cell of the page defaults to expanded; true without owner. |
| `ToggleExpanded` ([RelayCommand]) | - | void | Flips `IsExpanded`. |
| `SetProblems` (internal) | `messages` (IEnumerable<string>) | void | Replaces `CardProblems` and raises the count/flag properties. |
| `RevertCellToBase` ([RelayCommand]) | - | void | `owner.RevertToBase(null, cellId)`. |
| `RemoveCell` ([RelayCommand]) | - | void | `owner.RemoveCell(cellId)`. |
| `Changed` (private) | `name` (string) | void | Raises the property and `FormulaProblemText`, then `owner.Edited()`. |
| `Blank` (private static) | `s` (string?) | string? | Trimmed text or null when blank. |

### PageColumnEditorViewModel.cs

`ViewModels/Designer/PageColumnEditorViewModel.cs` · 334 lines

Editor for one column of an input-page table (E section 4.3). It edits the wrapped `PageColumn` in place: label, unit, decimals, formula (calculated), choice items (max 50, each <= 60 characters, no duplicates ignoring case and spaces), per-row defaults for fixed-row tables, and the table's statistics tick. It takes the formula validation context from the page editor (`formulaContext` callback; without one, this page alone), reports W512 problems for choice items lost since the last published version, and shows base values for layers. Each edit calls the optional `changed` callback.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PageColumnEditorViewModel` ctor | `column` (PageColumn), `table` (PageTable?), `page` (SuitePage?), `formulaContext` (Func<ValidationContext>?), `publishedColumn` (PageColumn?), `baseColumn` (PageColumn?), `changed` (Action?) | - | Stores all; local stat tick starts true for reading columns; copies the column's items into `Items`. |
| `MaxItems` / `MaxItemLength` | - | const 50 / 60 | Choice item limits. |
| Identity properties | - | - | `Column`, `Kind`, `Id`, `IsReading`, `IsCalculated`, `IsChoice`, `IsText`, `CanEditUnit`, `CanEditDecimals`, `CanEditFormula`, `CanStatTick`, `CanChangeKind` (always false). |
| `TrySetKind` | `kind` (string) | bool | True when unchanged; otherwise sets `Notice` ("kind cannot change") and returns false. |
| `Notice` | - | string | Last refusal text (private set). |
| `Label` / `Unit` / `Decimals` / `Formula` | value | string / string? / int? / string? | Write-through setters (blank = null, kind rules, unchanged ignored) that call `Raise`; Formula also calls `RefreshFormulaContext`. |
| `Refresh` (internal) | - | void | Raises `Label` again after the model column changed (a rename done by the page editor); writes nothing (A22-13). |
| `RefreshFormula` (internal) | - | void | Raises `Formula`, `BaseValueText`, `FormulaContext` and `FormulaProblemText` after `PageTableEditorViewModel.SetFormula` wrote the model. |
| `RefreshFormulaContext` (internal) | - | void | Raises `FormulaContext` and `FormulaProblemText` (after a formula edit or when the owner dropped its cached context). |
| `FormulaContext` | - | ValidationContext? | Calculated columns: the `formulaContext` callback (the page editor's cached `FormulaContextFor(PageColumn, tableId)`), else `PageOnlyContext`. Null for other kinds. |
| `PageOnlyContext` (private) | - | ValidationContext | This page and table only; no constants, tests or unit attributes. |
| `FormulaProblemText` | - | string | First error of `FormulaValidator.Validate` as "code message" or empty. |
| `StatTick` | `value` (bool) | bool | Reading columns only (other kinds set a notice when ticked). Without table uses a local flag; with a table goes through the table editor's `SetStatTick` (or `PageTableEditorViewModel.TryStatTick` on a table alone): unticking the last ticked column is refused with its notice and the box stays ticked (S415, A22-14); a read-only table refuses without a notice. `SetStatTick` (internal init) / `RefreshStatTick` (internal) wire it. |
| `Items` | - | ObservableCollection<string> | Choice items. |
| `Norm` (private static) | `s` (string) | string | `PageClipboard.Normalize`. |
| `AddItem` | `text` (string) | bool | Choice only; refused for empty, too long, duplicate or 50 items; adds and syncs. |
| `RemoveItem` | `index` (int) | bool | Removes an item (allowed after publish; W512 results). |
| `RenameItem` | `index` (int), `text` (string) | bool | Renames; refused when empty, too long or a duplicate of another item. |
| `MoveItem` | `from`, `to` (int) | bool | Reorders items; false for bad indices, true when equal. |
| `PasteItems` | `clipboard` (string), `culture` (CultureInfo?) | int - items added | Parses Excel text with `PageClipboard.Parse` and adds every non-empty cell via `AddItem`. |
| `SyncItems` (private) | - | void | Copies `Items` into the column, raises Problems/HasProblems, clears the notice, calls `changed`. |
| `Problems` / `HasProblems` | - | IReadOnlyList<string> / bool | W512 lines for items of the published column that the current items lack (normalised comparison). |
| `ValidationProblems` / `HasValidationProblems` / `SetValidationProblems` (internal) | `messages` | - | Validator messages for this column shown beside its fields; setter replaces them and raises the flag. |
| `CanHaveDefaults` | - | bool | Non-calculated column in a fixed-rows table. |
| `Defaults` | - | IReadOnlyList<string> | One text per fixed row ("" when none) from the stored JSON defaults. |
| `RowCount` / `Text` (private) | - / `n` (JsonNode) | int / string | Fixed row label count; string value or JSON text of a node. |
| `SetDefault` | `row` (int), `text` (string?) | bool | Empty clears; reading: `PageClipboard.ParseNumber` (current culture, with unit) stored as number; choice: must match an item; text: up to 1000 chars; stores via `StoreDefaults`. False when refused. |
| `PasteDefaults` | `clipboard` (string), `culture` (CultureInfo?) | int - rows filled | Parses a pasted column into a scratch one-column table with `PageClipboard.ApplyTo`, copies per-row text (reading values parsed invariant) into the defaults. |
| `EnsureDefaults` / `StoreDefaults` (private) | - / `list` | List<JsonNode?> / void | Defaults padded to row count; stored (null when all empty) and `Defaults` raised. |
| `BaseValueText` | - | string | In a layer: "Label: x; Unit: y; ..." for each field differing from the base column (with a local `Cmp`). |
| `Blank` (private static) / `Raise` (private) | `s` / `name` | string? / void | Trim-or-null; raise the property and BaseValueText, clear notice, call `changed`. |

### PageEditorViewModel.cs

`ViewModels/Designer/PageEditorViewModel.cs` · 504 lines

The input-page editor (E section 4.3): edits one `SuitePage` object in place (tables and standalone cells), serving both the base suite and a layer. It owns child editors (`PageTableEditorViewModel`, `PageCellEditorViewModel`), the Problems list (validated with `SuiteValidator.Validate` 300 ms after the last change when a timer is supplied, else immediately), "Used by" (tests that read the page via `PageReadAnalysis`), a live `InputPageViewModel` preview computed through `PageEvaluator`, origin tags and removed items in layer mode, card expand state, and id-lock checks against published versions. Declares `RemovedItem` and `PageEditorContext`. The owner supplies a `changed` callback that writes the page (InputPagesCard passes one that calls `Write` on the scope). Implements IDisposable (stops/unsubscribes the problems timer). No Avalonia types.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `RemovedItem` (record) | `TableId` (string?), `CellId` (string?), `Label` (string) | - | A base table or cell that the layer page removed. |
| `PageEditorContext` | - | - | Init-only properties: `Definition` (draft suite), `Published` (published versions, oldest first), `Modality`, `ProblemsTimer` (IDraftTimer?, 300 ms delay). |
| `PageEditorViewModel` ctor | `page` (SuitePage), `changed` (Action?), `context` (PageEditorContext?), `isReadOnly` (bool), `basePage` (SuitePage?), `isLayer` (bool) | - | Builds table/cell editors, subscribes the problems timer, runs `RefreshAll` and `RefreshTags`. |
| State properties | - | - | `Page`, `Tables`, `Cells`, `Problems`, `HasProblems`, `PageProblems`, `HasPageProblems`, `RemovedItems`, `HasRemovedItems`, `Preview`, `UsedBy`, `PageOriginTag`, tag constants `TagBase`/`TagChanged`/`TagAdded`. |
| `IsLayer` / `BasePage` | `value` | bool / SuitePage? | Setters recompute tags. |
| `IsReadOnly` | `value` (bool) | bool | Setter refreshes every table and cell editor. |
| `OriginTag` | `tableId` (string?), `itemId` (string?) | string | Empty outside a layer; for the page, a table, a cell or a column returns Added (no base item), Base (JSON-identical to base) or Changed. |
| `Same<T>` (private static) | `a`, `b` | bool | Compares JSON serialisations. |
| `RevertToBase` | `tableId` (string?), `itemId` (string?) | bool | Restores the page/table/cell/column from the base page via `PageRevert.Drop`, copies the result into the same page object, rebuilds child editors, redistributes problems and calls `Edited`. False when read-only, not a layer or no base. |
| `RefreshTags` (internal) | - | void | Recomputes the page tag, the removed-item list and child tags. |
| `CellFormulaContext` (internal) | - | ValidationContext | `FormulaContextFor(FormulaPart.PageCell)` (in PageEditorViewModel.FormulaScope.cs). |
| `AddTable` | `open` (bool) | PageTableEditorViewModel? | Adds a table with one reading column (open rows 3..50 or one fixed row), unique id "table"/"table_2"..., label "Table n"; null when read-only. |
| `RemoveTable` | `tableId` (string) | bool | Removes the table and its editor (same index). |
| `AddCell` | `kind` (string, reading) | PageCellEditorViewModel? | Adds a reading or calculated cell; null when read-only or other kind. |
| `RemoveCell` | `cellId` (string) | bool | Removes the cell and its editor. |
| `Rename` | `tableId`, `itemId`, `newLabel` (string) | string? - null when done, else reason | Changes the label of the page (name), table, cell or column; ids are fixed once created. Refused when read-only or the item does not exist. Syncs mirrors and calls `Edited`. |
| `PublishedColumn` (internal) | `tableId`, `columnId` | PageColumn? | The same column in the last published version (what the column editor's W512 lines compare with), or null. |
| `IsLocked` (internal) | `tableId`, `itemId` (string?) | bool | True when any published version has this page/table/cell/column. |
| `Edited` (internal) | - | void | Refreshes every column and cell formula (`RefreshFormulaContexts`; the cached scope stays while the signature holds), calls `changed`, raises all properties, refreshes tags and starts the 300 ms problems timer (or refreshes at once without a timer). |
| `RefreshProblems` | - | void | Filters `DraftProblems` when given and the page is in the draft definition (a base page), else validates the working definition (a layer's page) against the last published version; lists page-related problems (errors, warnings, notes), then `DistributeProblems`. |
| `TableCardKey` / `CellCardKey` / `IsCardExpanded` / `SetCardExpanded` (internal) | key/id, `fallback`, `open` | string / bool / void | View-state dictionary of expanded cards. |
| `MentionsTable` / `MentionsColumn` / `MentionsCell` (internal static) | `message`, ids | bool | Detects validator messages naming "table 'id'", "table 't', column 'c'", "page cell 'id'". |
| `DistributeProblems` (private) | - | void | Gives each table all problems, each cell its own messages, and fills `PageProblems` with those no card shows. |
| `RefreshPreview` | - | void | Builds an `InputPageViewModel` from demo values/defaults, evaluates every calculated item (`PageEvaluator` with `everyItem`) with the tests that read the page, and shows it; ArgumentException sets Preview to null. |
| `RefreshAll` / `OnTick` (private) | - | void | Used-by, problems and preview; the timer tick stops the timer (unless disposed) and runs RefreshAll. |
| `Dispose` | - | void | Idempotent; stops the timer and unsubscribes. |
| `AllItemIds` / `CalculatedPaths` (private) | - | IEnumerable<string> | Table plus cell ids; `data.page.cell` / `data.page.table.column` paths of calculated items. |
| `WorkingDefinition` (private) | - | SuiteDefinition | The context definition (with this page substituted when it is not in it) or a one-page definition. |
| `ComputeUsedBy` (private) | - | IReadOnlyList<string> | Test ids (suite order) that read this page. |
| `IsPageCode` / `Concerns` (private) | `code` / `problem` | bool | Page problem codes; problem relevant to this page (S414, owner test, or the page id as a whole word in the message). |
| `SyncMirrors` (private) | - | void | Refreshes table editors and cell editors by index. |

### PageEditorViewModel.FormulaScope.cs

`ViewModels/Designer/PageEditorViewModel.FormulaScope.cs` · 98 lines

Partial of the page editor: the one factory for page column and page cell formula contexts (A22-10). It resolves the working definition with `SuiteResolver.ResolveLayers(definition, null, null)` and uses the same pages, constants, tests and `UnitAttributeReader.KeysFor(modality)` as `FormulaValidator.ValidatePages`, so the editor and the suite validator agree.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FormulaScope` (private record) | `Signature`, `Pages`, `ConstantIds`, `Tests`, `UnitAttributes` | - | The resolved scope plus the contexts built from it (`Contexts`, by part and table id). |
| `FormulaContextFor` (internal) | `part` (FormulaPart), `tableId` (string?) | ValidationContext | The cached context for a column of `tableId` or a cell; rebuilds the scope only when `Signature` differs (a structural change here or elsewhere), so a label or unit edit hands the formula editors the same instance. |
| `CellFormulaContext` (internal) | - | ValidationContext | `FormulaContextFor(FormulaPart.PageCell)`. |
| `RefreshFormulaContexts` (private) | - | void | Raises the context and error text of every column and cell editor; called first in `Edited`. |
| `BuildScope` (private) | `definition`, `signature` | FormulaScope | The base suite's own pages, tests and constants (read, not cloned); adds this page when missing. |
| `Signature` (internal static) | `definition` | string | Constant ids, test ids and checklist flags, page/table/column/cell ids, labels, kinds, row counts, stat columns, choice items and calculated formulas (not units). The test form keys its contexts by it too. |
| `Samples`, `SampleOf`, `SetSamples` | - / `testId` / `samples` | IReadOnlyDictionary<string, SampleResult>? / SampleResult? / void | The sample result of each test (the chips of the rows); `SetSamples` ignores an equal set, else stores it and raises `Samples` so the view redraws the chips without rebuilding the sections |

### PageOrigin.cs

`ViewModels/Designer/PageOrigin.cs` · 2 lines

Enum describing where a page in a scope comes from.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PageOrigin` (enum) | - | - | Members: Base, MakeLayer, ModelLayer, AddedInLayer, RemovedInLayer. |

### PagePickerViewModel.cs

`ViewModels/Designer/PagePickerViewModel.cs` · 222 lines

The input page docked under a test's formula (redesign C1, stage 2): one input page of the suite, read-only, with its sample values. With Pick From Page on, a click on a column heading, a table cell or a page cell raises `ReferencePicked` with its reference. Also declares `PickItem`, `PickTable`, `PickRow` and the internal `PickRules`. Holds no Avalonia type.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PagePickerViewModel` ctor | `definition` (SuiteDefinition), `test` (SuiteTest) | - | Keeps both and calls `Refresh`; the dock opens on the page the test owns, else the first page it reads, else the first page |
| State | - | - | `Pages` (the suite's pages owned by this test or by none, by name), `SelectedPage`, `Tables`, `Cells`, `IsPicking` (notifies `StatusText`), `HasPages`, `HasCells` |
| `StatusText` | - | string | What a click does now: "Click a column heading, a cell or a page cell..." while picking, else "Read-only, with sample values..." |
| `ReferencePicked` | event Action<string> | - | Raised with the reference of a clicked item while `IsPicking` is on |
| `Refresh` | - | void | Reads the pages again (after a page edit); keeps the page shown when it still exists, else picks as the ctor does; refills the tables and cells |
| `OnSelectedPageChanged` | `value` | void | Refills the tables and cells |
| `ReadPageIds` (private) | - | HashSet<string> | Ids of the pages whose `{data.<id>.` appears in the formula or the limit texts |
| `Fill` (private) | - | void | Builds the `PickTable`s and page-cell `PickItem`s from the sample values of `PageDemoData.Fill` |
| `Pick` (private) | `item` (PickItem) | void | Raises `ReferencePicked` when picking and the item is usable |
| `PickItem` (class) | `reference`, `label`, `value` (string), `usable`, `calculated` (bool), `pick` (Action<PickItem>) | - | One clickable item: `Reference` (with braces), `Label`, `Value` ("calculated" for a calculated page cell, "calc" for a calculated table cell), `IsUsable`, `IsCalculated`, `Tip` (the reference, or why it cannot be picked) |
| `PickItem.Pick` | - | void ([RelayCommand]) | Calls the dock's pick callback |
| `PickTable` (class) | - | - | One table: `Title`, `Headings` (a `PickItem` per column; a click picks the whole column), `Rows` |
| `PickTable.From` | `page`, `table`, `samples`, `pick` | PickTable (static) | Builds headings (with units) and rows: fixed tables show their labels, open tables their starting rows up to the row limit; a cell reference is `{data.page.table.col.n}` |
| `PickRules.Readable` | `kind`, `formula`, `whole` | bool (internal static) | False for text and choice items and for calculated yes/no or text items: the items a formula cannot read as a number |
| `PickRow` (record) | `Label` (string), `Cells` (IReadOnlyList<PickItem>) | - | One row of a docked table |

### PageTableEditorViewModel.cs

`ViewModels/Designer/PageTableEditorViewModel.cs` · 478 lines

Editor for one `PageTable` of an input page: columns (add, remove, move), fixed row labels (add, remove, rename, move), open-table start/maximum rows and row header, statistics ticks, and the meter-file import mapping (header aliases per column, row header, skip rows, decimal mark). It edits the table model directly and calls `PageEditorViewModel.Edited()` after every change; it also keeps child `PageColumnEditorViewModel`s, layer origin tags, card expand state and per-table problem lists. Declares records `ImportAlias` and `LayerItemTag`. All mutating methods refuse (false/null) when the owner page is read-only.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ImportAlias` (record) | `ColumnId`, `Label`, `Names` (comma list) | - | One mapped column row for the meter-file mapping. |
| `LayerItemTag` (record) | `Id`, `Label`, `Tag` | - | Layer origin tag (Base/Changed/Added) of one column. |
| `PageTableEditorViewModel` ctor (internal) | `model` (PageTable), `owner` (PageEditorViewModel) | - | Creates column editors and row-label mirrors and the import alias list. |
| Basic properties | - | - | `Model`, `Id`, `IsOpen`, `IsReadOnly`, `Columns`, `RowLabels`, `KindText` ("Open table"/"Fixed table"), `StatColumns`, `HasImport`, `CanEditImportRowHeader` (fixed tables only), `ImportDecimals` ("auto","comma","point"), `ImportAliases`, `LayerColumns`, `CardProblems`, `ProblemCount`, `HasProblems`, `ProblemCountText`, `OriginTag`, `IsLayer`. |
| `Label` | `value` (string) | string | Getter falls back to the id; setter writes the label and calls `Edited` unless read-only/unchanged. |
| `Start` / `MaxRows` | `value` (int) | int | Open tables only: initial rows (default 3, clamped 1..min(20, MaxRows)) and maximum rows (default 50, clamped max(1,Start)..100). |
| `RowHeader` | `value` (string?) | string? | Open tables only; blank = null. |
| `ImportMapping` | `value` (PageImport?) | PageImport? | Replaces the whole mapping object. |
| `AddImportMapping` / `RemoveImportMapping` | - | bool | Turns the mapping on (SkipRows 0, decimal "auto") or off; false when read-only or already in that state. |
| `ImportRowHeader` / `SetImportRowHeader` | `header` (string?) | string? / bool | Row header of the mapping; refused on open tables, without mapping or when read-only; trimmed, blank = null. |
| `ImportSkipRows` / `SetImportSkipRows` | `rows` (int) | int / bool | Skip rows clamped to 0..20. |
| `ImportDecimal` / `SetImportDecimal` | `decimalMark` (string?) | string / bool | Only "auto", "comma" or "point" accepted. |
| `SetImportAliases` | `columnId` (string), `names` (string?) - comma list | bool | Sets header names for a non-calculated column; a blank list removes the column from the mapping (and drops the map when empty); false when nothing changed or refused. |
| `ImportChanged` / `RefreshImportAliases` (private) | - | void | Raises mapping properties; rebuilds the alias rows for non-calculated columns. |
| `RefreshTags` (internal) | - | void | Updates `OriginTag` and the per-column tag list (layer only) from the owner. |
| `OffersFormula` (static) / `ColumnOffersFormula` / `SetFormula` | `kind` / `columnId`, `formula` | bool | Calculated-column formula checks; `SetFormula` writes the formula to the model, calls `Edited`, then `RefreshFormula` on the column editor. |
| `AddColumn` | `kind` (string, reading) | PageColumnEditorViewModel? | Adds a reading/calculated/choice/text column with a unique id ("column", "column_2"...), label "Column n", empty formula or Yes/No items; null when read-only/invalid kind. |
| `RemoveColumn` | `columnId` (string) | bool | Removes the column and its stat tick and import alias. |
| `MoveColumn` | `tableId`, `columnId` (string), `index` (int) | bool | Reorders a column (clamped); false when unchanged. |
| `SetStatTick` | `columnId` (string), `ticked` (bool) | bool | Ticks/unticks a reading column (the page editor's checkbox comes here, A22-14); refuses to untick the last one (S415); stores null when all reading columns are ticked; raises the column editors' `StatTick`. `TryStatTick` (internal static) is the rule: the new list in column order, or false. |
| `AddRowLabel` | `label` (string) | bool | Fixed tables: appends a row label and a null default entry to columns that have defaults. |
| `RemoveRowLabel` | `index` (int) | bool | Removes a row label (the last one stays) and the matching default/demo entries. |
| `SetRowLabel` | `index` (int), `label` (string) | bool | Renames a row label. |
| `Refresh` (internal) | - | void | After a rename/read-only change: has each column editor raise its label again (nothing is written back into the model) and copies the stat tick, raises Id/Label/StatColumns/IsReadOnly and refreshes alias rows. |
| `IsExpanded` | `value` (bool) | bool | Card open state kept by the owner; the first table defaults to open. |
| `ToggleExpanded` ([RelayCommand]) | - | void | Flips `IsExpanded`. |
| `SetProblems` (internal) | `problems` (IReadOnlyList<SuiteProblem>) | void | Selects problems naming this table, hands each column its own, shows the rest in `CardProblems` and sets the count. |
| `AddColumnOfKind` ([RelayCommand]) | `kind` (string?) | void | Add menu: adds a column and opens the card. |
| `AddMeterFileMapping` / `RemoveMeterFileMapping` ([RelayCommand]) | - | void | Add/remove the mapping (adding opens the card). |
| `RevertTableToBase` / `RevertColumnToBase` ([RelayCommand]) | `column` (LayerItemTag?) | void | Ask the owner to restore the whole table or one column from the base page. |
| `RemoveTable` ([RelayCommand]) | - | void | `owner.RemoveTable(id)`. |
| `Find` / `IsTicked` (private) | `columnId` | PageColumn? / bool | Column lookup by id; whether a column is in the stat list (null list = all). |
| `MakeColumn` (private) | `column` (PageColumn) | PageColumnEditorViewModel | Creates a column editor with table, page, `changed = owner.Edited`, and `publishedColumn` set to the live column itself when the owner says the column id is locked, and `formulaContext = owner.FormulaContextFor(PageColumn, table id)`. |

### PublishSuiteViewModel.cs

`ViewModels/Designer/PublishSuiteViewModel.cs` · 334 lines

View model of the Publish screen/dialog for a draft suite version (spec section 5). On construction it reads the draft, its based-on version, the published history and the latest published version from `SuiteManager`, validates the draft with `SuiteValidator.Validate(..., forPublish: true)`, and builds the error list (blocks publishing), the warning rows (each must be acknowledged), the diff against the latest published version (`SuiteDiffViewModel`) and the next version number. Publish calls `SuiteManager.Publish`; afterwards the dialog stays open and offers Add To Release (draft releases from `ReleaseManager`, or a new "Release N" draft copied from the default release). Declares `PublishWarningRow`, `ReleaseChoice`, `PublishErrorRow`. It can be hosted as a ShadUI dialog (`DialogManager`) or as a screen (close callback).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PublishWarningRow` | `problem` (SuiteProblem) | - | Warning row; `Problem`, `Code`, `Text` ("code scope: message"), `IsAcknowledged` ([ObservableProperty]). |
| `ReleaseChoice` | `release` (Release) / private display ctor | - | List entry: `Release` (null for "Create next"), `Display`, `IsCreateNext`, `ToString`; `CreateNext(name)` static factory ("Create next release (name)"). |
| `PublishErrorRow` (record) | `Code`, `Text` | - | Error chip code and text. |
| `PublishSuiteViewModel(dialog, draftVersionId)` / `(close, draftVersionId)` | `dialog` (DialogManager) or `close` (Action<bool>), `draftVersionId` (int) | - | Public constructors for dialog or screen hosting; both call the private ctor. |
| Private ctor | `close`, `dialog`, `draftVersionId` | - | Loads the draft (throws ArgumentException when it does not exist), definitions of based-on/history/previous, suite name and normalised modality, runs the publish validation, fills `Errors`, `ErrorRows`, `Warnings`, `NextVersionNumber`, subscribes each warning to `Refresh`, builds `Diff` (previous version or "Nothing" vs "Draft"). |
| Read-only properties | - | - | `Errors` (strings), `ErrorRows`, `NextVersionNumber` (max version + 1), `Title` ("Publish Version N"), `ErrorCountText`, `BlockedHint`, `HasBlockedHint`, `Warnings`, `Diff`, `HasErrors`, `HasWarnings`, `CanPublish` (not published, no errors, all warnings acknowledged, change note present), `PublishedVersionNumber` (private set), `AvailableDraftReleases`, `CreateNextRelease`, `HasReleaseNotice`. |
| `BlockedHint` | - | string | Sentence listing what still blocks Publish ("Fix 2 errors, acknowledge the warning and write a change note to publish."); empty when published or nothing blocks. |
| State properties | - | - | `ChangeNote` (notifies CanPublish, hints, PublishCommand), `ErrorMessage`, `HasPublished`, `SelectedRelease`, `ReleaseNotice`, `IsAddedToRelease`. |
| `Refresh` (private) | - | void | Raises CanPublish/BlockedHint/HasBlockedHint and re-evaluates PublishCommand (on warning acknowledgement). |
| `Publish` ([RelayCommand], CanExecute CanPublish) | - | void | Calls `SuiteManager.Publish(draftId, ChangeNote, distinct warning codes)`. Not published: sets `ErrorMessage` with the error codes. Published: stores the version number, loads release choices and sets `HasPublished`. Runs inside `Attempt`: any failure (a busy database, an IO error) is logged and its plain message shown in `ErrorMessage`; the publish is one transaction, so the draft is left exactly as it was. |
| `Cancel` ([RelayCommand]) | - | void | Calls the close callback with `HasPublished` or closes the dialog with Success = HasPublished. |
| `CreateNextRelease` | `value` (bool) | bool | Getter: the create-next entry is selected. Setter true selects it; false selects the first real draft release if create-next was selected. |
| `LoadReleaseChoices` (private) | - | void | Lists draft releases (SqliteException gives none), appends "Create next release (Release N)", reselects the previous choice or the first. |
| `NextReleaseName` (private) | - | string | "Release n" with n = release count + 1, incremented until unused (ignore case). |
| `CanAddToRelease` (private) | - | bool | Published, not yet added and a choice selected. |
| `AddToRelease` ([RelayCommand]) | - | void | Needs the suite modality; for create-next calls `ReleaseManager.CreateDraftRelease(name, null, default release id)`; replaces the target release's item of the suite's modality with one for the draft/published version id (keeping the template version and the make templates), saves with `SaveDraftRelease`, sets notice and flags, reloads choices. Runs the database work inside `Attempt`; a failure goes to `ReleaseNotice` and a release this click created is discarded. |
| `DiscardCreated` (private) | `created` (Release?) | void | Deletes a release this click created after a failure (through `Attempt`, so a failed discard is logged, not thrown). |

### ReleasesViewModel.cs

`ViewModels/Designer/ReleasesViewModel.cs` · 701 lines

View model of the Releases tab of the Test Suites page. It lists releases (`ReleaseManager`, tables Releases/ReleaseItems), shows for the selected release one row per modality with a suite-version picker, a report-template-version picker and its make templates ("Templates for specific makes": make + template, add and remove; D141) (editable only for drafts), and offers New Draft, Save Draft, Delete Draft, Publish, Retire (with a pinned-users confirmation), Set Practice Default (with a coverage-gap confirmation), and release bundle Export/Import/Check/Create (`ReleaseBundle`). Declares `ReleaseVersionOption`, `ReleaseTemplateOption`, `ReleaseMakeTemplateRow`, `ReleaseItemRow`, `ReleaseListRow`. It derives from `ObservableObject` (not `ViewModelBase`) and handles failures with its own `Run`. File pickers are supplied by the view (`PickSavePath`, `PickOpenPath`).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReleaseVersionOption` (record) | `VersionId` (int?), `Label` | - | Suite version choice (null = "None"); `ToString` = label. |
| `ReleaseTemplateOption` (record) | `VersionId` (int?), `Label` | - | Template version choice (null = Standard); `ToString` = label. |
| `ReleaseMakeTemplateRow` | `owner` (ReleaseItemRow), `make`, `template` (option) | - | One make template: `Owner`, `Make` and `SelectedTemplate` ([ObservableProperty]). |
| `ReleaseItemRow` ctor | `modality` (string), `options` (IReadOnlyList<ReleaseVersionOption>), `selected` (ReleaseVersionOption), `templateOptions` (list?), `selectedTemplate` (option?), `isEditable` (bool), `makeTemplates` (stored, list?), `layerMakes` (suite version id → its make layers' makes) | - | Row for one modality; defaults the template list to "Standard (default)"; builds a `ReleaseMakeTemplateRow` per stored make template. |
| `ReleaseItemRow` properties | - | - | `Modality`, `Options`, `SelectedOption` ([ObservableProperty], notifies IsTemplateEditable), `TemplateOptions`, `SelectedTemplate`, `IsEditable`, `IsTemplateEditable` (editable and a suite version chosen), `MakeTemplates`, `MakeTemplateOptions` (the template list without Standard), `MakeOptions` (the chosen suite version's make layers, suggested), `HasMakeTemplates`, `CanAddMakeTemplate`, `ShowsMakeTemplates`. Commands `AddMakeTemplate` (the first suggested make not used yet, the first template) and `RemoveMakeTemplate(row)`; `ChosenMakeTemplates()` gives the rows to save. |
| `ReleaseListRow` | `release` (Release), `isPracticeDefault` (bool) | - | List line: `Release`, `IsPracticeDefault`, `Name`, `IsDraft`, `IsPublished`, `IsRetired`, `Display` ("name (State[, practice default])"). |
| `ReleasesViewModel()` | - | - | Calls `Refresh`. |
| `StandardTemplateText` (const) | - | string | "Standard (default)". |
| State properties | - | - | `Releases`, `Items`, `SelectedRelease`, `Name`, `Notes`, `StatusMessage`, `ConfirmationText`, `ConfirmLabel`, `PickSavePath`, `PickOpenPath`, `BundleItems`, `BundleLines`, `BundleTitle`; derived `CountText`, `HasNoReleases` (the empty state), `HasSelection`, `HasConfirmation`, `IsDraftSelected`, `IsPublishedSelected`, `CanSetDefault`, `HasBundle`, `CanCreateFromBundle` (open bundle with every item Ready). |
| `OnConfirmationTextChanged` / `OnBundleTitleChanged` | `value` | void | Raise `HasConfirmation` / `HasBundle`. |
| `OnSelectedReleaseChanged` | `value` (ReleaseListRow?) | void | Clears any confirmation, calls `LoadItems`, raises selection flags. |
| `Refresh` | - | void | Reads default release id and all releases (DB), rebuilds the list (keeping selection or the first), `LoadItems`, raises flags and refreshes an open bundle. |
| `LoadItems` (private) | - | void | Fills `Name`, `Notes` and one `ReleaseItemRow` per modality in `Modalities.All`: suite options "None" plus published versions (and the stored one) of the modality's suite, template options (Standard plus published template versions whose scope is Any or the modality, plus the stored ones via `KeptTemplateOption`, the make templates' included) and the make templates with the make layers of each offered suite version (`ReleaseManager.LayerMakes`). Rows are added for drafts, or for modalities that have a chosen suite version. |
| `KeptTemplateOption` (private) | `versionId` (int) | ReleaseTemplateOption | Keeps a stored template version visible, labelled "(retired)", "(not available for this modality)" or "(missing)". |
| `Run` (private) | `action` (Action), `failed` (string) | bool | Runs an action through `Attempt` (the class derives `ViewModelBase`), so only our own messages are shown (`UserMessages.For`); any failure is logged and its plain message goes to `StatusMessage` (our own messages as written, a busy database as "try again", anything else `failed` plus what to do); returns false. |
| `ClearConfirmation` / `Reselect` (private) | - / `id` (int) | void | Clears the pending question; refreshes and reselects the release by id. |
| `NewDraft` ([RelayCommand]) | - | void | Creates "New release"/"New release n" as a copy of the selected release (`ReleaseManager.CreateDraftRelease`), selects it. |
| `SaveDraftCore` (private) | - | bool | The save below; true when it was saved. |
| `SaveDraft` ([RelayCommand]) | - | void | Draft only: saves name, notes and the rows with a chosen suite version (with template version and make templates) via `ReleaseManager.SaveDraftRelease`; status "Saved the draft." |
| `DeleteDraft` ([RelayCommand]) | - | void | Draft only: `ReleaseManager.DeleteDraftRelease`, refresh. |
| `Publish` ([RelayCommand]) | - | void | Saves first (`SaveDraftCore`; continues only when it returned true), then `ReleaseManager.PublishRelease`; reports published or the problems; reselects. |
| `Retire` ([RelayCommand]) | - | void | Published only: `RetireRelease(id, false)`; retired, or refused for the practice default, or asks (naming pinned users via `PinnedUserNames`) with "Retire Anyway" that retires with force. |
| `PinnedUserNames` (private static) | `ids` (IEnumerable<int>) | List<string> | Usernames from `UserManager.GetUsers()` or "user n". |
| `SetDefault` ([RelayCommand]) | - | void | Published, not-default release: `SetPracticeDefault(id, false)`; on coverage gaps asks (modality and active unit counts) with "Set Default Anyway" that forces. |
| `Confirm` / `CancelConfirmation` ([RelayCommand]) | - | void | Run the pending action / clear it with "Nothing was changed." |
| `ExportReleaseAsync` ([RelayCommand]) | - | Task | Builds the bundle bytes on a worker (`ReleaseBundle.Export`), asks for a path, writes the file; errors become `StatusMessage`, then "Exported to {file}." |
| `ImportReleaseAsync` ([RelayCommand]) | - | Task | Picks and reads a file, `ReleaseBundle.Read`; invalid bundles are refused; otherwise `ReleaseBundle.Import` (drafts), lists lines, shows status and sets the message. |
| `CheckBundle` ([RelayCommand]) | - | void | Re-reads bundle status. |
| `CreateReleaseFromBundle` ([RelayCommand]) | - | void | When every item is ready, `ReleaseBundle.CreateRelease`, closes the bundle and selects the new draft. |
| `ClearBundle` / `RefreshBundle` (private) | - | void | Reset the open bundle state / rebuild `BundleItems` from `ReleaseBundle.Status`. |

### ScopeViewModel.cs

`ViewModels/Designer/ScopeViewModel.cs` · 653 lines

Override-layer editor of the draft designer plus the test comparison model. `ScopeViewModel` (implements `IPageScope`) lists the draft's override layers (make, or make and model), lets the user add a layer (Applies to Make/Model, make and model drop-downs from `MakeModelChoices`), shows the resolved tests of the selected layer (via `SuiteResolver.ResolveLayers`), and edits a test in a `TestEditorViewModel` over the resolved copy with the base test shown; each edit derives an override op (`OverrideOpBuilder.Derive`) written into the layer's `Ops` of the definition, then calls `changed`. As an `IPageScope` it also lists and writes the layer's input pages (`DerivePage`). `TestComparisonViewModel` (plus two records) compares a layer test field by field with the base test. In-memory only; the draft persists the definition.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ScopeViewModel` ctor | `definition` (SuiteDefinition), `changed` (Action), `canEdit` (bool, true), `choices` (Func<MakeModelChoices>?), `openReferenceModelEditor` (Action<Action>?), `modality` (string?), `editCount` (Func<int>?; the draft's `EditCount`, null: no cache) | - | Loads layers from `definition.Overrides`, hooks layer-collection change notifications, loads make/model choices, selects the first layer. |
| Collections/state | - | - | `Layers`, `Tests`, `Makes`, `Models`, `SelectedLayer`, `NewMake`, `NewModel`, `AppliesTo`, `AppliesToChoices`, `IsAddingLayer`, `SelectedTest`, `Editor`, `ProblemText`, `Comparison`, `OverrideHint`, `Modality`, `CanEdit`, constants `AppliesToMake`/`AppliesToModel`. |
| Derived properties | - | - | `LeadText`, `CanAddToResources`, `HasLayers`, `HasNoLayers`, `LayerCountText`, `ShowForm` (adding or no layer), `ShowDetail`, `ModelEnabled`, `ModelHint` (why Add is off for a Model layer with no model), `HasLayer`, `HasComparison`, `IsLayer`, `TestIds` (ids of the layer's tests, or of the definition when no layer). |
| `Dispose` | - | void | Lets go of the open layer editor (`Editor = null`: its timers stop, pictures are released); the page calls it when the scope is closed or replaced. |
| `OnEditorChanging` | `oldValue`, `newValue` (TestEditorViewModel?) | void | Disposes the replaced editor. |
| `ReloadChoices` | - | void | Re-reads the make/model choices and refills `Makes` and `Models`. |
| `RefreshModels` (private) | - | void | Fills `Models` with "All models" and the models of `NewMake`. |
| `AddToResources` ([RelayCommand]) | - | void | Opens the reference-model editor, reloading choices on save. |
| `OnIsAddingLayerChanged` / `OnNewMakeChanged` / `OnAppliesToChanged` | `value` | void | Update ShowForm/ShowDetail; refresh models and reset NewModel to "All models"; raise `ModelEnabled` and `ModelHint` and reset NewModel when Applies to is Make. |
| `ShowAddForm` / `CancelAddLayer` ([RelayCommand]) | - | void | Open the add form / clear picks and close it. |
| `OriginLabel` (static) | `origin` (string?) | string | "Base"/"Make layer"/"Model layer". |
| `OriginsById` | - | IReadOnlyDictionary<string,string> | Origin per test id of the current layer (first wins for repeated ids). |
| `UpdateComparison` / `NotifyCommands` (private) | - | void | Refresh the comparison (base test below the layer vs selected test) / re-evaluate the four layer commands. |
| `Same` / `IsModelLayer` / `MakeLayerOf` (private static/instance) | strings / layer | bool / OverrideLayer? | Trimmed ignore-case compare; layer has a model; the make layer of a model layer (same make, no model). |
| `OnSelectedLayerChanged` | `value` (OverrideLayer?) | void | Closes the add form, raises flags and commands, `Refresh(null)`. |
| `OnSelectedTestChanged` | `value` (ResolvedTest?) | void | Updates commands/comparison; unless `_keepEditor` clears the hint and builds a `TestEditorViewModel` over the resolved test with the base test and `OnTestEdited` (null editor for no test/layer). |
| `Refresh` (private) | `keepId` (string?) | void | Clears tests/selection/editor and the caches; resolves the suite below the layer (`_below`) and the layer's resolved suite; fills `Tests`, problem text, reselects `keepId`. |
| `KeyOf` / `IsPageOp` (private static) | `op` | string? / bool | Id an op targets (test id, page id, or op id) / whether it is a page op. |
| `WriteOp` (private) | `id` (string), `op` (OverrideOp?), `page` (bool) | void | Replaces, adds or removes the layer's op for that test/page and calls `changed`. |
| `Copy` (private static) | `t` (SuiteTest) | SuiteTest | JSON deep copy. |
| `Resolved` (private) | `layer` (OverrideLayer) | ResolvedSuite | The layer's resolved suite (make layer below a model layer), cached by the draft's edit count and the layer. |
| `ForgetResolved` (internal) | - | void | Drops the cached resolved layer and pages. |
| `TouchesTest` (private) | `layer` (OverrideLayer?), `id` (string) | bool | The layer has a test op for the id. |
| `Pages` | - | IReadOnlyList<ScopedPage> | Cached by edit count and layer (resolved on every read without `editCount`); pages tagged Base, MakeLayer, ModelLayer or AddedInLayer, followed by base pages the layer removed (RemovedInLayer). Empty without a layer. |
| `BasePage` | `id` (string) | SuitePage? | Page of the suite below the layer (cached `_below`). |
| `Write` | `pageId` (string), `edited` (SuitePage?) | void | Derives the page op against the base page (null removes) and writes it; raises `Pages`. No-op without a layer. |
| `OnTestEdited` (private) | - | void | Derives the op from a copy of the edited test vs the base test (placed after `_afterId`), writes it, refreshes the origin and comparison. |
| `RefreshOrigin` (private) | `id` (string) | void | Works out the origin from the layers' test ops; only when it differs from the row's re-resolves the layer and, when the edited row's origin changed, swaps the row and reselects it without rebuilding the editor. |
| `CanAddLayer` (private) | - | bool | A make is chosen, and for Applies To "Model" a model other than "All models". |
| `AddLayer` ([RelayCommand]) | - | void | Adds a layer for NewMake and NewModel ("All models"/blank = make layer) unless one exists, resets the form, selects the layer. |
| `HasTest` / `CanAddHere` / `IdTaken` (private) | - / - / `id` | bool | Guards; id used by a definition test, a layer test or any op. |
| `AddTestHere` ([RelayCommand]) | - | void | Writes an `add` op for a new numeric test "testN" after the selected test in its section and refreshes with it selected. |
| `OverrideThisTest` ([RelayCommand]) | - | void | Ensures an editor exists and sets `OverrideHint` (already changed / added here / how the patch is written). |
| `RemoveInLayer` ([RelayCommand]) | - | void | Writes a `remove` op for the selected test, refreshes. |
| `RevertToBase` ([RelayCommand]) | - | void | Removes the layer's op for the selected test, refreshes with it selected. |
| `TestComparisonRow` (record) | `Field`, `BaseText`, `ScopeText`, `IsChanged` | - | One compared field. |
| `TestComparisonStepLine` (record) | `Text` | - | One changed walkthrough step line. |
| `TestComparisonViewModel` | optional `baseTest`, `scopeTest` (SuiteTest?) | - | Holds `Rows`, `Notice` ("Not in the base suite"), `Summary`, `ChangedCount`, `StepChanges`, `HasStepChanges`; constants `Dash`, `NotInBase`. |
| `TestComparisonViewModel.Update` | `baseTest`, `scopeTest` | void | Rebuilds rows, counts, step lines, notice and the summary sentence. |
| `TestComparisonViewModel.Compare` (static) | `baseTest`, `scopeTest` | IReadOnlyList<TestComparisonRow> | Rows for Name, Section, Kind, Reference, Criteria, Condition, Formula, Result unit, Decimals, Limits min/max/pass, Inputs, Walkthrough; a missing test shows a dash; Inputs/Walkthrough compare by JSON. |
| `TestComparisonViewModel.CompareSteps` (static) | `baseTest`, `scopeTest` | IReadOnlyList<TestComparisonStepLine> | `SuiteDiff.CompareSteps` of the two step lists (a missing step read as an empty one), worded by `SuiteDiffResult.DescribeStepChange`, capitalised; the list-level change has no wording and is left out (WP-64, S15-1). |
| `Show` / `InputsSummary` / `WalkthroughSummary` (private static) | value / test | string | Dash for empty; "id (label) [unit] xN target T" list; "purpose (counts)". |

### SuiteDiffViewModel.cs

`ViewModels/Designer/SuiteDiffViewModel.cs` · 160 lines

View model for the suite version diff (spec section 7). It runs `SuiteDiff.Compare(left, right)` and turns the structured result into plain-sentence rows grouped under Added, Removed, Changed and Moved headings (with Lucide icons). Also declares `DiffLine` (heading and detail; used by the report-template diff in `ViewModels/Reporting/TemplateListViewModel.cs`, not by this class), `DiffRow` and `DiffGroup`. Used by `PublishSuiteViewModel` and the version diff screens. Pure computation, no I/O.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DiffRow` (record) | `Text` (string), `Icon` (LucideIconKind) | - | One sentence row. |
| `DiffGroup` (record) | `Heading`, `Icon`, `Rows` (IReadOnlyList<DiffRow>) | - | A heading with rows; `Count` = rows. |
| `SuiteDiffViewModel` ctor | `leftTitle` (string), `left` (SuiteDefinition), `rightTitle` (string), `right` (SuiteDefinition) | - | Sets `Title` "left to right", computes `Result` and `Summary`, and routes header changes, page changes, added/removed tests, changed tests (position = moved, id = renamed, step changes or field sentences), override-layer changes (added/removed/field/page changes) and a formatting-only note into the four lists, then builds `Groups` (empty groups omitted). |
| `Route` (private static) | `text` (string), `f` (FieldChange), four lists | void | Puts a sentence into moved (path ends ".position"), added (old null and path ends "]"), removed (new null and path ends "]") or changed. |
| `SectionText` / `Value` / `IsPlain` (private static) | section / `v` / `v` | string / string / bool | "the suite" or 'section'; quoted value truncated at 60 characters or "(none)"; false for JSON-looking values. |
| `FieldSentence` (private static) | `subject`, `path`, `old`, `now` | string | "Subject: field set to / cleared (was) / changed from 'a' to 'b'"; structured values are only called added/removed/changed. |
| `PageSentence` (private static) | `c` (FieldChange), `prefix` (string?) | string | Parses paths such as `pages[id].tables[id].columns[id].field` (or layer `ops[page:...]`) with a regex into "table 't' in Input page 'p' added/changed" or a field sentence; position changes read "moved from position a to b". |
| Properties | - | - | `Title`, `Result` (SuiteDiffResult), `Summary`, `Groups`, `IsEmpty` (Result.IsEmpty). |

### SuiteDraftViewModel.cs

`ViewModels/Designer/SuiteDraftViewModel.cs` · 764 lines

The draft suite version editor view model, plus `ConstantRowViewModel` (editable row of the suite constants grid). `SuiteDraftViewModel` wraps a `DraftEditorViewModel<SuiteDefinition>` (`Core`: working copy, dirty flag, Undo/Redo, 2-minute autosave through `SuiteManager.SaveDraft`, which requires an administrator), an `OutlineViewModel`, the flat `Tests` list, `Problems` from `SuiteValidator`, the suite header (equipment, general notes, constants) and the test form (`TestEditorViewModel`) for the selected test. It keeps the list, outline and selection in sync, reads published ids/modality/last published definition from `SuiteManager` for validation and id locking, and can open the Try This Draft On Unit flow (a Trial-mode `TestSessionEditorViewModel` built from an in-memory copy; nothing is stored). Static `TimerFactory` supplies dispatcher timers (null in tests); static `ValidationTimerFactory` supplies the validation-pause timer: an edit re-validates `ValidationDelay` (300 ms) after the last one, and `EnsureValidated` validates at once for whatever reads `Problems` right after an edit (D129). The draft chip, the problems chip and the sample results are in the partials `SuiteDraftViewModel.Toolbar.cs` and `SuiteDraftViewModel.Samples.cs`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ConstantRowViewModel` ctor | `constant` (SuiteConstant), `changed` (Action) | - | Editable row wrapper. |
| `ConstantRowViewModel.Id` / `Unit` / `Label` / `Symbol` | `value` (string) | string | Write-through; Unit/Label/Symbol trimmed with blank = null; each calls `changed`. |
| `ConstantRowViewModel.Value` | `value` (string) | string | Getter formats with invariant culture; setter parses invariant and ignores unparsable text. |
| `SuiteDraftViewModel` ctor | `versionId` (int), `definition` (SuiteDefinition), `basedOn` (SuiteDefinition?), `history` (IReadOnlyCollection<SuiteDefinition>?), `validationTimer` (IDraftTimer?; null takes one from `ValidationTimerFactory`) | - | Hooks the validation timer, creates `Core` (snapshots via `ToJson`/`FromJson`, save through `Attempt(SuiteManager.SaveDraft)`), fills Tests/Constants, creates the outline and hooks (selection sync, remove request), loads published ids, validates and selects the first test. |
| `TimerFactory` (static) | - | Func<IDraftTimer?>? | Set by the app at start-up. |
| `ValidationTimerFactory` / `ValidationDelay` (static) | - | Func<IDraftTimer?>? / TimeSpan | The validation-pause timer (set by the app at start-up; null in tests: validate at once) and its 300 ms. |
| `EditCount` | - | int | Grows by one on every `MarkEdited` and every Undo or Redo; the scope view model keys its resolved-layer cache by it. |
| `CurrentProblems` | - | IReadOnlyList<SuiteProblem> | `EnsureValidated()` then `Problems`: what the Input Pages card and its page editor filter instead of validating themselves. |
| `EnsureValidated` | - | void | `Revalidate()` when an edit is waiting for the pause; else nothing. Called on a screen change, in the leave check, before Publish, by the preview pane and Try This Draft On Unit. |
| `IsValidationStale` (internal) | - | bool | An edit is waiting for the pause (for tests). |
| `OnValidationTick` (private) | - | void | Stops the timer; after `Stop` does nothing, else `EnsureValidated`. |
| State properties | - | - | `CountResults`, `Constants`, `SelectedConstant`, `IsConfirmingRemove`, `RemoveConfirmText`, `VersionId`, `Core`, `Outline`, `Tests`, `Problems`, `SelectedTest`, `Editor`, `DialogProvider`, `DefinitionReplaced` event; delegating `IsDirty`, `SaveError`, `CanUndo`, `CanRedo`, `Definition` (= `Core.Working`). |
| Derived properties | - | - | `ErrorCount`, `WarningCount`, `HasErrors`, `HasWarnings`, `ErrorsText`, `WarningsText`, `HasNoProblems`, `SelectedTestKindText`, `SelectedTestSummary` (reference, criteria, input count, formula, result unit, step count), `SelectedTestPosition` ("Test n of m" in outline order), `EquipmentText`, `GeneralNotesText` (one entry per line; setters replace the list and mark edited), `HasPendingEdits`. |
| `Count` (private) | `ids` (IReadOnlyCollection<string>) | (int Results, int Units) | `CountResults` or `TestManager.CountStoredResults(ids, modality)` (DB). |
| `OnEditorChanging` | `oldValue`, `newValue` | void | Disposes the replaced editor. |
| `MarkEditBaseline` / `HasPendingEdits` | - | void / bool | Stores the definition JSON and clears the edited flag / compares the definition JSON with it (only when there was an edit since): the leave check only. |
| `HasEditsSinceBaseline` | - | bool | Cheap: an edit, Undo or Redo happened since the baseline (the page's pending-edits flag after every edit). |
| `DiscardToBaseline` | - | bool | Undoes edits until the definition JSON equals the baseline (false if unreachable), then `Core.Flush()` so the stored draft returns to the baseline. |
| `OutlineOrder` | - | IReadOnlyList<SuiteTest> | Tests grouped by section in order of first appearance (blank = "General"). |
| `Flush` / `Stop` | - | bool / void | `Core.Flush()` / `Core.Stop()`, stops and unhooks the validation timer (a later tick does nothing), sets `Editor` to null (disposes the form). |
| `OnCoreChanged` (private) | `sender`, `e` | void | Mirrors Core's IsDirty/SaveError/CanUndo/CanRedo/Working changes and updates Save/Undo/Redo commands. |
| `OnCoreRestored` (private) | `sender`, `e` | void | After Undo/Redo rebuilds constants, tests, outline (`Reload`), re-selects the test by id, counts the edit, revalidates at once (stopping a waiting pause), raises Definition/EquipmentText/GeneralNotesText and `DefinitionReplaced`. |
| `OnOutlinePropertyChanged` (private) | `sender`, `e` | void | Mirrors the outline's `SelectedTest` into this selection (guarded by `_syncingSelection`). |
| `OnOutlineChanged` (private) | - | void | After outline structure edits: syncs `Tests`, chooses a valid selection, `MarkEdited(null)`. |
| `SyncTests` / `Select` (private) | - / `test` (SuiteTest?) | void | Make `Tests` equal the definition's tests; select in list and outline without feedback loops. |
| `ConstantChanged` (private) | - | void | `MarkEdited("Constants")`. |
| `Lines` (private static) | `text` (string?) | List<string> | Split on newline, trim, drop empty lines. |
| `LoadPublishedIds` (private) | - | void | Reads modality, last published definition, the ids of every test in published/retired versions and the published definitions (`PublishedDefinitions`, oldest first); JSON/SQLite errors are logged and leave ids empty. |
| `IsPublished` (private) | `test` (SuiteTest) | bool | Test id or a previous id was published (passed to the test form for id locking). |
| `OnSelectedTestChanged` | `value` (SuiteTest?) | void | Resets the remove question, raises position/kind/summary, syncs the outline, creates a `TestEditorViewModel` (context: definition, modality, published check, count, new problems timer, the draft's `Problems` as `DraftProblems`, dialog provider) and re-evaluates commands. |
| `MarkChanged` | - | void | Test form/layer callback: `MarkEdited(Editor.LastEditedField)` then `Outline.RebuildIfChanged()`. |
| `MarkEdited` | `field` (string?) | void | Counts the edit and sets the edited-since-baseline flag, `Core.Edited(field)` (new Undo step, dirty, autosave timer; D59 unchanged), then starts the validation pause, or `Revalidate()` at once without a timer. |
| `Revalidate` | - | void | Clears the waiting pause and stops its timer; `SuiteValidator.Validate` over the in-memory definition (with based-on, history, modality, last published, image-exists check), refills `Problems` (errors, warnings, notes), raises counts, feeds `Outline.SetProblems`, then `Editor.RefreshProblems()` (the form filters these). |
| `AddTest` ([RelayCommand]) | - | void | Adds "testN"/"New test N" after the selected test (or at the end) in the selected test's section, rebuilds the outline, selects it, `MarkEdited(null)`. |
| `ShowSuiteHeader` ([RelayCommand]) | - | void | Deselects the test so the header editor shows. |
| `DuplicateTest` ([RelayCommand]) | - | void | `Outline.DuplicateSelected()`. |
| `Undo` / `Redo` ([RelayCommand]) | - | void | `Core.Undo()` / `Core.Redo()`. |
| `RemoveTest` ([RelayCommand]) | - | void | Counts stored results for the test's id set and owned pages; when any exist sets the confirmation text (results/units and pages removed with it) else `RemoveNow`. |
| `ConfirmRemove` / `CancelRemove` ([RelayCommand]) | - | void | Remove the selected test / close the question. |
| `AddConstant` / `RemoveConstant` ([RelayCommand]) | - | void | Adds "constantN" (first free) and selects it / removes the selected constant; both `MarkEdited(null)`. |
| `RemoveNow` (private) | `test` (SuiteTest) | void | Removes the test and its owned pages, rebuilds the outline, selects the neighbour at the same index, `MarkEdited(null)`. |
| `MoveTestUp` / `MoveTestDown` / `Move` ([RelayCommand]/private) | `delta` (int) | void | Moves the selected test one place in the flat test list, rebuilds the outline, selects it, marks edited. |
| `BuildTrialDialog` | `dialog` (DialogManager), `unit` (Units) | TestSessionEditorViewModel | Copies the working definition, resolves it for the unit's make/model/attributes with layers, expands for-each components, builds an in-memory trial session (`TestSessionFactory.NewFromSuite`) and a Trial-mode testing dialog; no DB writes. |
| `TryOnUnit` ([RelayCommand]) | - | void | `EnsureValidated`, then opens the `TryDraftViewModel` unit picker; on success opens the trial dialog for the chosen unit. No-op without a dialog provider. |
| `RegisterDialogs` (private static) | `dialog` (DialogManager) | void | Registers the picker and testing dialog views, ignoring "already registered". |
| `CanSave` / `Save` ([RelayCommand]) | - | bool / void | Enabled while dirty; `Core.Flush()` (a refusal shows in `SaveError`). |

### SuiteDraftViewModel.Samples.cs

`ViewModels/Designer/SuiteDraftViewModel.Samples.cs` · 53 lines

Partial of the suite draft holding its sample results: the chip beside each test of the outline (redesign C1, stage 1). Each pass builds a whole trial testing dialog, so the draft works them out only while the outline is on screen.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SampleResultsEnabled` | - | bool (static) | True when drafts work out sample results: the app turns it on with the designer timers; tests leave it off, or turn it on for the chip tests |
| `SampleResults` | - | IReadOnlyDictionary<string, SampleResult> | The sample result of each test by id as of the last pass; empty before the first |
| `ShowsSamples` | get/set bool | bool | Set by the page from the screen shown. While false a pass is only marked due; setting true runs a due pass |
| `OnRevalidated` (private) | - | void | Called after every validation: marks the chips due and runs the pass when `ShowsSamples` |
| `RefreshSampleResults` | - | void | Does nothing when disabled or stopped. Else calls `SuiteSampleResults.Compute` through `Attempt` (a failure is logged and the last chips stay), stores the result and hands it to `Outline.SetSamples` |

### SuiteDraftViewModel.Toolbar.cs

`ViewModels/Designer/SuiteDraftViewModel.Toolbar.cs` · 64 lines

Partial of the suite draft holding its part of the suite toolbar: the draft chip ("Draft v3 · from v2 · saved 10:42") and the problems chip.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DraftNumber` | init int | int | The number the draft gets when published: one more than the suite's newest version; set by the page |
| `BasedOnNumber` | init int? | int? | The version number the draft was copied from; null for an empty draft |
| `MadeOnOpen` | init bool | bool | True when Open Suite made this draft; the chip tooltip says so |
| `SavedAt` | - | DateTime? | When the draft was last written (local time); set from the stored row, then after every save; notifies `DraftChipText` |
| `DraftChipText` | - | string | "Draft v3 · from v2 · saved 10:42"; "unsaved changes" while edits wait; "not saved yet" without a time |
| `DraftChipTip` | - | string | Where the draft came from, what Publish makes of it, and the save rules |
| `ProblemsChipText`, `HasProblemsToShow` | - | string / bool | "No problems", "1 problem", "n problems"; true when there is an error or a warning (the chip is tinted) |
| `OnDirtyChanged` (private) | - | void | A draft that became clean was just saved: sets `SavedAt`; raises `DraftChipText` |
| `OnProblemsCounted` (private) | - | void | Raises the two problems-chip properties |

### SuiteEditSource.cs

`ViewModels/Designer/SuiteEditSource.cs` · 9 lines

Enum telling the Edit Test screen where the edited test lives.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SuiteEditSource` (enum) | - | - | Members: Suite (draft), Layer (override layer), Library (test library). |

### SuiteFormulaGraph.cs

`ViewModels/Designer/SuiteFormulaGraph.cs` · 144 lines

The formula dependency graph of a suite (redesign C1, stage 3), for the Graph view: which page values and tests each test reads. Declares `GraphNodeKind`, `GraphNode` and `SuiteFormulaGraph`. Holds no Avalonia type.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `GraphNodeKind` (enum) | - | - | Reading (typed value), Calculated (calculated page column or cell), Test |
| `GraphNode` (record) | `Id`, `Label` (string), `Kind` (GraphNodeKind), `Lane` (int) | - | One node; the lane is its column: 0 typed values, 1 calculated values, 2 tests, 3 tests that read other tests |
| `Nodes`, `Edges` | - | IReadOnlyList<GraphNode> / IReadOnlyList<(From, To)> | The nodes lane by lane; an edge runs from the node that is read to the node that reads it |
| `ReadsFrom`, `UsedBy` | `id` (string) | IEnumerable<GraphNode> | The nodes a node reads directly / the nodes that read it directly |
| `Node` | `id` | GraphNode? | Finds a node by id |
| `Build` | `definition` (SuiteDefinition) | SuiteFormulaGraph (static) | Parses each test's formula, limits and Applies when; follows data references into calculated page columns and cells (a cycle ends instead of recursing), row references and test ids; each test input is a typed node read by its test |

### SuiteListViewModel.cs

`ViewModels/Designer/SuiteListViewModel.cs` · 451 lines

The suite list and suite version list of the Test Suites page's Suites tab. It declares the row types (`SuiteListRow`, `SuiteVersionRow`), the modality filter button (`ModalityFilterOption`) and `SuiteListViewModel`, which derives from the shared `VersionListViewModel` and supplies the suite behaviour: loading suites and versions from `SuiteManager`, a text and modality filter, New Suite, and the suite-specific draft, retire, export, diff and import operations. File and confirmation dialogs come from delegates set by the view. Reads tables TestSuites and TestSuiteVersions through `SuiteManager`; writes only through `SuiteManager` calls.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SuiteListRow` (class) | `suite` (TestSuite), `published` (SuiteVersion?), `hasDraft` (bool) | - | One row of the suite list: suite, latest published version and draft flag |
| `SuiteListRow.ctor` | as above | - | Stores the three values |
| `SuiteListRow` display properties | - | - | `Suite`, `Published`, `HasDraft`; `Name`, `Modality` (from Suite); `VersionLabel` ("Version n" or "No version yet"); `StatusLabel`/`IsDraft`/`IsPublished` (Draft when a draft exists or nothing is published); `StatusIcon` (Pencil or CircleCheck); `GroupName` (Resources modality group name via `ModalityGroup.ForModality`, null if none); `SearchText` ("name modality") |
| `SuiteVersionRow` (class) | `version` (SuiteVersion) | - | `IVersionRow` over a stored suite version |
| `SuiteVersionRow.ctor` | `version` (SuiteVersion) | - | Stores the version |
| `SuiteVersionRow` properties | - | - | `Version`, `VersionId`, `Label` ("Version n" or "Draft"), `State`, `Note` (change note, else source, else empty) |
| `SuiteVersionRow.DateText` | - | string | "Published/Retired/Saved d MMM yyyy" in local time using PublishedDate, RetiredDate or ModifiedDate/CreatedDate by state; empty when the date is null |
| `ModalityFilterOption` (class) | `group` (string?), `count` (int) | - | One filter button; observable `IsActive` |
| `ModalityFilterOption.ctor` | `group` (string?) - null means All; `count` (int) - suites in it | - | Stores group and count |
| `ModalityFilterOption.Label` | - | string | "{Group or All} {Count}" |
| `ModalityFilterOption` state | - | - | `Group`, `Count`, observable `IsActive` |
| `SuiteListViewModel` (class) | - | - | The list view model (see overview) |
| `SuiteListViewModel.ctor` | - | - | Calls `Reload()` |
| State properties | - | - | Collections `Suites`, `FilteredSuites`, `ModalityFilters`, `NewSuiteModalities` (modalities without a suite), `NewSuiteChoices` (every modality as a `NewSuiteModalityChoice`: `HasSuite`, `IsFree`, `Display`), `Versions`; observable `FilterText`, `SelectedSuiteRow`, `OpenCommand` (ICommand set by the page), `SelectedGroup`, `NewSuiteModality` (notifies `CanCreateSuite`, `NewSuiteChoice`), `NewSuiteChoice` (the Modality list's selection; a choice that has a suite is ignored), `NewSuiteModalityPrompt` (placeholder: "Every modality has a suite" when none is free), `NewSuiteName`, `SelectedSuite` (notifies `HasSuite`); private `_allRows` |
| `SuiteListViewModel.SummaryText` | - | string | "N suites · M drafts" counted over all rows, ignoring filters |
| `SuiteListViewModel.SelectGroup` | `group` (string?) | void ([RelayCommand]) | Sets `SelectedGroup`; null or empty means All |
| `OnSelectedGroupChanged` | `value` (string?) | void | Re-applies the filter |
| `SuiteListViewModel.ClearFilter` | - | void ([RelayCommand]) | Empties `FilterText` and sets `SelectedGroup` null |
| `RebuildModalityFilters` | - | void | Rebuilds the buttons: All plus every `ModalityGroup.All` entry with its row count; marks the active one |
| `MarkActiveFilter` | - | void | Sets `IsActive` on each button whose group equals `SelectedGroup` |
| `CanCreateSuite` | - | bool | True when the chosen modality has no suite yet |
| `CreateSuite` | - | void ([RelayCommand]) | Does nothing without a chosen modality. Name defaults to "{modality} annual survey". Calls `SuiteManager.CreateSuite(modality, name, null)` inside `Try` (administrator check inside the manager); on success clears the name, reloads, selects the new suite and sets `Message` |
| `IsNoSuitesVisible` / `IsNoMatchVisible` | - | bool | Empty-state flags: no suites at all; suites exist but the filter hides all |
| `SelectedVersion` / `CompareWith` / `Diff` | get/set | typed row / `SuiteDiffViewModel?` | Typed mirrors of the base `SelectedRow`, `CompareWithRow`, `DiffContent` |
| `VersionsTitle`, `ActionTitle` | - | string | "Suite Versions", "Test Suites" |
| `HasSuite` / `HasOwner` | - | bool | True when a suite is selected |
| `Reload` | - | void (override) | Remembers selected suite and version ids; rebuilds `Suites`, builds a `SuiteListRow` per suite (two queries: latest published, draft), rebuilds filters, the New Suite modality choices (every modality, the free ones pickable; selects the first free one), raises `CanCreateSuite`, `NewSuiteModalityPrompt`, `NewSuiteChoice`, `SummaryText`, applies the filter, reselects the old suite (else the first), reloads versions and reselects the old version (else the first) |
| `OnSelectedSuiteChanged` | `value` (TestSuite?) | void | Loads the versions, selects the first, clears `CompareWith`, syncs the selected row |
| `OnFilterTextChanged` | `value` (string) | void | Re-applies the filter |
| `OnSelectedSuiteRowChanged` | `value` (SuiteListRow?) | void | Selects the row's suite when it differs from the current one |
| `ApplyFilter` | - | void | Splits `FilterText` into words; refills `FilteredSuites` with rows matching the selected modality group and containing every word (case-insensitive) in name or modality; raises empty-state flags; syncs the selected row |
| `SyncSelectedRow` | - | void | Points `SelectedSuiteRow` at the filtered row of the selected suite, else null |
| `OnSelectedRowReplaced` / `OnCompareWithRowReplaced` / `OnDiffContentReplaced` | `value` | void (overrides) | Raise change notices for `SelectedVersion`, `CompareWith`, `Diff` |
| `LoadVersions` | - | void | Clears `Versions` and `Rows`; fills both from `SuiteManager.GetVersions(SelectedSuite.Id)` (newest first, drafts first) |
| `ReplaceDraftQuestion` / `RetireQuestion` | `row` (IVersionRow) | string | Confirmation texts for replacing a draft and retiring a version |
| `OwnerHasDraft` | - | bool | `SuiteManager.GetDraft(suite.Id)` is not null for the selected suite |
| `CreateDraftFrom` | `row`, `replaceExisting` | void | `SuiteManager.CreateDraft(SelectedSuite.Id, row version id, replaceExisting)` |
| `DeleteDraftVersion` | `row` | void | `SuiteManager.DeleteDraft(row version id)` |
| `RetireVersion` | `row` | void | `SuiteManager.Retire(row version id)` |
| `BuildExport` | `row` | VersionExport | Runs on a pool thread: `SuiteManager.ExportVersionFile` (JSON or ZIP with step pictures); file name "{modality} {suite} {label}.olympus-suite.json/zip" with spaces replaced by dashes; notice when pictures are missing |
| `BuildDiff` | `older`, `newer` (IVersionRow) | object | Builds a `SuiteDiffViewModel` from the two versions' definitions (`SuiteDefinition.FromJson`) |
| `ImportAsync` | - | Task ([RelayCommand]) | Asks for a file via `PickOpenPath`, reads bytes (IOException or UnauthorizedAccessException gives a message), parses with `SuiteJson.ReadFile` (errors listed, nothing imported), looks up the suite and its draft inside `Attempt`, asks before replacing an existing draft, stores step pictures first (`SuiteManager.StoreImportedImages`), then `SuiteManager.ImportDraft(read, "Imported from <file>", replace)`; on success sets `Message` and reloads |

### SuitePageScope.cs

`ViewModels/Designer/SuitePageScope.cs` · 43 lines

The base (non-layer) implementation of `IPageScope` for the input pages: reads and writes the pages of a `SuiteDefinition` directly. Used by the Input Pages card on the open draft. Writes require an administrator and call a change callback (the draft's edited flag).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SuitePageScope` (class) | `definition` (SuiteDefinition), `changed` (Action?) | - | Page scope over the draft definition |
| `SuitePageScope.ctor` | as above | - | Stores both |
| `IsLayer` | - | bool | Always false |
| `Pages` | - | IReadOnlyList<ScopedPage> | New list of every page tagged `PageOrigin.Base` (allocated per read) |
| `BasePage` | `id` (string) | SuitePage? | Page with that id (ordinal match), or null |
| `TestIds` | - | IReadOnlyList<string> | Ids of the definition's tests (new list per read) |
| `Write` | `pageId` (string), `edited` (SuitePage?) | void | `ClientAccess.EnsureAdministrator` (throws UnauthorizedAccessException for non-admins); replaces the page with the id, appends when new, removes when `edited` is null; then invokes `changed` |

### SuiteSampleResults.cs

`ViewModels/Designer/SuiteSampleResults.cs` · 64 lines

Works out a sample result for every test of a suite draft (redesign C1: the chips of the outline). Declares the record `SampleResult` and the static `SuiteSampleResults`. Nothing is saved: it fills one throwaway trial testing dialog.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SampleResult` (record) | `Text`, `Status` (string) | - | The result text the testing dialog shows and its status (Pass, Fail, Recorded...) |
| `Compute` | `definition` (SuiteDefinition), `modality` (string?) | IReadOnlyDictionary<string, SampleResult> (static) | Resolves the base suite, fills the page demonstration values (`PageDemoData`) and each test's inputs (nominal value else 1; a checklist item passes; open readings use 3), builds a trial `TestSessionEditorViewModel` (unregistered from the crash handler) and reads each test card's `ResultText` and `Status`. May throw on a suite the engine cannot work out; the caller uses `Attempt` |

### SuiteScreen.cs

`ViewModels/Designer/SuiteScreen.cs` · 15 lines

Enum of the full-page steps of the Test Suites page.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SuiteScreen` (enum) | - | - | Members: SuiteList, Versions, Outline, EditTest, Scope, Preview, InputPages, Problems, Publish |

### SuiteSeedBannerViewModel.cs

`ViewModels/Designer/SuiteSeedBannerViewModel.cs` · 66 lines

The test-suite upgrade banner shown on Home and in Admin. It reads `SuiteSeeder` (state, last error stored in AppSettings, fallback modalities) and shows a message when the seed failed, is postponed because the backup failed, when the practice defaults failed or were postponed (`PracticeDefaults`), or when a local protocol file was replaced by the built-in one. Try Again (administrators only) re-runs the seed through an injectable delegate.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SuiteSeedBannerViewModel` (class) | `tryAgain` (Func<DateTime, SeedResult>?) | - | Banner view model |
| `SuiteSeedBannerViewModel.ctor` | `tryAgain` - the seed re-run; null uses `SuiteSeeder.TryAgain` | - | Stores the delegate and calls `Refresh()` |
| State properties | - | - | Observable `Message`, `IsVisible`, `CanTryAgain` |
| `Refresh` | - | void | Builds up to three lines (postponed-backup reason or last seed error; practice defaults postponed reason or last error; fallback modalities), joins them into `Message`, sets `IsVisible` when there is a line, and `CanTryAgain` when visible, a postponed reason or error (seed or practice defaults) exists and `HomeViewModel.CanOpenAdmin` |
| `TryAgain` | - | void ([RelayCommand], CanExecute = `CanTryAgain`) | Runs the delegate with `DateTime.Now`; IOException or UnauthorizedAccessException put the exception message in `Message` and stay visible; otherwise calls `Refresh()` |
| `OnCanTryAgainChanged` | `value` (bool) | void | Notifies `TryAgainCommand.CanExecuteChanged` |

### TestEditorViewModel.cs

`ViewModels/Designer/TestEditorViewModel.cs` · 660 lines

The test form of the designer: edits one `SuiteTest` in place (identity, kind, inputs grid, formula, limits, condition, applies, for-each, reference text, walkthrough) and shows a live preview, a Problems strip and a walkthrough preview. Used for a draft's test, an override-layer test (with a base test to compare) and a library test. It is `IDisposable`: the owner disposes it when replacing it so timers and picture reads stop. Every edit calls the owner's `changed` action, then debounces the Problems refresh and preview rebuild (300 ms) through an `IDraftTimer` from the context, or a separate preview timer, or immediately when none is given. Reads Units through `UnitSource` or the live preview; counts stored results via `TestManager.CountStoredResults`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `WalkthroughPreviewUnit` (record) | `Make`, `Model`, `Label` (string) | - | A unit choice of the preview picker; `NoUnit` static; `ToString` gives the label |
| `TestEditorContext` (class) | - | - | Init-only context: `Definition`, `Modality`, `IsPublished` (Func<SuiteTest,bool>), `Published` (the suite's published versions, oldest first, for the owned page editor), `CountResults`, `ProblemsTimer` (IDraftTimer?), `ImageStore`, `UnitSource`, `DialogProvider` |
| `TestEditorViewModel` (class) | - | - | The form (see overview) |
| `TestEditorViewModel.ctor` | `test` (SuiteTest), `changed` (Action), `baseTest` (SuiteTest?), `context` (TestEditorContext?), `previewTimer` (IDraftTimer?) | - | Builds input rows, `QuickFillInput`, the `LivePreviewViewModel`, ensures `test.Walkthrough` exists, builds `WalkthroughEditorViewModel` (lazy make/model suggestions), the lazy preview-unit list, the first walkthrough preview, subscribes the Problems tick or the preview tick, and runs `RefreshProblems()` |
| `IsDisposed` | - | bool (internal) | Disposed flag for tests |
| `Dispose` | - | void | Once: stops and unsubscribes the timers, releases preview and step pictures, disposes the owned page's editor |
| `PoolReads` | - | Task (internal) | All picture reads started by the preview and steps |
| Walkthrough state | - | - | `Walkthrough`, `WalkthroughPreview`, `PreviewUnits`, observable `SelectedPreviewUnit`, `FitToTabletWidth` (notifies `PreviewWidth`), `PreviewWidth` (768 or NaN), const `TabletWidth` |
| `OnSelectedPreviewUnitChanged` | `value` | void | Rebuilds the walkthrough preview |
| `WalkthroughEdited` | - | void | Sets `LastEditedField = "Walkthrough"`; `Edited()` |
| `RebuildWalkthroughPreview` | - | void | Skipped when disposed; builds a `WalkthroughEntryViewModel.ForPreview` for the chosen unit and the draft constants, releases the old one, raises `WalkthroughPreview`, starts image loading (fire and forget) and tracks the pool read |
| `UnitCatalog` | - | IReadOnlyList<Units> | Cached once: from `UnitSource`, else from the live preview's unit choices |
| `KnownMakeModels` | - | IEnumerable<(Make, Model)> | Makes/models of catalog units plus override layers' make/model |
| `MakesOfUnits` | - | IReadOnlyList<string> | Distinct sorted makes |
| `ModelsOfUnits` | `make` (string) | IReadOnlyList<string> | Distinct sorted models of that make |
| `BuildPreviewUnits` | - | IReadOnlyList<WalkthroughPreviewUnit> | "No unit" plus one entry per distinct make/model label, sorted |
| `LazyList<T>` (private class) | `load` (Func<IReadOnlyList<T>>) | - | Read-only list whose items are computed on first read |
| `LastEditedField` | - | string? | Property name of the last edit (undo coalescing key) |
| `Preview`, `Problems`, `HasProblems` | - | - | Live preview view model; the test's problems; non-empty flag |
| `RefreshProblems` / `FillProblems` (private) | - | void | Re-entry guarded; takes `DraftProblems` (the draft's list) or, with only a definition, `SuiteValidator.Validate` over it; refills `Problems` with this test's (errors, warnings, then others); raises `HasProblems` |
| `OnProblemsTick` | - | void | Stops the timer; unless disposed, refreshes problems, the walkthrough preview and the live preview |
| `OnPreviewTick` | - | void | Stops own timer; unless disposed, rebuilds the walkthrough preview and refreshes the live preview |
| `InputEdited` | - | void | Clears the remove message, `LastEditedField = "Inputs"`, `Edited()` |
| `ShowBase` | - | bool | A base test exists |
| `Edited` | - | void (private) | Raises all properties, refreshes the command states, calls `changed`, starts the Problems timer (or refreshes problems now and both previews now or via the preview timer; the live preview waits for the pause too, D129), refreshes the live preview |
| `Set<T>` | `current`, `value`, `apply`, `field` | void (private) | If changed: applies, records `LastEditedField`, `Edited()` |
| `Limits` | - | SuiteLimits | The test's limits, created on demand |
| `Blank` | `v` (string?) | string? | Null for blank text |
| Text properties | - | - | `Name`, `Section`, `Reference`, `Criteria`, `Formula`, `ResultUnit`, `Decimals`, `LimitMin`, `LimitMax`, `LimitPass`, `Condition`; blank text stored as null; all go through `Set` |
| `KindChoices` | - | IReadOnlyList<string> | "Numeric", "Informational", "Checklist" |
| `Kind` (get/set) | string | string | Displays the stored lower-case kind capitalised; the setter accepts only the three kinds, ignores unchanged, clears limits for Informational, sets `LastEditedField`, `Edited()` |
| `IsNumeric`, `IsInformational`, `HasLimits` | - | bool | Kind flags for the layout (limits only for a numeric test) |
| `ConditionProblem` | - | string | First validation error of the Condition formula, or empty; checked again only when the text or context changed (`FirstProblem`) |
| `ConditionContext`, `AppliesContext`, `FormulaContext`, `LimitContext`, `LimitPassContext` | - | ValidationContext | Contexts per formula part from `ContextFor` (TestEditorViewModel.Contexts.cs), the same instance while the structural key holds |
| `BuildContext` (private) | `part` (FormulaPart) | ValidationContext | Collects test ids with checklist flags, input reading rules, input ids, constants, unit attributes of the modality, page context, for-each kind and component/hybrid attributes |
| `FormulaSymbols` / `BuildSymbols` (private) | - | IFormulaSymbols | `CachedSymbols()` / a new `SuiteTestSymbols` over inputs, constants and pages |
| `GuideSections` | - | IReadOnlyList of GuideSection | the formula guide parsed into titled sections (`FormulaGuideSections.Parse`), shared by all editors |
| Quick fill state | - | - | Observable `QuickFillPercent` (text, default "5"), `QuickFillInput` |
| `CanQuickFill`, `TryQuickFillPercent` | - / `percent` (out double) | bool | Input exists in the grid and percent parses (invariant, > 0, finite) |
| `QuickFill` | - | void ([RelayCommand]) | Writes `Limits.Min = -f times {input.target}`, `Limits.Max = f times {input.target}` (f = percent/100, "R" invariant), clears Pass, `Edited()` |
| `ExpandFormula` | `which` (string?) | void ([RelayCommand]) | Opens the Edit Formula dialog if the context supplies a dialog manager |
| `OpenFormulaDialog` | `dialog` (DialogManager), `which` (string?) | void (internal) | Selects label, text, validation context and apply action for Condition, Applies, Formula, LimitMin, LimitMax, LimitPass (unknown does nothing) and shows a dismissible `FormulaDialogViewModel` |
| Base comparison | - | - | `BaseFormula`, `BaseLimitMin/Max/Pass`, `BaseName`, `BaseResultUnit`, `BaseDecimals` (empty or 0 without a base); `IsNameChanged`, `IsResultUnitChanged`, `IsDecimalsChanged`, `IsFormulaChanged`, `IsLimitsChanged`, `IsChanged` (true only with a base and a difference) |
| `AddInput` | - | void ([RelayCommand]) | Adds an input with the first free id `inputN` and label "Input N", selects its row, sets the quick-fill input, `InputEdited()` |
| `RemoveInputMessage` | observable string | - | Why the last remove was refused |
| `FormulaFields` | - | IEnumerable<(Label, Text)> | The formula, the three limits, Condition and Applies when, each with the label a refusal names it by |
| `RemoveInputBlocker` | `row` | string? | Message naming the first formula field that reads the input, else null |
| `RemoveInput` | `row` (InputRowViewModel?) | void ([RelayCommand]) | Removes the row (or the selected input) unless blocked; updates selection and quick-fill input; `InputEdited()` |

### TestEditorViewModel.Code.cs

`ViewModels/Designer/TestEditorViewModel.Code.cs` · 14 lines

Partial of the test form holding its part of the Code view of Tests and Outline (redesign C1, stage 3).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `CodeEditable` | - | bool | False for a checklist or informational test: the Code view offers no result and limit boxes for it |
| `CodeMinText`, `CodeMaxText` | - | string | "pass when result >=" or ">" (exclusive); "pass when result <=" or "<" (exclusive) |

### TestEditorViewModel.Contexts.cs

`ViewModels/Designer/TestEditorViewModel.Contexts.cs` · 82 lines

The test form's formula contexts and symbols, cached behind a structural key (WP-22a, A23-06). Every edit still raises every property; a formula editor handed the same context instance does not check its formula again.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ContextFor` (private) | `part` (FormulaPart) | ValidationContext | The cached context of the part; the cache is dropped when `ContextKey` changes, then `BuildContext` builds it. |
| `ContextKey` (private) | - | string | Test id, checklist flag, for-each kind, modality, input ids and readings rules, and `PageEditorViewModel.Signature` of the draft (constants, tests, pages). |
| `CachedSymbols` (private) | - | IFormulaSymbols | The cached `SuiteTestSymbols` while input ids/symbols/targets, constant ids/symbols/values and page item symbols are unchanged; else `BuildSymbols`. |
| `FirstProblem` (private static) | `text` (string?), `context` (ValidationContext), `memo` (ref) | string | First error of a yes or no formula ("code message"), validated again only when the text or context instance changed. |

### TestEditorViewModel.ForEach.cs

`ViewModels/Designer/TestEditorViewModel.ForEach.cs` · 65 lines

Partial of the test form holding the "For each" picker (repeat a test once per fitted component: detector, transducer, collimator). Declares the `ForEachOption` record.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ForEachOption` (record) | `Kind` (string?), `Label` (string) | - | One picker choice; Kind null is None |
| `ForEachOption.None` | - | ForEachOption | The shared "None" choice |
| `ForEachOption.ToString` | - | string | The label |
| `TestEditorViewModel.ForEachOptions` | - | IReadOnlyList<ForEachOption> | Cached by modality and for-each kind: None, the kinds `ForEachExpander.KindsFor(modality)` offers (labelled by `ForEachKinds.EachLabel`), and the test's current kind marked "(not for this modality)" if not offered |
| `HasForEachOptions` | - | bool | True when more than None exists |
| `SelectedForEach` (get) | - | ForEachOption | The option matching `Test.ForEach`, else None |
| `SelectedForEach` (set) | `value` (ForEachOption) | void | If different from the current kind: writes `Test.ForEach`, sets `LastEditedField = "ForEach"` and calls `Edited()` |

### TestEditorViewModel.Id.cs

`ViewModels/Designer/TestEditorViewModel.Id.cs` · 151 lines

Partial of the test form holding the test id: the id box of a never-published test and Rename… of a published one. The id box updates on every keystroke, so the pages the test owns (base pages and override-layer AddPage pages) are taken once, by reference, at the first change and moved to each new id; an id another test has now or as a previous id is refused, so a half-typed id never captures another test's pages (A23-03). Add Input Page, Remove Input Page and Rename… clear the set so it is taken again; the form itself is rebuilt on selecting another test, Undo, Redo, discard and reload, and Undo restores page ownership with the snapshot.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Id` | get/set string | string | Get: the refused text while one is held, else `Test.Id`. Set (ignored when locked): an id `DuplicateIdProblem` refuses is kept as the box text with `IdError` set, and nothing else changes; otherwise clears `IdError`, takes the owned-page set if not yet taken, moves each of those pages still owned by the old id to the new id, writes `Test.Id`, `LastEditedField = "Id"`, `Edited()` |
| `IdError` | - | string (observable) | Why the typed id was refused; empty when the box shows the test's id. Shown under the Test id box (`IdErrorText` in `TestIdentityPanel`) |
| `IsIdLocked` / `IsIdEditable` | - | bool | Locked when `context.IsPublished(Test)`; editable otherwise |
| Rename state | - | - | Observable `IsRenaming`, `NewId`, `RenameError`, `RenameCountText`; `CanRename` (= `IsIdLocked`) |
| `Rename` | - | void ([RelayCommand]) | For a published test: counts stored results/units of the id set (`ResolvedSuite.IdSet`, `CountResults` or `TestManager.CountStoredResults`), fills the count text and opens the panel |
| `ApplyRename` | - | void ([RelayCommand]) | Validates the new id; on success appends the old id to `PreviousIds`, sets `Test.Id`, repoints the pages owned by the old id (`PagesOwnedBy`), clears the id box's owned-page set, closes the panel, `LastEditedField = null`, `Edited()` |
| `CancelRename` | - | void ([RelayCommand]) | Closes the panel and clears the error |
| `RenameProblem` | `id` (string) | string | Empty text, pattern `^[a-z][A-Za-z0-9]*$` and 40 characters, same as the current id, `DuplicateIdProblem`, or one of this test's previous ids; else empty |
| `PagesOwnedBy` (private) | `id` (string) | List<SuitePage> | Base pages and override AddPage pages whose `Test` is `id` (case-insensitive); empty without a definition |
| `DuplicateIdProblem` (private) | `id` (string) | string | "already used by another test" or "a previous id of 'x'" for an id another test has now or had (case-insensitive); empty for a free or empty id |

### TestEditorViewModel.PagePicker.cs

`ViewModels/Designer/TestEditorViewModel.PagePicker.cs` · 13 lines

Partial of the test form holding the input page docked under the formula (redesign C1, stage 2).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PagePicker` | - | PagePickerViewModel? | Built on first use over the context's definition and this test; null for a form without the suite (a library test) |

### TestEditorViewModel.Pages.cs

`ViewModels/Designer/TestEditorViewModel.Pages.cs` · 100 lines

Partial of the test form holding the Applies when formula and the input-page panel of the test (owned page, shared pages it reads).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `AppliesWhen` | get/set string | string | The `Test.Applies` formula (blank stored as null) via `Set` |
| `AppliesProblem` | - | string | First validation error of Applies when ("code message") using `AppliesContext`, or empty; checked again only when the text or context changed |
| `OwnedPage` | - | PageEditorViewModel? | Finds the page whose `Test` equals this test's id (`PageGuard.OwnedBy`); creates its editor once per page id and caches it; clears the cache when there is none |
| `HasAnyPages` | - | bool | Owned page exists or shared pages are read |
| `CreatePageEditor` | `page` (SuitePage) | PageEditorViewModel | Builds the page editor with `Edited` as the change callback, the definition and modality of the test editor's context and a Problems timer from `SuiteDraftViewModel.ValidationTimerFactory` |
| `SharedPagesRead` | - | IReadOnlyList<SuitePage> | Ownerless pages whose `{data.<id>.` appears in Formula, When, Applies or the limit texts |
| `EditSharedPageRequested` | event Action<string> | - | Raised with a shared page id |
| `AddInputPage` | - | void ([RelayCommand], CanExecute `CanAddInputPage`) | Adds a page `pageN` (first free id, case-insensitive) named "<test name> page" owned by this test; clears the id box's owned-page set; sets `LastEditedField`; `Edited()` |
| `CanAddInputPage` | - | bool | Definition present and no owned page |
| `RemoveOwnedPage` | - | void ([RelayCommand], CanExecute `CanRemoveOwnedPage`) | Removes all pages owned by this test; clears the id box's owned-page set; `Edited()` |
| `CanRemoveOwnedPage` | - | bool | An owned page exists |
| `EditSharedPage` | `pageId` (string?) | void ([RelayCommand]) | Raises `EditSharedPageRequested` for a non-empty id |

### TestSuitesViewModel.cs

`ViewModels/Designer/TestSuitesViewModel.cs` · 627 lines

The Test Suites page view model (administrators only): hosts the suite list, releases tab, test library, the open draft editor (`SuiteDraftViewModel`), the override-layer editor (`ScopeViewModel`), the input pages card and the publish screen. It owns the draft's lifetime: saves it when leaving the page, on selecting another version and on exit (`FlushOpenDraft`, which uses a static weak reference to the open page), and keeps a recovery copy in the app folder's Recovery directory when a save is refused. Reacts to list, draft, scope and library property changes to keep the active editor, home, preview and breadcrumbs current.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TestSuitesViewModel` (class) | - | - | The page (see overview) |
| `TestSuitesViewModel.ctor` | - | - | Creates the dialog manager and registers dialog views, builds `List`, `Releases`, `Library`, hooks events, registers the static open-page reference, loads the draft and the preview |
| State properties | - | - | Observable `Dialog`, `List`, `Releases`, `Draft`, `Scope`, `Screen`, `PreviousScreen`, `PageTab`, `EditSource`, `Breadcrumbs`, `EditingLayerName`, `Publishing`, `PendingEdits`; read-only `IsSuitesTab`, `IsLibraryEdit`, `ShowSuiteLinks`, `Is<Screen>Screen` flags, `HasDraft`, `ActiveEditor`, `Library`, `PatternDialog`, `LeaveDialog`, `LeaveNotice`, settable `LeaveChooser` |
| `InputPages` (get/set) | `value` (InputPagesCardViewModel?) | InputPagesCardViewModel? | Private setter swaps the `OpenTestRequested` subscription |
| `FocusInputPagePanelRequested` | event Action | - | Asks the view to focus the input page panel |
| `RebuildInputPages` | `draft` (SuiteDraftViewModel?) | void | Stops the old card; builds the card (with `ValidationTimerFactory` timers and the draft's `CurrentProblems`) over a `SuitePageScope` whose writes mark the draft edited (with the draft's modality from `ModalityOf`), wires Back and Problems commands; null clears it |
| `RehookEditors` / `Swap` | - / `hooked`, `next` | void | Moves the `EditSharedPageRequested` subscription to the current draft and scope editors |
| `OnEditSharedPageRequested` | `pageId` (string) | async void | Opens Input Pages through the leave check and selects the page |
| `OnOwnedPageOpened` | `testId` (string) | async void | Opens the owning test and asks the view to focus the page panel |
| `OnEditingLayerNameChanged`, `OnEditSourceChanged`, `OnScreenChanged` | `value` | void | Refresh breadcrumbs (and `ActiveEditor`, or the preview when back on the list); a screen change also sets the draft's `ShowsSamples` (true on Tests and Outline) |
| `OnScopeChanging`, `OnScopeChanged`, `OnDraftChanging` | old/new | void | Move PropertyChanged subscriptions (the replaced scope is disposed); raise `ActiveEditor` |
| `OnEditorSourceChanged`, `OnDraftPropertyChanged`, `OnLibraryPropertyChanged` | `sender`, `e` | void | On "Editor" change raise `ActiveEditor` and rehook; on CanUndo/HasUnsavedChanges refresh pending (cheap: `HasEditsSinceBaseline`) |
| `Dispose` | - | void | Unhooks, flushes the draft (a refused save keeps a recovery copy and notifies), disposes the library and the scope, stops the draft and the Input Pages card, clears the static reference |
| `FlushOpenDraft` | - | bool (public static) | Flushes the open page's draft and library; never throws; true when nothing was left unsaved |
| `ReportUnsavedEdits` | `draft`, `notify` (bool) | void | Writes the recovery copy, builds `LeaveNotice`, logs it and optionally raises a user notice |
| `WriteRecoveryCopy` | `draft` | string | Writes `Recovery/suite-draft-<id>-<timestamp>.json` with the draft's JSON under `GlobalConfig.appFolder`; returns the path |
| `OnDraftChanged` | `value` | void | Refreshes library draft state, `ActiveEditor`, preview, the toolbar selection and the Graph and Code views; if the draft vanished on a draft screen goes to Versions; refreshes pending |
| `OnListChanged` | `sender`, `e` | void | Selected version change calls `LoadDraft`; selected suite updates the subject name; refreshes breadcrumbs and preview |
| `LoadDraft` | - | void | Closes a draft that was deleted; flushes the open draft before switching (a refused save restores the selection); for a draft row builds `SuiteDraftViewModel` from the version, its based-on version and the history, wires `DefinitionReplaced` to rebuild scope and input pages |
| `IsOpenDraft` | `versionId` | bool | Version still exists and is a draft; a SqliteException counts as open |
| `NewScope` | `draft` | ScopeViewModel | Layer editor on the draft definition, its caches keyed by `draft.EditCount`; editable when no user or an administrator; supplies make/model choices and the reference model editor |
| `OpenReferenceModelEditor` | `modality`, `saved` (Action) | void | Shows the Resources reference model editor dialog; calls `saved` after it saves |
| `CloseDraft` | - | void | Stops the draft, clears draft, scope and input pages |
| `ConfirmAsync` | `text`, `confirmLabel` | Task<bool> | Confirmation dialog with a primary and a cancel button |
| `SuggestFromPattern` | - | void ([RelayCommand]) | Opens `NewTestPatternViewModel` with the sections and ids of the draft |
| `AddSuggestedTest` | `draft`, `test` | void (public) | Inserts the test after the selected test of the same section, else after the section's last, else at the end; selects it; marks the draft changed |
| `SaveSelectedToLibrary` | - | void ([RelayCommand]) | Copies the selected test into the library; shows `Library.Notice` as the list message |
| `ModalityOf` | `draft` | string? | Reads the draft's version and suite modality; null on SqliteException |

### TestSuitesViewModel.Navigation.cs

`ViewModels/Designer/TestSuitesViewModel.Navigation.cs` · 481 lines

Partial of the Test Suites page: screens, breadcrumbs, the leave check (Save / Discard / Stay), publishing, and all navigation commands.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `IsEditingScreen` | `screen` | bool | Outline, EditTest, Scope or InputPages |
| `NeedsDraft` | `screen` | bool | Screens that need an open draft |
| `ScreenTitle` | `screen` | string | Screen's display title ("Test Suites" for the list) |
| `ComputePending` | `exact` (bool, false) | bool | True on an editing screen with unsaved explicit edits: library `HasPendingEdits`; draft `HasPendingEdits` (JSON compare) when `exact` (the leave check), else `HasEditsSinceBaseline` |
| `RefreshPending` | - | void | Sets `PendingEdits` |
| `RefreshBreadcrumbs` | - | void | Rebuilds the trail by screen, edit source and layer name; the last crumb has no target |
| `AskLeaveAsync` | - | Task<LeaveChoice> | Uses `LeaveChooser` if set, else shows a `LeaveScreenViewModel` dialog; dismiss gives Stay |
| `SaveActive` | - | bool | Library save, or draft flush plus new edit baseline |
| `DiscardActive` | - | bool | Library discard or `Draft.DiscardToBaseline()` |
| `RequestScreenAsync` | `target`, `enter` (Func<bool>?), `pageTab` (int?), `library` (bool) | Task<bool> | `Draft.EnsureValidated()`; leave check when pending (exact compare); finishes a published Publish screen; refuses screens that need a draft when none is open (unless library, or an `enter` step is given: it runs first, may open the draft, and the draft is checked again after it, with a `List.Message` when none is open); runs `enter`; applies the screen and optional tab |
| `ApplyScreen` | `target` | void | `Draft.EnsureValidated()` (the next screen reads fresh problems); resets edit source and layer name unless EditTest/Preview; sets `Screen`; refreshes problems; takes the edit baseline on editing screens; refreshes breadcrumbs and pending |
| `ActiveSave` | - | void ([RelayCommand]) | `SaveActive()` |
| `ShowScreenAsync` | `screen` | Task ([RelayCommand]) | Publish goes to `PublishAsync`; Versions needs a selected suite; Preview records the previous screen; EditTest opens the selected test; others go through the leave check |
| `OpenSuiteAsync` | - | Task ([RelayCommand]) | Open Suite: always lands in the suite's draft on Tests and Outline, selecting the draft version; a suite without a draft gets one first through `StartDraftAsync`; refuses when the suite list did not load |
| `StartDraftAsync` | `suite` (TestSuite) | Task<bool> (private) | Makes the draft by `SuiteManager.CreateDraft` from the newest published version, else the newest retired one, else empty; remembers it was made on opening (the draft chip says so); on failure sets `List.Message` and returns false |
| `BackToSuiteAsync`, `BackToListAsync`, `BackToLibraryAsync` | - | Task ([RelayCommand]) | Tests and Outline, SuiteList, SuiteList on tab 2 through the leave check |
| `GoBackText` | - | string | "Back To " plus `BackTargetName` |
| `BackTargetName` | `screen` (SuiteScreen?), `library` (bool) | string (internal static) | "Test Library", "Suites" or the screen title (so "Tests and Outline") |
| `GoBackAsync` | - | Task ([RelayCommand]) | Library edit goes back to the library tab, else to `PreviousScreen` (or Outline/SuiteList) |
| `NavigateToCrumbAsync` | `crumb` (BreadcrumbItem) | Task ([RelayCommand]) | PageTab crumb goes to the library tab, else `ShowScreenAsync(target)` |
| `OpenTestAsync` | `test` (SuiteTest) | Task ([RelayCommand]) | Opens the test on Edit Test (found again by id after a Discard), sets edit source and previous screen |
| `MoveTestAsync` | `delta` (int) | Task | Opens the neighbouring test in outline order |
| `PreviousTestAsync`, `NextTestAsync` | - | Task ([RelayCommand]) | `MoveTestAsync(-1/+1)` |
| `PreviewThisTestAsync` | - | Task ([RelayCommand]) | Opens Preview from Edit Test with previous screen EditTest |
| `EditLayerTestAsync` | - | Task ([RelayCommand]) | Selects the layer and test in the scope editor, sets edit source Layer, layer name and previous screen Scope, and opens Edit Test |
| `EditLibraryTestAsync` | `entry` (LibraryEntry) | Task ([RelayCommand]) | Selects the library entry and opens Edit Test on tab 2 with edit source Library |
| `PublishAsync` | - | Task ([RelayCommand]) | Through the leave check: flushes the draft, `EnsureValidated` (never publishes on stale problems) and creates a `PublishSuiteViewModel` (a `SuiteLifecycleException` message goes to `List.Message`) |
| `OnPublishClosed` | `published` (bool) | void | Published: `FinishPublish`; else clears `Publishing` and returns to Tests and Outline or the list |
| `FinishPublish` | - | void | Sets the "Published as version n" message, closes the draft, reloads the list and releases, shows the list |

### TestSuitesViewModel.Preview.cs

`ViewModels/Designer/TestSuitesViewModel.Preview.cs` · 199 lines

Partial of the Test Suites page: the preview pane beside the suite list (title, subtitle, test and group counts, pages, scope, releases using it, problems and outline) and the tooltip of Open Suite.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SuitePreviewOutlineRow` (record) | `Text` (string), `IsGroup` (bool) | - | One outline line; `IsTest` is the negation |
| `ShowsPreview`, `TabsColumnSpan`, `ShowsBreadcrumbBar` | - | bool / int | Layout flags from tab and screen |
| Preview state | - | - | Observable `HasPreview` (notifies `HasNoPreview`), `PreviewTitle`, `PreviewSubtitle`, `PreviewIsDraft` (notifies `PreviewIsNotDraft` and `OpenSuiteTip`), `OpenSuiteTip` (what Open Suite does to this suite: open its draft, or make one from the latest version), `PreviewTestCount`, `PreviewGroupCount`, `PreviewTestsText`, `PreviewPageCount`, `PreviewScopeText`, `PreviewUsedByText` (notifies `PreviewHasUsedBy`), `PreviewHasProblems`, `PreviewProblemsTitle`, `PreviewProblemsSummary`, `PreviewFirstProblem`; collection `PreviewOutline` |
| `OutlineGroups` | `tests` (IEnumerable<SuiteTest>) | List<(Name, Tests)> (internal static) | Groups tests by section in order of first appearance; blank section is "General" |
| `Plural` | `n`, `one`, `many` | string | "n noun" |
| `RefreshPreview` | `usedBy` (bool) | void | `EnsureValidated` on the live draft, then rebuilds the pane for the selected suite: live draft definition when open, else the stored draft or latest published (JSON parse errors logged); fills text, counts, outline and problems (from the live draft); re-reads the releases count when `usedBy` |
| `ReadUsedBy` | - | string | Counts non-retired releases whose items include any version of the suite (`ReleaseManager.GetReleases`, `GetItems` per release); empty on SqliteException (logged) |
| `PreviewUnreadable` | `e` (Exception) | void (static) | Logs a warning |

### TestSuitesViewModel.Problems.cs

`ViewModels/Designer/TestSuitesViewModel.Problems.cs` · 88 lines

Partial of the Test Suites page for the Problems screen: errors and warnings of the open draft with a Go To Fix action.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ProblemRow` (record) | `Problem` (SuiteProblem), `Where` (string), `WhereIcon` (LucideIconKind) | - | A row; `Code`, `Message` forward; `LayerText` is "Layer: x" for a non-base scope |
| State | - | - | Observable `ProblemErrors`, `ProblemWarnings`; `HasProblemErrors`, `HasProblemWarnings`, `HasNoProblems` |
| `OnProblemErrorsChanged`, `OnProblemWarningsChanged` | `value` | void | Raise the has-flags |
| `RefreshProblems` | - | void | No draft: empty lists. Else `draft.Revalidate()` then splits rows into errors and warnings |
| `ToRow` | `problem`, `definition` | ProblemRow (static) | Place is the test name, "Input pages" or "The suite" with its icon |
| `GoToProblemAsync` | `row` (ProblemRow) | Task ([RelayCommand]) | Opens the test, the Input Pages screen or the Outline screen according to the problem |

### TestSuitesViewModel.Toolbar.cs

`ViewModels/Designer/TestSuitesViewModel.Toolbar.cs` · 68 lines

Partial of the Test Suites page for the suite toolbar: when it shows, the Preview switch, and the actions that change the selected test.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ShowsSuiteToolbar` | - | bool | A draft screen other than Publish is shown, not a library test, on the Suites tab or Edit Test: the toolbar takes the breadcrumb's place |
| `IsPreviewPaneOpen` | - | bool (observable) | The Preview switch: the physicist's preview of the selected test pushes in beside the editor; view state only |
| `ShowsPreviewSwitch` | - | bool | Tests and Outline in the Editor view |
| `CanSaveSelectedToLibrary` | - | bool | A test is selected and no layer test is on screen |
| `OnOutlineAsync` (private) | `action` (Action<SuiteDraftViewModel>) | Task | Goes to Tests and Outline through the leave check first (Stay cancels the action), then runs it |
| `AddBlankTestAsync` | - | Task ([RelayCommand]) | Add Test > Blank test: `AddTestCommand` on Tests and Outline |
| `AddFromPatternAsync` | - | Task ([RelayCommand]) | Add Test > From a pattern: `SuggestFromPattern` |
| `DuplicateSelectedTestAsync` | - | Task ([RelayCommand], CanExecute `HasSelectedDraftTest`) | Add Test > Duplicate selected test |
| `ShowSuiteHeaderAsync` | - | Task ([RelayCommand]) | More > Suite header: the suite header editor |
| `RefreshToolbarSelection` (private) | - | void | Raises the CanExecute of Duplicate and `CanSaveSelectedToLibrary` |

### TestSuitesViewModel.Views.cs

`ViewModels/Designer/TestSuitesViewModel.Views.cs` · 181 lines

Partial of the Test Suites page for the View switch of Tests and Outline (redesign C1, stage 3): Editor, Graph (the formula graph) and Code (the suite as text). The selection is the draft's selected test in every view. Declares the enum `DesignerView` and the class `CodeBlock`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DesignerView` (enum) | - | - | Editor, Graph, Code |
| `DesignerView` (property) | - | DesignerView (observable) | The view shown; notifies the three flags and `ShowsPreviewSwitch`; a change calls `RefreshDesignerView` |
| `IsEditorView`, `IsGraphView`, `IsCodeView` | get/set bool | bool | One per view; setting true switches to it |
| `ShowsViewSwitch` | - | bool | On Tests and Outline |
| `FormulaGraph` | - | SuiteFormulaGraph? (observable) | The graph of the open draft, built when the Graph view shows and after each validation there |
| `CodeBlocks` | - | ObservableCollection<CodeBlock> | One block per test in outline order, built when the Code view shows |
| `GraphSelectedId` | get/set string? | string? | The draft's selected test, or a page value picked in the graph; setting a test id selects that test |
| `GraphSelectedLabel`, `GraphReadsFrom`, `GraphUsedBy`, `GraphSelectionIsTest` | - | string / IReadOnlyList<GraphNode> / bool | The side panel of the graph: the node's name, what it reads, what reads it; true when the node is a test |
| `SelectTest` | `test` (SuiteTest?) | void ([RelayCommand]) | Selects a test from the Graph or Code view |
| `OpenInEditor` | - | void ([RelayCommand]) | Graph view: switches to the Editor view with the same test |
| `RefreshDesignerView` (private) | - | void | Only on Tests and Outline of the Suites tab: builds the graph or the code blocks from the draft |
| `RefreshGraphSelection` (private) | - | void | Raises the graph selection properties and marks the selected code block |
| `ResetDesignerViewForDraft` (private) | - | void | A new draft: forgets a picked page value and refreshes the view |
| `OnDraftChangedForViews` (private) | `e` (PropertyChangedEventArgs) | void | A new selection refreshes the graph selection; a new problems count refreshes the Graph or Code view |
| `CodeBlock` (class) | `test` (SuiteTest), `selected` (bool) | - | One test of the Code view: `Test`, `IsEditable` (false for checklist and informational tests), `Header` (test id and name, with the group), `Body` (when, result and pass lines; "report only" or "# no formula yet" when empty), `IsSelected` (notifies `IsNotSelected`) |

### TryDraftViewModel.cs

`ViewModels/Designer/TryDraftViewModel.cs` · 145 lines

The Try This Draft On Unit dialog: lists units of the suite's modality (searchable by site, make, model and serial), notes the draft's problem count, and lets the administrator choose a unit; closing with success makes `SuiteDraftViewModel.BuildTrialDialog` open the testing dialog in trial mode. Nothing is saved.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TryDraftUnitRow` (class) | `unit` (Units), `siteName` (string) | - | One list row; `Unit`, `Site`; `Make`, `Model`, `Serial` show "-" when blank; `SearchText` |
| `TryDraftUnitRow.Show` | `value` | string (static) | Trimmed text or "-" |
| `TryDraftViewModel` (class) | - | - | The dialog |
| `TryDraftViewModel.ctor` | `dialog` (DialogManager), `draft` (SuiteDefinition), `modality` (string), `problems` (IReadOnlyCollection<SuiteProblem>?) | - | Normalises the modality; validates the draft when no problems are given; builds `ProblemsNote`; loads all sites and units from `EquipmentManager`, keeps those of the modality sorted by search text; applies the filter |
| `Count` | `n`, `noun` | string (static) | "n noun(s)" |
| Properties | - | - | `Draft`, `Modality`, `Title`, `Description`, `Rows`, observable `SearchText`, `SelectedRow` (notifies `SelectedUnit`, `HasNoSelection`, `StartCommand`), `ProblemsNote`, `HasProblemsNote`, `IsEmpty`, `EmptyText` |
| `OnSearchTextChanged` | `value` | void | Re-applies the filter |
| `ApplyFilter` | - | void | Keeps rows containing every word, keeps the selection if still listed, raises `IsEmpty`/`EmptyText` |
| `CanStart` | - | bool | A row is selected |
| `Start` | - | void ([RelayCommand]) | Closes the dialog with Success = true |
| `Cancel` | - | void ([RelayCommand]) | Closes the dialog with Success = false |

### VersionListViewModel.cs

`ViewModels/Designer/VersionListViewModel.cs` · 282 lines

Abstract base of the version pane shared by the Test Suites page and the Report Templates page: selected, compare-with and diff state, the Can... flags, and the commands New Draft From, Delete Draft, Retire, Export and Compare. Derived classes supply storage and texts through abstract/virtual members. Confirmation and file dialogs are delegates set by the view.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `IVersionRow` (interface) | - | - | `VersionId`, `Label`, `State`, `Note`, default `DateText` (empty) |
| `VersionExport` (record) | `Bytes` (byte[]), `FileName`, `Notice` | - | Result of an export |
| `VersionListViewModel` (class) | - | - | The base |
| `Rows` | - | ObservableCollection<IVersionRow> | Versions, filled by the derived class |
| `SelectedRow`, `CompareWithRow`, `DiffContent` (get/set) | value | - | Setters use `SetProperty`, raise the Can... flags (or `HasDiff`) and call the derived hook |
| State | - | - | Observable `Message`, `SubjectName`, `BackCommand`; delegates `PickSavePath`, `PickOpenPath`, `Confirm` |
| Abstract/virtual members | - | - | `VersionsTitle`, `ActionTitle`, `HasOwner`, `Reload`, `OwnerHasDraft`, `CreateDraftFrom(row, replaceExisting)`, `DeleteDraftVersion`, `RetireVersion`, `BuildExport`, `BuildDiff`; virtual `ReplaceDraftQuestion`, `RetireQuestion`, `OnSelectedRowReplaced`, `OnCompareWithRowReplaced`, `OnDiffContentReplaced`, `CanExport` |
| `CanDeleteDraft`, `CanRetire`, `CanNewDraftFrom`, `CanCompare`, `HasDiff` | - | bool | Flags from the selected state |
| `RaiseFlags` | - | void | Raises the five Can... notifications |
| `AskAsync` | `text`, `confirmLabel` | Task<bool> | Asks `Confirm`; false if unset or declined |
| `NewDraftFromAsync` | - | Task ([RelayCommand]) | For a published or retired selection: if a draft exists asks first; then creates a draft from the row with `replaceExisting` when one existed (`Try`; the manager deletes the old draft in the same transaction, so a failure keeps it), sets the message and reloads |
| `DeleteDraftAsync` | - | Task ([RelayCommand]) | After confirmation deletes the selected draft, sets the message and reloads |
| `RetireAsync` | - | Task ([RelayCommand]) | After confirmation retires the selected published version, sets the message and reloads |
| `ExportAsync` | - | Task ([RelayCommand]) | Builds the export on the thread pool (`AttemptAsync`), asks for a path, writes the bytes, sets "Exported to <file>" plus the notice; failures (build or write) go to `Message` |
| `NotifyUser` (override) | `title`, `message`, `success` | void | Failures are also written to `Message` (the designer screens have no toast host), then the base toast; so every `Try`/`AttemptAsync` failure of the pane and its derived lists is visible |
| `Compare` | - | void ([RelayCommand]) | When two different versions are picked builds the diff (`BuildDiff(compareWith, selected)`) inside `Try` and shows it |
| `CloseDiff` | - | void ([RelayCommand]) | Clears the diff |

### WalkthroughEditorViewModel.cs

`ViewModels/Designer/WalkthroughEditorViewModel.cs` · 523 lines

The walkthrough editor of the test designer: edits a `TestWalkthrough` in place (purpose, equipment rows, steps with pictures, notes and manufacturer notes) and keeps the model lists and the view-model collections in step. Holds no Avalonia type. Removal first asks through a single pending-question state. Pictures go through a `ContentImageStore` (default `TestSuites/images`).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `WalkthroughEditorContext` (class) | - | - | Init-only: `Modality`, `Choices` (MakeModelChoices?), `ImageStore` |
| `WalkthroughTextRowViewModel` (class) | - | - | One equipment or note row |
| `WalkthroughTextRowViewModel.ctor` | `modelList` (List<string>), `rows`, `text`, `changed` | - | Stores references |
| `WalkthroughTextRowViewModel.Text` | get/set string | string | Setting writes the text to the model list at the row's current index and calls `changed` |
| `WalkthroughEditorViewModel` (class) | - | - | The editor |
| `WalkthroughEditorViewModel.ctor` | `walkthrough`, `changed`, `context` (WalkthroughEditorContext?) | - | Validates arguments, creates the store, builds rows and steps, renumbers, selects the first step, wires empty-state notifications |
| Properties | - | - | `ImageRejected` event, `ImageStore`, `Walkthrough`, `Equipment`, `Steps`, `Notes`, `ManufacturerNotes`, `HasSteps`, `NoEquipment`, `NoNotes`, `NoManufacturerNotes`, `HasSelectedStep`, `StepCountText`, observable `SelectedStep` |
| `Purpose` | get/set string | string | Blank stored as null; raises change and calls `changed` |
| `AddStep` | - | void ([RelayCommand]) | `AddStepAt(Steps.Count)` |
| `AddStepAt` | `index` (int), `imagePath` (string?) | WalkthroughStepViewModel | Clamps the index, inserts a step (optionally with a stored picture) into model and collection, renumbers, selects, calls `changed` |
| `AddStepWithPictureAsync` | `index`, `sourceBytes`, `ct` | Task<WalkthroughStepViewModel?> | Stores the picture first; refused picture raises `ImageRejected` and adds nothing; cancel returns null |
| `PoolReads` | - | Task (internal) | All steps' pool reads |
| `ReleaseImages` | - | void | Releases every step's image bytes |
| `DuplicateStep` | `step` (WalkthroughStepViewModel?) | void ([RelayCommand]) | Inserts a copy (text, image, caption) after the step and selects it |
| `RemoveStep` | `step` | void ([RelayCommand]) | Removes the step (selected if null), selects its neighbour, cancels any open question |
| `MoveStepUp`, `MoveStepDown` | `step` | void ([RelayCommand]) | Move one place |
| `MoveStep` | `from`, `to` (int) | void | Reorders model and collection (clamped), renumbers, `changed` |
| Equipment and notes commands | row | void ([RelayCommand]) | `AddEquipment`, `RemoveEquipment`, `MoveEquipmentUp/Down`, `AddNote`, `RemoveNote`, `MoveNoteUp/Down` using the shared helpers |
| `AddManufacturerNote` | - | void ([RelayCommand]) | Adds an empty note and row |
| `RemoveManufacturerNote` | `row` | void ([RelayCommand]) | Removes the note and row, cancels the question |
| Pending question state | - | - | Observable `PendingEquipment`, `PendingNote`, `PendingManufacturerNote`, `PendingStep`, `PendingPicture`, `RemoveConfirmText`; flags `IsConfirmingRemove...` |
| `AskRemoveEquipment`, `AskRemoveNote`, `AskRemoveManufacturerNote`, `AskRemoveStep`, `AskRemovePicture` | row/step | void ([RelayCommand]) | Open the remove question for the item (cancelling any other) and set its text |
| `RemovePicture` | `step` | void ([RelayCommand]) | Clears the question and calls `step.RemoveImage()` |
| `CancelRemove` | - | void ([RelayCommand]) | Clears all pending items and text |
| `Quoted` | `text`, `empty` | string (static) | Curly-quoted text cut at 60 characters, or the empty wording |
| `CreateStep` | `step` | WalkthroughStepViewModel | Builds the step view model and subscribes its `ImageRejected` |
| `OnStepImageRejected`, `OnEdited` | message / - | void | Re-raise the rejected event; call `changed` |
| `StepsChanged` | - | void | Renumbers and raises `HasSteps`, `StepCountText` |
| `Renumber` | - | void | Sets each step's `Number` |
| `AddRow`, `RemoveRow`, `MoveRow` | model list, rows, row, direction | void | Shared helpers for equipment and notes |

### WalkthroughStepViewModel.cs

`ViewModels/Designer/WalkthroughStepViewModel.cs` · 209 lines

One step card of the walkthrough editor: edits a `WalkthroughStep` in place (text, picture, caption). Picture bytes are read on the thread pool and published as `ImageBytes` for the view to decode; a version counter makes stale reads be ignored.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `WalkthroughStepViewModel` (class) | - | - | The card |
| const `ImageRejectedMessage` | - | string | Toast text for a refused picture |
| `WalkthroughStepViewModel.ctor` | `step`, `changed`, `imageStore` (ContentImageStore?) | - | Validates arguments, creates the default store, starts loading when the step has a picture |
| `ImageBytes` | - | byte[]? | Loaded picture bytes |
| `PoolRead` | - | Task (internal) | Pending pool reads |
| `LoadImageBytesAsync` | - | Task | Bumps the version; no picture sets `ImageBytes` null; else reads `ContentImageStore.ReadBytes` on the pool and publishes it |
| `PublishAsync` | `read`, `version` | Task (private) | Sets `ImageBytes` only if the version is still current |
| `ReleaseImage` | - | void | Bumps the version and clears the bytes |
| `ImageRejected` | event Action<string> | - | Picture refused |
| `Number`, `IsImageLoading` | - | - | Card number (set by the editor); loading flag |
| `Text`, `Caption` | get/set string | string | Blank stored as null; raise change and call `changed` |
| `ImagePath`, `HasImage`, `IsCaptionVisible` | - | - | Stored path and flags |
| `ImageMissing` | - | bool | Has a path whose file is not in the store (a file existence check per read) |
| `SetImageFromBytesAsync` | `sourceBytes`, `ct` | Task | Shows the loading flag; the store decodes, scales and writes first; a refused picture raises `ImageRejected`; same stored path only refreshes state; else sets `Step.Image`, refreshes state, calls `changed`; cancel leaves the step |
| `RemoveImage` | - | void | Clears image and caption, refreshes state, calls `changed` |
| `OnImageStateChanged` | - | void | Raises image properties and reloads the bytes |

## ViewModels/Reporting

| File | Lines |
|---|---|
| [BlockPaletteViewModel.cs](#blockpaletteviewmodelcs) | 201 |
| [BlockPropertiesViewModel.cs](#blockpropertiesviewmodelcs) | 338 |
| [ILayoutHost.cs](#ilayouthostcs) | 37 |
| [PropertyFieldViewModel.cs](#propertyfieldviewmodelcs) | 688 |
| [PublishTemplateViewModel.cs](#publishtemplateviewmodelcs) | 153 |
| [ReportDesignerViewModel.cs](#reportdesignerviewmodelcs) | 212 |
| [ReportPreviewViewModel.cs](#reportpreviewviewmodelcs) | 463 |
| [ReportTemplatesViewModel.cs](#reporttemplatesviewmodelcs) | 316 |
| [SheetZoom.cs](#sheetzoomcs) | 31 |
| [TemplateDraftViewModel.cs](#templatedraftviewmodelcs) | 264 |
| [TemplateListViewModel.cs](#templatelistviewmodelcs) | 429 |

### BlockPaletteViewModel.cs

`ViewModels/Reporting/BlockPaletteViewModel.cs` · 201 lines

The block palette of the report designer (namespace `Olympus_2.ViewModels`). Lists every `BlockCatalogue` block type followed by the `BlockPresets`, and inserts the chosen entry after the selected block of the open draft (an `ILayoutHost`) via `BlockPresets.Insert` and `ILayoutHost.Apply`. Subscribes to the host's `PropertyChanged` and must be disposed. A refused insert puts its reason in `Message`; no persistence of its own.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PaletteEntry` (record) | `Id` (block type or "preset:"+key), `Label`, `Icon` (LucideIconKind), `IsPreset`, `Hint` (placement text) | - | One palette item. |
| `PaletteGroup` (record) | `Name`, `Entries` | - | Titled list of entries ("Blocks" / "Presets"). |
| `BlockPaletteViewModel` ctor | `host` (ILayoutHost) | - | Builds block entries from `BlockCatalogue.All`, preset entries from `BlockPresets.All` (skipping presets whose block type is not in the catalogue), the two groups and a flat `Entries` list, creates `InsertCommand` (enabled when `host.CanEdit`) and subscribes to host changes. |
| Constants / lists | - | - | `BlocksGroupName`, `PresetsGroupName`, `Groups`, `Entries`, `InsertCommand`. |
| `CountText` | - | `string` | "1 block" or "N blocks" over all entries (presets included). |
| `CanEdit` | - | `bool` | Mirrors `host.CanEdit`. |
| `Message` / `HasMessage` | - | `string` / `bool` | Last refusal reason; non-empty flag. |
| `InsertAfterSelected` | `entry` (PaletteEntry?) | `bool` | Null entry -> false. Read-only -> message and false. Resolves a target with `TargetFor`; inserts via `BlockPresets.Insert`; applies the edit via `host.Apply`; on success clears the message and selects the new block id. Failures set `Message` (can't be inserted / the edit's problem / not applied). |
| `Dispose` | - | void | Unsubscribes from the host. |
| `OnHostChanged` | `sender`, `e` | void | For CanEdit (or an all-properties notification) raises `CanEdit` and re-evaluates `InsertCommand`. |
| `TargetFor` | `layout`, `entry` | `BlockTarget?` | Resolves the entry's block type; uses the position after the selected block when it is in the preset's preferred region (if any) and the type may be placed there; else the end of the preset's preferred region or the type's default region (body, else header, else footer); null if nowhere. |
| `TypeOf` | `entry` | `string?` (static) | Block type of the entry (preset lookup or the id itself). |
| `Allows(BlockPlacement, BlockTarget)` / `Allows(BlockPlacement, string)` | placement flags, target or region | `bool` (static) | Whether a placement allows the region (header/footer/else body) and, inside a columns block, the Column flag. |
| `DefaultRegion` | `placement` | `string?` (static) | Body, else header, else footer, else null. |
| `IconFor` | `name` (string, kebab-case) | `LucideIconKind` (static) | PascalCases the catalogue icon name and parses the enum; falls back to Square. |
| `HintFor` | `placement` | `string` (static) | "Header, body, columns" style text; " only" appended when one region or no column flag. |

### BlockPropertiesViewModel.cs

`ViewModels/Reporting/BlockPropertiesViewModel.cs` · 338 lines

The properties pane of the report designer. Follows the selected block of the open draft and builds ONE generic form from the catalogue's `PropertyDescription`s (or the page and style settings when nothing is selected), plus the block's `when` condition and the Internal tick. Every change goes through `LayoutEditor` then `ILayoutHost.Apply`; refused changes set `Message` and the form is read back. Subscribes to the host and must be disposed. Template pictures are stored by a `ContentImageStore` for `ReportTemplates/images` (created lazily unless one is supplied).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BlockPropertiesViewModel` ctor | `host` (ILayoutHost), `imageStore` (ContentImageStore?, null = default store) | - | Stores them, subscribes to the host and runs `Reload(force: true)`. |
| Constants | - | - | `PageAndStyleTitle`, `PictureRejectedMessage`, `ReadOnlyMessage`; static `PageAndStyle` list: the shared `PropertyRules.PageSettings` (page scope) then `StyleSettings` (style scope). |
| State properties | - | - | `Fields`, `Title`, `HasBlock`, `CanEdit`, `Message`/`HasMessage`, `WhenProblem`/`HasWhenProblem`, `InternalLabel`, `PickImageFile` (view-supplied picker), internal `Host`. |
| `When` | - | `string` | Condition text. Setter stores it, re-validates, and unless a reload is loading it into the field commits `LayoutEditor.SetWhen` (reloading the form if refused). |
| `Internal` | - | `bool` | Internal tick; setter commits `LayoutEditor.SetInternal` the same way. |
| `ImageStore` | - | `ContentImageStore` (internal) | Supplied store or lazily created `ReportTemplates/images` store. |
| `Dispose` | - | void | Unsubscribes from host. |
| `OnHostChanged` | `sender`, `e` | void | On CanEdit raises `CanEdit`; reloads the form for every host change, forcing a rebuild when TestChoices/SectionChoices changed. |
| `Reload()` / `Reload(bool force)` | `force` (bool) | void | Finds the selected block; if its identity (type:id or "page") changed or `force`, clears and rebuilds `Fields` (clearing `Message`) and refreshes each; otherwise refreshes values. Updates `HasBlock`, `Title`, `When`, `Internal` with `_loadingMeta` set so no edit fires. |
| `UpdateWhenProblem` | - | void | Empty condition -> no problem; else `FormulaValidator.ValidateBlockWhen` and the first error message. |
| `FindBlock` (two overloads) | layout/blocks, `id` | `ReportBlock?` (static) | Depth-first search of header, body, footer and column children. |
| `PageSource` | `layout` | `ReportBlock` (static) | Wraps page and style settings as block props so fields read them uniformly. |
| `CommitField` | `field`, `value` (JsonNode?) | `bool` | Applies via `SetProp` (block), `SetPage` or `SetStyle`; reloads on refusal. |
| `Commit` | `edit` (Func<ReportLayout, LayoutEdit>) | `bool` | Read-only check, runs the edit on `Host.Layout`, applies it, sets/clears `Message`, reloads on success. |
| `Report` | `message` | void (internal) | Shows a refusal reason. |
| `ReadPictureFileAsync` | `path` | `Task<byte[]?>` (internal) | Reads the file if it exists and is within `ContentImageStore.MaxSourceBytes`; null otherwise or on IO/access/argument/not-supported errors (logged by `PictureUnreadable`). |
| `PictureUnreadable` | `error` | `byte[]?` (static) | Logs and returns null. |

### ILayoutHost.cs

`ViewModels/Reporting/ILayoutHost.cs` · 37 lines

Interface and one record describing what the block canvas, properties pane and palette need from the open template draft. Implemented by `TemplateDraftViewModel`; no Avalonia types.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TestChoice` (record) | `Id`, `Name` | - | One suite test a block may name. |
| `ILayoutHost` (interface, INotifyPropertyChanged) | - | - | Contract below. |
| `ILayoutHost.Layout` | - | `ReportLayout` | Current layout; a new object after every applied edit, undo or redo. |
| `ILayoutHost.SelectedBlockId` | - | `string?` (get/set) | Selected block id; null selects page and style settings. |
| `ILayoutHost.Apply` | `edit` (LayoutEdit) | `bool` | Applies a `LayoutEditor` result so undo and autosave see it; false and no change when the edit carries a problem. |
| `ILayoutHost.CanEdit` | - | `bool` | Draft version and administrator. |
| `ILayoutHost.TestChoices` / `SectionChoices` | - | `IReadOnlyList<TestChoice>` / `IReadOnlyList<string>` | Suite tests/sections the template scope can name (empty for scope Any). |

### PropertyFieldViewModel.cs

`ViewModels/Reporting/PropertyFieldViewModel.cs` · 688 lines

One editable field of the properties pane plus four small row view models. A field is built from a `PropertyDescription` (or a page/style setting); `Kind` decides which editor shows (text, number, tick, choice, ordered/multi-select checkbox list, text list, info rows, picture, test/section picker). Every user change builds a JSON value and hands it to `BlockPropertiesViewModel.CommitField`; `Refresh(source)` reads the stored value back with `_loading` set so no edit is raised.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PropertyScope` (enum) | - | - | Block, Page, Style. |
| `PickerOptionViewModel` (record) | `Value` (string?), `Display`, `NotInSuite` | - | Picker entry; null value is "(none)"; `ToString` returns Display. |
| `ChoiceOptionViewModel` | `field`, `name`, `display`, `isChecked`, `canMove` | - | One tick box of a checkbox list; `MoveUpCommand`/`MoveDownCommand` call `field.MoveOption`; `IsChecked` setter calls `field.OptionsChanged`. |
| `TextLineViewModel` | `field`, `text` | - | One line of a list field; `Text` setter calls `field.LinesChanged`; `RemoveCommand` calls `field.RemoveLine`. |
| `InfoRowViewModel` | `field`, `label`, `value` | - | One info-panel row; `Label`/`Value` setters call `field.RowsChanged`; `RemoveCommand` calls `field.RemoveRow`. |
| `PropertyFieldViewModel` ctor | `owner`, `description`, `scope` | - | Copies name, label, kind, limits and choices; creates `ChooseImageCommand`, `RemoveImageCommand` (commits null), `AddLineCommand`, `AddRowCommand`. |
| Descriptors | - | - | `Name`, `Label`, `Kind`, `Min`, `Max`, `Scope`, `Choices`, collections `Options`, `Lines`, `Rows`, `PickerOptions`, and the four commands. |
| Kind flags | - | `bool` | `IsText`, `IsNumber`, `IsFlag`, `IsChoice`, `IsOrderedChoices`, `IsMultiSection` (Section named "sections"), `IsOptionList`, `IsList`, `IsRows`, `IsImage`, `IsPicker`, `ShowsLabel`, `HasRange`. |
| `RangeText` | - | `string` | "a to b", "At least a", "At most b" or empty. |
| `Text` | - | `string` | Setter commits a string (or widths via `CommitWidths`) unless loading. |
| `Flag` | - | `bool` | Setter commits a boolean. |
| `Number` | - | `double?` | Setter raises Number/NumberText and runs `CommitNumber` unless loading. |
| `NumberText` | - | `string` | Getter formats with CurrentCulture ("0.####"); setter trims, empty -> null, parses CurrentCulture then Invariant, otherwise reports "must be a number" and re-raises the old value. |
| `Selected` | - | `string?` | Choice value; setter commits when non-null. |
| `SelectedPicker` | - | `PickerOptionViewModel?` | Picker value; ignores null and equal values; commits the value or null (removes the property) for "(none)". |
| `NotInSuite`, `ImageName`, `HasImage`, `NoImage` | - | `bool` / `string` | Derived display state. |
| `Refresh` | `source` (ReportBlock) | void (internal) | Reads the stored value by kind (strings, numbers joined for widths, flags, choices, ordered choices, lines, info rows, image path, test/section pickers, multi-section list) and updates the field with change notification, never committing. |
| `SetText` | `value` | void | Updates `_text` and raises `Text` when it differs. |
| `RefreshOrdered` | `stored` | void | Stored names in stored order (only those in `Choices`) then the remaining choices; ticked when stored; fills options with moving enabled. |
| `RefreshSections` | `stored` | void | Suite sections ticked per stored; stored sections missing from the suite are added with " (not in this suite)". |
| `FillOptions` | `wanted`, `canMove` | void | Rebuilds `Options` only when the list differs. |
| `RefreshLines` / `RefreshRows` | `stored` | void | Rebuild `Lines` / `Rows` only when the content differs. |
| `RefreshPicker` | `stored`, `choices` | void | Builds "(none)" + choices (+ a not-in-suite entry for an unknown stored value), rebuilds `PickerOptions` if different, and selects the matching entry from the collection. |
| `Commit` | `value` (JsonNode?) | void | Sends to `owner.CommitField` unless loading. |
| `CommitNumber` | - | void | Null commits null (default applies); NaN/infinity is refused; then `PropertyRules.Check` on the field's description (whole number, range) refuses with its sentence and the owner reloads; otherwise commits an int or double. |
| `CommitWidths` | - | void | Splits `_text` on commas/semicolons, parses each with InvariantCulture, refuses on a bad part, commits a JSON array of numbers. |
| `Refuse` | `message` | void | Reports and reloads the owner. |
| `OptionsChanged` | - | void (internal) | Commits the ticked names as a string array (null for multi-section with none ticked, meaning all). |
| `MoveOption` | `option`, `delta` | void (internal) | Moves a choice in `Options` then `OptionsChanged`. |
| `AddLine` / `RemoveLine` / `LinesChanged` | - | void | Edit `Lines` and commit the lines as a string array. |
| `AddRow` / `RemoveRow` / `RowsChanged` | - | void | Edit `Rows` and commit an array of {label, value} objects. |
| `ChooseImageAsync` | - | `Task` | When a picker is wired and the draft is editable: picks a file, reads it, stores it with `ContentImageStore.AddAsync`, and commits the stored path; otherwise reports the picture-rejected message. |
| `StringArray`, `AsText`, `Capitalise`, `Format` | values | `JsonNode`, `string` (static) | JSON string array, JSON value as text, first letter upper-case, number formatted "0.####" (InvariantCulture unless given). |

### PublishTemplateViewModel.cs

`ViewModels/Reporting/PublishTemplateViewModel.cs` · 153 lines

Dialog view model for publishing a draft test report template version. On construction it reads the draft, its template and layout, lists validation errors (block publishing) and warnings, and builds a diff against the latest published version of the same template. `Publish` calls `ReportTemplateManager.Publish(draftId, changeNote)`, which re-checks, numbers the version and writes the audit entry (tables ReportTemplateVersions/ReportTemplates). After a successful publish the dialog stays open showing the number; `Cancel` then closes with Success so the page reloads.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PublishTemplateViewModel` ctor | `dialog` (DialogManager), `draftVersionId` (int) | - | Reads the version (throws `ArgumentException` when missing), its template (name, scope), parses the layout with `LayoutJson.Read` (unreadable layout -> errors "code path: message" or "R600"); otherwise validates with `TemplateValidator.Validate(layout, scope, suite, ImageExists)` splitting errors and warnings; picks the latest published version by number and builds `Diff` (against an empty layout when none). |
| Read-only state | - | - | `TemplateName`, `Errors`, `Warnings`, `Diff`, `HasErrors`, `HasWarnings`. |
| State properties | - | - | `ChangeNote` (notifies CanPublish and Publish command), `ErrorMessage`, `PublishedVersionNumber` (int?), `HasPublished` (notifies CanPublish, ResultMessage, PrimaryCommand, CancelText, Publish command). |
| `CanPublish` | - | `bool` | Not yet published, no errors and a non-blank change note. |
| `PrimaryCommand` | - | `ICommand?` | Publish command, or null once published. |
| `CancelText` | - | `string` | "Cancel" before, "Close" after publishing. |
| `ResultMessage` | - | `string` | "Published {name} as version {n}." after publishing, else empty. |
| `Publish` ([RelayCommand], CanExecute = CanPublish) | - | void | Calls `ReportTemplateManager.Publish`; if not published shows the error problems in `ErrorMessage`; otherwise reads the version number, clears the error and sets `HasPublished`. Catches `TemplateLifecycleException`, `UnauthorizedAccessException` (message shown) and `DbException` (logged, `UserMessages.For`). |
| `Cancel` ([RelayCommand]) | - | void | Closes the dialog; Success = `HasPublished`. |

### ReportDesignerViewModel.cs

`ViewModels/Reporting/ReportDesignerViewModel.cs` · 212 lines

Composition root for ONE open template version: holds the `TemplateDraftViewModel`, the palette, the properties pane and the preview, all on the same draft, and exposes what the page toolbar and canvas bind to (title, problems line, save status, Undo/Redo/Save/Add Page, canvas zoom, sample facts, page map). The page creates one per selected version and disposes it (`Stop`) when another is selected. Owns no persistence itself; saving goes through `TemplateDraftViewModel`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReportDesignerViewModel` ctor | `draft` (TemplateDraftViewModel), `previewSeams` (ReportPreviewSeams?) | - | Builds palette, properties and preview, creates the four commands (Undo/Redo forward to the draft's commands; Save and Add Page need `Draft.CanEdit`), subscribes to draft, undo/redo CanExecute and preview changes, and computes the problems line. |
| Children | - | - | `Draft`, `Palette`, `Properties`, `Preview`. |
| `Title`, `CanEdit`, `Facts`, `PageMap`, `MarkersStale` | - | various | Derived from the draft/preview: "{name} · Draft" or "· Read-only version", edit flag, sample facts, page map, stale-marker flag. |
| State properties | - | - | `Problems` (summary text), `ProblemDetails` (first 8 problems), `HasErrors`, `Message` (last canvas refusal, set by the page; cleared by the next layout change or selection change; notifies HasMessage), `CanvasZoom` (percent; notifies CanvasZoomText). |
| `CanvasZoomText` | - | `string` | "{zoom:0} %". |
| `ZoomCanvasIn` / `ZoomCanvasOut` / `ResetCanvasZoom` ([RelayCommand]) | - | void | Step the zoom with `SheetZoom.In/Out` or reset to `SheetZoom.Default`. |
| `HasMessage` | - | `bool` | Message non-empty. |
| `SaveStatus` | - | `string` | The draft's save error, else "Unsaved changes", else "Saved". |
| `AddPage` | - | void | `LayoutEditor.AddPage` then `Draft.Apply`; clears `Message` first; on refusal sets it; on success selects the new page break. |
| `Flush` | - | `bool` | `Draft.Flush()` (saves if dirty), raises SaveStatus; false when the save was refused. |
| `Save` | - | void | Calls `Flush` (Save command). |
| `Stop` / `Dispose` | - | void | Idempotent: unsubscribes, disposes palette, properties and preview, stops the draft's autosave. |
| `OnUndoRedoChanged` | `sender`, `e` | void | Re-evaluates the Undo and Redo commands. |
| `OnDraftChanged` | `sender`, `e` | void | HasErrors -> `RefreshProblems`; Layout -> clears `Message` and raises SaveStatus; SelectedBlockId -> clears `Message`; IsDirty/SaveError -> SaveStatus. |
| `OnPreviewChanged` | `sender`, `e` | void | Forwards Facts, PageMap and MarkersStale changes. |
| `RefreshProblems` | - | void | Counts errors and warnings of `Draft.Problems`, sets `HasErrors`, the "No problems"/"n errors, n warnings" text and the tooltip lines. |

### ReportPreviewViewModel.cs

`ViewModels/Reporting/ReportPreviewViewModel.cs` · 463 lines

The Preview pane of the report designer: renders the real PDF of the open draft for a chosen Complete test session (client copy by default) and shows it in a `DocumentViewerViewModel`. The report context is built on the UI thread, the render runs on the thread pool, and `LatestOnly<T>` drops results of superseded refreshes. Also provides the page map (page-break markers) of the last render and the sample facts of the chosen session. Temporary PDFs live in `%TEMP%/Olympus/ReportPreview`. Failures are put in `Error`, not thrown. Reads TestSessions, Units, Sites (and the session/unit/site managers).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PreviewSessionChoice` (record) | `SessionId`, `Label`, `Date` | - | One picker entry ("site · unit · yyyy-MM-dd"). |
| `ReportPreviewSeams` (record) | - | - | Optional test replacements: `ListSessions`, `BuildContext`, `Render`, `PageTexts`, `CreateViewer` (null = real step). |
| `PreviewOutcome` (private record) | `Path`, `Map`, `Facts`, `Layout`, `Error` | - | What one render produced. |
| `ReportPreviewViewModel` ctor | `host` (ILayoutHost), `scope` (string), `seams` (ReportPreviewSeams?) | - | Resolves the steps (defaults: SQL session list, `BuildContextFor`, `ReportRenderer.Render` on the pool, `PdfText.PageTexts`, a viewer that owns its temp file), creates `RefreshPreviewCommand` (async, concurrent allowed, enabled with a selected session), subscribes to the host and calls `ReloadSessions`. |
| State properties | - | - | `Sessions`, `SelectedSession` (setter re-evaluates the command and starts `LoadFactsAsync`), `ClientCopy`, `IsBusy`, `Error`/`HasError`, `PreviewPdf`, `Viewer`/`HasViewer`, `PageMap`, `Facts`, `MarkersStale`, `FactsTask`, `RefreshPreviewCommand`. |
| `Zoom` | - | `double` | Percent; reads the viewer's zoom (or the remembered one) and sets both. |
| `ReloadSessions` | - | void | Lists sessions via the step inside `Attempt` (error shown on failure), replaces `Sessions` newest first (max 200), keeps the selected id or selects the newest. |
| `RefreshAsync` | - | `Task` | No-op if disposed or no session. Sets busy/clears error; in `LatestOnly.Run`: builds the context (UI thread), renders with client-copy and anchors, reads page map and writes the temp PDF on the pool, wraps all in `AttemptAsync` (cancellation is silent). A superseded or disposed result deletes its file. Current result: sets Error, or swaps in new PreviewPdf/PageMap/Facts, `MarkersStale` (layout object changed meanwhile), creates the viewer with the remembered zoom, starts `viewer.LoadAsync()` (not awaited), disposes the old viewer and deletes the old file. |
| `Dispose` | - | void | Unsubscribes, cancels both latest-only runs, disposes the viewer and deletes the temp PDF. |
| `OnHostChanged` | `sender`, `e` | void | Layout (or all-properties) change marks markers stale when a page map exists. |
| `LoadFactsAsync` | `choice` | `Task` | Null clears Facts; otherwise builds a context for `FactsLayout()` (keyImages + followUps only) inside `AttemptAsync` and sets `Facts` when still current. |
| `FactsLayout` | - | `ReportLayout` (static) | Minimal layout with a keyImages and a followUps block. |
| `FactsFrom` | `context` (ReportContext) | `SampleFacts` (static) | Test count, failed count, reading count (non-blank inputs not ending ":target"), key images, instruments, follow-ups (and open ones), site, unit label (`ExportService.UnitLabel`), physicist, overall result, test date. |
| `ReadPageMap` | `pdf` (byte[]), `layout` | `PageMap?` | `PageMap.From(_pageTexts(pdf), layout)` inside `Attempt`; null (markers omitted) on failure. |
| `WritePreviewFile` | `bytes` | `string` (static) | Writes `preview-{guid}.pdf` in the temp preview folder (created if needed) and returns the path. |
| `DeleteFile` | `path` | void (static) | Deletes if present; IO/access errors logged as warnings. |
| `CreateViewerSafely` | `path` | `DocumentViewerViewModel?` | Creates the viewer in `Attempt`; shows the message in Error on failure. |
| `ListCompleteSessions` | `scope` | `IReadOnlyList<PreviewSessionChoice>` (static) | SQL on TestSessions JOIN Units LEFT JOIN Sites where Status = 'Complete' (and `UnitType = scope` NOCASE unless "Any"), newest first, LIMIT 200. |
| `ReadChoice` | `r` (SqliteDataReader) | `PreviewSessionChoice` (static) | Row to choice; label "site (or No site) · unit label · date". |
| `BuildContextFor` | `choice`, `layout`, `ct` | `Task<ReportContext>` (static) | Loads session, unit and site (throws `InvalidOperationException` when the session or unit is missing) and calls `ReportContextBuilder.CreateAsync`. |

### ReportTemplatesViewModel.cs

`ViewModels/Reporting/ReportTemplatesViewModel.cs` · 316 lines

The Report Templates page (administrators): template list on the left (`TemplateListViewModel`) and the designer for the selected version (`ReportDesignerViewModel`). Selecting a version opens the designer (editable for a draft, read-only otherwise); the open draft is saved on selection change, on `Dispose` and on app exit through the static `FlushOpenDraft` (a static weak reference to the open page). Owns a DialogManager for the confirmation and Publish dialogs and remembers canvas/preview zoom across designers.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReportTemplatesViewModel` ctors | `previewSeams` (ReportPreviewSeams?) | - | Creates the dialog manager (registers the Publish dialog), the list (with the confirm delegate), subscribes to list changes, records itself in `_openPage` and calls `LoadDesigner`. The parameterless ctor passes null. |
| State | - | - | `Dialog`, `List`, `Designer` (notifies HasDesigner, IsReadOnly, EmptyText, OpenTemplateName, OpenState). |
| Display text | - | `string` / `bool` | `Title`, `HasDesigner`, `IsReadOnly`, `EmptyText`, `ReadOnlyNote`, `OpenTemplateName`, `OpenState` (selected version's state, or Draft when the open draft is editable), `LeaveNotice`. |
| `Dispose` | - | void | Unsubscribes; flushes the open designer (warning notice when the save is refused) and stops it; clears the static reference if it is this page. |
| `FlushOpenDraft` | - | `bool` (static) | Saves the open draft of the open page, if any; records the notice when refused; returns true when nothing is left unsaved; never throws. |
| `ReportUnsavedEdits` | `designer`, `notify` (bool) | void | Builds `LeaveNotice` from the save error, logs it and optionally shows `UserNotices.Warn`. |
| `OnListChanged` | `sender`, `e` | void | On SelectedVersion changes calls `LoadDesigner` and raises OpenState. |
| `LoadDesigner` | - | void | If a designer is open for another version: flushes it when its version is still a draft (a refused save keeps the designer and puts the selection back), otherwise closes it. Then creates a designer for the selected version inside `Attempt` (failure goes to `List.Message`), applies the remembered zooms and assigns `Designer`. |
| `IsOpenDraft` | `versionId` | `bool` | True when the version exists and is a Draft; a Sqlite error counts as true. |
| `CloseDesigner` | - | void | Remembers the zooms, sets `Designer` null and stops the old designer. |
| `OnDesignerChanged` | `oldValue`, `newValue` | void | Moves the draft PropertyChanged subscription and re-evaluates Publish, Duplicate and Remove commands. |
| `OnOpenDraftChanged` | `sender`, `e` | void | On SelectedBlockId re-evaluates Duplicate and Remove. |
| `CanChangeSelectedBlock` | - | `bool` | Editable designer with a selected block. |
| `DuplicateBlock` / `RemoveBlock` ([RelayCommand], CanExecute = CanChangeSelectedBlock) | - | void | `LayoutEditor.Duplicate/Remove` on the selected block and `ApplyBlockEdit`. |
| `ApplyBlockEdit` | `designer`, `edit` | void (static) | Refusal text to `designer.Message`, otherwise `Draft.Apply(edit)`. |
| `ConfirmAsync` | `text`, `confirmLabel` | `Task<bool>` | Shows a confirm/cancel dialog; completes true or false from the buttons. |
| `CanPublish` | - | `bool` | Editable designer open. |
| `Publish` ([RelayCommand], CanExecute = CanPublish) | - | void | Refuses with a message when the draft has errors; flushes the draft (refusal shown); creates `PublishTemplateViewModel` (typed catches show the message) and shows it; on close (success or cancel) after a publish: message, `CloseDesigner`, `List.Reload`, `LoadDesigner` on the published version. |
| `_canvasZoom`, `_previewZoom` | - | - | Zooms carried from one designer to the next. |

### SheetZoom.cs

`ViewModels/Reporting/SheetZoom.cs` · 31 lines

Static helper for the designer canvas zoom: constants Min 50, Max 200, Step 25, Default 100 (percent) shared by the zoom buttons and the mouse wheel.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SheetZoom.Clamp` | `zoom` (double) | `double` | NaN -> Default; otherwise clamped to [50, 200]. |
| `SheetZoom.In` / `SheetZoom.Out` | `zoom` (double) | `double` | One step (25) larger / smaller, clamped. |

### TemplateDraftViewModel.cs

`ViewModels/Reporting/TemplateDraftViewModel.cs` · 264 lines

The open version of a test report template for the designer; implements `ILayoutHost`. Wraps a `DraftEditorViewModel<ReportLayout>` (snapshot Undo/Redo, dirty flag, autosave through a `TimerFactory` timer, save on leave) and applies `LayoutEditor` results: the canvas layout is always a new object (never changed in place) and the editor keeps its own copy. Saves through `ReportTemplateManager.SaveDraft` (ReportTemplateVersions.Layout). Computes the suite tests/sections the scope can name and revalidates the layout with `TemplateValidator` after each change.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TimerFactory` | - | `Func<IDraftTimer?>?` (static) | Set at app start to a dispatcher timer; null means no autosave. |
| `TemplateDraftViewModel` ctor | `versionId` (int) | - | Reads the version (throws `ArgumentException` if missing) and template; sets Draft state; reads the layout (an unreadable one gives `LoadError` and an empty working layout); builds the editor core (canonical snapshot, restore, save via `Attempt(SaveDraft)`, timer), resolves the scope's suite for `TestChoices`/`SectionChoices`, then `Revalidate`. |
| Identity | - | - | `VersionId`, `TemplateId`, `TemplateName`, `Scope`, `IsDraft`, `LoadError`, `Core`. |
| `Layout` | - | `ReportLayout` | Current layout object. |
| `SelectedBlockId` | - | `string?` | Selected block (notifies). |
| `CanEdit` | - | `bool` | Draft, readable, and the signed-in user is not a non-administrator (no user counts as allowed). |
| `TestChoices`, `SectionChoices` | - | lists | Tests (id, name) and distinct non-blank sections of the scope's published suite; empty for scope Any. |
| State | - | - | `Problems` (a `BulkObservableCollection`, refilled with one change), `HasErrors`, `IsDirty`, `SaveError`, `CanUndo`, `CanRedo`. |
| `ResolveSuite` | `scope` (string?) | `ResolvedSuite?` (static) | For a modality scope loads the suite by modality and its latest published version and resolves it for no make/model; null for Any, none, or a DB/JSON/invalid-state error (logged as warning). |
| `Apply(LayoutEdit)` | `edit` | `bool` | Refuses (false, nothing changes) when the edit carries a problem or the draft is read-only; otherwise copies the layout into the working copy (clone), replaces `_layout`, calls `Core.Edited()` (each edit its own Undo step), selects the edit's block or drops a vanished selection, revalidates, raises Layout. |
| `Undo` / `Redo` ([RelayCommand], CanExecute = CanUndo/CanRedo) | - | void | Forward to `Core.Undo/Redo`. |
| `Flush` | - | `bool` | `Core.Flush()`: saves if dirty; false when refused. |
| `Stop` | - | void | Stops the autosave timer. |
| `OnCoreChanged` | `sender`, `e` | void | Re-raises IsDirty, SaveError, CanUndo/CanRedo (and re-evaluates Undo/Redo). |
| `OnCoreRestored` | `sender`, `e` | void | After Undo/Redo takes a clone of the restored layout, drops a dead selection, revalidates, raises Layout. |
| `Revalidate` | - | void | `TemplateValidator.Validate` with the scope, suite and `ImageExists`; fills `Problems` errors first; raises HasErrors. |
| `Restore` / `Clone` | `snapshot` / `layout` | `ReportLayout` (static) | Parse JSON (empty layout when unreadable) / canonical round trip. |
| `HasBlock` / `Contains` | `layout`/`blocks`, `id` | `bool` (static) | Recursive block lookup over header, body, footer and column children. |

### TemplateListViewModel.cs

`ViewModels/Reporting/TemplateListViewModel.cs` · 429 lines

The Templates pane of the Report Templates page: the test report templates (New, Delete Template, New Draft, Import) and the version list of the selected template (New Draft From, Delete Draft, Retire, Compare, Export), built on the shared `VersionListViewModel`. Declares the row and diff view models. All writes go through `ReportTemplateManager` (which refuses non-administrators); a refusal appears in `Message`. File and confirmation dialogs are delegates supplied by the view/page. Reload keeps selections and suppresses transient change notices so the open designer is not rebuilt.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DiffLine` (record) | `Heading`, `Detail` | - | One heading/detail line of the template diff. |
| `TemplateVersionRow` | `version` (ReportTemplateVersion), `releaseCount` (int) | - | Row implementing `IVersionRow`: `Version`, `ReleaseCount`, `VersionId`, `Label` ("Version n" or "Draft"), `State`, `Note` (change note or source, plus "Used by n release(s)"). |
| `TemplateDiffViewModel` | `leftTitle`, `left`, `rightTitle`, `right` | - | Compares two layouts with `TemplateDiff.Compare` and exposes `Title` ("a to b"), `Result`, `Summary`, `Lines` (page/style settings, added, removed, moved, changed blocks), `IsEmpty`. |
| `TemplateDiffViewModel.ToString` | - | `string` | Title, summary and each line as plain text. |
| `TemplateListViewModel` ctor | - | - | Wires count/empty-state notifications to the two collections and calls `Reload`. |
| Display | - | `string` / `bool` | `TemplatesCountText`, `HasTemplates`, `VersionsCountText`, `HasVersions`, `NoVersionsText`, `HasTemplate`, `VersionsTitle`, `ActionTitle`, `HasOwner`. |
| State | - | - | `Templates`, `Versions`, `Scopes` ("Any" + modalities), `SelectedTemplate`, `NewName`, `NewScope`, and typed views `SelectedVersion`, `CompareWith`, `Diff` over the base class properties. |
| `Reload` | - | void | Re-reads templates and versions keeping selected template, version and compare target; during the reload change notices are suppressed and one SelectedVersion notice is raised at the end if the selected version changed. |
| `OnSelectedTemplateChanged` | `value` | void | Loads that template's versions and selects the first (unless reloading). |
| `OnSelectedRowReplaced` / `OnCompareWithRowReplaced` / `OnDiffContentReplaced` | `value` | void | Raise the typed property change (SelectedVersion not while reloading). |
| `LoadVersions` | - | void | Clears `Versions`/`Rows` and refills them from `ReportTemplateManager.GetVersions`, with release counts when a non-draft exists. |
| `CountReleaseUse` | - | `Dictionary<int,int>` | For each release reads its items and counts releases per template version id, make templates included (items without a template version count for Standard version 1); a DB error yields no counts. |
| `ReplaceDraftQuestion`, `RetireQuestion` | `row` | `string` | Confirmation sentences. |
| `OwnerHasDraft` | - | `bool` | The selected template has a Draft version. |
| `CreateDraftFrom` | `row`, `replaceExisting` | void | `ReportTemplateManager.CreateDraft(templateId, versionId, replaceExisting)`. |
| `DeleteDraftVersion` / `RetireVersion` | `row` | void | `DeleteDraft` / `Retire` on the row's version. |
| `BuildExport` | `row` | `VersionExport` | Exports the version (`ExportVersionFile`, ZIP when large), sanitises the suggested file name, and adds a notice for missing pictures. |
| `BuildDiff` | `older`, `newer` | `object` | `TemplateDiffViewModel` of two rows. |
| `LayoutOf` | `row` | `ReportLayout` (static) | Parses the row layout; throws `InvalidOperationException` when unreadable so a diff never reads as "everything removed". |
| `New` ([RelayCommand]) | - | void | Trims `NewName` (empty -> message), `CreateTemplate(name, scope, null)` via `Try`, clears the name, reloads and selects the new template. |
| `NewDraft` ([RelayCommand]) | - | void | `CreateDraft(templateId, null)` via `Try`, reload, selects the draft. |
| `ImportAsync` ([RelayCommand]) | - | `Task` | Picks a file, reads bytes (IO errors to `Message`), parses with `TemplateExchange.Read` (lists up to 3 errors), asks before replacing an existing draft, stores imported pictures first (`StoreImportedImages`), then `ImportDraft` via `Try`; reloads and selects the draft; shows picture warnings. |
| `DeleteTemplateAsync` ([RelayCommand]) | - | `Task` | Confirms, `DeleteTemplate` via `Try`; reloads or says a template with a published/retired version cannot be deleted. |

## ViewModels/Simulation

| File | Lines |
|---|---|
| [EditSimulatedUnitViewModel.cs](#editsimulatedunitviewmodelcs) | 276 |
| [GeneratorParametersViewModel.cs](#generatorparametersviewmodelcs) | 168 |
| [GroundTruthLines.cs](#groundtruthlinescs) | 152 |
| [GroundTruthTabViewModel.cs](#groundtruthtabviewmodelcs) | 450 |
| [IterativeDetails.cs](#iterativedetailscs) | 62 |
| [JobsIndicatorViewModel.cs](#jobsindicatorviewmodelcs) | 140 |
| [KernelDetails.cs](#kerneldetailscs) | 109 |
| [KernelPickerViewModel.cs](#kernelpickerviewmodelcs) | 421 |
| [KernelPickerViewModel.Readouts.cs](#kernelpickerviewmodelreadoutscs) | 235 |
| [NewStudyViewModel.cs](#newstudyviewmodelcs) | 259 |
| [PhantomRow.cs](#phantomrowcs) | 98 |
| [PhantomsTabViewModel.cs](#phantomstabviewmodelcs) | 214 |
| [ReconstructionMethodViewModel.cs](#reconstructionmethodviewmodelcs) | 169 |
| [ReconstructionRow.cs](#reconstructionrowcs) | 36 |
| [ReconstructViewModel.cs](#reconstructviewmodelcs) | 201 |
| [SavedDefinitions.cs](#saveddefinitionscs) | 53 |
| [SimulatedUnitRow.cs](#simulatedunitrowcs) | 88 |
| [SimulatedUnitsTabViewModel.cs](#simulatedunitstabviewmodelcs) | 165 |
| [SimulationCommands.cs](#simulationcommandscs) | 104 |
| [SimulationViewModel.cs](#simulationviewmodelcs) | 184 |
| [StudiesTabViewModel.Actions.cs](#studiestabviewmodelactionscs) | 93 |
| [StudiesTabViewModel.cs](#studiestabviewmodelcs) | 352 |
| [StudiesTabViewModel.Preview.cs](#studiestabviewmodelpreviewcs) | 78 |
| [StudyDetails.cs](#studydetailscs) | 117 |
| [StudyRow.cs](#studyrowcs) | 141 |
| [StudyScreenViewModel.Actions.cs](#studyscreenviewmodelactionscs) | 266 |
| [StudyScreenViewModel.Browser.cs](#studyscreenviewmodelbrowsercs) | 51 |
| [StudyScreenViewModel.cs](#studyscreenviewmodelcs) | 242 |
| [StudyScreenViewModel.Dose.cs](#studyscreenviewmodeldosecs) | 113 |
| [StudyScreenViewModel.Focus.cs](#studyscreenviewmodelfocuscs) | 30 |
| [StudyScreenViewModel.Job.cs](#studyscreenviewmodeljobcs) | 347 |
| [StudyScreenViewModel.Kernel.cs](#studyscreenviewmodelkernelcs) | 32 |
| [StudyScreenViewModel.Pipeline.cs](#studyscreenviewmodelpipelinecs) | 19 |
| [StudyScreenViewModel.Preview.cs](#studyscreenviewmodelpreviewcs) | 260 |
| [StudyScreenViewModel.Recon.cs](#studyscreenviewmodelreconcs) | 446 |
| [StudyScreenViewModel.ReconFailure.cs](#studyscreenviewmodelreconfailurecs) | 81 |
| [StudyScreenViewModel.Setup.cs](#studyscreenviewmodelsetupcs) | 160 |
| [StudyScreenViewModel.Workspace.cs](#studyscreenviewmodelworkspacecs) | 109 |
| [StudySetupViewModel.cs](#studysetupviewmodelcs) | 420 |
| [StudySetupViewModel.Hints.cs](#studysetupviewmodelhintscs) | 21 |
| [StudyStates.cs](#studystatescs) | 176 |

### EditSimulatedUnitViewModel.cs

`ViewModels/Simulation/EditSimulatedUnitViewModel.cs` · 276 lines

The Edit Simulated Unit dialog. It declares the number-field helper `UnitNumberField`, the group record `UnitFieldGroup`, the scatter choice record `ScatterChoice` and the dialog view model `EditSimulatedUnitViewModel`. The dialog edits the CT parameters of a simulated unit (technique, geometry, detector, filtration, bowtie, grid) and its physics defaults (scatter model, scatter correction, bone correction, noise). Save validates the fields, builds a `SimulatedUnitDefinition`, runs the library's `Validate()` and saves through `SimulatedUnitManager.Save` (table SimulatedUnits: ParametersJson and PhysicsJson). A built-in is never changed: editing one saves a copy with a `-copy` key suffix. Numbers are parsed and shown with the invariant culture.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `UnitNumberField` (class) | - | - | One text-backed number field with label, unit, hint, allowed range, whole-number flag and live error. |
| `UnitNumberField..ctor` | `label` (string), `unit` (string), `hint` (string), `min`/`max` (double) - allowed range, `value` (double) - start value, `whole` (bool) - integers only | - | Stores the metadata and sets `Text` to the invariant-culture formatting of `value` ("0" when whole, "0.###" otherwise). |
| `UnitNumberField.LabelWithUnit` | - | string | "Label (unit)", or just the label when the unit is empty. |
| `UnitNumberField.Value` | - | double - parsed invariant value, NaN when not a finite number | Trims `Text` and parses with `NumberStyles.Float` and the invariant culture. |
| `UnitNumberField.Error` | - | string? - message or null | NaN or out of [Min, Max] gives "must be a number/whole number from a to b unit"; a whole-number field with a fraction gives the same whole-number sentence; otherwise null. |
| `UnitNumberField.HasError` | - | bool | `Error is not null`. |
| `UnitNumberField` state | - | - | `Text` ([ObservableProperty], notifies Error and HasError); get-only Label, Unit, Hint, Min, Max, IsWhole. |
| `UnitFieldGroup` (record) | `Name` (string), `Fields` (list of UnitNumberField) | - | A titled group of fields (TECHNIQUE, GEOMETRY, DETECTOR, FILTRATION). |
| `ScatterChoice` (record) | `Model` (ScatterModel), `Label` (string) | - | A scatter-model entry for the combo box; `ToString` returns the label. |
| `EditSimulatedUnitViewModel..ctor` | `dialog` (DialogManager?) - closes the dialog, `start` (SimulatedUnitDefinition) - definition to start from, `physics` (SimulatedUnitPhysics) - defaults to start from, `saved` (SimulatedUnit?) - the user's unit being changed or null, `isNew` (bool) | - | Throws if `start` is null or has no CT part. Creates the 15 number fields from the CT definition with fixed clinical-ish ranges, builds the four groups, reads the quarter-detector-offset, bowtie names, default bowtie, grid flag, scatter choices and physics flags, picks the suggested name, and clears `ValidationMessage` whenever any field changes. |
| `EditSimulatedUnitViewModel.DialogTitle` | - | string | "Edit Simulated Unit", "New Simulated Unit" or "Edit a Copy". |
| `EditSimulatedUnitViewModel.Subtitle` | - | string | One-sentence explanation depending on whether an own unit is being changed. |
| `EditSimulatedUnitViewModel.ScatterLabel` | `model` (ScatterModel) | string | "Kernel", "Monte Carlo" or "Off". |
| `EditSimulatedUnitViewModel.OnNameChanged` | `value` (string) | void | Clears `ValidationMessage`. |
| `EditSimulatedUnitViewModel.BuildDefinition` | - | SimulatedUnitDefinition; throws InvalidDataException from `Validate()` | Copies `_start` with a key (unchanged when editing an own unit or already `-copy`, else suffixed), Version 1, trimmed Name, description, and new Technique, Geometry, Detector, Filtration, DefaultBowtie, AntiScatterGrid from the fields (Views, Rows, Channels cast to int); calls `definition.Validate()`. |
| `EditSimulatedUnitViewModel.Physics` | - | SimulatedUnitPhysics | The chosen scatter model, scatter correction, bone correction and noise flags. |
| `EditSimulatedUnitViewModel.Save` ([RelayCommand]) | - | void | Rejects an empty name and the first field with an error, builds the definition (InvalidDataException message becomes the validation message), then `Attempt`s `SimulatedUnitManager.Save` with ParametersJson from `SimulatedUnitJson.Write` and PhysicsJson from `Physics.ToJson()`; stores `SavedUnitId`; closes the dialog with Success on no error. |
| `EditSimulatedUnitViewModel.Cancel` ([RelayCommand]) | - | void | Closes the dialog without success. |
| `EditSimulatedUnitViewModel` state | - | - | Name, QuarterDetectorOffset, DefaultBowtie, AntiScatterGrid, Scatter, ScatterCorrection, BoneCorrection, Noise, ValidationMessage (+HasValidationMessage), IsNew, SavedUnitId, the 15 UnitNumberField properties, Groups, Bowties, ScatterChoices. |

### GeneratorParametersViewModel.cs

`ViewModels/Simulation/GeneratorParametersViewModel.cs` · 168 lines

The generator parameters form for built-in synthetic phantoms ("Edit a Copy" and "Open" of a saved parametric phantom). It declares `MaterialChoice`, `GeneratorField`, `GeneratorFieldGroup` and `GeneratorParametersViewModel`. Each parameter of a `ParametricPhantom` becomes a typed field checked live by `GeneratorParameter.Problem`; Save rebuilds a `PhantomDefinition` from the values and saves it through `PhantomManager.Save` (table Phantoms: DefinitionJson, BasedOnKey).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `MaterialChoice` (record) | `Key` (string), `Name` (string) | - | Material entry for a combo box; `ToString` is the name. |
| `GeneratorField` (class) | - | - | One field of the form: number, list of numbers or material. |
| `GeneratorField..ctor` | `parameter` (GeneratorParameter), `value` (string) - current value, `materials` (list of MaterialChoice), `library` (PhantomMaterialLibrary) | - | Stores them; sets `Text` to `value` and preselects the matching material. |
| `GeneratorField.Label` / `LabelWithUnit` / `Hint` / `IsMaterial` / `IsText` | - | string / bool | Pass-through of the parameter metadata; LabelWithUnit appends "(unit)"; IsText is the negation of IsMaterial. |
| `GeneratorField.Value` | - | string | The material key for material fields, otherwise the trimmed text. |
| `GeneratorField.Error` | - | string? | `Parameter.Problem(Value, library)`, null when fine. |
| `GeneratorField.HasError` | - | bool | `Error is not null`. |
| `GeneratorField.Reset` | - | void | Sets `Text` and `SelectedMaterial` back to the parameter default. |
| `GeneratorField` state | - | - | `Text`, `SelectedMaterial` ([ObservableProperty], both notify Error and HasError), `Parameter`, `Materials`. |
| `GeneratorFieldGroup` (record) | `Name`, `Fields` | - | A module's fields. |
| `GeneratorParametersViewModel..ctor` | `dialog` (DialogManager?), `model` (ParametricPhantom) - the built-in's parameters, `start` (PhantomDefinition) - phantom the form opens with, `saved` (Phantom?) - saved phantom being changed or null | - | Takes the recipe values from `start` when its recipe is based on `model`, else the model defaults; builds a sorted material choice list from the built-in library, one `GeneratorField` per parameter, groups them by `Parameter.Group`, clears the validation message on any field change and sets the name. |
| `GeneratorParametersViewModel.DialogTitle` / `Subtitle` | - | string | Wording depending on whether `_saved` is null. |
| `GeneratorParametersViewModel.OnNameChanged` | `value` (string) | void | Clears `ValidationMessage`. |
| `GeneratorParametersViewModel.ResetValues` ([RelayCommand]) | - | void | Calls `Reset` on every field. |
| `GeneratorParametersViewModel.Save` ([RelayCommand]) | - | void | Shows the first field error; otherwise collects values by parameter id and `Attempt`s `_model.Build(values, Name, library)` then `PhantomManager.Save` of a `Phantom` (Id of the saved one or 0); sets `SavedPhantomId`; closes with Success when no message. |
| `GeneratorParametersViewModel.Cancel` ([RelayCommand]) | - | void | Closes the dialog. |
| `GeneratorParametersViewModel` state | - | - | Name, ValidationMessage (+HasValidationMessage), SavedPhantomId, Fields, Groups. |

### GroundTruthLines.cs

`ViewModels/Simulation/GroundTruthLines.cs` · 152 lines

Pure builder of the Ground truth tab's rows. Declares `ProtocolFamilyChoice`, `RoiPresetChoice`, `GroundTruthLine`, `GroundTruthGroup` and the static `GroundTruthLines`. It combines the ACR metrics (judged against a `CriteriaTable` for a protocol family), and the raw ROI readings (`TruthRow`) into groups CT number, Uniformity, Noise, Low contrast, Resolution, Slice width. Numbers are formatted with the current culture (display only). No persistence.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ProtocolFamilyChoice` (record) | `Family` (ProtocolFamily), `Label` (string) | - | Picker entry; static `All` holds the five ACR families. |
| `ProtocolFamilyChoice.ForPreset` | `presetName` (string?) | ProtocolFamilyChoice | The family whose label the preset name starts with (case-insensitive); Adult Abdomen when none matches. |
| `RoiPresetChoice` (record) | `Preset` (RoiPreset), `Label` (string) | - | Picker entry; static `All` holds ACR 2017 and 70 % of diameter. |
| `GroundTruthLine` (record) | Label, MeasuredText, TrueText, DifferenceText, LimitText, Detail (strings), RoiId (string?), Window (AcrWindow), Verdict (StudyStateChip?) | - | One row; init-only `Group` and `StartsGroup`. |
| `GroundTruthLine.HasVerdict` / `HasLimit` / `HasDetail` | - | bool | Non-empty tests for the view. |
| `GroundTruthLine.AccessibleName` | - | string | "Label: measured X, true Y" plus the verdict label. |
| `GroundTruthGroup` (record) | `Name`, `Lines` | - | A named group of lines. |
| `GroundTruthLines.Build` | `metrics` (list of AcrMetric), `rows` (list of TruthRow), `table` (CriteriaTable), `family` (ProtocolFamily) | list of GroundTruthGroup | For each test in fixed order: a line per metric of that group, then a line per ROI row of that test not already read by a CT-number metric; nonempty groups get Group/StartsGroup set. Throws if two rows share a Roi id. |
| `GroundTruthLines.Line(AcrMetric, ...)` | `m` (AcrMetric), `rows` (dictionary by ROI id), `table`, `family` | GroundTruthLine | Missing metrics give a "Not measured"/message line (no chip when no noise); low-contrast d' rows get the reported chip and d' hint; otherwise evaluates the criteria for the judged value, shows mean ± SD for CT-number ROIs, builds the limit text (no-limit variants, uniformity and slice-width suffixes) and the verdict chip. |
| `GroundTruthLines.Line(TruthRow)` | `row` (TruthRow) | GroundTruthLine | A reading-only line: mean ± SD HU, expected HU (marked "(estimate)" when not from the reference), ROI area and z, difference, no chip. |
| `GroundTruthLines.Chip` | `outcome` (CriteriaOutcome) | StudyStateChip | Pass, "Pass (must only)", Fail or "No limit" chip with icon and state. |
| `GroundTruthLines.WindowFor` | `test` (TruthTest) | AcrWindow | The display window of a test's ROI (uniformity window for the rest). |
| `GroundTruthLines.Number` | `v` (double?), `unit` (string) | string | "0.0#" current-culture number with unit, or a dash when null/non-finite. |
| `GroundTruthLines.Difference` | `measured`, `truth` (double?), `unit` | string | Signed difference "+x/−x" with unit, or a dash. |
| `GroundTruthLines` constants | - | - | NotMeasured, Dash, DPrimeHint, NoLimitText, ReportedChip, private Order. |

### GroundTruthTabViewModel.cs

`ViewModels/Simulation/GroundTruthTabViewModel.cs` · 450 lines

The Ground truth tab of the study screen. Declares the record `GroundTruthSource` (folder of the reconstruction, the acquisition request, the phantom, preset name, study uid and name) and `GroundTruthTabViewModel` (IDisposable). It reads the reconstruction back from its DICOM folder, measures ROIs and ACR-style metrics (first with spectrum estimates), then runs the noise-free reference image as a background `SimulationJobKind.ReferenceImage` job and measures again with true values. Results are judged against a selectable criteria table and protocol family and shown as groups/lines; ROIs are drawn through callbacks supplied by the study screen. Work only starts once the tab is active. Exports a CSV. No database access; reads DICOM files and the disk stage cache.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `GroundTruthSource` (record) | `Folder` (string), `Request` (CtAcquisitionRequest), `Phantom` (PhantomDefinition), `PresetName` (string?), `StudyUid`, `StudyName` (string, default empty) | - | What the tab measures. |
| `GroundTruthTabViewModel..ctor` | `notify` (Action<string,string,bool>?) - toast sink | - | Stores the notifier; selects the first criteria table, the Adult Abdomen family and the first ROI preset. |
| `RunReference` / `ReadVolume` / `ChooseCsvFile` / `ShowRois` / `ApplyWindow` | - | delegates | Injection points: reference runner (default `DefaultRunReference`), DICOM reader (`SimulationVolumeReader.Read`), CSV save picker (`PickCsvAsync`), ROI drawing and window application set by the study screen. |
| `Tables` / `Families` / `Presets` / `Windows` | - | lists | Static choices from `CriteriaTables.All`, `ProtocolFamilyChoice.All`, `RoiPresetChoice.All`, `AcrWindows.All`. |
| `GroundTruthTabViewModel` state | - | - | SelectedTable, SelectedFamily, SelectedPreset, SelectedLine, HasResults, StatusText, EmptyText, IsWorkingOutTruth, ReferenceProgressText, ErrorText; collections Groups and Lines (ObservableCollection); constant message texts; WorkTask for tests. |
| `HasStatus` / `HasEmptyText` / `HasError` | - | bool | Derived visibility flags (HasEmptyText is true when there are no results and the empty text is non-empty). |
| `CriteriaText` | - | string | "Criteria: table name · family label". |
| `OnHasResultsChanged` | `value` (bool) | void | Raises HasEmptyText. |
| `OnSelectedTableChanged` / `OnSelectedFamilyChanged` | new value | void | Call `Rejudge`. |
| `OnSelectedPresetChanged` | `value` (RoiPresetChoice) | void | When a measurement exists, remeasures with the new ROI preset through `Guarded(MeasureAsync(...))` and stores the task in `WorkTask`. |
| `CancelReference` ([RelayCommand], enabled while working out truth) | - | void | Cancels the reference job's linked token. |
| `Retry` ([RelayCommand], enabled when an error shows) | - | void | Clears the error and runs `LoadAsync` again for the current source; `LoadCoreAsync` measures again when the results shown are not of the current preset and reference (`_shown`), so Retry after a failed measurement measures (A24-04). |
| `OnSelectedLineChanged` | `value` (GroundTruthLine?) | void | Applies the line's window and redraws the ROIs with the line's ROI selected. |
| `IsActive` | - | bool (set-only effect) | Setter latches true once; if a load was pending it starts it. |
| `Load` | `source` (GroundTruthSource?), `emptyText` (string) | Task | Cancels the running work, clears all results and state, shows the empty text for no source or a non-ACR phantom, selects the family from the preset name, defers the work until the tab is active (status text) or starts `LoadAsync`. |
| `CurrentToken` | - | CancellationToken | The token of the current work source, created on demand. |
| `LoadAsync` | `source`, `token` | Task | Runs `LoadCoreAsync` through `AttemptAsync`; a failure message is shown with `Fail`. Never faults. |
| `LoadCoreAsync` | `source`, `token` | Task | When nothing is measured yet: reads the DICOM volume on a worker and measures it (estimates); then makes the reference image if missing; clears the status. Cancellation of the current token is swallowed. |
| `MakeReferenceAsync` | `source`, `measured` (CtImageVolume), `token` | Task<bool> | Shows the working state, creates a linked cancel source, runs `GroundTruth.ReferenceRequest` through `SimulationJobs.RunBackground` with progress forwarding; false when cancelled (shows the cancelled text, Retry offered); otherwise stores the reference and measures again. Always clears `IsWorkingOutTruth`. |
| `ShowProgress` | `p` (PipelineProgress) | void | Computes the whole percent; when it changed (Interlocked) posts "N %" to the UI thread. |
| `Guarded` / `IgnoringCancel` | `work` (Task) | Task | Observe a standalone measurement; failures go to `Fail`, cancellations are ignored. |
| `Fail` | `message` (string) | void | Clears the status and sets `ErrorText` with the failure prefix. |
| `MeasureAsync` | `source`, `measured`, `reference` (CtImageVolume?), `token` | Task | On a worker builds ROIs for the placement and preset, measures them (with spectrum estimates for ROIs with regions) and computes `AcrCtMetrics`; only the newest measurement (version counter) is applied: stores ROI/rows/metrics, `Rejudge`, `HasResults = true`, redraws ROIs. Contains a test hook `BeforeMeasurementShown`. |
| `Rejudge` | - | void | Raises CriteriaText; when metrics exist rebuilds Groups and Lines with `GroundTruthLines.Build` and re-selects the line with the same label. |
| `ApplyWindowPreset` ([RelayCommand], needs HasResults) | `window` (AcrWindow?) | void | Applies the window preset to the image. |
| `ExportCsv` ([RelayCommand], needs HasResults) | - | Task | Through `TryAsync`: asks for a file, writes `Csv()` with a UTF-8 BOM and notifies; failure text "The CSV file could not be written." |
| `Csv` | - | string | Builds the CSV: result lines (quoted display texts), ROI table (invariant numbers) and a criteria footer line. Contains local functions `Q` (quotes a cell) and `F` (invariant 0.### number or empty). |
| `NotifyUser` (override) | `title`, `message`, `success` | void | Uses the injected notifier when present, otherwise the base toast. |
| `DefaultRunReference` | `request`, `progress`, `token` | CtImageVolume | Runs a `PipelineSimulationRunner` with default compute options and the disk stage cache hold; returns the volume. |
| `PickCsvAsync` | `suggested` (string) | Task<string?> | Opens a save-file picker on the main window; local path or null. |
| `Dispose` | - | void | Cancels and disposes the work source and the reference cancel source. |

### IterativeDetails.cs

`ViewModels/Simulation/IterativeDetails.cs` · 62 lines

Static helper producing the Details tab's iterative-reconstruction rows from a reconstruction's fingerprint JSON. Empty for non-iterative methods or unreadable JSON.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `IterativeDetails` (static class) | - | - | Holder of `Preview2DText` and the row builder. |
| `IterativeDetails.Rows` | `fingerprintJson` (string?) | IReadOnlyList<DetailRow> | Parses the JSON; reads the `iterative` object and emits rows Method, Profile (with the 2D preview note), Strength (label through `IterativeMethods.StrengthLabel` when in range), Loops, Sub-slices, Noise ratio against, Strength note, Limited (iterative), Strength table. Returns empty for missing/invalid input; JsonException is swallowed. |
| `IterativeDetails.Text` | `e` (JsonElement), `name` (string) | string? | String property or null. |
| `IterativeDetails.Int` | `e`, `name` | int? | Int32 number property or null. |

### JobsIndicatorViewModel.cs

`ViewModels/Simulation/JobsIndicatorViewModel.cs` · 140 lines

The global jobs indicator of the shell's top bar and its flyout. Declares the row record `JobRow` and `JobsIndicatorViewModel` (IDisposable). It subscribes to the static `SimulationJobs.Changed` event (raised on worker threads, throttled to 10 Hz per job), posts a `Refresh` to the UI thread and rebuilds the visible rows and the pill text. Cancel and Open commands act on `SimulationJobs` and `SimulationNavigator`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `JobRow` (record) | `Info` (SimulationJobInfo), `Steps` (stage steps), `StageText`, `TimeText` (string), `CancelCommand`, `OpenCommand` | - | One flyout row. |
| `JobRow` derived properties | - | various | StudyName, KindLabel, CanOpen (job has a study uid), CancelName/OpenName/AccessibleName (screen-reader text), IsBackground, ShowsStepper, ShowsProgressBar (running background job with progress), Percent (0-100 rounded), ShowsWorking (running and indeterminate). |
| `JobsIndicatorViewModel..ctor` | `studyOnScreen` (Func<string?>) - Uid of the study on screen | - | Subscribes to `SimulationJobs.Changed` and does a first `Refresh`. |
| `OnJobsChanged` | - | void | Posts `Refresh` to the UI thread. |
| `Refresh` | - | void | No-op when disposed. Takes the jobs except foreground jobs of the study on screen, rebuilds the rows with stage steps, stage text and time text, and sets `HasJobs`, `IndicatorText` and `IndicatorTip`. |
| `IsIndeterminate` | `job` (SimulationJobInfo) | bool | True for dose-table jobs (no progress). |
| `TextFor` | `jobs` (list of SimulationJobInfo) | string | Pill text: "Simulation 42 %", "Simulation queued", "Dose table working", "N simulations · 42 %" or "N simulations queued"; empty for none. |
| `Cancel` ([RelayCommand]) | `row` (JobRow?) | void | `SimulationJobs.Cancel(row.Info.Id)`. |
| `Open` ([RelayCommand]) | `row` (JobRow?) | void | Opens the job's study on the Simulation page when the row can open. |
| `Dispose` | - | void | Unsubscribes from `Changed`; later refreshes are ignored. |
| `JobsIndicatorViewModel` state | - | - | `Jobs` (BulkObservableCollection), HasJobs, IndicatorText, IndicatorTip. |

### KernelDetails.cs

`ViewModels/Simulation/KernelDetails.cs` · 109 lines

Static helper for kernel text outside the KernelPicker: the Details tab's kernel rows read from a reconstruction's fingerprint JSON (`reconKernel` object) and the "limited kernel" sentence. Holds a process-wide `ConcurrentDictionary` cache of analytic kernel calibrations keyed by `KernelCalibrator.KeyText`. No persistence.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `KernelDetails` (static class) | - | - | Holder of the helpers and the analytic cache. |
| `KernelDetails.LimitedSentence` | `study` (SimulatedStudy), `settings` (StudySettings) | string? | For a Siemens-style kernel of the study's set-up on its unit: gets (or computes and caches) the analytic calibration for the unit's system MTF and returns its limited sentence; null for generic kernels, non-limited kernels, or when mapping throws InvalidOperationException or ArgumentException. |
| `KernelDetails.LimitedSentenceIn` | `fingerprintJson` (string?) | string? | The sentence built from the fingerprint's reached and target rho50 when its `limited` flag is true; null otherwise. |
| `KernelDetails.Sentence` | `shortName` (string), `reached50`, `target50` (double, lp/cm) | string | "Br69: this unit reaches 50 % MTF at 7.5 lp/cm (Br69 aims at 8.7)" in the current culture. |
| `KernelDetails.Rows` | `fingerprintJson` (string?) | IReadOnlyList<DetailRow> | Empty without a kernel part. Generic kernel: Kernel, reached 50 % and 10 % MTF. Siemens-style: Kernel, Decode line, Scan mode, 50 % MTF (nominal, target, reached), 10 % MTF (target if the kernel is offered), Filter peak gain, Limited kernel sentence, and a Note. |
| `KernelDetails.KernelPart` (private record) | Name, IsSiemensStyle, ShortName, Nominal50, Target50, Reached50, Reached10, PeakGain, Limited | - | Parsed fingerprint kernel part. |
| `KernelDetails.Read` | `json` (string?) | KernelPart? | Parses the JSON; null for blank, non-object, missing `reconKernel` or invalid JSON; missing numbers become NaN. |
| `KernelDetails.Number` | `e` (JsonElement), `name` (string) | double | Number property or NaN. |

### KernelPickerViewModel.cs

`ViewModels/Simulation/KernelPickerViewModel.cs` · 421 lines

The KernelPicker, shared by Reconstruct and the study Set-up's default reconstruction. Declares `KernelTypeChoice`, `KernelSubTypeChoice` and the partial `KernelPickerViewModel` (ObservableObject). It offers a Generic | Siemens-style segmented choice, a typed-name box with parser errors, Type and Sub-type pickers, a resolution-index slider with the unit's limit, and (in the other partial) readouts and an MTF curve. `KernelName` is the stored name; `KernelChanged` is raised after a user pick or a typed usable name, not when a kernel is loaded. A re-entrancy flag `_updating` keeps programmatic changes from raising events. No persistence.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `KernelTypeChoice` (record) | Type, Label, Hint, IsEnabled, Reason | - | Type entry; `Line` (hint or reason), `AccessibleName`, `ToString` = label. |
| `KernelSubTypeChoice` (record) | Letter, Family, Label, Hint, IsEnabled, Reason | - | Sub-type entry with `Line`, `AccessibleName`, `ToString`. |
| `KernelPickerViewModel..ctor` | `unit` (SimulatedUnitDefinition), `recipe` (SimulationRecipe), `kernelName` (string?), `measured` (dictionary?) | - | Builds the unit's kernel catalogue and system MTF, the generic choices and type choices, and shows the stored name (Br40f when blank). Throws on null unit or recipe. |
| `KernelChanged` (event) | - | EventHandler | Raised after a usable user pick or typed name. |
| `KernelPickerViewModel` state | - | - | KernelName, Kernel (read-only); IsEditable, IsSiemensStyle, SelectedGeneric, SelectedType, SubTypeChoices, SelectedSubType, MinIndex, MaxIndex, Index, LimitIndex, ReachableWidth, LimitedWidth, IndexText, IsLimited, NameText, DecodeLine1/2, NameError, Warning; GenericChoices, TypeChoices; constants DefaultSiemensStyle, DefaultGeneric, IndexLargeChange. |
| `FamilyText` / `ShowsGenericBox` / `ShowsGenericText` / `HasLimit` / `LimitText` / `HasDecodeLine1` / `HasDecodeLine2` / `HasNameError` / `HasWarning` / `DecodeInfo` | - | string / bool | Derived text and visibility flags for the view; DecodeInfo concatenates the library notes. |
| `IsGeneric` | get/set (bool) | bool | Inverse of `IsSiemensStyle`; setting it flips the family. |
| `OnIsSiemensStyleChanged` | `value` (bool) | void | A user switch of family chooses the last Siemens-style or last generic kernel. |
| `OnSelectedGenericChanged` | `value` (string?) | void | A user pick of a generic kernel. |
| `OnSelectedTypeChanged` | `value` (KernelTypeChoice?) | void | Keeps the sub-type when the new type has it enabled (else the first enabled) and the rounded index, and chooses the composed name. |
| `OnSelectedSubTypeChanged` | `value` (KernelSubTypeChoice?) | void | Chooses the composed name with the new sub-type. |
| `OnIndexChanged` | `value` (double) | void | Chooses the name with the rounded slider index (clamped to the family's range by `Compose`). |
| `OnNameTextChanged` | `value` (string) | void | Read-only picker: puts the shown kernel back. Otherwise resolves the typed name; a usable one is applied and `KernelChanged` raised, an unusable one keeps the last kernel and shows the error via `ShowError`. |
| `UseMeasured` | `measured` (dictionary) | void | Replaces the wire measurements and refreshes the readouts. Throws on null. |
| `Select` | `kernelName` (string) | void | Shows a stored name without raising `KernelChanged`; unusable names fall back to Br40f and show the error. |
| `ShowError` | `text` (string?), `error` (string?) | void | Sets the name error, the first decode line when the text parses, clears line 2 and warning. |
| `UserChose` | `name` (string) | void | Read-only: re-selects the current kernel. Otherwise resolves, applies and raises `KernelChanged`; an unresolvable name is ignored. |
| `Resolve` | `name` (string?), `error` (out string?) | IReconKernel? | Resolves a name on this unit's catalogue; otherwise returns null with the parser's error and position or a not-offered reason. |
| `Apply` | `kernel` (IReconKernel), `typed` (string?) | void | Under the `_updating` guard: stores the kernel and stored name; for Siemens-style sets family, type, sub-types, index range, limit index, decode lines and warning; for generic sets the generic selection; sets the name box; updates the track and readouts. |
| `UpdateTrack` | - | void | Sets `IsLimited`, `IndexText` ("N" or "N · limited") and the star widths of the reachable and hatched parts of the slider track. |
| `Compose` | `type`, `subType` (char), `index` (int) | string | The kernel text for the pick, index clamped to the family's range, keeping the scan-mode letter. |
| `BuildTypes` | - | IReadOnlyList<KernelTypeChoice> | The five type choices (Body, Head, Quantitative, Ultra-high resolution, Special), disabled with the parser's reason when the unit offers no family of the type. Contains local functions `Reason` and `Choice`. |
| `SubTypesOf` | `type` (SiemensKernelType) | IReadOnlyList<KernelSubTypeChoice> | The sub-types of a type, each enabled when the unit offers the family, else with the parser's reason. |
| `SubTypeHint` | `sub` (char), `type` | string | One-line hint per sub-type letter. |

### KernelPickerViewModel.Readouts.cs

`ViewModels/Simulation/KernelPickerViewModel.Readouts.cs` · 235 lines

Partial of `KernelPickerViewModel`: the readouts and the MTF curve drawing. Declares the record `MeasuredKernel` (wire-measured rho50 and rho10 in lp/cm). Computes analytic calibrations (cached per instance), the unit's system MTF, the highest unlimited index of a family, the text readouts, and SVG path markup for the target and reached MTF, the 50 % and 10 % drop lines and the unreachable-index hatching.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `MeasuredKernel` (record) | `Rho50LpPerCm`, `Rho10LpPerCm` (double) | - | Wire-measured resolution values. |
| `KernelPickerViewModel` readout state | - | - | Constants CurveWidth, CurveHeight, CurveMaxLpPerCm; ReadoutText, TargetText, IsApproximate, LimitedSentence (+HasLimitedSentence), TargetCurve (+HasTarget), ReachedCurve, DropLines, HalfLabelTop, TenthLabelTop, CurveAccessibleName, ReachedLegend; LabelLeft, AxisEndText, static Hatch. |
| `KernelPickerViewModel.SystemOf` | `unit` (SimulatedUnitDefinition), `recipe` (SimulationRecipe) | SystemMtf | The unit's fan-beam geometry with the recipe's views, detector and focal-spot sub-rays as a system MTF (what Siemens-style kernels are calibrated against). Throws on null arguments. |
| `KernelPickerViewModel.CalibrationKeyOf` | `kernel` (SiemensStyleKernel), `system` (SystemMtf) | string | Stage-cache hash key "kernel-calibration" that a fingerprint's `calibrationKey` holds. |
| `KernelPickerViewModel.MeasuredFrom` | `fingerprintJsons` (IEnumerable<string?>) | IReadOnlyDictionary<string, MeasuredKernel> | Collects wire rho50 and rho10 by calibration key from each fingerprint's `reconKernel`; unreadable or incomplete fingerprints are skipped; later fingerprints overwrite earlier ones. |
| `KernelPickerViewModel.AnalyticOf` | `kernel` (SiemensStyleKernel) | KernelCalibration | Analytic calibration, cached per instance by the kernel's short name. |
| `KernelPickerViewModel.LimitOf` | `type` (SiemensKernelType), `subType` (char), `min`, `max` (int) | int? | Highest index in [min, max] that is not limited on this unit (scans down from max); null when max itself is not limited; min when all are limited. Cached by family and range. |
| `KernelPickerViewModel.UpdateReadouts` | - | void | For a Siemens-style kernel: analytic or wire-measured rho50 and rho10, target text, limited sentence. For a generic windowed kernel: reached MTF = window gain times system MTF, first-below 50 % and 10 % levels. Sets the readout text, accessible name, legend and draws the curves. Leaves everything unchanged for other kernel types. |
| `KernelPickerViewModel.DrawCurves` | `target` (Func<double,double>?), `reached` (Func<double,double>), `rho50`, `rho10` (double) | void | Samples 0..16 lp/cm every 0.1, scales to the 272 x 160 box with 8 % headroom, writes path markup for the reached and target lines and the two drop lines, and positions the label tops. Contains local functions `X`, `Y` and `Line`. |
| `KernelPickerViewModel.Point` | `x`, `y` (double) | string | "x,y" with the invariant culture, 2 decimals max. |
| `KernelPickerViewModel.BuildHatch` | - | string | Path markup of diagonal hatch lines every 6 px over a 600 x 24 box. |

### NewStudyViewModel.cs

`ViewModels/Simulation/NewStudyViewModel.cs` · 259 lines

The New Study dialog. Declares `PhantomChoice`, `ModalityOption`, `UnitChoice` and `NewStudyViewModel`. It lists built-in phantoms (latest version of each key) and the user's saved phantoms, all simulated units (built-in and saved) filtered by modality, suggests a name "phantom · unit · d MMM" until the user types one, draws phantom thumbnails in the background and on Create saves a Draft study with snapshots of the chosen phantom and unit (`SimulationManager.CreateStudy`, table of simulated studies) and a random seed. Reads (`PhantomManager.All`, `SimulatedUnitManager.All`) run synchronously in the constructor; saved phantoms and units that are malformed or were saved by a newer version (schema version above this build's) are left out through `SavedDefinitions.TryRead`, and `NewerVersionNote` says how many of the newer ones.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PhantomChoice` (class) | `name`, `json` (string), `builtInKey` (string?), `savedId` (int?) | - | A selectable phantom: Name, Json (the snapshot), BuiltInKey, SavedId; `Source` ("Mine"/"Built-in"), `ThumbnailName`, observable `Thumbnail` (+HasThumbnail). |
| `ModalityOption` (class) | `name` (string), `select` (Action<string>) | - | A modality segment; when `IsSelected` becomes true it calls `select(Name)`. |
| `ModalityOption.OnIsSelectedChanged` | `value` (bool) | void | Reports the selection to the dialog. |
| `UnitChoice` (record) | Name, Modality, Json, BuiltInKey, SavedId | - | A selectable unit; `Source` and `Detail` ("CT · Built-in"). |
| `NewStudyViewModel..ctor` | `dialog` (DialogManager?) | - | Reads phantoms and units (setting `NewerVersionNote`), builds the modality options (selecting the first), selects the first phantom and first unit of that modality, suggests the name and starts the thumbnail drawing task. |
| `NewStudyViewModel` state | - | - | SelectedModality, VisibleUnits, SelectedPhantom, SelectedUnit, Name, ValidationMessage (+HasValidationMessage), CreatedStudyId, ThumbnailsTask; read-only Phantoms, Units, Modalities, HasModalityChoice, NewerVersionNote (+HasNewerVersionNote), DialogTitle, Subtitle. |
| `OnSelectedModalityChanged` | `value` (string?) | void | Refreshes `VisibleUnits` and keeps the selected unit if still visible, else the first. |
| `OnSelectedPhantomChanged` / `OnSelectedUnitChanged` | new value | void | Re-suggest the name. |
| `OnNameChanged` | `value` (string?) | void | Marks the name as edited by the user unless the VM set it; clears the validation message. |
| `SuggestName` | - | void | Unless the user edited the name, sets it from the selected phantom, unit and today's date. |
| `SuggestedName` (internal static) | `phantom`, `unit` (string?), `day` (DateTime) | string | Joins the non-blank parts with " · " and the day as "d MMM" (current culture), cut to `SimulationManager.MaxNameLength`. |
| `CanCreate` | - | bool | A phantom and a unit are selected. |
| `Create` ([RelayCommand]) | - | void | Builds a `SimulatedStudy` (Draft with snapshots, Realistic quality, random seed 1..int.MaxValue), `Attempt`s `SimulationManager.CreateStudy` and closes the dialog with Success when no message. |
| `Cancel` ([RelayCommand]) | - | void | Closes the dialog. |
| `UnitsOf` | `modality` (string?) | IReadOnlyList<UnitChoice> | Units of the modality. |
| `ReadPhantoms` | - | List<PhantomChoice> | Latest version of each built-in phantom key (JSON written with `PhantomJson.Write`), then saved phantoms whose JSON `Readable`. |
| `ReadUnits` | - | List<UnitChoice> | Latest built-in units, then saved units whose parameters JSON is readable as a unit definition (read a second time for the modality). |
| `ModalityName` | `modality` (SimulatedUnitModality) | string | "CT" or the enum name. |
| `Readable<T>` | `json` (string), `read` (Func<string,T>) | bool | True when parsing does not throw InvalidDataException or JsonException. |
| `DrawThumbnailsAsync` | - | Task | For each phantom, asks `SimulationThumbnails.PhantomThumbnailAsync` for a cached/drawn PNG and sets the choice's bitmap. |

### PhantomRow.cs

`ViewModels/Simulation/PhantomRow.cs` · 98 lines

One row of the Phantoms tab: a built-in phantom (by key@version) or a saved one, with its definition, JSON, the parametric model (if the phantom has generator parameters), facts for the preview pane and an axial thumbnail that it disposes. Implements IDisposable.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PhantomRow..ctor` | `definition` (PhantomDefinition), `json` (string), `saved` (Phantom?) | - | Stores them and looks up `ParametricPhantoms.For(definition)`. Throws on null definition. |
| `PhantomRow` plain properties | - | - | Definition, Json, Saved, Parametric, IsBuiltIn, Name, Source, Kind, Description, ThumbnailName, BasedOn (key of the built-in or the saved one's BasedOnKey), constants BuiltInSource, MineSource, QaKind. |
| `RegionCount` / `RegionsText` / `Detail` | - | int / string | Region count of the definition (enumerates `AllRegions` each time), "1 region"/"N regions", "QA · N regions". |
| `Matches` | `filter` (string) | bool | Case-insensitive contains test on name, source and based-on key. |
| `Facts` | - | IReadOnlyList<StudyFact> | Kind, Source, Based on, Modules, Regions, Created by, rebuilt on each get. |
| `Thumbnail` | - | Bitmap? | Observable thumbnail; `HasThumbnail`. |
| `Dispose` | - | void | Clears and disposes the thumbnail bitmap. |

### PhantomsTabViewModel.cs

`ViewModels/Simulation/PhantomsTabViewModel.cs` · 214 lines

The Phantoms tab of the Simulation page (a child view model: dialogs via the page's DialogManager, toasts through `notify`). Lists built-in phantoms then saved ones as `PhantomRow`, shows axial/coronal/sagittal preview slices of the selection, opens the generator parameters form (Edit a Copy for built-ins, Open for own) and deletes own phantoms (`PhantomManager.Delete`). Loads via `Loading.Run("synthetic phantoms", ...)`. Thumbnails and preview bitmaps are disposed on reload, selection change and Dispose.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PhantomsTabViewModel..ctor` | `notify` (Action<string,string,bool>?), `dialog` (DialogManager?) | - | Stores them and loads the list. |
| `PhantomsTabViewModel` state | - | - | Phantoms (BulkObservableCollection), SelectedPhantom, AxialImage, CoronalImage, SagittalImage, ThumbnailsTask, PreviewTask, PhantomSaved event; derived HasSelectedPhantom, IsBuiltInSelected, PrimaryLabel, PrimaryTip, PhantomSummary; constant BuiltInHint. |
| `Reload` ([RelayCommand], public) | - | void | Reads the phantoms again through `Loading.Run`. |
| `ReadPhantoms` | - | List<PhantomRow> | Built-in rows (latest per key) then saved rows whose JSON can be read. |
| `Readable` | `saved` (Phantom) | PhantomDefinition? | Parses a saved phantom through `SavedDefinitions.TryRead`; one that can't be read (malformed, or a newer schema version) is logged and not listed. |
| `ApplyPhantoms` | `rows` (List<PhantomRow>) | void | Disposes the new rows when disposed; else replaces the list, re-selects the previously selected phantom (by saved id or built-in key, else the first row like the Simulated Units tab; A24-14), updates the summary, disposes old rows and starts thumbnail drawing. |
| `Select` | `phantomId` (int) | void | Selects the saved phantom with that id (unchanged when absent). |
| `CanRunPrimary` / `CanDelete` | - | bool | Primary needs a parametric phantom; Delete needs a saved phantom. |
| `Primary` ([RelayCommand]) | - | void | Opens `GeneratorParametersViewModel` in a dialog; on success reloads, selects the saved id and raises `PhantomSaved`. |
| `Delete` ([RelayCommand]) | - | void | Confirms with a destructive dialog (or deletes at once without a dialog), then `DeleteNow`. |
| `DeleteNow` | `saved` (Phantom) | void | `Try` `PhantomManager.Delete`; toast "Phantom deleted"; reloads on success. |
| `OnSelectedPhantomChanged` | `value` (PhantomRow?) | void | Starts `ShowPreviewAsync`. |
| `ShowPreviewAsync` | `row` (PhantomRow?) | Task | Clears the preview, draws the three slices on the thread pool one after another, drops the result if a newer selection or dispose happened, otherwise loads the three bitmaps. |
| `Load` | `path` (string?) | Bitmap? | Loads a PNG via `StudiesTabViewModel.LoadBitmap`. |
| `SetPreview` | `axial`, `coronal`, `sagittal` (Bitmap?) | void | Replaces the three images and disposes the old ones. |
| `DrawThumbnailsAsync` | `rows` | Task | For each row draws/loads its thumbnail; stops when disposed or the row left the list. |
| `NotifyUser` (override) | `title`, `message`, `success` | void | Injected notifier or base toast. |
| `Dispose` | - | void | Marks disposed, invalidates previews, disposes the rows' thumbnails and the preview images. |

### ReconstructionMethodViewModel.cs

`ViewModels/Simulation/ReconstructionMethodViewModel.cs` · 169 lines

Shared method and IR-strength picker used by the Reconstruct dialog (with OS-SART) and the Set-up's default reconstruction (without). Declares `MethodChoice`, `StrengthChoice` and `ReconstructionMethodViewModel`. Offers method hints, a strength list (iterative methods only), preview label/note text and the problem text from `IterativeMethods.Problem` for the chosen kernel and slice thickness. The `Changed` event fires only for user changes, not for `Load`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `MethodChoice` (record) | Method, Label, Hint | - | A method entry; `ToString` is the label. |
| `StrengthChoice` (record) | Strength (int), Label | - | A strength entry such as "3 · ≈ 67 % of FBP noise (water)". |
| `ReconstructionMethodViewModel..ctor` | `includeOsSart` (bool), `method`, `strength` (int) | - | Builds the method list (FBP, optional OS-SART, SAFIRE-style, ADMIRE-style) and loads the values. |
| `ReconstructionMethodViewModel` state | - | - | SelectedMethod, Strengths, SelectedStrength, IsEditable, Problem (+HasProblem); derived Method, Strength, IsIterative, MethodHint, Summary, PreviewLabel (+Has), PreviewNote (+Has), StrengthHintText, PickHintText; constants for the hints and preview texts; `Changed` event. |
| `Load` | `method` (ReconstructionMethod), `strength` (int) | void | Shows the values without raising `Changed`; an out-of-range strength becomes the default; a method not offered shows FBP; rebuilds the strength list. |
| `Check` | `kernel` (string?), `sliceThicknessMm` (double) | void | Sets `Problem` from `IterativeMethods.Problem(Method, kernel, thickness)`. |
| `OnSelectedMethodChanged` | `value` (MethodChoice?) | void | Unless loading: rebuilds the strengths and raises `Changed`. |
| `OnSelectedStrengthChanged` | `value` (StrengthChoice?) | void | Remembers the strength and (unless loading) raises `Changed`. |
| `SelectStrengths` | - | void | Builds the strength items of the method's profile (empty for FBP and OS-SART), selects the kept strength and raises Strength and Summary, with the loading flag held. |

### ReconstructionRow.cs

`ViewModels/Simulation/ReconstructionRow.cs` · 36 lines

Record for a row of the study screen's Reconstructions list (a simulated reconstruction with default flag, folder, whether the DICOM folder exists, stored parameters JSON and a created-at text). Built off the UI thread because it touches the disk.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReconstructionRow` (record) | Id, Uid, Name, IsDefault, Folder, HasFiles, ParametersJson, CreatedText | - | Row data; init-only `Detail` and `Settings` are filled once the settings are known. |
| `ReconstructionRow.From` | `reconstruction` (SimulationReconstruction), `store` (SimulationStore) | ReconstructionRow | Resolves the reconstruction's folder, checks it exists and formats the local creation time "d MMM yyyy HH:mm". |
| `StatusText` / `HasStatus` / `AccessibleName` | - | string / bool | "Files missing", "Default" or empty; screen-reader name with ", default" and ", files missing". |

### ReconstructViewModel.cs

`ViewModels/Simulation/ReconstructViewModel.cs` · 201 lines

The Reconstruct dialog: edits a `ReconstructionSettings` (method with IR strength through `ReconstructionMethodViewModel`, kernel through the shared `KernelPickerViewModel`, OS-SART iterations, subsets and total-variation weight, image matrix, field of view, slice thickness and increment). It validates continuously into `Current` (null while invalid) and `ValidationMessage`, previews the name the new reconstruction will get (`NameAgainst(original)`) and whether the slices change. Reconstruct stores `Result` and closes; the caller starts the job. Numbers are typed and parsed with the current culture. No persistence.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReconstructViewModel..ctor` | `start` (ReconstructionSettings) - values shown, `original` (ReconstructionSettings) - the reconstruction on screen to compare against and take unused values from, `dialog` (DialogManager?), `kernelPicker` (KernelPickerViewModel?), `sliceRangeMm` (double, the study's slice range; the increment's slice count is checked over it), `physicsNotice` (string?, `SimulationPhysicsVersion.Notice`) | - | Throws on null settings. Creates the method picker (OS-SART offered), subscribes to picker changes (kernel picker sets `Kernel`, method picker revalidates), fills the text fields from `start` using the current culture and validates. |
| `ReconstructViewModel` constants | - | - | MinFieldOfViewMm 50, MaxFieldOfViewMm 500, MinSliceMm 0.5, MaxSliceMm 20, MaxIncrementMm (the Set-up's widest spacing). |
| `ReconstructViewModel` state | - | - | Kernel, Iterations, Subsets, IsTotalVariation, TvWeight, Matrix, FieldOfView, SliceThickness, SliceIncrement, ValidationMessage (+HasValidationMessage, notifies Reconstruct), NamePreview, SliceCountText ("Makes 12 slices of 512² (about 6 MB of images)."), ChangesSlices; read-only PhysicsNotice (+HasPhysicsNotice), DialogTitle, Subtitle, MethodPicker, KernelPicker, HasKernelPicker, Matrices, IsOsSart, IsFbp, Result, Current. |
| `OnMethodChanged` | - | void | Raises IsOsSart and IsFbp and validates. |
| `OnKernelChanged` ... `OnSliceIncrementChanged` (9 partial methods) | new value | void | Each revalidates. |
| `Validate` | - | void | Checks, in order, iterations, subsets, TV weight (OS-SART only), field of view, slice thickness, increment, then the slice cap over the study's range (`StudySettings.SliceCountProblem`, M08-3); asks the method picker to check the kernel and thickness; builds `Current` from the typed values (non-OS-SART keeps the original iterations, subsets and TV weight) or null; sets the validation message, name preview, `SliceCountText` and `ChangesSlices`. |
| `SliceText` (private) | `slices`, `matrix` | string | The slice count and the series' size on disk at 16 bits per pixel. |
| `TryInt` | `text` (string), `min`, `max` (int), `value` (out int) | bool | Parses with the current culture and range-checks. |
| `TryDouble` | `text` (string), `min`, `max` (double), `value` (out double) | bool | Parses with the current culture and range-checks. |
| `CanReconstruct` | - | bool | `Current` is not null. |
| `Reconstruct` ([RelayCommand]) | - | void | Stores `Current` in `Result` and closes the dialog with Success. |
| `Cancel` ([RelayCommand]) | - | void | Clears `Result` and closes. |

### SavedDefinitions.cs

`ViewModels/Simulation/SavedDefinitions.cs` · 53 lines

Internal static helper shared by the New Study dialog and the Phantoms and Simulated Units tabs for reading a saved phantom or simulated unit definition.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TryRead<T>` | `json`, `read` (Func<string,T>), `kind`, `name` (string), `newer` (out bool) | T? | Returns the definition, or null after logging one warning when it is malformed (InvalidDataException, JsonException) or saved by a newer version (SchemaVersionException; `newer` is then true). |
| `NewerNote` | `phantoms`, `units` (int) | string? | The note "N saved phantoms and M saved simulated units were made by a newer version of Olympus and can't be offered here. Update Olympus to use them."; null when both are 0. |
| `Skipped<T>` | `kind`, `name` (string), `e` (Exception) | T? | Logs the warning and returns null. |

### SimulatedUnitRow.cs

`ViewModels/Simulation/SimulatedUnitRow.cs` · 88 lines

One row of the Simulated Units tab: a built-in or saved unit with its definition, JSON, physics defaults and group heading, plus preview facts.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SimulatedUnitRow..ctor` | `definition` (SimulatedUnitDefinition), `json` (string), `physics` (SimulatedUnitPhysics), `saved` (SimulatedUnit?) | - | Stores them; throws on null definition. |
| `SimulatedUnitRow` plain properties | - | - | Definition, Json, Physics, Saved, IsBuiltIn, Name, Modality, Source, BasedOn, Detail ("CT · Based on"), init-only GroupHeading, StartsGroup. |
| `Parameters` | - | IReadOnlyList<StudyFact> | Preview facts of a CT unit (tube voltage and range, mAs and rotation, detector, quarter offset, fan and views, distances, scan field, filtration, bowtie, grid); empty for non-CT. Built on each get with the current culture. |
| `PhysicsFacts` | - | IReadOnlyList<StudyFact> | Scatter model, scatter correction, bone correction and noise as Off/On/labels. |

### SimulatedUnitsTabViewModel.cs

`ViewModels/Simulation/SimulatedUnitsTabViewModel.cs` · 165 lines

The Simulated Units tab of the Simulation page (a child view model: dialogs through the page's DialogManager, New Study and toasts through delegates). Lists built-in units (latest of each key, default physics) then the user's saved units, each group's first row carrying a heading ("Built-in (N)", "Mine (N)"); shows a preview for the selection; New Simulated Unit, Edit (own) or Edit a Copy (built-in) open `EditSimulatedUnitViewModel`; Delete removes an own unit through `SimulatedUnitManager.Delete`. Loads via `Loading.Run("simulated units", ...)`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SimulatedUnitsTabViewModel..ctor` | `newStudy` (Action), `notify` (Action<string,string,bool>?), `dialog` (DialogManager?) | - | Stores the delegates and loads the list. |
| `SimulatedUnitsTabViewModel` state | - | - | Units (BulkObservableCollection), SelectedUnit; derived HasSelectedUnit, EditLabel, EditTip, UnitSummary; event UnitSaved; constant StarterUnitKey ("generic-ct-64"). |
| `Reload` ([RelayCommand], public) | - | void | `Loading.Run` of `ReadUnits` and `ApplyUnits`. |
| `ReadUnits` | - | List<SimulatedUnitRow> | Built-in rows with default physics and a "Built-in" heading on the first, then saved units whose parameters JSON is readable (physics from `SimulatedUnitPhysics.FromJson`) with a "Mine" heading on the first. |
| `Heading` | `group` (string), `count` (int) | string | "Group (count)". |
| `Readable` | `saved` (SimulatedUnit) | SimulatedUnitDefinition? | Parses the saved definition through `SavedDefinitions.TryRead`; one that can't be read (malformed, or a newer schema version) is logged and not listed. |
| `ApplyUnits` | `rows` (List<SimulatedUnitRow>) | void | Replaces the list, re-selects the previous unit (by saved id or built-in key) or else the first row, updates the summary. |
| `Select` | `unitId` (int) | void | Selects the saved unit with that id (unchanged when absent). |
| `NewUnit` ([RelayCommand]) | - | void | Opens the dialog for a new unit starting from the selected unit, else the generic 64-slice CT, else the first row; does nothing without a start. |
| `Edit` ([RelayCommand], needs a selection) | - | void | Opens the dialog for the selected unit (changes an own unit or saves a copy of a built-in). |
| `Show` | `form` (EditSimulatedUnitViewModel) | void | Shows the dialog; on success reloads, selects the saved id and raises `UnitSaved`. No-op without a dialog manager. |
| `CanDelete` | - | bool | An own unit is selected. |
| `Delete` ([RelayCommand]) | - | void | Confirms with a destructive dialog (or deletes at once without a dialog manager). |
| `DeleteNow` | `saved` (SimulatedUnit) | void | `Try` `SimulatedUnitManager.Delete`; toast; reloads on success. |
| `NewStudy` ([RelayCommand]) | - | void | Calls the injected New Study delegate. |
| `NotifyUser` (override) | `title`, `message`, `success` | void | Injected notifier or base toast. |

### SimulationCommands.cs

`ViewModels/Simulation/SimulationCommands.cs` · 104 lines

Declares the record `SimulationCommand` and the class `SimulationCommands`: the registry of every command of the study screen with the states in which a workspace must show a control for it. Layout-parity tests render each workspace in each state and compare the visible commands with `ShownIn`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SimulationCommand` (record) | `Name` (string), `Command` (ICommand), `ShownIn` (Func<SimulatedStudyState,bool>) | - | One command and the states that show it; init-only `When` (Func<StudyScreenViewModel,bool>?) adds a further screen condition. |
| `SimulationCommands..ctor` | `study` (StudyScreenViewModel) | - | Builds `All` from the study's commands (Back, Primary, Set-up section, Focus Image, workspace switching, hint, browser, Preview Image, job Cancel, Acquire Again, Copy Details, Reconstruct, reconstruction list commands, Ground truth commands, Details copy, failed-reconstruction commands, side-panel tab, window preset, Export DICOM, Open in DICOM Viewer, Rename, Duplicate, Delete). Throws on null. |
| `SimulationCommands.Always` | `state` (SimulatedStudyState) | bool | True. |
| `SimulationCommands.All` | - | IReadOnlyList<SimulationCommand> | Every command. |
| `SimulationCommands.ShownIn` | `state` (SimulatedStudyState) | IReadOnlyList<ICommand> | Distinct commands whose state predicate and `When` condition hold. |

### SimulationViewModel.cs

`ViewModels/Simulation/SimulationViewModel.cs` · 184 lines

The Simulation page view model (PageViewModel, IDisposable; physics tools). Owns the page's DialogManager (New Study, Generator Parameters and Edit Simulated Unit dialogs registered), the three tab view models (Studies, Phantoms, Units) and the full-width study screen (`OpenStudy`). Handles navigation between tabs and the study screen, Ctrl+1..3, Ctrl+N, F5 and Enter shortcuts, and "open then run" for the Studies tab's Reconstruct and Export DICOM.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SimulationViewModel..ctor` | - | - | Sets the page name, creates the dialog manager and registers the three dialogs, and creates the three tab view models wired to `Open`, `NewStudy`, `NotifyUser` and `OpenAndRun`. |
| `SimulationViewModel` state | - | - | Toast, SelectedTab, OpenStudy (+IsStudyOpen), RunTask; read-only Dialog, Studies, Phantoms, Units; constants StudiesTab, PhantomsTab, UnitsTab, Lead; `Toasts` override. |
| `Open` | `studyId` (int) | void | Closes the study on screen, creates a `StudyScreenViewModel`, subscribes to its back and open-study requests and shows it. |
| `OpenAndRun` | `studyId` (int), `action` (StudyScreenAction) | void | Opens the study and starts `RunWhenLoadedAsync`. |
| `RunWhenLoadedAsync` | `study`, `action` | Task | Through `TryAsync`: awaits the study's load; if it is still on screen executes Reconstruct or Export DICOM when it can execute, else toasts why not. |
| `NewStudy` | - | void | Creates `NewStudyViewModel` and shows it; on Create reloads the Studies tab, selects and opens the new study. |
| `ShowTab` ([RelayCommand]) | `index` (string?) | void | Parses 0-2 with the invariant culture; leaves an open study first; selects the tab. |
| `NewStudyFromKeys` ([RelayCommand]) | - | void | New Study unless a study is on screen. |
| `Refresh` ([RelayCommand]) | - | void | Reloads the open study, else the selected tab's list. |
| `OpenSelected` ([RelayCommand]) | - | void | Executes the Studies tab's Open for the selected study on the Studies tab only. |
| `OnBackRequested` / `OnOpenStudyRequested` | event args | void | Back to Studies / open another study. |
| `BackToStudies` | - | void | Closes the study, selects the Studies tab, reloads it and selects the study that was open. |
| `CloseStudy` | - | void | Unsubscribes, clears `OpenStudy` and disposes the study. |
| `Dispose` | - | void | Closes the study and disposes the Studies and Phantoms tabs. |

### StudiesTabViewModel.Actions.cs

`ViewModels/Simulation/StudiesTabViewModel.Actions.cs` · 93 lines

Partial of `StudiesTabViewModel`: the ⋯ menu of the preview pane. Declares the enum `StudyScreenAction` (Reconstruct, ExportDicom) and the row actions Reconstruct…, Export DICOM…, Open in DICOM Viewer, Duplicate and Delete. Reconstruct and Export run on the study screen: the page opens the study and runs the command there.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `StudyScreenAction` (enum) | - | - | Reconstruct, ExportDicom. |
| `OpenInViewer` | - | Func<IReadOnlyList<string>, Task> | Opens image folders in a read-only viewer window (`DicomViewerWindow.OpenSimulatedAsync`); tests replace it. |
| `MoreEntries` | - | IReadOnlyList<StudyMenuEntry> | The ⋯ entries in order. |
| `InitRowActions` | `openAndRun` (Action<int,StudyScreenAction>?) | void | Stores the delegate and builds the entries. |
| `RaiseRowActions` | - | void | Re-evaluates the four row commands. |
| `CanReconstructSelected` | - | bool | A delegate exists and the selection is Complete with raw data on this computer. |
| `ReconstructSelected` ([RelayCommand]) | - | void | Asks the page to open the study and run Reconstruct. |
| `HasSelectedImages` / `CanExportSelected` | - | bool | The selection has a reconstruction folder (and a delegate for export). |
| `ExportSelected` ([RelayCommand]) | - | void | Asks the page to open the study and run Export DICOM. |
| `OpenSelectedInViewer` ([RelayCommand]) | - | Task | Through `TryAsync` opens the default reconstruction folder in the viewer. |
| `DuplicateSelected` ([RelayCommand]) | - | void | `Try` `SimulationManager.Duplicate`; on success reloads and selects the copy. |

### StudiesTabViewModel.cs

`ViewModels/Simulation/StudiesTabViewModel.cs` · 352 lines

Main part of the partial `StudiesTabViewModel` (ViewModelBase, IDisposable): the Simulation page's Studies tab. A worklist of simulated studies (newest first) with thumbnails, a text filter, a selection that drives a live preview pane (see the Preview partial), a storage footer with the cache quota warning, a first-run hero, and Delete / Delete Raw Data with confirmation. Loads through `Loading.Run("simulated studies", ...)`: the database read (`SimulationManager.All` plus `Reconstructions` per study) and the per-study folder checks run on the calling thread; the cache folder walk (`CacheSizes`) runs on the thread pool. Open, New Study and Open-and-run leave through delegates.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `StudiesTabViewModel..ctor` | `open` (Action<int>), `newStudy` (Action), `notify` (Action<string,string,bool>?), `dialog` (DialogManager?), `openAndRun` (Action<int,StudyScreenAction>?) | - | Stores the delegates, sets up the ⋯ menu entries, creates the active preview pane, forwards `Loading` changes to the list-state flags and loads the studies. |
| `StudiesTabViewModel` state | - | - | Studies (BulkObservableCollection), SelectedStudy (+HasSelectedStudy), FilterText (+IsFiltering), StorageText, QuotaWarning (+HasQuotaWarning), HeroImage (+HasHeroImage), ThumbnailsTask, SizesTask; derived HasNoStudies, NoMatches, StudySummary; constants HeroPhantomKey, FirstRunText. |
| `ReadResult` (private record) | Rows, ReconstructionBytes, RawBytes | - | What a read returns: the rows and the database's byte totals. |
| `Reload` ([RelayCommand], public) | - | void | Reads again through `Loading.Run`. |
| `ReadStudies` | - | ReadResult | Reads every study's reconstructions once (`SimulationManager.ReconstructionsByStudy`, WP-23, A24-15); for every study: takes its reconstructions, sums reconstruction and raw bytes, picks the default (else first) reconstruction folder if it exists on disk and whether the raw data is on this computer, and builds a `StudyRow`. |
| `StorageLine` (internal static) | `studies` (int), `cacheBytes`, `reconstructionBytes`, `rawBytes` (long) | string | "14 studies · 3.2 GB · raw data 1.1 GB (not backed up)". |
| `RefreshSizesAsync` | `studies` (int), `reconstructionBytes`, `rawBytes` (long) | Task | Walks the cache on the thread pool, then (unless disposed or superseded) sets the footer text and quota warning. |
| `CacheSizes` | `store` (SimulationStore), `quota` (long) | (long Cache, string? Warning) | Cache size and quota warning; IO and access errors are logged and give (0, null). |
| `ApplyStudies` | `result` (ReadResult) | void | Disposes the rows when disposed; else swaps in the rows, shows a placeholder footer, starts size and thumbnail work, applies the filter (keeping the selection by id), disposes old rows and draws the hero when there are no studies. |
| `OnFilterTextChanged` / `ApplyFilter` | `value` / `keepSelected` (int?) | void | Filters rows by `StudyRow.Matches` (trimmed text), replaces the list, restores the selection and raises list-state flags. |
| `RaiseListState` | - | void | Raises HasNoStudies, NoMatches and StudySummary. |
| `Select` | `studyId` (int) | void | Clears the filter when it hides the study, then selects it (unchanged when absent). |
| `ClearFilter` ([RelayCommand]) | - | void | Clears the filter text. |
| `Open` ([RelayCommand], needs a selection) | `row` (StudyRow?) | void | Opens the given row or the selected one via the delegate. |
| `NewStudy` ([RelayCommand]) | - | void | Calls the New Study delegate. |
| `Delete` ([RelayCommand]) | - | void | Confirms with a destructive dialog (immediate without a dialog manager), then `DeleteNow`. |
| `CanDeleteRawData` | - | bool | The selected study allows raw-data deletion. |
| `DeleteRawData` ([RelayCommand]) | - | void | Confirms (mentioning the size freed) then `DeleteRawDataNow`. |
| `DeleteRawDataNow` / `DeleteNow` | `row` (StudyRow) | void | `Try` `SimulationManager.DeleteRawData` / `Delete`, toast, reload on success. |
| `DrawThumbnailsAsync` | `rows` (IReadOnlyList<StudyRow>) | Task | For rows with a reconstruction folder and uid, draws or finds the study thumbnail on the thread pool and sets the bitmap; stops when disposed or the list was replaced. |
| `DrawHeroAsync` | - | Task | Draws/loads the ACR phantom thumbnail for the first-run hero. |
| `LoadBitmap` (internal static) | `path` (string) | Bitmap? | Loads a PNG; IO, access or argument errors are logged and give null. |
| `NotShown` | `path`, `e` | Bitmap? | Logs a warning, returns null. |
| `NotifyUser` (override) | `title`, `message`, `success` | void | Injected notifier or base toast. |
| `Dispose` | - | void | Marks disposed, disposes the preview pane, all rows and the hero image. |

### StudiesTabViewModel.Preview.cs

`ViewModels/Simulation/StudiesTabViewModel.Preview.cs` · 78 lines

Partial of `StudiesTabViewModel`: the preview pane's live image viewer. The selected study's default reconstruction is scanned (`DicomSeriesLoader.ScanAsync`) and the series with most frames is loaded into the tab's single `ViewerPaneViewModel`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Pane` / `HasPreviewImages` / `PreviewTask` | - | - | The live pane, whether it shows images, and the load task (tests). |
| `OnSelectedStudyChanged` | `value` (StudyRow?) | void | Starts the observed preview load and re-evaluates the row commands. |
| `ShowPreviewObservedAsync` | `row` (StudyRow?) | Task | Runs `ShowPreviewAsync` through `TryAsync`; a failure toasts and shows the empty state. |
| `ShowPreviewAsync` | `row` (StudyRow?) | Task | Empty state when the row has no folder; otherwise scans the folder, deletes any temporary folders, drops the result if superseded or disposed, and loads the largest series into the pane. |
| `DeleteTempFolders` / `TryDeleteFolder` | `scan` (SeriesScanResult) / `folder` (string) | void | Deletes temp folders a scan made; IO errors are logged. |
| `DisposePreview` | - | void | Invalidates pending previews and disposes the pane. |

### StudyDetails.cs

`ViewModels/Simulation/StudyDetails.cs` · 117 lines

Static builder of the Details tab's lines. Declares the record `DetailRow` and the static `StudyDetails`: the recipe lines of the study and shown reconstruction, and the readable fingerprint (recipe, seed, kernel and iterative rows, stages with backend and cache hits, scatter, library, physics data version, platform). Pure: input is stored JSON and the study; unreadable JSON yields no rows.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DetailRow` (record) | `Label`, `Value` (string) | - | One line of the Details tab. |
| `StudyDetails.Recipe` | `study` (SimulatedStudy), `settings` (StudySettings?), `shown` (ReconstructionRow?) | IReadOnlyList<DetailRow> | Phantom and unit names, technique and collimation (when settings exist), quality, the shown reconstruction (name, method, image, files or "Not on this computer") and acquisition and reconstruction durations. Throws on null study. |
| `StudyDetails.Fingerprint` | `json` (string?) | IReadOnlyList<DetailRow> | Parses the fingerprint: recipe, seed, `KernelDetails.Rows`, `IterativeDetails.Rows`, one row per stage ("Skipped" or backend, operator and version, cache hit, placeholder), the scatter model and the range of histories per view and smoothing sigma, library version, physics data version (the study's recorded one beside this copy's when they differ, or "Not recorded") and platform. Empty for blank, non-object or invalid JSON. |
| `StudyDetails.Text` | `rows` (IEnumerable<DetailRow>) | string | "Label: value" lines joined by newlines, for Copy. |
| `StudyDetails.Backend` | `backend` (string?) | string | "CPU", "GPU", "?" or the text. |
| `StudyDetails.Str` | `e` (JsonElement), `name` (string) | string? | String (or raw text of a non-string) property, null when absent. |
| `StudyDetails.Bool` | `e`, `name` | bool | True only for a JSON true. |
| `StudyDetails.Numbers` | `e`, `name` | IEnumerable<double> | Numeric elements of an array property, or empty. |

### StudyRow.cs

`ViewModels/Simulation/StudyRow.cs` · 141 lines

A row of the Studies list and the study browser. Declares `StudyRow` (ObservableObject, IDisposable), the record `StudyFact` and the static `SimulationSizes`. A row holds the study, its reconstructions, the default reconstruction's folder (null when not on this computer), whether the raw data file is present, precomputed Detail, Chip and Created texts, and a disposable thumbnail bitmap.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `StudyRow..ctor` | `study` (SimulatedStudy), `reconstructions` (list?), `reconstructionFolder` (string?), `rawDataOnComputer` (bool, default true) | - | Stores the data and computes `Detail` (phantom · unit), `Chip` (state chip) and `Created` once. Throws on null study. |
| `StudyRow.From` | `study` (SimulatedStudy) | StudyRow | Row without reconstructions (browser, tests). |
| `StudyRow` plain properties | - | - | Study, Id, Uid, Name, Detail, Chip, Created, Reconstructions, RawDataOnComputer, ReconstructionFolder, HasReconstructions, RawDataNotOnThisComputerText constant. |
| `RawDataNotOnThisComputer` / `CanDeleteRawData` | - | bool | Complete study without / with its raw data on this computer. |
| `ThumbnailName` / `Thumbnail` / `HasThumbnail` | - | string / Bitmap? / bool | Thumbnail (observable) and its accessible name. |
| `Matches` | `filter` (string) | bool | Case-insensitive match against name, detail and state chip label. |
| `Facts` | - | IReadOnlyList<StudyFact> | Quality, seed, duration, raw data size or "not on this computer", number of reconstructions, created by, created. |
| `ReconstructionNames` | - | IReadOnlyList<string> | Names with "(default)" marked. |
| `SubtitleText` | - | string | Recipe parts joined by " · "; leaves out parts the study's name already contains. Recomputes `StudyStates.RecipeOf` on each get. |
| `Dispose` | - | void | Clears and disposes the thumbnail. |
| `StudyFact` (record) | Label, Value | - | A label and value of the preview facts. |
| `SimulationSizes.Duration` | `seconds` (double) | string | A measured duration: "12 s" or "1 min 5 s", whole seconds first; shared by the Studies preview and the Details tab. |
| `SimulationSizes.Size` | `bytes` (long) | string | GiB with one decimal from 1 GiB, else MiB with two decimals below 0.1 MiB (when non-zero) or one decimal; current culture. |

### StudyScreenViewModel.Actions.cs

`ViewModels/Simulation/StudyScreenViewModel.Actions.cs` · 266 lines

Partial of `StudyScreenViewModel`: the study actions (⋯ menu: Open in DICOM Viewer, Rename, Duplicate, Delete), the autosaved notes and Export DICOM. Notes are saved through a `DraftAutosave<string>` polled by a 250 ms `DispatcherTimer`; every write goes through `SimulationManager` (SaveNotes, Rename, Duplicate, Delete) wrapped in `Try`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ChooseExportFolder` / `OpenInViewer` | - | delegates | Folder picker for export (main window) and read-only viewer opener; tests replace them. |
| `Actions state` | - | - | HasReconstructionFiles; Notes, IsNotesExpanded, IsRenaming, RenameText, IsExporting, ExportProgressText, ExportPercent; ExportTask; private `_dialog`, `_notesAutosave`, `_notesTimer`, `_loadingNotes`, `_reconstructionFolder`, `_reconstructionName`. |
| `AddActionEntries` | - | void | Adds Reconstruct…, Open in DICOM Viewer, Rename, Duplicate and Delete to the ⋯ menu. |
| `ApplyActions` | `study` (SimulatedStudy), `folder` (string?), `reconstructionName` (string) | void | Stores the shown reconstruction's folder and name, refreshes the export and open commands, and (unless typed notes are pending) loads the stored notes without triggering autosave. |
| `OnNotesChanged` | `value` (string?) | void | Unless loading, disposed or missing: queues the text in the autosave and starts the timer (created on demand). |
| `FlushNotes` | - | void | Saves pending notes now. |
| `SaveNotesNow` | `notes` (string) | void | Stops the timer and `Try`s `SimulationManager.SaveNotes`. |
| `StartRename` ([RelayCommand]) | - | void | Shows the name as a text box (when the study is present). |
| `CommitRename` ([RelayCommand]) | - | void | Ends renaming; a blank or unchanged name does nothing; else `Try` `SimulationManager.Rename` and updates `Name`. |
| `CancelRename` ([RelayCommand]) | - | void | Ends renaming leaving the name. |
| `IsPresent` | - | bool | The study is not missing. |
| `Duplicate` ([RelayCommand]) | - | void | Flushes notes and the set-up, `Try`s `SimulationManager.Duplicate`, and asks the page to open the copy. |
| `Delete` ([RelayCommand]) | - | void | Refused with a toast while running or while any acquisition/reconstruction job exists; otherwise confirms with a dialog (immediate without one) and calls `DeleteNow`. |
| `DeleteNow` | - | void | `Try`s `SimulationManager.Delete`; only when it succeeded are the pending notes and set-up autosaves cancelled (and the set-up timer stopped) and Back called; a refused or failed delete leaves typed text waiting to be saved. |
| `CanExport` | - | bool | Files exist and no export runs. |
| `ExportDicom` ([RelayCommand]) | - | Task | Starts `ExportDicomAsync` and stores it in `ExportTask`. |
| `ExportDicomAsync` | - | Task | Asks for a destination folder, then (through `TryAsync`) copies the default reconstruction with progress into a new "study – reconstruction" folder via `ExportSimulationStudy.ExportAsync`; toasts the target; always clears `IsExporting`. |
| `CanOpenInViewer` / `OpenInDicomViewer` ([RelayCommand]) | - | bool / Task | Opens the reconstruction folder in the read-only viewer through `TryAsync`. |
| `PickExportFolderAsync` | - | Task<string?> | Folder picker on the main window, first local path or null. |
| `DisposeActions` | - | void | Flushes notes and stops/clears the timer. |

### StudyScreenViewModel.Browser.cs

`ViewModels/Simulation/StudyScreenViewModel.Browser.cs` · 51 lines

Partial of `StudyScreenViewModel`: the study browser (a rail or panel listing every study, the one on screen marked, in the Ribbon and Instrument workspaces). Declares the record `StudyBrowserRow`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `StudyBrowserRow` (record) | `Row` (StudyRow), `IsCurrent` (bool) | - | A browser entry; `Name`, `Chip` pass through, `Tip` is "Open name" or "name: on screen". |
| `BrowserStudies` | - | BulkObservableCollection<StudyBrowserRow> | The rows, read with the study. |
| `IsStudyBrowserExpanded` / `OpenStudyRequested` | - | bool / event | Expanded flag (starts collapsed) and the event asking the page to open another study. |
| `ToggleStudyBrowser` ([RelayCommand]) | - | void | Flips the expanded flag. |
| `OpenBrowserStudy` ([RelayCommand]) | `row` (StudyBrowserRow?) | void | Raises `OpenStudyRequested` for another study; nothing for the current one or null. |
| `ApplyBrowser` | `rows` (IReadOnlyList<StudyRow>) | void | Replaces the browser rows, marking the one whose id is `StudyId`. |

### StudyScreenViewModel.cs

`ViewModels/Simulation/StudyScreenViewModel.cs` · 242 lines

Core of the study screen view model (ViewModelBase, IDisposable): one simulated study shown full width. Declares `StudyMenuEntry` (⋯ menu entry: header, command, destructive flag) and the partial class's core: read and apply of the study, state, name, message, primary action, recipe parts, ⋯ entries, the hosted read-only `DicomViewerViewModel` (owned and disposed here), and events `BackRequested`, `OpenStudyRequested`. It reads through `Loading.Run("the simulated study", ...)`: all studies (for the browser), the study, its unit's physics, reconstructions and raw-data presence.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `StudyMenuEntry` (record) | Header, Command, IsDestructive | - | A ⋯ menu entry. |
| `StudyScreenViewModel..ctor` | `studyId` (int), `notify` (Action<string,string,bool>?), `settings` (UserSimulationSettings?), `dialog` (DialogManager?) | - | Creates the hosted viewer with read-only options, loads the account's settings, workspace, hint and auto-preview flag, the Set-up view model, workspace choices, ⋯ entries, Ground truth tab, command registry, subscribes to job events, starts the benchmark and starts `Load`. |
| `HostedViewerOptions` | - | ViewerHostOptions | Read-only, nothing saved, in page, full chrome. |
| `StudyScreenViewModel` state | - | - | State (notifies chip, primary, lock and preview properties and commands), Name, Message, IsMissing, RequestedSetupSection, SelectedSidePanelTab; StudyId, Viewer, Commands, LoadTask, ViewerTask, RecipeParts, MoreEntries (+HasMoreEntries), StudyUid. |
| `Chip` | - | StudyStateChip | The job chip while running, else the files-missing chip, else the state's chip. |
| `Primary` / `PrimaryLabel` / `HasPrimary` / `HasMessage` | - | StudyPrimary / string / bool | The header Primary by state (a Complete study with missing files offers Reconstruct or Acquire Again), its label, whether there is one, and whether the error message shows for Failed/Interrupted. |
| `Load` | - | Task | Reads the study again through `Loading.Run`. |
| `ReadResult` (private record) | Study, Folder, ReconstructionName, Browser, UnitPhysics, Reconstructions, HasRawData | - | What a read returns. |
| `Read` | `id` (int) | ReadResult | Loads all studies as browser rows, the study, a saved unit's physics, and (for Complete) the reconstruction rows, the default one's folder and whether raw data exists. |
| `Apply` | `result` (ReadResult) | void | Unless disposed: updates the browser, IsMissing, name, state, message and recipe, then `ApplyActions`, `ApplySetup`, `ApplyReconstructions`, refreshes the job, starts the first preview and opens the default reconstruction in the viewer (observed through `TryAsync`). |
| `Back` ([RelayCommand]) | - | void | Raises `BackRequested`. |
| `RunPrimary` ([RelayCommand]) | - | void | Executes the matching command: Export DICOM, Reconstruct, Acquire Again or Acquire (Retry too) when it can run. |
| `OpenSetupSection` ([RelayCommand]) | `section` (string?) | void | Leaves Focus Image, selects the Set-up tab and asks the panel to scroll to the section (set to null first so the same section asks again). |
| `SetupSectionControlName` | `section` (string) | string | Control name of a recipe part's section (phantom to Placement, unit/technique to Technique, else section + "Section"). |
| `NotifyUser` (override) | `title`, `message`, `success` | void | Injected notifier or base toast. |
| `Dispose` | - | void | Flushes notes and the set-up, unsubscribes job events, disposes the Ground truth tab, preview and the viewer. |

### StudyScreenViewModel.Dose.cs

`ViewModels/Simulation/StudyScreenViewModel.Dose.cs` · 113 lines

Partial of `StudyScreenViewModel`: the Set-up's instant CTDIvol text. It reads the one CTDI cache (`SimulationDoseTables`); a missing entry is requested once per unit, kV and bowtie as a Dose table background job. Requests caused by an edit wait until the edit settles (a `DraftAutosave<CtdiRequest>` ticked with the set-up autosave) so typing a kV queues no job per keystroke; waiting jobs of grid voltages no longer needed are dropped.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `CtdiRequest` (private record) | `Unit` (SimulatedUnitDefinition), `Kv` (double), `Bowtie` (string), `Keys` (list of cache keys) | - | A missing dose entry to ask for; `Key` is the joined entry keys. |
| `EnsureDose` / `DropDoseJobs` | - | delegates | How a missing entry is asked for (`SimulationDoseTables.EnsureAsync`) and how waiting jobs are dropped (`DropWaiting`); test seams. |
| `CtdiFor` | `settings` (StudySettings), `settled` (bool) - the set-up was just loaded rather than being edited | string | Returns the CTDIvol text from the cache when present; otherwise the "calculating" or "unavailable" text, asking for the entries now (settled and nothing pending) or when the edit settles. Returns "unavailable" without a unit or on InvalidOperationException, KeyNotFoundException or ArgumentException. |
| `AskForCtdi` | `request` (CtdiRequest), `store` (SimulationStore) | bool | Drops jobs of keys the last request had and this does not, records the request, starts `EnsureDose`; false when it already completed; otherwise true and, when the task ends, posts a refresh of the estimate to the UI thread (if still the current request). |

### StudyScreenViewModel.Focus.cs

`ViewModels/Simulation/StudyScreenViewModel.Focus.cs` · 30 lines

Partial of `StudyScreenViewModel`: Focus Image, where every workspace gives the image most of the space.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LeaveFocusImage` | - | const string | Parameter that only leaves Focus Image (Esc). |
| `IsFocusImage` / `ShowsSideColumns` | - | bool | Focus flag (notifies ShowsSideColumns, ShowsHeaderNotes and the command) and its inverse. |
| `ToggleFocusImage` ([RelayCommand]) | `mode` (string?) | void | Toggles the flag; `LeaveFocusImage` only turns it off. |
| `CanToggleFocusImage` | `mode` (string?) | bool | Leave is only possible while the image is in focus. |

### StudyScreenViewModel.Job.cs

`ViewModels/Simulation/StudyScreenViewModel.Job.cs` · 347 lines

Partial of `StudyScreenViewModel`: Acquire and the job strip. Acquire saves the set-up, maps the stored study to a `CtAcquisitionRequest` and queues it through `SimulationJobs.EnqueueAcquisition`. Job events (static events raised on worker threads) are posted to the UI thread; when an acquisition or reconstruction of this study ends, the study is read again. Provides the stage stepper, progress, elapsed and remaining time texts (static helpers shared with the jobs indicator) and the running-state chip.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `EnqueueAcquisition` / `CopyToClipboard` | - | delegates | Queue an acquisition (returns the job id) and put text on the main window's clipboard; tests replace them. |
| `Job state` | - | - | `Job` (SimulationJobInfo?, notifies HasJob, IsQueued, Chip, ShowsJobStrip, HasReconstructionJob and Cancel), StageSteps, JobPercent, JobStageText, JobTimeText, AcquireTask; derived HasJob, IsQueued, ShowsJobStrip, HasReconstructionJob. |
| `CanAcquire` | - | bool | Present study with a set-up in Draft, Failed or Interrupted. |
| `Acquire` ([RelayCommand]) | - | void | Flushes the set-up; takes the set-up's current values (Draft) or the stored ones; refuses invalid values or a method rule violation with a toast; otherwise `Try`s mapping the request and enqueueing it, then reads the study again. |
| `SafeSettings` | `study` (SimulatedStudy) | StudySettings? | Stored settings, null on InvalidOperationException. |
| `CanCancelJob` / `CancelJob` ([RelayCommand]) | - | bool / void | Cancels the study's job via `SimulationJobs.Cancel` and shows "Cancelling…". |
| `CopyDetails` ([RelayCommand]) | - | Task | Puts study name, state, error, recipe and seed on the clipboard through `TryAsync`. |
| `SubscribeJobs` / `UnsubscribeJobs` | - | void | Attach / detach the screen to `SimulationJobs.Changed`, `Completed`, `Failed` and `ComputeSetup.Changed` (idempotent). |
| `OnJobsChanged` | - | void | Posts `RefreshJob` to the UI thread. |
| `OnComputeChanged` | - | void | Posts `RefreshEstimate` holding the screen only weakly. |
| `OnJobEnded` / `OnJobFailed` | `info` (SimulationJobInfo) / plus `error` (string) | void | Post `AfterJob` (and `RecordJobFailure` for failures) to the UI thread. |
| `AfterJob` | `info` (SimulationJobInfo) | void | For this study's acquisition or reconstruction: clears the job and queued reconstruction names and reloads the study; ignored for previews, reference images, dose tables and other studies. |
| `RefreshJob` (internal) | - | void | Finds the study's acquisition or reconstruction job and its paused preview; sets or clears `Job`, starts or stops the clock and, when a job vanished without Completed or Failed (a cancel), reloads. |
| `ApplyJob` | `job` (SimulationJobInfo) | void | Updates steps, percent, stage text, time text and the chip. |
| `StageText` (internal static) | `job` (SimulationJobInfo) | string | "Queued: next in line / Nth in line", paused text, dose-table text, "Reconstructing · loop · N %", "Starting…", "Saving the raw data and images" or "Stage · N %". |
| `LoopText` (internal static) | `job` | string | " · loop i of n" while an iterative reconstruct stage reports loops. |
| `TimeText` (internal static) | `job` (SimulationJobInfo), `estimateSeconds` (double?), `nowUtc` (DateTime) | string | "X elapsed" plus "about Y left" from the measured rate after 5 % progress, else from the set-up estimate. |
| `ElapsedText` (internal static) | `seconds` (double) | string | "M min S s" or "S s". |
| `StepsFor` (internal static) | `stage` (string?), `progress` (double) | IReadOnlyList<StageStep> | The stepper: pipeline stages, with "Calibrate kernel"/"Check strength" inserted before Reconstruct while reported; stages before the current are Done, the current is Running with the percent inside its slot, the rest Pending; saving stages mark all Done. |
| `ReconstructIndex` | - | static readonly int | Index of Reconstruct in the pipeline stage list. |
| `StageLabel` (internal static) | `stage` (string) | string | Capitalises the first letter. |
| `Ordinal` | `n` (int) | string | "2nd", "3rd", "Nth". |
| `JobChip` | - | StudyStateChip? | While Running: "Queued" or "Running N %" chip; else null. |
| `StartJobClock` / `StopJobClock` | - | void | Start / stop a 1 s `DispatcherTimer` that refreshes the time text. |
| `CopyToMainClipboardAsync` | `text` (string) | Task | Sets the main window's clipboard text. |
| `DisposeJob` | - | void | Unsubscribes and stops the clock. |

### StudyScreenViewModel.Kernel.cs

`ViewModels/Simulation/StudyScreenViewModel.Kernel.cs` · 32 lines

Partial of `StudyScreenViewModel`: kernel picker support for the Reconstruct dialog.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `MeasuredKernels` (internal) | - | IReadOnlyDictionary<string, MeasuredKernel> | Wire-measured rho50/rho10 by calibration key from every reconstruction's fingerprint and the acquisition's fingerprint (`KernelPickerViewModel.MeasuredFrom`). |
| `ReconstructKernelPicker` | `study` (SimulatedStudy), `settings` (StudySettings), `kernel` (string) | KernelPickerViewModel? | Builds the picker for the study's unit with the set-up applied and the quality recipe; null on InvalidOperationException. |

### StudyScreenViewModel.Pipeline.cs

`ViewModels/Simulation/StudyScreenViewModel.Pipeline.cs` · 19 lines

Partial of `StudyScreenViewModel`: what the Pipeline canvas reads beyond public state.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `StagePreviewSource` (internal) | - | StagePreviewSource? | The study uid, phantom snapshot JSON and the default (else first) reconstruction folder with files; null when disposed, missing, not read or without a uid. |

### StudyScreenViewModel.Preview.cs

`ViewModels/Simulation/StudyScreenViewModel.Preview.cs` · 260 lines

Partial of `StudyScreenViewModel`: Preview Image and the set-up estimate. Declares the record `PreviewWindow` (label, centre, width in HU). Preview Image runs the Preview recipe of the set-up as shown through `SimulationJobs.RequestPreview` (latest wins, paused during an acquisition) and shows the slice in the preview pane, never stored; with Auto Preview (saved per account in `UserSimulationSettings.AutoPreview`) it runs again 600 ms after the last change. The estimate gives time, raw size and compute from the CPU benchmark plus the instant CTDIvol.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PreviewWindow` (record) | `Label`, `Centre`, `Width` | - | A window choice; `ToString` is the label. |
| `Preview constants and statics` | - | - | AutoPreviewDelay (600 ms), PreviewLabel, PreviewPausedText, PreviewRunningText, PreviewEmptyText, CtdiCalculatingText, CtdiUnavailableText, PreviewOnOpen and AutoPreviewAllowed (test switches), PreviewWindows (soft tissue, narrow, wide). |
| `RequestPreview` / `PreviewTask` | - | delegate / Task | Runs a preview request (tests replace it); last preview task (tests). |
| `Preview state` | - | - | IsAutoPreview, PreviewBitmap, PreviewStatus (+HasPreviewStatus), IsPreviewRunning, SelectedPreviewWindow, EstimateTimeText, EstimateRawText, EstimateComputeText, CtdiText; derived IsDraftStudy, ShowsPreviewPane (no reconstruction to look at and not Complete). |
| `CanPreview` | - | bool | Draft study with a set-up and no preview running. |
| `PreviewImage` ([RelayCommand]) | - | Task | Starts `RunPreviewAsync` and stores it in `PreviewTask`. |
| `OnIsAutoPreviewChanged` | `value` (bool) | void | Stores the flag in the cached settings and `Try`-saves them through `UserSimulationSettingsManager.Save`. |
| `OnSelectedPreviewWindowChanged` | `value` (PreviewWindow) | void | Fire-and-forget re-render of the current preview volume. |
| `SchedulePreview` | - | void | With Auto Preview on and allowed, (re)starts a 600 ms `DispatcherTimer` whose tick runs a preview when allowed. |
| `PreviewOnFirstRead` | - | void | Starts the first preview of a Draft at once when Auto Preview is on (once). |
| `RunPreviewAsync` | - | Task | Maps the current set-up to a preview request (mapping errors become the status text), runs `RequestPreview` through `TryAsync`, stores the volume (null result: superseded), renders it and clears the status; always clears `IsPreviewRunning`. |
| `RenderPreviewAsync` | - | Task | Renders the volume's first slice through the selected window to PNG on the thread pool, then builds the Bitmap on the UI thread and disposes the old one. |
| `ApplyPreviewJob` | `paused` (bool) | void | While a preview runs, shows "Paused while the acquisition runs" or "Making the preview…". |
| `RefreshEstimate()` / `RefreshEstimate(settled)` | `settled` (bool) | void | Clears the texts and cancels the CTDI queue when the set-up is invalid; else maps the request, estimates seconds, raw bytes and compute from the benchmark rate (InvalidOperationException becomes the time text), remembers the seconds for the job clock and sets the CTDIvol text from `CtdiFor`. |
| `StartBenchmark` | - | void | Starts the GPU probe under Auto policy, ensures the CPU benchmark, and refreshes the estimate when it finishes. |
| `DisposePreview` | - | void | Stops the timer and disposes the preview bitmap. |

### StudyScreenViewModel.Recon.cs

`ViewModels/Simulation/StudyScreenViewModel.Recon.cs` · 445 lines

Partial of `StudyScreenViewModel`: the Reconstructions, Ground truth and Details tabs and the missing-files states. Reconstruct… opens `ReconstructViewModel` and queues an immutable reconstruction job; the list supports Open in Viewer, Set as Default and Delete (never the last one); "Raw data not on this computer" disables Reconstruct… and offers Acquire Again in the ⋯ menu; the Ground truth tab is fed with the shown reconstruction; viewer ROI annotations are drawn from ground-truth ROIs.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `EnqueueReconstruction` / `EnqueueAcquireAgain` / `AnswerReconstructDialog` | - | delegates | Queue a reconstruction or Acquire Again (return the job id); a test hook that answers the dialog when no DialogManager exists. |
| `Recon state` | - | - | Reconstructions (ObservableCollection), SelectedReconstruction, ShownReconstruction, HasRawData, GroundTruth, DetailRows, FingerprintRows; derived HasNoReconstructions, HasFingerprint, ShowsFilesMissing, ShowsRawDataChip, MissingFilesText (+Has), ReconstructUnavailableReason (+Has), EmptyViewerText, WindowPresets; constants GroundTruthTab and the empty-viewer texts. |
| `OnFingerprintRowsChanged` | `value` | void | Raises HasFingerprint and re-evaluates Copy. |
| `InitReconstructions` | - | void | Creates the Ground truth tab wired to `DrawTruthRois` and `ApplyViewerWindow`. |
| `OnStateChanged` / `OnHasRawDataChanged` / `OnShownReconstructionChanged` / `OnJobChanged` | new value | void | Each calls `RaiseReconstructionState`. |
| `OnSelectedSidePanelTabChanged` | `value` (int) | void | Activates the Ground truth tab's work when its tab is shown. |
| `RaiseReconstructionState` | - | void | Sets the viewer's empty text, raises about 14 derived properties (chip, primary, missing-file texts and reasons), re-evaluates Reconstruct, Retry, Acquire Again and Primary commands, and adds or removes the Acquire Again entry of the ⋯ menu. |
| `ApplyReconstructions` | `study` (SimulatedStudy), `rows` (IReadOnlyList<ReconstructionRow>), `hasRawData` (bool) | void | Reads each row's stored settings over the study's original reconstruction and builds its detail line (method, image, limited-kernel sentence), replaces the list keeping the selected and shown ids (else default, else first), sets the raw-data flag, feeds the Set-up with measured kernels, refreshes Details, raises state and loads the ground truth. |
| `OriginalReconstruction` | `study`, `settings` (StudySettings?) | ReconstructionSettings? | What the acquisition itself reconstructed; null when unreadable. |
| `RefreshDetails` | - | void | Recomputes the Details recipe and fingerprint rows for the shown reconstruction. |
| `OpenInHostedViewer` | `folder` (string) | Task | Opens a folder in the screen's hosted viewer. |
| `CanReconstruct` | - | bool | Complete, raw data present, no reconstruction job, study read. |
| `Reconstruct` ([RelayCommand]) | - | void | Builds `ReconstructViewModel` starting from the shown reconstruction (or the original) with the kernel picker, the study's slice range and its physics-version notice; shows it in a dialog and queues the chosen settings, or uses `AnswerReconstructDialog` without a dialog manager. |
| `QueueReconstruction` | `reconstruction` (ReconstructionSettings) | bool | Names it uniquely, `Try`s mapping and `EnqueueReconstruction` with a job spec, remembers the queued name and settings, refreshes the job; false when it could not be queued. |
| `UniqueName` | `name` (string) | string | Adds " (2)", " (3)" ... when taken by a reconstruction or a pending job. |
| `PendingReconstructionNames` | - | IEnumerable<string> | Names this screen queued plus names of the study's queued or running reconstruction jobs. |
| `HasSelectedFiles` / `OpenReconstruction` ([RelayCommand]) | - | bool / Task | Shows the selected reconstruction in the viewer, refreshes Details and the ground truth. |
| `CanSetDefault` / `SetDefaultReconstruction` ([RelayCommand]) | - | bool / void | `Try` `SimulationManager.SetDefaultReconstruction`, then reloads. |
| `CanDeleteReconstruction` / `DeleteReconstruction` ([RelayCommand]) | - | bool / void | Needs more than one reconstruction; confirms with a dialog (immediate without one). |
| `DeleteReconstructionNow` | `row` (ReconstructionRow) | void | Clears the shown reconstruction if it is the one, `Try`s `SimulationManager.DeleteReconstruction`, reloads. |
| `CanAcquireAgain` / `AcquireAgain` ([RelayCommand]) | - | bool / void | For a Complete study whose raw data or files are missing: `Try` maps the request and enqueues Acquire Again, then reloads. |
| `ShowSidePanelTab` ([RelayCommand]) | `index` (string?) | void | Parses 0-3 (invariant), leaves Focus Image and selects the side-panel tab. |
| `CopyFingerprint` ([RelayCommand], needs fingerprint rows) | - | Task | Copies recipe and fingerprint lines plus the raw JSON to the clipboard through `TryAsync`. |
| `ApplyWindowPreset` ([RelayCommand]) | `window` (AcrWindow?) | void | Applies the window to the viewer. |
| `LoadGroundTruth` | - | void | Loads the Ground truth tab for the shown reconstruction of a Complete study (a source with the request, phantom, matching scan preset name); an empty state with a message or none when files, set-up or settings are missing. |
| `ApplyViewerWindow` | `window` (AcrWindow) | void | Sets the active viewer pane's window/level. |
| `DrawTruthRois` | `rois` (IReadOnlyList<TruthRoi>), `selectedId` (string?) | void | Removes the previous ROI annotations from the pane, adds an unsaved ellipse annotation per ROI on the nearest slice within tolerance (pixel coordinates from the image position and spacing), selects and shows the chosen one and remeasures on the current slice. |
| `DisposeReconstructions` | - | void | Disposes the Ground truth tab. |

### StudyScreenViewModel.ReconFailure.cs

`ViewModels/Simulation/StudyScreenViewModel.ReconFailure.cs` · 81 lines

Partial of `StudyScreenViewModel`: the failed-row state of the Reconstructions list. Declares the record `FailedReconstruction` (study uid, name, message, settings or null). A failed reconstruction job leaves a row with its message, Copy Details, Retry (same settings queued again) and a dismiss button; nothing is stored, it lasts while the screen is open.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FailedReconstruction` (record) | StudyUid, Name, Message, Settings (ReconstructionSettings?) | - | The failed job's data. |
| `_queuedReconstructionSettings` | - | Dictionary (case-insensitive) | How each reconstruction queued by this screen is made, by name, so Retry can use them after the job is gone. |
| `FailedReconstruction` / `HasFailedReconstruction` / `FailedReconstructionTitle` / `FailedReconstructionMessage` | - | state / bool / string | Observable failed row (notifies the derived ones and Retry); shown only for this study; title "name failed"; message. |
| `RecordJobFailure` | `info` (SimulationJobInfo), `error` (string) | void | For a reconstruction job of this study: sets the failed row with the stored settings for its name and the error (or "No reason was given."). |
| `CanRetryReconstruction` | - | bool | A failed row with known settings and Reconstruct… available. |
| `RetryReconstruction` ([RelayCommand]) | - | void | Queues the same settings again via `QueueReconstruction`; the row goes when queued. |
| `CopyReconstructionDetails` ([RelayCommand]) | - | Task | Puts study, reconstruction, settings, error, recipe and seed on the clipboard through `TryAsync`. |
| `DismissFailedReconstruction` ([RelayCommand]) | - | void | Clears the failed row. |

### StudyScreenViewModel.Setup.cs

`ViewModels/Simulation/StudyScreenViewModel.Setup.cs` · 160 lines

Partial of `StudyScreenViewModel`: the Set-up. The sections live in `Setup` (`StudySetupViewModel`), are editable only in Draft and are autosaved one second after the last change (`DraftAutosave<SimulatedStudy>` polled by a 250 ms `DispatcherTimer`, not audited), when the screen is left and when the study is acquired. Saving goes through `SimulationManager.SaveDraft`; the pending dose requests share the timer.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Setup constants` | - | - | RunningLockText, AcquiredLockText, NoSetupText, EstimateHint (the hint under the estimate in every workspace), SetupTick (250 ms). |
| `Setup` / `HasSetup` | - | - | The set-up view model; whether its unit could be read. |
| `IsSetupLocked` / `SetupLockText` / `ShowsDuplicateToChange` | - | bool / string | Read-only in any state but Draft; the note to show; Duplicate to Change shown over locked sections unless Running. |
| `StoredFingerprintJson` (internal) | - | string? | The stored study's acquisition fingerprint JSON. |
| `ApplySetup` | `study` (SimulatedStudy), `unitPhysics` (SimulatedUnitPhysics?) | void | Remembers the study and raises the lock properties; unless typed changes are pending in a Draft, reads the unit and settings from the snapshots and loads the Set-up (a failure marks it not loaded); refreshes the estimate. |
| `PhantomOrNull` | `study` | PhantomDefinition? | The study's phantom, null on InvalidOperationException. |
| `OnSetupChanged` | - | void | For a Draft: refreshes the estimate (unsettled), takes the current settings, writes them into a copy of the stored study, updates the recipe line, queues the copy in the autosave, starts the timer (which also ticks the dose queue) and schedules Auto Preview. |
| `FlushSetup` | - | bool | Saves a pending set-up now; true when it saved or nothing waited. |
| `SaveSetupNow` | `study` (SimulatedStudy) | void | Stops the timer, copies the shown notes into the study and `Try`s `SimulationManager.SaveDraft`; signals success to `FlushSetup`. |
| `Copy` | `s` (SimulatedStudy) | SimulatedStudy | Field-by-field copy of a study. |
| `DisposeSetup` | - | void | Cancels pending dose requests, flushes the set-up and stops the timer. |

### StudyScreenViewModel.Workspace.cs

`ViewModels/Simulation/StudyScreenViewModel.Workspace.cs` · 109 lines

Partial of `StudyScreenViewModel`: the workspace choice. Declares `WorkspaceChoice` (a row of the Workspace menu). The workspace on screen is a wrapper view model (`WorkspaceViewModel.For(layout, this)`); the choice is saved per account in `UserSimulationSettings`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `WorkspaceChoice` (class) | `layout` (SimulationLayout), `isCurrent` (bool), `command` (IRelayCommand<SimulationLayout>) | - | A menu row: Layout, Command, Label, Description (from `SimulationLayouts`), observable IsCurrent. |
| `LayoutHintText` / `_settings` | - | - | Hint text and the account's cached settings. |
| `Workspace` / `Layout` / `WorkspaceLabel` / `ShowsHeaderNotes` / `WorkspaceChoices` / `ShowLayoutHint` | - | - | The workspace on screen (notifies Layout, WorkspaceLabel, ShowsHeaderNotes), its layout and name, whether the header Notes box shows, the menu rows, the first-run hint flag. |
| `OnWorkspaceChanged` | `value` (WorkspaceViewModel) | void | Posts `ApplyViewerChrome` to the UI thread. |
| `ApplyViewerChrome` (internal) | - | void | Hides the viewer's own ribbon when the workspace hosts it and applies the workspace's minimised state. |
| `SwitchWorkspace` ([RelayCommand]) | `layout` (SimulationLayout) | void | Dismisses the hint, switches the workspace (no reload), updates the rows and `Try`-saves the layout for the account. |
| `DismissLayoutHint` ([RelayCommand]) | - | void | Hides the hint and `Try`-saves `LayoutHintSeen`. |

### StudySetupViewModel.cs

`ViewModels/Simulation/StudySetupViewModel.cs` · 420 lines

The Set-up sections of a study (Technique, Geometry, Detector, Physics, Placement and the Default reconstruction's method and kernel). Declares `ScanPresetChoice` and `StudySetupViewModel` (ObservableObject, a child of the study screen). Number fields are `UnitNumberField`s made again for each loaded unit (ranges come from the unit); they are editable only while `IsEditable` (a Draft study). Each user change refreshes the facts and calls the owner's callback, which autosaves and re-runs Preview Image. Number text is parsed with the invariant culture.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ScanPresetChoice` (record) | `Label` (string), `Preset` (ScanPreset?) | - | A preset picker row; `Tip` is the preset's tip or "The values match no preset."; `CustomLabel` constant. |
| `StudySetupViewModel..ctor` | `changed` (Action) | - | Stores the owner's callback (throws on null) and creates the shared method picker without OS-SART (changes reach `OnMethodPickerChanged`). |
| `StudySetupViewModel` state | - | - | IsLoaded, IsEditable (+IsLocked), SelectedPreset, Bowties, Bowtie, Kernel, KernelPicker (+HasKernelPicker), MethodPicker, Scatter (+UsesScatter), ScatterCorrection, BoneCorrection, Noise, AntiScatterGrid, IsRealisticQuality/IsPreviewQuality, IsHeadFirst/IsFeetFirst, CollimationText, SliceRangeText, DetectorText, Problem; 15 `UnitNumberField` properties; TechniqueFields, GeometryFields, DetectorFields, PlacementFields; PresetChoices, ScatterChoices; MeasuredKernels; range constants (MinMAs ... MaxRotationDeg). |
| `MethodText` / `ProtocolMethodText` / `HasProtocolMethod` / `PresetTip` / `HasErrors` | - | string / bool | Method summary; protocol method line of the matching preset; preset tooltip; any field invalid. |
| `IsPreviewQuality` / `IsFeetFirst` (setters) | `value` (bool) | - | Inverse views of the quality and orientation toggles. |
| `UseMeasuredKernels` | `measured` (dictionary) | void | Stores the wire-measured kernels and refreshes the picker's readouts. Throws on null. |
| `Load` | `settings` (StudySettings), `unit` (SimulatedUnitDefinition), `editable` (bool), `phantom` (PhantomDefinition?) | void | Under the loading guard: rebuilds all number fields from the unit's ranges and the settings, bowties, kernel and a new kernel picker, method picker, physics toggles, quality, orientation and detector text, then refreshes the facts. Throws for a null argument or a non-CT unit. No change is reported. |
| `Current` | - | StudySettings? | The set-up as shown (the loaded settings with the fields' values), or null when nothing is loaded or a field is out of range. |
| `OnFieldChanged` | `sender`, `e` (PropertyChangedEventArgs) | void | On a field's Text change raises HasErrors and `Changed`. |
| `OnSelectedPresetChanged` | `value` (ScanPresetChoice?) | void | A user pick: applies the preset to the current settings (kV, mAs, bowtie, kernel, slice values, field of view, method) under the loading guard and reports one change; ignored while loading. With a field out of range, each such field first takes the last valid set-up's value (`WithInvalidFieldsReset`, `FieldValues`, `_lastValid`, A24-28) and `PresetNotice` names them ("Rotation time reset to 0.5 s (was out of range)."; shown under the preset picker, cleared by the next field edit or load). |
| `OnBowtieChanged` / `OnScatterChanged` / `OnScatterCorrectionChanged` / `OnBoneCorrectionChanged` / `OnNoiseChanged` / `OnAntiScatterGridChanged` / `OnIsRealisticQualityChanged` / `OnIsHeadFirstChanged` | new value | void | Each calls `Changed`. |
| `OnKernelChanged` | `value` (string?) | void | Keeps the picker on the same kernel (`Select`) and calls `Changed`. |
| `OnIsEditableChanged` | `value` (bool) | void | Passes editability to the kernel and method pickers. |
| `OnMethodPickerChanged` | `sender`, `e` | void | Raises MethodText and calls `Changed`. |
| `MakeKernelPicker` | `settings`, `unit`, `editable` | void | Unhooks the old picker, builds a new `KernelPickerViewModel` for the unit and the quality recipe (null on InvalidOperationException). |
| `OnPickerKernelChanged` | `sender`, `e` | void | Takes the picker's kernel name. |
| `Changed` | - | void | Ignored while loading; read-only: puts the loaded values back; editable: refreshes facts and calls the owner's callback. |
| `Refresh` | - | void | Updates the collimation text, the method rule check, the slice range text (preview or realistic) and the matching preset (or Custom), under the loading guard. |
| `RangeText` / `PreviewRangeText` (internal static) | `slices` (IReadOnlyList<double>) | string | "N slices from z a to b mm" / "Preview makes one slice, at z m mm. Realistic makes ...". |
| `Format` | `value` (double) | string | Invariant "0.###". |
| `Placeholder` | - | UnitNumberField | Empty field used before the first load. |

### StudySetupViewModel.Hints.cs

`ViewModels/Simulation/StudySetupViewModel.Hints.cs` · 21 lines

Partial of `StudySetupViewModel`: the Set-up › Physics hints as constants, one wording for the Physics section, the Pipeline's Primary, Scatter and Noise parts, the Ribbon's scatter box tooltip and the simulated unit dialog's physics defaults (A28-01, WP-33c). Bound with `{x:Static}`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `QualityHint`, `ScatterHint`, `ScatterCorrectionHint`, `BoneCorrectionHint`, `NoiseHint`, `GridHint` | - | string constants | The hint under (or tooltip of) each Physics switch |

### StudyStates.cs

`ViewModels/Simulation/StudyStates.cs` · 176 lines

Static look-up for the simulated study states. Declares the enum `StudyPrimary` (None, Acquire, ExportDicom, Retry, AcquireAgain, Reconstruct), the records `StudyStateChip` (label, Lucide icon, tone) and `RecipePart` (text, Set-up section, tip), and the static `StudyStates`: chips, Primary by state, recipe line of a study and detail line of a row.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `StudyPrimary` (enum) | - | - | None, Acquire, ExportDicom, Retry, AcquireAgain, Reconstruct. |
| `StudyStateChip` (record) | `Label`, `Icon` (LucideIconKind), `Tone` (string) | - | A status chip; `IsNeutral`, `IsInfo`, `IsPass`, `IsWarning`, `IsFail` compare the tone. |
| `RecipePart` (record) | Text, Section, Tip | - | One recipe part and the Set-up section it opens. |
| `StudyStates` constants / chips | - | - | Tone names, section names (Phantom, Unit, Physics, Technique, Reconstruction); static chip `FilesMissingChip`. |
| `StudyStates.ChipFor` | `state` (SimulatedStudyState) | StudyStateChip | Draft, Running, Complete, Failed, Interrupted chip with icon and tone. |
| `StudyStates.PrimaryFor` | `state` | StudyPrimary | Draft Acquire, Running none, Complete Export DICOM, Failed Retry, otherwise Acquire Again. |
| `StudyStates.LabelFor` | `primary` (StudyPrimary) | string | Button label ("Export DICOM…", "Reconstruct…" ...), empty for None. |
| `StudyStates.RecipeOf` | `study` (SimulatedStudy) | IReadOnlyList<RecipePart> | Phantom and unit names from the snapshots (else keys), kV and mAs from the study's settings when readable, quality, the iterative method and strength when iterative, and a limited-kernel sentence when applicable. |
| `StudyStates.LimitedKernelOf` | `study` | string? | The acquisition fingerprint's limited sentence, else the analytic one for the set-up; null when not limited or unreadable. |
| `StudyStates.TechniqueOf` | `study` | StudySettings? | `SimulationRequestMapper.Settings(study)`; null on InvalidOperationException. |
| `StudyStates.DetailOf` | `study` | string | "phantom · simulated unit" (the first two `RecipeOf` parts), from the two names only (`PhantomNameOf`, `UnitNameOf`): no set-up read, which parsed the whole phantom per row (WP-23). |
| `StudyStates.CreatedText` | `study` | string | Local creation day "d MMM yyyy". |
| `StudyStates.NameIn` (internal) | `json` (string?) | string? | The top-level `name` property of a snapshot JSON; null when absent, empty, not a string or invalid. |

## ViewModels/Simulation/Workspaces

| File | Lines |
|---|---|
| [InstrumentWorkspaceViewModel.cs](#instrumentworkspaceviewmodelcs) | 38 |
| [NotebookWorkspaceViewModel.cs](#notebookworkspaceviewmodelcs) | 55 |
| [PipelineNode.cs](#pipelinenodecs) | 191 |
| [PipelineRunValues.cs](#pipelinerunvaluescs) | 82 |
| [PipelineWorkspaceViewModel.cs](#pipelineworkspaceviewmodelcs) | 258 |
| [RibbonWorkspaceViewModel.cs](#ribbonworkspaceviewmodelcs) | 12 |
| [WorkspaceViewModel.cs](#workspaceviewmodelcs) | 49 |

### InstrumentWorkspaceViewModel.cs

`ViewModels/Simulation/Workspaces/InstrumentWorkspaceViewModel.cs` · 38 lines

The Instrument layout (scanner-console arrangement): set-up steppers in a console column on the right, the image and gantry schematic in the centre, reconstructions in a filmstrip, Ground truth and Details in a drawer. It holds no state of its own; the constants are the steppers' step sizes (Page Up/Down step ten of them). Primary-constructor class over `WorkspaceViewModel(study)`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Layout` | - | SimulationLayout | `Instrument`. |
| `HostsViewerRibbon` | - | bool | True: the viewer's ribbon tabs sit above the image. |
| `StartsViewerRibbonMinimised` | - | bool | True: the tool groups are hidden at first. |
| `KvStep`, `MAsStep`, `RotationStep`, `SliceStep`, `ScanPlaneStep`, `KernelIndexStep` (const) | - | double | Stepper sizes: 10 kV, 10 mAs, 0.05 s, 0.5 mm, 5 mm, 1 index. |

### NotebookWorkspaceViewModel.cs

`ViewModels/Simulation/Workspaces/NotebookWorkspaceViewModel.cs` · 55 lines

The Teaching notebook layout: the study as a scrolling document of cells with an outline. Its only state is which edit tray of the Acquisition cell is open (Kernel or Physics, one at a time); everything else lives on the study view model. Hides the header's Notes box because the Notes cell edits the same notes.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `KernelTray`, `PhysicsTray` (const) | - | string | Tray names "Kernel" and "Physics". |
| `Layout` | - | SimulationLayout | `Notebook`. |
| `HostsViewerRibbon` / `StartsViewerRibbonMinimised` | - | bool | True / True (ribbon in the Result cell's toolbar, minimised). |
| `ShowsHeaderNotes` | - | bool | False. |
| `OpenTray` | string? | string? | The open tray name or null; raises `IsKernelTrayOpen` and `IsPhysicsTrayOpen`. |
| `IsKernelTrayOpen` | bool (set) | bool | True while `OpenTray` is Kernel; setting calls `SetTray`. |
| `IsPhysicsTrayOpen` | bool (set) | bool | Same for Physics. |
| `SetTray` | `tray` (string), `open` (bool) | void | Opening selects the tray; closing clears it only if it is that tray. |

### PipelineNode.cs

`ViewModels/Simulation/Workspaces/PipelineNode.cs` · 191 lines

The Pipeline canvas node model. Declares enum `PipelineStage` (Phantom, Technique, Primary, Scatter, Detector, Noise, Reconstruct, Image), the record `PipelineJobView` (state, missing/queued flags, reconstruction-job flag, progress, stage steps, files missing) and static `SimulationStageNames` (rasterise, primary, scatter, detector, noise, reconstruct). `PipelineNode` is presentation only: stage, title, kind text, tip, the pipeline stages it follows, status chip, key value and preview bitmap; a wrapper fills it from the study screen.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PipelineStage` (enum) | - | - | The eight graph nodes in order. |
| `PipelineJobView` (record) | State, IsMissing, IsQueued, HasReconstructionJob, JobProgress, Steps, FilesMissing | - | What a node's status is worked out from. |
| `SimulationStageNames` (static) | - | string constants | Names of the six pipeline stages the graph follows. |
| `PipelineNode..ctor` (private) | stage, title, kind, tip, stages, previewStage | - | Sets the immutable node fields. |
| `Stage`, `Title`, `KindText`, `Tip`, `PipelineStages`, `PreviewStage` | - | values | Immutable node description. |
| `HasIncomingEdge` | - | bool | False for Phantom only. |
| `HasSettings` | - | bool | True for every node but Image. |
| `HasMAsSlider` | - | bool | True for the Technique node. |
| `SliderMinMAs`, `SliderMaxMAs`, `SliderStepMAs` (const) | - | double | 25, 500 and 25 mAs. |
| `Status` | StudyStateChip | StudyStateChip | Current chip (default `NotRun`); raises `AccessibleName`. |
| `KeyValue` | string | string | The node's key value text; raises `AccessibleName`. |
| `Preview` / `HasPreview` | Bitmap? | Bitmap? / bool | Stage preview and whether one is set. |
| `ShowPreview` (internal) | `bitmap` (Bitmap?) | void | Sets the preview and disposes the one it replaces unless it is the same instance. |
| `AccessibleName` | - | string | "Title: status" with ", key value" when there is one. |
| `CreateAll` (static) | - | IReadOnlyList<PipelineNode> | The eight nodes in graph order with titles, tips and stage lists. |
| `NotRun` (static) | - | StudyStateChip | "Not run" chip; private chips Waiting, Queued, Done, Editable, ReadOnly. |
| `Running` (private static) | `fraction` (double) | StudyStateChip | "Running n %" (clamped 0-1, current culture) info chip. |
| `StatusFor` (static) | `stage`, `stages`, `job` (PipelineJobView) | StudyStateChip | Missing gives Not run; Technique gives Editable in Draft else Read-only; Reconstruct with a reconstruction job gives Queued or Running; otherwise by study state: Queued, running status, Done (or files-missing chip on Image), Failed/Interrupted chip on Image, else Not run. Throws on null arguments. |
| `RunningStatus` (private static) | `stage`, `stages`, `job` | StudyStateChip | Image: Running (job progress) once every step is done, else Waiting. Other stages: finds the steps by stage label; none gives Waiting, a running step gives its percent, all done gives Done, else Waiting. |

### PipelineRunValues.cs

`ViewModels/Simulation/Workspaces/PipelineRunValues.cs` · 82 lines

Record `PipelineRunValues(IsPreview, Scatter, ScatterCorrection, Noise)`: what the Primary, Scatter and Noise nodes say, taken from an acquired study's fingerprint, else from the recipe the set-up would run.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ScatterOffInPreview`, `OffText`, `NoiseOnText`, `PreviewQualityText`, `RealisticQualityText` (const) | - | string | Node wording. |
| `PrimaryText` | - | string | "Preview quality" or "Realistic quality". |
| `ScatterText` | `label` (Func<ScatterModel,string>) | string | "Off in Preview" / "Off" when scatter is off; else the model label, with " · corrected" when the correction applied. Throws on null. |
| `NoiseText` | - | string | "Quantum and electronic" or "Off". |
| `FromSetup` (static) | `quality` (SimulationQuality), `physics` (StudyPhysics) | PipelineRunValues | Asks `SimulationRequestMapper.RecipeFor` and maps the recipe's name, scatter model, correction switch and quantum noise. Throws on null physics. |
| `FromFingerprint` (static) | `json` (string?) | PipelineRunValues? | Reads `recipeSettings` (name, scatter, quantumNoise, scatterCorrection.enabled) from the fingerprint JSON; null when blank, malformed or incomplete. |

### PipelineWorkspaceViewModel.cs

`ViewModels/Simulation/Workspaces/PipelineWorkspaceViewModel.cs` · 258 lines

The Pipeline canvas workspace of the simulation study screen: the acquisition as a left-to-right graph of `PipelineNode`s (phantom, technique, primary, scatter, detector, noise, reconstruct, image), with the selected node's inspector and a bottom drawer. It holds presentation state only (selected node, inspector open, drawer tab mapped onto the study's side-panel tab); settings and commands stay on `StudyScreenViewModel`. The view calls `Activate`/`Deactivate`, which subscribe/unsubscribe to the study, its setup, recipe parts and reconstructions. Stage previews are thumbnails from `SimulationThumbnails` (the simulation store cache) drawn on the thread pool.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PipelineWorkspaceViewModel` ctor | `study` (StudyScreenViewModel) | - | Builds the nodes (`PipelineNode.CreateAll`) and selects the node for the study's requested setup section, else Technique. |
| `Layout`, `HostsViewerRibbon`, `StartsViewerRibbonMinimised` | - | values | `SimulationLayout.Pipeline`, true, true. |
| `Nodes`, `SelectedNode`, `IsInspectorOpen` | - | - | Node list; selection (notifies the eight `ShowsXPart` flags); inspector toggle. |
| `ShowsPhantomPart` ... `ShowsImagePart` | - | `bool` | True when the selected node is that stage (via `Shows`). |
| `DrawerTab` | - | `int` | Study side-panel tab minus one (min 0); setter writes the study tab (+1) and notifies. |
| `Node` | `stage` (PipelineStage) | `PipelineNode` | Node by stage index. |
| `OnSelectedNodeChanged` | `value` | void | A null selection (list rebuilding) falls back to the Technique node. |
| `NodeForSection` | `section` (string?) | `PipelineNode?` | Maps a Set-up section name (phantom/placement, unit/technique/geometry, physics, detector, reconstruction) to a node; null otherwise. |
| `Activate` | - | void | Idempotent; subscribes to study, setup, recipe parts and reconstructions; refreshes, raises DrawerTab and starts previews. |
| `Deactivate` | - | void | Unsubscribes, bumps the preview generation, clears the key and drops the node bitmaps. |
| `OnStudyChanged` | `sender`, `e` | void | SelectedSidePanelTab -> DrawerTab; RequestedSetupSection -> selects that node and opens the inspector; State/IsMissing/ShownReconstruction -> refresh and previews; StageSteps/Job/JobPercent -> refresh. |
| `OnSetupChanged` | `sender`, `e` | void | Any Setup property change refreshes all nodes. |
| `OnListChanged` | `sender`, `e` | void | Refreshes; reconstructions changes also restart previews. |
| `Refresh` | - | void (internal) | Builds a `PipelineJobView` from the study and sets each node's `Status` (`PipelineNode.StatusFor`) and `KeyValue`. |
| `KeyValueOf` | `stage` | `string` | Text under a node: image count text, recipe part for phantom, technique (unit part, kV, mAs), primary/scatter/noise from `RunValues()`, detector text, reconstruct kernel and method; empty when the setup is not loaded. |
| `RunValues` | - | `PipelineRunValues` | The fingerprint of a Complete study if parseable, else values from the current setup (scatter model, corrections, noise, grid; Preview vs Realistic quality). |
| `FieldText` | `field` (UnitNumberField) | `string` (static) | "{value:0.#} {unit}" (CurrentCulture) or empty for NaN. |
| `Join` | `parts` | `string` (static) | Non-empty parts joined with " · ". |
| `ImageValue` | - | `string` | "Not acquired", "1 reconstruction", or "n reconstructions". |
| `StartPreviews` | - | void | Fire-and-forget `AttemptAsync(LoadPreviewsAsync)`. |
| `LoadPreviewsAsync` | - | `Task` | When active and a preview source exists: builds a key from study uid, state and reconstruction folder, skips if unchanged, bumps the generation; for each node with a preview stage (all when the study is Complete, otherwise only the rasterise stage) loads the stage thumbnail path and posts the bitmap to the UI thread unless the generation changed or the view left. |

### RibbonWorkspaceViewModel.cs

`ViewModels/Simulation/Workspaces/RibbonWorkspaceViewModel.cs` · 12 lines

The default Ribbon console workspace (study browser left, viewer centre, side panel right); a primary-constructor subclass with no logic of its own.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `RibbonWorkspaceViewModel` | `study` (StudyScreenViewModel) | - | Wraps the study screen for the ribbon arrangement. |
| `Layout` | - | `SimulationLayout` | Returns `Ribbon`. |
| `HostsViewerRibbon` | - | `bool` | True: the View tab hosts the viewer's ribbon tabs. |

### WorkspaceViewModel.cs

`ViewModels/Simulation/Workspaces/WorkspaceViewModel.cs` · 49 lines

Abstract base of the study screen's workspaces (Ribbon, Pipeline, Instrument, Notebook): a thin wrapper around `StudyScreenViewModel` with its own presentation flags; one class per arrangement so the type-name view locator picks the view.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `WorkspaceViewModel` ctor | `study` | - | Stores the study (throws `ArgumentNullException` for null). |
| `Study` | - | `StudyScreenViewModel` | The study screen being arranged. |
| `Layout` | - | `SimulationLayout` (abstract) | Which workspace this is (what user settings store). |
| `Label` | - | `string` | `SimulationLayouts.LabelOf(Layout)`. |
| `HostsViewerRibbon`, `StartsViewerRibbonMinimised`, `ShowsHeaderNotes` | - | `bool` (virtual) | Defaults false, false, true. |
| `For` | `layout`, `study` | `WorkspaceViewModel` (static) | Factory: Pipeline, Instrument, Notebook, otherwise Ribbon. |

## ViewModels (Sim Med console)

The Sim Med console (D151): `SimMedViewModel` in five partial files, plus `ViewModels/SimMed`. The console drives the Sim Med engine (`Monitor.Physiology`) and implements `ISimOrderTarget` for the order bar. Rows that hold inputs are refreshed in place, so a refresh never steals focus. Overview per file.

| File | What it holds |
|---|---|
| SimMedViewModel.cs | The core: presets, transitions (with a custom one in seconds, `UseCustomTransition`), the vitals fields with `Apply` / `Revert`, `CycleNibp`, `ShowMonitor`, the `ISimOrderTarget` members. Every change is logged as a sim event. |
| SimMedViewModel.Layout.cs | Workspaces (`Workspace`, `IsPrepare` to `IsPlan`), Plan views, the collapse flags of the phase bar, ABCDE rail and score strip, the Resus bay sheet (`IsBayOpen`, `BayItem`), `ShowV1`. |
| SimMedViewModel.Treat.cs | The order bar (`OrderText`, `OrderPreview`, `OrderWarning`, `RunOrder`), the drug cart in drawers by effect (`CartDrawers`, one open at a time, the chosen drug's drawer opens; `SelectedDrugText`, `DoseCalcText`, `IsDoseHigh`, `GiveDose`), pumps, intervention groups, bleeds and transfusion, imaging, rhythm. |
| SimMedViewModel.Assess.cs | ABCDE finding groups (and the rail's), complications, the comorbidity library (built-in groups, then Saved), team decisions, the patient form (`ApplyPatient`). |
| SimMedViewModel.Plan.cs | Scenarios (`StartScenario`), the phase bar, scheduled steps (`AddScheduledStep`), the event log and review lists, the trend, `DrawVersion`, `Tick` (called by the view's clock). |
| SimMedViewModel.Devices.cs | Prepare › Devices (D156): `Rigs` (what the engine drives), the board addresses, `ConnectIvRig` / `DisconnectIvRig`, `ConnectBloodRig` / `DisconnectBloodRig`, the status lines (refreshed by `Tick` while Devices shows); the links close with the page. |
| SimMedViewModel.Remote.cs | The bedside remote (D157): `StartRemote`, `StopRemote`, `NewRemoteCode`, `RemoteCode`, `RemoteAddress`, `RemoteStatus`, `RemoteActions`; `RefreshRemote` (each tick) runs queued requests through `RunRemote` and publishes the snapshot. |
| SimMedViewModel.Voice.cs | Voice orders (D158): `Talk` (first press records, second recognises and fills `OrderText`; never runs it), `DownloadVoiceModel` / `CancelVoiceDownload` with progress, `CanTalk`, `VoiceTipText`, `VoiceStatus`; test seams `RecorderFactory`, `RecognizerFactory`, `VoiceModelPath`, `VoiceSupported`. |
| SimMedViewModel.Panels.cs | Pop-out panels (D153): `PopOut` (opens or brings forward a panel's window through `PanelWindowRequested`), `BringBack`, `PanelWindowClosed` (from the view), the `Is…Out` and `Show…Here` flags the console binds, `WorkspaceOut` with its placeholder (`ShowWorkspaceWindow`, `BringBackWorkspace`), `PoppedOutText`. With the bay out, the Resus bay button brings its window forward. |
| SimMedViewModel.Prepare.cs | Prepare (D152): `ScenarioItems` (built-in and saved, with `CanEdit`/`CanDelete` for the account), `PrepareMode` (viewer, editor, library), `NewScenario`, `EditScenario` (a copy when built in or not the account's), `CopyScenario`, `SaveScenario` (refuses a scenario with problems), `DeleteScenario` (asks first); the library (`LibraryRows`, `NewDrug`, `NewComorbidity`, `EditLibraryRow`, `SaveLibraryEntry`, `DeleteLibraryRow`); a library change reloads the drug lists, pumps and comorbidity chips. Starting a saved scenario links the run to it. |
| SimMed/ScenarioEditor.cs | The scenario editor: `ScenarioEditor` (name, brief, patient with `EditorChip` comorbidities, `VitalsEditor` resting vitals with `SuggestBaseline`, phases; `Build`, `ProblemText`), `PhaseEditor` (on-entry vitals left blank for no change, rhythm, complications, `BleedEditor`s; move up/down keeps triggers pointing at the same phases), `TriggerEditor`, `ExpectedEditor`, `Choice<T>`. |
| SimMed/LibraryEditors.cs | `DrugEditor` (name, class, units, reference dose, strength, half-life, onset, effect at the reference dose, bolus/infusion, thrombolytic, bleeding factor; `Problem`), `ComorbidityEditor` (name, short name, group, effect text, seven response modifiers), `UnitChoice`, `LibraryRow`. |
| SimMedViewModel.Review.cs | Plan › Review of a saved run (`ReviewRun`, `BackToLiveRun`; `ReviewTeamLabel`, `ReviewNotes`, `SaveReviewedRun` for its owner or staff; `ExportDebrief` PDF, `ExportRunCsv`) and scenario files (`ExportScenario`, `ImportScenario`, `ImportScenarioText`: saves the saved drugs and comorbidities the file carries that this installation lacks, then the scenario as the account's own). While a saved run is reviewed the live run does not overwrite Review. |
| SimMedViewModel.Runs.cs | Plan › Runs (D152): the run being recorded (`SimRunRecorder`; `RunStatusText`, `RunTeamLabel`, `RunTrainees` with `Accounts`, `RunNotes`; `SaveRun` keeps it and starts a new one, `NewRun` starts one without saving) and the saved runs the account may see (`SavedRuns`, "My sim runs" for a client account; `DeleteRun` asks with a first click). A scenario starting begins a new run. |
| SimMed/DrugCartRows.cs | `DrugCartDrawer` (a drawer: number, name, effect, its drugs, `IsOpen`, `Toggle`) and `DrugCartItem` (a drug in it: `IsSelected`, `Choose`). |
| SimMed/SimMedRows.cs | The workspace, Plan view and Resus bay item enums and the console's rows (pumps, bleeds, interventions, findings, complications, comorbidities, events, expectations, phases, imaging, trainees with `AccountChoice`, saved runs) with `SimMedText`. Plan views: Timeline, Score, Review, Runs. |
| SimMed/PatientMonitorViewModel.cs | The monitor: steps the engine with the instructor's ramped vitals, draws the ECG with `RhythmGenerator`, `EcgV1Trace` shown when `ShowV1`. |
