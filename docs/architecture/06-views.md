# Views

Part of the [Olympus architecture](../../architecture.md) file and function reference (§14). Written from the source at commit `0d8c37f` (version 2.9.3) on 20 November 2026.

The XAML of every window, page, pane and dialog with its code-behind. Each `.axaml` entry describes the screen: its regions, controls, bindings and user actions.

Every file has an overview and a table of its members with inputs, outputs and behaviour. Views (`.axaml`) list their regions and controls instead.

## Contents

- [Views](#views-1) (145 files)
- [Views/Boards](#viewsboards) (4 files)
- [Views/Designer](#viewsdesigner) (66 files)
- [Views/Reporting](#viewsreporting) (10 files)
- [Views/Shared](#viewsshared) (8 files)
- [Views/Simulation](#viewssimulation) (20 files)
- [Views/Simulation/Panels](#viewssimulationpanels) (43 files)
- [Views/Simulation/Workspaces](#viewssimulationworkspaces) (12 files)
- [Views/Simulation/Workspaces/Notebook](#viewssimulationworkspacesnotebook) (2 files)
- [Views (Sim Med console)](#views-sim-med-console) (16 files)

## Views

| File | Lines |
|---|---|
| [AdminView.axaml](#adminviewaxaml) | 496 |
| [AdminView.axaml.cs](#adminviewaxamlcs) | 11 |
| [AuditLogView.axaml](#auditlogviewaxaml) | 65 |
| [AuditLogView.axaml.cs](#auditlogviewaxamlcs) | 11 |
| [BackupRecoveryKeyView.axaml](#backuprecoverykeyviewaxaml) | 32 |
| [BackupRecoveryKeyView.axaml.cs](#backuprecoverykeyviewaxamlcs) | 11 |
| [BlackoutEditorView.axaml](#blackouteditorviewaxaml) | 72 |
| [BlackoutEditorView.axaml.cs](#blackouteditorviewaxamlcs) | 11 |
| [ClientReportViewerView.axaml](#clientreportviewerviewaxaml) | 321 |
| [ClientReportViewerView.axaml.cs](#clientreportviewerviewaxamlcs) | 15 |
| [CtProtocolsView.axaml](#ctprotocolsviewaxaml) | 130 |
| [CtProtocolsView.axaml.cs](#ctprotocolsviewaxamlcs) | 11 |
| [DashboardView.axaml](#dashboardviewaxaml) | 741 |
| [DashboardView.axaml.cs](#dashboardviewaxamlcs) | 62 |
| [DesignReturnToDraftView.axaml](#designreturntodraftviewaxaml) | 46 |
| [DesignReturnToDraftView.axaml.cs](#designreturntodraftviewaxamlcs) | 11 |
| [DicomViewerView.axaml](#dicomviewerviewaxaml) | 74 |
| [DicomViewerView.axaml.cs](#dicomviewerviewaxamlcs) | 237 |
| [DicomViewerWindow.axaml](#dicomviewerwindowaxaml) | 21 |
| [DicomViewerWindow.axaml.cs](#dicomviewerwindowaxamlcs) | 156 |
| [DocumentViewerView.axaml](#documentviewerviewaxaml) | 144 |
| [DocumentViewerView.axaml.cs](#documentviewerviewaxamlcs) | 300 |
| [DoseReportEditorView.axaml](#dosereporteditorviewaxaml) | 114 |
| [DoseReportEditorView.axaml.cs](#dosereporteditorviewaxamlcs) | 11 |
| [DoseReportPanel.axaml](#dosereportpanelaxaml) | 64 |
| [DoseReportPanel.axaml.cs](#dosereportpanelaxamlcs) | 11 |
| [DosimetryView.axaml](#dosimetryviewaxaml) | 226 |
| [DosimetryView.axaml.cs](#dosimetryviewaxamlcs) | 11 |
| [EquipmentManagerView.axaml](#equipmentmanagerviewaxaml) | 501 |
| [EquipmentManagerView.axaml.cs](#equipmentmanagerviewaxamlcs) | 15 |
| [ExistingFilesView.axaml](#existingfilesviewaxaml) | 35 |
| [ExistingFilesView.axaml.cs](#existingfilesviewaxamlcs) | 13 |
| [FollowUpsView.axaml](#followupsviewaxaml) | 239 |
| [FollowUpsView.axaml.cs](#followupsviewaxamlcs) | 11 |
| [HomeView.axaml](#homeviewaxaml) | 337 |
| [HomeView.axaml.cs](#homeviewaxamlcs) | 84 |
| [ImageSeriesDetailsView.axaml](#imageseriesdetailsviewaxaml) | 41 |
| [ImageSeriesDetailsView.axaml.cs](#imageseriesdetailsviewaxamlcs) | 11 |
| [ImageSeriesLinkView.axaml](#imageserieslinkviewaxaml) | 65 |
| [ImageSeriesLinkView.axaml.cs](#imageserieslinkviewaxamlcs) | 11 |
| [InputPageEntryView.axaml](#inputpageentryviewaxaml) | 123 |
| [InputPageEntryView.axaml.cs](#inputpageentryviewaxamlcs) | 184 |
| [InstrumentEditorView.axaml](#instrumenteditorviewaxaml) | 96 |
| [InstrumentEditorView.axaml.cs](#instrumenteditorviewaxamlcs) | 11 |
| [LoginView.axaml](#loginviewaxaml) | 126 |
| [LoginView.axaml.cs](#loginviewaxamlcs) | 31 |
| [MainWindow.axaml](#mainwindowaxaml) | 34 |
| [MainWindow.axaml.cs](#mainwindowaxamlcs) | 131 |
| [MeterImportPreviewView.axaml](#meterimportpreviewviewaxaml) | 71 |
| [MeterImportPreviewView.axaml.cs](#meterimportpreviewviewaxamlcs) | 8 |
| [PageCellTemplateSelector.cs](#pagecelltemplateselectorcs) | 32 |
| [PageConflictView.axaml](#pageconflictviewaxaml) | 26 |
| [PageConflictView.axaml.cs](#pageconflictviewaxamlcs) | 8 |
| [PageViewHelpers.cs](#pageviewhelperscs) | 116 |
| [PerformanceAveragesView.axaml](#performanceaveragesviewaxaml) | 126 |
| [PerformanceAveragesView.axaml.cs](#performanceaveragesviewaxamlcs) | 11 |
| [QcCheckEditorView.axaml](#qccheckeditorviewaxaml) | 52 |
| [QcCheckEditorView.axaml.cs](#qccheckeditorviewaxamlcs) | 11 |
| [QualityControlDetailView.axaml](#qualitycontroldetailviewaxaml) | 245 |
| [QualityControlDetailView.axaml.cs](#qualitycontroldetailviewaxamlcs) | 54 |
| [QualityControlGridView.axaml](#qualitycontrolgridviewaxaml) | 284 |
| [QualityControlGridView.axaml.cs](#qualitycontrolgridviewaxamlcs) | 12 |
| [QualityControlView.axaml](#qualitycontrolviewaxaml) | 155 |
| [QualityControlView.axaml.cs](#qualitycontrolviewaxamlcs) | 95 |
| [RecoveryKeyView.axaml](#recoverykeyviewaxaml) | 66 |
| [RecoveryKeyView.axaml.cs](#recoverykeyviewaxamlcs) | 11 |
| [ReferenceComponentEditorView.axaml](#referencecomponenteditorviewaxaml) | 170 |
| [ReferenceComponentEditorView.axaml.cs](#referencecomponenteditorviewaxamlcs) | 11 |
| [ReferenceModelEditorView.axaml](#referencemodeleditorviewaxaml) | 194 |
| [ReferenceModelEditorView.axaml.cs](#referencemodeleditorviewaxamlcs) | 11 |
| [ReleaseNotesView.axaml](#releasenotesviewaxaml) | 44 |
| [ReleaseNotesView.axaml.cs](#releasenotesviewaxamlcs) | 13 |
| [ReportTemplatesView.axaml](#reporttemplatesviewaxaml) | 288 |
| [ReportTemplatesView.axaml.cs](#reporttemplatesviewaxamlcs) | 65 |
| [ResourceEditorView.axaml](#resourceeditorviewaxaml) | 90 |
| [ResourceEditorView.axaml.cs](#resourceeditorviewaxamlcs) | 11 |
| [ResourceView.axaml](#resourceviewaxaml) | 401 |
| [ResourceView.axaml.cs](#resourceviewaxamlcs) | 11 |
| [SaveSeriesView.axaml](#saveseriesviewaxaml) | 174 |
| [SaveSeriesView.axaml.cs](#saveseriesviewaxamlcs) | 11 |
| [ServiceCallEditorView.axaml](#servicecalleditorviewaxaml) | 47 |
| [ServiceCallEditorView.axaml.cs](#servicecalleditorviewaxamlcs) | 11 |
| [SetPasswordView.axaml](#setpasswordviewaxaml) | 46 |
| [SetPasswordView.axaml.cs](#setpasswordviewaxamlcs) | 11 |
| [SettingsView.axaml](#settingsviewaxaml) | 333 |
| [SettingsView.axaml.cs](#settingsviewaxamlcs) | 11 |
| [ShieldingDesignEditorView.axaml](#shieldingdesigneditorviewaxaml) | 1260 |
| [ShieldingDesignEditorView.axaml.cs](#shieldingdesigneditorviewaxamlcs) | 59 |
| [ShieldingLeadEquivalentReviewView.axaml](#shieldingleadequivalentreviewviewaxaml) | 141 |
| [ShieldingLeadEquivalentReviewView.axaml.cs](#shieldingleadequivalentreviewviewaxamlcs) | 11 |
| [ShieldingVerificationEditorView.axaml](#shieldingverificationeditorviewaxaml) | 800 |
| [ShieldingVerificationEditorView.axaml.cs](#shieldingverificationeditorviewaxamlcs) | 16 |
| [ShieldingVerificationStartView.axaml](#shieldingverificationstartviewaxaml) | 44 |
| [ShieldingVerificationStartView.axaml.cs](#shieldingverificationstartviewaxamlcs) | 11 |
| [ShieldingView.axaml](#shieldingviewaxaml) | 565 |
| [ShieldingView.axaml.cs](#shieldingviewaxamlcs) | 11 |
| [SignTestView.axaml](#signtestviewaxaml) | 54 |
| [SignTestView.axaml.cs](#signtestviewaxamlcs) | 11 |
| [SiteContactsView.axaml](#sitecontactsviewaxaml) | 102 |
| [SiteContactsView.axaml.cs](#sitecontactsviewaxamlcs) | 11 |
| [SiteEditorView.axaml](#siteeditorviewaxaml) | 134 |
| [SiteEditorView.axaml.cs](#siteeditorviewaxamlcs) | 11 |
| [SiteSummaryView.axaml](#sitesummaryviewaxaml) | 120 |
| [SiteSummaryView.axaml.cs](#sitesummaryviewaxamlcs) | 11 |
| [SiteVisitView.axaml](#sitevisitviewaxaml) | 91 |
| [SiteVisitView.axaml.cs](#sitevisitviewaxamlcs) | 11 |
| [SuiteViewerView.axaml](#suiteviewerviewaxaml) | 166 |
| [SuiteViewerView.axaml.cs](#suiteviewerviewaxamlcs) | 40 |
| [TaskEditorView.axaml](#taskeditorviewaxaml) | 196 |
| [TaskEditorView.axaml.cs](#taskeditorviewaxamlcs) | 12 |
| [TestEntryCard.axaml](#testentrycardaxaml) | 267 |
| [TestEntryCard.axaml.cs](#testentrycardaxamlcs) | 15 |
| [TestEquipmentView.axaml](#testequipmentviewaxaml) | 174 |
| [TestEquipmentView.axaml.cs](#testequipmentviewaxamlcs) | 11 |
| [TestSessionEditorView.axaml](#testsessioneditorviewaxaml) | 679 |
| [TestSessionEditorView.axaml.cs](#testsessioneditorviewaxamlcs) | 279 |
| [TestSuitesView.axaml](#testsuitesviewaxaml) | 104 |
| [TestSuitesView.axaml.cs](#testsuitesviewaxamlcs) | 97 |
| [UnlockDatabaseView.axaml](#unlockdatabaseviewaxaml) | 66 |
| [UnlockDatabaseView.axaml.cs](#unlockdatabaseviewaxamlcs) | 11 |
| [UnitComparisonPanel.axaml](#unitcomparisonpanelaxaml) | 150 |
| [UnitComparisonPanel.axaml.cs](#unitcomparisonpanelaxamlcs) | 11 |
| [UnitComponentEditorView.axaml](#unitcomponenteditorviewaxaml) | 59 |
| [UnitComponentEditorView.axaml.cs](#unitcomponenteditorviewaxamlcs) | 11 |
| [UnitEditorView.axaml](#uniteditorviewaxaml) | 162 |
| [UnitEditorView.axaml.cs](#uniteditorviewaxamlcs) | 11 |
| [UnitImagesPanel.axaml](#unitimagespanelaxaml) | 164 |
| [UnitImagesPanel.axaml.cs](#unitimagespanelaxamlcs) | 18 |
| [UnitPerformancePanel.axaml](#unitperformancepanelaxaml) | 158 |
| [UnitPerformancePanel.axaml.cs](#unitperformancepanelaxamlcs) | 11 |
| [UnitReportEditorView.axaml](#unitreporteditorviewaxaml) | 71 |
| [UnitReportEditorView.axaml.cs](#unitreporteditorviewaxamlcs) | 11 |
| [UnitTestingPanel.axaml](#unittestingpanelaxaml) | 144 |
| [UnitTestingPanel.axaml.cs](#unittestingpanelaxamlcs) | 20 |
| [UserEditorView.axaml](#usereditorviewaxaml) | 116 |
| [UserEditorView.axaml.cs](#usereditorviewaxamlcs) | 11 |
| [ViewerFileDrop.cs](#viewerfiledropcs) | 37 |
| [ViewerHeaderTab.axaml](#viewerheadertabaxaml) | 148 |
| [ViewerHeaderTab.axaml.cs](#viewerheadertabaxamlcs) | 41 |
| [ViewerRibbonTabs.axaml](#viewerribbontabsaxaml) | 324 |
| [ViewerRibbonTabs.axaml.cs](#viewerribbontabsaxamlcs) | 73 |
| [ViewerSeriesTab.axaml](#viewerseriestabaxaml) | 74 |
| [ViewerSeriesTab.axaml.cs](#viewerseriestabaxamlcs) | 65 |
| [ViewerSidePanelView.axaml](#viewersidepanelviewaxaml) | 81 |
| [ViewerSidePanelView.axaml.cs](#viewersidepanelviewaxamlcs) | 12 |
| [ViewerSidePanelWindow.axaml](#viewersidepanelwindowaxaml) | 22 |
| [ViewerSidePanelWindow.axaml.cs](#viewersidepanelwindowaxamlcs) | 107 |
| [WalkthroughEntryView.axaml](#walkthroughentryviewaxaml) | 117 |
| [WalkthroughEntryView.axaml.cs](#walkthroughentryviewaxamlcs) | 26 |

### AdminView.axaml

`Views/AdminView.axaml` · 496 lines

The Administration page (x:DataType `AdminViewModel`). A banner stack (LoadErrorBanner bound to `Loading`, SuiteSeedBanner bound to `SeedBanner`) sits above a centred "administrator accounts only" lock message (shown when `!IsAuthorised`) and a `SubTabs` TabControl (shown when `IsAuthorised`) with four tabs: Accounts, Backups, Practice, Data. A DialogHost and ToastHost overlay both rows. The access gate here is visual only; the actual page gate is `HomeViewModel.CanOpenAdmin`.

| Region / control | Bound to | Purpose |
|---|---|---|
| LoadErrorBanner / SuiteSeedBanner | `Loading`, `SeedBanner` | Load failure banner and suite seed notice at the top |
| Lock message StackPanel | `IsAuthorised` (negated) | Shown to non-administrators who reach the page |
| Accounts tab toolbar | `AddUserCommand`, `EditUserCommand`, `ResetPasswordCommand`, `DeleteUserCommand`, `HasSelectedUser`, `CanDeleteSelected` | Add, edit, reset password, delete the selected account |
| Accounts filter box + Reload | `UserFilter`, `RefreshCommand` | Filters the account table, reloads it |
| Accounts TreeDataGrid | `UserSource` | Account table (row selection) |
| Role HelpTip and `UserSummary` | `UserSummary` | Explains Administrator, Physicist and Client roles; account count summary |
| Backups: automatic panel | `HasIntegrityWarning`, `IntegrityWarning`, `BackupSummary`, `BackupNowCommand`, `AutomaticBackups`, `BackupOnExit`, `IntervalOptions`/`IntervalHours`, `KeepCountOptions`/`KeepCount` | Integrity warning callout, Back Up Now, start/exit backup toggles, interval and keep-count combos |
| Backups: export / restore rows | `BackupDatabaseCommand`, `RestoreFromFileCommand` (parameter `$self`) | Export a database copy to a chosen file; restore from a chosen file (the button is passed so the VM can find the window) |
| Backups folder panel | `Backups`, `SelectedBackup`, `HasBackups`, `OpenBackupFolderCommand`, `RestoreSelectedBackupCommand`, `HasSelectedBackup` | ListBox of `BackupInfo` (created, file name, kind, size); open folder; restore selected |
| Asset Backup panel | `AssetBackup.AssetBackupFolderText`, `AssetBackup.AssetBackupFolder`, `AssetBackup.ChooseAssetBackupFolderCommand`, `AssetBackup.AssetBackupAfterAutomatic`, `AssetBackup.HasAssetBackupFolder`, `AssetBackup.AssetBackupSummary`, `AssetBackup.AssetStorageText`, `AssetBackup.IsAssetBackupRunning`, `AssetBackup.AssetBackupProgress`, `AssetBackup.AssetBackupProgressText`, `AssetBackup.BackUpAssetsNowCommand` (all on the child `AssetBackupViewModel`) | Incremental copy of the asset folder to a chosen folder, with progress bar |
| Practice Brand panel | `BrandName`, `BrandLine1..3`, `SavePracticeBrandCommand`, `ChooseLogoCommand`, `RemoveLogoCommand`, `HasPreview`, `HasLogo`, `BrandLogo`, `PreviewName`, `PreviewContact`, `HasPreviewContact` | Letterhead name and three contact lines, logo choose/remove, a literal white-paper letterhead preview |
| Test Intervals panel | `Intervals` (`ModalityIntervalRow`: `Modality`, `Options`, `Choice`, `IsCustom`, `CustomMonths`, `ApplyCustomCommand`, `HasCustomProblem`, `CustomProblem`) | Per-modality test interval combo with a custom-months entry and Apply |
| Data: Database panel | `AppStateLabel`, `DatabasePath`, `DatabaseSize`, `Counts` (`SystemCount`: `Label`, `Value`), `ShowAuditTrailCommand`, `AddDemoDataCommand`, `CanChangeDemoData` | Database facts, row counts, Audit Trail dialog, add demo data |
| Data: Folders and Demonstration Data panel | `OpenDataFolderCommand`, `OpenLogFolderCommand`, `RemoveDemoDataCommand`, `CanChangeDemoData` | Open data/log folders, remove demo data |
| DialogHost / ToastHost | `Dialog`, `Toast` | Overlay hosts (span both rows) |

### AdminView.axaml.cs

`Views/AdminView.axaml.cs` · 11 lines

Code-behind for AdminView; only calls `InitializeComponent`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `AdminView` (class) | - | - | UserControl partial class for the admin page |
| `AdminView()` | - | - | Calls `InitializeComponent()` |

### AuditLogView.axaml

`Views/AuditLogView.axaml` · 65 lines

Dialog card (width `DialogWidthEditor`) for the read-only Audit Trail (x:DataType `AuditLogViewModel`). Header is a `DialogHeader` with the explanatory lead and close command; body is a filter box, a count line, a fixed four-column header (WHEN, USER, RECORD, CHANGE; widths 170/150/200/*) and a ListBox of `AuditEntry` rows using the same column widths; an empty-state overlay shows when `HasNoEntries`. Footer is a `DialogFooter` with only a Close button. `DialogKeys.CancelCommand` maps Escape to `CloseCommand`.

| Region / control | Bound to | Purpose |
|---|---|---|
| Filter TextBox | `FilterText` | Filter by user, record, field or value |
| Count line | `CountText` | How many entries shown |
| ListBox | `Entries` (`AuditEntry`: `At`, `UserName`, `Entity`, `EntityId`, `Action`, `Summary`) | One row per audit entry; time formatted `yyyy-MM-dd HH:mm:ss` |
| Empty state | `HasNoEntries` | "No audit entries match this filter." |
| DialogFooter | `Message`, `CloseCommand` | Status message and Close |

### AuditLogView.axaml.cs

`Views/AuditLogView.axaml.cs` · 11 lines

Code-behind for AuditLogView; only `InitializeComponent`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `AuditLogView` (class) | - | - | UserControl partial class |
| `AuditLogView()` | - | - | Calls `InitializeComponent()` |

### BackupRecoveryKeyView.axaml

`Views/BackupRecoveryKeyView.axaml` · 32 lines

The "Recovery Key Needed" dialog (x:DataType `BackupRecoveryKeyViewModel`): a sentence about the backup, a recovery key box and the buttons.

| Region / control | Bound to | Purpose |
|---|---|---|
| Header | `DialogTitle`, `Lead` | Title and what the backup is |
| Recovery key box (placeholder "XXXXX-XXXXX-XXXXX-…"), error text | `RecoveryKeyText`, `ValidationMessage` | The other computer's key |
| Buttons | `CancelCommand`, `OpenCommand` ("Open Backup") | Cancel, check the key |

### BackupRecoveryKeyView.axaml.cs

`Views/BackupRecoveryKeyView.axaml.cs` · 11 lines

Code-behind for BackupRecoveryKeyView: only `InitializeComponent()`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BackupRecoveryKeyView` (class) | - | - | UserControl |
| `BackupRecoveryKeyView()` | - | - | Calls `InitializeComponent()` |

### BlackoutEditorView.axaml

`Views/BlackoutEditorView.axaml` · 72 lines

Modal dialog editor (x:DataType `BlackoutEditorViewModel`) for blacking out burned-in text on DICOM images. Left: a 560 px tall viewport hosting a `DicomImageCanvas` (bound to `Pane` and `Tool`, image text hidden). Right (320 px): a rectangles list with Apply-to-all and Preview toggles, a "Suggest from ultrasound regions" button, status text, a ListBox of `BlackoutRegionItem` with per-row remove, and an "No identifying text remains" confirmation checkbox. Footer has Cancel and Done. Save key maps to `ApplyCommand`, cancel to `CancelCommand`.

| Region / control | Bound to | Purpose |
|---|---|---|
| DialogHeader | `Title`, `CancelCommand` | Title and instructions |
| DicomImageCanvas | `Pane`, `Tool` | Image canvas where rectangles are dragged |
| `ApplyToAll` checkbox | `ApplyToAll`, `IsMultiImage` | New rectangles cover every image (only when several images) |
| Preview checkbox | `PreviewBlackout` | Toggle preview of the black-out vs outlines |
| Suggest button | `SuggestFromRegionsCommand` | Ultrasound: cover everything outside recorded regions |
| Status text | `StatusText` | Message, shown when non-null |
| Regions ListBox | `Regions` (`BlackoutRegionItem`: `Text`, `ScopeText`), per-row `RemoveRegionCommand` via `$parent[UserControl]` DataContext | List and remove rectangles; "No rectangles yet." when `!HasRegions` |
| Confirm checkbox | `IsConfirmed` | Required confirmation that no identifying text remains |
| DialogFooter | `ValidationMessage`, `CancelCommand`, `ApplyCommand` | Done and Cancel |

### BlackoutEditorView.axaml.cs

`Views/BlackoutEditorView.axaml.cs` · 11 lines

Code-behind for BlackoutEditorView; only `InitializeComponent`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BlackoutEditorView` (class) | - | - | UserControl partial class |
| `BlackoutEditorView()` | - | - | Calls `InitializeComponent()` |

### ClientReportViewerView.axaml

`Views/ClientReportViewerView.axaml` · 321 lines

The Client Report Viewer page (x:DataType `ClientReportViewerViewModel`): the Equipment Manager layout without any add/edit/delete. Row 0 is a LoadErrorBanner. Row 1 holds two mutually exclusive states: a `SitePicker` (shown while `IsSitePickerOpen`) with site cards, filter, state combo and scope note; and the open-site layout (`IsSiteOpen`) - the shared `OpenSiteBand` (a `SiteBand` with photo, address, contacts, status, switcher combo and a details flyout with unit counts by modality; here with a Contacts button as its actions) above two columns (1 : 1.6). The left column is a panel that is either the unit list (TreeDataGrid, filter, empty states) or the dose report list, chosen by `ViewMode`. The right column is either the dose report (`DoseReportPanel` with Export PDF) or the unit workspace with header (name, context, status badge) and a seven-tab control: Details, Test Results, Performance, Reference Comparisons, Shielding Designs, Reports, Images.

| Region / control | Bound to | Purpose |
|---|---|---|
| SitePicker | `IsSitePickerOpen`, `SiteCards`, `OpenSiteCommand`, `ReloadCommand`, `SiteFilterString`, `SiteStates`, `SelectedSiteState`, `SiteSummaryText`, `ClearSiteFilterCommand`, `ScopeText`, `Loading.HasError` | Site cards for the sites the account may see |
| OpenSiteBand (shared `SiteBand`) | `SitePhoto`, `BandAddress`, `BandContact`, `BandContactTip`, `BandPhone`, `ParentFacility`, `Shortcode`, `TestStatus`, `SiteOwner`, `ShowSitePickerCommand`, `SiteList`, `SwitcherSite` | Site header with a site switcher |
| Details flyout counts | `SiteUnitCounts` (inherits the DataContext: `TotalUnitCount` and the per-modality `...Count` properties) | Units at the site by modality |
| Contacts button | `ManageContactsCommand`, `FacilitySelected` | See every contact for the site |
| Units panel | `ShowUnits`, `ViewModes`, `ViewMode`, `UnitFilterString`, `IsUnitFiltering`, `SourceUnit`, `SiteHasNoUnits`, `NoUnitsMatch`, `ClearUnitFilterCommand` | Unit table with filter and empty states |
| Dose reports panel | `ShowDosimetry`, `DoseReports`, `SelectedDoseReport`, `HasNoDoseReports` | List of `DoseReportDisplay` (title, patient, result summary) |
| Dose report pane | `HasSelectedDoseReport`, `ExportDoseReportCommand`, `SelectedDoseReport` | `DoseReportPanel` and Export PDF |
| Unit header | `UnitSelected`, `SelectedUnit`, `SelectedUnitContext`, `IsSelectedUnitPass/Warning/Fail/Neutral`, `SelectedUnitStatusText` | Make/model title and one of four status badges |
| Unit tabs | `SelectedUnitTabIndex`, `UnitDetailsCard` (`SelectedUnit`, `UnitPhoto`), `Testing` (UnitTestingPanel, UnitPerformancePanel, UnitComparisonPanel), `DesignsTab`, `ReportsTab`, `Images` | The unit workspace; tab order is relied on by the VM's index constants |
| Designs tab | `DesignsTab.SelectedDesignSummary`, `HasSelectedDesign`, `ViewDesignReportCommand`, `DesignSource`, `ShowNoDesigns` | Shielding designs table and View Design Report |
| Reports tab | `ReportsTab.SelectedReport.Notes`, `HasSelectedReport`, `ViewReportCommand`, `ReportSource`, `ShowNoReports` | Reports table and View Report |
| DialogHost / ToastHost | `Dialog`, `Toast` | Overlays |

### ClientReportViewerView.axaml.cs

`Views/ClientReportViewerView.axaml.cs` · 15 lines

Code-behind for ClientReportViewerView; only `InitializeComponent`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ClientReportViewerView` (class) | - | - | UserControl partial class |
| `ClientReportViewerView()` | - | - | Calls `InitializeComponent()` |

### CtProtocolsView.axaml

`Views/CtProtocolsView.axaml` · 130 lines

Read-mostly list of default CT manufacturer protocols (x:DataType `CtProtocolsViewModel`). Shows an intro line, an empty state when `IsEmpty`, then one Panel per `CtProtocolCard`: a header (name, patient and CTDIvol phantom, ACR reference value, pass/fail limit), a four-way status badge (below reference / above reference / exceeds pass-fail / not entered) and either an editable three-column grid of `ReferenceFieldEditor` fields (`IsEditable`) or a read-only two-column grid of `DetailRow` (`IsReadOnly`). A footnote closes the page.

| Region / control | Bound to | Purpose |
|---|---|---|
| Intro / Footnote | `Intro`, `Footnote` | Explanatory text |
| Empty state | `IsEmpty` | "No default manufacturer protocols." |
| Protocol cards | `Protocols` (`CtProtocolCard`: `Name`, `Patient`, `PhantomText`, `ReferenceText`, `PassFailText`) | One panel per protocol |
| Status badges | `IsBelowReference`, `IsAboveReference`, `ExceedsPassFail`, `IsNotEntered`, `StatusText` | CTDIvol check result |
| Editor fields | `Fields` (`ReferenceFieldEditor`: `Label`, `Placeholder`, `Value`, `IsTextEntry`, `IsChoice`, `Options`, `SelectedOption`), `IsEditable` | Edit protocol parameters (TextBox or ComboBox per field) |
| Read-only rows | `Rows` (`DetailRow`: `Label`, `Value`, `IsEmpty`), `IsReadOnly` | Recorded values |

### CtProtocolsView.axaml.cs

`Views/CtProtocolsView.axaml.cs` · 11 lines

Code-behind for CtProtocolsView; only `InitializeComponent`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `CtProtocolsView` (class) | - | - | UserControl partial class |
| `CtProtocolsView()` | - | - | Calls `InitializeComponent()` |

### DashboardView.axaml

`Views/DashboardView.axaml` · 741 lines

The Dashboard page (x:DataType `DashboardViewModel`). Layout: a banner and four `AttentionTile` buttons (UniformGrid, 4 columns; a click toggles a filter on the worklist) over a 2:1 two-column grid. Left: "Needs attention" panel with header (title, hint, Clear filter, last updated, Reload), a scrolling grouped worklist (`WorkGroup` bands of `WorkItem` rows: title/detail, status chip, optional "Schedule this test" icon button, labelled action button; shared-size columns), an empty state and a QC/follow-up summary line. Right (scrolling): the Today/schedule panel with Day/Week/Month zoom buttons, New task, period navigation, a week strip or six-week month grid (`CalendarDayCell` buttons with task dots), the selected day's agenda (`CalendarTask` cards with stripe, time, title, assignee, board badge, status badge), an empty state, a board filter line with Open Boards, and a selected-task detail block (description, notes, attachment thumbnails, Mark complete / Approve / Edit / Delete). Below it a "Units by modality" panel with a bar strip (`ChartSlice` rows) and a Charts flyout holding a carousel of pie (LiveCharts `PieChart` plus legend) or column (`CartesianChart`) charts with a "Go to chart" combo and previous/next arrows. All calendar, stripe, task-card and modality-bar styles are declared in the view's own `UserControl.Styles`.

| Region / control | Bound to | Purpose |
|---|---|---|
| Tiles | `Tiles` (`AttentionTile`: `Label`, `Count`, `Hint`, `IsActive`, `IsUrgent`, `IsWarning`, `AccessibleName`), `ToggleFilterCommand` | Four attention counts; click filters the worklist |
| Worklist header | `WorklistTitle`, `WorklistHint`, `IsFiltered`, `ClearFilterCommand`, `LastUpdated`, `RefreshCommand` | Title, filter state, reload |
| Worklist | `WorklistGroups` (`WorkGroup.Header`, `Items`), `HasWorklistItems` | Grouped rows |
| Worklist row | `WorkItem.Title/Detail/StateText/IsFail/IsWarning/DueText/HasScheduleShortcut/Unit/ActionLabel/ActionTip`, `ScheduleDueTestCommand`, `RunWorkActionCommand` | Status chip, schedule shortcut, one labelled action |
| Worklist empty state / QcSummary | `WorklistEmptyTitle`, `WorklistEmptyHint`, `QcSummary` | Nothing-to-do text; foot summary line |
| Schedule header | `ScheduleTitle`, `SelectedDateTitle`, `ScheduleScopeText`, `SetZoomCommand` (parameter `CalendarZoom`), `IsDayZoom/IsWeekZoom/IsMonthZoom`, `AddTaskCommand` | Zoom segment and New task |
| Period line | `PeriodTitle`, `PeriodSummary`, `GoToTodayCommand`, `SelectedDateIsToday`, `PreviousPeriodCommand/Tip`, `NextPeriodCommand/Tip` | Navigate periods |
| Week strip / Month grid | `WeekDays`, `WeekdayNames`, `CalendarDays` (`CalendarDayCell`: `Date`, `DayNumber`, `IsCurrentMonth`, `IsToday`, `IsSelected`, `HasTasks`, `HasManyTasks`, `ToolTipText`), `SelectDayCommand` | Day selection |
| Agenda | `TasksForSelectedDate` (`CalendarTask`), `HasTasksForSelectedDate`, `SelectTaskCommand` | Day's tasks |
| Boards line | `HasBoardFilters`, `BoardFilters`, `SelectedBoardFilter`, `UnscheduledText`, `OpenBoardsPageCommand` | Board filter and link to Boards page |
| Selected task detail | `HasSelectedTask`, `SelectedTask.*`, `SelectedTaskAttachments` (`TaskAttachment.Thumbnail/FileName`), `MarkSelectedCompleteCommand`, `ApproveSelectedCommand`, `EditSelectedTaskCommand`, `DeleteSelectedTaskCommand`, `CanCompleteSelectedTask`, `CanApproveSelectedTask`, `CanEditSelectedTask` | Task details and permitted actions |
| Units by modality | `ModalityBreakdown`, `ModalityMax`, `HasModalityBreakdown`, `UnitsAndSitesText`, `UpToDateText` | Bar per modality (shared-size columns) |
| Charts flyout | `ChartTitle`, `ChartNote`, `ChartTitles`, `OnGoToChartPicked` handler, `CanStepCharts`, `ChartPosition`, `PreviousChartCommand`, `NextChartCommand`, `IsPieChart`, `ChartSeries`, `ChartLegend`, `IsColumnChart`, `ChartXAxes`, `ChartYAxes`, `HasChartData`, `ChartEmptyText`, `HasUnits` | Carousel of dashboard charts |
| DialogHost / ToastHost | `Dialog`, `Toast` | Overlays (task editor etc.) |

### DashboardView.axaml.cs

`Views/DashboardView.axaml.cs` · 25 lines

Code-behind for DashboardView: handles the "Go to chart" combo. Worklist destinations are opened by the shell (`HomeViewModel.OpenDashboardDestination`), which subscribes to `DashboardViewModel.OpenRequested` when it opens the Dashboard; the view has no navigation code.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DashboardView` (class) | - | - | UserControl partial class |
| `DashboardView()` | - | - | Calls `InitializeComponent()` |
| `OnGoToChartPicked` | `sender` (object) - the ComboBox; `e` (SelectionChangedEventArgs) | void | If the combo has `SelectedIndex >= 0` and the DataContext is a `DashboardViewModel`, runs `GoToChartCommand` with the index then posts a UI-thread action that resets `SelectedIndex` to -1 |

### DesignReturnToDraftView.axaml

`Views/DesignReturnToDraftView.axaml` · 46 lines

Small modal dialog (DataContext `DesignReturnToDraftViewModel`, D127) in which an administrator takes an approved shielding design back to Draft. The primary action is the footer's (as in `ImageSeriesDetailsView`'s amendment reason): Ctrl+S runs `ReturnToDraftCommand`, Esc runs `CancelCommand`; Enter in the multi-line reason box adds a line.

| Region / control | Bound to | Purpose |
|---|---|---|
| `DialogHeader` "Return to Draft" | `CancelCommand` | Title, lead (the reason is audited) and close |
| Summary | `Summary` | Which design and revision |
| Reason * | `Reason`, `ReasonError` | The required reason (multi-line) |
| `DialogFooter` | `ValidationMessage`, `CancelCommand`, `ReturnToDraftCommand` | Cancel and the primary Return to Draft |

### DesignReturnToDraftView.axaml.cs

`Views/DesignReturnToDraftView.axaml.cs` · 11 lines

Empty code-behind.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DesignReturnToDraftView()` | - | - | InitializeComponent only |

### DicomViewerView.axaml

`Views/DicomViewerView.axaml` · 74 lines

The DICOM Viewer page and the reusable viewer surface (x:DataType `DicomViewerViewModel`, focusable). Row 0 is a ribbon panel (visible when `ShowsRibbon`): the shared `ViewerRibbonTabs` control (tabs Home, Layout, Image), a right-aligned status line and a hide/show-ribbon chevron button. Row 1 (`PageBody`) is two columns: `PanesColumn` with an ItemsControl of `ViewerPaneViewModel` panes in a UniformGrid (columns from `PaneColumns`), each a `DicomImageCanvas` sharing the viewer's `Tool` and `ShowImageText`, plus a compact-chrome status callout over the lower left when the ribbon is hidden; and `SidePanelHost`, a Border whose child (a `ViewerSidePanelView`) is created in code. A DialogHost covers both rows.

| Region / control | Bound to | Purpose |
|---|---|---|
| Ribbon panel | `ShowsRibbon` | Hidden in the Compact chrome used by Simulation workspaces |
| `RibbonTabs` (ViewerRibbonTabs) | - | Home/Layout/Image tabs; names shared into this view by `ViewerRibbonTabs.ShareNames` |
| `StatusLine` | `StatusText` | Last action result, width managed by code-behind |
| Ribbon toggle button | `ToggleRibbonCommand`, `RibbonToggleTip`, `IsRibbonMinimised` | Collapses/expands the ribbon groups |
| `PanesColumn` ItemsControl | `Panes`, `PaneColumns`, `Tool`, `ShowImageText` | Image panes |
| `CompactStatus` | `ShowsRibbon` (negated), `StatusText` | Status callout when no ribbon |
| `SidePanelHost` | - | Hosts the code-created side panel (Series, Measurements, Header, Profile) |
| DialogHost | `Dialog` | Viewer dialogs (Save Series, etc.) |

### DicomViewerView.axaml.cs

`Views/DicomViewerView.axaml.cs` · 237 lines

Code-behind for the viewer surface. It wires the shared ribbon, creates the side panel in code, manages the side panel pop-out window (docked / popped out / expanded), sizes the status line against the ribbon tabs, makes a clicked pane the active pane, and implements the viewer keyboard shortcuts with a tunnelling KeyDown handler. Subscribes to the view model's `PropertyChanged`, `SidePanelWindowRequested` and `SidePanelWindowCloseRequested` for the lifetime of the DataContext.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DicomViewerView` (class) | - | - | UserControl hosting the viewer; fields `_watchedVm`, properties `SidePanel`, `SidePanelWindow`, `KeepSidePanelWindowOnDetach` |
| `DicomViewerView()` | - | - | `InitializeComponent`; `ViewerRibbonTabs.ShareNames(this)`; creates `SidePanel = new ViewerSidePanelView()` into `SidePanelHost`; hooks `RibbonTabs.PaneFocusRequested` to `FocusActivePane`; adds tunnelling `KeyDown` and `PointerPressed` handlers; `ViewerFileDrop.Attach` (drag-drop of files into the viewer); `PageBody.SizeChanged` to `UpdateSidePanelWidth`; `RibbonTabs.Ribbon.LayoutUpdated` to `UpdateStatusLineWidth` |
| `StatusLineMinWidth`, `StatusLineMaxWidth`, `StatusLineGap` (consts) | - | - | 60, 480 and 8 px limits for the status line |
| `UpdateStatusLineWidth` | - | void (internal) | Finds the right-most edge of visible `TabItem` descendants of the ribbon, computes the free space up to the hide-ribbon button (the status line's right margin) and sets the status line's `IsVisible` (hidden under 60 px) and `MaxWidth` (up to 480), only when changed |
| `FocusActivePane` | - | void (internal) | Focuses the `DicomImageCanvas` whose `Pane` is the view model's `ActivePane` |
| `Vm` (property) | - | `DicomViewerViewModel?` | `DataContext` cast |
| `OnDataContextChanged` | `e` (EventArgs) | void | Detaches handlers from the previous VM and closes any side panel window; stores and subscribes the new VM; sets `SidePanelHost.IsVisible` (hidden while popped out, else `ShowsSidePanel`) and updates the side column width |
| `OnSidePanelWindowRequested` | `sender`, `e` | void | Pops the side panel out: if no TopLevel window owner, resets `SidePanelMode` to Docked; otherwise detaches the panel from the host, hides the host, shows a `ViewerSidePanelWindow` over the owner and tracks its `Closed` |
| `OnSidePanelWindowCloseRequested` | `sender`, `e` | void | Closes the side panel window |
| `CloseSidePanelWindow` | - | void (private) | `SidePanelWindow?.Close()` |
| `OnSidePanelWindowClosed` | `sender`, `e` | void | Unsubscribes, clears the window's `SidePanel`, re-docks the panel into `SidePanelHost`, restores visibility from `ShowsSidePanel`, sets `SidePanelMode` back to Docked if it was PoppedOut, updates width |
| `MoveOutOf` | `slot` (Decorator) - the current parent slot | void (internal) | For a host moving this view to another parent: sets `KeepSidePanelWindowOnDetach`, clears `slot.Child`; if the side panel is hidden and not popped out, replaces it with a fresh `ViewerSidePanelView` (avoids a retained-visual leak); throws `ArgumentNullException` for a null slot |
| `OnDetachedFromVisualTree` | `e` | void | Closes the side panel window unless `KeepSidePanelWindowOnDetach` |
| `OnViewModelPropertyChanged` | `sender`, `e` (PropertyChangedEventArgs) | void | On `SidePanelMode`/`IsSidePanelExpanded` updates width; on `ShowsSidePanel` (when not popped out) updates the host's visibility |
| `UpdateSidePanelWidth` | - | void (private) | Sets `SidePanelHost.Width` to `SidePanelLayout.Docked` or `SidePanelLayout.ExpandedWidth(panes + side width)` when expanded; not animated |
| `OnAnyPointerPressed` | `sender`, `e` (PointerPressedEventArgs) | void | Tunnelling: unless the source is in a hosted dialog, if it sits inside a `DicomImageCanvas` whose `Pane` is one of `vm.Panes`, sets `vm.ActivePane` to it |
| `LeavesKeyAlone` | `source` | bool | `PageViewHelpers.IsInsideHostedDialog` (bounded by this view), or the source is a TextBox, Button, ListBoxItem, ComboBox, CheckBox, TabItem or NumericUpDown |
| `OnKeyDown` | `sender`, `e` (KeyEventArgs) | void | Tunnelling shortcut handler; every shortcut is a plain key (any of Ctrl, Alt, Shift, Win held: the key passes through), and keys `LeavesKeyAlone` names are ignored. Up/Down step 1 slice, PageUp/PageDown 10; Space toggles cine; T toggles image text; Escape sets the Pointer tool; Delete/Backspace deletes the selected annotation; digits 1-6 and numpad 1-6 apply window preset N; otherwise a tool key via `ViewerShortcuts.ToolFor`. Sets `e.Handled = true` for every handled key |

### DicomViewerWindow.axaml

`Views/DicomViewerWindow.axaml` · 21 lines

A ShadUI window hosting a `DicomViewerView` (margin 16) inside a `LayoutTransformControl` named `ScaleHost` that carries the UI scale. Title is bound to `HostTitle`, centred over its owner, with the Olympus icon. The viewer's dialogs use the DialogHost inside the view. x:DataType `DicomViewerViewModel`.

| Region / control | Bound to | Purpose |
|---|---|---|
| Window | `HostTitle` | Window title |
| `ScaleHost` LayoutTransformControl | - | Scaled by `UiScaleService.FollowScale` |
| `DicomViewerView` | window DataContext | The viewer surface |

### DicomViewerWindow.axaml.cs

`Views/DicomViewerWindow.axaml.cs` · 156 lines

Window class that opens saved or simulated image series in a separate viewer window over the main window. Keeps a static list of open windows so sign-out can close them all (closing disposes each view model, which writes unsaved measurements).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DicomViewerWindow` (class) | - | - | `ShadUI.Window`; constants `MinContentWidth` 720, `MinContentHeight` 480, `MinInitialWidth` 1000, `MinInitialHeight` 700; static `OpenWindows` list |
| `DicomViewerWindow()` | - | - | `InitializeComponent`; `UiScaleService.FollowScale(this, ScaleHost, ApplyMinimumSize)`; re-applies the minimum size on `Opened` |
| `ApplyMinimumSize` | `scale` (double) - UI scale | void | Looks up the screen (own, or the owner's) and sets `MinWidth`/`MinHeight` from `MinimumSize` |
| `MinimumSize` | `workingArea` (PixelSize?), `scaling` (double) - screen scaling, `uiScale` (double) | (double Width, double Height) (internal static) | 720x480 times `uiScale`, capped to 95% of working-area width and working-area height minus 48 (device-independent); uncapped without a screen |
| `Show` | `owner` (Window), `vm` (DicomViewerViewModel) | DicomViewerWindow (public static) | Computes the initial size, creates the window with the DataContext, registers it in `OpenWindows`, removes it and disposes the VM on `Closed`, shows it over `owner` |
| `OpenWindows` / `OpenCount` | - | List / int | Static list of open viewer windows; count of them |
| `CloseAll` | - | void (static) | Closes every open viewer window (iterates a copy); meant for sign-out while the user is still signed in |
| `InitialSize` | `owner` (Size), `workingArea` (PixelSize?), `scaling` (double), `uiScale` (double, default 1) | (double, double) (internal static) | 80% of the owner size, at least 1000x700 times `uiScale`, capped the same way as `MinimumSize` |
| `OptionsForCurrentUser` | - | `ViewerHostOptions` (public static) | Read-only with no annotation saving when `GlobalConfig.currentUser` exists and `!ClientAccess.CanEdit(user)`; otherwise editable |
| `OpenAsync` | `series` (ImageSeries), `sliceIndex` (int?, optional), `compareWithBaseline` (bool) | Task (public static async) | Returns silently without a classic-desktop main window. Creates a VM with `OptionsForCurrentUser`, shows the window, awaits `OpenSavedAsync(series)`, jumps to `sliceIndex` (mapped via `ScannedSliceOf`, no notification) and optionally runs `CompareWithBaselineCommand` |
| `SimulatedOptions` | - | `ViewerHostOptions` (static property) | Read-only, nothing saved, for every account |
| `OpenSimulatedAsync` | `paths` (IReadOnlyList<string>) - folder or files | Task (public static async) | Same owner check; creates a VM with `SimulatedOptions`, shows the window, awaits `OpenSimulatedAsync(paths)` |

### DocumentViewerView.axaml

`Views/DocumentViewerView.axaml` · 144 lines

Dialog card (width `DialogWidthEditorWide`, named `Frame`) that previews a PDF, image, Word document or text file (x:DataType `DocumentViewerViewModel`; Escape maps to `CloseCommand`). Header is a `DialogHeader` (`Title`, `Subtitle`). The body is two columns: the document area (`DocumentArea` border holding a `DocumentScroll` ScrollViewer with a `LayoutTransformControl` bound to `ZoomTransform`, a loading indicator and a "can't show it" message with an Open in app button) and a 96 px tool column (page up/down with page text when `HasPages`, zoom in/reset/out when `ShowContent`, Open in app). The scroll content is a Panel with four mutually exclusive white pages: PDF page image (880 wide), image (max 1120x620, down-scale only), Word (`WordHost` ContentControl, filled in code, 72/64 padding) and text (selectable monospace, with a "first 2 MB only" note). Footer has a Close button. Page style `Border.Page` is a white sheet with shadow in both themes.

| Region / control | Bound to | Purpose |
|---|---|---|
| DialogHeader | `Title`, `Subtitle`, `CloseCommand` | Title and subtitle |
| Page tools | `HasPages`, `PreviousPageCommand`, `PageText`, `NextPageCommand` | Page navigation (PDF) |
| Zoom tools | `ShowContent`, `ZoomInCommand`, `ZoomText`, `ResetZoomCommand`, `ZoomOutCommand` | Zoom steps; reset to 100 % |
| Open in app buttons | `OpenExternallyCommand` (parameter `$self`) | Open the file in its external application |
| `DocumentArea` / `DocumentScroll` | `ShowContent`, `ZoomTransform` | Scrolling document viewport, sized by code-behind |
| PDF / Image pages | `IsPdf`, `IsImage`, `Picture` | Rendered page bitmap or image |
| `WordHost` | `IsWord` | Receives controls from `WordRenderer` |
| Text page | `IsText`, `Text`, `TextTruncated` | Plain text file |
| Loading / message panels | `IsLoading`, `HasMessage`, `Message` | State overlays |
| DialogFooter | `CloseCommand` | Close |

### DocumentViewerView.axaml.cs

`Views/DocumentViewerView.axaml.cs` · 300 lines

Code-behind for the document viewer dialog plus the `WordRenderer` helper class. The view fits the dialog and document area to the room the dialog host (or window) offers, picks an opening zoom for PDFs, implements mouse-wheel zoom (Ctrl/Cmd) and wheel page turning at page edges, enables middle-button panning, renders parsed Word content into controls, and disposes the view model when it leaves the visual tree.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| Constants | - | - | `SmallestDocumentAreaHeight` 480, `DialogChromeHeight` 280, `WindowSideMargins` 96, `SmallestDialogWidth` 720, `PdfPageWidth` 880, `PageSideMargins` 64, `LargestOpeningZoom` 150, `PageTurnPauseMilliseconds` 300 |
| `DocumentViewerView` (class) | - | - | UserControl; fields `_viewModel`, `_dialogScroll`, `_room`, `_openingZoomSet`, `_nextPageTurnAt` |
| `DocumentViewerView()` | - | - | `InitializeComponent`; tunnelling (handled-events-too) `PointerWheelChanged` handler on `DocumentScroll`; `MiddleDragPan.Attach(DocumentScroll)` |
| `OnDocumentWheel` | `sender`, `e` (PointerWheelEventArgs) | async void | Ctrl/Cmd wheel zooms via `ZoomByWheel`. Otherwise asks the VM `PageStepForWheel(delta, offset, extent, viewport)`; if a page turn is due (and 300 ms have passed since the last) awaits `GoToPage(PageNumber + step)` and then places the scroll at the top (forward) or bottom (back) of the new page. Marks the event handled when it zooms or computes a non-zero step |
| `OnAttachedToVisualTree` | `e` | void | Finds the dialog's outer ScrollViewer, picks the room (the `ShadUI.DialogHost` ancestor, else the TopLevel), subscribes to its `SizeChanged`, runs `FitToWindow`, and subscribes `ShrinkDocumentAreaToFitDialog` and `SetOpeningZoom` to `LayoutUpdated` |
| `OnWindowSizeChanged` | `sender`, `e` | void | Calls `FitToWindow` |
| `FitToWindow` | - | void (private) | From the room's size: `Frame.MaxWidth = max(720, width - 96)`; `DocumentArea.Height` and `MaxHeight = max(480, height - 280)`; does nothing for a zero size |
| `SetOpeningZoom` | `sender`, `e` | void | Once, when a PDF's content first shows and the viewport has width: if `Zoom` is still 100, sets it to the largest 25-step zoom, clamped 100..150, at which an 880 px page plus 64 px margins fits the viewport |
| `ZoomByWheel` | `wheelDelta` (double), `modifiers` (KeyModifiers) | bool (internal) | If Ctrl or Meta is held, delta non-zero and a VM exists, executes `ZoomInCommand` (delta > 0) or `ZoomOutCommand` and returns true; otherwise false |
| `ShrinkDocumentAreaToFitDialog` | `sender`, `e` | void | If the dialog's outer scroller overflows by more than 0.5 px, reduces `DocumentArea.MaxHeight` by the overflow (not below 480) |
| `OnDataContextChanged` | `e` | void | Moves the `PropertyChanged` subscription to the new `DocumentViewerViewModel` and redraws the Word host |
| `OnDetachedFromVisualTree` | `e` | void | Unsubscribes the layout and size handlers, clears `_room`, calls `_viewModel?.Dispose()` (releases PDF and page images) |
| `OnViewModelPropertyChanged` | `sender`, `e` | void | On `WordDocument` change calls `ShowWordDocument` |
| `ShowWordDocument` | - | void (private) | Sets `WordHost.Content` to `WordRenderer.Render(WordDocument)` or null |
| `WordRenderer` (static class) | - | - | Builds controls for a `DocxDocument`; ink and rule brushes, 14.5 px body size, content width 736 |
| `WordRenderer.Render` | `document` (DocxDocument) | Control | A 6 px-spacing StackPanel with one control per block |
| `WordRenderer.Block` | `block` (DocBlock) | Control (private) | Dispatches `DocParagraph`, `DocImage`, `DocTable`; anything else an empty Panel |
| `WordRenderer.Paragraph` | `paragraph` (DocParagraph) | Control (private) | Empty or whitespace paragraphs become an 8 px spacer. Otherwise a `SelectableTextBlock` with size and weight by title/heading level (28, 22, 18, 16 or body), alignment, and one `Run` per run (bold, italic, point size unless heading, colour, super/subscript, underline/strike). A list marker produces a two-column grid (28 px marker, indent 24 per level) |
| `WordRenderer.Picture` | `image` (DocImage) | Control (private) | Decodes the bytes into a `Bitmap` Image (max width 736, down-scale only); on failure logs a warning and returns a "[picture]" TextBlock |
| `WordRenderer.Table` | `table` (DocTable) | Control (private) | Grid with one star column per widest row and one auto row per table row; each cell is a bordered StackPanel of rendered blocks; a short row's last cell spans the remaining columns |

### DoseReportEditorView.axaml

`Views/DoseReportEditorView.axaml` · 114 lines

Modal editor card for a patient dose report (x:DataType `DoseReportEditorViewModel`; Save key runs `SaveCommand`, Escape `CancelCommand`). Scrolling body in two columns. Left: PATIENT (MRN with inline error, `DateField` date of birth, name), EXAM (exam type combo, exam date field, method combo, physicist), UNITS USED (a CheckBox per `DoseUnitChoice` or "This site has no units recorded."), and Notes. Right: the WORKSHEET (`DoseFieldViewModel` text boxes with a hint and unit suffix) and a RESULT panel showing a problem line, result lines and calculation steps, recomputed as you type. Footer: validation message, Cancel, "Save Report".

| Region / control | Bound to | Purpose |
|---|---|---|
| DialogHeader | `DialogTitle`, `CancelCommand` | Title; required legend shown |
| Patient fields | `PatientMrn`, `PatientMrnError`, `PatientDob`, `PatientDobError`, `PatientName` | Patient identity (MRN required) |
| Exam fields | `ExamTypes`/`ExamType`, `ExamDate`, `ExamDateError`, `Methods`/`Method`, `Physicist` | Exam, date, calculation method, physicist |
| Units used | `HasNoUnits`, `Units` (`DoseUnitChoice`: `IsSelected`, `Label`, `Detail`) | Select the units used |
| Notes | `Notes` | Free text |
| Worksheet | `Fields` (`DoseFieldViewModel`: `Label`, `Hint`, `Value`, `Unit`) | Inputs of the dose calculation |
| Result panel | `HasProblem`, `Problem`, `ResultLines`, `Steps` | Live result and working |
| DialogFooter | `ValidationMessage`, `CancelCommand`, `SaveCommand` | Save Report / Cancel |

### DoseReportEditorView.axaml.cs

`Views/DoseReportEditorView.axaml.cs` · 11 lines

Code-behind for DoseReportEditorView; only `InitializeComponent`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DoseReportEditorView` (class) | - | - | UserControl partial class |
| `DoseReportEditorView()` | - | - | Calls `InitializeComponent()` |

### DoseReportPanel.axaml

`Views/DoseReportPanel.axaml` · 64 lines

Read-only rendering of one dose report (x:DataType `DoseReportDisplay`), used by the Client Report Viewer (the Dosimetry page has its own detail pane). A scrolling stack: title, selectable patient text, date of birth (when set), an Exam date / Site / Units / Method / Physicist grid (Exam date and Site as on the Dosimetry pane, A25-07), then RESULTS, VALUES USED, CALCULATION lists of strings and NOTES (when `HasNotes`).

| Region / control | Bound to | Purpose |
|---|---|---|
| Header | `Title`, `PatientText`, `Report.PatientDob` | Exam title, patient, date of birth |
| Facts grid | `ExamDateText`, `SiteName` (a dash when null), `UnitsText`, `MethodText`, `PhysicistText` | Exam date, site, units, method, physicist |
| RESULTS / VALUES USED / CALCULATION | `Results`, `Inputs`, `Steps` | String lists |
| Recalculation note | `HasRecalculationNote`, `RecalculationNote` | Under CALCULATION, warning colour: the recalculated steps give another result than the stored one (A14-09) |
| NOTES | `HasNotes`, `Report.Notes` | Free-text notes |

### DoseReportPanel.axaml.cs

`Views/DoseReportPanel.axaml.cs` · 11 lines

Code-behind for DoseReportPanel; only `InitializeComponent`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DoseReportPanel` (class) | - | - | UserControl partial class |
| `DoseReportPanel()` | - | - | Calls `InitializeComponent()` |

### DosimetryView.axaml

`Views/DosimetryView.axaml` · 226 lines

The Dosimetry page (x:DataType `DosimetryViewModel`; Ctrl+N runs `NewCommand`). List page: a LoadErrorBanner above a two-column body (2* list, * detail, min width `DetailPaneMinWidth`). Left panel (with `ListShortcuts` for add, edit, delete, reload, open and filter box): header with title and help tip, shown-count text, site combo, filter box, Add Report, Delete and Reload buttons; a `TreeDataGrid` of reports; and empty states (no site chosen, no reports yet with an Add button when `CanEdit`, filter matches nothing with Clear Filter). Right panel: heading, an empty state, or a scrolling detail (patient, MRN, DOB, exam date, result, exam type, method, site, units, physicist, then RESULTS, VALUES USED, CALCULATION with the recalculation note when `Selected.HasRecalculationNote` (A14-09), NOTES) with a footer of Edit and "Export PDF...".

| Region / control | Bound to | Purpose |
|---|---|---|
| Panel header | `ShownText`, `Sites`, `SelectedSite`, `FilterText`, `IsFiltering`, `HasSite` | Site chooser and filter |
| Buttons | `NewCommand`, `DeleteCommand` (`HasSelected`), `RefreshCommand` | Add, delete, reload |
| TreeDataGrid | `Source` | Report list |
| Empty states | `HasSite`, `HasNoItems`, `NoMatches`, `Loading.HasError`, `CanEdit`, `ClearFilterCommand` | Guidance when nothing to show |
| Detail heading / body | `SelectedHeading`, `HasSelected`, `Selected` (`DoseReportDisplay`: `Report.*`, `ExamDateText`, `ResultSummary`, `MethodText`, `SiteName`, `UnitsText`, `PhysicistText`, `Results`, `Inputs`, `Steps`, `HasNotes`) | Selected report |
| Footer | `EditCommand` (`CanEdit`), `ExportPdfCommand` (parameter `$self`) | Edit and export PDF |
| DialogHost / ToastHost | `Dialog`, `Toast` | Overlays |

### DosimetryView.axaml.cs

`Views/DosimetryView.axaml.cs` · 11 lines

Code-behind for DosimetryView; only `InitializeComponent`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DosimetryView` (class) | - | - | UserControl partial class |
| `DosimetryView()` | - | - | Calls `InitializeComponent()` |

### EquipmentManagerView.axaml

`Views/EquipmentManagerView.axaml` · 501 lines

The Equipment Manager page (x:DataType `EquipmentManagerViewModel`). Row 0 is a LoadErrorBanner. Row 1 holds two states: the `SitePicker` (site cards with an Add card, filter, state combo; shown while `IsSitePickerOpen`) and the open-site layout (`IsSiteOpen`): the shared `OpenSiteBand` (a `SiteBand` with photo, address, contacts, status, switcher combo and a Site details flyout of unit counts by modality; here with Edit Site / Plan Visit / "more" menu with Manage contacts and Delete site as its actions) above two columns (9* : 16*). Left: the Units panel (title and count, Add Unit, CSV export flyout, site summary, Delete, filter box, `TreeDataGrid`, two empty states) with `ListShortcuts` for add/edit/delete/open/filter. Right: the unit workspace panel with a header (make/model, context, four-way status badge, Edit Unit), a "Select a unit" empty state, and a nine-tab control: Details, Test Results, Performance, Reference Comparisons, Reports, Images, Service Log, Components (visible when `Components.IsAvailable`), Tasks. The tab order matches the VM's tab-index constants. Reports, Service Log and Components tabs each have a toolbar, a `TreeDataGrid` and empty states; Tasks hosts a `BoardView`.

| Region / control | Bound to | Purpose |
|---|---|---|
| SitePicker | `IsSitePickerOpen`, `SiteCards`, `OpenSiteCommand`, `AddNewSiteCommand`, `LoadSourceCommand`, `SiteFilterString`, `SiteStates`, `SelectedSiteState`, `SiteSummaryText`, `ClearSiteFilterCommand`, `Loading.HasError` | Site cards and Add Site |
| OpenSiteBand (shared `SiteBand`) | `SitePhoto`, `BandAddress`, `BandContact`, `BandContactTip`, `BandPhone`, `ParentFacility`, `Shortcode`, `TestStatus`, `SiteOwner`, `ShowSitePickerCommand`, `SiteList`, `SwitcherSite` | Site header and switcher |
| Details flyout counts | `SiteUnitCounts` (inherits the DataContext: `TotalUnitCount` and the per-modality `...Count` properties) | Units at the site by modality |
| Site actions | `EditSelectedSiteCommand`, `PlanSiteVisitCommand`, `ManageContactsCommand`, `DeleteSelectedSiteCommand`, `FacilitySelected` | Edit, plan a visit, contacts, delete the site |
| Units panel toolbar | `AddNewUnitCommand`, `ExportUnitsCsvCommand`, `ExportResultsCsvCommand`, `ShowSiteSummaryCommand`, `DeleteSelectedUnitCommand`, `UnitSelected`, `UnitFilterString`, `IsUnitFiltering` | Unit list actions and filter |
| Units TreeDataGrid / empties | `SourceUnit`, `SiteHasNoUnits`, `NoUnitsMatch`, `ClearUnitFilterCommand` | Unit table |
| Unit header | `SelectedUnit`, `SelectedUnitContext`, `IsSelectedUnitPass/Warning/Fail/Neutral`, `SelectedUnitStatusText`, `EditSelectedUnitCommand` | Selected unit title, status badge, edit |
| Tab control | `SelectedUnitTabIndex` | Unit workspace tabs |
| Details tab | `UnitDetailsCard` (`SelectedUnit`, `UnitPhoto`) | Unit details |
| Test Results / Performance / Comparisons | `Testing` (`UnitTestingPanel`, `UnitPerformancePanel`, `UnitComparisonPanel`), `Testing.Loading` | Testing panels sharing one view model |
| Reports tab | `ReportsTab.AddReportCommand`, `ViewReportCommand`, `DeleteReportCommand`, `CanDeleteReport`, `HasSelectedReport`, `ReportSource`, `ShowNoReports` | Attach and view unit reports |
| Images tab | `Images` (`UnitImagesPanel`) | Image series |
| Service Log tab | `ServiceLogTab.AddCallCommand`, `EditCallCommand`, `DeleteCallCommand`, `CanEdit`, `CanChangeCall`, `CallSource`, `ShowNoCalls` | Service calls |
| Components tab | `Components.IsAvailable`, `ToolbarHint`, `AddComponentCommand`, `EditComponentCommand`, `RemoveComponentCommand`, `CanAddComponent`, `CanChangeComponent`, `ComponentSource`, `ShowNone`, `EmptyText`, `EmptyHint` | Fitted components |
| Tasks tab | `TasksTab.AddTaskCommand`, `CanEdit`, `Board`, `ShowNoTasks` | Linked tasks as a board |
| DialogHost / ToastHost | `Dialog`, `Toast` | Overlays |

### EquipmentManagerView.axaml.cs

`Views/EquipmentManagerView.axaml.cs` · 15 lines

Code-behind for EquipmentManagerView; only `InitializeComponent`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `EquipmentManagerView` (class) | - | - | UserControl partial class |
| `EquipmentManagerView()` | - | - | Calls `InitializeComponent()` |

### ExistingFilesView.axaml

`Views/ExistingFilesView.axaml` · 35 lines

Confirm dialog (x:DataType `ExistingFilesViewModel`; Escape maps to `CancelCommand`) shown when files being copied already exist. Header "Files already exist" with the VM's `Prompt` as lead, a scrolling list of file names (max height `ListHeightSm`) and a hand-built footer with three choices instead of a `DialogFooter`: Replace All (destructive), Cancel and Keep Both.

| Region / control | Bound to | Purpose |
|---|---|---|
| DialogHeader | `Prompt`, `CancelCommand` | Explains the conflict |
| File list | `FileNames` | The names already in the folder |
| Footer buttons | `ReplaceAllCommand`, `CancelCommand`, `KeepBothCommand` | The three choices |

### ExistingFilesView.axaml.cs

`Views/ExistingFilesView.axaml.cs` · 13 lines

Code-behind for ExistingFilesView; only `InitializeComponent`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ExistingFilesView` (class) | - | - | UserControl partial class |
| `ExistingFilesView()` | - | - | Calls `InitializeComponent()` |

### FollowUpsView.axaml

`Views/FollowUpsView.axaml` · 239 lines

The Follow-ups page (x:DataType `FollowUpsViewModel`): a list page with LoadErrorBanner above a 5*:3* two-column body (detail column has a minimum width). Left panel (with `ListShortcuts` reload and filter box): header with title and help tip, summary text, filter box, "Show resolved" checkbox and Reload; a `TreeDataGrid`; empty states (nothing open with a Reload button; filter matches nothing with Clear Filter). Follow-ups are created by failed tests, so there is no add action. Right panel: header with the failed test name, "Select a follow-up" empty state, and a scrolling form: unit and site text, severity badge (critical/major/minor) with status, DETAILS (severity combo, responsible, `DateField` "Site told on" with a Today button, Save Details), RESOLUTION (multi-line text, validation error), ARTIFACT RECORDS (linked `ImageSeries` rows with Open and Unlink, and a combo plus "Link artifact record" button). Footer has the Resolve button. A ToastHost overlays the page (no DialogHost).

| Region / control | Bound to | Purpose |
|---|---|---|
| List header | `Summary`, `FilterText`, `IsFiltering`, `ShowResolved`, `RefreshCommand` | Filter, include resolved, reload |
| TreeDataGrid | `Source` | Follow-up list |
| Empty states | `HasNoItems`, `NoMatches`, `Loading.HasError`, `ClearFilterCommand` | Guidance |
| Detail header | `HasSelected`, `Selected.Issue.TestName` | Selected follow-up title |
| Unit / severity | `Selected.UnitText`, `Selected.SiteName`, `Selected.IsCritical/IsMajor/IsMinor`, `Selected.Issue.Severity`, `Selected.Status` | Context and severity badge |
| Detail form | `Severities`/`Severity`, `Responsible`, `NotifiedDate`, `NotifiedTodayCommand`, `SaveDetailsCommand`, `CanChange` | Editable details (read-only when `!CanChange`) |
| Resolution | `Resolution`, `HasValidationMessage`, `ValidationMessage`, `ResolveCommand` | Resolution text and the Resolve action |
| Artifact records | `HasLinkedArtifacts`, `LinkedArtifacts`, `OpenArtifactCommand`, `UnlinkArtifactCommand`, `CanEdit`, `CanLinkArtifact`, `ArtifactCandidates`, `SelectedArtifactCandidate`, `LinkArtifactCommand` | Link, open and unlink artifact image series |
| ToastHost | `Toast` | Notifications |

### FollowUpsView.axaml.cs

`Views/FollowUpsView.axaml.cs` · 11 lines

Code-behind for FollowUpsView; only `InitializeComponent`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FollowUpsView` (class) | - | - | UserControl partial class |
| `FollowUpsView()` | - | - | Calls `InitializeComponent()` |

### HomeView.axaml

`Views/HomeView.axaml` · 337 lines

The application shell shown after sign-in (x:DataType `HomeViewModel`). Column 0 is a ShadUI `Sidebar` (expanded state bound to the header `Toggler` ToggleButton) with the Olympus logo header, a flat list of `SidebarItem` routes grouped under section labels, an account button in the footer with a flyout menu, and gated by bindings to the window's `MainViewModel`. Physicist/administrator items (Dashboard, Boards; PHYSICS TESTING: Equipment Manager, QC, Follow-ups, Test Equipment; RADIATION SAFETY: Shielding, Dosimetry; PHYSICS TOOLS: DICOM Viewer, Simulation, Resources, and administrator-only Test Suites and Report Templates) sit in a stack visible when `CanUsePhysicistApplications`; CLIENT APPLICATIONS holds Client Report Viewer for everyone, and Sim Med for client accounts (physicists and administrators have it under Education and training; D152). Column 1 has a header row (sidebar toggler, divider, page title, simulation jobs indicator with a jobs flyout, and a search box with a results popup), a banner row (LoadErrorBanner and SuiteSeedBanner) and a ContentControl showing `CurrentView`.

| Region / control | Bound to | Purpose |
|---|---|---|
| Sidebar | `CurrentRoute`, `Toggler.IsChecked` | Navigation; highlights the current route |
| Sidebar items | `GoToDashboardCommand`, `GoToBoardsCommand`, `GoToEquipmentManagerCommand`, `GoToQualityControlCommand`, `GoToFollowUpsCommand`, `GoToTestEquipmentCommand`, `GoToShieldingCommand`, `GoToDosimetryCommand`, `GoToDicomViewerCommand`, `GoToSimulationCommand`, `GoToResourcesCommand`, `GoToTestSuitesCommand`, `GoToReportTemplatesCommand`, `GoToClientReportViewerCommand` | Open each page |
| Visibility gates | `MainViewModel.CanUsePhysicistApplications`, `MainViewModel.IsAdministrator` | Hide physicist-only and administrator-only entries |
| `AccountButton` and flyout | `MainViewModel.AccountTooltip`, `CurrentUser.Initials`, `UsersName`, `AccessLevelName`, `GoToSettingsCommand`, `GoToAdminCommand`, `OnLogoutClick`, `OnExitClick` | Account menu: Settings, Administration (`AdministrationMenuItem`), Sign out, Exit Olympus |
| `Toggler` | - | Show or hide the sidebar labels |
| Page title | `ViewTitleName` | Current page name |
| `JobsIndicatorHost` / `JobsIndicator` / `JobsFlyout` | `Jobs.HasJobs`, `Jobs.IndicatorTip`, `Jobs.IndicatorText`, `Jobs` | Simulation jobs indicator and flyout |
| `SearchBox` and popup | `SearchText`, `IsSearchOpen`, `HasNoSearchResults`, `SearchResults` (`SearchHit`: `Kind`, `Title`, `Subtitle`), `SelectedHit`, handlers `OnSearchGotFocus`, `OnSearchKeyDown`, `OnSearchListTapped` | Global search of sites, units, tests |
| Banners | `Loading`, `SeedBanner` | Load error and suite seed notice |
| Page host | `CurrentView` | The current page's view model, resolved to a view by data template |

### HomeView.axaml.cs

`Views/HomeView.axaml.cs` · 84 lines

Code-behind for the shell: keyboard shortcuts (Ctrl/Cmd+K focus search, Ctrl/Cmd+Shift+Q sign out), the account menu handlers that call the window's `MainViewModel`, and the search box key handling. The account flyout lives in a popup outside the window's visual tree, so its handlers reach `MainViewModel` through the `Window` ancestor.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `HomeView` (class) | - | - | Shell UserControl |
| `HomeView()` | - | - | `InitializeComponent`; adds a tunnelling `KeyDown` handler; subscribes `OnAccountMenuOpening` to the account `MenuFlyout.Opening` |
| `ViewModel` / `Main` (properties) | - | `HomeViewModel?` / `MainViewModel?` | DataContext cast; the `MainViewModel` found from the `Window` ancestor's DataContext |
| `OnAccountMenuOpening` | `sender` (MenuFlyout), `e` | void | Sets the Administration menu item's visibility from `Main.IsAdministrator` each time the menu opens |
| `OnLogoutClick` | `sender`, `e` | void | Executes `MainViewModel.LogoutCommand` |
| `OnExitClick` | `sender`, `e` | void | Executes `MainViewModel.ExitCommand` (which asks first) |
| `OnPreviewKeyDown` | `sender`, `e` (KeyEventArgs) | void | Tunnelling: Ctrl or Cmd with Shift and Q runs the logout command and handles the event; Ctrl or Cmd with K focuses and selects all in `SearchBox` and handles the event |
| `OnSearchGotFocus` | `sender`, `e` (FocusChangedEventArgs) | void | Calls `HomeViewModel.RefreshSearchIndex()` to rebuild the search index |
| `OnSearchKeyDown` | `sender`, `e` | void | Down/Up call `MoveSearchSelection(+1/-1)`, Enter calls `OpenSearchHit(null)` (opens the selected hit), Escape calls `CloseSearch()`; each marks the event handled |
| `OnSearchListTapped` | `sender`, `e` (TappedEventArgs) | void | Calls `OpenSearchHit(null)` to open the selected result |

### ImageSeriesDetailsView.axaml

`Views/ImageSeriesDetailsView.axaml` · 41 lines

Small modal editor (x:DataType `ImageSeriesDetailsViewModel`; Save/Cancel keys mapped) for an image series' metadata. Header "Image series details" with `Subtitle` as lead and a required legend; body has a required "Scan setting *" AutoCompleteBox (options `ScanSettingOptions`, contains-ordinal filter, no minimum prefix, inline error), a Description text box and a multi-line Notes box; footer has Cancel and Save without key hints.

| Region / control | Bound to | Purpose |
|---|---|---|
| DialogHeader | `Subtitle`, `CancelCommand` | Title and context |
| Scan setting | `ScanSettingOptions`, `ScanSetting`, `ScanSettingError` | Required scan setting, free text with suggestions |
| Description / Notes | `Description`, `Notes` | Optional text |
| DialogFooter | `ValidationMessage`, `CancelCommand`, `SaveCommand` | Save / Cancel |

### ImageSeriesDetailsView.axaml.cs

`Views/ImageSeriesDetailsView.axaml.cs` · 11 lines

Code-behind for ImageSeriesDetailsView; only `InitializeComponent`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ImageSeriesDetailsView` (class) | - | - | UserControl partial class |
| `ImageSeriesDetailsView()` | - | - | Calls `InitializeComponent()` |

### ImageSeriesLinkView.axaml

`Views/ImageSeriesLinkView.axaml` · 65 lines

Modal dialog "Add from unit library" (x:DataType `ImageSeriesLinkViewModel`; Save key runs `LinkCommand`). Lists the unit's saved test image series that are not linked to a test yet (ListBox of `ImageSeries` showing scan setting and "date . N images . size", or an empty state), then a "TESTS THESE IMAGES BELONG TO (OPTIONAL)" scrolling list of check boxes (`SelectableTest`). Footer has Cancel and Link.

| Region / control | Bound to | Purpose |
|---|---|---|
| Empty state | `HasNoCandidates` | No unlinked series |
| Candidates ListBox | `Candidates`, `Selected` | Pick the series (`ScanSetting`, `CreatedAt`, `ImageCount`, `SizeText`) |
| Tests list | `Tests` (`SelectableTest`: `Name`, `IsSelected`) | Tests to link the images to |
| DialogFooter | `CancelCommand`, `LinkCommand` | Link / Cancel |

### ImageSeriesLinkView.axaml.cs

`Views/ImageSeriesLinkView.axaml.cs` · 11 lines

Code-behind for ImageSeriesLinkView; only `InitializeComponent`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ImageSeriesLinkView` (class) | - | - | UserControl partial class |
| `ImageSeriesLinkView()` | - | - | Calls `InitializeComponent()` |

### InputPageEntryView.axaml

`Views/InputPageEntryView.axaml` · 123 lines

Data-entry surface for one input page of a test suite (x:DataType `InputPageViewModel`, root named `EntryRoot`). A resource `PageCellTemplateSelector` supplies one template per cell kind: Reading (TextBox with error/draft/ambiguous classes and a draft message), Choice (ComboBox with not-in-list, notice and read-only item list), Text (wrapping TextBox up to 4 lines) and Calculated (read-only value). The page shows its name, then each `PageTableViewModel` as a bordered table (label; Import Meter File and, when `ExportAvailable`, Export CSV buttons; import notice; a horizontally scrolling grid with a column-header row and one row per `PageRowViewModel`; optional note), then the loose page cells as a wrapping row of labelled fields with units, then a toast line.

| Region / control | Bound to | Purpose |
|---|---|---|
| `PageCellTemplate` selector | `PageCellViewModel.Kind` via `PageCellTemplateSelector` | Picks the cell template |
| Reading cell | `Text`, `IsReadOnly`, `CanEdit`, `HasError`, `HasDraft`, `Draft`, `Ambiguous`, `Error` | Numeric reading entry with error and draft states |
| Choice cell | `Items`, `SelectedChoice`, `CanEdit`, `NotInList`, `Text`, `ChoiceNotice`, `IsReadOnly`, `ChoiceItems` | Pick from a list |
| Text cell | `Text`, `IsReadOnly`, `CanEdit` | Free text |
| Calculated cell | `Text` | Computed value |
| Page header | `Name` | Page title |
| Tables | `Tables` (`PageTableViewModel`: `Label`, `CanImport`, `ImportMeterFileCommand`, `ExportCsvCommand`, `ImportNotice`, `RowLabel`, `Columns` (`PageColumn`: `Label`, `Unit`), `Rows` (`PageRowViewModel`: `Label`, `Error`, `Cells`), `ShowNote`, `Note`) | Tabular entry |
| `ExportAvailable` binding | `EntryRoot.ExportAvailable` | Show Export CSV only inside a test session |
| Page cells | `Cells` (`PageCellViewModel`: `Label`, `Unit`) | Loose fields |
| Toast line | `Toast` | Inline message |

### InputPageEntryView.axaml.cs

`Views/InputPageEntryView.axaml.cs` · 184 lines

Code-behind for the input page entry surface. It gives each table the view-level services it needs (file pickers and the meter-import preview dialog), computes `ExportAvailable`, implements spreadsheet-style keyboard handling for cells (paste, undo, delete, Tab/Enter/arrow navigation through `PageNavigation`, including moving on to the next input outside the page), type-ahead selection in choice cells, and commits a cell on focus loss.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `InputPageEntryView` (class) | - | - | UserControl; fields `_typedChoice`, `_choicePrefix`, `_choiceInputTime` for type-ahead |
| `ExportAvailableProperty` / `ExportAvailable` | - | bool (styled property) | True when the view sits under a `TestSessionEditorView`; gates the Export CSV buttons |
| `InputPageEntryView()` | - | - | `InitializeComponent`; tunnelling `KeyDown` and `TextInput` handlers; bubbling `LostFocus` handler |
| `OnDataContextChanged` | `e` | void | If the DataContext is an `InputPageViewModel`, assigns `PickImportFile`, `ShowImportPreview` and `SavePathPicker` delegates to each table |
| `OnAttachedToVisualTree` | `e` | void | Sets `ExportAvailable` = any `TestSessionEditorView` among the visual ancestors |
| `SavePath` | `suggestedName` (string) | Task<string?> (private) | `PageViewHelpers.SaveFileAsync`: save picker "Export CSV" (default extension csv, `ExportService.CsvFile` type); the local path or null |
| `PickImportFile` | - | Task<string?> (private) | `PageViewHelpers.OpenFileAsync`: open picker "Import meter file" (single file; CSV and *.txt/*.tsv); the local path or null |
| `ShowImportPreview` | `preview` (MeterImportPreviewViewModel) | Task<bool> (private) | Finds the owning `TestSessionEditorViewModel` through the `TestSessionEditorView` ancestor (false if none); registers `MeterImportPreviewView` on its `InnerDialog` (swallowing the `ArgumentException` of a repeat registration), sets `preview.Dialog`, shows a dismissible dialog and completes true on success, false on cancel |
| `Field` | `source` (object?) | Control? (private static) | The nearest TextBox or ComboBox on the source's visual ancestor chain whose DataContext is a `PageCellViewModel` |
| `OnCellLostFocus` | `sender`, `e` (RoutedEventArgs) | void | Calls `PageCellViewModel.Leave()` for the cell that lost focus |
| `OnCellTextInput` | `sender`, `e` (TextInputEventArgs) | void | For an editable choice cell: builds a type-ahead prefix (reset after 1 s or when no item starts with it), calls `cell.Pick(prefix)` and handles the event |
| `ClipboardTextReader` | - | Func<Task<string?>>? (public property) | Optional clipboard reader; null uses the window's clipboard. Lets tests simulate an unavailable clipboard |
| `LastPaste` | - | Task (internal) | The paste started by the last Ctrl+V; tests await it |
| `ReadClipboardText` | - | Task<string?> (private) | Reads text through `ClipboardTextReader` or the TopLevel clipboard; null when none |
| `PasteAsync` / `PasteCore` | `page`, `table`, `row`, `column` | Task (private) | Reads the clipboard and pastes into the table (`PasteText`) or page cells (`PasteCellText`). Catches any exception (clipboard, parser and write layers all meet here at a UI entry point), logs it with `LogService.Error` and sets the page `Toast` to "Could not paste from the clipboard." |
| `OnCellKeyDown` | `sender`, `e` (KeyEventArgs) | void (private) | For editable pages only. Resolves the cell's table, row and column from `cell.Key`. Ctrl+V marks the event handled and starts `PasteAsync` (not awaited by the handler); Ctrl+Z `Undo`; Delete clears the cell (Ctrl+Delete clears the table row); Up/Down in a choice cell or mid-text in a TextBox pass through; Tab, Shift+Tab, Enter, Shift+Enter, Ctrl+Enter, Up and Down are mapped to `PageMove` and resolved by `PageNavigation.Move` over a `PageNavigationShape` built from the current values; a target cell is focused on the dispatcher, a "row limit" toast is set when hit, and past the page it moves focus to the next or previous visible enabled TextBox/ComboBox in the window |
| `FocusCell` | `cell` (PageCellViewModel) | void (public) | Finds the visible, enabled, focusable TextBox/ComboBox bound to `cell`, brings it into view, focuses it and selects all text in a TextBox |

### InstrumentEditorView.axaml

`Views/InstrumentEditorView.axaml` · 96 lines

Modal editor (x:DataType `InstrumentEditorViewModel`; Save/Cancel keys mapped) for a test instrument and its latest calibration. Header uses `DialogTitle` and a required legend; the scrolling body has a hint and a two-column grid: Name (required, inline error) and Type combo; Manufacturer, Model; Serial Number, Calibration Certificate; `DateField`s Calibration Date and Calibration Due (left empty it is filled one year on); a check-source block (nuclide combo, activity with error, unit combo, reference date, "activity today" hint) shown for `IsCheckSource`; a meter block (maximum reading with error and unit combo) shown for `ShowMeterFields`; Calibrated By; Notes. Footer: validation message, Cancel and a primary button labelled `SaveText`.

| Region / control | Bound to | Purpose |
|---|---|---|
| DialogHeader | `DialogTitle`, `CancelCommand` | Title |
| Identity | `Name`, `NameError`, `Categories`, `Category`, `CanChooseCategory`, `Make`, `Model`, `SerialNumber`, `CertificateNumber` | Instrument identity; type locked unless `CanChooseCategory` |
| Calibration dates | `CalibrationDate`, `CalibrationDue` | Calibration dates |
| Check source block | `IsCheckSource`, `NuclideOptions`, `Nuclide`, `ActivityText`, `ActivityError`, `ActivityUnitOptions`, `ActivityUnit`, `ActivityReferenceDate`, `ActivityTodayDisplay` | Nuclide, certificate activity and reference date, decayed activity text |
| Meter block | `ShowMeterFields`, `MaxReadingText`, `MaxReadingError`, `ReadingUnitOptions`, `ReadingUnit` | Full-scale reading for flagging readings the meter cannot show |
| Other | `CalibratedBy`, `Notes` | Laboratory and notes |
| DialogFooter | `ValidationMessage`, `SaveText`, `SaveCommand`, `CancelCommand` | Save / Cancel |

### InstrumentEditorView.axaml.cs

`Views/InstrumentEditorView.axaml.cs` · 11 lines

Code-behind for InstrumentEditorView; only `InitializeComponent`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `InstrumentEditorView` (class) | - | - | UserControl partial class |
| `InstrumentEditorView()` | - | - | Calls `InitializeComponent()` |

### LoginView.axaml

`Views/LoginView.axaml` · 126 lines

The sign-in screen (x:DataType `LoginViewModel`). A centred 480 px card on the window background: the logo (dark-theme or light-theme artwork chosen by the `IsDarkTheme` resource), title and description, then step 1 (username and password boxes, shown while `IsSigningIn`) or step 2 (read-only username, new and confirm password, rules hint and error, shown while `IsPasswordChangeRequired`). Footer: Exit (step 1) or Back (step 2) on the left, Sign In or "Save and Sign In" on the right, disabled while `IsCheckingPassword`. Key bindings: Return runs the window's `MainViewModel.LoginCommand` with `LoginParameters`; Escape runs `MainViewModel.ExitCommand` (the same Exit Olympus? question as the account menu). A hint line "Press Enter to sign in . Esc to exit" sits below.

| Region / control | Bound to | Purpose |
|---|---|---|
| Logo images | `IsDarkTheme` resource; `LogoOnDark` | Theme-appropriate logo |
| Card header | `Title`, `Description` | Step text |
| Step 1 fields | `IsSigningIn`, `UsernameText`, `PasswordText` | Credentials |
| Step 2 fields | `IsPasswordChangeRequired`, `UsernameText`, `NewPassword` (`NewPasswordBox`), `ConfirmNewPassword`, `PasswordRules`, `PasswordChangeMessage`, `HasPasswordChangeMessage` | Forced password change |
| Buttons | `MainViewModel.ExitCommand`, `CancelPasswordChangeCommand`, `MainViewModel.LoginCommand`, `LoginParameters`, `IsCheckingPassword` | Exit, Back, Sign In |

### LoginView.axaml.cs

`Views/LoginView.axaml.cs` · 31 lines

Code-behind for LoginView: focuses the new-password box when the forced password-change step appears.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LoginView` (class) | - | - | UserControl; field `_viewModel` |
| `LoginView()` | - | - | Calls `InitializeComponent()` |
| `OnDataContextChanged` | `e` (EventArgs) | void | Moves the `PropertyChanged` subscription to the new `LoginViewModel` |
| `OnViewModelPropertyChanged` | `sender`, `e` | void | When `IsPasswordChangeRequired` turns true, posts (Input priority) a `NewPasswordBox.Focus()` |

### MainWindow.axaml

`Views/MainWindow.axaml` · 34 lines

The application's top-level ShadUI window (x:DataType `MainViewModel`, title "Olympus", icon, manual start location, minimise off by default). Content is a `LayoutTransformControl` named `ScaleHost` (scaled against the 2560x1440 reference canvas by `UiScaleService`) holding a Grid with a ContentControl showing `CurrentPage` (login screen or `HomeView`), the app-level DialogHost (`Dialog`) and ToastHost (`ToastManager`). A design-time `MainViewModel` is set for the previewer.

| Region / control | Bound to | Purpose |
|---|---|---|
| `ScaleHost` | - | UI-scale transform target |
| ContentControl | `CurrentPage` | Current top-level page |
| DialogHost / ToastHost | `Dialog`, `ToastManager` | App-level overlays |

### MainWindow.axaml.cs

`Views/MainWindow.axaml.cs` · 131 lines

Window code-behind: places the window on the primary screen, applies full-screen or maximised mode from the display settings, applies and re-applies the UI scale on screen, DPI, position, size and settings changes, and turns a user close into the confirmed Exit flow.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `MainWindow` (class) | - | - | `ShadUI.Window`; fields `_screen`, `_appliedScale` (-1 initially) |
| `MainWindow()` | - | - | `InitializeComponent`; `PlaceOnPrimaryScreen`; `ApplyWindowMode`; `ApplyScale(false)`; subscribes `Opened`, `ScalingChanged`, `PositionChanged` and `Screens.Changed` to `RefreshScreenAndScale`; subscribes `UiScaleService.SettingsChanged` and unsubscribes on `Closed` |
| `OnClosing` | `e` (WindowClosingEventArgs) | void | For a non-programmatic `WindowClosing` close with a `MainViewModel`: cancels the close and executes `ExitCommand` (which asks to confirm and closes programmatically) |
| `OnDisplaySettingsChanged` | `sender`, `e` | void | Re-applies the window mode if full screen differs from the current state, resets `_appliedScale` and re-applies the scale |
| `OnPropertyChanged` | `change` (AvaloniaPropertyChangedEventArgs) | void | When `ClientSize` changes on a visible window, re-applies the scale from the client area |
| `PlaceOnPrimaryScreen` | - | void (private) | Picks the primary (or first) screen, sets `Position` to its working area origin and `Width`/`Height` to the working area in device-independent units; logs and continues on exceptions |
| `ApplyWindowMode` | - | void (private) | Full screen: no decorations, not resizable, `FullScreen`; otherwise full decorations, resizable and minimisable, `Maximized` (from `UiScaleService.Settings.StartFullScreen`) |
| `RefreshScreenAndScale` | - | void (private) | Re-detects the window's screen (falling back to primary or the previous one; logs exceptions) and applies the scale |
| `ApplyScale` | `useClientArea` (bool) | void (private) | Gets `UiScaleService.Update(_screen, ClientSize or null)`; if the scale differs by 0.001 or more from the applied scale, stores it, applies it to `ScaleHost` and logs the detection text |

### MeterImportPreviewView.axaml

`Views/MeterImportPreviewView.axaml` · 71 lines

Dialog (x:DataType `MeterImportPreviewViewModel`; Save key runs `ApplyCommand`, Escape `CancelCommand`) shown before a meter file is imported into a table. Body (extra-wide card, scrolling both ways): a list of file-column mappings (`MeterImportMappingRow`: file header and a combo of `ColumnChoice`), a changes section visible when `HasChanges` (Select All, Select None, Sort By Column buttons; a column header row REPLACE / ROW / COLUMN / OLD VALUE / NEW VALUE; a ListBox of `MeterImportChangeRow` with a tick box whose content is `Cue`), a dropped-rows note and a list of warnings. Footer: Cancel and a primary button labelled `ApplyText`.

| Region / control | Bound to | Purpose |
|---|---|---|
| Mapping list | `Mappings` (`MeterImportMappingRow`: `Header`, `Choices`, `Selected`) | Map each file column to a table column |
| Selection buttons | `SelectAllCommand`, `SelectNoneCommand`, `SortByColumnCommand` | Bulk tick and ordering of changes |
| `ChangesList` | `Changes` (`MeterImportChangeRow`: `IsTicked`, `Cue`, `Row`, `Column`, `Old`, `New`), `HasChanges` | Choose which entered values to replace |
| Notes | `DroppedNote`, `Warnings` | Rows dropped and warnings |
| DialogFooter | `CancelCommand`, `ApplyText`, `ApplyCommand` | Apply / Cancel |

### MeterImportPreviewView.axaml.cs

`Views/MeterImportPreviewView.axaml.cs` · 8 lines

Code-behind for MeterImportPreviewView; only `InitializeComponent`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `MeterImportPreviewView` (class) | - | - | UserControl partial class |
| `MeterImportPreviewView()` | - | - | Expression-bodied constructor calling `InitializeComponent()` |

### PageCellTemplateSelector.cs

`Views/PageCellTemplateSelector.cs` · 32 lines

An `IDataTemplate` that builds the control tree for one `PageCellViewModel` using only the template for its kind, so large input pages (hundreds of cells) do not build and hide unused controls. Used as a resource in `InputPageEntryView.axaml`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PageCellTemplateSelector` (class) | - | - | Sealed template selector |
| `Reading`, `Choice`, `Text`, `Calculated` (properties) | - | `IDataTemplate?` | The four templates; `Reading` is the XAML content property and the default |
| `Match` | `data` (object?) | bool | True when `data` is a `PageCellViewModel` |
| `Build` | `param` (object?) | Control? | For a `PageCellViewModel`, selects Choice, Text or Calculated by `cell.Kind` (`PageColumn.Choice/Text/Calculated`), anything else Reading, and returns that template's `Build(cell)`; null for other data or a missing template |

### PageConflictView.axaml

`Views/PageConflictView.axaml` · 26 lines

Inline warning callout (x:DataType `PageConflictViewModel`) for resolving a synchronisation conflict on an input page. Shows "Resolve the page conflict", the page `Name`, and a horizontally scrolling row of `PageConflictVersion` columns each with its source, content and a button (`Label`, `KeepCommand`) that keeps that version.

| Region / control | Bound to | Purpose |
|---|---|---|
| Title / name | `Name` | Which page is in conflict |
| Versions row | `Versions` (`PageConflictVersion`: `Source`, `Content`, `Label`, `KeepCommand`) | Choose which version to keep |

### PageConflictView.axaml.cs

`Views/PageConflictView.axaml.cs` · 8 lines

Code-behind for PageConflictView; only `InitializeComponent`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PageConflictView` (class) | - | - | UserControl partial class |
| `PageConflictView()` | - | - | Expression-bodied constructor calling `InitializeComponent()` |

### PageViewHelpers.cs

`Views/PageViewHelpers.cs` · 116 lines

Static helpers the page views share: whether a ShadUI dialog is showing, whether an event came from inside one, running a command from a shortcut, the designer pages' shared shortcuts, and the file and folder dialogs the views give their view models. Used by `ReportTemplatesView`, `TestSuitesView`, `QualityControlView`, `DicomViewerView`, `InputPageEntryView`, `TestSessionEditorView` and `BlockPropertiesPane`; their pick methods are one-line calls to `SaveFileAsync` / `OpenFileAsync` / `OpenFolderAsync` (finding A27-01, WP-65). No persistence.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PageViewHelpers` (class) | - | - | Internal static class |
| `IsDialogOpen` (extension) | `host` (ShadUI.DialogHost) | bool | Heuristic: ShadUI exposes no public flag, so it counts the visible Borders under the host that span the host's width (the host's own first one always does); more than one means a dialog is showing |
| `IsInsideHostedDialog` | `source` (object?), `boundary` (Visual?, default null) | bool | True when a `ShadUI.DialogHost` lies between the source (itself included) and the boundary; a host at or beyond the boundary does not count (the viewer passes itself, so a host around the whole viewer is ignored); with no boundary every ancestor counts |
| `IsDialogActive` (extension) | `host` (DialogHost), `source` | bool | `host.IsDialogOpen()`, or the source is inside any dialog host: the dialog owns the keyboard |
| `TryRun` (extension) | `command` (IRelayCommand) | bool - whether it ran | Executes the command only if `CanExecute(null)` |
| `HandleDesignerShortcut` | `e` (KeyEventArgs), `save`, `publish`, `undo`, `redo` (IRelayCommand) | bool - whether the key is one of these | Ctrl+S save and Ctrl+P publish (handled when the command ran); Ctrl+Z undo, Ctrl+Y and Ctrl+Shift+Z redo (always handled). False for any other key, which the page may still map. The page checks the dialog first |
| `SaveFileAsync` | `owner` (Visual), `title`, `suggestedName`, `extension`, `types` (params FilePickerFileType[]) | `Task<string?>` | Save picker over the owner's window; the local path, or null when cancelled or the owner has no window |
| `OpenFileAsync` | `owner`, `title`, `types` (params) | `Task<string?>` | Single-file open picker; the first local path, or null |
| `OpenFolderAsync` | `owner`, `title` | `Task<string?>` | Single-folder picker; the first local path, or null |

### PerformanceAveragesView.axaml

`Views/PerformanceAveragesView.axaml` · 126 lines

Read-only summary of average test results across all units of the same modality, make and model (x:DataType `PerformanceAveragesViewModel`). Shows an empty state (`IsEmpty`, `EmptyMessage`) or, when `HasSummary`: the source description, four `StatTile` headline tiles, an "AVERAGE RESULTS BY TEST" table (`TestAverage` rows: test, limits, average, std dev, range, units, a pass-rate badge or a dash) and two side-by-side LiveCharts cartesian charts (trend with a colour key of `ChartKey`, and pass rate with a reserved blank legend row).

| Region / control | Bound to | Purpose |
|---|---|---|
| Empty state | `IsEmpty`, `EmptyMessage` | Nothing to tabulate |
| Source text | `SourceText` | Where the numbers come from |
| Tiles | `Tiles` (`StatTile`: `Label`, `Value`, `Caption`) | Headline numbers |
| Metric table | `Metrics` (`TestAverage`: `DisplayName`, `LimitText`, `MeanText`, `StandardDeviationText`, `RangeText`, `Units`, `HasPassRate`, `PassRateText`, `AllWithinLimits`, `SomeOutsideLimits`) | Per-test averages and within-limits rate |
| Trend chart | `TrendTitle`, `TrendSeries`, `TrendXAxes`, `TrendYAxes`, `TrendKey` (`ChartKey`: `Brush`, `Name`) | Trend of results |
| Pass-rate chart | `PassRateTitle`, `PassRateSeries`, `PassRateXAxes`, `PassRateYAxes` | Pass rate chart |

### PerformanceAveragesView.axaml.cs

`Views/PerformanceAveragesView.axaml.cs` · 11 lines

Code-behind for PerformanceAveragesView; only `InitializeComponent`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PerformanceAveragesView` (class) | - | - | UserControl partial class |
| `PerformanceAveragesView()` | - | - | Calls `InitializeComponent()` |

### QcCheckEditorView.axaml

`Views/QcCheckEditorView.axaml` · 52 lines

Modal editor (x:DataType `QcCheckEditorViewModel`; Save/Cancel keys mapped) for one QC check definition. Header uses `DialogTitle` and explains that leaving both limits empty records but does not judge the check. Body is a three-column grid: Check name (required, error, spans two columns) and Frequency combo; Lower limit and Upper limit (each with an inline error); Units. Footer: validation message, Cancel, Save.

| Region / control | Bound to | Purpose |
|---|---|---|
| DialogHeader | `DialogTitle`, `CancelCommand` | Title and explanation |
| Check name | `Name`, `NameError` | Required name |
| Frequency | `Frequencies`, `Frequency` | How often the check is due |
| Limits | `LowText`, `LowLimitError`, `HighText`, `HighLimitError` | Optional pass limits (text, parsed by the VM) |
| Units | `Units` | Unit label |
| DialogFooter | `ValidationMessage`, `CancelCommand`, `SaveCommand` | Save / Cancel |

### QcCheckEditorView.axaml.cs

`Views/QcCheckEditorView.axaml.cs` · 11 lines

Code-behind for QcCheckEditorView; only `InitializeComponent`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `QcCheckEditorView` (class) | - | - | UserControl partial class |
| `QcCheckEditorView()` | - | - | Calls `InitializeComponent()` |

### QualityControlDetailView.axaml

`Views/QualityControlDetailView.axaml` · 245 lines

The QC page's selected-check pane (x:DataType `QualityControlViewModel`). A panel with a header (check name or "Check", Edit and Retire icon buttons shown when `CanEdit`), a "Select a check to record it" empty state, and a vertically scrolling body (`DetailBody` Grid, laid out in code-behind) containing: the unit line (`UnitLine`), the record area (`RecordArea`: value label, `ValueBox` with Enter bound to the record command, Record primary button, hint), the facts (`CheckDetails`: a four-way status badge, frequency, limits, units, last recorded), the trend box (`TrendBox` holding a `QcTrendChart` of the last 30 values with low and high limits and the picked day) and the history (`HistorySection`: a shared-size header and a zebra ListBox of `QcHistoryRow` with date, value, three-way result badge, and Open images or an Attach flyout). View-local styles size the trend chart (taller in the `Wide` class), the history list height and the highlighted row.

| Region / control | Bound to | Purpose |
|---|---|---|
| Header | `HasCheck`, `SelectedCheck.Name`, `CanEdit`, `EditCheckCommand`, `RetireCheckCommand` | Title and edit/retire (retire keeps history) |
| `DetailEmptyState` | `HasCheck` (negated) | Nothing selected |
| `UnitLine` | `SelectedUnit.Line` | Unit description (hidden in the wide layout) |
| `RecordArea` / `ValueBox` / `RecordButton` | `CanEdit`, `SelectedCheck.ValueLabel`, `ValuePlaceholder`, `Value`, `RecordCommand`, `RecordHint` | Enter today's value and record it |
| `CheckDetails` | `SelectedCheck.IsDoneInLimit`, `IsDoneOutOfLimit`, `IsMissed`, `IsDue`, `StateText`, `FrequencyText`, `LimitText`, `UnitsText`, `LastRecordedText` | Facts and status |
| `TrendBox` / `TrendChart` | `HasNoTrend`, `TrendCaption`, `TrendRecords`, `SelectedCheck.Check.LowLimit/HighLimit`, `SelectedDay` | Trend chart |
| `HistoryList` | `History` (`QcHistoryRow`: `Record.Performed/Value/Status`, `IsPass`, `IsFail`, `IsOtherStatus`, `IsHighlighted`, `HasImages`, `OpenImagesCommand`, `CanAttach`, `AttachFilesCommand`, `AttachFolderCommand`), `HasNoHistory`, `Loading.HasError`, `SelectedCheck.ValueColumnTitle` | Result history with image attachment |

### QualityControlDetailView.axaml.cs

`Views/QualityControlDetailView.axaml.cs` · 54 lines

Code-behind that switches the detail pane between a one-column layout (beside the grid) and a three-column layout (single-unit view) by moving the named children within `DetailBody`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `QualityControlDetailView` (class) | - | - | UserControl |
| `IsWideProperty` / `IsWide` | - | bool (styled property) | True for the single-unit layout |
| `QualityControlDetailView()` | - | - | `InitializeComponent` then `ApplyLayout(false)` |
| `OnPropertyChanged` | `change` | void | Re-applies the layout when `IsWide` changes |
| `ApplyLayout` | `wide` (bool) | void (private) | Sets the `Wide` style class; replaces `DetailBody` columns (`*,2*,2*` or `*`) and rows (2 or 5 auto rows); hides `UnitLine` when wide; places the unit line, record area, facts, trend box and history section at their row, column and row span for the chosen layout |
| `Place` | `control` (Control), `row`, `column`, `rowSpan` (int) | void (private static) | Sets the Grid attached row, column and row span |

### QualityControlGridView.axaml

`Views/QualityControlGridView.axaml` · 284 lines

The QC page's day grid (x:DataType `QualityControlViewModel`, no code of its own). A panel with a header (the "Last week and this week" title and hint for all units, or the single unit's name, detail and four-way status badge; Add Check when `CanEdit` and `IsSingleUnit`; Reload), a sideways-synchronised column heading row (Check, a `QcDayHeader` of `GridDays`, Status) and a scrolling `ItemsControl` of `QcGridUnit` blocks. Each block has an optional unit bar (name, detail, status badge, Add Check, Open This Unit), a "no checklist yet" line with Add Standard Checks, and one `QcGridRow` per check: a button that selects the row, a `QcDayStrip` of day marks, and a four-way status badge. Empty states cover no site, no units and a single unit with no checks.

| Region / control | Bound to | Purpose |
|---|---|---|
| Header | `IsAllUnits`, `GridHint`, `IsSingleUnit`, `ShownUnit.*`, `AddCheckCommand`, `HasUnit`, `CanEdit`, `LoadUnitsCommand` | Titles, add check, reload |
| `HeaderScroll` / `DayHeader` | `RowsScroll.Offset`, `HasNoSite`, `GridDays`, `GridToday` | Column headings that follow the horizontal scroll |
| `GridUnitsList` | `GridUnits`, `IsSingleUnit` (tall rows) | Unit blocks |
| Unit bar | `QcGridUnit.ShowsBar`, `Name`, `Detail`, `IsUpToDate`, `NeedsAttention`, `IsDueOnly`, `IsNoChecklist`, `StatusText`, `CanEdit`, `AddCheckCommand`, `OpenCommand` | Unit summary and shortcuts |
| No checklist line | `ShowsNoChecklistLine`, `CanAddStandard`, `AddStandardChecksCommand` | Start from standard checks |
| Check rows | `Rows` (`QcGridRow`: `IsSelected`, `Name`, `Detail`, `SelectCommand`, `Cells`, `Today`, `SelectedDay`, `SelectCellCommand`, `IsDoneInLimit`, `IsDoneOutOfLimit`, `IsMissed`, `IsDue`, `StateText`) | One check per row |
| Empty states | `HasNoSite`, `SiteHasNoUnits`, `ShownUnitHasNoChecks`, `Loading.HasError` | Guidance |

### QualityControlGridView.axaml.cs

`Views/QualityControlGridView.axaml.cs` · 12 lines

Code-behind for QualityControlGridView; only `InitializeComponent`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `QualityControlGridView` (class) | - | - | UserControl partial class |
| `QualityControlGridView()` | - | - | Calls `InitializeComponent()` |

### QualityControlView.axaml

`Views/QualityControlView.axaml` · 155 lines

The QC page shell (x:DataType `QualityControlViewModel`). A three-row grid: a `LoadErrorBanner` (`Loading`), a band panel (site and unit pickers, a back-to-every-unit button, site totals Due/Missed/Failed, and a legend of `QcMarkIcon` marks), and the `Body` grid that holds `GridArea` (`QualityControlGridView`) and `DetailArea` (`QualityControlDetailView`). A `DialogHost` and a `ToastHost` overlay all three rows. The code-behind rearranges `Body` between the every-unit and single-unit layouts.

| Region / control | Bound to | Purpose |
|---|---|---|
| Load error banner | `Loading` | Shows a load failure |
| `Band` | `LoadUnitsCommand` (ListShortcuts reload) | Page header panel; reload shortcut |
| `SitePicker` | `Sites`, `SelectedSite` | Choose the site |
| `UnitPicker` | `HasNoSite`, `UnitChoices`, `SelectedUnitChoice` (item `Label`) | Choose all units or one unit |
| `AllUnitsButton` | `IsSingleUnit`, `ShowAllUnitsCommand` | Back to every unit (Esc) |
| Totals (`DueTotal`, `MissedTotal`, `FailedTotal`) | `SiteSummary`, `SiteDue`, `SiteMissed`, `SiteFailed` | Site-wide counts |
| `Legend` | none (static `QcMarkIcon` Pass/Fail/Recorded/Missed/Due/NoRecord) | Explains the day marks |
| `Body` | columns and rows set by code-behind | Holds the grid and detail areas |
| `GridArea` | inherits the page VM | Day grid |
| `DetailArea` | inherits the page VM | Selected check detail |
| `DialogLayer` | `Dialog` | Dialogs for the page |
| Toast host | `Toast` | Toasts for the page |

### QualityControlView.axaml.cs

`Views/QualityControlView.axaml.cs` · 95 lines

Code-behind for the QC page: switches the layout with the unit picker, and takes Escape on the window to return to every unit.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `QualityControlView` (class) | - | - | UserControl partial class |
| `QualityControlView()` | - | - | `InitializeComponent` then `ApplyLayout(false)` |
| `OnAttachedToVisualTree` | `e` | void | Stores the `TopLevel` and adds the bubble-phase `OnKeyDown` handler with handledEventsToo |
| `OnDetachedFromVisualTree` | `e` | void | Removes the handler and clears the stored `TopLevel` |
| `IsSingleUnitLayout` | - | bool (property) | The layout currently shown |
| `OnDataContextChanged` | `e` | void | Moves the `PropertyChanged` subscription to the new `QualityControlViewModel` and applies its layout |
| `OnPagePropertyChanged` | `sender`, `e` | void (private) | On `IsSingleUnit` changes applies the layout; when the view has just become single-unit, posts focus to `AllUnitsButton` |
| `ApplyLayout` | `single` (bool) | void (private) | Sets `Body` columns/rows (`*` and `Auto,*`, or `*,Auto` and `*`), moves `DetailArea` to its row and column, toggles the `Single` class on `GridArea`, sets `DetailArea.IsWide` |
| `OnKeyDown` | `sender`, `e` | void (private) | On plain Escape while visible in single-unit mode, unless a drop-down is open, the source is in a TextBox or inside a `DialogHost` (`PageViewHelpers.IsInsideHostedDialog`), runs `ShowAllUnitsCommand` and marks the event handled |

### RecoveryKeyView.axaml

`Views/RecoveryKeyView.axaml` · 66 lines

The recovery key dialog (x:DataType `RecoveryKeyViewModel`), both for a new key and from Administration: a password step, then the key with Copy and Save to File.

| Region / control | Bound to | Purpose |
|---|---|---|
| Header | `DialogTitle`, `Lead` | Title and explanation |
| Password box | `IsAskingForPassword`, `Password`, `ValidationMessage` | Administrator's password (Administration route) |
| Key panel | `IsKeyVisible`, `RecoveryKey`, `Status` | The 55-character key |
| Copy, Save to File | `CopyCommand`, `SaveToFileCommand` | Take the key away |
| "I have saved the recovery key somewhere safe" tick | `IsNewKey`, `HasSaved` | Done waits for it (new key only) |
| Footer buttons | `CancelCommand` (`CancelText`), `PrimaryCommand` (`PrimaryText`, `IsPrimaryEnabled`) | Cancel; Continue, Show or Done |

### RecoveryKeyView.axaml.cs

`Views/RecoveryKeyView.axaml.cs` · 11 lines

Code-behind for RecoveryKeyView: only `InitializeComponent()`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `RecoveryKeyView` (class) | - | - | UserControl |
| `RecoveryKeyView()` | - | - | Calls `InitializeComponent()` |

### ReferenceComponentEditorView.axaml

`Views/ReferenceComponentEditorView.axaml` · 170 lines

Dialog to add or edit a reference component (x:DataType `ReferenceComponentEditorViewModel`). Resources define `FieldTemplate` (renders one `ReferenceFieldEditor` as text, choice, link-one, choice-list chips, or free-list/multi-link chips (a chip to check, `ListItemChip.IsCheck`, shows a warning triangle and its `CheckText` in place of the text; WP-07), using `RemoveItemCommand`, `AddItemCommand` and `LinkOptions`) and `FieldSectionTemplate` (a section heading over its fields). The card has a `DialogHeader`, a scrolling body (Make and Model with error text, the `Sections`, a "More details" expander over `MoreSections`, and Notes) and a `DialogFooter` with Save.

| Region / control | Bound to | Purpose |
|---|---|---|
| `DialogHeader` | `Title`, `Subtitle`, `CancelCommand` | Title and close |
| Make box | `Make`, `MakeError` | Required make, with error class and text |
| Model box | `Model`, `ModelError` | Required model, with error class and text |
| Sections list | `Sections` (`FieldSectionTemplate`) | Main field groups |
| More details expander | `HasMoreSections`, `MoreSections` | Less-used field groups |
| Notes box | `Notes` | Free-text notes |
| `DialogFooter` | `ValidationMessage`, `CancelCommand`, `SaveCommand` | Validation message, Cancel and Save |
| `FieldTemplate` / `FieldSectionTemplate` | `ReferenceFieldEditor` members, `RemoveItemCommand`, `AddItemCommand`, `LinkOptions` | Per-field editors (resources) |

### ReferenceComponentEditorView.axaml.cs

`Views/ReferenceComponentEditorView.axaml.cs` · 11 lines

Code-behind; only `InitializeComponent`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReferenceComponentEditorView` (class) | - | - | UserControl partial class |
| `ReferenceComponentEditorView()` | - | - | Calls `InitializeComponent()` |

### ReferenceModelEditorView.axaml

`Views/ReferenceModelEditorView.axaml` · 194 lines

Dialog to add or edit a reference model (x:DataType `ReferenceModelEditorViewModel`). It has the same `FieldTemplate` and `FieldSectionTemplate` resources as the component editor. The body is a `TabControl` bound to `SelectedTabIndex` with three tabs; the footer has Save.

| Region / control | Bound to | Purpose |
|---|---|---|
| `DialogHeader` | `Title`, `Subtitle`, `CancelCommand` | Title and close |
| `TabControl` | `SelectedTabIndex` | Tab selection |
| "Basic Details" tab: Make and Model | `Make`, `MakeError`, `Model`, `ModelError` | Required identity fields |
| "Basic Details" tab: Unit type combo | `HasUnitTypeChoice`, `UnitTypeOptions`, `UnitType` | Unit type, enabled only when there is a choice |
| "Basic Details" tab: sections | `Sections`, `HasMoreSections`, `MoreSections` | Field groups and the "More details" expander |
| "Basic Details" tab: Notes | `Notes` | Free-text notes |
| "Performance Averages" tab | `Performance` (as DataContext of `PerformanceAveragesView`) | Performance averages editor |
| "Default Manufacturer Protocols" tab | `IsCt` (visibility), `Protocols` (DataContext of `CtProtocolsView`) | CT protocols, shown for CT models |
| `DialogFooter` | `ValidationMessage`, `CancelCommand`, `SaveCommand` | Validation message, Cancel and Save |

### ReferenceModelEditorView.axaml.cs

`Views/ReferenceModelEditorView.axaml.cs` · 11 lines

Code-behind; only `InitializeComponent`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReferenceModelEditorView` (class) | - | - | UserControl partial class |
| `ReferenceModelEditorView()` | - | - | Calls `InitializeComponent()` |

### ReleaseNotesView.axaml

`Views/ReleaseNotesView.axaml` · 44 lines

Dialog shown once after sign-in with what changed in the user's tests since the release they last saw (x:DataType `ReleaseNotesViewModel`; Escape maps to `GotItCommand` through `DialogKeys.CancelCommand`). A `DialogHeader`, a scrolling list of `ReleaseNoteRow` entries, and a footer with Close only.

| Region / control | Bound to | Purpose |
|---|---|---|
| `DialogHeader` | `Title`, `Intro`, `GotItCommand` | Heading, lead text, close |
| Rows list | `Rows` | One entry per changed modality |
| Row template | `ReleaseNoteRow.Modality`, `VersionChange`, `Summary`, `Notes`, `HasNotes` | Modality title, version change, summary, and optional detail lines |
| `DialogFooter` | `GotItCommand` (key hints off) | Close |

### ReleaseNotesView.axaml.cs

`Views/ReleaseNotesView.axaml.cs` · 13 lines

Code-behind; only `InitializeComponent`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReleaseNotesView` (class) | - | - | UserControl partial class |
| `ReleaseNotesView()` | - | - | Calls `InitializeComponent()` |

### ReportTemplatesView.axaml

`Views/ReportTemplatesView.axaml` · 288 lines

The Report Templates page (DataContext `ReportTemplatesViewModel`). Top: a ScreenHeader with the page title, a lead line and, when a template version is open (`HasDesigner`), a meta row showing the open template name, a Draft/Published/Retired state badge, and (when not read-only) a problems badge (Pass when `Designer.Problems` equals "No problems", Warning otherwise, tooltip `Designer.ProblemDetails`) plus the save-status text. Below: one page ribbon (groups Template, Version, Edit, and a right-aligned Publish group), a notes/messages stack, and a two-column body: the `TemplateListPane` (templates and versions, bound to `List`) on the left, and on the right either an empty state or the designer with two tabs, Design (BlockPalettePane, BlockCanvas with a zoom bar, BlockPropertiesPane) and Preview (ReportPreviewPane). A ShadUI DialogHost sits over the whole page.

| Region / control | Bound to | Purpose |
|---|---|---|
| `PageHeader`, `PageLead`, `HeaderMeta`, `DesignerTitle` | `HasDesigner`, `OpenTemplateName`, `OpenState` | Title, lead, open template name and state badges |
| `ProblemsBadgePass` / `ProblemsBadgeWarning` / `ProblemsText` / `SaveStatusText` | `Designer.Problems`, `Designer.ProblemDetails`, `Designer.SaveStatus`, `IsReadOnly` | Validation summary and autosave state of the open draft |
| `NewTemplateButton` flyout (`NewNameBox`, `NewScopeBox`, `CreateTemplateButton`) | `List.NewName`, `List.Scopes`, `List.NewScope`, `List.NewCommand` | Create a template with name and modality; click handler closes the flyout |
| `ImportTemplateButton` / `DeleteTemplateButton` | `List.ImportCommand`, `List.DeleteTemplateCommand`, `List.HasTemplate` | Import a file as a draft; delete the selected template |
| `NewDraftButton` / `NewDraftFromButton` / `CompareButton` (flyout `CompareWithBox`, `RunCompareButton`) / `ExportButton` / `RetireButton` / `DeleteDraftButton` | `List.NewDraftCommand`, `NewDraftFromCommand`, `CompareCommand`, `CompareWith`, `Versions`, `ExportCommand`, `RetireCommand`, `DeleteDraftCommand` and their Can* flags | Version actions on the selected template version |
| `EditGroup` (`UndoButton`, `RedoButton`, `AddPageButton`, `DuplicateBlockButton`, `RemoveBlockButton`) | `Designer.UndoCommand/RedoCommand/AddPageCommand`, `DuplicateBlockCommand`, `RemoveBlockCommand`, `HasDesigner` | Designer edit actions, disabled with no open version |
| `PublishGroup` / `PublishButton` | `PublishCommand`, `HasDesigner` | The page's primary action |
| `ReadOnlyText`, `DesignerMessage`, `ListMessage` | `ReadOnlyNote`, `IsReadOnly`, `Designer.Message`, `Designer.HasMessage`, `List.Message` | Notes and error/status messages |
| `TemplateListPane` | `List` | Templates and versions column |
| `EmptyState` / `EmptyNewDraftButton` | `!HasDesigner`, `EmptyText`, `List.NewDraftCommand` | Shown when no version is open |
| `DesignerTabs`, `DesignTab`, `PreviewTab` | `Designer` | Design and Preview tabs |
| `PalettePane`, `DesignCanvas`, `PropertiesPane` | `Palette`, `Draft`, `Facts`, `PageMap`, `MarkersStale`, `CanvasZoom`, `Properties` | Block list, page canvas, selected-block properties |
| `CanvasZoomBar` (`CanvasZoomResetButton`, `CanvasZoomOutButton`, `CanvasZoomInButton`) | `ResetCanvasZoomCommand`, `ZoomCanvasOutCommand`, `ZoomCanvasInCommand`, `CanvasZoomText` | Zoom of the page sheets |
| `PreviewPane` | `Preview` | Rendered report |
| `DialogLayer` | `Dialog` | ShadUI dialog host |

### ReportTemplatesView.axaml.cs

`Views/ReportTemplatesView.axaml.cs` · 65 lines

Code-behind of the Report Templates page. Supplies the file-picker delegates the template list view model needs (`PickSavePath`, `PickOpenPath`), routes the canvas's refused edits to the designer message line, and implements designer keyboard shortcuts on the tunnel route. No persistence.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReportTemplatesView` (class) | - | - | UserControl for the Report Templates page |
| `TemplateFile` (static field) | - | `FilePickerFileType` | File type "Report template file" with patterns *.json and *.zip |
| `ReportTemplatesView()` | - | - | Initializes components, adds a tunnel KeyDown handler, subscribes `DesignCanvas.EditRefused`, and on DataContextChanged assigns `vm.List.PickSavePath` and `PickOpenPath` (never cleared) |
| `OnCreateTemplateClick` | `sender`, `e` (RoutedEventArgs) | void | Hides the New Template flyout only when the trimmed `List.NewName` is non-empty |
| `OnCompareClick` | `sender`, `e` | void | Hides the Compare flyout unconditionally |
| `OnEditRefused` | `problem` (string) - the canvas's refusal text | void | Writes it to `Designer.Message` when a designer is open |
| `OnTunnelKeyDown` | `sender`, `e` (KeyEventArgs) | void; sets `e.Handled` | Does nothing if handled, no designer, a dialog is open (`DialogLayer.IsDialogActive`), or the source is inside the DialogHost. `PageViewHelpers.HandleDesignerShortcut` with the designer's Save, Undo and Redo and the page's Publish: Ctrl+S saves, Ctrl+P publishes (handled only if the command ran), Ctrl+Z / Ctrl+Y / Ctrl+Shift+Z run undo/redo and always mark handled |
| `PickSavePathAsync` | `suggestedName` (string) | `Task<string?>` - local path or null | `PageViewHelpers.SaveFileAsync`: save picker "Export template version" (default ext json) |
| `PickOpenPathAsync` | - | `Task<string?>` | `PageViewHelpers.OpenFileAsync`: single-file open picker "Import template version" |

### ResourceEditorView.axaml

`Views/ResourceEditorView.axaml` · 90 lines

Modal editor card for a library resource (DataContext `ResourceEditorViewModel`), with dialog keys wired to Save and Cancel. Header via `DialogHeader` (title, subtitle, required legend). Scrollable body with two groups: FILE (icon, file display text, Choose File button with the button itself as command parameter, a clear-file icon button, and a "copy into the resources folder" checkbox visible only for a newly chosen file) and DETAILS (Title with inline error, Type combo, Publisher, Year, Web address with inline error, multi-line Description). Footer shows the validation message with Cancel and Save.

| Region / control | Bound to | Purpose |
|---|---|---|
| `DialogHeader` | `DialogTitle`, `Subtitle`, `CancelCommand` | Title and close |
| File row | `FileDisplay`, `BrowseFileCommand`, `ClearFileCommand`, `HasFile` | Show, pick or remove the attached file |
| Copy checkbox | `HasNewFile`, `CopyIntoLibrary` | Copy into resources folder or link |
| Title / Type / Publisher / Year / Web address / Description | `Title`, `TitleError`, `SubTypeOptions`, `SubType`, `Publisher`, `Year`, `Url`, `UrlError`, `Description` | Resource metadata |
| `DialogFooter` | `ValidationMessage`, `CancelCommand`, `SaveCommand` | Save and Cancel |

### ResourceEditorView.axaml.cs

`Views/ResourceEditorView.axaml.cs` · 11 lines

Empty code-behind.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ResourceEditorView()` | - | - | Calls InitializeComponent only |

### ResourceView.axaml

`Views/ResourceView.axaml` · 401 lines

The Resources page (DataContext `ResourceViewModel`): reference models, catalogue components and documents per modality. A LoadErrorBanner on top, then a TabControl of modalities (`Tabs`, `SelectedTab`); each tab's content (a `ModalityResourcesViewModel`) is a two-column grid: left (2*) a list panel, right (1*) a detail panel. The list panel header has the title with help tip, a summary hint, a labelled Add button, Edit, Delete and Reload icon buttons, then a view chooser combo, a filter box and (resources view only) a resource-type combo. Below it three TreeDataGrids (models, components, resources) of which one is visible by view mode, plus a "no match" empty state with Clear Filter and an "empty list" state with Add. The detail panel shows the selected model (Basic Details, Performance Averages, and for CT Default Manufacturer Protocols sub-tabs), the selected catalogue component (sections and notes) or the selected resource (details grid, description) with a footer of View, Open, Show in folder and Open web address actions. A DialogHost and ToastHost overlay the page.

| Region / control | Bound to | Purpose |
|---|---|---|
| `LoadErrorBanner` | `Loading` | Load failure banner |
| `ModalityTabs` | `Tabs`, `SelectedTab` | One tab per modality |
| List panel (ListShortcuts attached props) | `ReloadCommand` (page), `CreateCommand`, `EditCommand`, `DeleteCommand`, `#ResourceFilter` | Keyboard shortcuts for reload/add/edit/delete/focus filter |
| Header buttons | `CreateTip`, `CreateText`, `CreateCommand`, `CanEdit`, `EditCommand`, `DeleteCommand` | Add, edit, delete, reload |
| View combo, `ResourceFilter`, type combo | `ViewOptions`, `HasViewChoice`, `SelectedView`, `FilterPlaceholder`, `FilterText`, `IsResourcesView`, `SubTypeFilterOptions`, `SubTypeFilter` | Choose view, filter text, resource type |
| TreeDataGrids | `ModelSource`/`IsModelsView`, `ComponentSource`/`IsComponentsView`, `ResourceSource`/`IsResourcesView`; open via `EditCommand` / `ViewCommand` | The three lists |
| Empty states | `NoMatches`, `ShowEmptyList`, `Loading.HasError`, `ListTitle`, `ClearFilterCommand`, `EmptyListText` | No-match and empty list messages |
| Model detail | `HasSelectedModel`, `ModelHeader`, `SelectedModel`, `ModelSections`, `DetailsTabIndex`, `SelectedModelPerformance`, `SelectedModelProtocols`, `IsCt` | Basic details, performance averages, CT protocols |
| Component detail | `HasSelectedComponent`, `ComponentHeader`, `ComponentSections`, `SelectedComponent.Notes` | Catalogue entry details |
| Resource detail | `HasSelectedResource`, `ResourceHeader`, `SelectedResource.*`, `FileStatus` | Type, publisher, year, file, URL, added, description |
| Footer | `CanView`, `ViewCommand`, `CanOpenFile`, `OpenFileCommand`, `OpenFolderCommand`, `CanOpenUrl`, `OpenUrlCommand` | Resource actions (the buttons pass themselves as command parameter) |
| `DialogHost` / `ToastHost` | `Dialog`, `Toast` | Dialogs and toasts |

### ResourceView.axaml.cs

`Views/ResourceView.axaml.cs` · 11 lines

Empty code-behind.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ResourceView()` | - | - | InitializeComponent only |

### SaveSeriesView.axaml

`Views/SaveSeriesView.axaml` · 174 lines

Modal dialog (DataContext `SaveSeriesViewModel`) for saving imaged series to a unit. Dialog keys wired to Save/Cancel. Sections: UNIT (Site and Unit combos, disabled by `CanChooseUnit`), KIND (radio Test series / Artifact record, phantom-confirmation checkbox for test series, a description box with inline error for artifact records, notes), SERIES (one bordered row per series: include checkbox, title and detail, scan-setting AutoCompleteBox, baseline checkbox hidden for artifact records, Black out button with blackout and status text, replaces-baseline hint), LINKS (test series: session combo, selectable test checkboxes in a wrap panel, amendment reason with error; artifact record: follow-up issue combo) and an anonymisation preview text. A progress bar under the body shows while saving. Footer has Save (enabled by `CanSave`) and Cancel. A second DialogHost (`InnerDialog`) hosts the black-out editor.

| Region / control | Bound to | Purpose |
|---|---|---|
| Site / Unit combos | `Sites`, `SelectedSite`, `Units`, `SelectedUnit`, `CanChooseUnit` | Choose the unit the series are saved to |
| Kind radios and checkbox | `IsTestSeries`, `IsArtifactRecord`, `CanChooseKind`, `IsPhantomConfirmed` | Test series vs artifact record |
| Description / Notes | `Description`, `DescriptionError`, `Notes` | Artifact description and notes |
| Series rows | `Rows` (`SaveSeriesRow`: `Include`, `Title`, `Detail`, `ScanSetting`, `MarkBaseline`, `NeedsBlackout`, `BlackoutText`, `Status`, `ReplacesBaselineText`); parent `ScanSettingOptions`, `CanBlackOut`, `BlackOutCommand` | Per-series choices |
| Links | `Sessions`, `SelectedSession`, `CanChooseSession`, `Tests` (`SelectableTest`), `HasTests`, `ShowAmendmentReason`, `AmendmentReason`, `AmendmentReasonError`, `Issues`, `SelectedIssue` | Link to a test session and tests, or a follow-up issue |
| Preview | `PreviewText` | Anonymisation preview |
| ProgressBar | `IsSaving`, `ProgressMaximum`, `Progress` | Save progress |
| `DialogFooter` | `ValidationMessage`, `CancelCommand`, `SaveCommand`, `CanSave` | Save and Cancel |
| Inner `DialogHost` | `InnerDialog` | Black-out editor overlay |

### SaveSeriesView.axaml.cs

`Views/SaveSeriesView.axaml.cs` · 11 lines

Empty code-behind of the Save Series dialog.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SaveSeriesView()` | - | - | InitializeComponent only |

### ServiceCallEditorView.axaml

`Views/ServiceCallEditorView.axaml` · 47 lines

Modal editor card for a vendor service call (DataContext `ServiceCallEditorViewModel`), Save and Cancel dialog keys wired. One DETAILS group in a 3-column grid: Vendor (required, inline error), Opened (required `DateField`, error) and Closed (`DateField`, error), then a multi-line Description. Footer shows the validation message, Cancel and a primary button whose text is `SaveText`.

| Region / control | Bound to | Purpose |
|---|---|---|
| `DialogHeader` | `DialogTitle`, `Subtitle`, `CancelCommand` | Title |
| Vendor box | `Vendor`, `VendorError` | Vendor name |
| `DateField` Opened / Closed | `OpenedDate`, `OpenedDateError`, `ClosedDate`, `ClosedDateError` | Call dates |
| Description | `Description` | Fault and what the vendor did |
| `DialogFooter` | `ValidationMessage`, `SaveText`, `SaveCommand`, `CancelCommand` | Save and Cancel |

### ServiceCallEditorView.axaml.cs

`Views/ServiceCallEditorView.axaml.cs` · 11 lines

Empty code-behind.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ServiceCallEditorView()` | - | - | InitializeComponent only |

### SetPasswordView.axaml

`Views/SetPasswordView.axaml` · 46 lines

Modal dialog (DataContext `SetPasswordViewModel`) where an administrator sets another user's password. Two masked text boxes (New password, Confirm password) with inline errors, and a checkbox "Make them choose a new password when they next sign in". Footer: validation message, Cancel, Save.

| Region / control | Bound to | Purpose |
|---|---|---|
| New / Confirm password boxes | `Password`, `PasswordError`, `ConfirmPassword`, `ConfirmPasswordError` | Masked entry with inline errors |
| Checkbox | `RequirePasswordChange` | Force a change at next sign-in |
| `DialogFooter` | `ValidationMessage`, `SaveCommand`, `CancelCommand` | Save and Cancel |

### SetPasswordView.axaml.cs

`Views/SetPasswordView.axaml.cs` · 11 lines

Empty code-behind.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SetPasswordView()` | - | - | InitializeComponent only |

### SettingsView.axaml

`Views/SettingsView.axaml` · 333 lines

The Settings page (DataContext `SettingsViewModel`): a LoadErrorBanner and a scrolling two-column grid of panels. Appearance (Mode segment buttons Dark/Light/System, colour swatch buttons with three colour chips, a Text size slider with Apply/Reset, an Advanced expander with UI scale combo and Full screen checkbox), Your profile (name, email, read-only username, title, role, phone, office, Save Profile with message), About Olympus (version, data folder, database path, settings file, Open Data Folder), Simulation (visible when `CanUseSimulation`: default workspace combo, compute choice with GPU status and Try the GPU Again, simulation cache location, size, quota and stage-cap numeric boxes in GB, Clear Cache) and Password (default-password warning, current/new/confirm boxes, Change Password). A dialog host (`SimulationDialog`) and toast host overlay.

| Region / control | Bound to | Purpose |
|---|---|---|
| Mode buttons | `IsModeDark/Light/System`, `SetModeCommand` with parameter "Dark"/"Light"/"System" | Colour mode |
| Swatches | `Swatches` (`ColourSwatch`: `Name`, `Background`, `Surface`, `Accent`, `IsSelected`), `SelectColoursCommand`, `ThemeHint` | Colour scheme |
| Text size slider | `TextSizeMinimum`, `TextSizeMaximum`, `TextSize`, `TextSizeText`, `CurrentScaleText` | Text size, applied with Apply |
| Advanced expander | `ScaleModes`, `ScaleMode`, `StartFullScreen` | UI scale mode and full screen |
| Apply / Reset | `HasDisplayChanges`, `ApplyDisplayCommand`, `ResetDisplayCommand` | Commit or reset display settings |
| About grid | `Version`, `DataFolder`, `DatabasePath`, `SettingsFile`, `OpenDataFolderCommand` | Paths and version |
| Profile panel | `HasAccount`, `AccessLevelName`, `FirstName`, `LastName`, `Email`, `Username`, `UserTitle`, `Role`, `Phone`, `Office`, `SaveProfileCommand`, `HasProfileMessage`, `ProfileMessage` | Edit own profile |
| `SimulationPanel`, `DefaultWorkspaceBox` | `CanUseSimulation`, `WorkspaceOptions`, `DefaultWorkspace`, `DefaultWorkspaceDescription` | Default simulation workspace |
| `ComputeChoiceBox`, `GpuStatus`, `TryGpuAgainButton` | `ComputeChoices`, `ComputeChoice`, `ComputeChoiceDescription`, `GpuStatusText`, `CanTryGpuAgain`, `TryGpuAgainCommand` | Compute selection and GPU state |
| Cache controls | `SimulationCacheFolder`, `OpenSimulationCacheFolderCommand`, `SimulationCacheSizeText`, `SimulationQuotaGb`, `SimulationStageCapGb`, `SimulationLimitMinimumGb/MaximumGb`, `ClearSimulationCacheCommand` | Simulation cache folder, quota and clearing |
| Password panel | `PasswordChangeRequired`, `CurrentPassword`, `NewPassword`, `ConfirmPassword`, `ChangePasswordCommand`, `HasPasswordMessage`, `PasswordMessage` | Change own password |
| Hosts | `SimulationDialog`, `Toast` | Dialogs and toasts |

### SettingsView.axaml.cs

`Views/SettingsView.axaml.cs` · 11 lines

Empty code-behind.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SettingsView()` | - | - | InitializeComponent only |

### ShieldingDesignEditorView.axaml

`Views/ShieldingDesignEditorView.axaml` · 1260 lines

The full-page shielding design editor (DataContext `ShieldingDesignEditorViewModel`) that replaces the site band and the three panes of the Shielding page while a design is open. Save/Cancel dialog keys are attached; plain Enter never saves. Local resource `FloorplanPreviewHeight` = 400 (ShieldingView defines the same key as 260). Local styles: barrier-table header/row, toolbar tool buttons (`Button.Tool.Active` highlight), Symbols menu items and a properties-panel combo stretch. Layout: a header (Back To Designs, design title with status chip, revision line and unit line, then Export PDF, Cancel, and one primary Edit (view mode) or Save/Create (edit mode) button), a message strip (validation error and info text), then a TabControl `EditorTabs` bound to `SelectedTabIndex` with two tabs. Floorplan tab: a toolbar (Draw: Select, Barrier, Door, Window, Area, Fill, Set Scale; Insert: Source, Symbols flyout, Text, Image; View: Pan, Grid flyout, Distances checkbox; Export PNG at right) with a one-line tool hint, the `FloorplanCanvas` drawing surface with a zoom overlay, and a properties panel that switches between Set Scale, Drawing (nothing selected), Barrier (result card with required thickness and sufficiency chip, editable fields, calculated values), Occupied Area, Source (X-ray, CT or nuclear-medicine fields) and Symbol/Text/Image sections, plus a Delete button; a status bar shows cursor text and mouse hints. Details tab: scrolling long form with Design (name, revision, type, status, designer, calculation method), method-specific workload sections (CT DLP, Outside design, Nuclear medicine TG-108, Radiographic workload), the floorplan image/PDF import and preview, the barrier table (13 columns with header, per-row editors, calculated Required and Additional cells, remove button or linked-to-floorplan icon, calculation status, Reload Constants) and notes.

| Region / control | Bound to | Purpose |
|---|---|---|
| `EditorPage` | key bindings added in code-behind | Root border; Esc binding lives here |
| `BackButton`, `CancelButton` | `CancelCommand`, `CancelButtonText` | Leave the editor (asks if unsaved) |
| `EditorTitle`, `EditorStatusChip` | `HeaderTitle`, `Status`, `IsStatusApproved` | Design name and status |
| Export PDF button | `GenerateReportCommand`, `IsExporting` | Save a PDF shielding report |
| Edit / New Revision / Save buttons (`NewRevisionButton`, `SaveButton`) | `ShowEditButton`, `SwitchToEditCommand`, `IsLocked`, `NewRevisionCommand`, `IsEditable`, `SaveCommand`, `PrimaryButtonText` | The one primary action per mode; an approved (locked) design shows New Revision instead of Edit (D127) |
| `EditorMessages`, `ValidationText` | `HasValidationMessage`, `ValidationMessage`, `HasInfoMessage`, `InfoMessage` | Errors and export confirmation |
| `EditorTabs` | `SelectedTabIndex` | Floorplan and Details tabs |
| `FloorplanToolbar`, `DrawGroup`, `InsertGroup`, `ViewGroup` | `SetToolCommand` (parameters Select, Wall, Door, Window, Zone, SetScale, Source, Pan), `IsSelectTool` etc., `InsertSymbolCommand`, `InsertImageCommand`, `ShowDistances`, `ToolHint` | CAD tools and view options |
| `InsertButton` flyout | `SymbolGroups` (`SymbolMenuGroup`, `SymbolMenuItem`), `InsertSymbolCommand`; `Click="OnInsertPicked"` | Symbols menu |
| Grid flyout | `ShowGrid`, `SnapToGrid`, `SetGridSizeCommand`, `Floorplan.GridSize`, `Floorplan.GridOpacity`, `IsEditable` | Grid visibility, snap, size and opacity |
| Export PNG | `HasFloorplanContent`, `ExportFloorplanPngCommand` | Save the floorplan as PNG |
| `FloorplanEditor` (`FloorplanCanvas`) | `Floorplan`, `Tool`, `SelectedFloorplanItem`, `IsReadOnly`, `SnapToGrid`, `ShowDistances`, `ShowGrid`, `InsertKind`, `NewSourceKind`, `DrawingImport.MeasuredScaleLength`, `InsertImagePath`, `UnderlayImage`, `CursorText` | Drawing surface |
| Zoom overlay | code-behind `OnZoomOut`, `OnZoomReset`, `OnZoomIn`, `OnZoomToFit`; `FloorplanEditor.ZoomPercent` | Canvas zoom |
| `FloorplanProperties` | many (see sections) | Properties panel |
| Set Scale section, `ScaleDistanceBox` | `IsSetScaleTool`, `DrawingImport.MeasuredScaleDisplay`, `IsScaleMeasured`, `ScaleRealDistanceText`, `ScalePreviewDisplay`, `HasScaleMessage`, `ScaleMessage`, `ApplyScaleCommand`, `CancelScaleCommand` | Scale an imported drawing |
| Drawing section | `IsNothingSelected`, `Floorplan.OccupiedPointOffset`, `HasUnderlay`, `DrawingImport.HasPdfPages`, `PreviousPdfPageCommand`, `NextPdfPageCommand`, `PdfPageDisplay`, `Floorplan.UnderlayWidth`, `Floorplan.UnderlayOpacity` | Drawing-wide settings and underlay |
| Barrier section | `IsWallSelected`, `SelectedWallRequiredDisplay`, `IsSelectedWallNotEnough`, `IsSelectedWallSufficient`, `SelectedWallVerdict`, `SelectedWall.*`, `WallKindOptions`, `BarrierTypeOptions`, `IsRadiographicMethod`, `MaterialOptions`, `PreshieldingOptions`, `SecondaryKermaOptions`, `ZoneChoices`, `SelectedWallZoneChoice`, `ShowWallSourceChoices`, `SelectedWallSourceChoices`, `AlignWallLabelCommand`, `LevelWallLabelCommand`, `ResetWallLabelCommand`, `SelectedWall*Display` | Barrier properties and calculated values |
| Occupied Area section | `IsZoneSelected`, `SelectedZone.*`, `AreaTypeOptions`, `SelectedZoneGoalDisplay` | Area properties |
| Source section | `IsSourceSelected`, `SelectedSource.*`, `SourceKindNames`, `SelectedSourceKindName`, `IsSelectedSourceLinked`, `UnlinkSourceCommand`, `IsCtMethod`, `IsNmMethod`, `NuclideOptions`, `SelectedSourceBodyTransmissionText`, `SelectedSourceWorkloadDisplay`, `HasSeveralSources` | Source properties for each method |
| Element section | `IsElementSelected`, `SelectedElementTitle`, `SelectedElement.*`, `IsTextSelected`, `IsSymbolSelected`, `IsImageSelected`, `CanUseAsSourceLocation`, `UseAsSourceLocationCommand`, `IsSourceLocation`, `RotateSelectedCommand`, `MirrorSelectedCommand`, `DuplicateSelectedCommand`, `ArrangeSelectedCommand` | Symbol, text box and image properties |
| `DeleteItemButton` | `IsNothingSelected`, `DeleteSelectedItemCommand`, `DeleteItemText` | Delete the selected item |
| Details: Design / CT / Outside / NM / Workload groups | `Name`, `RevisionText`, `DesignType`, `Status`, `Designer`, `CalculationMethod`, `MethodInputs.*`, `WorkloadDistribution`, `PatientsPerWeekText`, `WorkloadPerPatientText`, `BeamKvpChoice`, `TubeOutputText`, `TotalWorkloadDisplay` | Design header and method inputs |
| Floorplan image group | `ImportFloorplanImageCommand`, `DrawingImport.ImportFloorplanPdfCommand`, `CanRemoveFloorplanImage`, `RemoveFloorplanImageCommand`, `OpenFloorplanTabCommand`, `FloorplanPreview`, `HasFloorplanPreview` | Import and preview the floorplan |
| Barrier table | `Barriers` (`BarrierRowViewModel`), `HasBarriers`, `BarrierCountDisplay`, `AddBarrierCommand`, `RemoveBarrierCommand`, `CalculationStatus`, `BarrierMethodNote`, `ReloadConstantsCommand` | Per-barrier rows with calculated Required and Additional |
| Notes | `Notes` | Free text |

### ShieldingDesignEditorView.axaml.cs

`Views/ShieldingDesignEditorView.axaml.cs` · 59 lines

Code-behind of the design editor. Adds an Esc key binding on the page that first leaves a temporary floorplan tool, handles Enter in the Real distance box, drives the canvas zoom buttons and closes the Symbols flyout after a pick.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ShieldingDesignEditorView()` | - | - | Initializes; adds a `KeyBinding` (Esc, `RelayCommand(LeaveTool, CanLeaveTool)`) to `EditorPage.KeyBindings`; adds a bubble KeyDown handler (handledEventsToo) on `ScaleDistanceBox` |
| `CanLeaveTool` | - | bool | True when the VM's `Tool` is not Select and no drop-down is open (`DialogKeys.HasOpenDropDown`) |
| `LeaveTool` | - | void | Calls `vm.CancelTool()` |
| `OnScaleDistanceKeyDown` | `sender`, `e` (KeyEventArgs) | void | On plain Enter marks handled and runs `DrawingImport.ApplyScaleCommand` if it can execute |
| `OnZoomToFit` / `OnZoomIn` / `OnZoomOut` / `OnZoomReset` | `sender`, `e` | void | Call `FloorplanEditor.ZoomToFit()`, `ZoomIn()`, `ZoomOut()`, `SetZoomPercent(100)` |
| `OnInsertPicked` | `sender`, `e` | void | Hides the Symbols flyout and focuses the canvas |

### ShieldingLeadEquivalentReviewView.axaml

`Views/ShieldingLeadEquivalentReviewView.axaml` · 141 lines

The lead-equivalent review list (DataContext `ShieldingLeadEquivalentReviewViewModel`), a viewer dialog (`DialogWidthLg`, Close only; Esc closes). Title "Lead-equivalent review".

| Region / control | Bound to | Purpose |
|---|---|---|
| `LoadErrorBanner`, empty hint | `Loading`, `ShowEmpty` | Failed load; "No barriers need a lead-equivalent review." |
| Barriers | `Barriers` (`BarrierName`, `DesignName`, `PossiblyUnderShielded` Warning badge, `StoredText`, `CorrectedText`) | Ranked list |
| Designs | `Designs` (`DesignName`, `Summary`, `Reason`, `CanRecalculate`), `RecalculateCommand` | Recalculate a draft, or why not |
| Verifications | `Verifications` (`Title`, `SnapshotText`, `CorrectedText`) | Snapshot beside the corrected value |
| `DialogFooter` | `Message`, `CloseCommand` | What Recalculate did; Close |

### ShieldingLeadEquivalentReviewView.axaml.cs

`Views/ShieldingLeadEquivalentReviewView.axaml.cs` · 11 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ShieldingLeadEquivalentReviewView()` | - | - | InitializeComponent only |

### ShieldingVerificationEditorView.axaml

`Views/ShieldingVerificationEditorView.axaml` · 800 lines

The shielding verification editor dialog (DataContext `ShieldingVerificationEditorViewModel`): records a survey that checks installed barriers against a design. Dialog keys: Ctrl+S runs `SaveShortcutCommand`, Esc runs `CloseCommand`; there is deliberately no DialogFooter primary command so Enter never saves or signs. A local `DataTemplate` renders a `PhotoListViewModel` (thumbnail wrap panel with open and remove buttons, caption boxes, Add Photos button, count text and message). The page is a LoadErrorBanner plus a wide Card. Header: dialog title and lead, unit and design line, the info message, an overall-result badge and status text. Body: a TabControl bound to `SelectedTabIndex` with Setup (survey date/surveyor/method, reading unit/detection mode/background/tolerance/pass percent, check source or X-ray beam inputs, meter, a survey planner table, notes, photos), Measurements (floorplan canvas with point/void placing toggles and fit button, a barriers list, and for the selected barrier a nested tab control Thickness (points table with per-point readings and results, photos), Inspection (stage, full height, items with result, notes, photos), Void Test (settings, threshold, result, suggested voids, void table) and Notes) and Results (overall result card and one row per barrier). Footer: an amendment-reason row while amending (Cancel Amendment, Save Amendment), then Amend, a DialogFooter (validation message and Close), and Save Draft, Complete and Sign buttons of which exactly one is primary (`IsSaveDraftPrimary`, `IsCompletePrimary`, `IsSignPrimary`). A DialogHost (`Dialog`) overlays.

| Region / control | Bound to | Purpose |
|---|---|---|
| `LoadErrorBanner` | `Loading` | Load failure |
| Header | `Title`, `Description`, `UnitDisplay`, `DesignDisplay`, `InfoMessage` (`InfoMessageText`), `OverallBrush`, `OverallForegroundBrush`, `OverallResult`, `StatusText`, `CloseCommand` | Context and overall result |
| Photo template | `PhotoListViewModel` (`Items`, `HasPhotos`, `CanAdd`, `AddPhotosCommand`, `OpenCommand`, `RemoveCommand`, `CountText`, `Message`), `PhotoItemViewModel` (`Thumbnail`, `IsMissing`, `Caption`, `IsReadOnly`, `ToolTipText`) | Reusable photo strip |
| Setup tab survey/readings | `Date`, `Surveyor`, `Method`/`MethodOptions`, `ReadingUnit`, `DetectionMode`, `BackgroundText`, `TolerancePercentText`, `PassPercentText`, `IsEditable`, `IsReadOnly`, `ReadingUnitNote` (hint under the readings grid while the unit is µSv, A04-22) | Survey set-up |
| Check source / X-ray beam / meter | `IsCheckSourceMethod`, `CheckSources`, `SelectedCheckSource`, `AddCheckSourceCommand`, `EditCheckSourceCommand`, `CanEditCheckSource`, `CheckSourceText`, `IsXRayMethod`, `XrayKvpText`, `XrayMasText`, `XrayFiltration`, `TubeOutputDisplay`, `Meters`, `SelectedMeter`, `MeterText`, `HasInstrumentWarning`, `InstrumentWarning` | Source and instrument choice |
| Survey planner | `ShowPlanner`, `Planner*Text`, `HasPlannerMessage`, `PlannerMessage`, `PlannerRows` (`PlannerRow`) | Guidance table, not stored |
| Notes / Photos | `Notes`, `VerificationPhotos` | Survey notes and photos |
| Measurements toolbar and `Canvas` | `IsPlacingPoints`, `IsPlacingVoids`, `PointHint`, `Floorplan`, `UnderlayImage`, `Markers`, `SelectedMarkerTag`, `PickCommand`, `HasFloorplan`; `Click="OnZoomToFit"` | Place points and voids on the floorplan |
| Barriers list | `Barriers`, `SelectedBarrier` (`VerificationBarrierViewModel`: `ResultBrush`, `Label`, `KindText`, `PointCountText`, `VoidTest.VoidCountText`, `Result`) | Barrier selection |
| Selected barrier header | `HasSelectedBarrier`, `SelectedBarrier.*` | Label, spec, plan text, result and reason |
| Thickness tab | `CanAddPoint`, `AddPointCommand`, `CanRemovePoint`, `RemovePointCommand`, `SelectedBarrier.Points`, `SelectedPoint`, `VerificationPointViewModel` text fields, `SelectedPoint.Photos` | Point readings and inferred lead equivalent |
| Inspection tab | `SelectedBarrier.Inspection` (`BarrierInspectionViewModel`: `StageChoice`, `FullHeight`, `ShowHeight`, `HeightText`, `Result`, `Items` of `InspectionItemViewModel`) | Visual inspection |
| Void Test tab | `SelectedBarrier.VoidTest` (`BarrierVoidTestViewModel`: `ResultChoice`, `MethodChoice`, `CoverageChoice`, `ThresholdFactorText`, `BaselineText`, `ThresholdText`, `Suggestions`, `Voids`, `SelectedVoid`), `CanAddVoid`, `AddVoidCommand`, `RemoveVoidCommand` | Void recording |
| Notes tab | `SelectedBarrier.Notes` | Barrier notes |
| Results tab | `OverallReason`, `EnergyText`, `Barriers` | Summary |
| Footer | `IsAmending`, `AmendmentReason`, `CancelAmendmentCommand`, `SaveAmendmentCommand`, `CanAmend`, `AmendCommand`, `ValidationMessage`, `CanSaveDraft`, `SaveDraftCommand`, `CanComplete`, `CompleteCommand`, `CanSign`, `SignCommand` | Lifecycle actions |
| `DialogHost` | `Dialog` | Dialogs |

### ShieldingVerificationEditorView.axaml.cs

`Views/ShieldingVerificationEditorView.axaml.cs` · 16 lines

Code-behind of the verification editor; keys are bound in XAML.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ShieldingVerificationEditorView()` | - | - | InitializeComponent only |
| `OnZoomToFit` | `sender`, `e` (RoutedEventArgs) | void | Calls `Canvas.ZoomToFit()` on the floorplan canvas |

### ShieldingVerificationStartView.axaml

`Views/ShieldingVerificationStartView.axaml` · 44 lines

Small modal dialog (DataContext `ShieldingVerificationStartViewModel`) that starts a new shielding verification. Static title and lead. Shows read-only Site, Unit, Design and Scope (barrier summary) rows, a required Survey date `DateField` with error and a Surveyor box. Footer: Cancel and a primary "Start verification" button; key hints are hidden. Dialog keys: Enter/Save runs `StartCommand`, Esc runs `CancelCommand`.

| Region / control | Bound to | Purpose |
|---|---|---|
| Fact grid | `SiteName`, `UnitTitle`, `DesignName`, `BarrierSummary` | Context of the verification |
| Survey date, Surveyor | `Date`, `DateError`, `Surveyor` | Inputs |
| `DialogFooter` | `ValidationMessage`, `StartCommand`, `CancelCommand` | Start and Cancel |

### ShieldingVerificationStartView.axaml.cs

`Views/ShieldingVerificationStartView.axaml.cs` · 11 lines

Empty code-behind.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ShieldingVerificationStartView()` | - | - | InitializeComponent only |

### ShieldingView.axaml

`Views/ShieldingView.axaml` · 519 lines

The Shielding page (DataContext `ShieldingViewModel`). It has three mutually exclusive modes in one grid cell: the `SitePicker` (when `IsSitePickerOpen`), the open-site content (when `IsSiteOpen` and not `IsDesignEditorOpen`) and the full-page `ShieldingDesignEditorView` hosted in `DesignEditorHost`. Local resource `FloorplanPreviewHeight` = 260. Open-site content: an inline site band (All sites back button, photo, site switcher combo, address/contact/facility/phone grid, a design-goals box) and three panes (10:10:11): Units (count, "Shielded modalities only" checkbox, TreeDataGrid `UnitGrid`, empty state), Designs of the selected unit (count, New Design button, TreeDataGrid `DesignGrid`, select-a-unit and no-designs empty states; Add/Edit/Delete/Open list shortcuts), and the selected design's summary (header with name, status chip, revision, Open Design and a More menu with Edit, View report, Export PDF, Delete; floorplan preview or empty box; Verifications list with Open and a per-row menu View report, Save as PDF, Delete, plus Start Verification; Details grid; Barriers cards showing inputs, required text and an additional-needed chip; Notes). Hosts: dialog and toast.

| Region / control | Bound to | Purpose |
|---|---|---|
| `SitePicker` | `SiteCards`, `OpenSiteCommand`, `LoadSourceCommand`, `SiteFilterString`, `SiteStates`, `SelectedSiteState`, `SiteSummaryText`, `ClearSiteFilterCommand`, `Loading.HasError` | Choose a site |
| `OpenSiteContent` | `IsSiteOpen`, `IsDesignEditorOpen` | Visible only with a site open and no editor |
| `ShieldingSiteBand` | `ShowSitePickerCommand`, `SitePhoto`, `SiteImageExists`, `SiteList`, `SwitcherSite`, `SiteFactsTip`, `SiteAddress`, `ContactText`, `ParentFacility`, `ContactPhone`, `DesignGoals.Hint`, `DesignGoalsTitle`, `DesignGoalsLine` | Site header with switcher and design goals |
| Units pane, `UnitGrid` | `SiteUnitCountText`, `ShieldedModalitiesOnly`, `SourceUnit`, `ShowEmptyUnits`, `EmptyUnitsText` | Units of the site |
| Designs pane, `DesignGrid` | `NewDesignCommand`, `EditDesignCommand`, `DeleteDesignCommand`, `ViewDesignCommand`, `SiteDesignCountText`, `UnitSelected`, `SourceDesign`, `ShowEmptyDesigns` | Designs of the unit |
| Summary header, `DesignMoreButton` | `DesignSelected`, `DesignName`, `DesignStatus`, `DesignIsApproved`, `DesignRevisionText`, `ViewDesignCommand`, `EditDesignCommand`, `ViewDesignReportCommand`, `GenerateReportCommand`, `CanArchiveDesign`, `ArchiveDesignCommand`, `CanReturnDesignToDraft`, `ReturnDesignToDraftCommand`, `DeleteDesignCommand` | Selected design actions; "Archive design…" shows with an approved design, "Return to Draft…" for an administrator with an approved or archived design (D127) |
| `DesignSummaryScroller`, `FloorplanPreview` | `HasDesignFloorplan`, `DesignFloorplan` | Floor plan image or empty box |
| `VerificationRows` | `VerificationList`, `SelectedVerification`, `HasVerifications`, `OpenVerificationCommand`, `NewVerificationCommand`, `DeleteVerificationCommand`, `ViewVerificationReportCommand`, `GenerateVerificationReportCommand`; row `VerificationListRow` (`DateText`, `MethodText`, `StatusText`, `StatusIsFinal`, `Verification.IsSigned`), `ShieldingViewModel.VerificationResultChip` converter | Verifications of the design |
| Details / Barriers / Notes | `DesignType`, `DesignDesigner`, `DesignWorkloadDistribution`, `DesignWorkload`, `DesignModified`, `DesignBarriers` (`LeadEquivalentDisplay`: the barrier copy's display fields and its `Note`), `HasDesignBarriers`, `DesignNotes` | Read-only design summary |
| Lead-equivalent review banner | `ShowLeadEquivalentReview`, `LeadEquivalentReviewText`, `OpenLeadEquivalentReviewCommand` | "n barriers need a lead-equivalent review" + Review |
| `DesignEditorHost` | `DesignEditor`, `IsDesignEditorOpen` | Hosts `ShieldingDesignEditorView` |
| `DialogHost` / `ToastHost` | `Dialog`, `Toast` | Dialogs and toasts |

### ShieldingView.axaml.cs

`Views/ShieldingView.axaml.cs` · 11 lines

Empty code-behind.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ShieldingView()` | - | - | InitializeComponent only |

### SignTestView.axaml

`Views/SignTestView.axaml` · 54 lines

Small modal dialog (DataContext `SignTestViewModel`) for signing and locking a test record. Dialog keys: Ctrl+S runs `SignCommand`, Esc runs `CancelCommand`; deliberately there is no default button, so Enter never signs. Shows a lead explaining locking, a summary hint, required Physicist and Credentials boxes with inline errors, a plain primary "Sign and Lock" button (outside the footer) and a footer with the validation message and Cancel only (key hints hidden).

| Region / control | Bound to | Purpose |
|---|---|---|
| `DialogHeader` | `Title`, `CancelCommand` | Title and close |
| Summary | `Summary` | What is being signed |
| Physicist / Credentials | `SignedBy`, `SignedByError`, `Credentials`, `CredentialsError` | Signer identity |
| Sign and Lock button | `SignCommand` | Signs and locks the record |
| `DialogFooter` | `ValidationMessage`, `CancelCommand` | Cancel |

### SignTestView.axaml.cs

`Views/SignTestView.axaml.cs` · 11 lines

Empty code-behind.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SignTestView()` | - | - | InitializeComponent only |

### SiteContactsView.axaml

`Views/SiteContactsView.axaml` · 102 lines

Modal dialog (DataContext `SiteContactsViewModel`) to manage the contacts of a site. A Ctrl+N key binding runs `NewCommand`. Left column (300 px): a ListBox of contacts with a star for the primary contact, "No contacts yet" text and a New Contact button (visible when `CanEdit`). Right column: an empty-state prompt when nothing is selected, otherwise a form (Name with error, Role, Phone with error, Email with error, Primary contact checkbox, Notes, Delete button). Footer: validation message, Close and a primary Save button (`SaveText`, `FooterSaveCommand`). Delete asks in a `DialogHost` bound to `InnerDialog` over the dialog (the root is a `Panel` holding the card and the host).

| Region / control | Bound to | Purpose |
|---|---|---|
| Contact list | `Contacts` (`SiteContact`: `Name`, `Role`, `IsPrimary`), `Selected`, `HasNoContacts` | Choose a contact |
| New Contact button | `CanEdit`, `NewCommand` | Add a contact |
| Empty state | `HasSelected` | Prompt |
| Form fields | `Name`, `NameError`, `Role`, `Phone`, `PhoneError`, `Email`, `EmailError`, `IsPrimary`, `Notes`, `IsReadOnly`, `CanEdit` | Contact details |
| Delete | `CanEdit`, `CanDelete`, `DeleteCommand` | Delete contact |
| `DialogFooter` | `ValidationMessage`, `CloseCommand`, `SaveText`, `FooterSaveCommand` | Close and Save |

### SiteContactsView.axaml.cs

`Views/SiteContactsView.axaml.cs` · 11 lines

Empty code-behind.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SiteContactsView()` | - | - | InitializeComponent only |

### SiteEditorView.axaml

`Views/SiteEditorView.axaml` · 134 lines

Modal editor card for a site (DataContext `SiteEditorViewModel`). Left: a two-column form of Site Name, Parent Facility, Address Line 1, Address Line 2, City, State combo, ZIP, Shortcode (all required except Line 2, each with an inline error) and Primary Physicist. Right: a site-photo picker, a square button that opens the file picker (`LoadImageCommand`, passing itself) and shows the photo or a prompt. Footer: validation message, Cancel and a primary button with text and icon from the view model.

| Region / control | Bound to | Purpose |
|---|---|---|
| Fields | `Name`, `NameError`, `FacilityName`, `FacilityNameError`, `Al1`, `Al1Error`, `Al2`, `City`, `CityError`, `StateOptions`, `State`, `StateError`, `Zip`, `ZipError`, `Shortcode`, `ShortcodeError`, `Owner` | Site details |
| Photo picker | `LoadImageCommand`, `Photo`, `isPhoto` | Choose or replace photo |
| `DialogFooter` | `ValidationMessage`, `CancelCommand`, `SaveText`, `SaveIcon`, `SaveCommand` | Save and Cancel |

### SiteEditorView.axaml.cs

`Views/SiteEditorView.axaml.cs` · 11 lines

Empty code-behind.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SiteEditorView()` | - | - | InitializeComponent only |

### SiteSummaryView.axaml

`Views/SiteSummaryView.axaml` · 120 lines

Read-only dialog (DataContext `SiteSummaryViewModel`) summarising the results of all units at a site. Header with title and subtitle. A row (when the site has units) with a Modality combo and a "Latest results" checkbox. A "no units" message, or a scrolling body with five stat tiles, a "no results" message, a TreeDataGrid of average by test and unit, and two LiveCharts cartesian charts side by side: Units compared (test chosen from a combo, with a colour key) and Results within limits by unit. Footer: Close. Esc runs `CloseCommand`.

| Region / control | Bound to | Purpose |
|---|---|---|
| Modality combo, Latest checkbox | `HasUnits`, `ModalityOptions`, `SelectedModality`, `ShowLatest` | Filter the summary |
| Empty / no-results text | `HasNoUnits`, `ShowNoResults` | Empty states |
| Tiles | `Tiles` (`StatTile`: `Label`, `Value`, `Caption`) | Headline numbers |
| Table | `HasResults`, `TableSource` | Average by test and unit |
| Units compared chart | `ChartTests` (`TestAverage.DisplayName`), `SelectedChartTest`, `TestSeries`, `TestXAxes`, `TestYAxes`, `TestKey` (`ChartKey`: `Brush`, `Name`) | Compare units on one test |
| Pass rate chart | `PassRateSeries`, `PassRateXAxes`, `PassRateYAxes` | Within-limits rate per unit |
| `DialogFooter` | `CloseCommand` | Close |

### SiteSummaryView.axaml.cs

`Views/SiteSummaryView.axaml.cs` · 11 lines

Empty code-behind.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SiteSummaryView()` | - | - | InitializeComponent only |

### SiteVisitView.axaml

`Views/SiteVisitView.axaml` · 91 lines

Dialog (DataContext `SiteVisitViewModel`) showing today's site visit plan. Header title with the day text. Scrolling body: a summary hint (which also carries the "nothing due" sentence), one row per due unit (unit label, detail, state text, "Due ..." date, a Test button that starts that unit's test) and a "COMPLETED TODAY" list. Under the scroller: an optional message and Export Plan (CSV) and Visit Report (PDF) buttons, each passing itself as command parameter. Footer: Close. Esc runs `CloseCommand`.

| Region / control | Bound to | Purpose |
|---|---|---|
| Summary / empty hint | `Summary`, `HasNoItems` | Counts and empty message |
| Item rows | `Items` (`VisitItem.Due.UnitLabel`, `Detail`, `StateText`, `NextDueDisplay`), parent `StartTestCommand` | Units due |
| Completed list | `HasDoneToday`, `DoneToday` | Tests done today |
| Export buttons, message | `ExportPlanCommand`, `ExportVisitReportCommand`, `HasMessage`, `Message` | Exports |
| `DialogFooter` | `CloseCommand` | Close |

### SiteVisitView.axaml.cs

`Views/SiteVisitView.axaml.cs` · 11 lines

Empty code-behind.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SiteVisitView()` | - | - | InitializeComponent only |

### SuiteViewerView.axaml

`Views/SuiteViewerView.axaml` · 166 lines

Read-only dialog (DataContext `SuiteViewerViewModel`) that shows the test suite a unit gets for the signed-in user. Esc runs `CloseCommand`. Header with title and subtitle (no required legend). Scrolling body: assignment text, an optional notice and a count line; whole-suite equipment line, constants line and general notes; then for each section (`SuiteViewerSection`) a heading and one panel per test (`SuiteViewerTest`) with number, name, id, kind and layer text, reference, an INPUTS list, the input pages (`InputPageEntryView` per `InputPageViewModel`), a CALCULATION block with a typeset `MathBlock` and result unit, limits and criteria lines, purpose, equipment, a STEPS list (number, text, a step image that opens full size on tap, loading/missing text, caption), NOTES and "FOR THIS UNIT" notes. A second DialogHost (`InnerDialog`) layers the document viewer over the dialog. Footer: Close.

| Region / control | Bound to | Purpose |
|---|---|---|
| `DialogHeader` | `Title`, `SubtitleText`, `CloseCommand` | Title |
| Intro texts | `AssignmentText`, `HasNotice`, `NoticeText`, `CountText` | Who the suite is for and how many tests |
| Suite-wide | `HasEquipment`, `EquipmentLine`, `HasConstants`, `ConstantsLine`, `HasGeneralNotes`, `GeneralNotes` | Needs and notes of the whole suite |
| Sections / tests | `Sections` (`Heading`, `Tests`), `SuiteViewerTest` members (`Number`, `Name`, `IdText`, `KindText`, `LayerText`, `Reference`, `Inputs`, `Pages`, `Formula`, `FormulaSymbols`, `ResultUnitText`, `LimitsLine`, `CriteriaText`, `Purpose`, `EquipmentLine`, `Steps`, `Notes`, `UnitNotes` and their `Has*` flags) | Read-only test descriptions |
| Step image | `WalkthroughStepDisplay` (`Number`, `Text`, `IsImageLoading`, `IsImageMissing`, `Image`, `HasBitmap`, `Caption`); `Tapped="OnStepImageTapped"` | Step picture, full size on click |
| `InnerDialog` host | `InnerDialog` | Document viewer over the dialog |
| `DialogFooter` | `CloseCommand` | Close |

### SuiteViewerView.axaml.cs

`Views/SuiteViewerView.axaml.cs` · 40 lines

Code-behind of the View Suite dialog. Ties the step-image lifetime to the visual tree and opens a tapped image.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SuiteViewerView()` | - | - | InitializeComponent only |
| `OnAttachedToVisualTree` | `e` (VisualTreeAttachmentEventArgs) | void | Calls `SuiteViewerViewModel.EnsureImagesLoading()` (starts the one-time background read of step images) |
| `OnDetachedFromVisualTree` | `e` | void | Calls `SuiteViewerViewModel.ReleaseImages()` (cancels a running load and releases loaded bitmaps) |
| `OnStepImageTapped` | `sender`, `e` (TappedEventArgs) | void | If the sender's DataContext is a `WalkthroughStepDisplay`, runs its `OpenImageCommand` and marks the event handled |

### TaskEditorView.axaml

`Views/TaskEditorView.axaml` · 196 lines

Modal editor (DataContext `TaskEditorViewModel`) for a task (a card on a board and optionally an entry on the Schedule). Save/Cancel dialog keys. Scrolling form: Task name (locked with a hint when `IsNameLocked`), Description, a read-only hint when the user cannot save, a Board and column combo, a "When" box (On the Schedule checkbox, All day checkbox, no-date hint, Starts and Ends `DateField`s with time combos shown when `ShowTimes`), Assigned to combo with error and hint, a Linked to group (Site, Unit, Follow-up of that unit enabled once a unit is chosen), Notes, an Images block (Add images button receiving the TopLevel as parameter, a thumbnail wrap panel with remove buttons), a History list from the audit trail and a Delete Task button (administrators). Footer: error message, Cancel and a primary Save (text, icon and enabled state from the view model).

| Region / control | Bound to | Purpose |
|---|---|---|
| Name / Description | `Name`, `IsNameLocked`, `NameError`, `NameLockedHint` (`NameLockedHint` control), `Description` | Task text |
| `ReadOnlyHint` | `ReadOnlyHint`, `CanSave` | Explains why saving is off |
| `ColumnBox` | `ColumnChoices`, `SelectedColumn`, `HasColumnChoices` | Board column; the card moves on save |
| When box (`HasDateBox`) | `HasDate`, `IsAllDay`, `StartDate`, `EndDate`, `ShowTimes`, `TimeOptions`, `StartTimeOption`, `EndTimeOption` | Schedule date and times |
| Assignee | `Users` (`User.DisplayName`), `AssignedUser`, `CanChangeAssignee`, `AssignedUserError`, `AssigneeHint` | Who does the task |
| Linked to (`SiteBox`, `UnitBox`, `FollowUpBox`) | `SiteChoices`, `SelectedSite`, `UnitChoices`, `SelectedUnit`, `FollowUpChoices`, `SelectedFollowUp` | Site, unit and follow-up links |
| Notes | `Notes` | Free text |
| Images | `AddImageCommand` (parameter `$parent[TopLevel]`), `HasAttachments`, `Attachments` (`TaskAttachment.Thumbnail`, `FileName`), `RemoveAttachmentCommand` | Image attachments |
| `HistoryList` | `HasHistory`, `History` | Audit trail lines |
| `DeleteTaskButton` | `CanDelete`, `RequestDeleteCommand` | Delete with confirmation |
| `DialogFooter` | `ErrorMessage`, `CancelCommand`, `SaveText`, `SaveIcon`, `SaveCommand`, `CanSave` | Save and Cancel |

### TaskEditorView.axaml.cs

`Views/TaskEditorView.axaml.cs` · 12 lines

Empty code-behind (has an unused `Avalonia.Markup.Xaml` using).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TaskEditorView()` | - | - | InitializeComponent only |

### TestEntryCard.axaml

`Views/TestEntryCard.axaml` · 267 lines

The card for one test in the testing dialog (DataContext `TestEntryViewModel`); the test designer's live preview draws the same control. Style `TextBlock.Number`. Above the card, optional for-each and section headers. The card row is a five-column grid whose columns Reading, Limit, Result and Actions use `SharedSizeGroup`s (TestReading, TestLimit, TestResult, TestActions) so widths align across cards when a parent grid sets `IsSharedSizeScope`: number and name with an image-series chip and criteria; the single reading box or checklist combo; limit, previous and reference text; the result text with a Pass/Fail/Recorded/Pending status chip; actions (Walkthrough, Add Note, Not performed checkbox). Below: a per-input line list for tests with several readings (label, target box, value or checklist, unit, and a wrap panel of reading boxes for multi-reading inputs; its own shared-size scope), a detail line, a sharp-change warning callout, a "not performed because" callout, the input pages (each built after the dialog is drawn through `DeferredContentControl` showing an `InputPageEntryView`), links to shared pages entered on other cards (Go To), an expander of marked shared pages, a callout listing recorded values the pages do not use, an applies notice and a notes box.

| Region / control | Bound to | Purpose |
|---|---|---|
| Headers | `HasForEachHeader`, `ForEachHeader`, `ShowSectionHeader`, `SectionHeader` | Group labels above the card |
| `CardRow` | grid | Shared-width columns |
| Name column | `Number`, `Name`, `HasImages`, `ImageChipText`, `OpenImagesCommand`, `Criteria` | Identity and images |
| `RowReading` | `IsSingleRow`, `Inputs` (`TestInputViewModel`: `LabelWithUnit`, `IsSingleNumeric`, `ValuePlaceholder`, `Value`, `IsReadOnly`, `IsInvalid`, `IsChecklist`, `Choices`, `CanEdit`) | Single reading entry |
| `RowLimits` | `HasLimits`, `LimitText`, `HasPrevious`, `PreviousShortText`, `HasReference`, `Reference` | Limit, previous, source |
| `RowResult` | `ResultText`, `IsPass`, `IsFail`, `IsRecorded`, `IsPending`, `Status` | Live result and status |
| `RowActions` | `ShowWalkthroughCommand`, `ShowAddNote`, `AddNoteCommand`, `CanEdit`, `NotPerformed` | Row actions |
| `ReadingLines` | `HasReadingLines`, `Inputs` (`Label`, `HasTarget`, `Target`, `Unit`, `IsMultiReading`, `Readings` of `ReadingViewModel`) | One line per input |
| Callouts | `HasDetail`, `Detail`, `IsSharpChange`, `ChangeText`, `IsPropagatedNotPerformed`, `NotPerformedReason` | Explanations |
| Pages | `VisiblePages`, `SharedPagesElsewhere` (`SharedPageLink.Text`, `GoToCommand`), `HasSharedPagesElsewhere`, `ShowMarkedSharedPages`, `MarkedSharedPages`, `HasRecordedPageData`, `RecordedPageText` | Input pages |
| Notes | `AppliesNotice`, `ShowNotes`, `Notes`, `IsReadOnly` | Notes for the report |

### TestEntryCard.axaml.cs

`Views/TestEntryCard.axaml.cs` · 15 lines

Code-behind of the test card.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TestEntryCard()` | - | - | InitializeComponent only |

### TestEquipmentView.axaml

`Views/TestEquipmentView.axaml` · 174 lines

The Test Equipment page (DataContext `TestEquipmentViewModel`): meters, chambers, phantoms and check sources. A LoadErrorBanner then a two-column body (2*:*). Left panel: header with title and help tip (describing check-source activity, report printing, calibration expiry), a summary hint, a filter box, a Show retired checkbox, an Add Instrument button (when `CanEdit`) and Reload; a TreeDataGrid of instruments; empty states for "no equipment yet" and "no matches" (Clear Filter). List shortcuts: add, edit, delete, reload, open, focus filter. Right panel: header with the selected instrument heading, a labelled-value grid (Type, Make/model, Serial, Source/range, Calibrated, Calibration due, Status chip, Certificate, Calibrated by), notes, and a footer with Edit, Retire/Return to Use and Delete. Dialog and toast hosts overlay.

| Region / control | Bound to | Purpose |
|---|---|---|
| `InstrumentFilter` | `FilterText`, `IsFiltering` | Filter instruments |
| Header controls | `Summary`, `ShowRetired`, `CanEdit`, `AddCommand`, `RefreshCommand` | Counts, retired toggle, add, reload |
| TreeDataGrid | `Source` | Instrument list |
| Empty states | `HasNoItems`, `NoMatches`, `Loading.HasError`, `ClearFilterCommand` | Nothing yet / no match |
| Detail grid | `SelectedHeading`, `HasSelected`, `SelectedType`, `Selected.*` (`MakeModel`, `SerialNumber`, `InventoryDetail`, `CalibrationDateDisplay`, `CalibrationDueDisplay`, `CertificateNumber`, `CalibratedBy`, `Notes`), `SelectedStatusChip` | Selected instrument |
| Footer | `EditCommand`, `ToggleRetiredCommand`, `RetireText`, `DeleteCommand` | Edit, retire, delete |
| Hosts | `Dialog`, `Toast` | Dialogs and toasts |

### TestEquipmentView.axaml.cs

`Views/TestEquipmentView.axaml.cs` · 11 lines

Empty code-behind.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TestEquipmentView()` | - | - | InitializeComponent only |

### TestSessionEditorView.axaml

`Views/TestSessionEditorView.axaml` · 679 lines

The testing dialog (DataContext `TestSessionEditorViewModel`): enter, review, save, complete and amend a test session of a unit. Ctrl+S runs `SaveDraftCommand`, Esc runs `CancelCommand`, Ctrl+Enter runs `CompleteCommand`; plain Enter moves to the next reading (code-behind) and never completes or saves. The card (`EditorCard`) is sized to the window by code-behind. Layout (own border, not a ShadUI card, so the tab body can be a fixed height): header with title, protocol line and a protocol-problem warning; a row with Test date, Test type and Physicist; a notices block (start notice, suite notices callout, retest text, carried results, signed text, previous text, info message); a TabControl bound to `SelectedTabIndex` with tabs Tests, Walkthrough, Summary, Test equipment and Images; a footer. Tests tab: group chips (`GroupTabs`, each with done/failed icon and progress), a jump-to-test combo, a Data menu (copy previous readings, import meter file, export input pages, plus three Add image series items added in code-behind), then a scroll viewer with page conflicts, the `TestsList` of `TestEntryCard`s (shared-size scope) and archived page data. Walkthrough tab: protocol description, equipment, notes and a `WalkthroughEntryView` per step. Summary tab: five count cards (Passed, Failed, Recorded, Still to do, Not performed), a table of all tests with result, previous, limits and status chip, and session notes. Test equipment tab: instruments with checkbox and calibration status chip. Images tab: an Add image series menu button, linked series (Open, Unlink) and key images (Show in report). Footer: amendment-reason box for signed tests, then overall result chip and progress text, progress bar, key hints, Export PDF, the `DialogFooter` (validation message, Close), Save Draft and the one primary Complete button. An inner DialogHost shows Add image series dialogs.

| Region / control | Bound to | Purpose |
|---|---|---|
| `EditorCard` | sized by `FitToWindow` | Dialog surface |
| Header | `Title`, `Subtitle`, `ProtocolText`, `ProtocolFile`, `HasProtocolProblem`, `ProtocolProblem`, `CancelCommand` | Title, protocol and problems |
| Details row | `TestDate`, `IsReadOnly`, `TestTypes`, `TestType`, `CanEdit`, `Physicist` | Session header fields |
| Notices | `HasStartNotice`, `StartNotice`, `HasSuiteNotices`, `SuiteNotices`, `IsRetest`, `RetestText`, `HasCarriedResults`, `CarriedResults`, `IsSigned`, `SignedText`, `HasPrevious`, `PreviousText`, `HasInfoMessage`, `InfoMessage` | Context messages |
| `GroupBand`, `GroupTabs` | `HasGroupTabs`, `TestGroups` (`TestGroupViewModel`: `IsSelected`, `SelectCommand`, `ProgressText`, `HasFail`, `IsDone`, `Name`) | Test groups |
| `JumpToTest` | `VisibleTests`, `JumpTarget`, `GroupJumpPlaceholder` | Scroll to a test |
| `DataMenuButton` | `CanEdit`, `HasInputPages`, `CanFillFromPrevious`, `FillFromPreviousCommand`, `ImportMeterFileCommand` (`ImportMeterFileItem`), `ExportInputPagesCommand`, `CanLinkImages` (`ImageSeriesSeparator`) | Data actions |
| `TestsScroll`, `TestsList` | `PageConflicts`, `HasPageConflicts`, `VisibleTests`, `ArchivedPageData` | Test cards and conflicts |
| Walkthrough tab (`WalkthroughScroll`, `WalkthroughList`) | `ProtocolDescription`, `HasEquipment`, `Equipment`, `HasGeneralNotes`, `GeneralNotes`, `Walkthrough` | Protocol walkthrough |
| Summary tab | `Summary.PassCount`, `Summary.FailCount`, `Summary.RecordedCount`, `Summary.IncompleteCount`, `Summary.NotPerformedCount`, `Tests`, `SessionNotes` | Counts and result table |
| Test equipment tab | `SessionEquipment.InstrumentsSummary`, `SessionEquipment.HasInstruments`, `SessionEquipment.Instruments` (`InstrumentChoiceViewModel`) | Tick instruments used |
| Images tab (`AddImageSeriesButton`) | `CanLinkImages`, `NeedsAmendmentReason`, `HasLinkedSeries`, `LinkedSeries`, `OpenSeriesCommand`, `UnlinkCommand`, `HasKeyImages`, `KeyImages` (`KeyImageRow`) | Linked image series |
| Footer (`FooterRow`, `SessionResult`, `SessionProgress`, `KeyHints`, `Footer`, `CompleteButton`) | `NeedsAmendmentReason`, `AmendmentReason`, `Summary.OverallIsPass/IsFail/IsIncomplete`, `Summary.OverallResult`, `Summary.ProgressText`, `Summary.TotalCount`, `Summary.DoneCount`, `ShowSessionActions`, `ExportPdfCommand`, `ValidationMessage`, `ShowSaveDraft`, `SaveDraftCommand`, `ShowComplete`, `CompleteCommand`, `CompleteText` | Result, progress and actions |
| `InnerDialog` host | `InnerDialog` | Image series dialogs |

### TestSessionEditorView.axaml.cs

`Views/TestSessionEditorView.axaml.cs` · 279 lines

Code-behind of the testing dialog and the internal static class `ImageSeriesMenu`. The view supplies the folder picker and the "files already exist" chooser to the view model, wires keyboard entry (Enter to the next reading), keeps the card sized to the dialog area, asks about unsaved changes when the window's close button is used, scrolls to requested entries and builds the shared Add image series menu items.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TestSessionEditorView()` | - | - | Initializes; tunnel KeyDown handler on `TestsList`; anchors the Import meter file item; adds the three image-series items to the Data menu and to the Images tab button flyout; binds them |
| `_imageSeriesItems`, `_viewModel`, `_window`, `_area` | - | - | Fields: the built menu items, current VM, owning window, area (dialog host or top level) |
| `BindImageSeriesItems` | - | void | Calls `ImageSeriesMenu.Bind` for every built item with the current VM |
| `OnViewModelPropertyChanged` | `sender`, `e` (PropertyChangedEventArgs) | void | Re-binds the items when the name is null or `CanLinkImages`, `CanEdit`, `IsReadOnly` or `IsTrial` changes |
| `AnchorDataMenu` | - | void | Sets the Data button as `CommandParameter` of the "ImportMeterFileItem" menu item, so the file picker has a stable anchor outside the closing popup |
| `OnDataContextChanged` | `e` (EventArgs) | void | Detaches from the old VM (`ScrollRequested`, `PropertyChanged`), stores the new VM, re-binds image items, subscribes to the new VM and sets its `FolderPicker` and `ExistingFilesChooser` |
| `PickExportFolder` | - | `Task<string?>` | `PageViewHelpers.OpenFolderAsync`: single-folder picker "Choose a folder for the CSV files"; its local path or null |
| `ChooseExistingFiles` | `existingNames` (IReadOnlyList<string>) - names that already exist | `Task<ExistingFileChoice>` | Registers `ExistingFilesView`/`ExistingFilesViewModel` on the inner dialog (ignoring "already registered"), shows the prompt dismissibly and completes with Replace All, Keep Both or Cancel (dismissal gives Cancel); Cancel without a VM |
| `OnAttachedToVisualTree` | `e` | void | Finds the window and hooks `Closing`; finds the dialog host (or top level) as `_area`, hooks its property changes and fits; posts a background action focusing the first empty reading when editable |
| `OnDetachedFromVisualTree` | `e` | void | Unhooks window closing and area property changes |
| `OnAreaPropertyChanged` | `sender`, `e` (AvaloniaPropertyChangedEventArgs) | void | Calls `FitToWindow` when `Bounds` or `TopLevel.ClientSize` changes |
| `FitToWindow` | - | void | Sets `EditorCard` width and height to the window's content size minus twice `EditorWindowMargin` (default 24) with minimums 640 and 480; over a page's dialog host it first stretches the host over the window (negative margin, ancestors unclipped), restored on the view model's `Closing`; nothing when the area has no size |
| `OnWindowClosing` | `sender`, `e` (WindowClosingEventArgs) | void | Ignores OS/application shutdown; with unsaved changes cancels the close and runs `vm.RequestClose(window.Close)` |
| `OnReadingKeyDown` | `sender`, `e` (KeyEventArgs) | void | On plain Enter in a control with class "Reading" (not inside an input page, not an open drop-down) marks handled and focuses the VM's `NextReading` of the current reading |
| `FindReading` (static) | `source` (Control) | `Control?` | Walks up the visual parents to the nearest control with class "Reading" |
| `Focus(ReadingViewModel)` | `reading` | void | Selects the reading's group (re-posts itself if the tab changed), finds the visible "Reading" control bound to the reading (or to its single input), focuses it, brings it into view and selects all text |
| `OnScrollRequested` | `tab` (int), `index` (int) | void | After two background dispatches scrolls the Walkthrough or Tests list to the entry |
| `ScrollTo` (static) | `viewer` (ScrollViewer), `list` (ItemsControl), `index` (int) | void | Sets the scroll offset so the entry's container is 4 px below the top |
| `ImageSeriesMenu` (internal static class) | - | - | Defines the three Add image series items once for two menus |
| `ImageSeriesMenu.Entries` | - | tuple array | Header, icon, from-library flag, command parameter ("files", "folder", null) and tooltip of the three items |
| `ImageSeriesMenu.AddTo` | `menu` (MenuFlyout) | `List<MenuItem>` | Creates hidden MenuItems with a Lucide icon (size bound to `IconSizeSm`), tooltip, parameter and a Tag marking the library item; appends them to the menu |
| `ImageSeriesMenu.Bind` | `item` (MenuItem), `vm` (TestSessionEditorViewModel?) | void | Sets the command (`AddFromUnitLibraryCommand` or `AddImageSeriesCommand`, none without a VM) and shows the item only when `vm.CanLinkImages` |

### TestSuitesView.axaml

`Views/TestSuitesView.axaml` · 104 lines

The Test Suites page (DataContext `TestSuitesViewModel`) with a Suites tab, a Releases tab and a Test Library tab. Optional breadcrumb bar (hidden on the suite list; each crumb with a `Target` or `PageTab` is a button running `NavigateToCrumbCommand`, the last is plain text); on the screens of the open draft the `SuiteToolbar` (`ShowsSuiteToolbar`) takes its place in the same row. The body is a 3*:2* grid: the page tab strip (`PageTabs`, `PageTab` two-way) in the left panel and, on the suite list, `SuitePreviewPane` on the right; on other screens the tabs span the full width (`TabsColumnSpan`, `ShowsPreview` toggles the `ScreenBody`/`Sections`/`Panel` classes). The Suites tab shows exactly one of eight screen panes by view-model flags: `SuiteListPane` and `VersionListPane` (both on `List`), `SuiteDraftPane` (`Draft`, the Tests and Outline screen), `ScopePane` (`Scope`), `PreviewScreen`, `ProblemsScreen`, `PublishSuiteView` (`Publishing`) and `InputPagesScreen` (`InputPages`). The Releases tab hosts `ReleasesPane` and the Test Library tab `LibraryPane`. A full-width `EditTestScreen` replaces the tabs while a test is edited. A ShadUI DialogHost (`DialogLayer`) overlays the page. Style `Grid.SuiteScreens.Inset` adds padding on non-list screens.

| Region / control | Bound to | Purpose |
|---|---|---|
| Breadcrumb bar | `ShowsBreadcrumbBar`, `Breadcrumbs` (`BreadcrumbItem`: `Text`, `Target`, `PageTab`), `NavigateToCrumbCommand` | Navigation trail |
| `SuiteToolbar` | `ShowsSuiteToolbar` | The toolbar over the screens of the open draft |
| `PageTabs` | `PageTab`, `IsEditTestScreen`, `TabsColumnSpan`, `ShowsPreview` | Suites / Releases / Test Library |
| Suites screens | `IsSuiteListScreen`, `IsVersionsScreen`, `IsOutlineScreen`, `IsScopeScreen`, `IsPreviewScreen`, `IsProblemsScreen`, `IsPublishScreen`, `IsInputPagesScreen`; DataContexts `List`, `Draft`, `Scope`, `Publishing`, `InputPages` | One screen at a time |
| `ReleasesPane` / `LibraryPane` | `Releases` / `Library` | Other tabs |
| `SuitePreviewPane` | `ShowsPreview` | Preview of the selected suite |
| `EditTestScreen` | `IsEditTestScreen` | Full-width test editor |
| `DialogLayer` | `Dialog` | Dialogs |

### TestSuitesView.axaml.cs

`Views/TestSuitesView.axaml.cs` · 97 lines

Code-behind of the Test Suites page. Supplies the file pickers for suite and release import/export, the shortcut handling of the test designer (active while the Suites tab shows a draft) and a focus request into the input page panel.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TestSuitesView()` | - | - | Initializes; tunnel KeyDown handler; on DataContextChanged sets `vm.List.PickSavePath/PickOpenPath`, `vm.Releases.PickSavePath/PickOpenPath` and subscribes `vm.FocusInputPagePanelRequested` (a new lambda every time, never removed) |
| `SuiteFile`, `ReleaseBundleFile` | - | `FilePickerFileType` | Picker filters: *.json/*.zip suite files, *.zip release bundles |
| `FocusInputPagePanel` | - | void | Focuses the first focusable, visible, enabled `InputElement` inside the visible `InputPagePanel` |
| `OnTunnelKeyDown` | `sender`, `e` (KeyEventArgs) | void; sets `e.Handled` | Ignored when handled, a dialog is open or the source is in a DialogHost (`DialogLayer.IsDialogActive`). A library test edit handles only Ctrl+S (`ActiveSaveCommand`). Otherwise needs an open draft and the Suites tab (or the Edit Test screen): `PageViewHelpers.HandleDesignerShortcut` (Ctrl+S save, Ctrl+P publish, Ctrl+Z/Ctrl+Y/Ctrl+Shift+Z whole-draft undo/redo, always handled), then Ctrl+N add test and Ctrl+D duplicate (on Outline or EditTest screens), Ctrl+Shift+I add input, F2 rename the test id unless the source is inside the OutlinePane |
| `PickSavePathAsync` | `suggestedName` (string) | `Task<string?>` | `PageViewHelpers.SaveFileAsync`: save picker "Export suite version" (json) |
| `PickBundleSavePathAsync` | `suggestedName` | `Task<string?>` | Save picker "Export release" (zip) |
| `PickBundleOpenPathAsync` | - | `Task<string?>` | Open picker "Import release" (zip, single file) |
| `PickOpenPathAsync` | - | `Task<string?>` | Open picker "Import suite version" (json/zip, single file) |

### UnlockDatabaseView.axaml

`Views/UnlockDatabaseView.axaml` · 66 lines

The Unlock Database page (x:DataType `UnlockDatabaseViewModel`), laid out like the sign-in screen: a centred 480 px card with the logo, title and description, a recovery key box and a hint. Return unlocks, Escape exits.

| Region / control | Bound to | Purpose |
|---|---|---|
| Logo images | `IsDarkTheme` resource; `LogoOnDark` | Theme-appropriate logo |
| Card header | `Title`, `Description` | Page text |
| Recovery key box (`RecoveryKeyBox`), error text, hint | `RecoveryKeyText`, `ValidationMessage` | The key (55 characters in groups of five) |
| Buttons | `MainViewModel.ExitCommand`, `UnlockCommand` | Exit, Unlock |

### UnlockDatabaseView.axaml.cs

`Views/UnlockDatabaseView.axaml.cs` · 11 lines

Code-behind for UnlockDatabaseView: only `InitializeComponent()`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `UnlockDatabaseView` (class) | - | - | UserControl |
| `UnlockDatabaseView()` | - | - | Calls `InitializeComponent()` |

### UnitComparisonPanel.axaml

`Views/UnitComparisonPanel.axaml` · 150 lines

Panel (DataContext `UnitTestingViewModel`) comparing the selected unit's average results with every unit of the same make and model at every site. Empty states: no unit selected, and "Nothing to compare yet" with a message and an optional New Test button (visible when `CanEdit` and `ComparisonNeedsTests`, enabled by `CanAddTest`). When a comparison exists a scroll view shows a summary line, four stat tiles, a table (Test, Limits, This unit, Model avg, Model SD, Difference with an "Unusual for this model" badge, Unit in limits, Model in limits), a LiveCharts column chart "Difference from the model average" (in SD, beyond plus or minus 2 SD is unusual) and a "By year" chart for one test chosen in a combo with a colour key.

| Region / control | Bound to | Purpose |
|---|---|---|
| Empty states | `ShowNoUnit`, `ShowComparisonMessage`, `ComparisonMessage`, `CanEdit`, `ComparisonNeedsTests`, `CanAddTest`, `NewTestTip`, `NewTestCommand` | Nothing selected or nothing to compare |
| Content scroller | `HasComparison`, `ComparisonSummary` | Comparison content |
| Tiles | `ComparisonTiles` (`StatTile`) | Headline numbers |
| Table | `ComparisonRows` (`ComparisonRow`: `DisplayName`, `LimitText`, `UnitMean`, `FleetMean`, `FleetSd`, `DifferenceText`, `IsUnusual`, `UnitPassRate`, `FleetPassRate`) | Unit versus model averages |
| Deviation chart | `DeviationSeries`, `DeviationXAxes`, `DeviationYAxes` | Standard deviations from the model average |
| By-year chart | `SelectedComparison`, `TrendSeries`, `TrendXAxes`, `TrendYAxes`, `TrendKey` (`ChartKey`) | One test across years |

### UnitComparisonPanel.axaml.cs

`Views/UnitComparisonPanel.axaml.cs` · 11 lines

Empty code-behind.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `UnitComparisonPanel()` | - | - | InitializeComponent only |

### UnitComponentEditorView.axaml

`Views/UnitComponentEditorView.axaml` · 59 lines

Modal editor (DataContext `UnitComponentEditorViewModel`) for a component of a unit (an entry from the reference catalogue). Save/Cancel dialog keys. DETAILS group: catalogue entry combo (labelled and placeholdered by the VM, enabled only when `IsNew`, with inline error), Serial number, Label, Notes. Footer: validation message, Cancel and a primary button (`SaveText`, check icon).

| Region / control | Bound to | Purpose |
|---|---|---|
| Catalogue combo | `ComponentPlaceholder`, `ComponentLabel`, `Options` (`ReferenceComponent.DisplayName`), `SelectedComponent`, `IsNew`, `ComponentError` | Choose the catalogue entry (fixed once saved) |
| Fields | `SerialNumber`, `Label`, `Notes` | Component details |
| `DialogFooter` | `ValidationMessage`, `SaveText`, `SaveCommand`, `CancelCommand` | Save and Cancel |

### UnitComponentEditorView.axaml.cs

`Views/UnitComponentEditorView.axaml.cs` · 11 lines

Empty code-behind.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `UnitComponentEditorView()` | - | - | InitializeComponent only |

### UnitEditorView.axaml

`Views/UnitEditorView.axaml` · 162 lines

Modal editor (DataContext `UnitEditorViewModel`) for a unit (a piece of imaging equipment). Header with title and description; the site name line; left a two-column form: Modality, Manufacturer, Model (cascading combos enabled by `HasMakes`), Serial Number (required, with errors), a reference-hint callout, Model Number, Local ID, Department, Room, Primary Physicist, a Test interval combo with a custom-months box and error, Manufacture Date, Notes; right a unit photo picker button (`LoadImageCommand`, passing itself). Footer: validation message, Cancel and Save (text and icon from the VM).

| Region / control | Bound to | Purpose |
|---|---|---|
| Header | `DialogTitle`, `Description`, `SiteDisplayName` | Context |
| Modality / Manufacturer / Model | `ModalityOptions`, `Modality`, `ModalityError`, `HasMakes`, `MakeOptions`, `Make`, `MakeError`, `ModelOptions`, `Model`, `ModelError` | Catalogue-driven identity |
| Serial and other fields | `SerialNumber`, `SerialNumberError`, `ModelNumber`, `LocalID`, `Department`, `Room`, `Owner`, `Notes` | Unit details |
| Reference hint | `ShowReferenceHint`, `ReferenceHint` | Callout about matching reference model |
| Test interval | `IntervalOptions`, `SelectedInterval`, `IsCustomInterval`, `CustomIntervalMonths`, `CustomIntervalError` | Due interval |
| Manufacture date | `ManufactureDate` | Date field |
| Photo | `LoadImageCommand`, `Photo`, `HasPhoto` | Choose or replace photo |
| `DialogFooter` | `ValidationMessage`, `SaveText`, `SaveIcon`, `SaveCommand`, `CancelCommand` | Save and Cancel |

### UnitEditorView.axaml.cs

`Views/UnitEditorView.axaml.cs` · 11 lines

Empty code-behind.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `UnitEditorView()` | - | - | InitializeComponent only |

### UnitImagesPanel.axaml

`Views/UnitImagesPanel.axaml` · 164 lines

The Images tab of a unit (DataContext `UnitImagesViewModel`). A shared resource `AddSeriesMenu` (MenuFlyout with "from DICOM files or a ZIP" and "from a folder", both running `AddImageSeriesCommand` with parameters "files"/"folder"). Layout: a wrap-panel toolbar when a unit is selected (Add image series with that menu as primary action when `CanEdit`, Open, Compare with baseline, Mark as baseline, Edit details, Download DICOM (ZIP), Delete); a series list (column header row and a ListBox of `ImageSeriesRow` with date, title, files-missing badge, kind, image count, size, session, baseline, group titles; double tap opens) beside a narrow BASELINE HISTORY column with details of the selected series; empty states for no unit and no series (with an Add button); a bottom line with storage text and an indeterminate busy bar.

| Region / control | Bound to | Purpose |
|---|---|---|
| `AddSeriesButton` | `CanEdit`, `Flyout=AddSeriesMenu` | Add series menu |
| Toolbar | `UnitSelected`, `HasSelected`, `OpenCommand`, `SelectedIsTestSeries`, `CompareWithBaselineCommand`, `MarkAsBaselineCommand`, `EditDetailsCommand`, `DownloadZipCommand`, `DeleteCommand` | Series actions |
| Series list | `HasSeries`, `Rows` (`ImageSeriesRow`), `Selected`; `DoubleTapped="OnRowDoubleTapped"` | Image series of the unit |
| Baseline history / details | `HasBaselineHistory`, `BaselineHistory`, `HasSelected`, `Selected.Series.Description`, `Selected.Series.Notes` | Baselines of the selected scan setting |
| Empty states | `!UnitSelected`, `ShowEmpty`, `EmptyText`, `CanEdit` | Nothing selected / no series |
| Status line | `StorageText`, `IsBusy` | Storage use and busy bar |

### UnitImagesPanel.axaml.cs

`Views/UnitImagesPanel.axaml.cs` · 18 lines

Code-behind of the unit Images tab.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `UnitImagesPanel()` | - | - | InitializeComponent only |
| `OnRowDoubleTapped` | `sender`, `e` (TappedEventArgs) | void | When the VM has a selected series, executes `OpenCommand` |

### UnitPerformancePanel.axaml

`Views/UnitPerformancePanel.axaml` · 158 lines

The unit's Performance tab (DataContext `UnitTestingViewModel`), results of completed tests only. Empty states for no unit selected and no completed tests (with a New Test button when editable). Otherwise a scroll viewer with: four stat tiles; a "Results over time" panel with a test combo, a LiveCharts line chart and a colour key; a per-test table (Test, Limits, Latest, Status, Average, Std dev, Tests, Within limits) built from a shared `TestRow` template with Pass/Fail/Recorded badges, plus a "No longer in suite" table; and a LiveCharts bar chart "Results within limits, by test".

| Region / control | Bound to | Purpose |
|---|---|---|
| Empty states | `ShowNoUnit`, `ShowNoPerformance`, `CanEdit`, `CanAddTest`, `NewTestTip`, `NewTestCommand` | Nothing to show. |
| Stat tiles | `PerformanceTiles` (`StatTile.Label`, `Value`, `Caption`) | Summary numbers. |
| History chart | `ChartTests`, `SelectedChartTest`, `HistorySeries`, `HistoryXAxes`, `HistoryYAxes`, `HistoryKey` | Result history of one test. |
| Per-test table | `InSuiteTests`, `NoLongerInSuiteTests`, `HasNoLongerInSuite` (`TestAverage` fields) | Statistics per test. |
| Pass-rate chart | `PassRateSeries`, `PassRateXAxes`, `PassRateYAxes` | Within-limits percentage per test. |

### UnitPerformancePanel.axaml.cs

`Views/UnitPerformancePanel.axaml.cs` · 11 lines

Code-behind with only the constructor.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `UnitPerformancePanel` (partial class : UserControl) | - | - | Constructor calls `InitializeComponent`. |

### UnitReportEditorView.axaml

`Views/UnitReportEditorView.axaml` · 71 lines

Dialog to add a report file to a unit (DataContext `UnitReportEditorViewModel`, add only). Card with header (title, subtitle, required legend), body and footer. Body: a FILE section (file name, "Choose File" button, error text) and a DETAILS section (Title, Type, Report date, Notes). Footer has "Add Report".

| Region / control | Bound to | Purpose |
|---|---|---|
| File row | `FileDisplay`, `BrowseFileCommand` (parameter is the button), `FileError` | Pick the file. |
| Title box | `Title`, `TitleError` | Required title. |
| Type combo | `ReportTypes`, `ReportType` | Report type. |
| `DateField` | `ReportDate` | Report date. |
| Notes box | `Notes` | Free text. |
| Footer | `ValidationMessage`, `SaveCommand`, `CancelCommand` | Add or cancel. |

### UnitReportEditorView.axaml.cs

`Views/UnitReportEditorView.axaml.cs` · 11 lines

Code-behind with only the constructor.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `UnitReportEditorView` (partial class : UserControl) | - | - | Constructor calls `InitializeComponent`. |

### UnitTestingPanel.axaml

`Views/UnitTestingPanel.axaml` · 144 lines

The unit's Test Results tab (DataContext `UnitTestingViewModel`). A toolbar when a unit is selected: (editable) New Test (primary) and Start from Last, divider, Open, Sign, a "..." menu (Retest failed tests, Mark report sent, Mark acknowledged, View report, Export PDF..., View suite, separator, Delete test...), the muted suite/release text and an Internal Copy check box; an optional notice line. Below, a `TreeDataGrid` of test sessions, an empty state for no unit, and an empty state for no tests with a New Test button.

| Region / control | Bound to | Purpose |
|---|---|---|
| New Test / Start from Last | `CanEdit`, `CanAddTest`, `NewTestTip`, `NewTestCommand`, `CanStartFromLast`, `StartFromLastTip`, `StartFromLastCommand` | Start tests. |
| Open / Sign | `HasSelectedSession`, `OpenTip`, `OpenText`, `OpenTestCommand`, `CanSign`, `SignCommand` | Open or sign the selected test. |
| `TestMoreButton` menu | `RetestCommand`, `MarkSentCommand`, `MarkAcknowledgedCommand`, `ViewReportCommand`, `ExportReportCommand` (parameter: the more button), `ViewSuiteCommand`, `DeleteSessionCommand` with their `Can...`/tip properties | Further actions on the selected test. |
| Assignment text | `AssignmentText` | Suite and release the test uses. |
| Internal Copy | `InternalCopy`, `CanChooseInternalCopy` | Include internal blocks in the report. |
| Notice | `HasNotice`, `NoticeText` | Info line. |
| Sessions `TreeDataGrid` | `SessionSource`; DoubleTapped `OnSessionDoubleTapped` | The test sessions. |
| Empty states | `ShowNoUnit`, `ShowNoSessions`, `NoSessionsText` | No unit or no tests. |

### UnitTestingPanel.axaml.cs

`Views/UnitTestingPanel.axaml.cs` · 20 lines

Code-behind that opens the selected test on double-click.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `UnitTestingPanel` (partial class : UserControl) | - | - | Constructor calls `InitializeComponent`. |
| `UnitTestingPanel.OnSessionDoubleTapped` | `sender`; `e` (TappedEventArgs) | void | If a session is selected and `OpenTestCommand` can execute, executes it. |

### UserEditorView.axaml

`Views/UserEditorView.axaml` · 116 lines

Dialog to add or edit a user (DataContext `UserEditorViewModel`). Card with header (title, subtitle, required legend), a scrolling body and a footer with Save. Sections: SIGN-IN (username, access level; for a new user password and confirm password with inline errors and a "make them choose a new password" tick), "Sites this client can view" (client accounts only: Select all / Clear and a two-column check list of sites with a hint), TEST SUITE RELEASE (administrators: pinned-release combo), and PERSON (first and last name, title, role, email, phone).

| Region / control | Bound to | Purpose |
|---|---|---|
| Username / Access level | `Username`, `AccessLevelOptions`, `AccessLevelName` | Sign-in identity and role. |
| Password boxes (only when `IsNew`) | `Password`, `PasswordError`, `ConfirmPassword`, `ConfirmPasswordError`, `RequirePasswordChange` | Initial password. |
| Client sites | `IsClient`, `HasSiteChoices`, `SelectAllSitesCommand`, `SelectNoSitesCommand`, `SiteChoices` (`SiteChoice.IsSelected`, `Name`, `Detail`), `SitesHint` | Which sites a client account can see. |
| Release pin | `CanPinRelease`, `ReleasePinOptions`, `ReleasePinName` | Pin the user to a suite release. |
| Person fields | `FirstName`, `LastName`, `UserTitle`, `Role`, `Email`, `Phone` | Contact details. |
| Footer | `ValidationMessage`, `SaveCommand`, `CancelCommand` | Save or cancel. |

### UserEditorView.axaml.cs

`Views/UserEditorView.axaml.cs` · 11 lines

Code-behind with only the constructor.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `UserEditorView` (partial class : UserControl) | - | - | Constructor calls `InitializeComponent`. |

### ViewerFileDrop.cs

`Views/ViewerFileDrop.cs` · 37 lines

Internal static helper that makes a control (the viewer page or the side panel window) accept files and folders dropped for import. A series drag (from the series list) is left to the pane under the pointer.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ViewerFileDrop` (internal static class) | - | - | Drop wiring. |
| `ViewerFileDrop.Attach` | `target` (Control); `viewModel` (Func<DicomViewerViewModel?>) - resolved at drop time | void | Allows drop on the target and registers the DragOver handler and an async Drop handler that awaits `OnDrop`. |
| `ViewerFileDrop.OnDragOver` | `sender`; `e` (DragEventArgs) | void | Returns for a series drag; otherwise sets the effect to Copy when the data carries files, else None. |
| `ViewerFileDrop.OnDrop` | `vm` (DicomViewerViewModel?); `e` | `Task` | Returns without handling if there is no view model, the data is a series drag or has no files; otherwise marks the event handled and awaits `vm.ImportDroppedAsync` with the local paths of the dropped items (items without a local path are dropped). |

### ViewerHeaderTab.axaml

`Views/ViewerHeaderTab.axaml` · 148 lines

The DICOM Viewer side panel's Header tab (page DataContext `DicomViewerViewModel`). Top: a filter box ("Filter by tag, name or value") with a tag count (tag list only). The middle shows either the header summary (sections of label/value rows with a "Check" warning badge, in a shared-size label column; empty state "No header to show") or the tag list (a `ListBox` of collapsible group headers and tag rows with a sequence expand button, monospace tag, name, value, and the selected row's full value on a second line; empty state). A pinned footer has "Copy summary", "Show all tags" and "Back to summary".

| Region / control | Bound to | Purpose |
|---|---|---|
| Filter box and count | `HeaderFilter`, `HeaderCountText`, `IsTagListShown` | Filter the tags. |
| `SummaryView` | `IsTagListShown` (negated), `HasHeaderSummary`, `HeaderSummary` (`HeaderSummarySection.Title`, `Rows`: `Label`, `Value`, `IsWarning`) | Header summary of the shown slice. |
| `TagList` / `TagRows` | `HeaderItems` (`HeaderGroupItem`: `Title`, `Count`, `IsExpanded`, toggled by `ToggleHeaderGroupCommand`; `HeaderTagItem`: `Row.Tag/Name/Value/Depth/IsSequence/IsUnnamed/IsBinary`, `IsExpanded`, `ToggleHeaderSequenceCommand`), `HasNoHeaderRows` | Tag list; selected row reveals the full value. |
| `CopySummaryButton` | Click `OnCopySummaryClick` | Copy the summary text. |
| `ShowAllTagsButton`, `BackToSummaryButton` | `ToggleAllTagsCommand`, `ShowAllTags` | Switch between summary and tag list. |

### ViewerHeaderTab.axaml.cs

`Views/ViewerHeaderTab.axaml.cs` · 41 lines

Code-behind for the Header tab.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ViewerHeaderTab` (partial class : UserControl) | - | - | The tab; constructor calls `InitializeComponent`. |
| `ViewerHeaderTab.DepthIndent` | - | `IValueConverter` - static, int to `Thickness` | Left margin of 12 px per nesting level, capped at four levels. |
| `ViewerHeaderTab.OnCopySummaryClick` | `sender`; `e` | void (async void) | Copies `HeaderSummaryText` to the top level's clipboard; swallows clipboard exceptions; then tells the view model through `NotifySummaryCopied(copied)`. |

### ViewerRibbonTabs.axaml

`Views/ViewerRibbonTabs.axaml` · 324 lines

The DICOM Viewer's ribbon (Home, Layout, Image tabs) used by the viewer and by the Simulation Ribbon workspace's View tab (DataContext `DicomViewerViewModel`). Each tab is one non-wrapping scrolling row of `RibbonGroup`s, hidden when the ribbon is minimised. Home: Tools (list of tool options), Window (preset dropdown with built-in and custom presets, Save-as-preset box and delete buttons; colour LUT dropdown; window width and level number boxes with nudge buttons; disabled with no series), View (Reset view, Cine play/stop), Series (series picker, hidden when hosted). Layout: Panes (1x1, 1x2, 2x2), Link (scrolling, window/level, zoom), Side panel (Expand/Restore width, Pop out/Dock back). Image: Display (Invert, Image text), This image (Key image, key-image badge, Set as baseline, Compare with baseline, Save series...), Export (PNG).

| Region / control | Bound to | Purpose |
|---|---|---|
| `Ribbon` TabControl | `SelectedRibbonTab`; Tapped `OnRibbonTapped` | Choose a tab; tapping restores a minimised ribbon. |
| `ToolList` | `ToolOptions`, `SelectedToolOption`; Tapped `OnToolTapped` | Choose the active tool. |
| `PresetButton` flyout | `BuiltInPresets`, `CustomPresets`, `HasBuiltInPresets`, `HasCustomPresets`, `HasNoPresets`, `NewPresetName`, `SavePresetCommand`, `PresetError`, `PresetButtonText`; row Click `OnPresetChosen`, delete Click `OnPresetDeleteClick` | Window/level presets. |
| LUT dropdown | `LutOptions`, `SelectedLut` | Colour look-up table. |
| Window / Level fields | `ActivePane.WindowWidthEditor`, `ActivePane.WindowLevelEditor`, `NudgeWindowCommand` (W-, W+, L-, L+) | Exact window and level. |
| View group | `ResetViewCommand`, `ToggleCineCommand`, `ActivePane.IsPlaying` | Reset and cine. |
| Series group | `controls:SeriesPicker`; visible when `!IsHosted` | Choose a series or slice. |
| Panes segment buttons | `SetLayoutCommand` (1, 2, 4), `IsLayout1/2/4` | Pane layout. |
| Link check boxes | `SyncSlices`, `SyncWindow`, `SyncZoom` | Link panes. |
| Side panel buttons | `ToggleExpandSidePanelCommand`, `PopOutSidePanelCommand`, `DockSidePanelCommand`, `IsSidePanelDocked/Expanded/PoppedOut`, `ShowsPopOut` | Side panel placement. |
| Display group | `ToggleInvertCommand`, `ShowImageText` | Display options. |
| This image group | `MarkAsKeyImageCommand`, `ActivePane.IsKeyImage`, `MarkAsBaselineCommand`, `CompareWithBaselineCommand`, `SaveToUnitCommand`, `CanEdit`, `ActivePane.HasSavedSeries`, `IsHosted` | Key image, baseline, save. |
| Export group | `ExportPngCommand` | Export PNG. |

### ViewerRibbonTabs.axaml.cs

`Views/ViewerRibbonTabs.axaml.cs` · 73 lines

Code-behind for the ribbon: raises a focus request after tool or preset picks and provides the name-scope sharing helper.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ViewerRibbonTabs` (partial class : UserControl) | - | - | The ribbon; constructor calls `InitializeComponent`. |
| `ViewerRibbonTabs.PaneFocusRequested` | - | event EventHandler | Raised after a tool or preset is chosen so the host focuses the active pane. |
| `ViewerRibbonTabs.OnRibbonTapped` | `sender`; `e` (TappedEventArgs) | void | If the ribbon is minimised and the tap came from a tab item, sets `IsRibbonMinimised` false. |
| `ViewerRibbonTabs.OnPresetChosen` | `sender`; `e` | void | Executes `ApplyPresetCommand` with the row's preset, hides the preset flyout and raises PaneFocusRequested. |
| `ViewerRibbonTabs.OnPresetDeleteClick` | `sender`; `e` | void | Executes `DeletePresetCommand` for the row's preset; the flyout stays open. |
| `ViewerRibbonTabs.OnToolTapped` | `sender`; `e` | void | Raises PaneFocusRequested. |
| `ViewerRibbonTabs.ShareNames` | `host` (Control) | void | Internal static. Builds a new `NameScope` holding every named control of the host and its logical descendants (first one wins on duplicates), completes it and sets it on the host, so `FindControl` on the viewer also finds ribbon names (Ribbon, ToolList, PresetButton). Called from `DicomViewerView` after `InitializeComponent`. |

### ViewerSeriesTab.axaml

`Views/ViewerSeriesTab.axaml` · 74 lines

The side panel's Series tab (DataContext `DicomViewerViewModel`): the import buttons control, an importing line with progress and Cancel, a `ListBox` of imported series (accent edge on the active pane's series, tooltip `Tip`, row template `ImportedSeriesRowTemplate`) with an empty state, an expander of skipped files (path, reason, Clear), and a hint line about double-click and dragging.

| Region / control | Bound to | Purpose |
|---|---|---|
| `controls:ViewerImportButtons` | page commands | Import. |
| Import progress | `IsImporting`, `ImportProgress`, `CancelImportCommand` | Progress and cancel. |
| `SeriesList` | `Series`, `SelectedSeries`; DoubleTapped `OnSeriesDoubleTapped` | Imported series; accent edge via `SeriesPicker.PairsEqual(item, ActiveSeriesItem)`. |
| Empty state | `HasNoSeries` | "No series imported". |
| Skipped expander | `HasSkipped`, `SkippedHeader`, `Skipped` (`SkippedFile.Path`, `Reason`), `ClearSkippedCommand` | Files that could not be read. |

### ViewerSeriesTab.axaml.cs

`Views/ViewerSeriesTab.axaml.cs` · 65 lines

Code-behind that starts a series drag from a list row after the pointer passes the drag threshold, and opens a series on double-click.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ViewerSeriesTab` (partial class : UserControl) | - | - | The tab; fields `_seriesPress`, `_seriesPressAt`, `_seriesPressItem` hold the pending press. |
| `ViewerSeriesTab` ctor | - | - | Initialises and registers tunnelled pressed/moved/released handlers (moved and released also for handled events) and PointerCaptureLost on `SeriesList`. |
| `ViewerSeriesTab.Vm` | - | `DicomViewerViewModel?` | DataContext cast. |
| `ViewerSeriesTab.OnSeriesPointerPressed` | `sender`; `e` | void | Clears any pending press; stores a left press on a series row (event, position, item) without handling it. |
| `ViewerSeriesTab.OnSeriesPointerMoved` | `sender`; `e` | void (async void) | After the pointer exceeds `DragThreshold`, clears the press and awaits `DragDrop.DoDragDropAsync` with a Copy `SeriesDrag` of the item. |
| `ViewerSeriesTab.OnSeriesPointerEnded` | `sender`; `e` | void | Clears the pending press. |
| `ViewerSeriesTab.ClearSeriesPress` | - | void | Resets the press fields. |
| `ViewerSeriesTab.OnSeriesDoubleTapped` | `sender`; `e` | void | Opens `SelectedSeries` in the active pane via `OpenInPane`. |

### ViewerSidePanelView.axaml

`Views/ViewerSidePanelView.axaml` · 81 lines

The DICOM Viewer's side panel: a strip `TabControl` with Series (hidden when hosted), Measurements, Header and Profile tabs; the selected index is kept on the view model (`SelectedSideTabIndex`). Measurements: a list of the active pane's annotations (editable label, delete button, value and detail text; empty state and hint). Header: `ViewerHeaderTab`. Profile: summary text and a LiveCharts line chart. Over the right end of the tab row: Expand/Restore width and Pop out/Dock back icon buttons.

| Region / control | Bound to | Purpose |
|---|---|---|
| `SideTabs` | `SelectedSideTabIndex` | Tab selection kept in the view model. |
| Series tab | `views:ViewerSeriesTab`; `IsHosted` | Series list and import. |
| Measurements list | `ActivePane.Annotations`, `ActivePane.Selected`, `DeleteAnnotationCommand`, `ActivePane.HasNoAnnotations` (`Annotation.Label`, `Kind`, `ValueText`, `DetailText`) | Edit and delete measurements. |
| Header tab | `views:ViewerHeaderTab` | DICOM header. |
| Profile tab | `ProfileSummary`, `ProfileSeries`, `ProfileXAxes`, `ProfileYAxes` | Line profile chart. |
| Placement buttons | `ToggleExpandSidePanelCommand`, `PopOutSidePanelCommand`, `DockSidePanelCommand`, `IsSidePanelDocked/Expanded/PoppedOut`, `ShowsPopOut` | Expand or pop out. |

### ViewerSidePanelView.axaml.cs

`Views/ViewerSidePanelView.axaml.cs` · 12 lines

Code-behind with only the constructor.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ViewerSidePanelView` (partial class : UserControl) | - | - | Constructor calls `InitializeComponent`. |

### ViewerSidePanelWindow.axaml

`Views/ViewerSidePanelWindow.axaml` · 22 lines

A `ShadUI.Window` (DataContext `DicomViewerViewModel`, title `SidePanelWindowTitle`, not shown in the taskbar, manual start position) that hosts the page's side panel: a `LayoutTransformControl` (`ScaleHost`, scaled like the main window) containing a panel border with a `ContentControl` (`PanelHost`) that holds the moved side panel.

| Region / control | Bound to | Purpose |
|---|---|---|
| `ScaleHost` | set by `UiScaleService.FollowScale` | UI scale of the window content. |
| `PanelHost` | `SidePanel` property | The side panel control moved here. |

### ViewerSidePanelWindow.axaml.cs

`Views/ViewerSidePanelWindow.axaml.cs` · 107 lines

Code-behind for the pop-out window. It shares the page's view model, never disposes it, scales with the UI scale, caps its minimum size to the screen and accepts file drops.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ViewerSidePanelWindow` (partial class : ShadUI.Window) | - | - | Constants `InitialWidth` 720, `InitialHeight` 800, `MinContentWidth` 420, `MinContentHeight` 360 (at the 2560 x 1440 reference canvas). |
| `ViewerSidePanelWindow` ctor | - | - | Initialises; follows the UI scale (applying the minimum size each time), re-applies the minimum when opened, and attaches file drop import. |
| `ViewerSidePanelWindow.ApplyMinimumSize` | `scale` (double) | void | Finds the screen of the window (if visible) or its owner and sets `MinWidth`/`MinHeight` from `MinimumSize`. |
| `ViewerSidePanelWindow.MinimumSize` | `workingArea` (PixelSize?); `scaling` (double); `uiScale` (double) | `(double Width, double Height)` | 420 x 360 times the UI scale, capped to the working area (height minus 48 for the title bar); uncapped with no screen. Internal static. |
| `ViewerSidePanelWindow.SidePanel` | - | `Control?` | Get/set the content of `PanelHost`. |
| `ViewerSidePanelWindow.Show` | `owner` (Window); `vm` (DicomViewerViewModel); `panel` (Control) | `ViewerSidePanelWindow` | Static. Creates the window with the view model and panel, sizes it to 720 x 800 times the UI scale capped to the working area, positions it at the owner's right edge clamped to the working area, shows it over the owner and returns it. |
| `ViewerSidePanelWindow.ClampToWorkingArea` | `position` (PixelPoint); `size` (PixelSize); `workingArea` (PixelRect) | `PixelPoint` | Moves the position so the window lies inside the area; top-left stays inside when the window is larger. Internal static. |

### WalkthroughEntryView.axaml

`Views/WalkthroughEntryView.axaml` · 117 lines

One test's entry on the testing dialog's Testing Walkthrough tab (DataContext `WalkthroughEntryViewModel`): an optional section header; a panel with number, name and "Back to test" button; purpose; equipment; STEPS (numbered, each with text, loading/missing messages, a clickable picture and caption); notes; a callout of unit-specific notes; other manufacturers' notes; a calculation block (formula as `MathBlock`, result unit, limits); criteria and reference.

| Region / control | Bound to | Purpose |
|---|---|---|
| Section header | `IsFirstInSection`, `SectionHeader` | Group title. |
| Header row | `Number`, `Name`, `CanGoBack`, `BackToTestCommand` | Test title and return to the readings. |
| Purpose / equipment | `HasPurpose`, `Purpose`, `HasEquipment`, `EquipmentText` | Description. |
| Steps | `HasSteps`, `Steps` (`WalkthroughStepDisplay`: `Number`, `Text`, `HasText`, `IsImageLoading`, `IsImageMissing`, `Image`, `HasBitmap`, `HasCaption`, `Caption`); image Tapped `OnStepImageTapped` | Procedure with pictures. |
| Notes | `HasNotes`, `Notes`, `HasUnitNotes`, `UnitNotesHeader`, `UnitNotes`, `HasOtherNotes`, `OtherNotes` | Notes. |
| Calculation | `HasCalculation`, `CalculationFormula`, `CalculationSymbols`, `HasCalculationResultUnit`, `CalculationResultUnit`, `HasCalculationLimits`, `CalculationLimits` | Typeset formula. |
| Criteria / reference | `HasCriteria`, `CriteriaText`, `HasReference`, `Reference` | Pass criteria and source. |

### WalkthroughEntryView.axaml.cs

`Views/WalkthroughEntryView.axaml.cs` · 26 lines

Code-behind that opens a step picture full size.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `WalkthroughEntryView` (partial class : UserControl) | - | - | Constructor calls `InitializeComponent`. |
| `WalkthroughEntryView.OnStepImageTapped` | `sender`; `e` (TappedEventArgs) | void | Executes the step's `OpenImageCommand` (null parameter) and marks the tap handled. |

## Views/Boards

| File | Lines |
|---|---|
| [BoardEditorView.axaml](#boardeditorviewaxaml) | 94 |
| [BoardEditorView.axaml.cs](#boardeditorviewaxamlcs) | 11 |
| [BoardsView.axaml](#boardsviewaxaml) | 218 |
| [BoardsView.axaml.cs](#boardsviewaxamlcs) | 56 |

### BoardEditorView.axaml

`Views/Boards/BoardEditorView.axaml` · 94 lines

Dialog (administrators) for creating a board or editing its columns, DataContext `BoardEditorViewModel`. A card with a header (title and subtitle, close), a scrolling body and a footer (error message, Cancel, primary save button). Body: a row with board name and "Archive after (days)" boxes; a "Columns" list where each row has a name box, a type combo, a task-limit box and move up / move down / remove buttons (commands on the page view model, parameter is the row); an "Add column" button, a hint; and a callout listing the column-type help lines. Save/Cancel keys attach through `DialogKeys`.

| Region / control | Bound to | Purpose |
|---|---|---|
| `BoardNameBox` | `Name` | Board name (required). |
| `ArchiveDaysBox` | `ArchiveDaysText` | Days an approved task stays in a Done column before archiving. |
| `ColumnRows` ItemsControl | `Columns` (`BoardColumnRow`: `Name`, `Type`, `LimitText`) and `Types` | Column rows with name, type combo, limit. |
| Row buttons | `MoveColumnUpCommand`, `MoveColumnDownCommand`, `RemoveColumnCommand` | Reorder or remove a column. |
| Add column button | `AddColumnCommand` | Append a column. |
| Type help callout | `TypeHelp` | Explains the column types. |
| Footer | `ErrorMessage`, `SaveText`, `SaveIcon`, `SaveCommand`, `CancelCommand` | Save or cancel. |

### BoardEditorView.axaml.cs

`Views/Boards/BoardEditorView.axaml.cs` · 11 lines

Code-behind with only the constructor.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BoardEditorView` (partial class : UserControl) | - | - | Constructor calls `InitializeComponent`. |

### BoardsView.axaml

`Views/Boards/BoardsView.axaml` · 218 lines

The Boards page (DataContext `BoardsViewModel`). Row 0 a load-error banner; below it a screen body with: a tab strip (one tab per shared board, then My tasks, Unit pipeline, Archive) plus admin-only "Add Board..." and a Reload button; a tools row (summary and hint text, assignee combo for task boards, filter box, Edit Columns..., Close Board..., Add Task); a week strip panel for task tabs (week title, previous/next/this-week buttons, collapse toggle, seven drop-target day cells showing title, count and first task); then the board itself (`BoardView`), or the archive list (search box, cards with Open and admin Re-open buttons, empty state), or the "No units need work" empty state for an empty unit pipeline. Dialog and toast hosts overlay the page. Reload, Add and filter-box shortcuts attach through `ListShortcuts`.

| Region / control | Bound to | Purpose |
|---|---|---|
| `BoardTabs` TabControl | `Tabs`, `SelectedTab` | Choose the board/tab; content template is empty. |
| Add Board / Reload buttons | `AddBoardCommand` (admins), `ReloadCommand` | Create a shared board; reload. |
| Summary and hint | `Summary`, `BoardHint` | What the tab is. |
| `AssigneeFilter` | `Assignees`, `SelectedAssignee` | Show one person's tasks. |
| `BoardFilter` | `FilterText` | Filter tasks (Ctrl+F). |
| Edit Columns / Close Board / `AddTaskButton` | `EditColumnsCommand`, `CloseBoardCommand`, `AddTaskCommand` | Board actions. |
| Week strip header | `WeekTitle`, `PreviousWeekCommand`, `NextWeekCommand`, `ThisWeekCommand`, `WeekStripToggle` (`ToggleWeekStripCommand`), `UnscheduledText` | Week navigation. |
| `WeekStrip` ItemsControl (7-column UniformGrid) | `WeekDays` (`WeekDayCell`: `Title`, `CountText`, `FirstTask`, `IsToday`, `IsDropTarget`, `AccessibleName`) | Day cells that accept a dropped board card. |
| `BoardHost` (`BoardView`) | `Board` | The board columns. |
| Archive panel with `ArchiveSearchBox`, `ArchiveList`, `ArchiveCapNote` | `ArchiveSearch`, `ArchivedTasks`, `OpenArchivedTaskCommand`, `ReopenArchivedTaskCommand`, `IsAdmin`, `HasNoArchivedTasks`, `ArchiveCapped`, `ArchiveCapNote` | Archived tasks list; the header says "Showing the latest 500 tasks." only when the cap is hit. |
| Unit pipeline empty state | `HasNoCards`, `IsUnitPipeline`, `Loading.HasError` | "No units need work". |
| `DialogHost`, `ToastHost` | `Dialog`, `Toast` | Dialogs and toasts. |

### BoardsView.axaml.cs

`Views/Boards/BoardsView.axaml.cs` · 56 lines

Code-behind that handles only the week strip's drag and drop: a board card dragged out of the board and dropped on a day. The behaviour of the drop is `BoardsViewModel.DropOnDay`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BoardsView` (partial class : UserControl) | - | - | The page; constant `DayClass` = "BoardDay". |
| `BoardsView` ctor | - | - | Initialises and registers DragOver, DragLeave and Drop handlers on `WeekStrip`. |
| `BoardsView.Page` | - | `BoardsViewModel?` | DataContext cast. |
| `BoardsView.DayOf` | `source` (object?) | `WeekDayCell?` | Walks up from the event source to the Border with class `BoardDay` and returns its DataContext. |
| `BoardsView.ClearDayTargets` | - | void | Sets `IsDropTarget` false on every week day. |
| `BoardsView.OnDayDragOver` | `sender`; `e` (DragEventArgs) | void | Ignores non-card drags; marks the hovered day as the only drop target when `BoardsViewModel.CanDropOnDay(card)` allows; sets drag effect Move or None; handles the event. |
| `BoardsView.OnDayDragLeave` | `sender`; `e` | void | Clears all drop targets. |
| `BoardsView.OnDayDrop` | `sender`; `e` | void | Clears targets; for a card dropped on a day calls `page.DropOnDay(card, day)` and handles the event. |

## Views/Designer

| File | Lines |
|---|---|
| [EditTestScreen.axaml](#edittestscreenaxaml) | 71 |
| [EditTestScreen.axaml.cs](#edittestscreenaxamlcs) | 13 |
| [FindTestsPane.axaml](#findtestspaneaxaml) | 82 |
| [FindTestsPane.axaml.cs](#findtestspaneaxamlcs) | 13 |
| [FormulaDialogView.axaml](#formuladialogviewaxaml) | 67 |
| [FormulaDialogView.axaml.cs](#formuladialogviewaxamlcs) | 36 |
| [FormulaGraphCanvas.cs](#formulagraphcanvascs) | 229 |
| [InputPageDock.axaml](#inputpagedockaxaml) | 102 |
| [InputPageDock.axaml.cs](#inputpagedockaxamlcs) | 13 |
| [InputPagePanel.axaml](#inputpagepanelaxaml) | 57 |
| [InputPagePanel.axaml.cs](#inputpagepanelaxamlcs) | 6 |
| [InputPagesScreen.axaml](#inputpagesscreenaxaml) | 230 |
| [InputPagesScreen.axaml.cs](#inputpagesscreenaxamlcs) | 41 |
| [LeaveScreenView.axaml](#leavescreenviewaxaml) | 36 |
| [LeaveScreenView.axaml.cs](#leavescreenviewaxamlcs) | 13 |
| [LibraryPane.axaml](#librarypaneaxaml) | 105 |
| [LibraryPane.axaml.cs](#librarypaneaxamlcs) | 13 |
| [LivePreviewPane.axaml](#livepreviewpaneaxaml) | 160 |
| [LivePreviewPane.axaml.cs](#livepreviewpaneaxamlcs) | 54 |
| [NewTestPatternView.axaml](#newtestpatternviewaxaml) | 108 |
| [NewTestPatternView.axaml.cs](#newtestpatternviewaxamlcs) | 13 |
| [OutlinePane.axaml](#outlinepaneaxaml) | 82 |
| [OutlinePane.axaml.cs](#outlinepaneaxamlcs) | 523 |
| [PageEditorView.axaml](#pageeditorviewaxaml) | 425 |
| [PageEditorView.axaml.cs](#pageeditorviewaxamlcs) | 220 |
| [PreviewScreen.axaml](#previewscreenaxaml) | 72 |
| [PreviewScreen.axaml.cs](#previewscreenaxamlcs) | 13 |
| [ProblemsScreen.axaml](#problemsscreenaxaml) | 134 |
| [ProblemsScreen.axaml.cs](#problemsscreenaxamlcs) | 9 |
| [PublishSuiteView.axaml](#publishsuiteviewaxaml) | 200 |
| [PublishSuiteView.axaml.cs](#publishsuiteviewaxamlcs) | 13 |
| [ReleasesPane.axaml](#releasespaneaxaml) | 216 |
| [ReleasesPane.axaml.cs](#releasespaneaxamlcs) | 13 |
| [ScopePane.axaml](#scopepaneaxaml) | 212 |
| [ScopePane.axaml.cs](#scopepaneaxamlcs) | 31 |
| [SuiteDiffView.axaml](#suitediffviewaxaml) | 49 |
| [SuiteDiffView.axaml.cs](#suitediffviewaxamlcs) | 13 |
| [SuiteDraftPane.axaml](#suitedraftpaneaxaml) | 249 |
| [SuiteDraftPane.axaml.cs](#suitedraftpaneaxamlcs) | 57 |
| [SuiteListPane.axaml](#suitelistpaneaxaml) | 132 |
| [SuiteListPane.axaml.cs](#suitelistpaneaxamlcs) | 46 |
| [SuitePreviewPane.axaml](#suitepreviewpaneaxaml) | 96 |
| [SuitePreviewPane.axaml.cs](#suitepreviewpaneaxamlcs) | 13 |
| [SuiteSeedBanner.axaml](#suiteseedbanneraxaml) | 18 |
| [SuiteSeedBanner.axaml.cs](#suiteseedbanneraxamlcs) | 12 |
| [SuiteToolbar.axaml](#suitetoolbaraxaml) | 143 |
| [SuiteToolbar.axaml.cs](#suitetoolbaraxamlcs) | 13 |
| [TestCalculationPanel.axaml](#testcalculationpanelaxaml) | 162 |
| [TestCalculationPanel.axaml.cs](#testcalculationpanelaxamlcs) | 47 |
| [TestComparisonPane.axaml](#testcomparisonpaneaxaml) | 51 |
| [TestComparisonPane.axaml.cs](#testcomparisonpaneaxamlcs) | 13 |
| [TestEditorPane.axaml](#testeditorpaneaxaml) | 19 |
| [TestEditorPane.axaml.cs](#testeditorpaneaxamlcs) | 13 |
| [TestEditorScroll.axaml](#testeditorscrollaxaml) | 30 |
| [TestEditorScroll.axaml.cs](#testeditorscrollaxamlcs) | 32 |
| [TestIdentityPanel.axaml](#testidentitypanelaxaml) | 142 |
| [TestIdentityPanel.axaml.cs](#testidentitypanelaxamlcs) | 13 |
| [TestInputPanel.axaml](#testinputpanelaxaml) | 78 |
| [TestInputPanel.axaml.cs](#testinputpanelaxamlcs) | 13 |
| [TryDraftView.axaml](#trydraftviewaxaml) | 74 |
| [TryDraftView.axaml.cs](#trydraftviewaxamlcs) | 13 |
| [VersionListPane.axaml](#versionlistpaneaxaml) | 135 |
| [VersionListPane.axaml.cs](#versionlistpaneaxamlcs) | 16 |
| [WalkthroughEditorPane.axaml](#walkthrougheditorpaneaxaml) | 16 |
| [WalkthroughEditorPane.axaml.cs](#walkthrougheditorpaneaxamlcs) | 16 |
| [WalkthroughOverviewPanel.axaml](#walkthroughoverviewpanelaxaml) | 202 |
| [WalkthroughOverviewPanel.axaml.cs](#walkthroughoverviewpanelaxamlcs) | 13 |
| [WalkthroughPreviewPanel.axaml](#walkthroughpreviewpanelaxaml) | 52 |
| [WalkthroughPreviewPanel.axaml.cs](#walkthroughpreviewpanelaxamlcs) | 13 |
| [WalkthroughStepsPanel.axaml](#walkthroughstepspanelaxaml) | 178 |
| [WalkthroughStepsPanel.axaml.cs](#walkthroughstepspanelaxamlcs) | 391 |

### EditTestScreen.axaml

`Views/Designer/EditTestScreen.axaml` · 71 lines

The Edit Test screen, bound to `TestSuitesViewModel`. Two rows. Row 0 is a large `ScreenHeader`: on the left the way back (Back To Tests and Outline when `ShowSuiteLinks`, Back To Test Library when `IsLibraryEdit`), in the middle the test name (`ActiveEditor.Name`, trimmed with a tooltip) plus neutral badges for the editing layer (`EditingLayerName`) and the test's position in the suite (`Draft.SelectedTestPosition`), on the right Previous Test / Next Test icon buttons (suite tests only) and the one primary button Save Test. Row 1 is a `TabControl` (strip style) with three tabs, each a pane that takes its own DataContext: Definition (`TestEditorPane`, `ActiveEditor`), Walkthrough (`WalkthroughEditorPane`, `ActiveEditor.Walkthrough`) and Preview (`WalkthroughPreviewPanel`, `ActiveEditor`).

| Region / control | Bound to | Purpose |
|---|---|---|
| Back To Tests and Outline button | `BackToSuiteCommand`, `ShowSuiteLinks` | return to Tests and Outline when the open test belongs to a suite draft |
| Back To Test Library button | `BackToLibraryCommand`, `IsLibraryEdit` | return to the library when a library test is being edited |
| Title and badges | `ActiveEditor.Name`, `EditingLayerName`, `Draft.SelectedTestPosition` | which test, which override layer, which position |
| Previous / Next buttons | `PreviousTestCommand`, `NextTestCommand` | walk the suite's tests |
| Save Test button | `ActiveSaveCommand` | save the open test (suite or library flavour) |
| `EditTestTabs` | - | Definition, Walkthrough, Preview tabs |
| `WalkthroughEditor`, `WalkthroughPreviewHost` | `ActiveEditor.Walkthrough`, `ActiveEditor` | named hosts that other code uses to reach the walkthrough panes |

### EditTestScreen.axaml.cs

`Views/Designer/EditTestScreen.axaml.cs` · 13 lines

Code-behind of the Edit Test screen; only initialises the component.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `EditTestScreen` (class) | - | - | the screen's `UserControl` |
| `EditTestScreen()` | - | - | constructor; calls `InitializeComponent()` |

### FindTestsPane.axaml

`Views/Designer/FindTestsPane.axaml` · 82 lines

The Find Tests tab of the Tests and Outline screen, bound to `OutlineViewModel`. A bordered panel with three rows: a section header (title "All tests", a filter `TextBox` bound to `FindFilter`, and `FindCountText`), a column header (Test, Group, Kind, Problems) and a scroll area. The scroll area lists `FindRows` as zebra rows with shared-size columns: name over id, group, kind text, a warning badge with the problem count (or an em dash when none) and an Edit Test button that runs `TestSuitesViewModel.OpenTestCommand` (reached through the `TestSuitesView` ancestor) with the row's `Test`. An empty state (`HasNoFindRows`) says no tests were found.

| Region / control | Bound to | Purpose |
|---|---|---|
| `FilterBox` | `FindFilter` | text filter on name, id or group |
| count text | `FindCountText` | how many tests match |
| `FindList` | `FindRows` (`FindTestRow`) | one row per suite test |
| Problems badge / dash | `HasProblems`, `ProblemCount`, `HasNoProblems` | warning count per test |
| Edit Test button | ancestor `OpenTestCommand`, `Test` | open the test in the Edit Test screen |
| empty state | `HasNoFindRows` | message when the filter matches nothing |

### FindTestsPane.axaml.cs

`Views/Designer/FindTestsPane.axaml.cs` · 13 lines

Code-behind of the Find Tests pane; only initialises the component.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FindTestsPane` (class) | - | - | the pane's `UserControl` |
| `FindTestsPane()` | - | - | constructor; calls `InitializeComponent()` |

### FormulaDialogView.axaml

`Views/Designer/FormulaDialogView.axaml` · 67 lines

The Edit Formula dialog content, bound to `FormulaDialogViewModel`. A stretching `shadUi:Card` (minimum width and height from tokens) with a `DialogHeader` (title, close = Cancel) and a footer (`DialogFooter`, primary Apply). The body is a three-column grid: left, a `FormulaEditor` (text and completion context) over a "Problems" list of `FormulaError` (code and message); a `GridSplitter`; right, a scrolling formula reference made of `GuideSection` blocks (title plus selectable lines). `DialogKeys.SaveCommand`/`CancelCommand` attach Apply and Cancel to the dialog host's keys.

| Region / control | Bound to | Purpose |
|---|---|---|
| `FormulaBox` | `Text`, `Context` | the formula editor, focused on show |
| Problems list | `Errors` | formula errors with their codes |
| Guide list | `GuideSections` (`Title`, `Lines`) | formula language reference |
| Header close, footer Cancel | `CancelCommand` | close without applying |
| Footer Apply | `ApplyCommand` | apply the formula |

### FormulaDialogView.axaml.cs

`Views/Designer/FormulaDialogView.axaml.cs` · 36 lines

Code-behind of the formula dialog: focuses the editor and handles Esc.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FormulaDialogView` (class) | - | - | the dialog content `UserControl` |
| `FormulaDialogView()` | - | - | constructor; calls `InitializeComponent()` |
| `OnAttachedToVisualTree` | `e` (`VisualTreeAttachmentEventArgs`) | void | after the base call, posts `FormulaBox.Focus()` to the UI thread so the editor has the keyboard once the dialog is shown |
| `OnKeyDown` | `e` (`KeyEventArgs`) | void | after the base call, when the key is unhandled Esc with no modifiers and the DataContext is a `FormulaDialogViewModel` whose `CancelCommand` can execute, runs Cancel and marks the event handled; an Esc already handled by the editor (completion list, error tip) is left alone |

### FormulaGraphCanvas.cs

`Views/Designer/FormulaGraphCanvas.cs` · 229 lines

The control that draws the formula graph of a suite (redesign C1, stage 3), in the Graph view of Tests and Outline (namespace `Olympus_2.Views`, code only, no XAML). Four lanes (typed page values, calculated page values, tests, tests that read tests), a node per item and a curve per "is read by" edge. The selected node and its edges are drawn in the primary colour, its neighbours with a primary border. Brushes come from the theme resources.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FormulaGraphCanvas` (class) | - | - | the control; focusable, hand cursor |
| `Graph` (`GraphProperty`) | get/set SuiteFormulaGraph? | SuiteFormulaGraph? | the graph to draw; affects measure and render |
| `SelectedId` (`SelectedIdProperty`) | get/set string? | string? | id of the selected node; two-way |
| `Boxes` | - | IReadOnlyDictionary<string, Rect> | where each node was drawn (for tests and for scrolling a node into view) |
| `MeasureOverride` | `availableSize` | Size | wide enough for every lane in use (a narrow panel scrolls sideways) and tall enough for the fullest lane |
| `OnKeyDown` | `e` | void | arrow keys: Up and Down to the node above or below in the same lane, Left and Right to the nearest node in the next lane; with nothing selected, the first node; raises bring-into-view |
| `OnGotFocus`, `OnLostFocus`, `OnPropertyChanged` | `e` / `change` | void | draw again (focus ring, theme switch) |
| `OnPointerPressed` | `e` | void | takes the focus and selects the node under the pointer |
| `Lanes` (private) | - | List<int> | the lanes that hold nodes (an empty lane takes no room) |
| `Render` | `context` | void | draws the lane titles, the edges (a same-lane edge is a loop to the left; a hot edge is thicker and primary), the node boxes with ellipsis text, and a dashed focus ring |

### InputPageDock.axaml

`Views/Designer/InputPageDock.axaml` · 102 lines

The input page docked under a test's formula (redesign C1, stage 2), bound to `PagePickerViewModel`. A callout card: an "Input page" row (a combo box `PageBox` over `Pages` and the `PickToggle` chip Pick From Page on `IsPicking`), a hint (`PickStatus`, `StatusText`; or "This suite has no input pages yet" when `!HasPages`), the tables (each a title, a row of column heading buttons and one row of cell buttons per sample row) and the page cells (label and sample value buttons). A button is enabled by `IsUsable` and runs `PickCommand` with the reference in its tooltip.

| Region / control | Bound to | Purpose |
|---|---|---|
| `PageBox` | `Pages`, `SelectedPage`, `HasPages` | choose the input page shown |
| `PickToggle` | `IsPicking`, `HasPages` | turn Pick From Page on or off |
| `PickStatus` | `StatusText`, `HasPages` | what a click does now |
| tables | `Tables` (`PickTable`: `Title`, `Headings`, `Rows`), `PickItem.PickCommand`, `Tip`, `IsUsable`, `Label`, `Value` | read-only sample values; a click picks a column or a cell |
| page cells | `HasCells`, `Cells` | read-only sample values; a click picks a page cell |

### InputPageDock.axaml.cs

`Views/Designer/InputPageDock.axaml.cs` · 13 lines

Code-behind (namespace `Olympus_2.Views`); only initialises the component.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `InputPageDock` (class) | - | - | the dock's `UserControl` |
| `InputPageDock()` | - | - | constructor; calls `InitializeComponent()` |

### InputPagePanel.axaml

`Views/Designer/InputPagePanel.axaml` · 57 lines

Panel of the test editor's input tab, bound to `TestEditorViewModel`. When the test owns an input page (`OwnedPage` not null) it shows the heading "Input page", a `PageEditorView` on `OwnedPage` and a destructive Remove Input Page button. When it owns none it shows an empty state (texts shown only when `HasAnyPages` is false) and an Add Input Page button. When `SharedPagesRead` is not null it lists the shared pages the test reads, each with an Edit in Input Pages button (`EditSharedPageCommand` of the editor, parameter = page id).

| Region / control | Bound to | Purpose |
|---|---|---|
| owned page block | `OwnedPage`, `RemoveOwnedPageCommand` | edit or remove the page the test owns |
| empty state | `OwnedPage` null, `HasAnyPages`, `AddInputPageCommand` | invite to add an input page |
| shared pages list | `SharedPagesRead` (`SuitePage`), `EditSharedPageCommand` | read-only list of shared pages with a jump to the Input Pages screen |

### InputPagePanel.axaml.cs

`Views/Designer/InputPagePanel.axaml.cs` · 6 lines

Code-behind; only initialises the component.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `InputPagePanel` (class) | - | - | the panel's `UserControl` |
| `InputPagePanel()` | - | - | constructor (expression body); calls `InitializeComponent()` |

### InputPagesScreen.axaml

`Views/Designer/InputPagesScreen.axaml` · 230 lines

The Input Pages screen, bound to `InputPagesCardViewModel`. Three rows. The header holds the title and lead, a "Showing" scope picker (`ScopePicker`, `ScopeChoices`/`SelectedScopeChoice`: base suite or an override layer), Back To Tests and Outline and the primary Add Input Page. Below it a ribbon with groups Page (Edit Page, Duplicate, Remove), Sharing (Make Shared, an owner `ComboBox` `OwnerChoice` and Make Owned By, which passes the picked test as the command parameter) and Layer (Revert To Base). The body is two columns: a fixed-width Pages panel (`PageList`, a zebra `ListBox` of `PageCardRow` showing name, owner badge, count text and origin tag, or an empty state with an Add button) and a right column with a warning callout for `Notice`, a Remove confirmation callout (`IsConfirmingRemove`), and then one of three states: the `PageEditorView` of an opened shared page (`Editor`), a "Pick a page" empty state (`ShowNoSelection`) or the selected page's detail (`ShowDetail`: title, owner badge, Edit Page, counts of tables, cells and reader tests, a page-problems callout with Open Problems, and a no-cells empty state).

| Region / control | Bound to | Purpose |
|---|---|---|
| `ScopePicker` | `ScopeChoices`, `SelectedScopeChoice` | choose base suite or a layer |
| `AddInputPageButton` | `AddInputPageCommand` | the one primary action |
| `EditPageRibbonButton`, Duplicate, Remove | `OpenCommand`, `DuplicateCommand`, `RemoveCommand` | actions on the selected page |
| Make Shared, `OwnerChoice`, Make Owned By | `MakeSharedCommand`, `OwnerChoices`, `MakeOwnedByCommand` | change page ownership |
| Revert To Base | `RevertToBaseCommand` | drop the layer's override of the page |
| `PageList` | `Rows`, `HasNoPages`; `SelectionChanged` = `OnPageSelected` | the pages of the scope |
| Notice callout | `Notice` | last refusal |
| Remove confirmation | `IsConfirmingRemove`, `RemoveConfirmText`, `ConfirmRemoveCommand`, `CancelRemoveCommand` | confirm removal |
| editor host | `Editor` | `PageEditorView` of the opened page |
| detail panel | `ShowDetail`, `SelectedRow` | counts, problems callout, Edit Page |

### InputPagesScreen.axaml.cs

`Views/Designer/InputPagesScreen.axaml.cs` · 41 lines

Code-behind that keeps the list selection and the view model's `SelectedPage` in step.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `InputPagesScreen` (class) | - | - | the screen's `UserControl`; field `_card` holds the card view model whose `PropertyChanged` it watches |
| `InputPagesScreen()` | - | - | initialises the component and, on every DataContext change, unsubscribes `OnCardChanged` from the previous `InputPagesCardViewModel` and subscribes to the new one |
| `OnPageSelected` | `sender` (object), `e` (`SelectionChangedEventArgs`) | void | list selection handler: sets `card.SelectedPage` to the `Item` of the first added `PageCardRow`, or to null when nothing was added (including when the list is cleared) |
| `OnCardChanged` | `sender` (object), `e` (`PropertyChangedEventArgs`) | void | on `SelectedPage` changes with a non-null value, finds the row whose `Item` is that page and selects it in `PageList` unless already selected; a null selection clears the list selection |

### LeaveScreenView.axaml

`Views/Designer/LeaveScreenView.axaml` · 36 lines

The "Save changes?" dialog, bound to `LeaveScreenViewModel`. A card of medium dialog width with a `DialogHeader` (title "Save changes?", lead = `Prompt`, close = Stay) and one button row: Stay (outline, left), Discard (destructive) and Save (primary) on the right. Esc runs `StayCommand` through `DialogKeys.CancelCommand`. It has no `DialogFooter` because it has three real choices.

| Region / control | Bound to | Purpose |
|---|---|---|
| header | `Prompt`, `StayCommand` | the question; close stays |
| Stay | `StayCommand` | cancel the navigation |
| Discard | `DiscardCommand` | leave without saving |
| Save | `SaveCommand` | save then leave |

### LeaveScreenView.axaml.cs

`Views/Designer/LeaveScreenView.axaml.cs` · 13 lines

Code-behind; only initialises the component.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LeaveScreenView` (class) | - | - | dialog content `UserControl` |
| `LeaveScreenView()` | - | - | constructor; calls `InitializeComponent()` |

### LibraryPane.axaml

`Views/Designer/LibraryPane.axaml` · 105 lines

The Test Library tab, bound to `LibraryViewModel` (namespace `Olympus_2.Views.Designer`). A header with title, lead and a Refresh button; a panel below holds a Tests heading, a filter box (`FilterBox`, `FilterText`) and a modality `ComboBox` (`ModalityBox`, `ModalityOptions`/`ModalityFilter`), then the selected-entry block (visible while `HasSelection`: rename box with Rename, Edit Test which runs `EditLibraryTestCommand` of the `TestSuitesView` ancestor with `Selected`, Add To Suite, a Delete button, a delete confirmation panel with Delete Test and Cancel, the `Notice` and a hint that Add To Suite needs an open draft), and finally the list (`EntryList` of `LibraryEntry`: name, id, modality) with empty states for an empty library and for no filter matches (Clear Filter).

| Region / control | Bound to | Purpose |
|---|---|---|
| Refresh | `RefreshCommand` | reload the library |
| `FilterBox`, `ModalityBox` | `FilterText`, `ModalityOptions`, `ModalityFilter` | narrow the list |
| `RenameBox`, Rename | `RenameText`, `RenameSelectedCommand`, `CanEditSelected` | rename the entry in the library |
| Edit Test | ancestor `EditLibraryTestCommand`, `Selected`, `CanEditSelected` | open the library test in the Edit Test screen |
| `UnreadableNote` | `Selected.UnreadableMessage`, `IsSelectedUnreadable` | under an unreadable entry: it can only be deleted (A08-17) |
| Add To Suite | `AddToSuiteCommand`, `HasDraft` | copy the entry into the open draft |
| Delete / confirmation | `DeleteSelectedCommand`, `HasConfirmation`, `ConfirmationText`, `ConfirmCommand`, `CancelConfirmationCommand` | delete with a confirm step |
| `EntryList` | `Entries`, `Selected` | the saved tests; an unreadable entry (`IsUnreadable`) is greyed (name in `MutedColor`) with "Can't be read" in place of its test id |
| `EmptyState`, `NoMatchState`, `ClearFilterButton` | `IsLibraryEmpty`, `HasNoMatches`, `ClearFilterCommand` | empty messages |
| `SelectionEmptyState` | `HasSelection` | "Select a test" hint |

### LibraryPane.axaml.cs

`Views/Designer/LibraryPane.axaml.cs` · 13 lines

Code-behind; only initialises the component.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LibraryPane` (class) | - | - | the pane's `UserControl` |
| `LibraryPane()` | - | - | constructor; calls `InitializeComponent()` |

### LivePreviewPane.axaml

`Views/Designer/LivePreviewPane.axaml` · 160 lines

The live preview of the test designer, bound to `LivePreviewViewModel`. A two-column grid (3*:2*). Left: a "Test result" panel with `SummaryText` and, when `HasCard`, the testing dialog's own `TestEntryCard` on `Card`; and, when `HasOtherResults`, an "Other results" panel of editable sample results (`OtherResultRow`: `Name`, `Value`). Right: "Unit attributes" (when `HasUnitSamples`: a "Fill from a unit" picker `UnitChoices`/`SelectedUnit` and a two-column grid of `UnitSampleRow` editors that are a text box or a combo box by `IsText`/`IsChoice`, with a "Used by this test" hint), "Sample component" (when `HasComponentSamples`) and "Sample hybrid model" (when `HasHybridSamples`), each a two-column grid of text boxes. The grid is named `Sections` and the right column `UnitSection`: with `IsStacked` (the Preview pane of Tests and Outline) the right column goes under the left one.

| Region / control | Bound to | Purpose |
|---|---|---|
| Test result panel | `SummaryText`, `HasCard`, `Card` | summary and the real test card fed by the sample readings |
| Other results panel | `HasOtherResults`, `OtherResults` | typed-over sample results of other tests |
| Unit attributes panel | `HasUnitSamples`, `HasUnitChoices`, `UnitChoices`, `SelectedUnit`, `UnitSamples` | sample unit values |
| Sample component panel | `HasComponentSamples`, `ComponentSamples` | component variable samples |
| Sample hybrid model panel | `HasHybridSamples`, `HybridSamples` | hybrid CT/MR model samples |

### LivePreviewPane.axaml.cs

`Views/Designer/LivePreviewPane.axaml.cs` · 54 lines

Code-behind that hides the whole pane while there is no view model, and can stack the two sections for the narrow Preview pane of Tests and Outline.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LivePreviewPane` (class) | - | - | the pane's `UserControl` |
| `IsStacked` (`IsStackedProperty`) | get/set bool | bool | True puts the unit attributes under the test result instead of beside it |
| `OnPropertyChanged` (override) | `change` | void | a change of `IsStacked` calls `PlaceSections` |
| `PlaceSections` (private) | - | void | stacked: one column and two rows (result, then unit section); else the 3*:2* columns |
| `LivePreviewPane()` | - | - | initialises the component and applies `ShowWhenThereIsAPreview` once |
| `OnDataContextChanged` | `e` (`EventArgs`) | void | after the base call re-applies `ShowWhenThereIsAPreview` |
| `ShowWhenThereIsAPreview` | - | void | sets `IsVisible` of the root content control to `DataContext is not null`, so a pane without a view model draws no headings |

### NewTestPatternView.axaml

`Views/Designer/NewTestPatternView.axaml` · 108 lines

The Suggest From Pattern dialog, bound to `NewTestPatternViewModel`. A card of extra-large width with header (`Title`) and a footer with Create Test as the primary action. The body has two columns: the pattern list (`PatternList`, `Patterns` of `PatternChoice` with name and description; `SelectedPatternItem`) and a scrolling form of the fields the pattern uses: Name, Test id, Section (an `AutoCompleteBox` over `Sections` with no filtering), input id and label, a second input, Unit, Target, percent, limit (with a hint placeholder), Result unit and Decimals; each group is shown through a `Show...` flag. Under the fields a "Preview" panel (`PreviewText`, selectable) shows what the pattern will write and `ValidationText` shows the validation message.

| Region / control | Bound to | Purpose |
|---|---|---|
| `PatternList` | `Patterns`, `SelectedPatternItem` | choose the pattern |
| `NameBox`, `TestIdBox`, `SectionBox` | `Name`, `TestId`, `Section`, `Sections` | identity of the new test |
| `InputIdBox`, `InputLabelBox`, `SecondInputBox` | `InputId`, `InputLabel`, `SecondInputId`, `ShowInputId`, `ShowInputLabel`, `ShowSecondInput` | input ids |
| `UnitBox`, `TargetBox`, `PercentBox`, `LimitBox`, `ResultUnitBox`, `DecimalsBox` | `Unit`, `Target`, `Percent`, `Limit`, `ResultUnit`, `Decimals` with their `Show...` flags | numeric fields |
| `PreviewText` | `Preview` | what will be written |
| `ValidationText` | `ValidationMessage` | why Create is refused |
| footer | `CreateCommand`, `CancelCommand` | Create Test / Cancel |

### NewTestPatternView.axaml.cs

`Views/Designer/NewTestPatternView.axaml.cs` · 13 lines

Code-behind; only initialises the component.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `NewTestPatternView` (class) | - | - | dialog content `UserControl` |
| `NewTestPatternView()` | - | - | constructor; calls `InitializeComponent()` |

### OutlinePane.axaml

`Views/Designer/OutlinePane.axaml` · 82 lines

The grouped, draggable list of a suite's tests, bound to `OutlineViewModel`. A top error line shows `RenameMessage`. Below is a `Host` grid holding one flat `ListBox` (`RowList`, a plain `StackPanel` items panel) of `OutlineRow` items and an invisible `DropLine` rectangle that marks the drop position. A group header row shows a chevron (`ToggleGroupCommand`), a grip, the group name (or, in a `RenameHost` content control, a rename box added by code), a test-count badge and a Rename group button (`BeginRenameCommand`). A test row shows a grip, the title and id, and the sample result chip (a status badge, green for a pass, red for a fail, grey otherwise); selecting the row opens the test in the editor beside the outline; the row is tinted by `IsMake`/`IsModel` (layer origin). Header items are not focusable.

| Region / control | Bound to | Purpose |
|---|---|---|
| rename error | `RenameMessage` | why a group rename was refused |
| `RowList` | items set from code (`OutlineRow`) | flat list of headers and tests |
| header chevron | `ToggleGroupCommand`, `Group.IsExpanded` | collapse or expand a group |
| `RenameHost` | filled by code | in-place rename box |
| header Rename button | `BeginRenameCommand` | start renaming a group |
| test row chip | `HasSample`, `SampleText`, `IsSamplePass`, `IsSampleFail`, `IsSampleNeutral`, `SampleTip` | the test worked out on sample readings |
| `DropLine` | set from code | shows where a drag would land |

### OutlinePane.axaml.cs

`Views/Designer/OutlinePane.axaml.cs` · 523 lines

The outline pane's behaviour: flattening sections into rows, selection sync, keyboard shortcuts, in-place group rename and drag-to-reorder of tests and groups. It also declares the row type and three drop-target records. Fields: `_vm`, `_rows`, `_watched` (sections whose `PropertyChanged` it listens to), `_syncing` (guards selection echo), `_restoreFocus`/`_focusPosted`, `_press`/`_pressAt`/`_pressTest`/`_pressGroup` (a pending drag), `_keyHeader` (last pressed group header, for Enter/F2). Drag formats are in-process `olympus.outline-test` (test id) and `olympus.outline-group` (group name).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `OutlineRow` (internal class) | - | - | one list line: a section header or a suite test |
| `OutlineRow(string, OutlineSectionViewModel?)` | `section` (string) - section name; `group` (OutlineSectionViewModel) - its view model | - | header row constructor |
| `OutlineRow(string, SuiteTest, string, SampleResult?)` | `section`; `test` (SuiteTest); `origin` (string, default base) - a `ResolvedOrigin` value; `sample` (SampleResult?, default null) | - | test row constructor |
| `OutlineRow` properties | - | - | `Group`, `Origin`, `IsMake` (test row and origin make), `IsModel`, `Section`, `Test`, `IsHeader` (no test), `HeaderText` (section name on a header, empty otherwise), `Title` (test name), `Hint` (test id), `Sample`, `HasSample`, `SampleText` (the result, else its status), `IsSamplePass`, `IsSampleFail`, `IsSampleNeutral`, `SampleTip` |
| `OutlineRowSlot` (record struct) | `Section`, `IsHeader`, `IndexInSection`, `Top`, `Height` | - | where a row sits in the host's coordinates |
| `OutlineDropTarget` (record struct) | `Section`, `Index`, `LineY` | - | where a dragged test would land and where to draw the line |
| `OutlineGroupDropTarget` (record struct) | `Index`, `LineY` | - | where a dragged group would land |
| `OutlinePane` (class) | - | - | the pane's `UserControl` |
| `OutlinePane()` | - | - | initialises; adds a tunnelling key handler, row selection and pointer handlers (move/release also for handled events), enables drop on `Host` and hooks drag over, leave and drop; re-attaches on DataContext change and attaches the current one |
| `DropTargetFor` | `rows` (IReadOnlyList of OutlineRowSlot) top to bottom; `y` (double) | OutlineDropTarget? - null for no rows | over a header: start of that section (index 0, line at header bottom); upper half of a test row: before it; lower half: after it; below every row: end of the last section |
| `MoveIndex` | `sourceSection`, `sourceIndex` (int), `target` | int | index to give `OutlineViewModel.MoveTest`: target index minus one when moving down within the same section (the method counts without the moved test) |
| `GroupDropTargetFor` | `rows`, `y` | OutlineGroupDropTarget? | builds one vertical span per group (header plus its tests); upper half of a span: before that group, lower half: after it; below all: after the last group; null for no rows |
| `GroupMoveIndex` | `sourceIndex` (int), `target` | int | target index minus one when moving a group down |
| `Attach` | `vm` (OutlineViewModel?) | void | no-op for the same instance; unsubscribes `Sections.CollectionChanged` and `PropertyChanged` from the old one, subscribes to the new one, then `RebuildRows` |
| `OnSectionsChanged` | sender, `e` | void | rebuilds the rows on any change of `Sections` |
| `OnVmPropertyChanged` | sender, `e` | void | on `SelectedTest` changes re-selects the row; on `Samples` rebuilds the rows |
| `OnGroupChanged` | sender (a section), `e` | void | `IsExpanded` change: rebuild rows; `IsRenaming` turning true: posts (Loaded priority) a sync of the rename boxes and focus on the group's box; `IsRenaming` turning false: syncs the boxes |
| `SyncRenameBoxes` | - | void | for each header row finds its `RenameHost` in the container's visual tree; empties it when the group is not renaming, otherwise (if no `TextBox` yet) creates a `TextBox` with `Text = group.EditName`, `DataContext = row`, and a `TextChanged` handler that copies the text to `group.EditName` |
| `FocusRenameBox` | `group` (OutlineSectionViewModel) | void | focuses and selects all in the first `TextBox` of the group's header container |
| `RebuildRows` | - | void | remembers whether the list had focus; rebuilds `_rows` (a header per section, plus the tests of expanded sections with their origin from `OriginOf` and their sample result from `SampleOf`), re-subscribes `OnGroupChanged` on every section, assigns `RowList.ItemsSource` under `_syncing`, re-selects, posts a rename-box sync, and posts a focus restore to the selected row once |
| `SelectCurrentRow` | - | void | selects the row of `_vm.SelectedTest` (null when absent or its group is collapsed) under `_syncing` and posts a scroll into view |
| `OnRowSelectionChanged` | sender, `e` | void | ignores echoes; a selected header is undone (back to the current test row, or cleared); otherwise clears `_keyHeader` for a test and writes the test to `_vm.SelectedTest` |
| `OnPaneKeyDown` | sender, `e` (`KeyEventArgs`) | void | tunnelling key handler: in a group's rename box Enter commits (`CommitRename`), Esc cancels (`CancelRename`); keys typed in any other text box are ignored; Enter or F2 on a focused header (or the last pressed header) begins its rename; Left/Right collapse/expand the selected group and F2 renames it (handled only when the view model reports it did something); Alt+Up/Alt+Down move the selected test by one (`MoveSelected(-1/1)`) |
| `OnPointerPressedOnRow` | sender, `e` (`PointerPressedEventArgs`) | void | clears any pending press; returns when a filter is active or the left button is not pressed; remembers the pressed header in `_keyHeader` and, for a header press outside a button, posts a focus move to the selected row (so Enter/F2 reach the pane); records the press, position and test id or group name as a drag candidate (not for a header being renamed, nor for a press that starts on a button such as Edit Test; A27-17) |
| `OnPointerMovedOnRow` | sender, `e` (`PointerEventArgs`); async void | void | once the pointer moves past `DragThreshold`, builds a `DataTransfer` with the test id or group name, clears the press and awaits `DragDrop.DoDragDropAsync(...Move)`; hides the drop line in `finally` |
| `OnPointerEnded` | sender, `e` | void | clears the pending press (pointer released or capture lost) |
| `ClearPress` | - | void | resets the drag candidate fields |
| `RowSlots` | - | List of OutlineRowSlot | for each row whose container exists, the row's top (translated into `Host` coordinates), height and its index among its section's tests |
| `CurrentDropTarget` | `e` (`DragEventArgs`) | OutlineDropTarget? | null unless the drag carries a test; computes the target from the pointer and returns null when it lands in a collapsed group |
| `CurrentGroupDropTarget` | `e` | OutlineGroupDropTarget? | null unless the drag carries a group; else `GroupDropTargetFor` |
| `OnDragOver` | sender, `e` | void | shows the drop line at the test or group target's y (Move effect, handled) or hides it |
| `OnDragLeave` | sender, `e` | void | hides the drop line |
| `OnDrop` | sender, `e` | void | group drop: finds the source index by name and calls `MoveGroup(name, GroupMoveIndex(...))`; test drop: finds the source section/index by test id and calls `MoveTest(id, section, MoveIndex(...))`; hides the line first |

### PageEditorView.axaml

`Views/Designer/PageEditorView.axaml` · 425 lines

The input-page editor, bound to `PageEditorViewModel`; shared by the Input Pages screen and the test's input panel (the host owns the scroll area). A vertical stack: (1) a problems strip (`ProblemsStrip`, `PageProblems`: message plus a code chip); (2) the page block (disabled when `IsReadOnly`): Page name box (`PageNameBox`, one-way bound, committed on lost focus), the page id, a locked-id hint, a layer row (origin tag and Revert To Base) and a "Used by" list; (3) "Tables": one collapsible card per `PageTableEditorViewModel` (chevron, label, kind, origin and problem badges, an Add menu button, a "..." menu button; body: card problems, Table label, id, Start rows/Max rows/Row header for open tables or the editable row labels with Add Row for fixed tables, the columns (each a card: kind badge, id, remove, locked-id hint, validation problems, Label, Unit, Decimals, base value, a formula editor for calculated columns, choice items with Add Item, a statistics tick, per-row defaults, notice), a layer list "Columns against the base", and the "Meter file" mapping: row header, skip rows, decimal mark and per-column header names), then Add Table and Add Open Table buttons; (4) "Page cells": one collapsible card per `PageCellEditorViewModel` (label, id, unit, decimals, demo value or formula, "..." menu), with Add Reading Cell and Add Calculated Cell buttons (`Tag` = kind); (5) "Removed from the base" list with Revert To Base (layers); (6) a divider and "Live preview" with `InputPageEntryView` on `Preview`. Flyout menus are filled in code when they open.

| Region / control | Bound to | Purpose |
|---|---|---|
| `ProblemsStrip` | `HasPageProblems`, `PageProblems` | page problems no card shows |
| `PageIdentity`, `PageNameBox` | `IsReadOnly`, `Page.Name` (OneWay) | name and id of the page |
| `PageLayerRow`, `RevertPageButton` | `IsLayer`, `PageOriginTag` | revert the page to base (`OnRevertPage`) |
| `TablesList` | `Tables` | table cards |
| table Add / "..." flyouts | `Opening` = `OnTableAddMenuOpening` / `OnTableMoreMenuOpening` | column and mapping actions, revert, remove |
| row labels | `RowLabels`; `LostFocus`, `Click` handlers | edit, add and remove fixed row labels |
| column cards | `Columns` | edit one column |
| `AddFixedTableButton`, `AddOpenTableButton` | `Click` = `OnAddTable`, `OnAddOpenTable` | add a table |
| `CellsList` | `Cells` | page cell cards |
| `AddReadingCellButton`, `AddCalculatedCellButton` | `Click` = `OnAddCell`, `Tag` | add a cell |
| `RemovedItemsPanel` | `HasRemovedItems`, `RemovedItems` | base items this layer removed, with Revert To Base (`OnRevertRemoved`) |
| `PreviewHost`, `PagePreview` | `Preview` | the real entry view of the page |

### PageEditorView.axaml.cs

`Views/Designer/PageEditorView.axaml.cs` · 220 lines

Code-behind of the page editor. Buttons and text boxes whose edit needs an index or can be refused call view-model methods from here; text boxes bound one-way commit on lost focus and restore their text when the view model refuses the edit. Menu content is built when each flyout opens.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PageEditorView` (class) | - | - | the editor's `UserControl` |
| `PageEditorView()` | - | - | constructor (expression body) |
| `Editor` (property) | - | PageEditorViewModel? | the DataContext as the page editor view model |
| `OnPageNameLostFocus` | `sender` (TextBox), `e` | void | empty, blank or unchanged text puts the stored name back in the box; otherwise `Rename(null, null, text)` and restores the displayed name when it returns a refusal |
| `OnAddTable` / `OnAddOpenTable` | sender, `e` | void | `AddTable()` / `AddTable(true)` |
| `OnAddCell` | sender (Control with `Tag` string), `e` | void | `AddCell(kind)` with the tag (`reading` or `calculated`) |
| `OnCellLabelLostFocus` | sender (TextBox with cell DataContext), `e` | void | blank or unchanged text is reset to the cell's label; otherwise `Rename(null, cell.Id, text)`, restoring the label on refusal |
| `OnRemoveColumn` | sender (Control with column DataContext), `e` | void | `table.RemoveColumn(column.Id)` on the owning table |
| `OnAddRowLabel` | sender (button), `e` | void | takes the first `TextBox` of the button's parent panel, `table.AddRowLabel(text)`, clears the box when accepted |
| `OnRemoveRowLabel` | sender, `e` | void | `table.RemoveRowLabel(index)` with the item's index in its list |
| `OnRowLabelLostFocus` | sender (TextBox with string DataContext), `e` | void | on a changed text calls `table.SetRowLabel(index, text)`; restores the old text when refused |
| `OnAddItem` | sender, `e` | void | like `OnAddRowLabel` for a choice column: `column.AddItem(text)` |
| `OnRemoveItem` | sender, `e` | void | `column.RemoveItem(index)` |
| `OnItemLostFocus` | sender, `e` | void | `column.RenameItem(index, text)`; restore on refusal |
| `OnDefaultLostFocus` | sender, `e` | void | `column.SetDefault(index, text)`; restore on refusal |
| `OnImportAliasLostFocus` | sender (TextBox with `ImportAlias` DataContext), `e` | void | `table.SetImportAliases(columnId, text)`; restore `alias.Names` on refusal |
| `OnRevertPage` | sender, `e` | void | `Editor.RevertToBase(null, null)` |
| `OnRevertRemoved` | sender (button with `RemovedItem` DataContext), `e` | void | `RevertToBase(tableId, null)` for a removed table, else `RevertToBase(null, cellId)` |
| `OnTableAddMenuOpening` | sender (MenuFlyout), `e` | void | fills the flyout from `TableAddMenu` of the target's table |
| `OnTableMoreMenuOpening` | sender, `e` | void | fills the flyout from `TableMoreMenu` |
| `OnCellMoreMenuOpening` | sender, `e` | void | fills the flyout from `CellMoreMenu` |
| `Fill` | `menu` (MenuFlyout), `items` | void | clears the flyout and adds the items |
| `TableAddMenu` | `table` (PageTableEditorViewModel) | IReadOnlyList of Control | four "Add ... column" items (reading, calculated, choice, text; each runs `AddColumnOfKindCommand` with the kind), plus a separator and "Add meter file mapping" while the table has no import |
| `TableMoreMenu` | `table` | IReadOnlyList of Control | in a layer: Revert table to base and one Revert column item per `LayerColumns` entry, then a separator; then Remove meter file mapping (if mapped) and a destructive Remove table, with undo tooltips |
| `CellMoreMenu` | `cell` (PageCellEditorViewModel) | IReadOnlyList of Control | in a layer Revert cell to base and a separator; then a destructive Remove cell |
| `UndoTip` | `action` (string) | string | action text plus " (Ctrl+Z to undo)" |
| `Item` | `header`, `command` (ICommand), `parameter` (object?), `tip` (string?), `destructive` (bool) | MenuItem | builds a menu item, optional tooltip and the `Destructive` class |
| `TableOf` / `ColumnOf` | `control` (Control) | view model or null | first visual ancestor whose DataContext is a `PageTableEditorViewModel` / `PageColumnEditorViewModel` |
| `IndexOf` | `control` (Control) | int | position of the item holding the control in the nearest `ItemsControl` above it; -1 if none |

### PreviewScreen.axaml

`Views/Designer/PreviewScreen.axaml` · 72 lines

The Preview and Try screen, bound to `TestSuitesViewModel`. Header: a Back button (`GoBackCommand`, label `GoBackText`), the title "Preview and Try" with a neutral chip holding the open test's name (`ActiveEditor.Name`, shown when an editor is open), a lead line, and the primary button Try Draft On Unit... (`Draft.TryOnUnitCommand`). The body is one scroll area: a "Pick a test" panel (shown while `ActiveEditor` is null; its DataContext is `Draft` and it holds a `ComboBox` over `Tests` / `SelectedTest`) and, when `ActiveEditor.Preview` is not null, a `LivePreviewPane` on `ActiveEditor.Preview`.

| Region / control | Bound to | Purpose |
|---|---|---|
| `BackButton`, `BackText` | `GoBackCommand`, `GoBackText` | return to the screen the user came from |
| `TestNameChip` | `ActiveEditor.Name` | which test is previewed |
| Try Draft On Unit button | `Draft.TryOnUnitCommand` | open the trial-run unit picker |
| Pick a test panel | `Draft.Tests`, `Draft.SelectedTest` | choose a test when none is open |
| `LivePreviewPane` | `ActiveEditor.Preview` | the live preview |

### PreviewScreen.axaml.cs

`Views/Designer/PreviewScreen.axaml.cs` · 13 lines

Code-behind; only initialises the component.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PreviewScreen` (class) | - | - | the screen's `UserControl` |
| `PreviewScreen()` | - | - | constructor; calls `InitializeComponent()` |

### ProblemsScreen.axaml

`Views/Designer/ProblemsScreen.axaml` · 134 lines

The Problems screen, bound to `TestSuitesViewModel`. Header: Back To Tests and Outline, title and lead ("Errors block publishing..."), and Continue To Publish (`ContinueToPublishButton`; enabled only when `!HasProblemErrors`; runs `ShowScreenCommand` with `SuiteScreen.Publish`). Body (scrolling): a "No problems" panel (`HasNoProblems`), an Errors panel (`HasProblemErrors`, list `ErrorRows` of `ProblemRow`) and a Warnings panel (`HasProblemWarnings`, list `WarningRows`). Each row shows a code chip, the message with an optional `LayerText`, a where-icon and text (`WhereIcon`, `Where`) and a Go To Fix button (`GoToProblemCommand` of the screen's view model, parameter = the row); primary in the error list, outline in the warning list.

| Region / control | Bound to | Purpose |
|---|---|---|
| Back To Tests and Outline | `BackToSuiteCommand` | return to Tests and Outline |
| `ContinueToPublishButton` | `HasProblemErrors`, `ShowScreenCommand` | go to Publish when there are no errors |
| No problems panel | `HasNoProblems` | all-clear message |
| `ErrorRows` | `ProblemErrors` | errors that block publishing |
| `WarningRows` | `ProblemWarnings` | warnings acknowledged on Publish |
| Go To Fix buttons | `GoToProblemCommand` | jump to where the problem is |

### ProblemsScreen.axaml.cs

`Views/Designer/ProblemsScreen.axaml.cs` · 9 lines

Code-behind; only initialises the component.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ProblemsScreen` (class) | - | - | the screen's `UserControl` |
| `ProblemsScreen()` | - | - | constructor (expression body); calls `InitializeComponent()` |

### PublishSuiteView.axaml

`Views/Designer/PublishSuiteView.axaml` · 200 lines

The Publish screen for a draft suite version, bound to `PublishSuiteViewModel`. Three rows: a header (Back To Tests and Outline through the `TestSuitesView` ancestor's `BackToSuiteCommand`, title `Title`, lead), a two-column scrolling body and a footer bar. Left column: "Before you publish" (error callout with `ErrorCountText`, `ErrorRows` of code and text, and Open Problems; or a "No errors" line), "Warnings to acknowledge" (`Warnings` with an acknowledge check box and a state badge per row; disabled once `HasPublished`) and "Change note" (multi-line `ChangeNote`, disabled once published). Right column: "What changes" (a `SuiteDiffView` on `Diff`) and, after publishing (`HasPublished`), "Add to a release" (`AvailableDraftReleases` combo, `ReleaseNotice`, Add To Release). Footer: refusal text `ErrorMessage`, `BlockedHint`, Cancel (before publishing) or Close (after), and the primary Publish button (enabled by `CanPublish`).

| Region / control | Bound to | Purpose |
|---|---|---|
| Back To Tests and Outline | ancestor `BackToSuiteCommand` | leave Publish |
| Error callout and Open Problems | `HasErrors`, `ErrorCountText`, `ErrorRows`, ancestor `ShowScreenCommand` | show blocking errors |
| Warning list | `HasWarnings`, `Warnings`, `HasPublished` | acknowledge each warning |
| Change note box | `ChangeNote` | note stored with the version |
| `SuiteDiffView` | `Diff` | what the publish changes |
| `AddToReleaseSection`, `ReleaseCombo`, `ReleaseNoticeText`, `AddToReleaseButton` | `HasPublished`, `AvailableDraftReleases`, `SelectedRelease`, `ReleaseNotice`, `AddToReleaseCommand` | add the published version to a draft release |
| Footer | `ErrorMessage`, `BlockedHint`, `CancelCommand`, `PublishCommand`, `CanPublish` | refusal text, Cancel/Close, Publish (`PublishButton`, `CloseButton`) |

### PublishSuiteView.axaml.cs

`Views/Designer/PublishSuiteView.axaml.cs` · 13 lines

Code-behind; only initialises the component.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PublishSuiteView` (class) | - | - | the screen's `UserControl` |
| `PublishSuiteView()` | - | - | constructor; calls `InitializeComponent()` |

### ReleasesPane.axaml

`Views/Designer/ReleasesPane.axaml` · 216 lines

The Releases tab (namespace `Olympus_2.Views.Designer`), bound to `ReleasesViewModel`. Header with title and lead. A ribbon with groups Release (New Draft primary, Import...), Draft (Save Draft, Delete Draft; enabled by `IsDraftSelected`), Publish (Publish Release, Practice Default via `CanSetDefault`, Retire Release via `IsPublishedSelected`) and Share (Export..., enabled when a release is selected). Body: a fixed-width releases list (`Releases` of `ReleaseListRow` with state badges Draft/Published/Retired/Practice default, `SelectedRelease`, and an empty state shown while `!HasSelection`) and, when `HasSelection`, a details column: name and notes boxes (editable only for drafts), "Suites in this release" (a table of `Items` rows `ReleaseItemRow`: modality, suite version combo, report template combo enabled by `IsTemplateEditable` and under the row, spanning both pickers (`ShowsMakeTemplates`), "Templates for specific makes": one row per `MakeTemplates` entry (make `AutoCompleteBox` suggesting `MakeOptions`, template combo, remove button) and Add Make Template (`AddMakeTemplateCommand`, drafts only)), a release bundle panel (`BundlePanel`, `HasBundle`: lines, per-modality `BundleItemStatus` rows, Check Again, Create Release From Bundle), a confirmation callout (`HasConfirmation`, `ConfirmLabel`) and `StatusMessage`.

| Region / control | Bound to | Purpose |
|---|---|---|
| ribbon buttons | `NewDraftCommand`, `ImportReleaseCommand` (`ImportReleaseButton`), `SaveDraftCommand`, `DeleteDraftCommand`, `PublishCommand`, `SetDefaultCommand`, `RetireCommand`, `ExportReleaseCommand` (`ExportReleaseButton`) | release actions |
| releases list | `Releases`, `SelectedRelease`, `CountText` | pick a release |
| details | `Name`, `Notes`, `IsDraftSelected` | edit a draft |
| suites table | `Items` (`Modality`, `Options`/`SelectedOption`, `TemplateOptions`/`SelectedTemplate`) | choose the suite and template version per modality |
| `BundlePanel`, `CheckBundleButton`, `CreateFromBundleButton` | `HasBundle`, `BundleTitle`, `BundleLines`, `BundleItems`, `CheckBundleCommand`, `CreateReleaseFromBundleCommand`, `CanCreateFromBundle` | check and create a release from an imported bundle |
| confirmation callout | `HasConfirmation`, `ConfirmationText`, `ConfirmLabel`, `ConfirmCommand`, `CancelConfirmationCommand` | confirm publish, delete or retire |
| status line | `StatusMessage` | last result |

### ReleasesPane.axaml.cs

`Views/Designer/ReleasesPane.axaml.cs` · 13 lines

Code-behind; only initialises the component.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReleasesPane` (class) | - | - | the pane's `UserControl` |
| `ReleasesPane()` | - | - | constructor; calls `InitializeComponent()` |

### ScopePane.axaml

`Views/Designer/ScopePane.axaml` · 210 lines

The Scope screen (override layers), bound to `ScopeViewModel`. Header: Back To Tests and Outline (through the `TestSuitesView` ancestor), title "Scope" with `LeadText`, and the primary Add Layer (`HeaderAddLayerButton`, visible when `CanEdit` and not `ShowForm`). Body: two columns (2*:3*). Left: "Override layers" list (`LayerList`, `Layers` of `OverrideLayer`: make, model text, kind badge; `SelectedLayer`) or an empty state with Add Layer. Right, one of: the "Add an override layer" form (`ShowForm`: Applies to, Make and Model combos, Add To Resources..., an info callout, Cancel and Add Layer), or (`ShowDetail`) two panels: "Tests in this scope" (buttons Add Test Here, Override This Test, Remove In This Scope, Revert To Base when `CanEdit`; `OverrideHint`, `ProblemText`; list `ScopeTests` of `ResolvedTest`, rows tinted by origin, each with an Edit In Layer button visible for the selected row) and "Compared with the base" (a `TestComparisonPane` on `Comparison`, or an empty state).

| Region / control | Bound to | Purpose |
|---|---|---|
| `HeaderAddLayerButton` | `ShowAddFormCommand`, `CanEdit`, `ShowForm` | open the add form |
| `LayerList` | `Layers`, `SelectedLayer`, `HasLayers`, `HasNoLayers` | the layers |
| `AppliesToBox`, `MakeBox`, `ModelBox` | `AppliesToChoices`, `AppliesTo`, `Makes`, `NewMake`, `Models`, `NewModel`, `ModelEnabled` | pick what the layer applies to |
| `AddToResourcesButton` | `AddToResourcesCommand` | open the Resources reference model editor |
| `CancelLayerButton`, `AddLayerButton` | `CancelAddLayerCommand`, `AddLayerCommand` | finish the form |
| scope test buttons | `AddTestHereCommand`, `OverrideThisTestCommand`, `RemoveInLayerCommand`, `RevertToBaseCommand` | change the layer's tests |
| `ScopeTests` | `Tests`, `SelectedTest`, ancestor `EditLayerTestCommand` | resolved tests with origin tint |
| comparison | `HasComparison`, `Comparison` | selected test against the base |

### ScopePane.axaml.cs

`Views/Designer/ScopePane.axaml.cs` · 31 lines

Code-behind; declares the value converters the scope lists bind to.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ScopePane` (class) | - | - | the pane's `UserControl` |
| `ScopePane()` | - | - | constructor; calls `InitializeComponent()` |
| `IsMakeOrigin` (static converter) | `o` (string?) - origin | bool | true when `o == ResolvedOrigin.Make` (ordinal, case-sensitive) |
| `IsModelOrigin` (static converter) | `o` (string?) | bool | true when `o == ResolvedOrigin.Model` |
| `OriginText` (static converter) | `o` (string?) | string | `ScopeViewModel.OriginLabel(o)`: "Base", "Make layer" or "Model layer" |
| `ModelText` (static converter) | `m` (string?) | string | the model, or "All models" when blank |
| `LayerKindText` (static converter) | `m` (string?) | string | "Make layer" when the model is blank, else "Model layer" |

### SuiteDiffView.axaml

`Views/Designer/SuiteDiffView.axaml` · 49 lines

The version-diff content, bound to `SuiteDiffViewModel`: a title line (`Title`), then either a "No changes" empty state (`IsEmpty`) or a scroll list of `Groups` (`DiffGroup`: icon, heading, count; and its `Rows` of `DiffRow`: icon and wrapped text in zebra rows). Used in the Publish screen and the version list's compare panel.

| Region / control | Bound to | Purpose |
|---|---|---|
| title | `Title` | the two versions compared |
| empty state | `IsEmpty` | no differences |
| groups list | `Groups`, `Rows` | Added, Removed, Changed, Moved changes |

### SuiteDiffView.axaml.cs

`Views/Designer/SuiteDiffView.axaml.cs` · 13 lines

Code-behind; only initialises the component.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SuiteDiffView` (class) | - | - | the diff `UserControl` |
| `SuiteDiffView()` | - | - | constructor; calls `InitializeComponent()` |

### SuiteDraftPane.axaml

`Views/Designer/SuiteDraftPane.axaml` · 249 lines

The Tests and Outline screen, bound to `SuiteDraftViewModel`. It has no header and no ribbon: the suite toolbar (`SuiteToolbar`, in the page's top row) holds Save Draft, Publish, Add Test and the other draft actions. A `SaveError` line, then a two-tab strip. Tab "Arrange Outline": a grid (`ArrangeGrid`, 2*:3*). Left, an Outline panel: title and count text, New Group and Rename Group icon buttons, a Remove confirmation callout (`IsConfirmingRemove`), an empty state and an `OutlinePane` on `Outline` whose rows carry the sample-result chips. Right, one of three views, chosen by the View switch of the page (`IsEditorView`, `IsGraphView`, `IsCodeView`). Editor view (`EditorView`): the editor panel (`EditorPanel`: a `TestEditorScroll` on `Editor` and a footer with Remove and Full Screen, which opens Edit Test), or, while no test is selected, the "Suite header" editor (equipment text, general notes text, suite constants list with Add Constant and Remove Constant); and the Preview detail pane (`PreviewPane`: a stacked `LivePreviewPane` on `Editor.Preview`), shown while `IsPreviewPaneOpen` and a test is selected. Graph view (`GraphView`): a `FormulaGraphCanvas` (`FormulaGraph`, `GraphSelectedId` two-way) and a side panel with the selected node's name, Reads from, Used by and Open In Editor. Code view (`CodeView`): the result and limit boxes of the selected test (`FormulaEditor`s `CodeFormula`, `CodeLimitMin`, `CodeLimitMax`, shown when `Editor.CodeEditable`) above the `CodeBlocks` list of monospace blocks (a header button runs `SelectTestCommand`). Tab "Find Tests": a `FindTestsPane` on `Outline`.

| Region / control | Bound to | Purpose |
|---|---|---|
| save error | `SaveError` | why the last save failed |
| New Group, Rename Group (`NewGroupButton`, `RenameGroupButton`) | `Outline.AddGroupCommand`, `Outline.RenameSelectedGroupCommand` | group actions |
| `OutlinePane` | `Outline` | arrange tests and groups; sample-result chips |
| remove confirmation | `IsConfirmingRemove`, `RemoveConfirmText`, `ConfirmRemoveCommand`, `CancelRemoveCommand` | Remove Anyway / Cancel |
| `EditorView`, `EditorPanel` | ancestor `IsEditorView`, `Editor` | the selected test in a `TestEditorScroll` |
| Remove, Full Screen (`RemoveTestButton`, `FullScreenButton`) | `RemoveTestCommand`, ancestor `OpenTestCommand` | remove the test; edit it on the Edit Test screen |
| Suite header editor (`SuiteHeaderEditor`, `EquipmentBox`) | `EquipmentText`, `GeneralNotesText`, `Constants`, `SelectedConstant`, `AddConstantCommand`, `RemoveConstantCommand` | edit the suite-level header while no test is selected |
| `PreviewPane` (detail pane) | ancestor `IsPreviewPaneOpen`, `Editor.Preview` | the physicist's view of the selected test |
| `GraphView`, `GraphCanvas`, `OpenInEditorButton` | ancestor `IsGraphView`, `FormulaGraph`, `GraphSelectedId`, `GraphSelectedLabel`, `GraphReadsFrom`, `GraphUsedBy`, `GraphSelectionIsTest`, `OpenInEditorCommand` | the formula graph and its side panel |
| `CodeView`, `CodeFormula`, `CodeLimitMin`, `CodeLimitMax` | ancestor `IsCodeView`, `CodeBlocks`, `SelectTestCommand`, `Editor.Formula`, `Editor.LimitMin`, `Editor.LimitMax`, `Editor.CodeEditable`, `Editor.CodeMinText`, `Editor.CodeMaxText` | the suite as text; the selected test's formula and limits |
| Find Tests tab | `Outline` | `FindTestsPane` |

### SuiteDraftPane.axaml.cs

`Views/Designer/SuiteDraftPane.axaml.cs` · 57 lines

Code-behind of the Tests and Outline screen (namespace `Olympus_2.Views`). While the Preview pane is open in the Editor view, the outline gives up width (one share instead of two) so the editor between them stays wide enough to edit in.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SuiteDraftPane` (class) | - | - | the screen's `UserControl`; field `_page` is the page view model it watches |
| `SuiteDraftPane()` | - | - | constructor; calls `InitializeComponent()` |
| `OnAttachedToVisualTree`, `OnDetachedFromVisualTree` | `e` | void | start and stop watching the `TestSuitesView` ancestor's view model (`Watch`) |
| `Watch` (private) | `page` (TestSuitesViewModel?) | void | moves the `PropertyChanged` subscription, then `FitOutline` |
| `OnPageChanged` (private) | sender, `e` | void | on `IsPreviewPaneOpen` or `DesignerView` calls `FitOutline` |
| `FitOutline` (private) | - | void | sets the first column of `ArrangeGrid` to 1* when the Preview pane is open in the Editor view, else 2* |

### SuiteListPane.axaml

`Views/Designer/SuiteListPane.axaml` · 132 lines

The suite list (left panel of the Suites tab), bound to `SuiteListViewModel`. A panel header holds modality filter chips (`ModalityFilters`, `SelectGroupCommand`), a filter text box (`FilterText`), Import Suite... and New Suite (`NewSuiteButton`, enabled by `CanCreateSuite`) whose flyout has a modality combo, a name box and Create Suite. Below: column titles (Suite, Modality, Version, Status, shared-size columns), the `SuiteRows` list (`FilteredSuites` of `SuiteListRow`: name, modality, version label, draft or published badge; `SelectedSuiteRow`; double-tap handler), two empty states (`IsNoSuitesVisible` with Import; `IsNoMatchVisible` with `ClearFilterButton`) and a footer with `SummaryText` and `Message`.

| Region / control | Bound to | Purpose |
|---|---|---|
| modality chips | `ModalityFilters` (`Label`, `IsActive`, `Group`), `SelectGroupCommand` | filter by modality group |
| filter box | `FilterText` | text filter |
| Import Suite... | `ImportCommand` | import a suite file |
| `NewSuiteButton` flyout | `CanCreateSuite`, `NewSuiteChoices` / `NewSuiteChoice` (every modality; one with a suite shows "(has a suite)" and is disabled), `NewSuiteModalityPrompt`, `NewSuiteName`, `CreateSuiteCommand`; `Click` = `OnCreateSuiteClick` | create an empty suite |
| `SuiteRows` | `FilteredSuites`, `SelectedSuiteRow`; `DoubleTapped` = `OnRowsDoubleTapped` | the suites |
| empty states | `IsNoSuitesVisible`, `IsNoMatchVisible`, `ClearFilterCommand` | no suites / no match |
| footer | `SummaryText`, `Message` | counts and last action message |

### SuiteListPane.axaml.cs

`Views/Designer/SuiteListPane.axaml.cs` · 46 lines

Code-behind of the suite list: opens a suite on double-click or Enter. It owns no file dialogs: the Test Suites page supplies them.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SuiteListPane` (class) | - | - | the pane's `UserControl` |
| `SuiteListPane()` | - | - | initialises; adds a bubbling key handler on `SuiteRows` (also for handled events) |
| `OpenSelected` (internal) | - | bool - true when a command ran | when the DataContext has a selected row and an `OpenCommand` that can execute, executes it |
| `OnRowsDoubleTapped` | sender, `e` (`TappedEventArgs`) | void | ignores taps that are not on a `ListBoxItem`; otherwise `OpenSelected()` and marks handled when it ran |
| `OnRowsKeyDown` | sender, `e` (`KeyEventArgs`) | void | Enter with no modifiers runs `OpenSelected()` and marks handled when it ran |
| `OnCreateSuiteClick` | sender, `e` | void | hides the New Suite flyout after Create Suite ran |

### SuitePreviewPane.axaml

`Views/Designer/SuitePreviewPane.axaml` · 96 lines

The preview of the selected suite beside the suite list (namespace `Olympus_2.Views.Designer`), bound to `TestSuitesViewModel`. When `HasPreview`: a header with `PreviewTitle` and `PreviewSubtitle`, a Versions button (`VersionsButton`, opens the version list) and the primary Open Suite (`OpenSuitePrimaryButton`, tooltip `OpenSuiteTip`), which always lands in the suite's draft on Tests and Outline and makes a draft first when there is none; then a scroll area with a label/value grid (tests, input pages, scope, used by), a problems callout (`PreviewHasProblems`, title, summary, first problem, Go To Problems) and the outline (`PreviewOutline` rows `SuitePreviewOutlineRow`, group label or test text). An empty state "Select a suite" shows when `HasNoPreview`.

| Region / control | Bound to | Purpose |
|---|---|---|
| `VersionsButton` | `ShowScreenCommand` with `SuiteScreen.Versions` | open the version list |
| `OpenSuitePrimaryButton` | `OpenSuiteCommand`, `OpenSuiteTip` | open the suite's draft on Tests and Outline |
| facts grid | `PreviewTestsText`, `PreviewPageCount`, `PreviewScopeText`, `PreviewHasUsedBy`, `PreviewUsedByText` | suite summary |
| problems callout, `GoToProblemsButton` | `PreviewHasProblems`, `PreviewProblemsTitle`, `PreviewProblemsSummary`, `PreviewFirstProblem`, `ShowScreenCommand` | draft problems |
| outline list | `PreviewOutline` | groups and tests |
| empty state | `HasNoPreview` | nothing selected |

### SuitePreviewPane.axaml.cs

`Views/Designer/SuitePreviewPane.axaml.cs` · 13 lines

Code-behind; only initialises the component.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SuitePreviewPane` (class) | - | - | the pane's `UserControl` |
| `SuitePreviewPane()` | - | - | constructor; calls `InitializeComponent()` |

### SuiteSeedBanner.axaml

`Views/Designer/SuiteSeedBanner.axaml` · 18 lines

The test-suite upgrade banner, bound to `SuiteSeedBannerViewModel` (placed as `<views:SuiteSeedBanner DataContext="{Binding SeedBanner}" />`). A warning callout, visible by `IsVisible`, with the wrapped `Message` and a Try Again button (`CanTryAgain`, `TryAgainCommand`).

| Region / control | Bound to | Purpose |
|---|---|---|
| callout | `IsVisible` | banner visibility |
| message | `Message` | failure, postponed or fallback text |
| Try Again | `CanTryAgain`, `TryAgainCommand` | retry the upgrade |

### SuiteSeedBanner.axaml.cs

`Views/Designer/SuiteSeedBanner.axaml.cs` · 12 lines

Code-behind; only initialises the component.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SuiteSeedBanner` (class) | - | - | the banner `UserControl` |
| `SuiteSeedBanner()` | - | - | constructor; calls `InitializeComponent()` |

### SuiteToolbar.axaml

`Views/Designer/SuiteToolbar.axaml` · 143 lines

The suite toolbar (redesign C1, stage 0), bound to `TestSuitesViewModel`: one band (`ScreenHeader`, `ToolbarBand`) over every screen of the open draft, in the breadcrumb's place. Left: Back to the suite list (`BackToSuitesButton`), the suite name and the draft chip (`DraftChip`). Right: the Preview switch (visible on Tests and Outline in the Editor view), the problems chip, Save Draft, Publish, the one Primary Add Test (a menu), More (a menu of the other draft actions) and, at the right end, the View switch Editor / Graph / Code (visible on Tests and Outline).

| Region / control | Bound to | Purpose |
|---|---|---|
| `BackToSuitesButton` | `BackToListCommand` | back to the suite list |
| `SuiteName`, `DraftChip` | `List.SelectedSuite.Name`, `Draft.DraftChipText`, `Draft.DraftChipTip` | which suite and draft |
| `PreviewSwitch` | `ShowsPreviewSwitch`, `IsPreviewPaneOpen` | push the preview in beside the editor |
| `ProblemsChip` | `Draft.HasProblemsToShow`, `Draft.ProblemsChipText`, `Draft.HasErrors`, `ShowScreenCommand` with `SuiteScreen.Problems` | open the Problems screen |
| `SaveDraftButton` | `Draft.SaveCommand` | Save Draft (Ctrl+S) |
| `PublishButton` | `ShowScreenCommand` with `SuiteScreen.Publish` | Publish... |
| `AddTestButton` menu (`AddBlankTestItem`, `AddFromPatternItem`, `DuplicateTestItem`) | `AddBlankTestCommand`, `AddFromPatternCommand`, `DuplicateSelectedTestCommand` | add a test; each runs on Tests and Outline through the leave check |
| `MoreButton` menu (`UndoItem`, `RedoItem`, `SuiteHeaderItem`, `SaveToLibraryItem`, `TryOnUnitItem`) | `Draft.UndoCommand`, `Draft.RedoCommand`, `ShowScreenCommand` (Tests and outline, Input pages, Scope, Preview and try, Versions), `ShowSuiteHeaderCommand`, `SaveSelectedToLibraryCommand` (enabled by `CanSaveSelectedToLibrary`), `Draft.TryOnUnitCommand` | the other draft actions |
| `DesignerViewSwitch` | `ShowsViewSwitch`, `IsEditorView`, `IsGraphView`, `IsCodeView` | the View switch |

### SuiteToolbar.axaml.cs

`Views/Designer/SuiteToolbar.axaml.cs` · 13 lines

Code-behind; only initialises the component.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SuiteToolbar` (class) | - | - | the toolbar's `UserControl` |
| `SuiteToolbar()` | - | - | constructor; calls `InitializeComponent()` |

### TestCalculationPanel.axaml

`Views/Designer/TestCalculationPanel.axaml` · 162 lines

The Calculation And Limits panel, bound to `TestEditorViewModel`: the sub-tab of the Definition tab of the Edit Test screen, and a part of the editor beside the outline (`TestEditorScroll`). A scroller of three cards. When `!IsNumeric`: an empty card ("This test has no calculation"; a checklist test). When `IsNumeric`: "Calculation" (`CalculationGroup`): a Formula Reference flyout button (`FormulaReferenceText` in a selectable block), the `FormulaTextEditor` (`Formula`, `FormulaContext`) with an "Edit in a Larger Window" button (`ExpandFormulaCommand`, parameter "Formula"), the base formula hint (`BaseFormula`, `IsFormulaChanged`), a typeset preview (`FormulaPreview`, `MathBlock` on `Formula`, `FormulaSymbols`), the input page docked under the formula (`PageDock`: an `InputPageDock` on `PagePicker`, shown when there is a picker), Result unit (`ResultUnit`) and Decimals (`Decimals`, 0 to 6) each with a "Base:" hint. When `HasLimits`: "Limits" (`LimitsGroup`): a quick-set callout (`QuickFillPercentBox`, `QuickFillInputBox` over `Inputs`, Apply = `QuickFillCommand`) and three formula editors `LimitMinEditor`, `LimitMaxEditor`, `LimitPassEditor` (`LimitMin`, `LimitMax`, `LimitPass`, contexts `LimitContext`, `LimitPassContext`) each with an expand button (parameters "LimitMin", "LimitMax", "LimitPass") and base hints (`IsLimitsChanged`).

| Region / control | Bound to | Purpose |
|---|---|---|
| no-calculation card | `IsNumeric` | explains checklist tests |
| Formula Reference flyout | `GuideSections` | the formula guide as titled sections, drawn like the formula dialog |
| `FormulaTextEditor`, `FormulaPreview` | `Formula`, `FormulaContext`, `FormulaSymbols` | result formula and typeset preview |
| Result unit, Decimals | `ResultUnit`, `Decimals` | display of the result |
| quick fill | `QuickFillPercent`, `QuickFillInput`, `QuickFillCommand` | set limits as a percent of a target |
| limit editors | `LimitMin`, `LimitMax`, `LimitPass`, `ExpandFormulaCommand` | limit formulas |

### TestCalculationPanel.axaml.cs

`Views/Designer/TestCalculationPanel.axaml.cs` · 47 lines

Code-behind (namespace `Olympus_2.Views`). A reference picked on the docked input page goes in at the formula box's caret.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TestCalculationPanel` (class) | - | - | the panel's `UserControl` |
| `TestCalculationPanel()` | - | - | constructor; calls `InitializeComponent()` |
| `OnDataContextChanged` (override) | `e` | void | moves the `ReferencePicked` subscription to the new form's `PagePicker` and the form's `PropertyChanged` subscription; refreshes the picker (the suite's pages may have changed) |
| `OnFormChanged` (private) | sender, `e` | void | a change of `OwnedPage` or `SharedPagesRead` refreshes the picker |
| `OnReferencePicked` (private) | `reference` (string) | void | only the panel on screen inserts: `FormulaTextEditor.InsertReference(reference)` |

### TestComparisonPane.axaml

`Views/Designer/TestComparisonPane.axaml` · 51 lines

The comparison of a layer's test with the base test, bound to `TestComparisonViewModel`. Local styles (`cmp-row`, `cmp-row.changed` with a warning-tinted background). A notice line (`Notice`), a summary hint (`Summary`), a Field / Base / This scope header, the rows (`RowList`, `Rows` of `TestComparisonRow`: `Field`, `BaseText`, `ScopeText`; changed rows tinted and bold) and a "Changed steps" list (`StepChangeList`, `StepChanges`, shown when `HasStepChanges`).

| Region / control | Bound to | Purpose |
|---|---|---|
| `NoticeText`, summary | `Notice`, `Summary` | why there is or is not a comparison |
| `RowList` | `Rows`, `IsChanged` | field by field comparison |
| `StepChangeList` | `HasStepChanges`, `StepChanges` | walkthrough steps that differ |

### TestComparisonPane.axaml.cs

`Views/Designer/TestComparisonPane.axaml.cs` · 13 lines

Code-behind; only initialises the component.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TestComparisonPane` (class) | - | - | the pane's `UserControl` |
| `TestComparisonPane()` | - | - | constructor; calls `InitializeComponent()` |

### TestEditorPane.axaml

`Views/Designer/TestEditorPane.axaml` · 19 lines

The Definition tab of the Edit Test screen, bound to `TestEditorViewModel`: a `TabControl` (`DefinitionTabs`, sub-tab style) with Identity (`TestIdentityPanel`), Input (`TestInputPanel`) and Calculation And Limits (`TestCalculationPanel`); each panel scrolls on its own and inherits the DataContext.

| Region / control | Bound to | Purpose |
|---|---|---|
| `DefinitionTabs` | - | switch between the three panels |

### TestEditorPane.axaml.cs

`Views/Designer/TestEditorPane.axaml.cs` · 13 lines

Code-behind; only initialises the component.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TestEditorPane` (class) | - | - | the pane's `UserControl` |
| `TestEditorPane()` | - | - | constructor; calls `InitializeComponent()` |

### TestEditorScroll.axaml

`Views/Designer/TestEditorScroll.axaml` · 30 lines

The test editor beside the outline on Tests and Outline (redesign C1, stage 1), bound to `TestEditorViewModel` (namespace `Olympus_2.Views`). A strip `TabControl` (`EditorTabs`) with two tabs. Tab "Test": one scroll (`EditorScroll`) holding a title block (`Section`, `Name`, an `Id` chip), then `TestIdentityPanel`, `TestInputPanel` and `TestCalculationPanel` one under the other. Tab "Walkthrough": a `WalkthroughEditorPane` on `Walkthrough`. The Edit Test screen keeps the sub-tabbed form (`TestEditorPane`) for layer and library tests.

| Region / control | Bound to | Purpose |
|---|---|---|
| `EditorTabs` | - | Test / Walkthrough |
| title block | `Section`, `Name`, `Id` | which test |
| `EditorScroll` | - | the identity, input and calculation panels in one scroll |
| Walkthrough tab | `Walkthrough` | the walkthrough editor |

### TestEditorScroll.axaml.cs

`Views/Designer/TestEditorScroll.axaml.cs` · 32 lines

Code-behind of the editor beside the outline.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TestEditorScroll` (class) | - | - | the editor's `UserControl` |
| `TestEditorScroll()` | - | - | constructor; calls `InitializeComponent()` and adds a bubbling `GotFocus` handler (also for handled events) on `EditorScroll` |
| `OnFieldFocused` (private) | sender, `e` (FocusChangedEventArgs) | void | the panels keep their own scrollers, which stop the request to bring a focused field into view; so the outer scroll follows the focus: a field below or above the visible part is scrolled into view |

### TestIdentityPanel.axaml

`Views/Designer/TestIdentityPanel.axaml` · 142 lines

The Identity sub-tab, bound to `TestEditorViewModel`; three form cards in a scroller. "Identity" (`IdentityGroup`): Test id box (editable by `IsIdEditable`; `IdErrorText` under it shows `IdError` when a typed id is refused) with Rename... (`RenameCommand`, `CanRename`), Name (`Name`, "Base:" hint when `IsNameChanged`), Group (`Section`); a rename callout (`IsRenaming`: `NewId`, `RenameCountText`, `RenameError`, Rename = `ApplyRenameCommand`, Cancel = `CancelRenameCommand`); Kind combo (`TestEditorViewModel.KindChoices`, `Kind`) and, when `HasForEachOptions`, a "For each" combo (`ForEachOptions`, `SelectedForEach`). "When this test applies": formula editors `ConditionEditor` (`Condition`, `ConditionContext`, `ConditionProblem`) and `AppliesEditor` (`AppliesWhen`, `AppliesContext`, `AppliesProblem`), each with an expand button (`ExpandFormulaCommand`, parameters "Condition" and "Applies"). "Reference and criteria": Reference and Criteria text boxes.

| Region / control | Bound to | Purpose |
|---|---|---|
| id, name, group | `Id`, `IsIdEditable`, `IdError`, `Name`, `BaseName`, `IsNameChanged`, `Section` | identify the test |
| rename callout | `IsRenaming`, `NewId`, `RenameCountText`, `RenameError`, `ApplyRenameCommand`, `CancelRenameCommand` | rename the id across the draft |
| Kind, For each | `KindChoices`, `Kind`, `HasForEachOptions`, `ForEachOptions`, `SelectedForEach` | test kind and component repetition |
| `ConditionEditor`, `AppliesEditor` | `Condition`, `AppliesWhen`, contexts and problem texts | when the test is included or applies |
| Reference, Criteria | `Reference`, `Criteria` | source and criteria text |

### TestIdentityPanel.axaml.cs

`Views/Designer/TestIdentityPanel.axaml.cs` · 13 lines

Code-behind; only initialises the component.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TestIdentityPanel` (class) | - | - | the panel's `UserControl` |
| `TestIdentityPanel()` | - | - | constructor; calls `InitializeComponent()` |

### TestInputPanel.axaml

`Views/Designer/TestInputPanel.axaml` · 78 lines

The Input sub-tab, bound to `TestEditorViewModel`. An "Inputs" card (`InputsGroup`) with Add Input (`AddInputButton`, `AddInputCommand`), a column header (Id, Label, Unit, Target, Readings, Symbol) and the rows (`InputRows`, `Inputs` of `InputRowViewModel`): text boxes for Id, Unit, Target (`Nominal`), Readings (placeholder "1, 2-20 or n", tooltip `ReadingsProblem`) and Symbol commit on lost focus (their setters trim or parse); Label commits live; a Remove Input icon button runs the editor's `RemoveInputCommand` with the row. `RemoveInputMessage` shows below. A second card "Input pages" (`InputPagesGroup`) hosts `InputPagePanel` (`InputPagePanelHost`).

| Region / control | Bound to | Purpose |
|---|---|---|
| `AddInputButton` | `AddInputCommand` | add an input row |
| `InputRows` | `Inputs`, row `Id`, `Label`, `Unit`, `Nominal`, `Readings`, `Symbol`, `ReadingsProblem` | edit inputs |
| remove button | ancestor `TestInputPanel` DataContext `RemoveInputCommand` | remove a row |
| `RemoveInputMessageText` | `RemoveInputMessage` | why a removal was refused |
| `InputPagePanelHost` | inherited `TestEditorViewModel` | the owned and shared input pages |

### TestInputPanel.axaml.cs

`Views/Designer/TestInputPanel.axaml.cs` · 13 lines

Code-behind; only initialises the component.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TestInputPanel` (class) | - | - | the panel's `UserControl` |
| `TestInputPanel()` | - | - | constructor; calls `InitializeComponent()` |

### TryDraftView.axaml

`Views/Designer/TryDraftView.axaml` · 74 lines

The Try This Draft On Unit dialog content, bound to `TryDraftViewModel`; Enter = `StartCommand` and Esc = `CancelCommand` through `DialogKeys`. A card of extra-large width: header (`Title`, lead = `Description`), body grid (an info callout with `ProblemsNote` when `HasProblemsNote`; a search box `SearchBox` over `SearchText`, "Site, make, model or serial number"; a panel with SITE / MAKE / MODEL / SERIAL NUMBER headings and the `UnitList` (`Rows` of `TryDraftUnitRow`, `SelectedRow`) or `EmptyText` when `IsEmpty`; a "Pick a unit to start." hint when `HasNoSelection`) and a footer (Cancel and Start Trial Run = `StartCommand`). A local style gives the list items the header's inset and a constant border width.

| Region / control | Bound to | Purpose |
|---|---|---|
| `ProblemsNoteText` | `HasProblemsNote`, `ProblemsNote` | draft problem count note |
| `SearchBox` | `SearchText` | filter units |
| `UnitList` | `Rows`, `SelectedRow`, `IsEmpty`, `EmptyText` | choose the unit |
| hint | `HasNoSelection` | prompts to pick a unit |
| footer | `CancelCommand`, `StartCommand` | cancel or start |

### TryDraftView.axaml.cs

`Views/Designer/TryDraftView.axaml.cs` · 13 lines

Code-behind; only initialises the component.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TryDraftView` (class) | - | - | the dialog content `UserControl` |
| `TryDraftView()` | - | - | constructor; calls `InitializeComponent()` |

### VersionListPane.axaml

`Views/Designer/VersionListPane.axaml` · 135 lines

The Versions screen of a suite (and any `VersionListViewModel`), bound to `VersionListViewModel`. Two alternative headers: a screen header with Back To Suites (`BackCommand`, shown when set), `SubjectName` and a lead (when `SubjectName` is not empty), or a plain panel header with `VersionsTitle`. Body: a "Versions" panel with a toolbar (New Draft From..., Export..., divider, Retire, Delete Draft; each enabled by `CanNewDraftFrom`, `CanExport`, `CanRetire`, `CanDeleteDraft`), the table (`Rows` of `IVersionRow`: label, state badge chosen by comparing `State` to Draft, Published or Retired, `DateText`, `Note`; `SelectedRow`), a "Compare" panel ("Compare with" combo over `Rows`/`CompareWithRow`, Compare = `CompareCommand` enabled by `CanCompare`; an empty state, or the diff content: a `ContentControl` whose `DiffContent` of type `SuiteDiffViewModel` is drawn by `SuiteDiffView`, and Close = `CloseDiffCommand`), and `Message`.

| Region / control | Bound to | Purpose |
|---|---|---|
| headers | `SubjectName`, `BackCommand`, `VersionsTitle` | suite screen header or plain panel header |
| toolbar | `NewDraftFromCommand`, `ExportCommand`, `RetireCommand`, `DeleteDraftCommand` and their `Can...` flags | actions on the selected version |
| versions list | `Rows`, `SelectedRow` | all versions |
| compare | `CompareWithRow`, `CompareCommand`, `CanCompare`, `HasDiff`, `DiffContent`, `CloseDiffCommand` | compare two versions |
| message | `Message` | last result |

### VersionListPane.axaml.cs

`Views/Designer/VersionListPane.axaml.cs` · 16 lines

Code-behind of the version list pane. It has no logic and owns no file dialogs: the Test Suites page supplies the pickers (`SuiteListViewModel.PickSavePath`).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `VersionListPane` (class) | - | - | the pane's `UserControl` |
| `VersionListPane()` | - | - | initialises |

### WalkthroughEditorPane.axaml

`Views/Designer/WalkthroughEditorPane.axaml` · 16 lines

The Walkthrough tab of the Edit Test screen, bound to `WalkthroughEditorViewModel`: a sub-tab `TabControl` (`WalkthroughTabs`) with Overview (`WalkthroughOverviewPanel`) and Steps (`WalkthroughStepsPanel`).

| Region / control | Bound to | Purpose |
|---|---|---|
| `WalkthroughTabs` | - | Overview and Steps sub-tabs |

### WalkthroughEditorPane.axaml.cs

`Views/Designer/WalkthroughEditorPane.axaml.cs` · 16 lines

Code-behind with only the constructor; the Steps panel owns the picture helpers.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `WalkthroughEditorPane` (class) | - | - | the pane's `UserControl` |
| `WalkthroughEditorPane()` | - | - | constructor; calls `InitializeComponent()` |

### WalkthroughOverviewPanel.axaml

`Views/Designer/WalkthroughOverviewPanel.axaml` · 202 lines

The Overview sub-tab, bound to `WalkthroughEditorViewModel`; a scroller with two columns (2*:3*). Left: "Purpose" (`PurposeBox`, multi-line `Purpose`), "Equipment" (`AddEquipmentButton`; empty state `NoEquipment`; `EquipmentList` of `WalkthroughTextRowViewModel` with a text box and Move Up, Move Down, Remove buttons; a removal confirmation strip `RemoveEquipmentStrip`, `IsConfirmingRemoveEquipment`) and "Notes" (`AddNoteButton`, `NoNotes`, `NoteList` with the same row buttons, `RemoveNoteStrip`). Right: "Manufacturer notes" (`AddManufacturerNoteButton`, a Make / Model / Note / Actions header, `NoManufacturerNotes`, `ManufacturerNoteList` of `ManufacturerNoteRowViewModel` with make and model combos (`MakeChoices`/`Make`, `ModelChoices`/`ModelText`), a note box and a Remove button, and `RemoveManufacturerNoteStrip`). Row commands are reached through the nearest `UserControl` ancestor's view model; the Remove question shares `RemoveConfirmText` and `CancelRemoveCommand`.

| Region / control | Bound to | Purpose |
|---|---|---|
| `PurposeBox` | `Purpose` | what the test is for |
| equipment list and strip | `Equipment`, `AddEquipmentCommand`, `MoveEquipmentUpCommand`, `MoveEquipmentDownCommand`, `AskRemoveEquipmentCommand`, `RemoveEquipmentCommand`, `PendingEquipment`, `IsConfirmingRemoveEquipment` | equipment to bring |
| notes list and strip | `Notes`, `AddNoteCommand`, `MoveNote...`, `AskRemoveNoteCommand`, `RemoveNoteCommand`, `PendingNote`, `IsConfirmingRemoveNote` | cautions shown at the top of the walkthrough |
| manufacturer notes and strip | `ManufacturerNotes`, `AddManufacturerNoteCommand`, `AskRemoveManufacturerNoteCommand`, `RemoveManufacturerNoteCommand`, `PendingManufacturerNote`, `IsConfirmingRemoveManufacturerNote` | notes per make and model |

### WalkthroughOverviewPanel.axaml.cs

`Views/Designer/WalkthroughOverviewPanel.axaml.cs` · 13 lines

Code-behind; only initialises the component.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `WalkthroughOverviewPanel` (class) | - | - | the panel's `UserControl` |
| `WalkthroughOverviewPanel()` | - | - | constructor; calls `InitializeComponent()` |

### WalkthroughPreviewPanel.axaml

`Views/Designer/WalkthroughPreviewPanel.axaml` · 52 lines

The Preview tab of the Edit Test screen, bound to `TestEditorViewModel`. Local styles: the scroller scrolls sideways only when `Fit` is on; `LargePreview` scales the preview by 1.3. A top panel with a Unit combo (`PreviewUnitBox`, `PreviewUnits`, `SelectedPreviewUnit`), the Fit To Tablet Width check box (`FitToTabletWidthBox`, `FitToTabletWidth`) and an explanatory label. Below, a scroller (class `Fit` bound to `FitToTabletWidth`) holds a frame (`WalkthroughPreviewFrame`, width `PreviewWidth`, max width the form-card token) containing a `LayoutTransformControl` (scaled unless fitting) with a `WalkthroughEntryView` (`WalkthroughPreviewEntry`) on `WalkthroughPreview`.

| Region / control | Bound to | Purpose |
|---|---|---|
| `PreviewUnitBox` | `PreviewUnits`, `SelectedPreviewUnit` | pick the unit the preview uses |
| `FitToTabletWidthBox` | `FitToTabletWidth` | draw at the tablet's width |
| `WalkthroughPreviewFrame` | `PreviewWidth` | width of the drawn preview |
| `WalkthroughPreviewEntry` | `WalkthroughPreview` | the walkthrough as the physicist sees it |

### WalkthroughPreviewPanel.axaml.cs

`Views/Designer/WalkthroughPreviewPanel.axaml.cs` · 13 lines

Code-behind; only initialises the component.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `WalkthroughPreviewPanel` (class) | - | - | the panel's `UserControl` |
| `WalkthroughPreviewPanel()` | - | - | constructor; calls `InitializeComponent()` |

### WalkthroughStepsPanel.axaml

`Views/Designer/WalkthroughStepsPanel.axaml` · 178 lines

The Steps sub-tab, bound to `WalkthroughEditorViewModel`. Local styles make the step number a round handle (`StepHandle`, size-all cursor). One panel: header with "Steps", `StepCountText` and Add Step (`AddStepButton`); body: an empty state (`!HasSteps`), the `StepList` (`Steps` of `WalkthroughStepViewModel`, `SelectedStep`; non-scrolling `StackPanel`; each item = a thin drop zone `StepDropZone` with a hidden `DropLine`, then a `StepCard`: number handle, step text box, picture area (loading text, empty-picture callout, "Image missing", an `Image` fed by the `StepBitmap` multi-converter from the step and `ImageBytes`, a caption box when `IsCaptionVisible`) and an icon toolbar: Add or Replace Picture (`Click` = `OnPickPictureClick`), Remove Picture, Move Up, Move Down, Duplicate, Remove Step), two confirmation strips (`RemoveStepStrip` for steps, `RemovePictureStrip`), the final drop zone `EndDropZone` and the primary Add Step (`AddStepBottomButton`).

| Region / control | Bound to | Purpose |
|---|---|---|
| `AddStepButton`, `AddStepBottomButton` | `AddStepCommand` | add a step at the end |
| `StepList` | `Steps`, `SelectedStep` | the step cards |
| step drop zones | class `StepDropZone` | where a dragged card or picture file lands |
| number handle | `Number` | drag handle for reordering |
| picture area | `IsImageLoading`, `HasImage`, `ImageMissing`, `ImageBytes`, `Caption`, `IsCaptionVisible` | the step's picture |
| toolbar | `AskRemovePictureCommand`, `MoveStepUpCommand`, `MoveStepDownCommand`, `DuplicateStepCommand`, `AskRemoveStepCommand` | per-step actions |
| `RemoveStepStrip`, `RemovePictureStrip` | `IsConfirmingRemoveStep`, `IsConfirmingRemovePicture`, `RemoveConfirmText`, `RemoveStepCommand`, `RemovePictureCommand`, `PendingStep`, `PendingPicture`, `CancelRemoveCommand` | confirm removals |

### WalkthroughStepsPanel.axaml.cs

`Views/Designer/WalkthroughStepsPanel.axaml.cs` · 391 lines

The behaviour of the Steps panel: drag to reorder cards, Alt+Up/Down, picture add (picker, paste, file drop) and the bitmap converter. Static drag format `olympus.walkthrough-step` (carries the dragged step's index as text); accepted picture extensions .png .jpg .jpeg .bmp .webp. Fields: `_editor` (the current view model, whose `ImageRejected` event it listens to), `_press`/`_pressAt`/`_pressStep` (pending drag), `_dropLine` (the visible drop line).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `WalkthroughStepsPanel` (class) | - | - | the panel's `UserControl` |
| `StepBitmap` (static converter) | - | IMultiValueConverter | the picture converter bound by the card's `Image` |
| `WalkthroughStepsPanel()` | - | - | initialises; allows drop on the panel; adds a tunnelling key handler, drag over/leave/drop handlers, and pointer press/move/release/capture-lost handlers on `StepList`; attaches to the current editor |
| `OnDataContextChanged` | `e` (EventArgs) | void | re-attaches to the new `WalkthroughEditorViewModel` |
| `Attach` | `editor` (WalkthroughEditorViewModel?) | void | swaps the `ImageRejected` subscription from the old editor to the new one |
| `OnImageRejected` (static) | `message` (string) | void | shows a "Picture not added" warning notice (`UserNotices.Warn`) |
| `IsImageFileName` (public static) | `name` (string?) | bool | true when the name has one of the accepted picture extensions (case-insensitive) |
| `AddStepWithPictureAsync` | `index` (int); `sourceBytes` (byte[]) | Task of WalkthroughStepViewModel? | forwards to the editor's `AddStepWithPictureAsync`; null with no editor |
| `OnPickPictureClick` (async void) | sender (button with step DataContext), `e` | void | shows the picture picker and, if bytes were read, calls `step.SetImageFromBytesAsync` |
| `PickImageBytesAsync` | - | Task of byte[]? | opens the image file picker (single file) and reads the chosen file; null when cancelled or no top level |
| `ReadBytesAsync` (static) | `item` (IStorageItem) | Task of byte[]? | reads a storage file; a file larger than `ContentImageStore.MaxSourceBytes` returns an empty array (so the store refuses it) without reading it; null for a non-file or on IO, permission, invalid-operation or not-supported errors (logged) |
| `PastePictureAsync` | `step` (WalkthroughStepViewModel); `inTextBox` (bool) | Task | from the clipboard: if pressed in a text box and the clipboard has text, does nothing; else takes the first image file, or (when there are no files) a bitmap converted to PNG by `ExportService.ToPng`, and sets it on the step; clipboard errors are logged |
| `OnPaneKeyDown` | sender, `e` | void | for keys inside the step list: Alt+Up / Alt+Down move the card (`MoveStepUp`/`MoveStepDown`) and refocus it; Ctrl+V starts `PastePictureAsync` for the card (not marked handled, so a text box still pastes text) |
| `FocusCardLater` | `step` | void | posts (Loaded priority) a focus on the card's container after a move rebuilt the list |
| `IsInStepList` | `source` (object?) | bool | true when the event source is the list or inside it |
| `StepOf` (static) | `source` (object?) | WalkthroughStepViewModel? | the step of the `ListBoxItem` containing the source |
| `OnStepPointerPressed` | sender, `e` | void | records a drag candidate for a left press that is not on a text box, button, image or drop zone |
| `OnStepPointerMoved` (async void) | sender, `e` | void | once past the drag threshold, clears the press and runs `DragDrop.DoDragDropAsync` with the step's current index (invariant text); hides the drop line afterwards |
| `OnPointerEnded` | sender, `e` | void | clears the pending press |
| `ClearPress` | - | void | resets the pending drag fields |
| `DropZoneOf` (static) | `start` (Visual?) | Border? | the nearest border (self or ancestor) with class `StepDropZone` |
| `InsertionPosition` | `e` (DragEventArgs) | int? | the step position a drop would take: over a zone, that zone (the end zone = step count); over a card, before it in its upper half, after it in its lower half; null elsewhere |
| `ImageFilesOf` (static) | `e` | IReadOnlyList of IStorageItem | dragged files with an accepted picture extension |
| `OnDragOver` | sender, `e` | void | step drag: shows the drop line at the insertion position (Move) or hides it; picture-file drag: Copy effect, a line over a zone and none over a card; anything else: no drop |
| `OnDragLeave` | sender, `e` | void | hides the drop line |
| `OnDrop` (async void) | sender, `e` | void | step drag: parses the source index and calls `MoveStep(from, position-1 when moving down)`; picture files: reads each file; the first dropped on a card replaces that card's picture and later ones become new steps after it; on a zone each becomes a new step at the running position; unreadable files raise the rejected toast |
| `ShowDropLine` | `position` (int) | void | hides the old line and shows the `DropLine` in the zone before the card at that position (or the end zone) |
| `HideDropLine` | - | void | hides the current drop line |
| `StepBitmapConverter` (private class) | - | - | multi-value converter (step, image bytes) to Bitmap; keeps one bitmap per step in a `ConditionalWeakTable` while the bytes reference stays the same; decodes with `StepImageLoader.PictureOf` |
| `StepBitmapConverter.Convert` | `values` (step, bytes), `targetType`, `parameter`, `culture` | object? - Bitmap or null | returns the cached bitmap when the bytes are the same instance; null (after retiring the cached bitmap) when there are no bytes; otherwise decodes a new bitmap, retires the old one and caches the new |
| `StepBitmapConverter.Retire` | `step` | void | removes the step's cached bitmap and posts its disposal at background priority |

## Views/Reporting

| File | Lines |
|---|---|
| [BlockPalettePane.axaml](#blockpalettepaneaxaml) | 56 |
| [BlockPalettePane.axaml.cs](#blockpalettepaneaxamlcs) | 79 |
| [BlockPropertiesPane.axaml](#blockpropertiespaneaxaml) | 125 |
| [BlockPropertiesPane.axaml.cs](#blockpropertiespaneaxamlcs) | 36 |
| [PublishTemplateView.axaml](#publishtemplateviewaxaml) | 102 |
| [PublishTemplateView.axaml.cs](#publishtemplateviewaxamlcs) | 13 |
| [ReportPreviewPane.axaml](#reportpreviewpaneaxaml) | 99 |
| [ReportPreviewPane.axaml.cs](#reportpreviewpaneaxamlcs) | 40 |
| [TemplateListPane.axaml](#templatelistpaneaxaml) | 122 |
| [TemplateListPane.axaml.cs](#templatelistpaneaxamlcs) | 16 |

### BlockPalettePane.axaml

`Views/Reporting/BlockPalettePane.axaml` · 56 lines

The block palette of the report designer (DataContext `BlockPaletteViewModel`): a panel with a header ("Blocks" and `CountText`), an instruction line, an error line for the last refused insert (`Message`) and a scroll area listing groups (catalogue block types, then presets). Each group is a header and a zebra `ListBox` of entries showing an icon, label and hint.

| Region / control | Bound to | Purpose |
|---|---|---|
| Header | `CountText` | Number of blocks. |
| `MessageText` | `Message`, `HasMessage` | Why the last insert was refused. |
| `GroupList` ItemsControl | `Groups` (`PaletteGroup.Name`, `Entries`) | Palette groups. |
| Entry ListBox row | `PaletteEntry.Icon`, `Label`, `Hint` | One insertable block or preset. |

### BlockPalettePane.axaml.cs

`Views/Reporting/BlockPalettePane.axaml.cs` · 79 lines

Code-behind that adds double-click/Enter insertion and drag start for palette entries. A left press is remembered (not handled) until the pointer passes the drag threshold; then a drag with `BlockDrag` data starts.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BlockPalettePane` (partial class : UserControl) | - | - | The pane; fields `_press`, `_pressAt`, `_pressEntry` hold the pending press. |
| `BlockPalettePane` ctor | - | - | Registers tunnelled pointer pressed/moved/released handlers (moved and released also for handled events), PointerCaptureLost, DoubleTapped and KeyDown. |
| `BlockPalettePane.Vm` | - | `BlockPaletteViewModel?` | DataContext cast. |
| `BlockPalettePane.EntryOf` | `source` (object?) | `PaletteEntry?` | The entry of the list item that contains the event source. |
| `BlockPalettePane.OnPointerPressed` | `sender`; `e` | void | Clears any pending press; for a left press on an entry stores the event, position and entry. |
| `BlockPalettePane.OnPointerMoved` | `sender`; `e` | void (async void) | When a press is pending and the pointer exceeds `DragThreshold`, clears the press, returns if the view model cannot edit, otherwise awaits `DragDrop.DoDragDropAsync` with a Copy `BlockDrag` of the entry id. |
| `BlockPalettePane.OnPointerEnded` | `sender`; `e` | void | Clears the pending press (release or capture lost). |
| `BlockPalettePane.Clear` | - | void | Resets the press fields. |
| `BlockPalettePane.OnDoubleTapped` | `sender`; `e` | void | Calls `InsertAfterSelected(entry)` for the tapped entry. |
| `BlockPalettePane.OnKeyDown` | `sender`; `e` | void | Enter on an entry inserts it after the selected block and handles the key. |

### BlockPropertiesPane.axaml

`Views/Reporting/BlockPropertiesPane.axaml` · 125 lines

The report designer's properties pane (DataContext `BlockPropertiesViewModel`): one generic form built from the block catalogue, in a scroll viewer that is disabled when the draft cannot be edited. It shows a title, a "No block selected" state (page and style settings follow), the last refused change message, a list of fields where each shows only the editor its kind needs (text box, number box with range hint, check box, combo box, suite test/section picker with "not in suite" hint, ordered tick list with Move Up/Down, list of lines with Remove/Add Line, info rows with label/value, picture buttons), and, for a block, the "Show this block only when" condition box with its problem text and the Internal tick. Text boxes commit on LostFocus.

| Region / control | Bound to | Purpose |
|---|---|---|
| `TitleText` | `Title` | Pane title. |
| `NoBlockState` | `HasBlock` (negated) | Empty state when nothing is selected. |
| `MessageText` | `Message`, `HasMessage` | Refusal message. |
| `FieldList` | `Fields` (`PropertyFieldViewModel`: `Label`, `ShowsLabel`, `IsText`/`Text`, `IsNumber`/`NumberText`/`RangeText`/`HasRange`, `IsFlag`/`Flag`, `IsChoice`/`Choices`/`Selected`, `IsPicker`/`PickerOptions`/`SelectedPicker`/`NotInSuite`, `IsOptionList`/`Options`, `IsMultiSection`, `IsList`/`Lines`/`AddLineCommand`, `IsRows`/`Rows`/`AddRowCommand`, `IsImage`/`ImageName`/`HasImage`/`NoImage` and picture commands) | One editor per property. |
| `BlockExtras` with `WhenBox`, `WhenProblemText`, `InternalBox` | `When`, `WhenProblem`, `HasWhenProblem`, `Internal`, `InternalLabel` | Block visibility condition and Internal flag. |

### BlockPropertiesPane.axaml.cs

`Views/Reporting/BlockPropertiesPane.axaml.cs` · 36 lines

Code-behind that supplies the file picker for picture fields.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BlockPropertiesPane` (partial class : UserControl) | - | - | The pane. |
| `BlockPropertiesPane` ctor | - | - | Initialises and calls `Attach`. |
| `BlockPropertiesPane.OnDataContextChanged` | `e` | void | Calls `Attach` after each DataContext change. |
| `BlockPropertiesPane.Attach` | - | void | If the DataContext is a `BlockPropertiesViewModel`, sets its `PickImageFile` delegate to `PickImageAsync`. |
| `BlockPropertiesPane.PickImageAsync` | - | `Task<string?>` - local path or null | `PageViewHelpers.OpenFileAsync`: file picker "Choose Picture" (images, single file); the local path, or null if no top level or none chosen. |

### PublishTemplateView.axaml

`Views/Reporting/PublishTemplateView.axaml` · 102 lines

Dialog for publishing a draft report-template version (DataContext `PublishTemplateViewModel`). A card with header ("Publish Template Version" and lead), a body and footer. Body sections: "Before you publish" (a warning callout listing blocking errors, or "No errors"), "Warnings" (non-blocking), "Change note" (multi-line box, disabled after publishing), "What changes" (diff summary and a scrollable list of diff lines with heading and detail), and after publishing a result line. Footer: error message, Cancel/Close, Publish (enabled by `CanPublish`).

| Region / control | Bound to | Purpose |
|---|---|---|
| `ErrorsCallout`, `NoErrorsLine` | `HasErrors`, `Errors` | Blocking errors or the all-clear. |
| Warnings list | `HasWarnings`, `Warnings` | Non-blocking warnings. |
| `ChangeNoteBox` | `ChangeNote`; enabled when not `HasPublished` | Required note for the version history. |
| `DiffSummaryText` and diff list | `Diff.Summary`, `Diff.Lines` (`DiffLine.Heading`, `Detail`) | What changes since the last published version. |
| `ResultText` | `ResultMessage`, `HasPublished` | Result after publishing. |
| Footer `DialogFooter` | `ErrorMessage`, `CancelText`, `CancelCommand`, `PrimaryCommand`, `CanPublish` | Cancel/Close and Publish. |

### PublishTemplateView.axaml.cs

`Views/Reporting/PublishTemplateView.axaml.cs` · 13 lines

Code-behind with only the constructor.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PublishTemplateView` (partial class : UserControl) | - | - | Constructor calls `InitializeComponent`. |

### ReportPreviewPane.axaml

`Views/Reporting/ReportPreviewPane.axaml` · 99 lines

The Preview tab of the report designer (DataContext `ReportPreviewViewModel`). A toolbar panel with a test-session combo, a Client Copy check box, Refresh Preview, zoom buttons (percentage as reset, zoom out, zoom in) and page buttons (previous, page text, next); the zoom and page groups show only when the viewer has pages. Below: an indeterminate busy bar, an error line, and the rendered page area: an empty state, or a scroll viewer with a zoomable (`LayoutTransformControl`) page image, plus "Loading..." and message texts, all bound to the nested `DocumentViewerViewModel`.

| Region / control | Bound to | Purpose |
|---|---|---|
| `SessionBox` | `Sessions`, `SelectedSession` | Choose a complete test session to preview. |
| `ClientCopyBox` | `ClientCopy` | Preview the client copy. |
| `RefreshButton` | `RefreshPreviewCommand` | Render the real PDF. |
| `ZoomButtons` | `Viewer.ZoomText`, `ResetZoomCommand`, `ZoomOutCommand`, `ZoomInCommand` | Zoom. |
| Page buttons, `PageText` | `Viewer.PreviousPageCommand`, `NextPageCommand`, `PageText` | Page navigation. |
| `BusyBar`, `ErrorText` | `IsBusy`, `Error`, `HasError` | Progress and failure. |
| `EmptyPreview` | `HasViewer` (negated) | "No preview yet". |
| `PreviewScroll`, `PreviewZoom`, `PreviewPage` | `Viewer.ShowContent`, `ZoomTransform`, `Picture` | The page. |
| Loading and message texts | `IsLoading`, `Message`, `HasMessage` | Viewer state. |

### ReportPreviewPane.axaml.cs

`Views/Reporting/ReportPreviewPane.axaml.cs` · 40 lines

Code-behind adding Ctrl/Cmd + wheel zoom and middle-button panning to the preview scroll viewer.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReportPreviewPane` (partial class : UserControl) | - | - | The pane. |
| `ReportPreviewPane` ctor | - | - | Registers a tunnelled wheel handler (also for handled events) on `PreviewScroll` and attaches `MiddleDragPan`. |
| `ReportPreviewPane.OnPreviewWheel` | `sender`; `e` (PointerWheelEventArgs) | void | Marks the event handled when `ZoomByWheel` zoomed. |
| `ReportPreviewPane.ZoomByWheel` | `wheelDelta` (double); `modifiers` (KeyModifiers) | bool - true if it zoomed | Needs Ctrl or Meta, a non-zero delta and a viewer; executes the viewer's ZoomIn (delta > 0) or ZoomOut command. Internal. |

### TemplateListPane.axaml

`Views/Reporting/TemplateListPane.axaml` · 122 lines

The left column of the Report Templates page (DataContext `TemplateListViewModel`): a Templates panel (header with count, zebra list of templates with name and scope, or "No templates yet"), a Versions panel for the selected template (label, note and a Draft/Published/Retired badge per version, or an empty state), and, after Compare, a Comparison panel showing the diff content with a close button. Actions live in the page ribbon.

| Region / control | Bound to | Purpose |
|---|---|---|
| `TemplateList` | `Templates`, `SelectedTemplate`, `HasTemplates`, `TemplatesCountText` | Choose a template (`ReportTemplate.Name`, `Scope`). |
| `NoTemplatesState` | `HasTemplates` (negated) | Empty state. |
| `VersionList` | `Versions`, `SelectedVersion`, `HasVersions`, `VersionsCountText` | Versions with state badges (`TemplateVersionRow.Label`, `Note`, `State`). |
| `NoVersionsState` | `NoVersionsText` | Empty versions state. |
| `ComparisonPanel` | `HasDiff`, `DiffContent`, `CloseDiffCommand` | Diff of two versions, rendered via a `TemplateDiffViewModel` data template (title, summary, lines). |

### TemplateListPane.axaml.cs

`Views/Reporting/TemplateListPane.axaml.cs` · 16 lines

Code-behind with only the constructor.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TemplateListPane` (partial class : UserControl) | - | - | Constructor calls `InitializeComponent`. |

## Views/Shared

| File | Lines |
|---|---|
| [OpenSiteBand.axaml](#opensitebandaxaml) | 46 |
| [OpenSiteBand.axaml.cs](#opensitebandaxamlcs) | 25 |
| [SiteBand.axaml](#sitebandaxaml) | 99 |
| [SiteBand.axaml.cs](#sitebandaxamlcs) | 105 |
| [SitePicker.axaml](#sitepickeraxaml) | 170 |
| [SitePicker.axaml.cs](#sitepickeraxamlcs) | 252 |
| [SiteUnitCounts.axaml](#siteunitcountsaxaml) | 91 |
| [SiteUnitCounts.axaml.cs](#siteunitcountsaxamlcs) | 16 |
| [UnitDetailsCard.axaml](#unitdetailscardaxaml) | 101 |
| [UnitDetailsCard.axaml.cs](#unitdetailscardaxamlcs) | 38 |

### OpenSiteBand.axaml

`Views/Shared/OpenSiteBand.axaml` · 46 lines

The site band of the open site, shared by the Equipment Manager and the Client Report Viewer (WP-65, register S18-2 stage 1): a `Decorator` (no template, so the band is in the visual tree from the start) around a `SiteBand` bound to the page's `EquipmentManagerViewModel` (x:DataType; the Client Report Viewer's view model derives from it), with the site switcher combo and the `SiteUnitCounts` details. The page's own site actions come in through `Actions`.

| Region / control | Bound to | Purpose |
|---|---|---|
| SiteBand | `SitePhoto`, `BandAddress`, `BandContact`, `BandContactTip`, `BandPhone`, `ParentFacility`, `Shortcode`, `TestStatus`, `SiteOwner`, `ShowSitePickerCommand`; `Actions` from `$parent[views:OpenSiteBand].Actions` | Site facts, back button, the page's actions |
| Switcher combo | `SiteList`, `SwitcherSite` | Change site |
| Details | `SiteUnitCounts` | Units at the site by modality |

### OpenSiteBand.axaml.cs

`Views/Shared/OpenSiteBand.axaml.cs` · 25 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `OpenSiteBand` (partial class : Decorator) | - | - | Constructor calls `InitializeComponent` |
| `Actions` / `ActionsProperty` (styled) | object? | - | The page's site actions, shown in the band's actions slot |

### SiteBand.axaml

`Views/Shared/SiteBand.axaml` · 99 lines

The compact band at the top of a page with one site open (used by Equipment Manager, Client Report Viewer and Shielding). A panel with a 7-column grid: optional "All Sites" back button (visible only if `BackCommand` is set), the site photo frame (image or hospital icon), the "SITE" label over the `Switcher` slot, a 2x2 label/value block (Address, Contact, Facility, Phone), the `Summary` and `Actions` slots, and an info button whose flyout shows Shortcode, Site test status, Primary physicist and the page's `Details`. It binds only to the band's own properties via `$parent[views:SiteBand]`.

| Region / control | Bound to | Purpose |
|---|---|---|
| Back button | `BackCommand` | Return to the site list. |
| Photo frame | `Photo` | Site photo or placeholder icon. |
| Switcher slot | `Switcher` | The page's site combo box. |
| Address / Contact / Facility values | `Address`, `Contact` (tooltip `ContactTip`), `ParentFacility`; dash when null | Trimmed one-line values. |
| Phone | `Phone` (selectable text) | Primary contact phone. |
| Summary and Actions slots | `Summary`, `Actions` | Page-specific content, keeping the page's DataContext. |
| `DetailsButton` flyout, `DetailsPanel`, `DetailsHost` | `Shortcode`, `TestStatus`, `PrimaryPhysicist` (panel DataContext is the band), `Details` content | Site details popup. |

### SiteBand.axaml.cs

`Views/Shared/SiteBand.axaml.cs` · 105 lines

Code-behind declaring the `SiteBand` user control and all its styled properties.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SiteBand` (partial class : UserControl) | - | - | The band. |
| `SiteBand` ctor | - | - | Initialises; sets the flyout panel's DataContext to the band and the details host's DataContext to the current DataContext. |
| `SiteBand.OnPropertyChanged` | `change` | void | Ignores changes before `InitializeComponent`; on DataContext change copies it to `DetailsHost`; on Details change sets the host content and its visibility. |
| State properties | - | - | `Photo` (IImage?), `Address`, `Contact`, `ContactTip`, `Phone`, `ParentFacility`, `Shortcode`, `TestStatus`, `PrimaryPhysicist` (strings), `Details`, `Switcher`, `Summary`, `Actions` (objects), `BackCommand` (ICommand?). |

### SitePicker.axaml

`Views/Shared/SitePicker.axaml` · 170 lines

The site picker shared by the Equipment Manager, Client Report Viewer and Shielding. Top row: filter text box (with search icon), a state combo box, a summary hint and a Reload icon button (only if `ReloadCommand` set); an optional note line; then a scrollable wrapping grid of site cards (photo or icon, name, address, facility when more than one, unit count text and a Pass/Warning/Error status chip) followed by a dashed "Add Site" card. Two empty states share the grid's row: "No sites yet" (hint, add button, reload) and "No sites match the filter" with a Clear Filter button. List shortcuts (add, reload, focus filter) are attached to the root grid.

| Region / control | Bound to | Purpose |
|---|---|---|
| `FilterBox` | `FilterText` (two-way) | Filter sites by name, shortcode or state. |
| `StateBox` | filled in code | State drop-down ("All states" first). |
| Summary TextBlock | `SummaryText` | What the cards show. |
| Reload button | `ReloadCommand` | Reload sites. |
| Note TextBlock | `Note` | Optional hint line. |
| `CardsHost` ItemsControl in a ScrollViewer | items set in code; visible with `HasItems` | Wrap panel of cards. |
| SiteCard template button | `OpenCommand` with the card; `Name`, `Photo`, `HasPhoto`, `Address`, `Facility`, `CountText`, `IsPass`/`IsWarning`/`IsError`, `ChipText` | Open a site. |
| SitePickerAddCard template button | `AddCommand`, `Text` | Add a site. |
| "No sites yet" state | `ShowsNoSites`, `EmptyHint`, `AddCommand`, `AddText`, `ShowsEmptyReload` | Empty list. |
| "No sites match the filter" state | `ShowsNoMatch`, `ClearFilterCommand` | Filter matches nothing. |

### SitePicker.axaml.cs

`Views/Shared/SitePicker.axaml.cs` · 252 lines

Code-behind for the picker: declares the `SitePickerAddCard` item type and the `SitePicker` control with its inputs (cards, commands, filter text, states, selected state, texts) and derived display flags. The control only shows what the page gives it; the page filters.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SitePickerAddCard` (sealed class) | `text` (string) | - | Item for the dashed Add card; `Text` property. |
| `SitePicker` (partial class : UserControl) | - | - | The picker; constant `AllStates` = "All states". |
| `SitePicker` ctor | - | - | Initialises, hooks StateBox selection changes, builds the states list and the display state. |
| State properties | - | - | Styled: `Cards`, `OpenCommand`, `AddCommand`, `FilterText` (two-way), `States`, `SelectedState` (two-way), `SummaryText`, `ClearFilterCommand`, `ReloadCommand`, `Note`, `EmptyHint`, `AddText` (default "Add Site"), `ShowEmptyStates` (default true). Direct read-only flags: `HasItems`, `ShowsFacility`, `IsEmptyWithoutFilter`, `IsFilteredEmpty`, `ShowsNoSites`, `ShowsNoMatch`, `ShowsEmptyReload`. |
| `SitePicker.OnPropertyChanged` | `change` | void | Cards change: re-subscribes to the collection's CollectionChanged and refreshes; Add/AddText/Filter/Reload/ShowEmptyStates change: refresh; States: rebuild the drop-down; SelectedState: sync the drop-down and refresh. |
| `SitePicker.OnCardsChanged` | `sender`; `e` | void | Refresh on any collection change. |
| `SitePicker.Refresh` | - | void | Copies the cards into an item list (adding an Add card when there are cards and an AddCommand), resets and refills `CardsHost.ItemsSource`, and recomputes the flags: HasItems, ShowsFacility (more than one distinct non-blank facility, case-insensitive), empty/filtered-empty, ShowsNoSites/ShowsNoMatch (also need ShowEmptyStates), ShowsEmptyReload (no add command but a reload command). |
| `SitePicker.RebuildStates` | - | void | Builds "All states" plus the non-blank states into the combo box (selection events suppressed) and syncs the selection. |
| `SitePicker.SyncStateBox` | - | void | Selects the item matching SelectedState (ordinal), else "All states". |
| `SitePicker.OnStateBoxChanged` | - | void | Unless syncing, sets SelectedState to the chosen state (null for index 0 or none). |

### SiteUnitCounts.axaml

`Views/Shared/SiteUnitCounts.axaml` · 91 lines

The unit counts in the site band's Site details flyout (WP-31, A25-03), shared by the Equipment Manager and the Client Report Viewer (moved unchanged from both views). x:DataType `EquipmentManagerViewModel`, DataContext inherited from the page. "UNITS AT SITE" with `TotalUnitCount`, then three columns of `GroupLabel` headings and `CountRow` grids: X-ray (rooms, portables), Fluoroscopy (R/F rooms, C-arms, mini C-arms, cath labs); CT · MRI · Ultrasound, Mammography (rooms, stereotactic, monitors); Nuclear medicine (gamma cameras, PET scanners).

### SiteUnitCounts.axaml.cs

`Views/Shared/SiteUnitCounts.axaml.cs` · 16 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SiteUnitCounts` (partial class : UserControl) | - | - | The count block; constructor calls `InitializeComponent`. |

### UnitDetailsCard.axaml

`Views/Shared/UnitDetailsCard.axaml` · 101 lines

The Details tab of a unit, shared by the Equipment Manager and the Client Report Viewer; it binds only to its own `Details` and `Photo` (via `$parent[views:UnitDetailsCard]`). A vertical stack: a top row with the photo frame (image or monitor icon) beside an optional title block (make + model, modality, divider; hidden when `ShowTitle` is false) and a wrapping panel of ten label/value fields; below it a NOTES section with a callout holding the notes or "No notes recorded.".

| Region / control | Bound to | Purpose |
|---|---|---|
| Photo frame | `Photo` | Unit photo or placeholder. |
| Title block | `Details.Make`, `Details.Model`, `Details.Modality`; visible by `ShowTitle` | Names the unit. |
| Wrapping DetailField panel | `Details.SerialNumber`, `ModelNumber`, `LocalID`, `RoomNumber`, `Department`, `Owner` (Primary physicist), `LastTestDate`, `CurrentTestStatus`, `NextDue`, `TestInterval`, `ServiceStatus` (error colour when out of service), `Location`, `SoftwareVersion`, `Manufactured`, `Installed`, `AcceptanceTest`, `ServiceContact`, `ServiceContract`; dash when null | Facts that wrap at larger text sizes. |
| MODEL SPECIFICATIONS | `Details.ReferenceModelName`, `ReferenceCompleteness`, `ModelSpecs`; Expand button bound to `ExpandCommand` | The reference model's values in a box that scrolls inside `CardBodyMaxHeight`, in `SpecColumnWidth` columns; Expand opens `SpecSheetView`. |
| NOTES callout | `Details.Notes` | Notes text. |

### UnitDetailsCard.axaml.cs

`Views/Shared/UnitDetailsCard.axaml.cs` · 38 lines

Code-behind declaring the three styled properties.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `UnitDetailsCard` (partial class : UserControl) | - | - | The card; constructor calls `InitializeComponent`. |
| State properties | - | - | `Details` (SelectedUnitDetails?), `Photo` (IImage?), `ShowTitle` (bool, default true), `ExpandCommand` (ICommand?; the Expand button shows only when set). |

### SpecSheetView.axaml (+ .cs)

`Views/SpecSheetView.axaml`

The Expand dialog (`SpecSheetViewModel`): a wide dialog card (`DialogWidthEditorWide`) with the header, a scrolling body of section columns (`SpecColumnWidth` each, wrapping; group label, divider, note, label and selectable value per fact), and a footer with the sheet's actions and Close (`DialogKeys.CancelCommand` → `CloseCommand`).

## Views/Simulation

| File | Lines |
|---|---|
| [EditSimulatedUnitView.axaml](#editsimulatedunitviewaxaml) | 102 |
| [EditSimulatedUnitView.axaml.cs](#editsimulatedunitviewaxamlcs) | 12 |
| [GeneratorParametersView.axaml](#generatorparametersviewaxaml) | 83 |
| [GeneratorParametersView.axaml.cs](#generatorparametersviewaxamlcs) | 12 |
| [JobsFlyoutView.axaml](#jobsflyoutviewaxaml) | 56 |
| [JobsFlyoutView.axaml.cs](#jobsflyoutviewaxamlcs) | 9 |
| [NewStudyView.axaml](#newstudyviewaxaml) | 100 |
| [NewStudyView.axaml.cs](#newstudyviewaxamlcs) | 12 |
| [PhantomsTabView.axaml](#phantomstabviewaxaml) | 169 |
| [PhantomsTabView.axaml.cs](#phantomstabviewaxamlcs) | 12 |
| [ReconstructView.axaml](#reconstructviewaxaml) | 71 |
| [ReconstructView.axaml.cs](#reconstructviewaxamlcs) | 9 |
| [SimulatedUnitsTabView.axaml](#simulatedunitstabviewaxaml) | 152 |
| [SimulatedUnitsTabView.axaml.cs](#simulatedunitstabviewaxamlcs) | 12 |
| [SimulationView.axaml](#simulationviewaxaml) | 57 |
| [SimulationView.axaml.cs](#simulationviewaxamlcs) | 37 |
| [StudiesTabView.axaml](#studiestabviewaxaml) | 262 |
| [StudiesTabView.axaml.cs](#studiestabviewaxamlcs) | 12 |
| [StudyScreenView.axaml](#studyscreenviewaxaml) | 253 |
| [StudyScreenView.axaml.cs](#studyscreenviewaxamlcs) | 112 |

### EditSimulatedUnitView.axaml

`Views/Simulation/EditSimulatedUnitView.axaml` · 102 lines

The Edit Simulated Unit dialog (view model `EditSimulatedUnitViewModel`). A centred ShadUI card (width `DialogWidthXl`) with a `DialogHeader` (title and subtitle, close = cancel), a scrolling body and a `DialogFooter` (validation message, Cancel, Save). The body holds a name box, a data-driven list of CT parameter groups (each group a label, divider and a two-column grid of typed number fields with unit label, hint and error text), then fixed groups for beam and detector (quarter-detector offset, bowtie, anti-scatter grid) and physics defaults (scatter model, scatter correction, bone beam-hardening correction, noise). Enter and Escape are routed to Save and Cancel through the `DialogKeys` attached properties.

| Region / control | Bound to | Purpose |
|---|---|---|
| `controls:DialogKeys.SaveCommand` / `CancelCommand` (root) | `SaveCommand`, `CancelCommand` | Keyboard accelerators for the dialog |
| `DialogHeader` | `DialogTitle`, `Subtitle`, `CancelCommand` | Title bar with close button |
| `UnitNameBox` | `Name` | Unit name |
| `UnitFieldGroups` (ItemsControl) | `Groups` (`UnitFieldGroup`) | One block per parameter group (technique, geometry, detector, filtration) |
| Field template (TextBox, Hint, ErrorText) | `UnitNumberField.LabelWithUnit`, `Text`, `Hint`, `Error`, `HasError` | One typed numeric field with unit, hint and inline problem |
| `QuarterOffsetBox` | `QuarterDetectorOffset` | Quarter-channel detector shift |
| `BowtieBox` | `Bowties`, `DefaultBowtie` | Default bowtie filter for new studies |
| `GridBox` | `AntiScatterGrid`; tip `StudySetupViewModel.GridHint` | Anti-scatter grid on or off |
| `ScatterModelBox` | `ScatterChoices`, `Scatter` (`ScatterChoice.Label`) | Default scatter model |
| `ScatterCorrectionBox`, `BoneCorrectionBox`, `NoiseBox` | `ScatterCorrection`, `BoneCorrection`, `Noise`; tips and the scatter hint from the `StudySetupViewModel` hint constants | Default physics switches |
| `DialogFooter` | `ValidationMessage`, `CancelCommand`, `SaveCommand` | Footer with Cancel and Save |

### EditSimulatedUnitView.axaml.cs

`Views/Simulation/EditSimulatedUnitView.axaml.cs` · 12 lines

Code-behind that only calls `InitializeComponent`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `EditSimulatedUnitView` (class) | - | - | UserControl for the Edit Simulated Unit dialog |
| `EditSimulatedUnitView()` | - | - | Loads the XAML |

### GeneratorParametersView.axaml

`Views/Simulation/GeneratorParametersView.axaml` · 83 lines

The generator parameters form dialog (view model `GeneratorParametersViewModel`), used to make or edit a user phantom from a test-pattern generator. A centred card (width `DialogWidthLg`) with header, scrolling body and footer. The body has a name box, a list of field groups (one per generator module); each field is either a text box (numeric, with unit) or a material combo box, plus a hint and an inline error. A "Reset to Built-in Values" button restores the built-in phantom's parameters. Save and Cancel keys are wired via `DialogKeys`.

| Region / control | Bound to | Purpose |
|---|---|---|
| `DialogHeader` | `DialogTitle`, `Subtitle`, `CancelCommand` | Title and close |
| `PhantomNameBox` | `Name` | Phantom name |
| `ParameterGroups` | `Groups` (`GeneratorFieldGroup`) | One block per generator module |
| Field template TextBox | `GeneratorField.IsText`, `LabelWithUnit`, `Text` | Numeric/text parameter |
| Field template ComboBox | `IsMaterial`, `Label`, `Materials`, `SelectedMaterial` (`MaterialChoice.Name`) | Material parameter picker |
| Hint / ErrorText | `Hint`, `Error`, `HasError` | One-line help and validation problem |
| `ResetValuesButton` | `ResetValuesCommand` | Put every parameter back to the built-in value |
| `DialogFooter` | `ValidationMessage`, `SaveCommand`, `CancelCommand` | Save and Cancel |

### GeneratorParametersView.axaml.cs

`Views/Simulation/GeneratorParametersView.axaml.cs` · 12 lines

Code-behind that only calls `InitializeComponent`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `GeneratorParametersView` (class) | - | - | UserControl for the generator parameters dialog |
| `GeneratorParametersView()` | - | - | Loads the XAML |

### JobsFlyoutView.axaml

`Views/Simulation/JobsFlyoutView.axaml` · 56 lines

The flyout opened from the shell's jobs indicator (data context `JobsIndicatorViewModel`). A vertical stack titled "Simulation jobs" with a list of jobs; each job shows its kind label, study name, a stage stepper (acquisition, reconstruction, preview), or a progress bar or "Working..." text for background work, then a stage line, a time line and two buttons: Open (shows the study on the Simulation page) and Cancel (stops the job; nothing stored, an acquisition's study returns to Draft).

| Region / control | Bound to | Purpose |
|---|---|---|
| `JobList` | `Jobs` (`JobRow`) | One block per running or queued job |
| Kind / study name TextBlocks | `KindLabel`, `StudyName` | Identify the job |
| `StageStepper` | `Steps`, `ShowsStepper` | Stage stepper for acquisitions, reconstructions and previews |
| `BackgroundProgress` | `Percent`, `ShowsProgressBar`, `KindLabel` | Determinate progress for background work |
| `WorkingText` | `ShowsWorking` | Indeterminate "Working..." text |
| Stage and time TextBlocks | `StageText`, `TimeText` | "Queued: 2nd in line", elapsed and time left |
| Open button | `OpenCommand`, `CanOpen`, `OpenName` | Jump to the study on the Simulation page |
| Cancel button | `CancelCommand`, `CancelName` | Cancel the job |

### JobsFlyoutView.axaml.cs

`Views/Simulation/JobsFlyoutView.axaml.cs` · 9 lines

Code-behind that only calls `InitializeComponent`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `JobsFlyoutView` (class) | - | - | UserControl for the jobs flyout |
| `JobsFlyoutView()` | - | - | Loads the XAML |

### NewStudyView.axaml

`Views/Simulation/NewStudyView.axaml` · 100 lines

The New Study dialog (view model `NewStudyViewModel`). A centred card (width `DialogWidthEditor`) with a name box and two side-by-side columns: the synthetic phantom list (thumbnail or shapes icon, name, source) and the simulated unit list preceded by a modality segmented filter (visible only when more than one modality exists). A muted note under the name box appears only when saved phantoms or units from a newer version were left out. The footer has Cancel and Create; Enter and Escape are wired to Create and Cancel.

| Region / control | Bound to | Purpose |
|---|---|---|
| `StudyNameBox` | `Name` | Study name |
| `PhantomList` | `Phantoms`, `SelectedPhantom` (`PhantomChoice`) | Choose the synthetic phantom; rows show `Thumbnail`/`HasThumbnail`, `Name`, `Source` |
| `ModalityFilter` | `Modalities` (`ModalityOption.Name`, `IsSelected`), `HasModalityChoice` | Segmented radio filter on the unit list |
| `UnitList` | `VisibleUnits`, `SelectedUnit` (`UnitChoice`) | Choose the simulated unit; rows show `Name`, `Detail` |
| `DialogFooter` | `ValidationMessage`, `CreateCommand`, `CancelCommand` | Create and Cancel |

### NewStudyView.axaml.cs

`Views/Simulation/NewStudyView.axaml.cs` · 12 lines

Code-behind that only calls `InitializeComponent`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `NewStudyView` (class) | - | - | UserControl for the New Study dialog |
| `NewStudyView()` | - | - | Loads the XAML |

### PhantomsTabView.axaml

`Views/Simulation/PhantomsTabView.axaml` · 169 lines

The Simulation page's Phantoms tab (data context `PhantomsTabViewModel`). A load-error banner on top, then a list panel and a fixed-width preview pane side by side. The list panel has a header (title, summary, Primary button whose label is Edit a Copy or Open depending on selection, a divider and a Delete icon button) and a `ListBox` of worklist rows (thumbnail or shapes icon, name, kind, Built-in or Mine badge, region count). The preview pane shows an empty state or, for the selected phantom, name and detail, three small slices (axial, coronal, sagittal), a locked-built-in callout, a FACTS list, a DESCRIPTION box and a footer Primary button. List shortcuts (Enter, Delete, F5) are attached through `ListShortcuts`.

| Region / control | Bound to | Purpose |
|---|---|---|
| `LoadErrorBanner` | `Loading` | Load failure and retry |
| `PhantomsPanel` (`ListShortcuts.*`) | `PrimaryCommand`, `DeleteCommand`, `ReloadCommand` | Keyboard shortcuts for the list |
| `PhantomPrimaryButton` | `PrimaryCommand`, `PrimaryLabel`, `PrimaryTip`, `PhantomSummary` | Edit a Copy (built-in) or Open (own) |
| `DeletePhantomButton` | `DeleteCommand` | Delete the selected own phantom |
| `PhantomList` | `Phantoms`, `SelectedPhantom` (two-way); rows `PhantomRow`: `Thumbnail`, `HasThumbnail`, `ThumbnailName`, `Name`, `Kind`, `Source`, `IsBuiltIn`, `RegionsText` | The phantom list |
| `PhantomPreviewPane` | `HasSelectedPhantom` | Preview of the selection or empty state |
| `PhantomPreviewName` | `SelectedPhantom.Name`, `Detail` | Header |
| `PhantomSlices` | `AxialImage`, `CoronalImage`, `SagittalImage` | Three density slices |
| Built-in callout | `IsBuiltInSelected`, `PhantomsTabViewModel.BuiltInHint` | Explains built-ins are read-only |
| FACTS list | `SelectedPhantom.Facts` (`StudyFact` Label, Value) | Key facts |
| DESCRIPTION | `SelectedPhantom.Description` | Free text |
| `PhantomPreviewPrimaryButton` | `PrimaryCommand` | Same primary action in the footer |

### PhantomsTabView.axaml.cs

`Views/Simulation/PhantomsTabView.axaml.cs` · 12 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PhantomsTabView` (class) | - | - | UserControl for the Phantoms tab |
| `PhantomsTabView()` | - | - | Loads the XAML |

### ReconstructView.axaml

`Views/Simulation/ReconstructView.axaml` · 71 lines

The Reconstruct... dialog (data context `ReconstructViewModel`) that makes a new immutable reconstruction as a simulation job. A card of `DialogWidthLg` with a warning callout when the study was acquired with another physics version, then the shared `MethodPicker`; a kernel section (shared `KernelPicker` or plain kernel text) shown for FBP; for OS-SART: iterations, subsets, a total-variation checkbox and TV weight; then Matrix combo, field of view, slice thickness and increment text boxes, a callout when a slice change forces the projections to be recomputed, the slice-count hint and the name preview. Footer: Cancel and Reconstruct; Enter and Escape are wired through `DialogKeys`.

| Region / control | Bound to | Purpose |
|---|---|---|
| `PhysicsNotice` (Callout Warning) | `PhysicsNotice`, `HasPhysicsNotice` | Says before starting that the series will come from a new acquisition (M08-1) |
| `MethodPicker` | `MethodPicker` | Method and IR strength |
| `KernelSection`, `KernelPicker` | `IsFbp`, `HasKernelPicker`, `KernelPicker`, `Kernel` | Kernel choice for FBP |
| `IterationsBox`, `SubsetsBox` | `Iterations`, `Subsets` (visible when `IsOsSart`) | OS-SART parameters |
| `TvBox`, `TvWeightBox` | `IsTotalVariation`, `TvWeight` | Total-variation smoothing and weight |
| `MatrixBox` | `Matrices`, `Matrix` | Image matrix |
| `FieldOfViewBox`, `SliceThicknessBox`, `SliceIncrementBox` | `FieldOfView`, `SliceThickness`, `SliceIncrement` | Geometry of the new reconstruction |
| Callout | `ChangesSlices` | Warns that new slices recompute projections |
| `SliceCountHint` | `SliceCountText` | Slices and series size the settings make |
| Name hint | `NamePreview` | Name the reconstruction will get |
| `DialogFooter` | `ValidationMessage`, `ReconstructCommand`, `CancelCommand` | Actions |

### ReconstructView.axaml.cs

`Views/Simulation/ReconstructView.axaml.cs` · 9 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReconstructView` (class) | - | - | UserControl for the Reconstruct dialog |
| `ReconstructView()` | - | - | Loads the XAML |

### SimulatedUnitsTabView.axaml

`Views/Simulation/SimulatedUnitsTabView.axaml` · 152 lines

The Simulated Units tab (data context `SimulatedUnitsTabViewModel`), the same layout as the Phantoms tab. Load-error banner; a list panel with a header (title, summary, New Simulated Unit primary, Edit (or Edit a Copy) outline button, divider, Delete) and a grouped list (Built-in then Mine, with group headings, modality icon, name, detail, source badge); a preview pane with an empty state, or name and detail, KEY PARAMETERS and PHYSICS DEFAULTS fact lists, a description callout and a footer New Study button. Shortcuts: Ctrl+N new, Enter edit, Delete, F5 reload.

| Region / control | Bound to | Purpose |
|---|---|---|
| `UnitsPanel` (`ListShortcuts.*`) | `NewUnitCommand`, `EditCommand`, `DeleteCommand`, `ReloadCommand` | Shortcuts |
| `NewUnitButton`, `EditUnitButton`, `DeleteUnitButton` | `NewUnitCommand`, `EditCommand` (`EditLabel`, `EditTip`), `DeleteCommand` | Toolbar |
| `UnitList` | `Units`, `SelectedUnit` (two-way); rows `SimulatedUnitRow`: `GroupHeading`, `StartsGroup`, `Modality`, `Name`, `Detail`, `IsBuiltIn`, `Source` | Grouped list |
| `UnitPreviewPane` | `HasSelectedUnit` | Preview or empty state |
| `UnitParameters` | `SelectedUnit.Parameters` (`StudyFact`) | Key parameters |
| Physics defaults list | `SelectedUnit.PhysicsFacts` | Default physics |
| Description callout | `SelectedUnit.Definition.Description` | Description |
| `UnitNewStudyButton` | `NewStudyCommand` | New study with this unit |

### SimulatedUnitsTabView.axaml.cs

`Views/Simulation/SimulatedUnitsTabView.axaml.cs` · 12 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SimulatedUnitsTabView` (class) | - | - | UserControl for the Simulated Units tab |
| `SimulatedUnitsTabView()` | - | - | Loads the XAML |

### SimulationView.axaml

`Views/Simulation/SimulationView.axaml` · 57 lines

The Simulation page (data context `SimulationViewModel`). Two layers in a root grid: the list screen (page title and lead, then a `TabControl` with sub-tabs Studies, Phantoms and Simulated Units, each hosting its tab view with the matching child view model) and a `ContentControl` that shows the open study screen full width (resolved by the view locator) while `IsStudyOpen`. A `DialogHost` and a `ToastHost` bound to the page's managers sit on top. Ctrl+1/2/3 and Meta+1/2/3 switch tabs.

| Region / control | Bound to | Purpose |
|---|---|---|
| `UserControl.KeyBindings` | `ShowTabCommand` ("0", "1", "2") | Tab shortcuts (Ctrl and Meta variants) |
| `ListScreen` | `IsStudyOpen` (negated) | Header and tabs, hidden while a study is open |
| `PageLead` | `SimulationViewModel.Lead` | Page lead text |
| `Tabs` | `SelectedTab` (two-way) | Sub-tab selection |
| `StudiesTab`, `PhantomsTab`, `UnitsTab` | `Studies`, `Phantoms`, `Units` | Tab content |
| `StudyHost` | `OpenStudy`, `IsStudyOpen` | The study screen |
| `DialogHost`, `ToastHost` | `Dialog`, `Toast` | Dialogs and toasts of the page |

### SimulationView.axaml.cs

`Views/Simulation/SimulationView.axaml.cs` · 37 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SimulationView` (class) | - | - | Page code-behind with page-level keys |
| `SimulationView()` | - | - | Loads the XAML and adds a bubbling `KeyDown` handler |
| `SimulationView.OnKeyDown` | `sender`, `e` (`KeyEventArgs`) | void | Ignored when already handled or when the data context is not `SimulationViewModel`. Ctrl or Meta alone plus N runs `NewStudyFromKeysCommand`; plain F5 runs `RefreshCommand`; plain Enter runs `OpenSelectedCommand` unless the source is a TextBox, Button, ComboBox or ListBoxItem. Marks handled when the command ran |
| `SimulationView.Run` | `command` (`ICommand`) | bool - true when it could execute and was executed | Calls `CanExecute(null)` then `Execute(null)` |

### StudiesTabView.axaml

`Views/Simulation/StudiesTabView.axaml` · 262 lines

The Simulation page's Studies tab (data context `StudiesTabViewModel`). A load-error banner, then a list panel and a fixed-width preview pane. The list panel header has the title, a summary, the New Study primary, a filter text box (placeholder "Filter by name, phantom, simulated unit or state", search icon while not filtering), a divider and a labelled Delete Study button. The body is a `ListBox` of worklist rows (thumbnail or flask icon, name, detail, status chip, a "raw data not on this computer" badge, created date), or one of two empty states (first run with a hero image and New Study; filtered-empty with Clear Filter, hidden while a load error shows). A footer shows the storage text, a Delete Raw Data... button and a quota warning callout. The preview pane shows the selected study: name and recipe subtitle, a live `DicomImageCanvas` of the default reconstruction (or "No images yet"), KEY FACTS, RECONSTRUCTIONS names, and a footer with Open and a more-actions flyout. Shortcuts via `ListShortcuts` (Ctrl+N, Enter, Delete, F5, Ctrl+F to the filter).

| Region / control | Bound to | Purpose |
|---|---|---|
| `StudiesPanel` (`ListShortcuts.*`) | `NewStudyCommand`, `OpenCommand`, `DeleteCommand`, `ReloadCommand`, `#StudyFilter` | Keyboard shortcuts |
| `NewStudyButton` | `NewStudyCommand`, `StudySummary` | Create a study |
| `StudyFilter` | `FilterText` (two-way), `IsFiltering` | Filter the list |
| `DeleteStudyButton` | `DeleteCommand` | Delete the selected study |
| `StudyList` | `Studies`, `SelectedStudy` (two-way); rows `StudyRow`: `Thumbnail`, `HasThumbnail`, `ThumbnailName`, `Name`, `Detail`, `Chip`, `RawDataNotOnThisComputer`, `Created` | Study worklist |
| `FirstRun` | `HasNoStudies`, `HeroImage`, `HasHeroImage`, `StudiesTabViewModel.FirstRunText`, `NewStudyCommand` | First-run state |
| `NoMatchesState` | `NoMatches` and `!Loading.HasError` (MultiBinding And), `ClearFilterCommand` | Filtered-empty state |
| `StorageFooter`, `StorageLine`, `DeleteRawDataButton`, `QuotaWarningCallout` | `StorageText`, `DeleteRawDataCommand`, `HasQuotaWarning`, `QuotaWarning` | Storage use and raw-data deletion |
| `PreviewPane` | `HasSelectedStudy` | Selected-study preview or empty state |
| `PreviewName`, `PreviewRecipe` | `SelectedStudy.Name`, `SubtitleText` | Header |
| `PreviewCanvas` | `Pane`, `HasPreviewImages` | Live image pane (scroll through slices, drag window/level) |
| `PreviewFacts` | `SelectedStudy.Facts` (`StudyFact`) | Key facts |
| Reconstruction names | `SelectedStudy.ReconstructionNames`, `HasReconstructions` | List of reconstructions |
| `PreviewOpenButton` | `OpenCommand` | Open the study |
| `PreviewMoreButton` flyout, `PreviewMoreEntries` | `MoreEntries` (`StudyMenuEntry`: `Header`, `Command`, `IsDestructive`) | Reconstruct..., Export DICOM..., Open in DICOM Viewer, Duplicate, Delete |

### StudiesTabView.axaml.cs

`Views/Simulation/StudiesTabView.axaml.cs` · 12 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `StudiesTabView` (class) | - | - | UserControl for the Studies tab |
| `StudiesTabView()` | - | - | Loads the XAML |

### StudyScreenView.axaml

`Views/Simulation/StudyScreenView.axaml` · 253 lines

The study screen shown full width when a study is open (data context `StudyScreenViewModel`). A six-row grid. Row 0: the shared header with Back to Studies, the study name (or a rename text box with Enter and Escape bindings), the status chip, "Raw data not on this computer" chip and a SIMULATED chip, a Notes toggle, the recipe line (clickable recipe parts that open the Set-up section), and on the right Focus Image, the state-dependent primary button, the Workspace menu flyout (four workspaces with glyph and description, current one checked) and a more-actions flyout. Row 1: load-error banner. Row 2: a warning callout with Copy Details for a Failed or Interrupted study, or a callout about missing files (both only when side columns are shown). Row 3: export progress and the notes text box. Row 4: a one-time workspace hint with Dismiss. Row 5: `WorkspaceSlot`, filled by the code-behind. Key bindings: Ctrl/Meta+Shift+F focus image, Escape leaves focus image, Ctrl/Meta+Enter Acquire, Ctrl/Meta+P Preview Image, Ctrl/Meta+R Reconstruct.

| Region / control | Bound to | Purpose |
|---|---|---|
| `UserControl.KeyBindings` | `ToggleFocusImageCommand`, `AcquireCommand`, `PreviewImageCommand`, `ReconstructCommand` | Study keys |
| `StudyHeader`, `BackButton` | `BackCommand` | Back to the list |
| `StudyName`, `RenameBox` | `Name`, `IsRenaming`, `RenameText`, `CommitRenameCommand`, `CancelRenameCommand` | Name display and inline rename |
| `StateChip`, `RawDataChip`, `SimulatedChip` | `Chip`, `IsMissing`, `ShowsRawDataChip` | Status badges |
| `NotesToggle` | `IsNotesExpanded`, `ShowsHeaderNotes` | Open the notes box |
| `RecipeLine` | `RecipeParts` (`RecipePart`: `Text`, `Tip`, `Section`), `OpenSetupSectionCommand` | Recipe parts that jump to a Set-up section |
| `FocusImageButton` | `IsFocusImage` (one way), `ToggleFocusImageCommand` | Give the image most of the space |
| `PrimaryButton` | `PrimaryLabel`, `RunPrimaryCommand`, `HasPrimary` | The primary action by state |
| `WorkspaceButton`, `WorkspaceChoiceList` | `WorkspaceLabel`, `WorkspaceChoices` (`WorkspaceChoice`: `Command`, `Layout`, `Label`, `Description`, `IsCurrent`) | Workspace menu |
| `MoreButton`, `MoreEntriesList` | `HasMoreEntries`, `MoreEntries` | Study actions menu |
| `LoadErrorBanner` | `Loading` | Load failure |
| `StateMessage`, `CopyDetailsButton` | `HasMessage`, `ShowsSideColumns`, `Message`, `CopyDetailsCommand` | Failed or Interrupted message |
| `MissingFilesMessage` | `HasMissingFilesText`, `MissingFilesText` | Missing files explanation |
| `ExportProgress` | `IsExporting`, `ExportPercent`, `ExportProgressText` | Export DICOM progress |
| `NotesBox` | `Notes`, `ShowsHeaderNotes`, `IsNotesExpanded` | Autosaved notes |
| `LayoutHint`, `DismissHintButton` | `ShowLayoutHint`, `StudyScreenViewModel.LayoutHintText`, `DismissLayoutHintCommand` | One-time hint |
| `WorkspaceSlot` | - | Host of the workspace view |

### StudyScreenView.axaml.cs

`Views/Simulation/StudyScreenView.axaml.cs` · 112 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `StudyScreenView` (class) | - | - | Hosts the workspace view and moves the single `DicomViewerView` between workspaces |
| `ViewerSlotName` (const string = "ViewerSlot") | - | - | Name of the `Decorator` in every workspace view that holds the viewer |
| `StudyScreenView()` | - | - | Loads the XAML; adds a bubbling `KeyDown` handler; dismisses the layout hint when the workspace flyout opens; commits the rename when the rename box loses focus |
| `ViewerView` (internal property) | - | `DicomViewerView?` | The one viewer view of the study on screen |
| `WorkspaceView` (internal property) | - | `Control?` | The child of `WorkspaceSlot` |
| `StudyScreenView.OnDataContextChanged` | `e` (`EventArgs`) | void | If the study view model changed: unsubscribes from the old one, takes the viewer out of its slot, clears the workspace slot, creates a new `DicomViewerView` with the new `Viewer` view model as its data context (null when no study), subscribes to the new view model and shows the workspace |
| `StudyScreenView.OnViewModelPropertyChanged` | `sender`, `e` (`PropertyChangedEventArgs`) | void | On `IsRenaming` becoming true posts a focus and select-all on the rename box; on `Workspace` hides the workspace flyout and calls `ShowWorkspace` |
| `StudyScreenView.ShowWorkspace` | - | void | Detaches the viewer, releases the old workspace view (slot child cleared and its `DataContext` set to null), builds the new view with `ViewLocator`, sets its data context to the workspace view model, places it in the slot, and puts the viewer into the view's `ViewerSlot` decorator (if present) with `KeepSidePanelWindowOnDetach = false` |
| `StudyScreenView.DetachViewer` | - | void | If the viewer's parent is a `Decorator`, calls `DicomViewerView.MoveOutOf(slot)` |
| `StudyScreenView.OnKeyDown` | `sender`, `e` (`KeyEventArgs`) | void | Ctrl or Meta plus Shift plus L (no Alt), when not handled, opens the Workspace menu and marks handled |
| `StudyScreenView.OpenWorkspaceMenu` (internal) | - | void | Shows the Workspace flyout at its button |

## Views/Simulation/Panels

| File | Lines |
|---|---|
| [DetailsPanel.axaml](#detailspanelaxaml) | 53 |
| [DetailsPanel.axaml.cs](#detailspanelaxamlcs) | 9 |
| [DetectorSection.axaml](#detectorsectionaxaml) | 33 |
| [DetectorSection.axaml.cs](#detectorsectionaxamlcs) | 9 |
| [FailedReconstructionRow.axaml](#failedreconstructionrowaxaml) | 41 |
| [FailedReconstructionRow.axaml.cs](#failedreconstructionrowaxamlcs) | 9 |
| [GeometrySection.axaml](#geometrysectionaxaml) | 40 |
| [GeometrySection.axaml.cs](#geometrysectionaxamlcs) | 9 |
| [GroundTruthPanel.axaml](#groundtruthpanelaxaml) | 120 |
| [GroundTruthPanel.axaml.cs](#groundtruthpanelaxamlcs) | 9 |
| [HostedViewerToolbar.axaml](#hostedviewertoolbaraxaml) | 37 |
| [HostedViewerToolbar.axaml.cs](#hostedviewertoolbaraxamlcs) | 24 |
| [InstrumentConsole.axaml](#instrumentconsoleaxaml) | 135 |
| [InstrumentConsole.axaml.cs](#instrumentconsoleaxamlcs) | 23 |
| [InstrumentDrawer.axaml](#instrumentdraweraxaml) | 46 |
| [InstrumentDrawer.axaml.cs](#instrumentdraweraxamlcs) | 29 |
| [JobStrip.axaml](#jobstripaxaml) | 42 |
| [JobStrip.axaml.cs](#jobstripaxamlcs) | 95 |
| [KernelPicker.axaml](#kernelpickeraxaml) | 163 |
| [KernelPicker.axaml.cs](#kernelpickeraxamlcs) | 59 |
| [MethodPicker.axaml](#methodpickeraxaml) | 41 |
| [MethodPicker.axaml.cs](#methodpickeraxamlcs) | 23 |
| [PhysicsSection.axaml](#physicssectionaxaml) | 56 |
| [PhysicsSection.axaml.cs](#physicssectionaxamlcs) | 9 |
| [PlacementSection.axaml](#placementsectionaxaml) | 48 |
| [PlacementSection.axaml.cs](#placementsectionaxamlcs) | 9 |
| [PreviewImageView.axaml](#previewimageviewaxaml) | 50 |
| [PreviewImageView.axaml.cs](#previewimageviewaxamlcs) | 9 |
| [ReconstructionFilmstrip.axaml](#reconstructionfilmstripaxaml) | 90 |
| [ReconstructionFilmstrip.axaml.cs](#reconstructionfilmstripaxamlcs) | 9 |
| [ReconstructionSection.axaml](#reconstructionsectionaxaml) | 30 |
| [ReconstructionSection.axaml.cs](#reconstructionsectionaxamlcs) | 9 |
| [ReconstructionsPanel.axaml](#reconstructionspanelaxaml) | 84 |
| [ReconstructionsPanel.axaml.cs](#reconstructionspanelaxamlcs) | 9 |
| [SetupEstimateView.axaml](#setupestimateviewaxaml) | 28 |
| [SetupEstimateView.axaml.cs](#setupestimateviewaxamlcs) | 17 |
| [SetupLockNote.axaml](#setuplocknoteaxaml) | 27 |
| [SetupLockNote.axaml.cs](#setuplocknoteaxamlcs) | 17 |
| [SetupPanel.axaml](#setuppanelaxaml) | 34 |
| [SetupPanel.axaml.cs](#setuppanelaxamlcs) | 23 |
| [SetupPreviewControls.axaml](#setuppreviewcontrolsaxaml) | 22 |
| [SetupPreviewControls.axaml.cs](#setuppreviewcontrolsaxamlcs) | 17 |
| [SetupRibbonControls.axaml](#setupribboncontrolsaxaml) | 55 |
| [SetupRibbonControls.axaml.cs](#setupribboncontrolsaxamlcs) | 9 |
| [SetupSectionScroller.cs](#setupsectionscrollercs) | 57 |
| [StudyBrowser.axaml](#studybrowseraxaml) | 62 |
| [StudyBrowser.axaml.cs](#studybrowseraxamlcs) | 12 |
| [TechniqueSection.axaml](#techniquesectionaxaml) | 51 |
| [TechniqueSection.axaml.cs](#techniquesectionaxamlcs) | 9 |

### DetailsPanel.axaml

`Views/Simulation/Panels/DetailsPanel.axaml` · 53 lines

The study screen's Details tab (data context `StudyScreenViewModel`). A vertical stack with a "RECIPE" header and a Copy button, a list of recipe rows (label above selectable value), a "FINGERPRINT" header, a hint shown while there is no fingerprint yet, a list of fingerprint rows (back ends, cache hits, seed, Monte Carlo histories and sigma, versions, platform, timings), and a closing hint about Acquire Again.

| Region / control | Bound to | Purpose |
|---|---|---|
| `CopyFingerprintButton` | `CopyFingerprintCommand` | Copies the recipe, readable fingerprint and its JSON |
| `RecipeRows` | `DetailRows` (`DetailRow.Label`, `Value`) | Recipe of the reconstruction on screen, selectable text |
| Hint "written when the study is acquired" | `!HasFingerprint` | Shown until a fingerprint exists |
| `FingerprintList` | `FingerprintRows` (`DetailRow`) | The fingerprint made readable |

### DetailsPanel.axaml.cs

`Views/Simulation/Panels/DetailsPanel.axaml.cs` · 9 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DetailsPanel` (class) | - | - | UserControl for the Details tab |
| `DetailsPanel()` | - | - | Loads the XAML |

### DetectorSection.axaml

`Views/Simulation/Panels/DetectorSection.axaml` · 33 lines

Set-up section for the simulated unit's detector (data context `StudySetupViewModel`). Shows a "DETECTOR" label, a read-only descriptive text and a list of numeric fields (label with unit, text box, hint, error). While the study is not Draft (`IsLocked`) the panel takes the `SetupLocked` class, shows a dashed overlay rectangle and the text boxes become read-only (reached through `$parent[UserControl]` to the section's view model).

| Region / control | Bound to | Purpose |
|---|---|---|
| Root `Panel` (`Classes.SetupLocked`) and `SetupLockedDash` rectangle | `IsLocked` | Visual lock state outside Draft |
| `DetectorText` | `DetectorText` | Read-only facts about the detector |
| Fields ItemsControl | `DetectorFields` (`UnitNumberField`) | Editable detector numbers (e.g. electronic noise) with hint and error |
| Field TextBox `IsReadOnly` | `StudySetupViewModel.IsLocked` via `$parent[UserControl]` | Locks editing outside Draft |

### DetectorSection.axaml.cs

`Views/Simulation/Panels/DetectorSection.axaml.cs` · 9 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DetectorSection` (class) | - | - | UserControl for Set-up > Detector |
| `DetectorSection()` | - | - | Loads the XAML |

### FailedReconstructionRow.axaml

`Views/Simulation/Panels/FailedReconstructionRow.axaml` · 41 lines

The failed-reconstruction callout used in the Reconstructions list and the filmstrip (data context `StudyScreenViewModel`). A warning Border visible while `HasFailedReconstruction`, with an icon, the failure title, a dismiss button, the (selectable) error message, and Copy Details and Retry buttons. The failure is not stored; it lasts while the study is on screen.

| Region / control | Bound to | Purpose |
|---|---|---|
| `FailedRow` | `HasFailedReconstruction` | Visibility of the callout |
| `FailedTitle` | `FailedReconstructionTitle` | Name of the failed job |
| `DismissFailedButton` | `DismissFailedReconstructionCommand` | Hide the message |
| `FailedMessage` | `FailedReconstructionMessage` | The error text (selectable) |
| `CopyFailedDetailsButton` | `CopyReconstructionDetailsCommand` | Copy error, settings and recipe |
| `RetryReconstructionButton` | `RetryReconstructionCommand` | Queue the same reconstruction again |

### FailedReconstructionRow.axaml.cs

`Views/Simulation/Panels/FailedReconstructionRow.axaml.cs` · 9 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `FailedReconstructionRow` (class) | - | - | UserControl for the failed row |
| `FailedReconstructionRow()` | - | - | Loads the XAML |

### GeometrySection.axaml

`Views/Simulation/Panels/GeometrySection.axaml` · 40 lines

Set-up section for geometry (data context `StudySetupViewModel`): a "GEOMETRY" label, a list of numeric fields (collimation rows and row width, slice thickness, count, spacing, centre, field of view and kernel as the view model defines them), then two read-only summary texts (collimation, slice range). Locks like the Detector section outside Draft.

| Region / control | Bound to | Purpose |
|---|---|---|
| Root `Panel` and `SetupLockedDash` | `IsLocked` | Lock look |
| Fields ItemsControl | `GeometryFields` (`UnitNumberField`) | Typed fields with tooltip, hint, error; read-only when locked |
| `CollimationText` | `CollimationText` | Resulting collimation summary |
| `SliceRangeText` | `SliceRangeText` | Resulting slice coverage summary |

### GeometrySection.axaml.cs

`Views/Simulation/Panels/GeometrySection.axaml.cs` · 9 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `GeometrySection` (class) | - | - | UserControl for Set-up > Geometry |
| `GeometrySection()` | - | - | Loads the XAML |

### GroundTruthPanel.axaml

`Views/Simulation/Panels/GroundTruthPanel.axaml` · 120 lines

The study screen's Ground truth tab (data context `GroundTruthTabViewModel`). At the top: combo boxes for criteria table, protocol family and ROI sizes, a wrap list of window preset buttons, and an Export CSV button. Below: the criteria text, a status line, a progress bar with Cancel while the reference image is being made, a warning callout with Retry on failure or cancel, an empty state, and a list of result lines grouped by test, each with a Pass/Warning/Fail/Neutral badge (icon and word), measured, true and difference values, an optional limit and detail. Selecting a line selects its ROI on the image and applies that test's window.

| Region / control | Bound to | Purpose |
|---|---|---|
| `CriteriaTableBox` | `Tables`, `SelectedTable` (`CriteriaTable.Name`) | Criteria table |
| `ProtocolFamilyBox` | `Families`, `SelectedFamily` | Protocol family |
| `RoiPresetBox` | `Presets`, `SelectedPreset` | ROI sizing preset |
| `WindowPresetList` | `Windows` (`AcrWindow.Text`, `Name`), `ApplyWindowPresetCommand` | One-click window presets |
| `ExportCsvButton` | `ExportCsvCommand` | Save all results and ROIs as CSV |
| `CriteriaText`, `GroundTruthStatus` | `CriteriaText`, `StatusText`, `HasStatus` | Summary and status lines |
| `ReferenceProgress`, `CancelReferenceButton` | `IsWorkingOutTruth`, `ReferenceProgressText`, `CancelReferenceCommand` | Progress and cancel while the true values are computed |
| `GroundTruthError`, `RetryGroundTruthButton` | `HasError`, `ErrorText`, `RetryCommand` | Failure or cancel message and Retry |
| EmptyState | `HasEmptyText`, `EmptyText` | Placeholder |
| `GroundTruthList` | `Lines`, `SelectedLine` (`GroundTruthLine`) | Results grouped by test with `Verdict` badge, `MeasuredText`, `TrueText`, `DifferenceText`, `LimitText`, `Detail` |

### GroundTruthPanel.axaml.cs

`Views/Simulation/Panels/GroundTruthPanel.axaml.cs` · 9 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `GroundTruthPanel` (class) | - | - | UserControl for the Ground truth tab |
| `GroundTruthPanel()` | - | - | Loads the XAML |

### HostedViewerToolbar.axaml

`Views/Simulation/Panels/HostedViewerToolbar.axaml` · 37 lines

The hosted viewer's tools in a workspace's own layout (Instrument console, Pipeline canvas, Teaching notebook); data context is the study screen's `DicomViewerViewModel`. A bordered row with the shared `ViewerRibbonTabs`, a Measurements toggle (side panel) and a chevron toggle to hide or show the row of tool groups.

| Region / control | Bound to | Purpose |
|---|---|---|
| `ViewerTools` (`ViewerRibbonTabs`) | - | The viewer's ribbon tabs (Home, Layout, Image) |
| `ViewerPanelToggle` | `IsSidePanelOpen` (two-way) | Show the Measurements, Header and Profile panel |
| `ViewerRibbonToggle` | `IsRibbonMinimised` (two-way), `RibbonToggleTip` | Collapse or expand the row of tool groups; chevron icon swaps |

### HostedViewerToolbar.axaml.cs

`Views/Simulation/Panels/HostedViewerToolbar.axaml.cs` · 24 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `HostedViewerToolbar` (class) | - | - | Hosts the viewer ribbon tabs in a workspace |
| `HostedViewerToolbar()` | - | - | Loads the XAML and re-raises the tabs' `PaneFocusRequested` as its own event (lambda, never unsubscribed; the tabs are a child so they share its lifetime) |
| `PaneFocusRequested` (event `EventHandler?`) | - | - | Raised when a tool or preset was chosen so the workspace can focus the viewer's active pane |
| `Tools` (internal property) | - | `ViewerRibbonTabs` - the child tabs control | Exposes the ribbon tabs to the workspace |

### InstrumentConsole.axaml

`Views/Simulation/Panels/InstrumentConsole.axaml` · 135 lines

The Instrument workspace's Set-up column (data context `StudyScreenViewModel`; all values bound to the study's own `Setup`, no state here). From the top: Preview Image button and Auto Preview checkbox (Draft only), a lock callout with "Duplicate to Change..." when set-up is locked, a "no set-up" text, then (when `HasSetup`) the gantry schematic, a TECHNIQUE block (scan preset combo, kV, mAs and rotation-time readout steppers, bowtie combo), a DEFAULT RECONSTRUCTION block (shared `MethodPicker`, protocol text, a kernel readout stepper whose flyout holds the full `KernelPicker`, or a plain "Kernel: x" text when no picker), a SLICES block (thickness and scan-plane steppers, slice range text), the shared Geometry, Detector, Physics and Placement sections, and an ESTIMATE grid (time, raw data, compute, dose). Section names match the Set-up panel so a recipe part scrolls to them.

| Region / control | Bound to | Purpose |
|---|---|---|
| `PreviewControls` (`SetupPreviewControls`) | (inherited study) | Preview Image (Ctrl+P) and Auto Preview, Draft only |
| `SetupLockNote` (`SetupLockNote`) | (inherited study) | Explains the lock and offers Duplicate to Change… |
| `NoSetupText` | `HasSetup`, `StudyScreenViewModel.NoSetupText` | Shown when the study has no set-up |
| `Gantry` (`GantrySchematic`) | `StageSteps`, `Chip.Label`, `Setup.SliceCentre.Text`, `Setup.SliceThickness.Text` | Ring stepper and scan plane drawing |
| `TechniqueSection`, `PresetBox`, `BowtieBox` | `Setup.PresetChoices`, `SelectedPreset`, `Setup.Bowties`, `Bowtie`, `IsEditable` | Preset and bowtie choice (hit-test disabled when not editable) |
| `PresetNotice` | `Setup.PresetNotice`, `Setup.HasPresetNotice` | Which out-of-range fields a preset pick put back (A24-28) |
| `KvStepper`, `MAsStepper`, `RotationStepper` | `Setup.Kv`, `Setup.MAs`, `Setup.RotationTime` (Label, Unit, Text, Min, Max, Hint) | Readout steppers with fixed small-change steps from `InstrumentWorkspaceViewModel` |
| `ReconstructionSection`, `ConsoleMethodPicker` | `Setup.MethodPicker` | Reconstruction method and IR strength |
| `KernelStepper`, `ConsoleKernelPicker` | `Setup.Kernel`, `Setup.KernelPicker` (Index, MinIndex, MaxIndex, IsSiemensStyle, DecodeLine1) | Kernel index stepper; readout flyout opens the full picker |
| `KernelUnavailable` | `Setup.HasKernelPicker`, `Setup.Kernel` | Fallback text |
| `SlicesSection`, `SliceStepper`, `ScanPlaneStepper`, `SliceRange` | `Setup.SliceThickness`, `Setup.SliceCentre`, `Setup.SliceRangeText` | Slice thickness and scan plane |
| `GeometrySection`, `DetectorSection`, `PhysicsSection`, `PlacementSection` | `Setup` | Shared set-up sections |
| `Estimate` (`SetupEstimateView`) | (inherited study) | Time, raw data, compute and simulated CTDIvol |

### InstrumentConsole.axaml.cs

`Views/Simulation/Panels/InstrumentConsole.axaml.cs` · 23 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `InstrumentConsole` (class) | - | - | Console Set-up column |
| `InstrumentConsole()` | - | - | Loads the XAML and creates the `SetupSectionScroller` over itself |
| `InstrumentConsole.ShowSection` | `section` (string) - the block name a recipe part asks for | bool - true when the block exists | Delegates to `SetupSectionScroller.ShowSection` to scroll the named block into view |

### InstrumentDrawer.axaml

`Views/Simulation/Panels/InstrumentDrawer.axaml` · 46 lines

The Instrument console's drawer (data context `StudyScreenViewModel`). It takes the console column's place while the study's side-panel tab is Ground truth or Details. A panel with a header row (segmented radio buttons Ground truth and Details, and a Close button that returns to Set-up) and a scrolling body that shows either `GroundTruthPanel` (data context `GroundTruth`) or `DetailsPanel`. The radio buttons execute `ShowSidePanelTabCommand` with parameter 2 or 3; Close passes 0.

| Region / control | Bound to | Purpose |
|---|---|---|
| `GroundTruthSegment`, `DetailsSegment` | `ShowSidePanelTabCommand` ("2", "3"), `SelectedSidePanelTab` via `IsGroundTruth`/`IsDetails` converters (one way) | Switch between the two drawer tabs |
| `CloseDrawerButton` | `ShowSidePanelTabCommand` ("0") | Close the drawer, show Set-up |
| `DrawerGroundTruth` | `GroundTruth` | Ground truth panel, visible on tab 2 |
| `DrawerDetails` | (inherited `StudyScreenViewModel`) | Details panel, visible on tab 3 |

### InstrumentDrawer.axaml.cs

`Views/Simulation/Panels/InstrumentDrawer.axaml.cs` · 29 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `InstrumentDrawer` (class) | - | - | Drawer control with static converters; holds no state |
| `InstrumentDrawer()` | - | - | Loads the XAML |
| `DetailsTab` (const int = 3) | - | - | Index of the Details side-panel tab |
| `InstrumentDrawer.IsOpenFor` | `tab` (int) - selected side-panel tab | bool - true for Ground truth (`StudyScreenViewModel.GroundTruthTab`) or Details | Pure test used by the converters |
| `IsOpen`, `IsClosed`, `IsGroundTruth`, `IsDetails` (static `FuncValueConverter<int,bool>`) | `tab` (int) | bool | Visibility converters for the drawer and its two panes; `IsOpen` and `IsClosed` are used by `InstrumentWorkspaceView.axaml`, the other two by this view |

### JobStrip.axaml

`Views/Simulation/Panels/JobStrip.axaml` · 42 lines

The running-job strip shown in every workspace while the study has a queued or running job (`ShowsJobStrip`). A bordered grid: the stage stepper (rasterise, primary, scatter, detector, noise, reconstruct), a progress bar, the stage text, the time text and a Cancel button spanning the rows. A local style hides the steps when the border has the `Compact` class (the one-line arrangement). The code-behind moves the parts between the full and one-line layouts.

| Region / control | Bound to | Purpose |
|---|---|---|
| `StripBorder` | `ShowsJobStrip` | Visibility of the strip; carries the `Compact` class |
| `JobStepper` | `StageSteps` | Stage stepper |
| `JobProgress` | `JobPercent` | Progress bar 0-100 |
| `JobStageText`, `JobTimeText` | `JobStageText`, `JobTimeText` | Stage, elapsed and time left (also tooltips) |
| `CancelJobButton` | `CancelJobCommand` | The only Cancel of the screen while running |

### JobStrip.axaml.cs

`Views/Simulation/Panels/JobStrip.axaml.cs` · 95 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `JobStrip` (class) | - | - | Job strip with a one-line layout for short windows |
| `JobStrip()` | - | - | Loads the XAML and applies the full layout (`Arrange(false)`) |
| `CompactBelowHeight` (const double = 1000) | - | - | Window height in logical px below which the strip is one line |
| `IsCompactProperty` / `IsCompact` | `bool` | bool | Styled property for the one-line arrangement; set from the window's height |
| `JobStrip.OnAttachedToVisualTree` | `e` (`VisualTreeAttachmentEventArgs`) | void | Stores the `TopLevel`, subscribes to its `PropertyChanged` and sets `IsCompact` from the current client height |
| `JobStrip.OnDetachedFromVisualTree` | `e` | void | Unsubscribes from the `TopLevel` and clears the reference so a switched-away workspace is not kept alive |
| `JobStrip.OnTopLevelPropertyChanged` | `sender`, `e` (`AvaloniaPropertyChangedEventArgs`) | void | When `TopLevel.ClientSizeProperty` changes, recomputes `IsCompact` |
| `JobStrip.IsShort` | `windowHeight` (double) | bool - true when 0 < height < 1000 | Decides the compact arrangement |
| `JobStrip.OnPropertyChanged` | `change` (`AvaloniaPropertyChangedEventArgs`) | void | Calls `Arrange` when `IsCompact` changes |
| `JobStrip.Arrange` | `compact` (bool) | void | Sets the `Compact` class, moves stepper, progress, stage and time cells, switches text wrapping and trimming, replaces the row and column definitions ("Auto" or "Auto,Auto,Auto"; "*,2*,*,Auto" or "Auto,*,Auto,Auto") and Cancel's row span |
| `JobStrip.Place` | `control` (Control), `row`, `column`, `columnSpan` (int) | void | Sets the three Grid attached properties on a control |

### KernelPicker.axaml

`Views/Simulation/Panels/KernelPicker.axaml` · 163 lines

The reconstruction-kernel picker (data context `KernelPickerViewModel`), shared by Reconstruct... and Set-up > Default reconstruction (and the Instrument console's kernel flyout). When editable it shows a Generic | Siemens-style segmented switch, an editable kernel-name box with a two-line decode readout and name error or warning, then either a generic-kernel combo or the Siemens pickers (Type combo and Sub-type list whose items can be disabled with a reason, and a resolution-index slider with a hatched track for the part the unit cannot reach and "Smoother / Sharper, noisier" captions). Below it shows a readout line and an MTF curve drawn on a canvas (target dashed, reached solid, 50 % and 10 % drop lines) with a legend. Outside Draft (`!IsEditable`) every editable control is replaced by a read-only text box in the locked look. `ShowsLockedOutline` makes the picker draw its own dashed outline when it is shown alone (flyout).

| Region / control | Bound to | Purpose |
|---|---|---|
| Root `Panel` (`SetupLocked`, `PickerOutlined` classes) | `!IsEditable`, `ShowsLockedOutline` | Locked look and optional own outline |
| `FamilyReadOnly` | `FamilyText` | Read-only family text when locked |
| `GenericSegment`, `SiemensSegment` | `IsGeneric`, `IsSiemensStyle` | Family switch |
| `KernelNameBox` / `KernelNameReadOnly` | `NameText`, `NameError`, `KernelName` | Type a kernel name (e.g. Br40f) or show it read-only |
| `DecodeLine` and children | `DecodeInfo`, `DecodeLine1`, `DecodeLine2`, `NameError`, `Warning` and their Has* flags | Decode of the name, error and warning text |
| `GenericBox` / `GenericReadOnly` | `GenericChoices`, `SelectedGeneric`, `ShowsGenericBox`, `ShowsGenericText` | Generic kernel choice |
| `SiemensPickers` | `IsSiemensStyle` | Container of the Siemens-style controls |
| `TypeBox` / `TypeReadOnly` | `TypeChoices` (`KernelTypeChoice` IsEnabled, Label, Line, AccessibleName, Reason), `SelectedType` | Kernel type; unavailable types disabled with a reason |
| `SubTypeList` / `SubTypeReadOnly` | `SubTypeChoices`, `SelectedSubType` | Kernel sub-type list |
| `IndexReadOnly`, `IndexEditor`, `IndexValue`, `IndexSlider` | `IndexText`, `MinIndex`, `MaxIndex`, `Index`, `KernelPickerViewModel.IndexLargeChange` | Resolution index |
| `IndexTrack`, `LimitedHatch`, `LimitTick` | `ReachableWidth`, `LimitedWidth`, `HasLimit`, `LimitText`, `KernelPickerViewModel.Hatch` | Hatched unreachable part of the index range |
| `LimitedSentence`, `TargetText`, `Readout` | `LimitedSentence`, `TargetText`, `ReadoutText` | Explanatory texts |
| `MtfCurve` canvas | `DropLines`, `TargetCurve`, `ReachedCurve`, `HasTarget`, `LabelLeft`, `HalfLabelTop`, `TenthLabelTop`, `AxisEndText`, `ReachedLegend`, `CurveAccessibleName` | MTF plot and legend (path data strings turned into geometry by `KernelPicker.PathData`) |

### KernelPicker.axaml.cs

`Views/Simulation/Panels/KernelPicker.axaml.cs` · 59 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `KernelPicker` (class) | - | - | Code-behind of the picker |
| `PathData` (static `FuncValueConverter<string?, Geometry?>`) | `s` (string?) - SVG path markup | `Geometry?` - parsed `StreamGeometry`, or null for null or empty markup | Converter used by the curves and the hatch; parses on every conversion |
| `KernelPicker()` | - | - | Loads the XAML; adds a bubbling `KeyDown` handler (`OnIndexKey`) to the slider; adds a `RequestBringIntoView` handler to the sub-type list that marks the request handled unless the keyboard focus is inside the list, so a loaded selection does not scroll the Set-up panel |
| `ShowsLockedOutlineProperty` / `ShowsLockedOutline` | bool | bool | Styled property: true where the picker is shown on its own (flyout or tray) |
| `KernelPicker.OnIndexKey` | `sender` (object?), `e` (`KeyEventArgs`) | void | If not handled and the slider is enabled: arrows change the value by `SmallChange`, Page Up/Down by `LargeChange`, Home/End jump to the ends; the result is clamped to the slider range and the event marked handled. Other keys ignored |

### MethodPicker.axaml

`Views/Simulation/Panels/MethodPicker.axaml` · 41 lines

The reconstruction method and iterative-reconstruction strength picker (data context `ReconstructionMethodViewModel`), shared by Reconstruct... and Set-up > Default reconstruction in every workspace. Editable: a Method combo with the chosen method's hint and, for iterative methods, a Strength combo (items give the noise ratio on water) with two hint lines. Outside Draft the combos give way to read-only text boxes in the locked look. A problem text appears when the kernel or slice thickness breaks a rule.

| Region / control | Bound to | Purpose |
|---|---|---|
| Root `Panel` (`SetupLocked`, `PickerOutlined`) | `!IsEditable`, `ShowsLockedOutline` | Locked look and optional own outline |
| `MethodBox` / `MethodReadOnly` | `Methods`, `SelectedMethod`, `MethodHint`, `PickHintText` | Method choice |
| `MethodHintText` | `MethodHint` | Hint of the chosen method |
| `StrengthBox` / `StrengthReadOnly` (visible when `IsIterative`) | `Strengths`, `SelectedStrength`, `StrengthHintText` | IR strength |
| `StrengthHintText`, `PickHintText` | `StrengthHintText`, `PickHintText` | Strength hints |
| `MethodProblemText` | `Problem`, `HasProblem` | Rule broken by kernel or slice thickness |

### MethodPicker.axaml.cs

`Views/Simulation/Panels/MethodPicker.axaml.cs` · 23 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `MethodPicker` (class) | - | - | Code-behind of the picker |
| `MethodPicker()` | - | - | Loads the XAML |
| `ShowsLockedOutlineProperty` / `ShowsLockedOutline` | bool | bool | Styled property: true where the picker is shown alone so it draws its own locked outline (same meaning as on `KernelPicker`) |

### PhysicsSection.axaml

`Views/Simulation/Panels/PhysicsSection.axaml` · 56 lines

Set-up section for physics (data context `StudySetupViewModel`): Quality segmented switch (Preview or Realistic), Scatter combo (Monte Carlo, Kernel, Off), checkboxes for scatter correction (enabled only when scatter is used), bone beam-hardening correction, noise and anti-scatter grid, each with a one-line hint. Outside Draft the controls are disabled for the mouse with `IsHitTestVisible` bound to `IsEditable` and the panel shows the locked dashed outline.

| Region / control | Bound to | Purpose |
|---|---|---|
| Root `Panel`, `SetupLockedDash` | `IsLocked` | Locked look |
| `QualitySegments`, `PreviewQualityButton`, `RealisticQualityButton` | `IsEditable`, `IsPreviewQuality`, `IsRealisticQuality` | Quality choice |
| `ScatterBox` | `ScatterChoices`, `Scatter`, `IsEditable` | Scatter model |
| `ScatterCorrectionBox` | `ScatterCorrection`, `UsesScatter`, `IsEditable` | Scatter correction |
| `BoneCorrectionBox`, `NoiseBox`, `GridBox` | `BoneCorrection`, `Noise`, `AntiScatterGrid` | Other physics switches |
| Hints | `StudySetupViewModel.QualityHint`, `ScatterHint`, `ScatterCorrectionHint`, `BoneCorrectionHint`, `NoiseHint`, `GridHint` (x:Static) | One wording for every place that explains a switch |

### PhysicsSection.axaml.cs

`Views/Simulation/Panels/PhysicsSection.axaml.cs` · 9 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PhysicsSection` (class) | - | - | UserControl for Set-up > Physics |
| `PhysicsSection()` | - | - | Loads the XAML |

### PlacementSection.axaml

`Views/Simulation/Panels/PlacementSection.axaml` · 48 lines

Set-up section for phantom placement (data context `StudySetupViewModel`): numeric fields (offset x, y, z and rotation, from `PlacementFields`, read-only when locked) and a Patient position segmented switch (Head first HFS or Feet first FFS) with a hint that feet-first changes only the patient-position tag.

| Region / control | Bound to | Purpose |
|---|---|---|
| Root `Panel`, `SetupLockedDash` | `IsLocked` | Locked look |
| Fields ItemsControl | `PlacementFields` (`UnitNumberField`) | Offsets and rotation with hint and error |
| `OrientationSegments` | `IsEditable`, `IsHeadFirst`, `IsFeetFirst` | Patient position |

### PlacementSection.axaml.cs

`Views/Simulation/Panels/PlacementSection.axaml.cs` · 9 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PlacementSection` (class) | - | - | UserControl for Set-up > Placement |
| `PlacementSection()` | - | - | Loads the XAML |

### PreviewImageView.axaml

`Views/Simulation/Panels/PreviewImageView.axaml` · 50 lines

The shared preview pane (data context `StudyScreenViewModel`), the same in every workspace: a title "Preview Image" over a window combo (`PreviewWindows`), then a black image viewport with the preview bitmap and a "SIMULATED" corner label (only while a bitmap exists) or an empty-state with the run status, then captions under the image ("Preview - not stored", the iterative-method label and note).

| Region / control | Bound to | Purpose |
|---|---|---|
| `PreviewWindowBox` | `StudyScreenViewModel.PreviewWindows` (static), `SelectedPreviewWindow` | Window of the preview, HU |
| Viewport Border | `PreviewBitmap` (visible when not null) | Image area |
| `PreviewImage` | `PreviewBitmap` | The preview slice |
| `PreviewStatus` (EmptyState) | `HasPreviewStatus`, `PreviewStatus` | Making, paused or why there is none |
| `PreviewCaption` | `StudyScreenViewModel.PreviewLabel` (static) | "Preview - not stored" |
| `PreviewMethodLabel`, `PreviewMethodNote` | `Setup.MethodPicker.PreviewLabel/HasPreviewLabel`, `PreviewNote/HasPreviewNote` | IR preview label and ADMIRE-style note |

### PreviewImageView.axaml.cs

`Views/Simulation/Panels/PreviewImageView.axaml.cs` · 9 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PreviewImageView` (class) | - | - | UserControl for the preview pane |
| `PreviewImageView()` | - | - | Loads the XAML |

### ReconstructionFilmstrip.axaml

`Views/Simulation/Panels/ReconstructionFilmstrip.axaml` · 90 lines

The Instrument workspace's filmstrip under the image (data context `StudyScreenViewModel`). Left: a "RECONSTRUCTIONS" label with a toolbar (Reconstruct..., Open in Viewer, Set as Default, divider, Delete; icon buttons except Reconstruct...). Right: a horizontally scrolling `ListBox` of frames (default star, name, "Files missing" badge, detail), or a one-line empty text, the reason Reconstruct... is unavailable, and the shared `FailedReconstructionRow`. Same commands and selection as `ReconstructionsPanel`.

| Region / control | Bound to | Purpose |
|---|---|---|
| `FilmReconstructButton` | `ReconstructCommand` | Make a new reconstruction (Ctrl+R) |
| `FilmOpenButton` | `OpenReconstructionCommand` | Open the selection in the viewer |
| `FilmSetDefaultButton` | `SetDefaultReconstructionCommand` | Make the selection the default |
| `FilmDeleteButton` | `DeleteReconstructionCommand` | Delete the selection (a study keeps at least one) |
| `FilmstripList` | `Reconstructions`, `SelectedReconstruction` (two-way), `HasNoReconstructions` | Frames (`ReconstructionRow`: `IsDefault`, `Name`, `HasFiles`, `Detail`, `AccessibleName`) |
| `FilmEmptyText` | `HasNoReconstructions` | Empty text |
| `FilmReconstructReason` | `ReconstructUnavailableReason`, `HasReconstructUnavailableReason` | Why Reconstruct... is unavailable |
| `FilmFailedRow` | (study) | Failed reconstruction callout |

### ReconstructionFilmstrip.axaml.cs

`Views/Simulation/Panels/ReconstructionFilmstrip.axaml.cs` · 9 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReconstructionFilmstrip` (class) | - | - | UserControl for the filmstrip |
| `ReconstructionFilmstrip()` | - | - | Loads the XAML |

### ReconstructionSection.axaml

`Views/Simulation/Panels/ReconstructionSection.axaml` · 30 lines

Set-up > Default reconstruction (data context `StudySetupViewModel`): the shared `MethodPicker` (data context `MethodPicker`), the protocol method text, the shared `KernelPicker` (data context `KernelPicker`, shown when `HasKernelPicker`) or a plain "Kernel: x" text, and a hint that Acquire makes this reconstruction first and marks it default. Locks like the other sections outside Draft.

| Region / control | Bound to | Purpose |
|---|---|---|
| Root `Panel`, `SetupLockedDash` | `IsLocked` | Locked look |
| `MethodPicker` | `MethodPicker` | Method and IR strength |
| `ProtocolMethodText` | `ProtocolMethodText`, `HasProtocolMethod` | Method imposed by the protocol |
| `KernelPicker` | `KernelPicker`, `HasKernelPicker` | Kernel choice |
| `KernelUnavailable` | `Kernel`, `!HasKernelPicker` | Fallback text |

### ReconstructionSection.axaml.cs

`Views/Simulation/Panels/ReconstructionSection.axaml.cs` · 9 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReconstructionSection` (class) | - | - | UserControl for Set-up > Default reconstruction |
| `ReconstructionSection()` | - | - | Loads the XAML |

### ReconstructionsPanel.axaml

`Views/Simulation/Panels/ReconstructionsPanel.axaml` · 84 lines

The study screen's Reconstructions tab (data context `StudyScreenViewModel`): a wrapping toolbar (Reconstruct..., Open in Viewer, Set as Default, divider, Delete, all with text), the reason Reconstruct... is unavailable, the `FailedReconstructionRow`, a list of the study's reconstructions (default star, name, detail, created text, "Files missing" badge) and an empty state.

| Region / control | Bound to | Purpose |
|---|---|---|
| `ReconstructButton`, `OpenReconstructionButton`, `SetDefaultButton`, `DeleteReconstructionButton` | `ReconstructCommand`, `OpenReconstructionCommand`, `SetDefaultReconstructionCommand`, `DeleteReconstructionCommand` | Toolbar |
| `ReconstructReason` | `ReconstructUnavailableReason`, `HasReconstructUnavailableReason` | Why Reconstruct... is off |
| `FailedRow` | (study) | Failed-job callout |
| `ReconstructionList` | `Reconstructions`, `SelectedReconstruction` (two-way) | Rows with `DefaultStar` (`IsDefault`), `Name`, `Detail`, `CreatedText`, `HasFiles` |
| EmptyState | `HasNoReconstructions` | "No reconstructions yet" |

### ReconstructionsPanel.axaml.cs

`Views/Simulation/Panels/ReconstructionsPanel.axaml.cs` · 9 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ReconstructionsPanel` (class) | - | - | UserControl for the Reconstructions tab |
| `ReconstructionsPanel()` | - | - | Loads the XAML |

### SetupEstimateView.axaml

`Views/Simulation/Panels/SetupEstimateView.axaml` · 28 lines

The Set-up estimate block, one copy for the Set-up panel, the Instrument console and the Pipeline's Unit · Technique inspector (A28-01, WP-33c). The root is a `StackPanel` (inset, `SpaceSm`), not a UserControl, so a host lays it out exactly as the old inline copy; data context the study, set by the host, which also decides when it shows. ESTIMATE label, divider, a Time / Raw data / Compute / Dose grid and the `StudyScreenViewModel.EstimateHint` hint. The Notebook writes the estimate as one line with the same hint.

| Region / control | Bound to | Purpose |
|---|---|---|
| `EstimateTime`, `EstimateRaw`, `EstimateCompute`, `EstimateCtdi` | `EstimateTimeText`, `EstimateRawText`, `EstimateComputeText`, `CtdiText` | The four values |
| Hint | `StudyScreenViewModel.EstimateHint` (x:Static) | "Approximate: …" |

### SetupEstimateView.axaml.cs

`Views/Simulation/Panels/SetupEstimateView.axaml.cs` · 17 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SetupEstimateView` (class) | - | - | `StackPanel` subclass; `StyleKeyOverride` is `StackPanel`. Not the `SetupEstimate` record it shows |
| `SetupEstimateView()` | - | - | Loads the XAML |

### SetupLockNote.axaml

`Views/Simulation/Panels/SetupLockNote.axaml` · 27 lines

Set-up's read-only note outside Draft, one copy for the four workspaces (A28-01, WP-33c). The root is a `Border.Callout` bound to `IsSetupLocked`, so a host's layout is as with the inline copy; data context the study, set by the host (the Pipeline inspector wraps it in a Panel that also needs `SelectedNode.HasSettings`). Its names are in its own name scope: tests find them with a visual-tree search.

| Region / control | Bound to | Purpose |
|---|---|---|
| Root (`Border.Callout`) | `IsSetupLocked` | Shown outside Draft |
| `LockText` | `SetupLockText` | "Cancel to change settings" or the acquired note |
| `DuplicateToChangeButton` | `DuplicateCommand`, `ShowsDuplicateToChange` | Duplicate to Change… once acquired |

### SetupLockNote.axaml.cs

`Views/Simulation/Panels/SetupLockNote.axaml.cs` · 17 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SetupLockNote` (class) | - | - | `Border` subclass; `StyleKeyOverride` is `Border` (so `Border.Callout` applies) |
| `SetupLockNote()` | - | - | Loads the XAML |

### SetupPanel.axaml

`Views/Simulation/Panels/SetupPanel.axaml` · 34 lines

The study's whole Set-up for the Ribbon workspace's side panel (data context `StudyScreenViewModel`): Preview Image button and Auto Preview checkbox (Draft only), the lock note with "Duplicate to Change..." outside Draft, a "no set-up" text, then six sections in order (Technique, Geometry, Default reconstruction, Detector, Physics, Placement, each with data context `Setup`) and an ESTIMATE block (time, raw data, compute, simulated CTDIvol).

| Region / control | Bound to | Purpose |
|---|---|---|
| `PreviewControls` (`SetupPreviewControls`) | (inherited study) | Preview Image and Auto Preview |
| `SetupLockNote` (`SetupLockNote`) | (inherited study) | Lock explanation and Duplicate |
| `NoSetupText` | `HasSetup` | Shown without a set-up |
| `Sections` | `HasSetup` | Container of the six sections |
| `TechniqueSection`, `GeometrySection`, `ReconstructionSection`, `DetectorSection`, `PhysicsSection`, `PlacementSection` | `Setup` | The section views (names are the scroll targets) |
| `Estimate` (`SetupEstimateView`) | (inherited study) | Estimate grid |

### SetupPanel.axaml.cs

`Views/Simulation/Panels/SetupPanel.axaml.cs` · 23 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SetupPanel` (class) | - | - | Set-up panel code-behind |
| `SetupPanel()` | - | - | Loads the XAML and creates a `SetupSectionScroller` over itself |
| `SetupPanel.ShowSection` | `section` (string) - recipe part's section name | bool - true when the block exists | Delegates to the scroller |

### SetupPreviewControls.axaml

`Views/Simulation/Panels/SetupPreviewControls.axaml` · 22 lines

Preview Image (Outline, Ctrl+P) and Auto Preview, Draft only: one copy for the Set-up panel, the Instrument console, the Notebook's §2 cell and the Pipeline's canvas toolbar (A28-01, WP-33c). The root is a horizontal `StackPanel` (`SpaceMd`) bound to `IsDraftStudy`; data context the study, set by the host (the Pipeline places it across the toolbar grid's first two columns).

| Region / control | Bound to | Purpose |
|---|---|---|
| Root | `IsDraftStudy` | Shown in Draft |
| `PreviewImageButton` | `PreviewImageCommand` | Preview Image |
| `AutoPreviewBox` | `IsAutoPreview` | Auto Preview (600 ms after a change) |

### SetupPreviewControls.axaml.cs

`Views/Simulation/Panels/SetupPreviewControls.axaml.cs` · 17 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SetupPreviewControls` (class) | - | - | `StackPanel` subclass; `StyleKeyOverride` is `StackPanel` |
| `SetupPreviewControls()` | - | - | Loads the XAML |

### SetupRibbonControls.axaml

`Views/Simulation/Panels/SetupRibbonControls.axaml` · 55 lines

The Ribbon console's Acquire tab controls (data context `StudySetupViewModel`, the same one the Set-up tab uses): a "Technique" ribbon group (kV and mAs text boxes with unit suffix, scan-preset combo) and a "Physics" group (Preview/Realistic switch, scatter combo). Text boxes are read-only when locked; the combos and the switch use `IsHitTestVisible` bound to `IsEditable`.

| Region / control | Bound to | Purpose |
|---|---|---|
| `RibbonKv`, `RibbonMAs` | `Kv.Text`, `MAs.Text`, `IsLocked` | kV and mAs |
| `RibbonPreset` | `PresetChoices`, `SelectedPreset`, `PresetTip`, `IsEditable` | Scan preset |
| `RibbonPreviewQuality`, `RibbonRealisticQuality` | `IsPreviewQuality`, `IsRealisticQuality` | Quality |
| `RibbonScatter` | `ScatterChoices`, `Scatter` | Scatter model |

### SetupRibbonControls.axaml.cs

`Views/Simulation/Panels/SetupRibbonControls.axaml.cs` · 9 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SetupRibbonControls` (class) | - | - | UserControl for the Acquire tab controls |
| `SetupRibbonControls()` | - | - | Loads the XAML |

### SetupSectionScroller.cs

`Views/Simulation/Panels/SetupSectionScroller.cs` · 57 lines

Internal helper shared by `SetupPanel` and `InstrumentConsole`. It watches the owner's `StudyScreenViewModel` only while the owner is attached to the visual tree (so a switched-away workspace is not kept alive by the study) and scrolls the named Set-up block into view when `RequestedSetupSection` changes.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SetupSectionScroller` (class) | - | - | Scrolls Set-up blocks into view |
| `SetupSectionScroller(owner)` | `owner` (Control) - the panel hosting the sections | - | Stores the owner; on attach starts watching its `StudyScreenViewModel` and posts a scroll if a section is already requested; on detach stops watching; on `DataContextChanged` re-targets (only while attached) |
| `SetupSectionScroller.ShowSection` | `section` (string) | bool - true when a control exists | Finds the owner's control named by `StudyScreenViewModel.SetupSectionControlName(section)` and calls `BringIntoView` |
| `SetupSectionScroller.Watch` | `vm` (StudyScreenViewModel?) | void | Swaps the `PropertyChanged` subscription from the old view model to the new one (no-op when the same) |
| `SetupSectionScroller.OnViewModelPropertyChanged` | `sender`, `e` (`PropertyChangedEventArgs`) | void | On `RequestedSetupSection` with a non-null value, posts a scroll |
| `SetupSectionScroller.Post` | `section` (string) | void | Posts `ShowSection` to the UI thread at Background priority so layout has settled |

### StudyBrowser.axaml

`Views/Simulation/Panels/StudyBrowser.axaml` · 62 lines

The study browser of the Ribbon and Instrument workspaces (data context `StudyScreenViewModel`). Collapsed it is a narrow rail with an expand chevron; expanded it is a panel of `InspectorWidth` with a "Studies" header, a collapse button and a scrolling list of every simulated study (name, "On screen" marker for the current one, status chip with icon). Clicking a row opens that study in place.

| Region / control | Bound to | Purpose |
|---|---|---|
| `BrowserRail`, `ExpandBrowserButton` | `IsStudyBrowserExpanded` (negated), `ToggleStudyBrowserCommand` | Collapsed rail |
| `BrowserPanel`, `CollapseBrowserButton` | `IsStudyBrowserExpanded`, `ToggleStudyBrowserCommand` | Expanded panel |
| `BrowserList` | `BrowserStudies` (`StudyBrowserRow`: `Name`, `IsCurrent`, `Tip`, `Chip`) | One button per study; command is `OpenBrowserStudyCommand` reached via `$parent[UserControl]` |

### StudyBrowser.axaml.cs

`Views/Simulation/Panels/StudyBrowser.axaml.cs` · 12 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `StudyBrowser` (class) | - | - | UserControl, no logic |
| `StudyBrowser()` | - | - | Loads the XAML |

### TechniqueSection.axaml

`Views/Simulation/Panels/TechniqueSection.axaml` · 51 lines

Set-up > Technique (data context `StudySetupViewModel`): scan preset combo, numeric technique fields (kV, mAs, rotation time and others from `TechniqueFields`, read-only when locked), bowtie combo and a hint (body versus head bowtie, also picks CTDIvol 16 or 32).

| Region / control | Bound to | Purpose |
|---|---|---|
| Root `Panel`, `SetupLockedDash` | `IsLocked` | Locked look |
| `PresetBox` | `PresetChoices`, `SelectedPreset`, `PresetTip`, `IsEditable` | Scan preset |
| `PresetNotice` | `PresetNotice`, `HasPresetNotice` | Which out-of-range fields a preset pick put back (A24-28) |
| Fields ItemsControl | `TechniqueFields` (`UnitNumberField`) | Typed technique fields |
| `BowtieBox` | `Bowties`, `Bowtie`, `IsEditable` | Bowtie filter |

### TechniqueSection.axaml.cs

`Views/Simulation/Panels/TechniqueSection.axaml.cs` · 9 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TechniqueSection` (class) | - | - | UserControl for Set-up > Technique |
| `TechniqueSection()` | - | - | Loads the XAML |

## Views/Simulation/Workspaces

| File | Lines |
|---|---|
| [InstrumentWorkspaceView.axaml](#instrumentworkspaceviewaxaml) | 106 |
| [InstrumentWorkspaceView.axaml.cs](#instrumentworkspaceviewaxamlcs) | 17 |
| [NotebookWorkspaceView.axaml](#notebookworkspaceviewaxaml) | 150 |
| [NotebookWorkspaceView.axaml.cs](#notebookworkspaceviewaxamlcs) | 125 |
| [PipelineInspector.axaml](#pipelineinspectoraxaml) | 161 |
| [PipelineInspector.axaml.cs](#pipelineinspectoraxamlcs) | 40 |
| [PipelineSetupParts.axaml](#pipelinesetuppartsaxaml) | 83 |
| [PipelineSetupParts.axaml.cs](#pipelinesetuppartsaxamlcs) | 9 |
| [PipelineWorkspaceView.axaml](#pipelineworkspaceviewaxaml) | 150 |
| [PipelineWorkspaceView.axaml.cs](#pipelineworkspaceviewaxamlcs) | 82 |
| [RibbonWorkspaceView.axaml](#ribbonworkspaceviewaxaml) | 293 |
| [RibbonWorkspaceView.axaml.cs](#ribbonworkspaceviewaxamlcs) | 53 |

### InstrumentWorkspaceView.axaml

`Views/Simulation/Workspaces/InstrumentWorkspaceView.axaml` · 106 lines

The Instrument console workspace (data context `InstrumentWorkspaceViewModel`, which exposes the `Study`). A two-row grid: the body, and a filmstrip row. The body has three columns: the study browser (rail or panel), the image centre (the hosted viewer's `HostedViewerToolbar`, then either the shared `PreviewImageView` or the `ViewerSlot` decorator that receives the single viewer, then the `JobStrip`), and a fixed-width console column. The console column has a console bar (window preset buttons, Ground Truth, Details and Export DICOM... buttons) over either the `InstrumentConsole` (Set-up) or the `InstrumentDrawer` (Ground truth or Details), chosen by `Study.SelectedSidePanelTab` through the drawer converters. Focus Image (`ShowsSideColumns` false) hides the browser, the console column and the filmstrip.

| Region / control | Bound to | Purpose |
|---|---|---|
| `BrowserColumn` | `Study.ShowsSideColumns` | Hosts `StudyBrowser` |
| `ViewerToolsRow`, `ViewerToolsBar` | `!Study.ShowsPreviewPane`, `Study.Viewer` | Viewer ribbon tabs, hidden while the preview is the image |
| `PreviewArea` | `Study.ShowsPreviewPane` | The preview pane until a reconstruction exists |
| `ViewerSlot` (`Decorator`) | `!Study.ShowsPreviewPane` | Receives the study screen's viewer |
| `JobStrip` | `Study` | Running-job strip |
| `ConsoleColumn` | `Study.ShowsSideColumns`, width `DialogWidthSm` | Console column |
| `ConsoleWindowPresets` | `Study.WindowPresets` (`AcrWindow`), `Study.ApplyWindowPresetCommand` | Window preset buttons |
| `ConsoleGroundTruth`, `ConsoleDetails` | `Study.ShowSidePanelTabCommand` ("2", "3") | Open the drawer |
| `ConsoleExport` | `Study.ExportDicomCommand` | Export DICOM... |
| `ConsolePanel`, `Console` | `Study.SelectedSidePanelTab` via `InstrumentDrawer.IsClosed` | Set-up console |
| `DrawerPanel`, `Drawer` | via `InstrumentDrawer.IsOpen` | Ground truth and Details drawer |
| `FilmstripRow`, `Filmstrip` | `Study.ShowsSideColumns` | Reconstruction filmstrip |

### InstrumentWorkspaceView.axaml.cs

`Views/Simulation/Workspaces/InstrumentWorkspaceView.axaml.cs` · 17 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `InstrumentWorkspaceView` (class) | - | - | Arrangement only |
| `InstrumentWorkspaceView()` | - | - | Loads the XAML; when the toolbar raises `PaneFocusRequested`, calls `DicomViewerView.FocusActivePane()` on the viewer in `ViewerSlot` (if any) |

### NotebookWorkspaceView.axaml

`Views/Simulation/Workspaces/NotebookWorkspaceView.axaml` · 150 lines

The Teaching notebook workspace (data context `NotebookWorkspaceViewModel`): the study as a scrolling document of numbered cells. A grid with three columns: the study browser rail, the `Document` scroll viewer, and an outline margin ("CONTENTS"); a `JobStrip` spans the bottom row. The page holds `NotebookSetupCells` (sections 1 Phantom and 2 Acquisition), the section 3 Result cell (the viewer's toolbar, window preset buttons, Reconstruct..., Export DICOM..., Open in DICOM Viewer, the unavailable reason, the image area with either the preview pane or the `ViewerSlot` (wheel does not step slices there), a slice slider bound to the viewer's active pane and a wheel hint), section 4 Reconstructions, section 5 Ground truth, section 6 Details and section 7 Notes. Under Focus Image (`ShowsSideColumns` false) only the Result cell with the viewer's tools stays. Each outline button scrolls to its cell and, where relevant, runs the same command as the Ribbon's buttons.

| Region / control | Bound to | Purpose |
|---|---|---|
| `BrowserColumn` | `Study.ShowsSideColumns` | `StudyBrowser` rail |
| `Document`, `Page` | - | Scrolling page |
| `SetupCells` | `Study.ShowsSideColumns` | Cells 1 and 2 |
| `ResultCell` (`NotebookCell`) | `Study.ShowsSideColumns` (heading) | Cell 3, the image |
| `ViewerToolsRow`, `ViewerToolsBar` | `!Study.ShowsPreviewPane`, `Study.Viewer` | Viewer ribbon tabs |
| `NotebookWindowPresets` | `Study.WindowPresets`, `Study.ApplyWindowPresetCommand` | Window presets |
| `NotebookReconstruct`, `NotebookExport`, `NotebookOpenInViewer` | `Study.ReconstructCommand`, `ExportDicomCommand`, `OpenInDicomViewerCommand` | Image actions |
| `ImageArea`, `PreviewArea`, `ViewerSlot` | `Study.ShowsPreviewPane` | Preview or viewer; the code-behind sets the image area's height |
| `SliceRow`, `SliceSlider`, `SliceText` | `Study.Viewer.ActivePane` (`HasManySlices`, `LastSliceIndex`, `SliderSlice`, `SliceText`) | Slice slider |
| `WheelHint` | `Study.ShowsSideColumns` | Explains wheel behaviour |
| `ReconstructionsCell`, `GroundTruthCell`, `DetailsCell`, `NotesCell` | `Study.ShowsSideColumns` | Cells 4 to 7 hosting `ReconstructionsPanel`, `GroundTruthPanel` (`Study.GroundTruth`), `DetailsPanel`, and a notes box bound to `Study.Notes` |
| `OutlineMargin`, `Outline` | `Study.OpenSetupSectionCommand`, `Study.ShowSidePanelTabCommand` ("1", "2", "3"), `Click` = `OnOutlineClick` with `Tag` = cell name | Table of contents |

### NotebookWorkspaceView.axaml.cs

`Views/Simulation/Workspaces/NotebookWorkspaceView.axaml.cs` · 125 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `NotebookWorkspaceView` (class) | - | - | Presentation-only code-behind: scrolls to cells and sizes the image cell |
| `ImageMinHeightKey` (const "ListHeightMd") | - | - | Theme token for the image's least height |
| `NotebookWorkspaceView()` | - | - | Loads the XAML; reads the min-height token; re-sizes the image when the document's `Viewport` or the Result cell's size changes; swallows `RequestBringIntoView` from the viewer slot so the viewer's set-up does not jump the page; forwards the viewer toolbar's `PaneFocusRequested` to `DicomViewerView.FocusActivePane()` |
| `NotebookWorkspaceView.Target` (internal) | `name` (string) | `Control?` | First control in the visual tree whose `Name` equals `name` (walks all visual descendants) |
| `NotebookWorkspaceView.TargetOfSection` (internal static) | `section` (string) - Set-up section name from a recipe part | string - control name | Maps Phantom to "PhantomCell", Unit or Technique to "TechniqueSentence", Physics to "PhysicsSentence", Reconstruction to "ReconstructionSentenceBlock", anything else to "AcquisitionCell" |
| `NotebookWorkspaceView.TargetOfPanel` (internal static) | `panel` (int) - side-panel tab index | string - control name | 1 to "ReconstructionsCell", 2 to "GroundTruthCell", 3 to "DetailsCell", otherwise "AcquisitionCell" |
| `NotebookWorkspaceView.OnAttachedToVisualTree` | `e` | void | Starts watching the study view model |
| `NotebookWorkspaceView.OnDetachedFromVisualTree` | `e` | void | Stops watching (so a switched-away view is not kept alive by the study) |
| `NotebookWorkspaceView.OnDataContextChanged` | `e` | void | Re-targets the watch (only while attached) |
| `NotebookWorkspaceView.Watch` | `study` (StudyScreenViewModel?) | void | Moves the `PropertyChanged` subscription from the old study to the new one |
| `NotebookWorkspaceView.OnStudyPropertyChanged` | `sender`, `e` | void | `RequestedSetupSection` (non-null) scrolls to the section's cell or sentence; `SelectedSidePanelTab` scrolls to that panel's cell |
| `NotebookWorkspaceView.OnOutlineClick` | `sender` (object?), `e` (`RoutedEventArgs`) | void | Scrolls to the cell named by the clicked button's `Tag` |
| `NotebookWorkspaceView.ScrollTo` | `name` (string) | void | Posts `ShowTarget` at Background priority (after layout) |
| `NotebookWorkspaceView.ShowTarget` (internal) | `name` (string) | bool - true when found | Finds the control by name and calls `BringIntoView` |
| `NotebookWorkspaceView.SizeImage` | - | void | Sets the image area's height to the document viewport height minus the rest of the Result cell, never below the token minimum; skipped when the viewport is empty; only changes the height if it differs by more than 1 |

### PipelineInspector.axaml

`Views/Simulation/Workspaces/PipelineInspector.axaml` · 161 lines

The Pipeline canvas's node inspector (data context `PipelineWorkspaceViewModel`). A panel with a header (node kind, title, status badge, tip; width `InspectorWidth`) and a vertically scrolling body whose width the code-behind sets. The body shows, for the selected node: a lock note (when set-up is locked and the node has settings) with Duplicate to Change..., a "no set-up" text, the node's stage preview image, the node's part of Set-up (Placement for the phantom node; Technique and Geometry; the `PipelineSetupParts` physics switches by stage; Detector; Default reconstruction), a Reconstruct part (Reconstruct..., Reconstructions tab, unavailable reason) and an Image part (window presets, Ground Truth, Details, Export DICOM..., Open in DICOM Viewer). Which parts show is decided by the view model's `Shows*Part` flags.

| Region / control | Bound to | Purpose |
|---|---|---|
| Header (`InspectorTitle`, `InspectorStatus`) | `SelectedNode.KindText`, `Title`, `Status` (IsNeutral, IsInfo, IsPass, IsWarning, IsFail, Icon, Label), `Tip` | Identify the node |
| `InspectorScroll`, `InspectorBody` | - | Scroll area and body (width set in code) |
| `InspectorLockNote` (`SetupLockNote`, in a Panel) | `Study`; the Panel: `Study.IsSetupLocked` and `SelectedNode.HasSettings` | Lock note |
| `InspectorPreview` | `SelectedNode.HasPreview`, `Preview`, `Title` | Stage preview |
| `SetupParts` | `Study.HasSetup` | Container of the set-up parts |
| `PhantomPart` (`PlacementSection`) | `ShowsPhantomPart`, `Study.Setup` | Placement |
| `TechniquePart` (`TechniqueSection`, `GeometrySection`) | `ShowsTechniquePart`, `Study.Setup` | Technique and geometry |
| `PhysicsParts` (`PipelineSetupParts`) | (inherited) | Physics switches and estimate |
| `DetectorPart` (`DetectorSection`) | `ShowsDetectorPart` | Detector |
| `ReconstructionPart` (`ReconstructionSection`) | `ShowsReconstructPart` | Default reconstruction |
| `ReconstructPart`, `InspectorReconstruct`, `InspectorReconstructions` | `Study.ReconstructCommand`, `Study.ShowSidePanelTabCommand` ("1"), `ReconstructUnavailableReason` | Reconstruct actions |
| `ImagePart`, `InspectorWindowPresets` | `ShowsImagePart`, `Study.WindowPresets`, `Study.ApplyWindowPresetCommand` | Window presets |
| `InspectorGroundTruth`, `InspectorDetails`, `InspectorExport`, `InspectorOpenInViewer` | `Study.ShowSidePanelTabCommand` ("2", "3"), `ExportDicomCommand`, `OpenInDicomViewerCommand` | Check and send |

### PipelineInspector.axaml.cs

`Views/Simulation/Workspaces/PipelineInspector.axaml.cs` · 40 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PipelineInspector` (class) | - | - | Inspector code-behind (arrangement only) |
| `ContentWidthKey` (const "InspectorWidth"), `SectionInsetKey` (const "InsetRowPadding") | - | - | Theme resource keys |
| `PipelineInspector()` | - | - | Loads the XAML; reads the two theme tokens from the application and sets `InspectorBody.Width` to the inspector width plus the section inset's left and right, so a section's content is exactly `InspectorWidth` wide; leaves the width unset if the width token is missing or not a double |
| `PipelineInspector.FocusFirst` (internal) | - | bool - true when a control took focus | Scrolls to the top, finds the first visible, enabled, focusable `InputElement` in the body and focuses it with `NavigationMethod.Tab` |

### PipelineSetupParts.axaml

`Views/Simulation/Workspaces/PipelineSetupParts.axaml` · 83 lines

The Pipeline inspector's Physics switches split by the stage they act on, plus the estimate (data context `PipelineWorkspaceViewModel`; each block re-targets its data context to `Study.Setup`). Primary part: Quality (Preview/Realistic) and bone beam-hardening correction. Scatter part: scatter model, scatter correction, anti-scatter grid. Noise part: noise switch with a pointer to the Detector node. Each block has the locked dashed look and uses `IsHitTestVisible` bound to `IsEditable`. The estimate (time, raw data, compute, dose) shows with the Technique node.

| Region / control | Bound to | Purpose |
|---|---|---|
| `PrimaryPart` | `ShowsPrimaryPart`, `Study.Setup` | Quality and bone correction |
| `PipelinePreviewQuality`, `PipelineRealisticQuality`, `PipelineBoneCorrection` | `IsPreviewQuality`, `IsRealisticQuality`, `BoneCorrection`, `IsEditable` | Controls of the primary part |
| `ScatterPart` | `ShowsScatterPart` | Scatter stage |
| `PipelineScatterBox`, `PipelineScatterCorrection`, `PipelineGrid` | `ScatterChoices`, `Scatter`, `ScatterCorrection`, `UsesScatter`, `AntiScatterGrid` | Controls of the scatter part |
| `NoisePart`, `PipelineNoise` | `ShowsNoisePart`, `Noise` | Noise stage |
| Physics hints | `StudySetupViewModel.QualityHint`, `ScatterHint`, `ScatterCorrectionHint`, `BoneCorrectionHint`, `NoiseHint`, `GridHint` (x:Static) | The Physics section's wording |
| `EstimatePart` (`SetupEstimateView`, in a Panel) | `Study`; the Panel: `ShowsTechniquePart` | Estimate |

### PipelineSetupParts.axaml.cs

`Views/Simulation/Workspaces/PipelineSetupParts.axaml.cs` · 9 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PipelineSetupParts` (class) | - | - | UserControl, presentation only |
| `PipelineSetupParts()` | - | - | Loads the XAML |

### PipelineWorkspaceView.axaml

`Views/Simulation/Workspaces/PipelineWorkspaceView.axaml` · 150 lines

The Pipeline canvas workspace (data context `PipelineWorkspaceViewModel`). Row 0 (hidden under Focus Image): a graph panel with a toolbar (Preview Image and Auto Preview in Draft, a hint, an Inspector toggle) and a `StageGraph` list of eight nodes laid out in one row (each node: chevron edge, kind, title, status badge, stage preview, key value and, for the Technique node in Draft, an mAs `NodeSlider` bound to the study's mAs field). Row 1: the canvas body with the study browser rail, the image column (hosted viewer toolbar, preview pane or `ViewerSlot`, `JobStrip`), a row splitter and a drawer of tabs (Reconstructions, Ground truth, Details), and on the right the inspector column (`PipelineInspector`) shown when the inspector is open and side columns are visible.

| Region / control | Bound to | Purpose |
|---|---|---|
| `GraphPanel` | `Study.ShowsSideColumns` | Graph and toolbar |
| `PipelinePreviewControls` (`SetupPreviewControls`, columns 0-1) | `Study` | Preview Image and Auto Preview |
| `InspectorToggle` | `IsInspectorOpen` (two-way) | Show or hide the inspector |
| `StageGraph` (`controls:StageGraph`) | `Nodes`, `SelectedNode` (two-way) | Stage graph; node template shows `PipelineNode` data (`HasIncomingEdge`, `KindText`, `Title`, `Status`, `HasPreview`, `Preview`, `KeyValue`, `HasMAsSlider`) |
| `MAsSlider` (`NodeSlider`) | `Study.Setup.MAs.Text`, `Study.IsDraftStudy`, `PipelineNode.SliderMinMAs/SliderMaxMAs/SliderStepMAs` | mAs on the node |
| `CanvasBody`, `BrowserColumn` | `Study.ShowsSideColumns` | Body and study browser |
| `ImageAndDrawer`, `ImageColumn` | - | Image above, drawer below (rows 2*, Auto, *) |
| `ViewerToolsRow`, `ViewerToolsBar`, `PreviewArea`, `ViewerSlot` | `Study.ShowsPreviewPane`, `Study.Viewer` | Viewer tools, preview, viewer host |
| `DrawerSplitter` | `Study.ShowsSideColumns` | Resize the drawer height |
| `Drawer`, `DrawerTabs` | `Study.ShowsSideColumns`, `DrawerTab` (two-way) | Drawer with `ReconstructionsPanel`, `GroundTruthPanel` (`Study.GroundTruth`), `DetailsPanel` |
| `InspectorColumn`, `Inspector` | `IsInspectorOpen` and `Study.ShowsSideColumns` (MultiBinding And) | The node inspector |

### PipelineWorkspaceView.axaml.cs

`Views/Simulation/Workspaces/PipelineWorkspaceView.axaml.cs` · 82 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PipelineWorkspaceView` (class) | - | - | Arrangement and wiring of the Pipeline canvas |
| `DrawerRowIndex` (internal const = 2) | - | - | Row of the drawer in `ImageAndDrawer` |
| `PipelineWorkspaceView()` | - | - | Loads the XAML; remembers the drawer row's initial height; re-sizes the drawer row when the drawer's `IsVisible` changes; shows the inspector when a node is activated; forwards the viewer toolbar's `PaneFocusRequested` to `DicomViewerView.FocusActivePane()` |
| `PipelineWorkspaceView.OnAttachedToVisualTree` | `e` | void | Activates the view model (follows the study) |
| `PipelineWorkspaceView.OnDetachedFromVisualTree` | `e` | void | Deactivates it |
| `PipelineWorkspaceView.OnDataContextChanged` | `e` | void | Re-targets the watched view model while attached |
| `PipelineWorkspaceView.Watch` | `vm` (PipelineWorkspaceViewModel?) | void | Calls `Deactivate()` on the previous view model and `Activate()` on the new one; no-op when the same |
| `PipelineWorkspaceView.ShowInspector` (internal) | - | void | Opens the inspector (`IsInspectorOpen = true`), leaves Focus Image, and posts `Inspector.FocusFirst()` at Background priority; does nothing without a view model |
| `PipelineWorkspaceView.SizeDrawerRow` | - | void | Drawer visible: restores the saved row height. Hidden: saves the current row height and sets the row to Auto so the image gets the room |

### RibbonWorkspaceView.axaml

`Views/Simulation/Workspaces/RibbonWorkspaceView.axaml` · 293 lines

The Ribbon console workspace (data context `RibbonWorkspaceViewModel`). Top: a ribbon `TabControl` with four tabs. Study (Rename, Duplicate; Ground Truth, Details; Export DICOM..., Open in DICOM Viewer), Acquire (Preview Image or the lock text; `SetupRibbonControls`; buttons that open Set-up sections Technique, Physics, Phantom), Reconstruct (Reconstruct..., Reconstructions tab, the unavailable reason, and flyouts that host the shared `MethodPicker` and `KernelPicker` for the default reconstruction), View (the shared `ViewerRibbonTabs`, window presets, Focus Image, the viewer's Measurements toggle, Ground Truth). Below: a body grid with the study browser, the centre (preview pane or `ViewerSlot`, and the `JobStrip`), a `GridSplitter` and a resizable side panel with tabs Set-up, Reconstructions, Ground truth, Details (selection bound two-way to `Study.SelectedSidePanelTab`).

| Region / control | Bound to | Purpose |
|---|---|---|
| `WorkspaceRibbon`, `RibbonTabs` | - | Ribbon tabs Study, Acquire, Reconstruct, View |
| `RibbonRename`, `RibbonDuplicate` | `Study.StartRenameCommand`, `Study.DuplicateCommand` | Study group |
| `RibbonGroundTruth`, `RibbonDetails`, `RibbonViewGroundTruth` | `Study.ShowSidePanelTabCommand` ("2", "3") | Check group |
| `RibbonExport`, `RibbonOpenInViewer` | `Study.ExportDicomCommand`, `Study.OpenInDicomViewerCommand` | Send group |
| `RibbonPreview` | `Study.PreviewImageCommand`, `Study.IsDraftStudy`, `Study.SetupLockText` | Preview Image or lock note |
| `RibbonSetupControls` | `Study.Setup`, `IsLoaded` | kV, mAs, preset, quality, scatter |
| `RibbonTechnique`, `RibbonPhysics`, `RibbonPhantom` | `Study.OpenSetupSectionCommand` ("Technique", "Physics", "Phantom") | Jump to a Set-up section |
| `RibbonReconstruct`, `RibbonReconstructions` | `Study.ReconstructCommand`, `Study.ShowSidePanelTabCommand` ("1"), `ReconstructUnavailableReason` | Reconstruct group |
| `RibbonMethod` flyout, `RibbonMethodPicker` | `Study.Setup.MethodText`, `Study.Setup.MethodPicker` | Method and strength |
| `RibbonKernel` flyout, `RibbonKernelPicker` | `Study.Setup.Kernel`, `HasKernelPicker`, `Study.Setup.KernelPicker` | Kernel |
| `ViewerTools` (`ViewerRibbonTabs`) | `Study.Viewer` | The viewer's own ribbon tabs |
| `RibbonWindowPresets` | `Study.WindowPresets`, `Study.ApplyWindowPresetCommand` | Window presets |
| `RibbonFocus`, `RibbonViewerPanel` | `Study.ToggleFocusImageCommand`, `Study.Viewer.IsSidePanelOpen` | Image group |
| `WorkspaceBody` | - | Four columns: browser, centre, splitter, side panel |
| `BrowserColumn`, `PreviewArea`, `ViewerSlot`, `SidePanelSplitter`, `SidePanelColumn` | `Study.ShowsSideColumns`, `Study.ShowsPreviewPane` | Layout parts hidden under Focus Image |
| `SidePanelTabs` | `Study.SelectedSidePanelTab` (two-way) | Side panel tabs hosting `SetupPanel`, `ReconstructionsPanel`, `GroundTruthPanel` (`Study.GroundTruth`), `DetailsPanel` |

### RibbonWorkspaceView.axaml.cs

`Views/Simulation/Workspaces/RibbonWorkspaceView.axaml.cs` · 53 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `RibbonWorkspaceView` (class) | - | - | Arrangement of the Ribbon workspace |
| `SidePanelWidthKey` (const "SidePanelWidth"), `SidePanelMinWidthKey` (const "DialogWidthSm") | - | - | Theme resource keys for the side panel's starting and minimum widths |
| `SidePanelColumnIndex` (internal const = 3) | - | - | Index of the side panel column in `WorkspaceBody` |
| `RibbonWorkspaceView()` | - | - | Loads the XAML; reads the two width tokens from the application's resources; re-sizes the side-panel column whenever `SidePanelColumn.IsVisible` changes; applies the initial sizing; forwards the viewer tabs' `PaneFocusRequested` to `DicomViewerView.FocusActivePane()` on the viewer in `ViewerSlot` |
| `RibbonWorkspaceView.SizeSidePanelColumn` | - | void | Visible: sets the column's minimum width and width to the stored width. Hidden: remembers the width if it is absolute (so a dragged width survives), then sets minimum 0 and Auto so the column gives its room back |

## Views/Simulation/Workspaces/Notebook

| File | Lines |
|---|---|
| [NotebookSetupCells.axaml](#notebooksetupcellsaxaml) | 216 |
| [NotebookSetupCells.axaml.cs](#notebooksetupcellsaxamlcs) | 9 |

### NotebookSetupCells.axaml

`Views/Simulation/Workspaces/Notebook/NotebookSetupCells.axaml` · 216 lines

The Notebook's sections 1 Phantom ("What we scan") and 2 Acquisition ("How we scan it"), data context `NotebookWorkspaceViewModel`. The study's Set-up is written as sentences in the reading font; each `{token}` is a `SentenceToken` with an editor (text box, combo, segmented switch or checkbox) bound to the same `StudySetupViewModel` as every other workspace (read-only outside Draft through `SentenceEditor.IsReadOnly`). Section 1: phantom and unit names (read from the study's recipe parts 0 and 1), position, x, y, z offsets and rotation. Section 2: Preview Image and Auto Preview (Draft), the lock note with Duplicate to Change..., the technique sentence (preset, kV, mAs, rotation, bowtie), the geometry sentence (rows, width, slices, thickness, spacing, centre, field of view) with collimation and slice range hints, the reconstruction sentence (kernel as a typed name, method) with a "Reconstruction Settings" toggle that opens a tray holding the shared `MethodPicker` and `KernelPicker`, the physics sentence with a "Physics Notes" toggle that opens a tray holding `PhysicsSection`, the detector sentence (electronic noise), a problem text and the estimate line.

| Region / control | Bound to | Purpose |
|---|---|---|
| `UserControl.Styles` | `FontFamilyReading`, `FontSizeBodyLarge`, `CellMinWidth` | Reading font for sentences, minimum token width |
| `PhantomCell`, `PhantomSentence` | `Study.Setup` (`IsLocked`, `IsLoaded`, `IsHeadFirst`, `IsFeetFirst`, `OffsetX/Y/Z`, `Rotation`), `Study.RecipeParts[0]`, `[1]` | Phantom, unit, position and placement sentence |
| `AcquisitionCell` | - | Container for section 2 |
| `NotebookPreviewControls` (`SetupPreviewControls`) | `Study` | Preview Image and Auto Preview |
| `NotebookLockNote` (`SetupLockNote`) | `Study` | Lock note |
| `Sentences` | `Study.Setup`, `IsLoaded` | Sentences block |
| `TechniqueSentence` | `SelectedPreset`, `PresetChoices`, `Kv`, `MAs`, `RotationTime`, `Bowtie`, `Bowties` | Technique sentence |
| `GeometrySentence` | `Rows`, `RowWidth`, `SliceCount`, `SliceThickness`, `SliceSpacing`, `SliceCentre`, `FieldOfView`, `CollimationText`, `SliceRangeText` | Geometry sentence |
| `ReconstructionSentenceBlock`, `ReconstructionSentence`, `KernelToken`, `KernelTokenBox` | `KernelPicker.NameText`, `NameError`, `DecodeLine1`, `HasKernelPicker`, `MethodText`, `ProtocolMethodText` | Reconstruction sentence |
| `KernelTrayButton`, `KernelTray`, `TrayMethodPicker`, `TrayKernelPicker` | `NotebookWorkspaceViewModel.IsKernelTrayOpen` (via `$parent[UserControl]`), `MethodPicker`, `KernelPicker` | Edit tray |
| `PhysicsSentence` | `IsPreviewQuality`, `IsRealisticQuality`, `Scatter`, `ScatterCorrection`, `UsesScatter`, `BoneCorrection`, `Noise`, `AntiScatterGrid` | Physics sentence |
| `PhysicsTrayButton`, `PhysicsTray` | `NotebookWorkspaceViewModel.IsPhysicsTrayOpen` | Tray with `PhysicsSection` |
| `DetectorSentence` | `ElectronicNoise`, `DetectorText` | Detector sentence |
| Problem text | `Problem` | Set-up problem |
| `NotebookEstimate` | `Study.EstimateTimeText`, `EstimateRawText`, `EstimateComputeText`, `CtdiText`, `Study.HasSetup`; hint `StudyScreenViewModel.EstimateHint` | Estimate line |

### NotebookSetupCells.axaml.cs

`Views/Simulation/Workspaces/Notebook/NotebookSetupCells.axaml.cs` · 9 lines

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `NotebookSetupCells` (class) | - | - | UserControl, arrangement only |
| `NotebookSetupCells()` | - | - | Loads the XAML |

## Views (Sim Med console)

The Sim Med console (D151, layout: `docs/design/sim-med/console-final-shortlist.html` option 5). Each `.axaml.cs` only calls `InitializeComponent`, except `SimMedView.axaml.cs`. Overview per file.

| File | What it shows |
|---|---|
| SimMedView.axaml | The page: header (workspace segments Prepare, Run, Treat, Assess, Plan; Resus bay button; the order bar, Enter runs it; the voice-order microphone (D158); rhythm badge; Cycle NIBP; Show Monitor), the phase bar, the ABCDE rail beside the workspace, the Resus bay sheet over it, and the score strip. Phase bar, rail and score strip collapse. A Pop out menu puts Run, Treat, Assess, Plan, the rail, the bay or the score in a window of its own (the count of windows beside it); a workspace that is out shows "Show its window" and "Bring back" in its place. |
| SimMedView.axaml.cs | Opens and closes `PatientMonitorWindow`, runs the console's clock (`Tick`), and opens, places, remembers and closes the pop-out panel windows (D153): the panels that were out when the page closed come back with it. |
| SimMed/SimMedDevicesView.axaml | Prepare › Devices: the IV rig and blood rig cards (address, Connect, Disconnect, status; D156), the bedside remote card (Start, Stop, New code, address and pairing code; D157), the voice orders card (download the model, progress, status; D158) and the safety note. |
| SimMed/SimMedPanelWindow.axaml | A pop-out panel in its own window (D153): the panel's view (`ContentFor`) on the page's view model, scaled like the main window, full screen with F11; `ChooseScreen` picks its screen and `Show` places it. |
| SimMed/SimMedScoreStrip.axaml | The score strip (the conductor's score drawn thin, the next scheduled step, collapse), at the foot of the console or in a window. |
| SimMed/SimMedPhaseBar.axaml | Scenario name, phase, what comes next and the expected actions as chips. |
| SimMed/SimMedRail.axaml | ABCDE findings with an Assessed button each, and a quick team decision. |
| SimMed/SimMedRunView.axaml | Monitor values now, the vitals with presets and transition, rhythm (and lead V1), a quick dose and the common interventions. |
| SimMed/SimMedDrugCart.axaml | The drug cart: numbered drawers by effect (one open at a time, the whole front is the button), the chosen drug, dose and Push bolus, the dose sum. Used by Treat and by the Resus bay's crash cart. |
| SimMed/SimMedTreatView.axaml | Drug cart (`SimMedDrugCart`) with the dose sum, pumps, interventions by letter, bleeding and valves (bleed controls, new bleed, blood loss), imaging. |
| SimMed/SimMedAssessView.axaml | ABCDE findings in full, team decisions, complications, the patient form and the comorbidity library. |
| SimMed/SimMedPlanView.axaml | Timeline (trend), conductor's score with next steps, review (expected actions, team events; for a saved run a header with its title, Debrief PDF, Events and trend CSV, Back to the live run, and its team label and notes), and Runs (this run: Save run, New run, team, trainees, notes; the saved runs, with Review, and Delete for their owner or an administrator). |
| SimMed/SimMedPrepareView.axaml | The scenario list (built-in and saved, with who made each; New, Edit, Copy, Delete, Export, Import; My drugs and comorbidities) and, on the right, the chosen scenario's phases with Start scenario, the scenario editor with Cancel and Save scenario, or the library (full width). |
| SimMed/SimMedScenarioEditorView.axaml | The scenario editor (x:DataType `ScenarioEditor`): name and brief; the patient (an invented person) and comorbidity chips; resting vitals with Suggest from comorbidities; phases as cards (name, Up, Down, Remove; on-entry vitals, rhythm, complications, bleeds; Moves on triggers; Expected of the team; add buttons). |
| SimMed/SimMedLibraryView.axaml | Prepare › My drugs and comorbidities: the saved entries (Open, Delete for the owner or an administrator; others' open as copies), the drug editor and the comorbidity editor. |
| SimMed/SimMedBaySheet.axaml | The Resus bay: a floor plan of the bay; each item (bed, monitor, IV pole, crash cart, airway trolley, warmer, blood valves, To CT) opens its controls beside it. |
