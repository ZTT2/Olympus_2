# Olympus Architecture

How Olympus (`Olympus_2`) is put together and why. This file records **structure, rules and
decisions**; [CODEBASE.md](CODEBASE.md) is the class-by-class reference and
[glossary.md](glossary.md) defines every term used here.

Analysed from the source on 7 November 2026 (Avalonia 12, .NET 10, 528 tests); module table checked against the code on 10 November 2026 (through test suites Stages A to D). Checked against the whole source again on 20 November 2026 (commit `0d8c37f`, version 2.9.3): §2, §2.2, §3, §9 and §12 updated, and the file and function reference (§14) added.

**Keeping this file true**

- Read it before any decision about where code goes, how layers talk, how data is stored or how a
  cross-cutting concern (access, audit, transactions, errors) is handled.
- Follow it. If a task can't be done well within it, change the architecture deliberately: say so in
  the plan, update this file in the same change, and add a row to the [decision record](#11-decision-record).
- When you fix an item in [Known deviations and debt](#12-known-deviations-and-debt), remove it here.

---

## Contents

1. [System context](#1-system-context)
2. [Architectural style and layers](#2-architectural-style-and-layers)
3. [Feature modules](#3-feature-modules)
4. [Composition, start-up and navigation](#4-composition-start-up-and-navigation)
5. [Data architecture](#5-data-architecture)
6. [Cross-cutting concerns](#6-cross-cutting-concerns)
7. [Test session lifecycle](#7-test-session-lifecycle)
8. [Presentation](#8-presentation)
9. [Test architecture](#9-test-architecture)
10. [Build, platforms and deployment](#10-build-platforms-and-deployment)
11. [Decision record](#11-decision-record)
12. [Known deviations and debt](#12-known-deviations-and-debt)
13. [Where new code goes](#13-where-new-code-goes)
14. [File and function reference](#14-file-and-function-reference)

---

## 1. System context

Olympus is a **single-process desktop application** for a medical physics practice. There is no
server: each installation keeps its own SQLite database and files in the per-user data folder.

```mermaid
flowchart LR
    P[Physicist / Administrator] --> APP
    C[Client account] --> APP
    subgraph APP [Olympus desktop app · .NET 10 · Avalonia 12]
        UI[Views + ViewModels] --> CORE[Models / managers + Services]
    end
    CORE --> DB[(SQLite database<br/>Olympus2_Test.db)]
    CORE --> FILES[(Data folder<br/>Assets · TestProtocols · Backups · Logs · JSON settings)]
    CORE --> PDF[PDF / PNG / CSV exports<br/>chosen by the user]
    METER[Meter software CSV] --> CORE
```

| Property | Consequence |
|---|---|
| Single user at a time per installation | No concurrency control beyond SQLite's own locking (WAL + busy timeout). |
| Local data only | Backups, integrity checks and restore are the app's job (§6.6). Moving the database to a shared drive is possible but not designed for. |
| Clinical/regulated records | Audit trail, signed and locked test sessions, snapshots of limits and calibration (§5.4, §6.2, §7). |
| Patient data only in dose reports | MRNs and names never leave the `DoseReports` table (not in the audit trail or logs). DICOM files read to import values are never stored; image series are stored only anonymised, and blacked out where burned-in text is possible (D28). The only private elements a saved series keeps are Siemens' reconstruction method and strength with their private creator (D102); they hold no patient data. |
| Three platforms | Windows is primary; macOS and Ubuntu supported (CROSS_PLATFORM.md). Paths are portable (§5.5). |

---

## 2. Architectural style and layers

A **layered MVVM monolith** in one desktop project (`Olympus_2.csproj`), with four more projects in `Olympus_2.sln`: its test project (`Olympus_2.Tests`), the sync service (`Olympus.SyncService`) and its tests (`Olympus.SyncService.Tests`), and the shared `Olympus.Sync.Contracts` library (D41, D43). The layers below describe the desktop project.

Since D87 and D108 the solution also holds the simulation libraries: `Olympus.Simulation` (pure physics, geometry, phantoms and CPU operators; no Avalonia, SQLite or fo-dicom), `Olympus.Simulation.Gpu` (the WebGPU twins of the CPU operators), their tests (`Olympus.Simulation.Tests`) and three generator tools under `tools/` (`XsecGen`, `FormFactorGen`, `IrStrengthCal`). The desktop project references `Olympus.Sync.Contracts`, `Olympus.Simulation` and `Olympus.Simulation.Gpu`; `Olympus.Simulation.Gpu` references `Olympus.Simulation`; neither simulation library references the desktop project.

```mermaid
flowchart TB
    Views["Views (Views/, Controls/)<br/>XAML + code-behind"] --> VM["ViewModels (ViewModels/, Factories/)"]
    VM --> M["Models / managers (Models/)"]
    VM --> S["Services (Services/)"]
    S --> M
    M --> D["Data (Data/)"]
    S --> D
    D --> SQL[(SQLite)]
```

### 2.1 Layer responsibilities and rules

| Layer | Owns | May depend on | Must not |
|---|---|---|---|
| **Views** (`Views/`, `Controls/`) | Layout, styles, control-specific behaviour (scrolling, canvas input, document rendering). | ViewModels (via compiled bindings), Avalonia, ShadUI. | Read or write data; hold business rules. |
| **ViewModels** (`ViewModels/`) | Page and dialog state, commands, validation messages, toasts, opening dialogs, charts. | Models, Services, Data (`GlobalConfig`, lookup tables), ShadUI, LiveCharts. Views only to register dialogs (ShadUI needs the view type). | Write SQL (use a manager); bypass a manager's guard. |
| **Models / managers** (`Models/`) | Domain types, rules, all SQL, transactions, access guard (`EnsureCanEdit`), audit entries. | Data, other Models. | Depend on ViewModels or Views; show UI. |
| **Services** (`Services/`) | Cross-cutting and platform work: PDF/PNG/CSV export, images, files, logging, crash handling, backups, theme, scale, shielding constants, meter import. | Models, Data, Avalonia/QuestPDF/LiveCharts. | Hold page state. |
| **Data** (`Data/`) | `Db` helper, `DatabaseSchema` (creation/migration), `GlobalConfig` (paths, signed-in account), static lookup tables (modalities, NCRP tables, options). | SQLite; Models only so `DatabaseSchema` can call each manager's `CreateTables`. | Hold business rules. |

### 2.2 Measured dependencies (20 Nov 2026)

File and line counts of tracked `.cs`, `.axaml` and `.wgsl` files at commit `0d8c37f` (tests listed last); the "Uses" column is from `using` directives.

| From | Uses |
|---|---|
| Data (17 files, ~1.8 k lines) | Sqlite; Models (schema calls each module's `CreateTables`); Services (`LogService` in `DatabaseSchema`). |
| Models (168 files, ~36.5 k lines) | Data, Sqlite, Audit. Exceptions: `Floorplan`, `FloorplanItems`, `CalendarTask` use Avalonia/CommunityToolkit (observable geometry and bitmaps; 4 files in all); `GlobalSearch`, `TestSchedule` use `ExportService` (unit labels). |
| Services (107 files, ~20.6 k lines) | Data, Models, Avalonia, QuestPDF, LiveCharts, fo-dicom (only under `Services/Dicom/`), `Olympus.Simulation`. One file, `Services/PageCsvRows.cs`, uses `Olympus_2.ViewModels` (§12). |
| ViewModels (235 files, ~51.9 k lines) | Toolkit, Models, ShadUI, Services, Data. `Microsoft.Data.Sqlite` in 5 files, only to catch `SqliteException`; none opens a connection. Views in 36 files, for `Dialog.Register<View, ViewModel>()`. |
| Views (301 files, ~28.8 k lines) | ViewModels, Avalonia; Services in `MainWindow` and `DocumentViewerView` (scale, document rendering). |
| Controls (57 files, ~10.0 k lines) | Models (floorplan, imaging, formulas, report layout), Services (palette/rendering helpers). |
| Styles (2 files, ~2.6 k lines) | Theme tokens (`Theme.axaml`) and control classes (`Controls.axaml`). |
| `Olympus.Simulation` (154 files, ~22.0 k lines), `Olympus.Simulation.Gpu` (19 files, ~3.6 k lines incl. 5 WGSL shaders) | Simulation: the base class library only. Gpu: Simulation and WebGPUSharp. |
| `Olympus.Sync.Contracts` (3 files), `Olympus.SyncService` (17 files, ~1.1 k lines) | Contracts: no Avalonia, no database package, referenced by the app and the service. Service: Contracts and `Microsoft.Data.Sqlite`; the app does not reference it (D43). |
| `tools/` (9 files, ~1.0 k lines) | `XsecGen` and `IrStrengthCal` are also referenced by `Olympus.Simulation.Tests`. |
| Tests | `Olympus_2.Tests` 495 files, ~107 k lines; `Olympus.Simulation.Tests` 118 files, ~15.3 k lines; `Olympus.SyncService.Tests` 6 files. |

Nothing in Models or Data depends on ViewModels or Views; in Services only `PageCsvRows.cs` does.

---

## 3. Feature modules

Vertical slices across the layers. Each module's manager owns its tables.

| Module | Models / managers | Tables | ViewModels | Services |
|---|---|---|---|---|
| Sites and units | `Sites`, `Units`, `EquipmentManager`, `SitePointsOfContact` | `Sites`, `Units`, `SiteContacts` | `EquipmentManagerViewModel`, `AddSite`/`EditSite`, `UnitEditor`, `SiteSummary`, site contacts | `ImageService`, `CsvWriter` |
| Attached reports | `UnitReport`, `UnitReportManager` (in `ClientAccess.cs`) | `UnitReports` | `UnitReportEditorViewModel`, `DocumentViewerViewModel` | `DocumentReaders`, `LauncherService` |
| Accounts and access | `User`, `UserManager`, `UserAuthentication`, `PasswordHasher`, `ClientAccess` | `Users`, `ClientSites` | `LoginViewModel`, `AdminViewModel` (accounts), `UserEditor`, `SetPassword`, `SettingsViewModel` | — |
| Resources | `ReferenceData` (`ReferenceModel`, `ModalityGroup`, schema; field lists in `ReferenceModelFields`, retired keys in `ReferenceModelRetiredKeys`), `ReferenceDataManager`, `ReferenceComponents` (component catalogues, fitted components), `CtProtocols`, `PerformanceAverages` | `ReferenceUnitModels`, `Resources`, `ReferenceComponents`, `UnitComponents` | `ResourceViewModel`, `ReferenceModelEditor`, `ResourceEditor`, `CtProtocolsViewModel`, `PerformanceAveragesViewModel` | `DocumentReaders` |
| Testing | `Models/Testing/*` (`TestProtocol`, `TestProtocolService`, `TestEvaluator`, `TestSession`, `TestManager`, `TestStatistics`, `TestSessionFactory`, `TestIssues`) | `TestSessions`, `TestResults`, `TestIssues` | `UnitTestingViewModel`, `TestSessionEditorViewModel`, `FollowUpViewModels`, sign dialog | `TestReportService`, `MeterImport` |
| Test suites | `Models/Testing/Suites/*` (`SuiteManager`, `ReleaseManager`, `SuiteSeeder`, `SuiteResolver`, `SuiteValidator`, `SuiteJson`, `ForEachExpander`, `ExportEnvelope`, `ReleaseBundle`, `TestLibrary`, `TestPatterns`), `Models/Testing/Suites/Formulas/*` (the one formula engine, D55), `Data/VersionedStore` | `TestSuites`, `TestSuiteVersions`, `Releases`, `ReleaseItems`, `UserReleasePins`, `UserReleaseNotices`, `TestLibrary`; columns `TestSessions.UnitAttributes` and the other stamp columns | `TestSuitesViewModel` + `Designer/*` (the test designer: `SuiteDraftViewModel`, `OutlineViewModel`, `TestEditorViewModel`, `ScopeViewModel`, `LibraryViewModel`, …), `ReleaseNotesViewModel`, `SuiteViewerViewModel` | `ContentImageStore` (step pictures); `FormulaTypesetter`; `Controls/FormulaEditor`, `MathBlock`, `MathRenderer` |
| Test report templates | `Models/Reporting/*` (`ReportLayout`, `LayoutJson`, `BlockCatalogue`, `TemplateValidator`, `ReportTemplateManager`, `TemplateExchange`, `TemplateDiff`, `LayoutEditor`, `BlockPresets`, `BlockSummaries`, `BlockTargets`, `ReportTokenNames`), `Data/VersionedStore` | `ReportTemplates`, `ReportTemplateVersions`; columns `ReleaseItems.TemplateVersionID`, `TestSessions.TemplateVersionID` | `ReportTemplatesViewModel` + `Reporting/*` (the report designer: `TemplateListViewModel`, `ReportDesignerViewModel`, `TemplateDraftViewModel`, `BlockPaletteViewModel`, `BlockPropertiesViewModel`, `ReportPreviewViewModel`, `PublishTemplateViewModel`), `ReleasesViewModel` (template column, release bundle panel) | `Services/Reporting/*` (`ReportRenderer`, `ReportContextBuilder`, `ReportTokens`, `PageMap`, `Blocks/`), `TestReportService` (the entry point), `ContentImageStore` (template pictures); `Controls/BlockCanvas` |
| Due dates and visits | `TestSchedule`, `SiteVisit`, `CalendarTask`, `CalendarTaskRepository` | `TestIntervals`, `CalendarTasks`, `CalendarTaskAttachments` | `DashboardViewModel`, `TaskEditorViewModel`, site visit dialog | `TestReportService` (combined PDF) |
| Boards | `Models/Boards/*` (`TaskBoard`, `TaskBoardColumn`, `TaskBoardManager`, `BoardRules`, `UnitPipeline`); the tasks themselves stay with `CalendarTaskRepository` (`.Boards.cs`: moves, scheduling, board and archive lists, links) | `TaskBoards`, `TaskBoardColumns`; columns `CalendarTasks.BoardID`, `ColumnID`, `CardOrder`, `IsScheduled`, `UnitID`, `SiteID`, `FollowUpID`, `AssignedUserName` | `ViewModels/Boards/*` (`BoardsViewModel`, `BoardViewModel`, `BoardEditorViewModel`, `UnitTasksViewModel`, `TaskCards`), `TaskEditorViewModel`, `DashboardViewModel.Boards.cs` | — |
| Test equipment | `TestInstrument`, `InstrumentManager` | `TestInstruments`, `TestSessionInstruments` | `TestEquipmentViewModels` | — |
| QC | `Models/Qc/QualityControl` | `QcChecks`, `QcRecords` | `QualityControlViewModels` | — |
| Dosimetry | `Models/Dosimetry/*` (`DoseCalculator`, `DoseWorksheet`, `DoseReports`) | `DoseReports`, `DoseReportUnits` | `DosimetryViewModels` | `DoseReportService` |
| Shielding | `ShieldingDesign`, `ShieldingManager`, `Floorplan`, `FloorplanItems`; `Models/Shielding/` (`ShieldingVerification`, `ShieldingVerificationManager`); `Data/Ncrp*` (incl. `NcrpCtData`), `Data/RadionuclideTable`, `ShieldingOptions` | `ShieldingDesigns`, `ShieldingBarriers`, `ShieldingVerifications`, `ShieldingVerificationBarriers`, `ShieldingVerificationPoints`, `ShieldingInspectionItems`, `ShieldingVoids`, `ShieldingVerificationPhotos` | `ShieldingViewModel`, `ShieldingDesignEditorViewModel`, `ShieldingVerificationStartViewModel`, `ShieldingVerificationEditorViewModel` (+ `ShieldingVerificationRows`, `ShieldingVerificationSections`) | `ShieldingConstants` (+ `ArcherCalculator`), `CtShieldingCalculator`, `NmShieldingCalculator`, `OutsideDesign`, `RadionuclideData`, `ShieldingVerificationCalculator`, `ShieldingVerificationSections`, `SurveyPlanner`, `VerificationPhotoStore`, `ShieldingReportService`, `ThicknessParser`, `ExportService` (PNG); `Controls/FloorplanCanvas` |
| Audit | `Models/Audit/AuditTrail` | `AuditLog` | `AdminViewModel` (Audit Trail) | — |
| Search | `GlobalSearch` | (reads others) | `HomeViewModel` | — |
| Operations | — | — | `AdminViewModel` (backups, intervals, demonstration data) | `BackupService`, `LogService`, `CrashHandler`, `DemoDataService` |
| Imaging (viewer and image series) | `Models/Imaging/*` (`ImageFrame`, `WindowLevel`, `ImageGeometry`, `RoiStatistics`, `LineProfile`, `Annotation`, `FrameCache`, `ImageSeries`, `SavedAnnotationMapper`, `ImageSeriesManager`) | `ImageSeries`, `ImageSeriesFiles`, `ImageSeriesTests`, `ImageAnnotations` | `DicomViewerViewModel`, `ViewerPaneViewModel`, `UnitImagesViewModel`, `SaveSeriesViewModel`, `BlackoutEditorViewModel`, `ImageSeriesDetailsViewModel`, `ImageSeriesLinkViewModel`, `KeyImageRow`; `DicomViewerWindow` | `Services/Dicom/*` (`DicomSetup`, `DicomFileReader`, `DicomTagMap`, `DicomSeriesLoader`, `DicomPixelLoader`, `DicomAnonymiser`, `DicomBlackout`), `ImageRenderer`, `SeriesSaver`, `SeriesZipExporter`, `ReportImages`, `SavedSliceMap`, `SyntheticDicom`, `AssetBackupService`; `Controls/DicomImageCanvas` |
| Appearance | — | — | `SettingsViewModel` | `ThemeService`, `UiScaleService`, `ChartStyle`, `ColorParser` |
| Simulation | `Models/Simulation/*` (`SimulationManager` and its `.Actions`/`.Jobs`/`.Reconstructions` parts, `PhantomManager`, `SimulatedUnitManager`, `UserSimulationSettingsManager`, `SimulationSchema`, `StudySettings`, `ReconstructionSettings`, `SimulatedUnitPhysics`, `IterativeMethods`, `DraftAutosave`); the physics itself in `Olympus.Simulation` and `Olympus.Simulation.Gpu` | `Phantoms`, `SimulatedUnits`, `UserSimulationSettings`, `SimulatedStudies`, `SimulationReconstructions` | `SimulationViewModel` + `ViewModels/Simulation/*` (Phantoms / Simulated Units / Studies tabs, `StudyScreenViewModel`, `NewStudyViewModel`, `ReconstructViewModel`, the four workspace arrangements in `Workspaces/`) | `Services/Simulation/*` (`SimulationJobs` and parts, `SimulationStore`, `DiskStageCache`, `SimulationRequestMapper`, `SimulationDose`, `SimulationEstimates`, `SimulationThumbnails`, `ExportSimulationStudy`, `ComputeSetup`, `SimulationStorageSettings`); the shared DICOM viewer panes |
| Sync (server side built; no client yet) | `Data/SyncStore` (the `Uid` and change columns on synced tables), `Olympus.Sync.Contracts` (catalogue, DTOs, `SyncOptions`) | sync columns on existing tables; the service's own master database | — | `Olympus.SyncService` (accounts, endpoints, row and file storage, `BackupJob`) |

---

## 4. Composition, start-up and navigation

### 4.1 Composition

* **Dependency injection is used only for page view models** (`App.axaml.cs`): `MainViewModel`,
  `HomeViewModel`, `ResourceViewModel` and `DialogManager` are singletons; every other page view model
  is transient (rebuilt on each navigation). The six `IDisposable` pages are created with `new` in the page
  factory, not resolved, so the container does not keep them; the shell disposes each when it leaves it. A `Func<ApplicationPageNames, PageViewModel>` wrapped by
  `PageFactory` creates pages.
* **Everything else is static or created with `new`.** Managers and services are static, stateless
  classes (`EquipmentManager`, `UserManager`, `TestManager`, `InstrumentManager`, `AuditTrail`,
  `BackupService` …), called by class name (`EquipmentManager.GetSites()`); since D82 the test suite and
  template managers (`SuiteManager`, `ReleaseManager`, `ReportTemplateManager`) and `ReleaseBundle` are too.
  They read the connection string and the signed-in account from `GlobalConfig`.
* **Child view models** (a unit tab, the shielding design editor's `MethodInputs` and `DrawingImport`) hold
  no reference to their parent: values and small delegates come in through the constructor, changes leave
  through an event or a return value (D52). Each has its own `Loading`.
* **Dialogs** are created by the page view model, registered with the page's ShadUI `DialogManager`
  (`Dialog.Register<XView, XViewModel>()`) and return results through a `Result` property and a
  success callback.

### 4.2 Start-up (`App.OnFrameworkInitializationCompleted`)

1. Build the DI container.
2. `Loader.RunHeavyInline` is set to true only without a desktop lifetime (the password check runs on the
   pool in the app, inline in tests). Desktop only: `LogService.Start()`, `CrashHandler.Install()`.
3. `GlobalConfig.EnsureFolders()`. Then the suite seed check: `SuiteSeeder.PrepareStartup` looks for a
   pending seed and, if there is one, takes a before-upgrade backup first (desktop only, D35); a failed backup
   postpones the seed. `DatabaseSchema.EnsureCreated()` (suites on by default from Step 5) → tables, migrations,
   WAL, default administrator, calendar tables, `SyncStore.EnsureSchema`, the hot-path indexes and, last, the
   suite tables, the `TestSessions` stamp columns and the seed (`SuiteSeeder.Run`), then the built-in reference models
   (`ReferenceModelSeeder.Run`, D118). Failures are logged and the
   app still opens, so a backup can be restored; a failed seed rolls back and is retried at the next start.
4. Desktop only: `StartupTasks.RunOnExit` (the exit backup, then the asset backup as a system task) is hooked to the exit event.
5. `TestProtocolService.EnsureFiles()` writes missing or outdated protocol JSON.
6. `ThemeService.Apply`, then the `MainWindow` with `MainViewModel`.
7. Desktop only: `StartupTasks.RunDeferred` is posted at background priority and runs on the thread pool
   after the window is up: integrity check, scheduled backup, then the asset backup (§6.6, D51).

`LogService.Time` scopes write `Start-up: schema`, `Start-up: test protocols`, `Start-up: theme` and
`Start-up: window` lines (and `Start-up: integrity check`, `Start-up: scheduled backup`); `HomeViewModel`
writes an `Open page <page>` line for each page it opens (§6.5).

### 4.3 Navigation

`MainViewModel.CurrentPage` is the login page or `HomeViewModel`; `HomeViewModel.CurrentView` is the
page inside the sidebar layout, chosen by `GoTo…` commands through `PageFactory`. The sidebar is flat: every page
the account may open is always listed under a section label (Physics testing, Radiation safety, Physics tools,
Client applications; Dashboard above them); the highlight follows `CurrentRoute`. `ViewLocator` maps
`XViewModel` → `XView` by name. Physicists and administrators start on the Dashboard, client
accounts on the Client Report Viewer. The Client Report Viewer *inherits*
`EquipmentManagerViewModel` and switches it to read-only, so both share one implementation.

---

## 5. Data architecture

### 5.1 Storage

| Store | Location | Contents |
|---|---|---|
| SQLite database | data folder: `Olympus2_Test.db` (one file; the name is historical and kept so existing data is found; `GlobalConfig.currentDBPath`) | All records. |
| Asset folder | `Assets/` (Sites, Units, Personnel, Shielding, Resources, Reports, Images, Practice, `TestSuites/images`, `ReportTemplates/images`) | Photos, attached reports, resource library, floorplan images; anonymised image series in `Images/<unit id>/<series uid>/` (files never change after saving; a save in progress lives in `Images/.staging/` until it is registered, D28). |
| Test suites | tables `TestSuites`, `TestSuiteVersions`, `Releases`, `ReleaseItems`, `UserReleasePins`, `UserReleaseNotices`, `TestLibrary` | The tests each modality runs, as versioned JSON snapshots (D31, D33); the release each user last saw notes for (D60); single tests kept apart from any suite. |
| Test report templates | tables `ReportTemplates`, `ReportTemplateVersions`; columns `ReleaseItems.TemplateVersionID`, `TestSessions.TemplateVersionID` | The layout of each test report, as versioned JSON in the same draft / published / retired lifecycle as suites (D62); Standard version 1 is seeded (D63); pictures are files (§5.5). |
| Exchange files | `*.olympus-suite.json` / `.zip`, `*.olympus-template.json` / `.zip`, `*.olympus-release.zip` | One suite version, one template version, or a release bundle, saved and opened by an administrator; never stored in the data folder (D66). |
| Test protocols (legacy) | `TestProtocols/*.json` | Embedded defaults copied to the data folder; read only by the suite seed and as the fallback (D35). |
| Settings JSON | `display-settings.json`, `backup-settings.json`, `shielding-constants.json`, `radionuclide-data.json` | Per-installation settings and reference-data overrides. |
| Simulation | tables `Phantoms`, `SimulatedUnits`, `UserSimulationSettings`, `SimulatedStudies`, `SimulationReconstructions`; folders `SimulationCache/` (beside `Assets`, never backed up; `.staging/` swept at start-up) and `Assets/Simulation/Studies/<reconstruction Uid>/` | Saved synthetic phantoms and simulated units, per-account settings, simulated studies (local only) with their raw data and reconstructions (D90); `phantom-materials.json` overrides cited material values (D19). |
| Backups / logs | `Backups/`, `Logs/` | §6.6. |

The data folder is per platform (`%APPDATA%\Olympus\Olympus2` etc.) and can be redirected with
`OLYMPUS_DATA_DIR` (used by the tests).

### 5.2 Access pattern

* **Hand-written SQL, no ORM.** Every statement goes through `Data/Db.cs`: `Open()` (applies
  `busy_timeout` 5 s), `Execute` / `Query<T>` / `ScalarLong` with `("$name", value)` parameters and
  transaction overloads, null-safe reader extensions. Every connection comes from `Db.Open()`; the only
  other `new SqliteConnection(` is in `BackupService` (other database files) and `SuiteSeeder`
  (`DebtRatchetTests` enforces it). `Db.CountRows(table)` counts a table (the name is checked against the
  database's own table list); `Db.TryCountRows` returns false instead of throwing, for a screen that shows a count.
  Three managers (`ReferenceDataManager`, `ShieldingManager`, `UserManager`) have a private method named `Db`
  and call `Olympus_2.Data.Db.Open()` in full.
* **Managers own their SQL and tables.** A manager's public methods are the only way to read or write
  its tables. Multi-row changes run in one transaction that also writes the audit entries.
* **Value conventions:** dates as ISO-8601 text (stored days through `IsoDate.ToIsoDay` / `ParseIsoDay`); booleans as 0/1; free-form structures as JSON text
  (`ReferenceUnitModels.Data`, `ShieldingDesigns.FloorplanData`, `TestResults.InputData`,
  `DoseReports.InputsJson`/`ResultsJson`).

### 5.3 Schema ownership and migration

* `DatabaseSchema.EnsureCreated()` runs at every start-up: creates core tables (`Sites`, `Units`,
  `Users`), then calls each module's `CreateTables`; then data migrations (link units to reference
  models, hash old passwords). After `SyncStore.EnsureSchema` it creates the two hot-path indexes
  (`HotPathIndexesSql`: a unit's reports and the calendar's start time). There is no schema version: the
  check that would skip `EnsureCreated` on an up-to-date database was measured (5–6 ms) and not built, and
  `PRAGMA user_version` belongs to the sync schema (D51).
* The suite tables, the `TestSessions` stamp columns and the seed are the **last** step of
  `EnsureCreated(bool includeSuites)` (`SuiteSeeder.Run`); `includeSuites` defaults to **true** from
  Step 5; the App start-up runs the pending check and the before-upgrade backup first (D35). `TestDatabase.Create()`
  seeds only with `includeSuites: true`. The report template tables (`ReportTemplateManager.CreateTables`) and the
  stamp columns (suite version, release, override layers, assignment source, report template, unit attributes and, from Stage D, `TemplateVersionID` on
  `TestSessions` and `ReleaseItems`) are created by `SuiteSeeder.CreateSuiteSchema`, so they exist only after that upgrade, and `TestManager`
  reads and writes the stamp columns only when they exist.
* **Migrations are additive and idempotent**: `CREATE TABLE IF NOT EXISTS`, and `Db.HasColumn` +
  `ALTER TABLE … ADD COLUMN` for new columns. Nothing is dropped or renamed. Each new table or column
  gets a migration test. An added column is declared exactly as in the table's `CREATE` (type, `NOT NULL`, default),
  so a migrated database has the same schema as a new one (`FixtureMigrationTests`); a value that depends on the row
  (as `QcChecks.WorkingDays`, D128) is set once, in the same transaction, only when the column is added.
* **`QcChecks.WorkingDays`** (D128): `INTEGER NOT NULL DEFAULT 127`, a seven-day bit mask, Monday 1, Tuesday 2,
  Wednesday 4, Thursday 8, Friday 16, Saturday 32, Sunday 64 (Monday to Friday 31, every day 127; `QcWorkingDays`).
  A daily check stores its working days (never 0: `QualityControl.Problem` refuses it); a weekly check stores 127.
* **No SQLite foreign keys.** Relationships (see the ER diagram in CODEBASE.md §3.3) are enforced in
  managers: `DeleteUnit` removes its attached reports, unsigned test sessions and results, follow-ups, QC
  checks and records, image series and shielding designs with their barriers and unsigned
  verifications, and drops it from dose reports; `DeleteSite`, `DeleteUnit` and `DeleteUser` each run in one
  transaction (files are deleted after the commit). A unit with signed test sessions or signed shielding
  verifications, a design with a signed verification, a site with units or dose reports, an account with
  calendar tasks that are not archived yet (D85), a reference model with linked units and a used instrument can't be deleted (D42).
* **Sync identifiers (D41).** `SyncStore.EnsureSchema` is the last step of `EnsureCreated` (and runs again
  when the suite tables are created). For each table that `Olympus.Sync.Contracts.SyncSchema` lists as a
  record (24 tables; `ImageSeries` and `ImageAnnotations` already had one) it adds the nullable column `Uid`,
  fills it (computed for seeded rows, random for the rest), creates `UX_<Table>_Uid` and the trigger
  `sync_uid_<Table>` that fills a `NULL` Uid after every insert; it also fills `AuditLog.EntityUid`. A database
  that has user data and `PRAGMA user_version` below 1 gets a manual-kind backup ("Olympus backup before sync
  upgrade …") first. Managers do not name `Uid`, except for seeded rows whose Uid is computed
  (`SyncUid.Deterministic`). Later stages replace the fill trigger with the change-tracking triggers.
* The default `Admin` is seeded only into an empty `Users` table of a database that has not joined a sync
  server; an `Admin` renamed on purpose is not recreated.
* SQLite runs in **WAL** mode. `EnsureCreated` does not check integrity: `CheckIntegrity()` (`PRAGMA quick_check`)
  runs after the window is shown (§6.6); a failure is logged, not fatal.

### 5.4 Snapshots instead of references

Records that must stay true after the source changes copy what they used:

* `TestResults` keep the test name, unit, decimals and limits used.
* `TestSessions` keep the protocol name and version.
* `TestSessionInstruments` keep the instrument's name, make/model, serial number and calibration due date.
* `ShieldingVerifications` keep the check source (nuclide, activity, reference date, calibration due) and the meter (name, serial, calibration due, maximum reading) as they were when used, and the design's floor plan they were surveyed on (`FloorplanSnapshot`, D127).
* `Units` keep make and model text even when linked to a reference model (renaming a reference model renames its units).

### 5.5 Files and portable paths

Files copied into the asset folder are stored **relative to it** (`GlobalConfig.ToStoredAssetPath` /
`ResolveAssetPath`), so a database moved between machines or operating systems still finds them.
Linked (not copied) resources keep absolute paths. Missing files are shown as missing, never crash.
Shielding verification photos live in `Assets/Shielding/Verifications/<verification id>/`; photos added before a
verification's first save are staged in `Verifications/_staging/<editor session>/` and moved in after the save; a photo that could not be moved stays staged (its file is kept) until a later save moves it
(`VerificationPhotoStore`, D27). File work happens after the database transaction commits and is logged, not thrown.

Walkthrough step pictures (test suites, Stage C) live in `Assets/TestSuites/images/`, through
`ContentImageStore` (one instance per folder). Test report template pictures live in `Assets/ReportTemplates/images/`
through a second instance, with the same naming and never-overwrite rules; they are not swept. A file is
named by content: the first 32 hex characters of the SHA-256 of its PNG bytes, `<hash>.png`. A file is never
overwritten or edited, so every published suite version keeps the pictures it names, and the same picture
is stored once. The stored value is the portable relative path. At start-up, after the schema step, files
that no suite version or test library entry names, and that are older than 30 days, are deleted (`Sweep`).

Exported suite versions, template versions and release bundles carry their pictures inside the file
(`ExportEnvelope`: base64 in the JSON, or a ZIP over 20 MB). An import stores the pictures through
`ContentImageStore` first and saves the draft that names them after, so a saved draft never names a file that
was not written (D66).

### 5.6 Configuration as data

* **Test suites** are data (D31): versioned JSON in the database, edited on the Test Suites page, resolved at run time by `SuiteResolver`. The legacy **test protocols** are JSON, embedded as resources and written to the data folder, now a seed source and fallback; a higher
  `version` in the shipped default backs up and replaces the local file; an invalid local file falls
  back to the default with a visible problem message.
* **Reference model fields** are defined in code (`ReferenceModelSchema`) and stored by key as JSON,
  so fields can change without a schema change. Lists are "; "-joined text and links store sync Uids; keys of
  earlier lists stay readable to formulas (D116). Component catalogues use the same field mechanism (D117).
* **Shielding constants** live in `shielding-constants.json` (template written when missing).
* **Radionuclide data** is built in (`Data/RadionuclideTable.cs`, every value cited) and can be
  overridden or extended per value in `radionuclide-data.json`; file values are marked user-entered
  wherever they are shown. A missing value is reported, never guessed (D19). The file is read tolerantly
  (A14-22, like `phantom-materials.json`): names ignore case, comments and trailing commas are allowed, a bad
  entry is reported and skipped, unknown members are reported. A file that cannot be parsed at all blocks
  every calculation that uses radionuclide data (NM shielding, NM design reports and saves, check-source
  verification and planning) until it is fixed or removed and reloaded (Settings › About › Reload, or a
  restart); demo data uses the built-in table explicitly. Its problems show on the NM screens and in Settings › About.
* **Themes** are JSON files in `Themes/`.
* The **practice brand** is in the database (table `PracticeBrand`), not a JSON setting, because it is shared,
  administrator-only, audited and must travel with backups. Its logo is `Assets/Practice/logo-<timestamp>.png`.
* **Test report layouts** are data (D62): versioned JSON (`ReportLayout`: page and style settings and blocks in header, body and footer regions) in `ReportTemplateVersions`, edited in the report designer on the Report Templates page, read and written only by `LayoutJson` (strict, with JSON paths), and drawn by `ReportRenderer`. The block types, their properties and where each may go are one catalogue (`BlockCatalogue`); the validator, palette, properties form, diff and file import all read it. The built-in Standard layout is an embedded resource (`ReportTemplates/standard.json`) seeded as published version 1.
* **Formulas** are text in the test definition (Typst subset, `{path}` references), parsed, validated, evaluated and typeset by pure code in `Models/Testing/Suites/Formulas/`, the one formula engine (D55); the guide is `docs/formula-language.md` (D46).

---

## 6. Cross-cutting concerns

### 6.1 Access control (three layers)

| Layer | Mechanism |
|---|---|
| Navigation | `HomeViewModel.CanOpenPhysicistApplications`, `CanOpenAdmin` hide pages by access level. |
| View model | `IsReadOnly`, `CanEdit`; client views list only `ClientAccess.VisibleSiteIds()`. |
| Model (final guard) | Write methods call `ClientAccess.EnsureCanEdit()`, which throws `UnauthorizedAccessException` for a client account. Account management calls `ClientAccess.EnsureAdministrator(message)` instead: adding, saving (`UserManager.SaveAccount`, the account editor) and deleting accounts, resetting passwords and assigning client sites are administrator-only; `UserManager.UpdateUser` lets anyone else change only their own profile (not its username or access level), and `ChangePassword` works only on your own account. Nobody signed in (start-up, tests, a forced password change before sign-in completes) is allowed. |

Rule: **every new write method in a manager calls `EnsureCanEdit()`** (or a stricter check:
`EnsureAdministrator` for accounts, the practice brand, test suites, releases, test report templates and the import and export of their files, the calendar's own admin rules, and, in the services, `BackupService.Restore`, `BackupService.RestoreAssets` and `DemoDataService.Add`/`Remove`). The guard runs before validation,
so a refused call never reveals anything about the data. `ClientReportViewerTests.Client_accounts_cannot_change_anything`
and `AccountsAndSettingsTests.Only_administrators_manage_accounts_and_others_edit_only_their_own_profile`
check every guarded manager; extend them when adding a write method. **Exception (D38):** `WindowPresetManager` does not call `EnsureCanEdit()`, so a client account saves and deletes its own custom window/level presets (`WindowLevelPresets`); every query is filtered by the signed-in account's id, so no account reaches another's rows. Test set-up that creates
accounts runs with nobody signed in.

Rules that were once checked only in the view model now sit in the data class or service, and the view model keeps its check for the message: `CalendarTaskRepository.Approve(taskId, actor)` throws for a client and for anyone who is not an administrator (like the board writes, the actor is the last argument and is stored as the approver); `BackupService.Restore`, `BackupService.RestoreAssets` and `DemoDataService.Add`/`Remove` call `EnsureAdministrator` once at the public entry (the Admin page opens only for administrators; `Restore`'s own call to its asset step skips the check). `EquipmentManager.EditUnit` and `EditSite` return `bool` like `AddUnit` and `AddSite` and refuse, in the same transaction, only a CHANGE to a serial number or site name another record uses (exact match, as the Add methods); records that already share one stay editable, and there is no unique index. `ClientWriteRefusalMoreTests` holds the client and physicist refusals of the service writes.

`ShieldingManager.RecalculateLeadEquivalents` (WP-01a, draft designs only, `EnsureCanEdit()` first) writes `RequiredLeadEquivalent` with its own UPDATE and one "Corrected" audit row per barrier, not through `UpdateDesign`.

An Approved shielding design is locked in the model (D127): `UpdateDesign` refuses it after `EnsureCanEdit()`, whoever asks; `NewRevision` needs `EnsureCanEdit()`; `ReturnToDraft` needs `EnsureCanEdit()` then `EnsureAdministrator` and a reason. The Shielding page shows Return to Draft… only to administrators (`CanReturnDesignToDraft`). `ClientWriteRefusalTests` and `ShieldingDesignLockTests` hold the refusals.

### 6.2 Audit trail

`AuditTrail.Record` / `RecordChanges` write to `AuditLog` **inside the caller's transaction**, so a
change and its audit entry commit together. Covered (the entity names passed to those calls on 9 Nov 2026):
`Site`, `SiteContact`, `Unit`, `User` (creation, update and deletion), `ReferenceModel`, `Resource`,
`ShieldingDesign`, `TestInstrument`, `CalendarTask`, `ServiceCall`, `TestSession` and `TestResult` (including signing,
amendments and the report delivery dates), `ShieldingVerification` (including signing and amendments), `QcCheck` and `QcRecord`,
`TestIssue` (follow-ups), `DoseReport` (without patient names or MRNs), `ImageSeries`, `PracticeBrand`,
`AssetBackup` (each backup run), `Backup` (each restore, action `Restored`, written into the restored database), `UnitReport` (added and deleted),
`TestInterval` (a modality's standard interval, keyed by the modality), and the suite entities `TestSuiteVersion`, `Release`, `PracticeDefaultRelease`
and `UserReleasePin`, and `ReportTemplateVersion` (publish, retire, import, and the correction of the built-in Standard version 1), and the simulation entities `Phantom`, `SimulatedUnit` and `SimulatedStudy` (create, Acquire, rename, delete; D90). A draft's edits and the
creation of a template are not audited. A `User` row also records each password reset or change (field `Password`, never the
password or its hash) and each change of a client's sites (field `ClientSites`, by name). Every column an audited update writes is
audited or listed with the reason it is not (`AuditCoverageTests`). A cascade delete (a unit, a design, a session) writes the same
Deleted row for each record it removes as deleting that record alone does (reports, service calls, designs, verifications,
sessions, follow-ups, QC checks, QC records and fitted components), in the same transaction, before the record goes (so the row keeps
its `EntityUid`); a cleared retest link gets an unlink row. A dose report save audits every changed field, inputs as
`Input <name>`; free-text notes only as "changed", never their text. Audit text names records by label (serial number, site name, title, user name),
never by local row ID: IDs differ between installations. The `EntityID` column still holds the row ID, so
a record's history can be found. A shielding design's barrier changes are recorded under the design, with the field
`Barrier <key> · <field>` (or `Barrier <key>` with "added"/"removed"), where the key is the barrier's floorplan wall id,
else `<name>#<n>` (its position among barriers with the same name); a floorplan change is one `Floorplan` row, never the plan data. A saved shielding verification records every changed header value by column name and every changed child value under the verification, with the field `Point <PointKey> · <field>`, `Void <VoidKey> · <field>`, `Item <BarrierKey>/<ItemCode> · <field>` or `Barrier <BarrierKey> · <field>` (or the part before ` · ` with "added"/"removed"); photos keep only their count row. An image series' key images are written only by `ImageSeriesManager.SetKeyImage`, which records each changed field under the series (`KeyImage`, `ShowInReport`, `KeyImageWindow`, `KeyImageLut`, `KeyImageGeometry`, each value prefixed "Slice n") and refuses any change on a signed test; there only `SetShowInReport` with an amendment reason changes a key image. The measurement autosave (`SaveAnnotations`) refuses key rows and leaves them in place, so a stale viewer copy cannot undo an amended Show in report (A04-23). New regulated data must be audited.

### 6.3 Transactions

Managers open one connection per call and use one transaction for any change that touches several
rows or tables (saving a test session replaces its results, updates the unit's status and writes audit
entries atomically). Services and view models never manage transactions. A save that spans several managers
is one public method of the owning manager that calls `internal` overloads taking the `SqliteTransaction`
(`UserManager.SaveAccount` → `ClientAccess.SetSites`, `ReleaseManager.SetPin`/`ClearPin`); a view model never chains
separate saves. A replace is one call too (`SuiteManager.CreateDraft` / `ReportTemplateManager.CreateDraft` with
`replaceExistingDraft`). Ids of inserted rows are written back to the caller's objects only after the commit
(`CalendarTaskRepository.SaveTask` for attachments) or reset on failure (a new task's or account's id).

### 6.4 Errors

* Managers throw (`ArgumentException`, `InvalidOperationException`, `UnauthorizedAccessException`,
  `SqliteException`).
* **View models have one error path (D49), in `ViewModels/ViewModelBase.cs`, `LoadState.cs` and `UserMessages.cs`.**
  A read goes through `Loading.Run(what, read, apply)` (`LoadState`): a failed load keeps what was shown,
  logs, and sets `Loading.Error`, which `LoadErrorBanner` (`Controls/`) shows with a Retry button. A list that
  belongs to a selection remembers the key it was loaded for, clears when the key changes and calls
  `Loading.Forget` when nothing is selected. A write goes through `Try` / `Attempt` (`TryAsync` /
  `AttemptAsync` for awaited work), which log and return the sentence to show (`Attempt`) or toast it (`Try`).
  `UserMessages.For` turns an exception into that sentence: the message of our own exceptions (access
  refused, an invalid value, a broken rule), "The database is busy…" when `DbErrors.IsBusy`, otherwise the
  caller's fallback. Toasts go through `NotifyUser` (a page overrides `Toasts`; a child view model overrides
  `NotifyUser` to hand its toasts to the page). A few `catch (Exception` remain where a command does its own
  recovery (§12).
* `CrashHandler` catches anything unhandled (UI thread, tasks, process), logs it, saves the open test
  session as a draft and shows a message; more than five UI errors in ten seconds lets the app close.

### 6.5 Logging

`LogService` writes daily files (`Logs/olympus-yyyy-MM-dd.log`, 14 days) and copies everything written
to the console; code logs with `LogService.Info/Warn/Error` (which write to the log file only, not the
console) and times a block with `using (LogService.Time("name"))`, which logs `name: N ms` (start-up steps and
each opened page). Three files still write to the console (`TestProtocolService`, `TestSession`,
`TestSessionEditorViewModel`, until the test suites work); `DebtRatchetTests` stops any other.
Desktop lifetime only.

### 6.6 Backups and integrity

`BackupService` uses SQLite online backup: automatic when due (after the window is shown, `StartupTasks.RunDeferred`,
D51) and on exit if the database changed, manual from Admin › Backups, pruned to a count (manual backups are kept).
`BackupService.Serialised` makes backups, restore, the integrity check and the exit backup take turns. Restore validates
the file (integrity check + core tables), takes a safety copy, upgrades the schema, clears a recorded integrity
problem and signs everyone out (`DatabaseRestored`).
The start-up integrity check (`DatabaseSchema.CheckIntegrity`, `PRAGMA quick_check`) also runs in `RunDeferred`;
its first finding is kept in `StartupTasks.IntegrityProblem` and shown as a warning on Admin › Backups. Each backup also writes `<backup> assets.zip` beside it with the asset folders in
`BackupService.IncludedAssetFolders` (shielding verification photos; staging folders excluded); pruning removes
it with its backup and restore extracts it into `Assets` (replacing same-named files, deleting nothing; D27).

The rest of the asset folder (photos, attached reports, image series) is covered by the **asset backup**
(`AssetBackupService`, D30): Admin › Backups › *Back up assets now*, or after each automatic backup when
ticked (at start-up that run is a system task: no account is signed in, so it skips the edit-access check). It copies new and changed files (size + modified time) into `<chosen folder>/Olympus Assets`
through `.partial` files, never deletes at the destination, skips `Images/.staging`, runs on the thread
pool with progress, is audited (entity `AssetBackup`) and logged, and records `LastAssetBackup` only when
every file was copied. After the exit backup it gets at most 60 s; the next run copies the rest.

### 6.7 Global state

* `GlobalConfig.currentUser` is the signed-in account and drives access everywhere.
* `GlobalConfig` paths, cached protocols (`TestProtocolService`), shielding constants and display
  settings are process-wide statics.
* Consequence: tests can't run in parallel (§9), and anything that changes these must restore them.

### 6.8 Threading

Page reads run **inline on the calling thread** by decision (D48): `LoadState.Run` and `Loader.Read` can move a
read to the thread pool (`Loader.RunInline = false`, and a superseded read is dropped), but the app leaves
them inline, because every page opened in 13–55 ms on 3,000 units and 30,000 test sessions. What leaves the UI
thread: the sign-in password check (`Loader.Heavy`; `UserAuthentication.CheckPassword` runs on the pool, then
`CompleteSignIn` on the UI thread, with `LoginViewModel.IsCheckingPassword` disabling the button meanwhile) and
the start-up work that grows with the database (D51, §6.6). Writes, `TestProtocolService` calls and anything that
creates Avalonia objects stay on the calling thread. `Task.Run` / `Dispatcher.UIThread` appear in about a dozen
other places (document rendering, deferred scrolling, crash handling). Avalonia objects (bitmaps, charts, floorplan
rendering) must be created on the UI thread; `ShieldingReportService.CreateData` renders the
floorplan there before PDF generation.

`ShieldingVerificationReportService.CreateData` follows the same pattern, preparing current floorplan markers,
photo bytes and letterhead before QuestPDF runs on the pool. Its plain report data contains saved verification
results and instrument snapshots; export never recalculates or writes the record. The current design floorplan
is explicitly identified because verifications do not store a historical drawing snapshot.

Shielding **View Report** actions prepare the same report data, generate and write a uniquely named temporary
PDF on the pool, and open the existing document viewer. That viewer optionally owns its temporary file and
deletes it only after releasing the renderer and finishing any pending load. Ordinary viewer source files and
the existing PDF save and editor actions retain their behavior.

The DICOM Viewer is the first feature built off the UI thread from the start: file scanning
(`DicomSeriesLoader.ScanAsync`), decoding (`FrameCache`, at most two loads at once), thumbnails and header
reads run on the thread pool; results are applied on the UI thread, and a superseded load is ignored
(`LatestOnly<T>`). Use the same pattern for other heavy reads.

Image series follow it: anonymising, black-out, writing and hashing (`SeriesSaver`), ZIP export, report
images (`ReportImages`) and the asset backup run on the thread pool with progress; the database rows are
written through `ImageSeriesManager` after the heavy part. Exceptions: Demonstration Data runs wholly on the
pool (as before), and the asset backup after the exit backup blocks closing on a pool task.

Simulation jobs (`Services/Simulation/SimulationJobs*.cs`) are app-scoped, because pages are disposed when they are
left: one acquisition at a time on the thread pool, previews beside it on the CPU (latest wins, paused while a CPU
acquisition runs). A job keeps the account and the simulation store of the moment it was queued and writes its rows
from the pool for that account (`SimulationManager` overloads taking `User? by`), stages its files and moves them into
place after the rows commit. Its events are raised on the job's thread (progress at most 10 Hz); the UI marshals them.
Sign-out and Exit ask before cancelling a queued or running acquisition; a restore (`BackupService.DatabaseRestoring`)
and the exit backup cancel and wait without asking.

---

## 7. Test session lifecycle

```mermaid
stateDiagram-v2
    [*] --> Draft: New Test / Retest Failed
    Draft --> Draft: Save Draft
    Draft --> Complete: Complete (in-calibration instruments required)
    Complete --> Signed: Sign Test
    Signed --> Signed: Amendment (reason, version + 1)
    Complete --> [*]: Delete (unsigned only)
    Draft --> [*]: Delete
```

On Complete: overall result computed; unit's **last tested** and **unit status** updated from the
latest Complete test session; one **follow-up** opened per failed test result; due dates move. A
**retest** links back to the original and to its follow-ups. Complete test sessions feed the
Performance tab, Reference Comparisons, site summary and performance averages; drafts never do.

---

## 8. Presentation

* **MVVM with CommunityToolkit source generators** (`[ObservableProperty]`, `[RelayCommand]`).
* **Compiled bindings everywhere** (`x:DataType`). Known traps are in CODEBASE.md §14.3.
* **ShadUI** for cards, dialogs, toasts and the sidebar; **Lucide** icons; **TreeDataGrid** for grids
  (column lambdas are expression trees); **LiveCharts** via `ChartStyle`.
* **Load errors:** a page's view puts `LoadErrorBanner` (`Controls/`, bound to the view model's `Loading`) above
  its content; the gap below it is inside the control, so it takes no room while hidden. A child view model's
  banner goes in the tab or panel that shows its load.
* **Shared helpers:** `GridColumns.WithReadOnlyText` (a read-only, resizable, sortable text column for flat and
  hierarchical grid sources); `BulkObservableCollection<T>.ReplaceAll` (swap a list's content with one change
  notification); `PhotoLoader` (`Services/`; a stored photo decoded to a limited width, with a small cache of the
  most recent bitmaps); `WeakThemeSubscription<T>` (a view model whose brushes must follow a theme change
  re-raises them through it, without being kept alive by the static `ThemeService.Changed`).
* **Styling** from `Styles/Theme.axaml` resources and `Styles/Controls.axaml` classes; JSON themes;
  `UiScaleService` scales the whole UI to the screen.
* **Appearance has three independent choices** (D121): Mode and Colours pick the colour tokens (`ThemeService`, JSON
  themes); Style picks how surfaces and controls are drawn (`UiStyleService`, a `StyleRecipe` per style). A recipe
  turns the colour tokens in use into *material tokens* (panel surface, button face, input well, shadows, radii);
  `Styles/Controls.axaml` paints shared classes with material tokens, never with a surface colour token directly.
  Custom-drawn controls (floor plan, QC marks, charts, DICOM panes) read colour tokens only and do not change with
  the Style.
* **Reports**: QuestPDF documents; test reports are drawn from templates by `ReportRenderer` from a `ReportContext` (D62, D65), other reports are built in services from plain data records (
  shielding report data), US Letter, saved through `ExportService.SaveAsync`.

---

## 9. Test architecture

* Three xUnit v3 projects. `Tests/Olympus_2.Tests` (the desktop app), folders mirror concerns: `Calculation`, `Designer`,
  `Floorplan`, `Imaging`, `Infrastructure`, `Integration` (real SQLite), `Perf`, `ReportDesigner`, `Reporting`, `Services`,
  `Simulation`, `SuiteFormulas`, `Suites`, `Sync`, `ViewModels`, `Views`. `Tests/Olympus.Simulation.Tests` (the pure library and
  the GPU twins; slow physics checks are explicit). `Tests/Olympus.SyncService.Tests` (the service through its endpoints).
  Every test file is described in the reference (§14).
* **Real database, no mocks**: `TestDatabase.Create()` gives a fresh, fully migrated file in a temp
  data folder (`OLYMPUS_DATA_DIR`), so tests exercise the real SQL and migrations. It copies a **template** database
  built once per run; `Create(includeSuites: true)` still builds (and seeds the suites) per test.
  `TestDatabase.RenameTable(from, to)` makes a page's read fail and work again.
* **Headless Avalonia** (`[AvaloniaFact]`) runs view models and renders views without a window.
* **Serial execution** because of global state (§6.7). The run order is random, so every test ends signed
  out (`SignedOutAfterEachTestAttribute`).
* `PageOpeningTests` constructs every sidebar page signed in as Admin, catching runtime-only binding and
  TreeDataGrid errors. New pages must be added to it. Each page and tab also has load-failure tests
  (`*LoadFailureTests`, `*ListTests`): break the read with `RenameTable`, check the rows are kept and
  `Loading.HasError` is set, restore the table, retry.
* `StressData` fills a database with a practice-sized data set (300 sites, 3,000 units, 30,000 test sessions);
  `PagePerfTests` time every page on it. They are explicit (`-explicit only`, CODEBASE.md §13.1); the default
  run skips them.
* `DebtRatchetTests` (lists in `DebtAllowLists/`) fail when a file starts doing what a list records as debt (D50);
  a raw `SqliteConnection` outside `Db.Open` is a plain rule with no list.
* Bar for every change: 0 build warnings, all tests passing.

---

## 10. Build, platforms and deployment

* .NET 10 (`net10.0`), nullable reference types, zero-warning builds: `Directory.Build.props` turns warnings into
  errors and nullable on for every project (NuGet advisory warnings excepted); package versions live in
  `Directory.Packages.props` (D50).
* Developed in Rider on Windows; `dotnet build` / `dotnet test` work on all three platforms.
* `Packaging/publish.ps1` and `publish.sh` produce self-contained builds (Windows, macOS, Linux).
* Default test protocols are embedded resources (`LogicalName = TestProtocols.<file>`).
* `.gitattributes`: LF in the repository, CRLF in Windows working copies.

---

## 11. Decision record

| # | Decision | Why | Recorded |
|---|---|---|---|
| D1 | Layered MVVM monolith in one project | One developer, one desktop app; simplicity over modular packaging. | 2026-11-05 |
| D2 | SQLite with hand-written SQL through `Db`, no ORM | Small schema, full control of migrations, no runtime dependency. | 2026-11-06 |
| D3 | Each manager owns its tables; `DatabaseSchema` orchestrates additive migrations | Old databases upgrade in place at start-up. | 2026-11-06 |
| D4 | Relationships enforced in code, not SQLite foreign keys | Existing databases predate them; deletes need custom rules (signed, in use). | 2026-11-06 |
| D5 | Model-level access guard (`EnsureCanEdit`) in every write | Client accounts must never change data whatever the UI does. | 2026-11-06 |
| D6 | Test protocols as versioned JSON, embedded defaults, local editable copies — *superseded by D31* | Physicists can supply real tests without a code change. | 2026-11-06 |
| D7 | Snapshots of limits, protocol version and calibration on stored records | Historic results stay true when protocols or instruments change. | 2026-11-06/07 |
| D8 | Units linked to reference models (`ReferenceModelID`), with make/model text kept | Fleet comparisons and averages; legacy units still work. | 2026-11-06 |
| D9 | Own calendar grid; no Avalonia `TimePicker`/`DatePicker` | `TimePicker` crashes with brush-based theme resources. | 2026-11-06 |
| D10 | Backups, logging and crash handling only in the desktop lifetime | Headless tests keep console output and see errors directly. | 2026-11-07 |
| D11 | Standard test interval per unit modality with a per-unit override | The user's choice for due dates. | 2026-11-07 |
| D12 | Audit entries written in the same transaction; no patient identifiers | Integrity of the record; privacy. | 2026-11-07 |
| D13 | WAL + busy timeout; integrity check logs but doesn't block start-up | Robustness, while still allowing a restore. | 2026-11-07 |
| D14 | Signed test sessions locked; changes are amendments with a reason and version | Matches regulated QA practice. | 2026-11-07 |
| D15 | Previous readings are copied on request, never pre-filled | A test session can't be completed with last year's numbers by accident. | 2026-11-07 |
| D16 | CSV, not .xlsx, for exports | No extra dependency; Excel opens CSV. | 2026-11-07 |
| D17 | Real-database integration tests, run serially | Exercises real SQL and migrations; global state forbids parallel runs. | 2026-11-06 |
| D18 | Account management guarded at model level by `ClientAccess.EnsureAdministrator`; non-administrators may update only their own profile and password | Closes the gap where only the Admin page's visibility protected accounts; extends D5 to reference data. | 2026-11-07 |
| D19 | Published reference data (radionuclide half-lives, Γ, transmission fits) built in with a citation per value, overridable per value from a data-folder JSON; missing data is reported, not guessed | Correct defaults ship with the app, a qualified expert can still correct or extend them without a build, and every number in a report can be traced to its source. | 2026-11-07 |
| D20 | A floorplan holds a list of sources, and every barrier sums the unshielded kerma of all its included sources (each at its own distance and workload) before solving for thickness; a barrier can single out sources. One source behaves exactly as before. The editor and the PDF report build the per-source inputs through the same `FloorplanModel.CombinedSourcesFor`. | The user's choice: several sources add (essential in nuclear medicine), none is assumed to dominate. One shared input builder keeps the editor and report from disagreeing. Selections live in the floorplan JSON, so no schema change. | 2026-11-07 |
| D21 | CT designs use a separate calculator (`CtShieldingCalculator`) returning the same `BarrierResult`; workload is per design (head/body procedures, DLP, contrast %), not per source, and isocentres share it equally. Lead and concrete use the NCRP 147 CT-scatter fits; other materials fall back to Table A.1 with a warning. | The DLP method has different inputs and fits from NCRP 147 radiographic; one result type keeps the barrier table, the report and the Additional column unchanged. Missing CT fits are flagged rather than hidden. | 2026-11-07 |
| D22 | DICOM is read with **fo-dicom** (MS-PL) and compressed pixel data decoded with **fo-dicom.Codecs** (native libraries for Windows, Linux and macOS). If the codecs can't load, compressed images are reported as skipped and everything else works. | A mature parser for the hard parts (Part 10, sequences, transfer syntaxes, anonymisation); writing our own reader would not decode compressed files. Shared by the DICOM import plan and the DICOM Viewer. | 2026-11-07 |
| D23 | Nuclear medicine designs (`NmShieldingCalculator`) keep the workload on each source location (in the floorplan JSON), attenuate each location by its own nuclide's curve and solve the thickness numerically; F-18 uses TG-108's dose rate constant, other nuclides the air-kerma constant as dose (flagged, overridable); an optional 0.02 mSv-in-any-hour check for uncontrolled areas. Outside designs are recorded, not calculated (`OutsideDesign`). All return the same `BarrierResult`. | Mixed nuclides need per-source curves (the user's rule that sources add, D20); per-location data in the drawing avoids a sources table. One result type keeps the table, report and Additional column unchanged. | 2026-11-07 |
| D24 | Shielding verifications are their own records (`ShieldingVerificationManager`, three tables created with the design tables) linked to a design and unit. They key design barriers by floorplan wall id, else barrier name, and snapshot what the design specified, the check source and the meter, and store every computed result. Signed verifications are locked and amended like test sessions (D14), and audited; from D127 a verification also stores the floor plan it was surveyed on and an Approved design is locked. Results are worst-of: point → barrier → verification; an untested barrier makes the verification Incomplete. Deleting a unit now deletes its shielding designs (and so their verifications). Design barriers are still stored by delete and re-insert, but every changed design input and every changed barrier value is audited under the design (`ShieldingManager.Audit.cs`). | Design barrier rows are replaced on every design save, so their IDs can't be referenced; a signed survey must not change when the design, inventory or reference data change later (D7). Deleting a unit used to leave its designs orphaned. | 2026-11-07 |
| D25 | Check sources live in the Test Equipment inventory (`TestInstruments`, category Check source, six nullable columns: nuclide, activity, unit, reference date, maximum reading, reading unit) rather than a table of their own; one editor (`InstrumentEditorViewModel`, `ForCheckSource`) adds and edits them from the Test Equipment page and the verification screen. A verification can't be completed with a meter or check source whose calibration had expired by its date (the test-session rule, `CalibrationProblem`). The survey planner (`SurveyPlanner`) is a pure calculation used as guidance only; nothing it produces is stored. | Check sources have calibrations (certificates, leak tests), retirement and history like other equipment, and a second inventory would split them. Shared expiry rule keeps tests and verifications consistent. Planner output depends on assumptions (distances, detection limit), so storing it would suggest it is a measurement. | 2026-11-07 |
| D26 | Failed barriers of a completed shielding verification open follow-ups in the existing `TestIssues` table: a nullable `VerificationID` column, `SessionID` 0 and TestID `verification:{id}:{barrier key}` (keeps the table's uniqueness); `Get` LEFT JOINs test sessions and verifications for the unit, so follow-ups of deleted records drop out as before. Opened by `ShieldingVerificationManager.Save` when Complete, like `TestManager.SaveSession`. The verification editor is its own dialog view model with its own `DialogManager` for nested dialogs; the floorplan's marker layer is a separate renderer (`FloorplanMarkers.cs`) drawn by `FloorplanCanvas`, not a new tool mode. | One Follow-ups page for every failure the physicist must chase; no second issue table or page. A separate editor keeps the design editor from growing further; a few canvas properties were cheaper and safer than splitting the 1.8 k-line canvas now. | 2026-11-07 |
| D27 | Shielding verification barriers have sections — Thickness (points), Inspection, Void test — and the barrier result is the worst of its *tested* sections (`ShieldingVerificationSections`, pure); any void fails the barrier. Inspection items, voids and photos are child tables of the verification (`ShieldingInspectionItems`, `ShieldingVoids`, `ShieldingVerificationPhotos`) replaced on every save like barriers and points, so signing, amendments and audit (counts and a per-barrier result summary) are unchanged. Every save of an existing verification, an amendment included, also audits every changed header value and every changed point, void, inspection item and barrier value under the verification, matched by key (`ShieldingVerificationManager.Audit.cs`, §6.2). Children that others refer to carry stable keys (`PointKey`, `VoidKey`; inspection items by barrier + item code) because row IDs change on save. A point stored before `PointKey` existed (NULL) gets the deterministic read-time key `legacy-<row id>`; nothing is written on read, and the next save stores it. Each void opens its own follow-up (`verification:{id}:void:{key}`); a barrier failing only because of voids opens no barrier follow-up. Photo files sit under `Assets/Shielding/Verifications/<id>/` with portable paths, staged until the first save, deleted when unreferenced after an unsigned save (a signed verification keeps removed photos' files), and deleted with their verification, design or unit after the transaction commits. Backups write the photos to an assets ZIP beside each database copy. The editor's sections are child view models of the barrier row. | Row IDs aren't stable across saves, and photos and follow-ups must survive them. One worst-of rule keeps reasons traceable to a section. An amendment must never destroy what an earlier signed version showed. Backups were one `.db` file; a ZIP beside it is the smallest change that puts photos in every automatic and manual backup (it duplicates photos per kept backup; an incremental asset backup, as planned for DICOM originals, can replace it). Child view models keep the 0.8 k-line editor from growing. | 2026-11-07 |
| D28 | Image series are stored in the asset folder (`Assets/Images/<unit>/<series uid>/`) only after anonymisation (PS3.15 basic profile; dates, technique and device kept; private tags and leftover patient text removed, except Siemens' reconstruction method and strength with their private creator (D102); UIDs replaced) and black-out where burned-in text is possible; files are registered with relative path, SHA-256 and size (the multi-user `Attachments` shape) and every table has a `Uid`. Saving writes to a staging folder, registers the rows, then moves the folder, so a failed save leaves nothing. This narrows the DICOM import plan's decision 6 ("files are never stored"): files read to import values are still never stored. | Artifacts and image-quality problems need the images as evidence, but no patient data may be kept; hashes let the multi-user sync and the asset backup check files. | 2026-11-07 |
| D29 | One baseline series per unit and scan setting: marking a new one closes the previous one (`BaselineUntil`), nothing is deleted, every change audited. | The user's choice: baseline comparisons matter and the history must stay. | 2026-11-07 |
| D30 | The asset folder has its own incremental backup (`AssetBackupService`) to a chosen folder; it never deletes at the destination and only a run that copied every file counts as complete. Database backups stay small (database plus verification photos). | Image series make the asset folder too large to copy with every database backup; never deleting means a mistake in Olympus can't empty the backup. | 2026-11-07 |
| D31 | Test suites are versioned JSON snapshots in the database (`TestSuites`, `TestSuiteVersions`; one suite per modality, at most one draft per suite enforced by a partial unique index). Publishing makes a version immutable, numbers it and hashes the stored definition (SHA-256). The 14 effective protocols are imported once as published version 1 (`SuiteSeeder`); after that app updates no longer change tests. Built in Step 2 (model, tables, seed); the lifecycle was built in Step 4 (`SuiteManager`: create, draft, publish, retire, import, export). Its draft/publish/retire SQL lives in the table-agnostic `Data/VersionedStore.cs`, which `ReportTemplateManager` reuses for test report templates (D62). | Published tests must never change under a stamped test session; the data-folder JSON files can't guarantee that. | 2026-11-08 |
| D32 | Suite tests use a formula language (Typst-math subset, pure engine in `Models/Testing/Suites/Formulas/`, namespace `Olympus_2.Models.Testing.Suites.Formulas`, Incomplete on error, cross-test results `{test.<id>.result}` evaluated in dependency order). The legacy test methods map to formulas (`LegacyProtocolMapper`, Step 2). The engine is built in Step 3 (`FormulaLexer` → `FormulaParser` → `FormulaValidator` / `FormulaEvaluator`, `SuiteDependencyGraph`, `SuiteTestEvaluator`); it is pure and throws nothing to callers; the testing dialog and the test designer's live preview call it. A test that reads a test that is Not performed is Not performed too (E307, naming the test the physicist marked; `MarkedNotPerformed` stays false), all along the chain, so a session can be finished without marking each dependant. This is a board-approved change to spec §4.8/N5 (2026-11-08); Incomplete and Failed propagation are unchanged. A test that reads a not performed test is Not performed whatever its own readings are, so a dependant with no readings is Not performed too (E307), not Incomplete (board decision 2026-11-08); the source name travels in `FormulaError.NotPerformedSource`. A result or limit that is not finite is Incomplete (E305). The older editor engine in `Models/Testing/Formulas/` (D46) was merged into this engine in Stage B and deleted (D55). Step 3 adds the codes `E300` (formula not validated) and `F212` (wrong kind of value) to the spec's list. | One language for results and limits that administrators can write, diff and later typeset. | 2026-11-08 |
| D33 | Releases bundle one published suite version per modality plus, per modality, a test report template version (`ReleaseItems.TemplateVersionID`, null = Standard version 1, D63); one practice default release (`AppSettings['DefaultReleaseID']`); a user can be pinned to a published release in `UserReleasePins` (deleted with the user in code, D4); test sessions are stamped with the suite version, release and override layers they ran on. Tables are built in Step 2; the stamp columns are added only by the suite seed upgrade, after its backup; assignment (`ReleaseManager`, `TestSessionFactory`) is Step 5. | Reproducible results per test session; `Users` stays owned by `UserManager`. | 2026-11-08 |
| D34 | Make and make + model overrides are delta layers (add, replace, remove, patch) stored inside the suite version, so they are versioned, published and diffed with the base. The model classes are built in Step 2; resolution and validation were built in Step 4 (`SuiteResolver`, `SuiteValidator`). | One immutable document per version; no separate override tables to keep in step. | 2026-11-08 |
| D36 | Check-source decay is corrected to the hour: an optional local time of day (TEXT `HH:mm`, null = not recorded) is stored in its own column next to each date (`TestInstruments.ActivityReferenceTime`, `ShieldingVerifications.SourceReferenceTime`, `SurveyTime`); the day columns, calibration checks and audit day text are unchanged. `Radionuclide.ActivityAt` converts both local times to UTC through `TimeZoneInfo.Local` before subtracting. A short-lived nuclide (T½ < 48 h) without a time only warns; no save rule. | A date-only value gave a Tc-99m source (T½ 6 h) no decay on the same day (50 % error). Separate columns keep "not recorded" different from 00:00 and leave about 10 day comparisons alone; UTC removes the 1 h error across a daylight-saving change (OLY-79, OLY-81). | 2026-11-08 |
| D35 | The suite seed takes a before-upgrade backup first, in the desktop lifetime only (D10 kept); if the backup fails the upgrade is postponed (no suite table is created, state kept in memory). From Step 5 `DatabaseSchema.EnsureCreated(includeSuites)` defaults to **true**, and the `App` start-up hook runs `SuiteSeeder.PrepareStartup` (pending check, backup) before it; `TestDatabase.Create()` seeds only with `includeSuites: true`. A seed failure rolls back, stores `SuiteSeedLastError` and retries at the next start or with an administrator's Try again. A before-upgrade copy is reused only when it was taken from the same database file (the file name is in the copy's name) and the live database already has the suite tables. A local protocol file that the loader rejected, or the mapper can't import, falls back to the built-in protocol for that modality (logged, and listed in `SuiteSeedFallbacks`). | A real database is seeded only after the formula engine's differential test passed (Step 3; board Q8). | 2026-11-08 |
| D39 | A selected grid row or list item shows the accent (`AccentColor20` fill, 3 px `AccentColor` edge on the left), the same cue as the current sidebar page; hover is `PrimaryColor10`. Styled once in `Styles/Controls.axaml` through TreeDataGrid's and ShadUI's template parts; `SharedStyleTests` fail if a part is renamed. Extends D45's accent. | Grids selected in the grey Fluent accent and lists in ShadUI's `GhostColor`, which several themes make the same as the card, so the selection had two looks and vanished in some themes. | 2026-11-08 |
| D40 | The lists of the list pages share their keys and double-click through one attached behaviour, `Controls/ListShortcuts` (commands set in markup on the list's panel); views don't handle `DoubleTapped` or those keys in code-behind. A command reachable by a shortcut enforces its own preconditions (selection, `CanEdit`), because a button's `IsEnabled` no longer stands between the user and the command. | Three pages had their own double-click code and one had a page-level Ctrl+N; the rest had neither. One behaviour gives every list the same keys and keeps the rule for read-only accounts in the view models. | 2026-11-08 |
| D37 | A side panel window shares the DICOM Viewer page's view model and never disposes it; the page closes the window when it is disposed or leaves the screen. | The measurements and profile must follow the pane live. The existing viewer window (`DicomViewerWindow`) disposes its view model when closed, which would break the page. | 2026-11-08 |
| D38 | Custom window/level presets are rows of `WindowLevelPresets`, one list per account. Any signed-in account, client accounts included, writes its own rows (an exception to the client write refusal in §6.1). Not audited; deleted with the account; group B in the sync catalogue with client push. | A preset is the account's display preference, not practice data. Every query is filtered by the signed-in account, so no account reaches another's rows. `AppSettings` could not be used because the running app does not create its table. | 2026-11-08 |
| D41 | `Olympus.Sync.Contracts` (no Avalonia, no app reference, no database package) holds `PasswordHasher` (moved from `Models`; `Iterations` public, hash format unchanged), `SyncUid` and `SyncSchema`, the catalogue that classifies every table and column for sync (group, aggregate root, natural key, site path, lock rule, column kinds). Every record table (aggregate roots and stand-alone rows, 26 tables) has `Uid TEXT` (32 lowercase hex), a unique index and an after-insert fill trigger; aggregate children (15) have none. Seeded rows get a computed Uid (SHA-256 of `olympus:<Table>:<key>`) and fixed seed dates. Artifact image series are local-only through a row filter until hosting is chosen (D-7); `DoseReports` patient columns are local-only (D-1). The schema step may be followed by `SyncTriggers.Install`, which drops and recreates `sync_*` triggers: the one exception to "nothing is dropped" in §5.3. | Offline-first sync needs a stable name for each record that is the same on every installation, and one list that both the app and the server read (design OLY-19 §4, §10.6). `PracticeBrand` (OLY-50, added after the design) is a record table too. | 2026-11-08 |
| D42 | Deleting follows one rule per entity (decided in sync Stage 1a). **Refuse** while a signed record would be destroyed or while others still need the record: a unit with signed test sessions or signed shielding verifications (board decision D-6), a design with a signed verification, a site with units or dose reports, an account that has calendar tasks assigned, created or approved. **Cascade** the rest: unit → unsigned sessions with results and instruments, follow-ups, QC checks and records, reports with their files, image series, designs, unsigned verifications, and its link in dose reports; session and verification → follow-ups (retest links cleared); site → contacts and client access; account → client access. `DeleteUnit`, `DeleteSite` and `DeleteUser` run in one transaction, with files deleted after the commit. The refusal message names the record and says why. | A signed record is the permanent record of what was measured (D14); deleting it on one installation would remove it everywhere once data is synced. An orphan row would sync with a link to a record that never arrives. A half-finished delete after a crash left a unit half deleted. | 2026-11-08 |
| D43 | The multi-user sync service is a separate ASP.NET Core project (`Olympus.SyncService`, minimal API) with its own test project, in `Olympus_2.sln` but not referenced by the app; its master database is a generic row store behind `IRowStore` (SQLite first, ANSI-simple SQL), with opaque hashed tokens and a content-addressed blob store. It shares `PasswordHasher` and the `SyncSchema` catalogue with the app through `Olympus.Sync.Contracts` (D41). | Offline-first sync needs a server; keeping it out of the app project keeps the desktop build and UI untouched (design OLY-19 §10.1, Q-B3, Q-B4). | 2026-11-08 |
| D44 | The practice brand is one row in table `PracticeBrand` (`PracticeBrandManager`) plus a logo file in `Assets/Practice/`, not a JSON setting; only an administrator changes it, every change is audited, and `Assets/Practice` is in the asset backup. Client PDF reports (test, visit, shielding, dose) print it as the report letterhead (`ReportLetterhead`, first-page `ShowOnce` header item), not the Olympus brand; a reprint of a signed report uses the current brand. | It is shared practice data printed on documents that go to regulators and sites: a JSON file is per machine, outside database backups, unaudited and cannot enforce access (OLY-24, OLY-33). | 2026-11-08 |
| D45 | Dark and Light have green, amber and blue status hues (`SuccessColor`, `WarningColor`, `InfoColor`) and one restrained `AccentColor` (blue; colored themes use their `PrimaryColor`). Status colors used as text come from `*ForegroundColor` tokens (>= 4.5:1 on cards); `*Color` is for fills and borders. Replaces the "dark grayscale layout" choice of 2026-11-05 (CODEBASE.md §15). | Board decision Q1 (a) on OLY-48, from the design review (OLY-49): grayscale status removed every pass/fail and "you are here" cue. Media, document, chart and result-marker tokens keep canvases off hard-coded colors. | 2026-11-08 |
| D46 | *Superseded by D55.* Typst-subset formula language with brace references; hand-written lexer/parser/evaluator/validator/typesetter in `Models/Testing/Formulas` (pure); `MathBlock` draws with Avalonia `DrawingContext` (renders through Skia) and `MathRenderer.RenderPng` serves QuestPDF; no NuGet. | Formulas must be readable as maths, checkable as they are typed and printable in reports; a hand-written pure core keeps problems as values, is fully testable and adds no dependency or licence. | 2026-11-07 |
| D47 | Every manager outside the test suites is a static, stateless class called by class name; the six older instance managers (`EquipmentManager`, `UserManager`, `ReferenceDataManager`, `ShieldingManager`, `ClientAccess`, `UnitReportManager`) were converted. | They held no state, so `new X()` only added an allocation per call and a second style; one style also lets a script rewrite callers. | 2026-11-09 |
| D48 | Page reads run inline on the calling thread, through `LoadState.Run` and `Loader.Read`. `Loader` can move reads to the thread pool (`RunInline = false`) and `LoadState` drops a superseded read, but the app leaves reads inline. Only the password check leaves the UI thread (`Loader.Heavy`; PBKDF2 at 600,000 iterations), and start-up work that grows with the database (D51). Writes, `TestProtocolService` calls and anything that creates Avalonia objects stay on the calling thread. | Measured, not assumed: on a database of 3,000 units and 30,000 test sessions every page opened in 13–55 ms, so moving reads would add races for no visible gain. The capability stays for the day a measurement says otherwise. | 2026-11-09 |
| D49 | One error path. A read goes through `Loading.Run(what, read, apply)`: a failed load keeps what was shown, logs, and shows `LoadErrorBanner` with Retry; a list that belongs to a selection remembers the key it was loaded for, clears when the key changes and forgets its load (`Loading.Forget`) when nothing is selected. A write goes through `Try` / `Attempt` (`TryAsync` / `AttemptAsync` for awaited work), which log and return the sentence to show; `UserMessages.For` shows our own exceptions' messages (access refused, an invalid value, a broken rule), "The database is busy…" for a busy database, and the caller's fallback sentence otherwise. Toasts go through `NotifyUser`; nothing writes to the console (`LogService`). | A failure used to look like an empty list, or show raw database text, differently on every page. | 2026-11-09 |
| D50 | The build treats warnings as errors and nullable is on for every project (`Directory.Build.props`); package versions live in `Directory.Packages.props`. Debt ratchet tests (`DebtRatchetTests`, lists in `DebtAllowLists/`) fail when a file starts doing something a list records as debt: a console write, a SQLite reference in a view model or view, a file over 800 lines, or more `catch (Exception` under `ViewModels/` than the recorded count. A list may only shrink. A raw `SqliteConnection` outside `Db.Open` has no list: it is a plain rule. | Local builds and CI agree, and debt that was paid cannot come back unnoticed. | 2026-11-09 |
| D51 | Start-up work whose cost grows with the database runs after the window is shown, on the thread pool: the integrity check, the scheduled backup and, after it, the asset backup (`StartupTasks.RunDeferred`). `BackupService.Serialised` makes backups, restore, the integrity check and the exit backup take turns; a restore clears a recorded integrity problem. `DatabaseSchema.EnsureCreated` stays on the UI thread before the window. | The window appears first. A schema-version fast path for `EnsureCreated` was measured and not built: the check takes 5–6 ms on an existing database, and `PRAGMA user_version` belongs to the sync schema (`SyncStore.SchemaVersion`). | 2026-11-09 |
| D52 | A child view model (a unit tab, the shielding design editor's method inputs and drawing import) holds no reference to its parent: values and small delegates come in through its constructor, and changes leave through an event or a return value. Each has its own `Loading` and, where it has a load, its own banner; a child shown inside a page overrides `NotifyUser` to hand its toasts to the page. The Reports and Designs unit tabs read when first shown for the selected unit. | Large view models were split without turning one tangle into two. | 2026-11-09 |
| D53 | One pure layout (`ImageTextLayout`, `Models/Imaging/`) places the image text; the canvas and the PNG renderer only draw its plan, each supplying its own text measurer. | Screen and exports had drifted because each placed text itself. | 2026-11-09 |
| D54 | An import into the DICOM Viewer decodes every frame at once, on all cores, and keeps them in memory (`SeriesPreloader`), within half of the free memory; the header of an ordinary image file and uncompressed pixel data are read by Olympus itself (`FastHeaderReader`, `NativePixelReader`); fo-dicom still turns the elements into header values, reads every file the fast readers decline, decodes everything else, and is the reference both are tested against. | Scrolling and opening a series must never wait for a slice (backlog CHG-001: the 2,321-image test folder imports with every pixel decoded in about 0.4 s from the file cache, was 1.1 s for the scan and decode alone; opening the 2,324 files is now about a quarter of that and is the operating system's cost). Memory is traded for it on purpose: 4 bytes per pixel, 2.6 GB for that folder. A Rust library was not needed. | 2026-11-09 |
| D55 | One formula engine: the suite engine in `Models/Testing/Suites/Formulas/` is the only formula engine (Stage B §2); the old editor engine was deleted after a differential test against every guide example and seeded formula. | Two engines with two ASTs duplicated the lexer, parser and evaluator, so a fix in one was missing from the other. | 2026-11-09 |
| D56 | Multi-reading inputs store one flat key per reading, `<id>#n`, in `TestResult.Inputs`; a single reading keeps `<id>`. | No column or row shape changes, so every stored row stays valid. | 2026-11-09 |
| D57 | Informational tests get a status of their own, `TestStatus.Recorded`: counted as Pass in `TestStatus.Overall` and left out of pass rates. | Numeric tests without limits are not converted and keep Pass. | 2026-11-09 |
| D58 | The values a resolved suite uses are stored in `TestSessions.UnitAttributes` when the test session is created, and passed to `SuiteResolver.Resolve`. | Reopening, amending or retesting gives the same tests whatever happens to the unit or its reference model later. | 2026-11-09 |
| D59 | Save on leave: the test designer has no unsaved-changes prompt when the administrator leaves the page or closes the app. A draft is not live, so it is saved then (page view model `Dispose`, and the `desktopLifetime.Exit` handler before the exit backup). Moving between screens of the Test Suites page asks Save, Discard or Stay (D69). Undo covers mistakes. If the save on leave is refused, a copy of the draft goes to the data folder's `Recovery` folder and a notice (`UserNotices`) tells the user; leaving is not blocked. | A navigation veto would need a hook in the shell that every page passes through; saving on leave keeps the shell free of one. | 2026-11-09 |
| D60 | The release a user last saw notes for is kept in table `UserReleaseNotices` (UserID primary key, ReleaseID, SeenDate), owned by `ReleaseManager`, deleted with the user in `UserManager.DeleteUser` (D4) and listed as a child of `Users` in the sync schema like `UserReleasePins`. Any signed-in user writes their own marker; it is not administrator-only and not audited. The first sign-in after Stage B stores the current release without showing the panel. | `Users` stays owned by `UserManager`; a marker of what a user has read is not a regulated change. | 2026-11-09 |

| D61 | Step images (test suites) are content-named PNG files in `Assets/TestSuites/images/`, written through `ContentImageStore` (one instance per folder, shared with Stage D's report template pictures), not blobs in the database. Never overwritten; swept when unreferenced and older than 30 days. | A blob in the database would bloat every backup, sync and suite version copy, and two suite versions could not share a picture. Files in the asset folder already travel with backups and portable paths (§5.5); content names make repeated imports and saves store nothing new. | 2026-11-10 |
| D62 | Test reports are block-based: a test report template is a list of blocks in header, body and footer regions, drawn by one `ReportRenderer` with one `IBlockRenderer` per block type. Layouts are data (template versions in the database), not code. The fixed composer in `TestReportService` was deleted in step D2 when the app was wired to the renderer. | One renderer and one catalogue serve every layout; a new block type is one catalogue entry and one renderer. | 2026-11-10 |
| D63 | A null `TemplateVersionID` means Standard version 1. Published releases and existing test sessions are not changed: their PDFs keep the same content, and only new stamps record a version. | Old data needs no back-fill, and a signed record keeps the template it was made from. | 2026-11-10 |
| D64 | Client copy is the default: a test report leaves out blocks tagged `internal` unless the full copy is asked for. | Clients never see internal notes by accident. | 2026-11-10 |
| D65 | A test report is rendered only from templates: `TestReportService` makes every PDF through `ReportRenderer`; a null `TemplateVersionID` means Standard version 1; client copy is the default. The built-in Standard version 1 is the sole exception to immutability: at start-up `ReportTemplateManager.RefreshBuiltInStandard` replaces a stored copy that is still exactly the 2.0.13 built-in with the corrected one; a user's template is never changed. The corrected row is also an exception to the sync AppendOnly group ("published versions are append-only"); no sync engine reads that group yet. | One renderer and one stamped version per session keep each PDF reproducible; clients get the safe copy by default. | 2026-11-10 |

| D66 | Suite versions, test report template versions and releases move between installations as files: `*.olympus-suite.json`, `*.olympus-template.json` (a ZIP when the pictures push the JSON over 20 MB; `ExportEnvelope`) and a release bundle `*.olympus-release.zip` (`release.json` plus one suite file and, unless the item uses Standard version 1, one template file per modality). Readers are strict (`SuiteJson`, `TemplateExchange`, `ReleaseBundle`): an unknown property, an unknown block type, a newer schema, a missing file or a content hash that does not match refuses the whole file with its JSON path, and nothing is stored. An import only ever creates drafts (administrators only, audited by the manager); it never publishes, and never replaces an existing draft without asking (a bundle import leaves a draft that has other content alone and says so). A release bundle names versions by content hash, not by database id: Create Release From Bundle is offered only when every item is published here with the bundle's hash. | Ids differ between installations and a published version must not change: the hash proves the content is the one that was released, and a draft keeps the importing administrator in charge of publishing. A strict reader means a hand-edited or newer file never half-imports. | 2026-11-10 |
| D67 | The report designer builds one generic properties form from `BlockCatalogue` (no form per block type); every layout edit is a pure function in `LayoutEditor` that returns a new layout, the problem the catalogue's placement rules found, and the block id, so the draft machinery (`DraftEditorViewModel<T>`, D59) only stores snapshots. Page-break markers in the canvas are exact: the preview render draws an invisible `@@<blockId>@@` anchor per top-level body block and `PageMap` reads the page of each anchor from the PDF text. The labels belong to the last preview and grey out once the layout changes; there is no estimate. | A new block type is one catalogue entry, one renderer and one summary line; nothing in the designer changes. Pure edits are testable without Avalonia, and the PDF already knows where it breaks. | 2026-11-10 |
| D68 | ADD-005 Colour LUTs: the LUT is per pane and applied in the one renderer after window/level; DICOM standard palettes ship as data files (`Assets/Luts/*.lut`) loaded through an injected provider (`LutFiles` into `ColourLuts.All`), so `Models` stays pure; a key image stores the LUT name in `ImageAnnotations.Lut` (additive migration, in `SyncSchema`). | One renderer keeps the screen, PNG export, thumbnails and report images identical; the standard's tables are exact data, not hand-typed formulas (the formula Hot Iron is only a fallback when the files cannot load); a stored name keeps a key image's report picture faithful without a new table. | 2026-11-10 |
| D69 | Test Suites page navigation: screens inside one page with a breadcrumb (`TestSuitesViewModel`: `Screen`, `ShowScreenCommand`, `RequestScreenAsync`); one suite test editor everywhere (`EditTestScreen`, for suite, layer and library tests); a leave check (Save, Discard or Stay, `LeaveScreenViewModel`) on screen changes, with autosave unchanged; Publish is a screen; the Input Pages card is enabled in step P5 of the input pages spec behind `InputPagesAvailable` (true by default). | One task in focus and one primary action per screen; no lost edits; the old fixed-height single page was hard to use (CHG-006). | 2026-11-10 |
| D70 | Input pages are data in the suite definition: `SuiteJson` schema 4, additive. The writer always writes schema 4. `MinimumAppVersion` rose once, to 2.0.25, at the release of steps P1 to P5b (the app version is now 2.0.26); validator code S425 (pages not yet publishable) is removed and `InputPagesAvailable` is true by default; the P1 copy guard is removed, so Duplicate Test, Save To Library and Add To Suite copy the pages with the test; a library row holds a wrapper `{schemaVersion, test, pages}` only when the test has pages. | One schema and one writer keep every suite file readable by the same code; one forced update at the release means no installation syncs a published suite with pages it cannot fill (B9, P-Q8, P-Q22). | 2026-11-11 |
| D71 | A shared page's data is copied into the result of each test that reads it. The highest revision (`@page#rev`) wins; a difference at an equal revision is a conflict that the physicist settles (Keep This or Keep Other); there is no per-cell merge. | Each test result stays complete and reproducible alone; a per-cell merge could mix two physicists' readings into values nobody entered (P-Q1, P-Q21). | 2026-11-11 |
| D72 | Page values live in the flat `TestResult.Inputs` keys (`PageKeys`), so storage and sync need no new table or column. | The result row, its history and its sync stay unchanged; no migration was added (S§6.1). | 2026-11-11 |
| D73 | The live condition `applies` is separate from the static `when`. A false `applies` shows the test as Not performed (E320, propagated like E307). | `when` is fixed by the suite and the unit; `applies` depends on what the physicist enters, so it needs its own evaluation and its own result (P-Q14, P-Q20). | 2026-11-11 |
| D74 | A page table has choice columns and text columns; a page cell has no `choice`. | A pick-list belongs to a column of repeated rows; a single cell uses a choice variable instead (P-Q6, P-Q19). | 2026-11-11 |
| D75 | A calculated column may be a comparison; it then gives a yes/no column (shown as Yes / No). | A pass or fail per row needs no separate column kind (P-Q23). | 2026-11-11 |
| D76 | Meter-file import fills a table only. It asks per cell (replace or keep), remembers no mapping and is one undo step. | A meter file differs from one session to the next, and a silent overwrite of a typed reading is unsafe (P-Q10, P-Q15, P-Q18). | 2026-11-11 |
| D77 | Layers patch, add and remove input pages (layer page ops `patchPage`, `addPage`, `removePage`; `MergePages`, `DerivePage`, Revert To Base). | A make or model needs its own page changes without a copy of the whole suite, as for tests (P-Q5, P-Q13). | 2026-11-11 |
| D78 | Page values leave a session as CSV (step P5b): **Export CSV…** writes one table to one file; **Export Input Pages…** writes every table of the session's input pages, one file per table, with a page-cells file for a page that has page cells. Rows are as displayed; text that starts with = + - @ gets an apostrophe; the file is UTF-8 with a byte-order mark; no audit event. The folder export asks one time, with the list, when files exist (Replace All, Keep Both, Cancel). `CsvWriter.Results` does not read page keys. | A physicist can use the tables in a spreadsheet with no change to the existing results CSV; no file is overwritten without an answer (P-Q25; E§5.7). | 2026-11-11 |
| D79 | The type scale is about 25 % larger (Body 18, Caption 15, Small 16, Body large 20, Subtitle 22, Title 28, Headline 36, Display 60, reference px), and base control styles in `Styles/Controls.axaml` give windows, buttons, inputs and lists `FontSizeBody`. | Text was too small on every page, and ShadUI controls with no text role kept their own size; the size was chosen on the Test Suites redesign mock-ups. | 2026-11-11 |
| D80 | A page other than the DICOM Viewer may have a ribbon: `RibbonGroup` (`Controls/`) and the ribbon styles in `Styles/Controls.axaml`, with its fixed groups written in the page's view; each button has an icon and a label. The DICOM Viewer keeps its data-driven `ViewerRibbonLayout`. | Ribbon groups keep related actions together and the rest out of the way (Test Suites and Report Templates redesign); a page with fixed groups needs no layout model. | 2026-11-11 |
| D81 | Test Suites and Report Templates are sidebar pages in Physics Tools, visible to administrators only; the sidebar footer keeps their shortcuts. | The pages were reachable only from unlabelled footer icons. | 2026-11-11 |
| D82 | The test suite and template managers (`SuiteManager`, `ReleaseManager`, `ReportTemplateManager`) and the release bundle service (`ReleaseBundle`) are static, stateless classes called by class name, like every other manager (completes D47). View models no longer take them as constructor parameters. | They held no instance state; one style everywhere, and view models and tests no longer pass manager objects around. | 2026-11-12 |
| D83 | A unit's service log is its own table `ServiceCalls` (group B), and a signed test's report delivery (sent and acknowledged dates) is its own table `ReportDeliveries` (group B, one row per session), not columns on `TestSessions`. Work state precedence: Being tested > Report being finalized > Awaiting service > Awaiting retest > Scheduled > Report sent > the due state. | A signed test session is locked (group A) and sending its report is not an amendment; an open service call is the reason a failed unit is not retested yet, and a sent report matters less than any open work (ADD-010). | 2026-11-12 |
| D84 | Calendar tasks are the cards of task boards: every task sits in one typed column (To do, In progress, Review, Done) of one board (`TaskBoards`, `TaskBoardColumns`, new `CalendarTasks` columns; additive). Entering a Done column completes a task and leaving it re-opens it; administrators approve. A finished task is no longer deleted: it leaves the schedule, stays in Done, and is **archived by derivation** (`BoardRules.IsArchived` and the matching SQL) once the board's archive period has passed, so there is no sweep job and two synced installations cannot disagree. A task with no date keeps valid text in the NOT NULL date columns and is marked by `IsScheduled = 0`, because migrations only add. | The user wanted a kanban board that is the same tasks as the calendar, with history kept. | 2026-11-14 |
| D85 | Access to tasks: administrators change any task; a physicist changes, moves and schedules only tasks assigned to them, and sees every card on a shared board (the schedule still shows a physicist only their own tasks); client accounts change nothing. Boards and columns are administrator-only. An account is not deleted while it has tasks that are not archived; its archived tasks keep the assignee's name as text (`AssignedUserName`, shown instead of the account's name) and pass to the administrator who deletes the account, because `CalendarTasks.AssignedUserID` is a real foreign key. | Decided with the user (plan decisions 4, 9, 10); replaces "an account with calendar tasks can't be deleted" in D42 for archived tasks. | 2026-11-14 |
| D86 | One board control: `Controls/BoardView` shows a `BoardViewModel` and knows nothing about tasks or units. The Boards page (task boards, My tasks, the read-only unit pipeline) and a unit's Tasks tab all use it; the owner supplies columns, cards and the `Move` delegate. The unit pipeline derives nothing: `UnitPipeline` lays out `UnitWork` states. A task's link to a unit (`CalendarTasks.UnitID`) marks the unit Scheduled; the "Test due" name match stays as the fallback for older tasks. | The user asked for a modular board; one control keeps the three boards identical. | 2026-11-14 |
| D87 | Phantom simulation lives in its own libraries: `Olympus.Simulation` (pure: geometry, materials, cross-sections, phantoms, raster, physics, CPU operators; no Avalonia, SQLite or fo-dicom) and `Olympus.Simulation.Gpu` (WebGPU, Phase 7), tested by `Tests/Olympus.Simulation.Tests`. The app references the library and keeps the database, jobs, DICOM writing and UI; the library never references the app (the app will pass a `ComputeOptions` record in, Phase 3). The root csproj excludes both folders and `tools/` from its globbing. | An enforced boundary keeps the physics testable without a UI and fast to test; the plan (claude/phantom-simulation-implementation-plan.md, P6). | 2026-11-15 |
| D88 | Photon cross-sections ship as one Brotli-compressed binary resource (`Olympus.Simulation/Resources/xcom.bin`, header with source, date and payload SHA-256) built from NIST XCOM by `tools/XsecGen` (raw downloads kept outside the repo); never as generated C#. EPDL97 and the Radiological Health Handbook are test-only cross-checks. NIST granted permission to redistribute XCOM and the NISTIR 5632 μen/ρ tables (2026-11-14). | A generated `.cs` would break the 800-line rule and slow builds; the SHA makes a corrupted or hand-edited table fail loudly. | 2026-11-15 |
| D89 | Built-in synthetic phantoms and simulated units are embedded JSON in a code registry keyed `key@version` (old versions kept for ever), never database rows. | No start-up seeding, nothing to sync, and a study can always rebuild the exact phantom version it used. | 2026-11-15 |
| D90 | Simulation tables (`Models/Simulation/SimulationSchema`, `SyncSchema.Version` 4): `Phantoms` and `SimulatedUnits` are group B records (Uid from the sync step); `SimulatedStudies` and `SimulationReconstructions` are records that declare their own `Uid TEXT NOT NULL UNIQUE` and are **local only in v1** (`localOnlyRows: "1 = 1"`); `UserSimulationSettings` is its own group B record, one row per account (`UserID` unique, Uid computed from the account's Uid), **without client push**, not audited, deleted with the account. A study keeps snapshots of its phantom and simulated unit: it is created with exactly one source of each (built-in key or saved row, checked by `SimulationManager`), the database CHECK allows at most one, and deleting a saved phantom or simulated unit clears the link. Audited: phantom and simulated-unit changes; a study's create, Acquire, rename and delete (Draft autosaves are not). Administrators delete any study, physicists only their own. Raw data lives in `<appFolder>/SimulationCache` (never backed up), reconstructions in `Assets/Simulation/Studies/<Uid>`. | Raw data is large and per installation, so studies can't sync until hosting is decided; the definitions are small and shared. Snapshots keep a study true after its source changes (§5.4). Client accounts don't use simulation, so their settings need no push. "Exactly one" can't be a CHECK because a deleted source must leave the study valid, and a CHECK can't be relaxed later without rebuilding the table. | 2026-11-15 |
| D91 | The scanner frame is DICOM patient LPS, which is attached to the patient (the phantom): HFS and FFS both map phantom (x, y, z) to (x, −y, z), then the placement rotation about z and the offset; FFS only changes the PatientPosition tag. The y flip happens only in `PhantomPlacement`; HFS and FFS give the same patient-frame image. A `CtImageVolume` has rows towards +y, columns towards +x and orientation 1\0\0\0\1\0, so the DICOM writer copies geometry without flips. | One flip in one place; a second flip in the writer or viewer would silently mirror images. | 2026-11-15 |
| D92 | The CT acquisition pipeline is a stage graph (rasterise → primary → calibrate scatter correction → scatter → detector → noise → reconstruct) with recipes (Preview, Realistic). Each stage is keyed by a SHA-256 of exactly its inputs (and its upstream key) in a content-addressed cache; noise stays separate from the noise-free primary; every study gets a fingerprint. | Changing only mAs or the kernel reuses everything upstream; keys that name their inputs cannot go stale. | 2026-11-15 |
| D93 | Simulated DICOM is written only by `DicomSimulationWriter`, with every marker (`SimulationMarkers`); the loader only flags `IsSimulated`. The DICOM Viewer page import, `ImageSeriesPicker` and `SeriesSaver` refuse simulated series (`SimulatedSeriesGuard`); the hosted viewer opens them. | A simulated image must never become a real record of a unit; refusing at each entry point, not in the loader, keeps simulated series viewable. | 2026-11-15 |
| D94 | CT scatter is a Monte Carlo photon-transport operator (`Olympus.Simulation/Physics/Transport/`): Woodcock tracking with local majorants on a 2 mm transport grid; Compton and Rayleigh scattering of bound electrons from Hubbell's incoherent scattering functions and atomic form factors (the xraylib tabulation, `scattering-factors.bin`); forced detection to a random subset of the coarse detector bins at every collision (unbiased, weighted by the inverse selection probability); per-history Philox substreams; at sparse views on coarse bins, smoothed by a history-adaptive Gaussian chosen by a stopping rule whose noise proxy predicts the reconstructed scatter noise (ramp-weighted, validated against two independent runs through FBP); interpolated cubically in view and channel. The anti-scatter grid acts on the primary (its open fraction in the detected spectrum) and on the scatter (angle-dependent acceptance at each forced detection). The scatter correction subtracts a kernel estimate before the log, from kernel tables the same Monte Carlo generates per unit, beam, field and object length (length-aware kernels); Kernel is also the faster user scatter model. *Amended after the Phase 5 review:* the kernel tables are made in their own stage, "calibrate scatter correction" (before the scatter stage, with progress and cancel; 7.5 × 10⁵ histories per kernel run), kept on disk in `SimulationCache/.scatter-kernels/` (counted in the cache size; Clear Cache removes them), and the stage stores each rotation's table key and amplitude so a cached run's fingerprint is the cold run's; every Philox key carries a per-purpose domain word (noise, Monte Carlo scatter, kernel generation, dose, general); the forced-detection subset is drawn from each history's own substream (the shuffle is undone after every score); a detector whose channels or rows do not divide into coarse bins gets a partial edge bin; the scatter and detector stage results are binary stage files in the disk stage cache (they survive a restart and count against its cap), and only small derived values stay in memory (≤ 512 MB). *Second amendment:* the Realistic smoothing is ratio smoothing — the Monte Carlo map divided by the kernel estimate of the same view (floored at 5 % of its maximum), smoothed with σ/√1.5 across channels and σ·√1.5 across rows, and multiplied back — so the smoothing keeps the structure the kernel model holds (ACR bone insert −0.9 HU from a dense unsmoothed run, was −4.7; all-16-row bias +0.01 HU, was +0.40); the noise proxy averages over the slice's thickness and applies the Standard kernel's window (0.94–1.08× the reconstructed scatter noise of 5 mm images over the central 50 mm, two seed pairs; the earlier 400 mm² ROI measurement was too noisy at large σ to validate it). | Scatter is low-frequency and expensive: transport on a coarse grid at a few views, with noise measured as the image will show it, gives realistic cupping, SPR and correction residuals in minutes on a CPU; the same transport generating the kernels keeps model and correction consistent. | 2026-11-15 |
| D95 | The built-in `generic-ct-64@1` is a nominal unit, not any vendor's: anode angle, focal spot, filtration, body and head bowties and the tube output factor are tuned so the HVL at the isocentre, the CTDI periphery/centre ratios, the normalised CTDIw and the noise ratios between kVs fall inside published ranges and the user's measured trends. The ACR phantom materials are fitted at 120 kV through the reference spectrum (`CtNumberReference`: the unit's central ray hardened by 100 mm of water), the bone mimic to the user's kV trend; low-density polyethylene is 0.925 g/cm³, the top of the ASTM D4976 low-density class, cited. | Without vendor data a nominal unit must be honest about being nominal; fitting only what has to be fitted leaves the polyethylene and acrylic kV trends and the noise ratios as independent checks. Real units come in Phase 13. | 2026-11-15 |
| D96 | Efficiency measures ship only behind their accuracy gates (plan §2.4; explicit tests in `Tests/Olympus.Simulation.Tests/Phase5Efficiency*.cs` and `Phase5ScatterNoiseProxyTests.cs`). On: spectral quadrature (inserts within 0.01 HU of the 1 keV sum at 80–140 kV, gate 0.5 HU; 60 % less primary time); the 2 mm transport grid (SPR within 0.6 % of 1 mm, gate 3 %; 25–43 % less grid build and transport time over two runs); coarse detector bins (8 × 4) at 36 sparse views with cubic view and channel interpolation (inserts within 0.68 HU of a 72-view 4 × 2 run at equal counts per bin, gate 1 HU; 90 % less scatter time than that run, 53 % from the views alone; linear interpolation had missed the gate on bone by 0.7 HU, a noisy dense reference the rest); one primary per z-invariant cross-section (bit-identical; 79 % less primary time on the reference job's 32 slices); analytic ray casting for the primary. Opt-in, off: the two-material basis lookup (polyethylene at 80 kV 0.98–1.00 HU off, gate 1 HU: marginal, for 38 % of the primary). Not shipped: correlated sampling for A/B (A − B noise 1.27× an independent run at 4× the histories, gate 1.2; *amended after the Phase 5 review:* with the forced-detection subset drawn from each history's own substream the ratio is 0.29, inside the gate, but it stays unshipped: the Phase 8 A/B studies decide with their own gate; the per-history substreams stay) and lazy rasterisation (the analytic primary needs no raster and the 2 mm transport grid builds in 0.08 s). | A measure that misses its gate is changed until it passes or removed, so the speed never costs accuracy that nobody measured. | 2026-11-15 |
| D97 | Siemens-style kernels (plan P14) keep Siemens' names (Br40f, Hr60f, …; older names such as B30f map to a current one through a fixed table in `siemens-style.json`), and everything Olympus shows or writes labels them "-style": the KernelPicker and Details, the stored kernel name, and DICOM, where Convolution Kernel (0018,1210) reads `Br40f-style` (one value, ASCII) and the Siemens private creator is never used. Families Olympus does not model (Hc, Hp, U, S, T) are recognised and refused with the reason. The user guide says they are approximations (`docs/user-guide/simulation.md`). | Users know the names, so the names stay; "-style" everywhere keeps an approximation from passing as Siemens' filter, on screen or in a file that leaves Olympus. | 2026-11-15 |
| D98 | A Siemens-style kernel's resolution index is read through Siemens' published VB20 table as a nominal 50 % MTF (ρ50) and aimed at η(index) × table (plan P15): η = min(1, 0.905 − slope · (index − 38)), the body slope through the user's Definition AS Br38f (3.31 lp/cm against the table's 3.66) and a measured Br60 (6.5 against 8.5), the head slope (0.0047) fitted by least squares to the user's go.Top head noise ratios taken FBP-equivalent (Hr60/Hr40 3.9, both at iterative strength 3; Hr56/Hr40 3.0 measured at strength 2 against Hr40's 3, × 0.67/0.78 = 2.58); vascular kernels aim at 1.15 × that. Each sub-kernel type has a target image MTF shape (chosen, not sourced). The filter is made per simulated unit (P16): target ÷ the unit's modelled blur (aperture, focal spot, the rebinner's fixed two-point average near the isocentre and the backprojection's interpolation), gain at most 3, tapered above the 10 % point, checked on a noise-free 0.1 mm wire 3 mm off the axis (on the axis the bins' aliases add coherently) with up to two secant corrections that never take the filter past a limit; it runs on first use as a pipeline stage kept in the stage cache (and the disk cache's stage files), keyed by every blur parameter, the kernel, `siemens-style@1` and the calibrator version (never mAs or seed), and shows as "Calibrate kernel" only past 0.5 s, so no filter tables are embedded. A kernel the unit cannot reach (gain limit, a target ρ10 above 12.3 lp/cm or above the unit's Nyquist frequency, or a wire correction that would pass one of these) is a limited kernel: it runs at the largest reachable target and says so, with the one reached value (the wire's), in the recipe line, Details and DICOM Image Comments (`Br69 limited to MTF50 7.5 of 8.7 lp/cm`). | Siemens publishes the index → ρ50 table but no filters, and measured scanners read below it, more at high indices; a kernel's ρ50 is a property of the image, so dividing by each unit's own blur makes a reconstructed wire reach the aim on every unit that can. Checked against the user's scanners in `SiemensKernelRealismPhysicsTests`. | 2026-11-15 |
| D99 | Reconstruction kernels are `IReconKernel` instances (name and stage-key text): `FbpKernel` stays the generic family (Ram-Lak, Hann, Shepp-Logan, Standard, Bone; Standard keeps its Br38f fit), `SiemensStyleKernel` is the Siemens-style family, and the request's kernel property takes the interface. The generic kernels' key text is unchanged. Kernels and, later, the iterative engine reuse what is built (plan P19): `FbpKernel` and its window, `ParallelJosephProjector` as the projector, and the app-side `ScanPreset` for presets (no presets in the unit file). | One interface lets FBP and the pipeline take either family without a second code path, and keeping the built types means no saved study changes. The stage cache is invalidated once with this change: `PhysicsVersion` p5k-1 (part of every stage key) and the unit's new `kernels` block (it changes the unit hash) give every stage a new key, so results cached by an earlier build are computed again on first use. | 2026-11-15 |
| D100 | SAFIRE-style and ADMIRE-style are two profiles of one engine, `SiemensStyleIr` (plan P17), run per slice on the rebinned parallel sinogram from a Siemens-style kernel A: the seed is FBP with the I-kernel C derived from A's calibration (`IterativeKernel`); 2 raw-data loops x ← x + F_C(p − P·x); image loops x ← x − τ0·β_s·σ²·∂R/∂x with a noise-normalised Huber prior whose knee is on the gradient: δ = 1.5 × pixel / 0.45 mm noise SDs of a neighbour difference (1.5 noise SDs per 0.45 mm; a knee fixed in neighbour-difference units kept more of a low-contrast edge on coarse pixels, −6.4 % ρ50 at 0.8 mm against −14 % at 0.45 mm; on the gradient −15 % and −14 %). σ² is FBP-with-A's noise variance from the rays' variance with every correction's gain folded in (water, the scatter correction's (I/(I − Ŝ))², the bone correction's (1 + ∂Δ/∂p_w)²), on a map 4× coarser, bilinear. Ni = 8 · max(1, (0.32/(ρ50·pixel))²), rounded up to a multiple of the raw-data loops, depends on kernel and pixel only, never on strength; with β = 0 the output equals FBP with A in signal and noise. A kernel with ρ50 × pixel above 0.3 runs limited to the pixel Nyquist frequency (Hann taper from 0.75 to 1.0 of it), said in Image Comments; one the loop cannot take is refused. SAFIRE-style: no weights, each raw-data loop followed by its share of the image loops, 8 in-plane neighbours, no fidelity term, 2D on the final slice. ADMIRE-style: count weights on the residual's high-pass part, both raw-data loops first, image loops with fidelity γ·8/Ni per loop to the master volume (γ = 0.2, so the loops' total fidelity is γ·8 at every loop count, as κ·Ni keeps their total prior step: with γ per loop fixed the image loops' fixed point x = (I + (2β/γ)·L)⁻¹·x_m does not grow with Ni, and S5 was out of reach of the κ bound for Br34 at 0.8 mm), 26 neighbours over 1.25 mm sub-slices averaged into the slice; any whole number of sub-slices (1.25, 2.5, 3.75, 5, 10 mm; the table is for 5 mm, the others get the water check), another thickness is refused; one noise map per output slice. Every output slice is reconstructed from its own rows only (5B review): ADMIRE-style its own sub-slice stack, prior neighbourhood, count median and master volume, both profiles their own support grid, so a slice reads the same (to 0 HU in the test) whether or not other slices are in the run, and the engine holds one slice at a time. Its count weights are nearly inert (the seed already carries FBP's band); a view-direction weighting tried for the streak gate cost the 7 and 8 lp/cm bars 5.9e's 95 % (0.932, 0.926) and still gave +0.2 % streak, so Olympus claims less noise at edges, never fewer streaks, and `IrProfilePhysicsTests` reports the streak index without a limit. In the pipeline (`ReconstructionMethod.SafireStyle`, `AdmireStyle`) the engine reconstructs on a grid covering the object (`SupportGrid`) and crops to the field; the HU calibration and the bone correction's first pass use FBP with A; the Preview recipe runs SAFIRE-style's 2D path for both profiles; progress and cancellation run per loop; the reconstruct key holds profile, strength, κ, loops, table and sub-slices. Names stay "-style" (D97): Convolution Kernel `Br40f-style`, an older name as its iterative twin (B30f → `I30f-style`), series description `Br40 S3 SAFIRE-style`; the private block "OLYMPUS SIMULATION" (group 0033) holds the fingerprint (`IterativeFingerprint`), the profile at 0x11, the method family at 0x12 and the strength at 0x43, the offsets of Siemens' block, so `PrivateReconstruction.Olympus` reads it as the second source and the corner shows "SAFIRE-style 3". The anonymiser still keeps only Siemens' block (simulated series are never saved, D93). | One engine keeps the operators, the I-kernel and the tests shared; the profiles differ only where Siemens' published descriptions differ. The β = 0 identity ties the iterative image's sharpness to the kernel calibration (D98), and a strength-free loop count lets strength move only the noise. A claim the images do not show (fewer streaks) is not made. | 2026-11-16 |
| D101 | Each IR strength aims at a noise ratio, the noise SD of the final slice over FBP's with the same kernel (or with its limited window: `IrLoopPlan.NoiseRatioBasis`, `IterativeFingerprint.NoiseRatioBasis`), in a 70 mm ROI on a 200 mm water cylinder (plan P18): SAFIRE-style 0.89, 0.78, 0.67, 0.56, 0.46 (von Falck et al. 2013, I30f against B30f, 25–200 mAs: I1 0.89, I3 0.67, I5 0.45–0.48), ADMIRE-style 0.90, 0.80, 0.70, 0.58, 0.47 (Muti et al. 2023, Br40, 3 mm, ADMIRE 1/3/5 at 13.3, 8.8 and 4.5 mGy); S2 and S4 interpolated. κ is solved by bisection on a grid (8 ρ50 from 2.9 to 8.7 lp/cm, log-spaced × pixels 0.4, 0.6, 0.8 and 1.0 mm; 120 kV, 200 mAs, 5 mm, 1000 views, two seeds) by `tools/IrStrengthCal` on the reference unit and kept with the fit in `ir-strength.json` (`ir-strength@1`): ln(κ·Ni) quadratic in ρ50 × pixel and pixel (`ln-kappa-ni-quadratic-x-pixel@1`) per kernel shape group (regular, fine-noise, vascular-lung, quantitative), each further shape with its own offset, on points with ρ50 × pixel ≤ 0.3; limited kernels have the group's own limited fit. ADMIRE-style's entry is for 4 sub-slices per slice. Largest gap between ratio and target over each group's points: ADMIRE-style 0.021 or less everywhere; SAFIRE-style 0.032 regular, 0.009 fine-noise, 0.009 vascular-lung, 0.006 quantitative, and in the limited fits 0.028, 0.029, 0.069 and 0.013: vascular-lung limited (worst Bl69 at 0.4 mm, S5) misses the 0.02 aim even with Bl's own offset (the best extra term searched reached 0.051), reported here rather than widened. A unit the table was not made on gets the one-point water check (`IrStrengthCalibration.WaterCheck`, "Check strength"): one S3 run on the cylinder scales κ (`KappaScale`), cached by unit, kernel, calibrator, pixel, profile, table and sub-slices, and kept as a stage file so a restart does not repeat it; its bracket grows by 1.3× up to the κ bound before it reports the target unreachable. On the reference unit the table gets the same check (5B review, `IrStrengthTable.CheckNeeded`, noted in `IterativeFingerprint.StrengthNote` for Details): a pixel outside the grid's 0.4–1.0 mm (the fit's pixel term is held at the span, as the limited fit's; extrapolated, Br40 at 0.2 mm reached 0.617 for 0.67), a documented kernel-and-pixel deviation (a point the profile's fit left out though the engine ran it unlimited, at a ρ50 at or below the kernel's and a pixel at or above the request's: SAFIRE-style Br64, Br69, Bf59–Bf69 and Qr59–Qr69 at 0.4 mm, whose β = 0 identity is off by more than 0.01; Br64 there reached 0.639), and an ADMIRE-style slice of other than 4 sub-slices. | Siemens publishes strengths only as steps, and phantom papers give their noise ratios against FBP, so the ratio is the observable to match; one smooth fit per shape group covers every kernel and pixel without a table per kernel, and keeping the grid points in the file lets a reviewer check the fit. Comparing with FBP at the same pixel limit keeps the ratio about noise, not about a sharpness the pixel cannot hold. | 2026-11-16 |
| D102 | Saved real series keep Siemens' reconstruction method and strength: the anonymiser (`DicomAnonymiser`) removes every private element, then puts back from the source exactly the creator element "SIEMENS CT EXAM IMAGE" and the elements at offsets 0x11 (method, e.g. SAFIRE2) and 0x43 (strength, e.g. 3) of that block, in whichever slot it is (`PrivateReconstruction.Siemens`); the leftover check covers the kept method, and the save preview lists the three as Kept. D28 and the privacy row are narrowed to say so. The readers show the pair as the technique value "Reconstruction" (corner text after the kernel, saved in `TechniqueJson`); the fast header reader records it out of band and still puts no private element in its data set. | The method and strength decide noise and texture, so a saved real series needs them to be compared with a simulated reconstruction; they are scanner settings, not patient data (plan Q22: the user, 2026-11-15; step 5.9j). | 2026-11-15 |
| D103 | The Simulation page (Phase 6) is one sidebar page with three tabs (Studies, Phantoms, Simulated Units) and a study screen. One `StudyScreenViewModel` holds a study's state, set-up, jobs, reconstructions and commands; the four workspaces (Ribbon console, Pipeline canvas, Instrument console, Teaching notebook) are thin `WorkspaceViewModel` wrappers over it, with presentation state only (a selected node, an open tray), whose views the `ViewLocator` builds. A switch builds the new workspace's view and keeps every state; each account's workspace is `UserSimulationSettings.Layout`. Every command a workspace shows is in `SimulationCommands`, and `LayoutParityTests` checks that each workspace reaches all of them in every state. Numbering: D100–D101 are taken by the iterative-reconstruction branch. | Four arrangements of one study must never disagree: one view model and a parity test keep a setting, a job or a command from living in one workspace only. | 2026-11-16 |
| D104 | The study screen hosts one `DicomViewerView` per study, made once (it subscribes to its view model in code-behind) and moved into each workspace view's `ViewerSlot` on a switch; its chrome (the viewer's ribbon hidden where the workspace hosts the ribbon tabs itself) is applied while it is in no view (`ApplyViewerChrome`), and a side panel that was hidden while the viewer sat in a view is replaced by a fresh one when it moves (`DicomViewerView.MoveOutOf`; the side panel is made in code, after the shared ribbon names). | A visual hidden while attached keeps the composition visuals it last drew with (a `Border` caches its own), whose parents run up to the view it left, until it is shown again: hidden parts kept old workspace views alive. The 20-switch, every-pair and Measurements leak tests (`LayoutParityTests.Leaks.cs`) draw each step and fail with the reference path. | 2026-11-16 |
| D105 | A study's set-up is a set of section controls (`Views/Simulation/Panels/*Section`: Technique, Geometry, Default reconstruction, Detector, Physics, Placement) over the one `StudySetupViewModel`, placed by each workspace (the Pipeline's node inspectors, the Instrument console's readouts, the Notebook's sentences); editable only in Draft and autosaved; read-only otherwise (dashed outline, full-contrast text) with "Cancel to change settings" while Running and Duplicate to Change… once acquired. | One set of controls and one view model keep the editing rules identical in every workspace; an acquired study must stay the record of what ran. | 2026-11-16 |
| D106 | What a study screen shows about a run comes from what ran: a Complete study's Pipeline nodes read the acquisition's fingerprint (`PipelineRunValues.FromFingerprint`: a Preview study's scatter is "Off in Preview"), Details shows the fingerprint, and a Draft shows what its set-up will run through the request mapper's one rule (`SimulationRequestMapper.RecipeFor`). | The set-up can name a scatter model that the Preview recipe never runs; a screen that read the set-up alone told the user something that did not happen. | 2026-11-16 |
| D107 | The study screen's layout is a render test, not a review: `StudyScreenLayoutTests` renders every workspace in every state at the laptop's logical sizes (1366 × 768 at scale 1 and 2277 × 1280, the app's clamped 0.6 scale) and checks the image keeps 45 % of the width and 55 % of the height (the Pipeline and the Notebook in Focus Image), no text is under Caption or cut off, the KernelPicker is whole where a workspace shows it whole, and the Pipeline inspector runs the canvas's height; `PageLayoutGuardTests` covers `Views/Simulation/`. | A layout that only looks right on the developer's monitor failed on the user's laptop; measured sizes catch it at build time. | 2026-11-16 |
| D108 | The simulation's GPU back end (Phase 7) is WebGPU on Dawn through WebGPUSharp, pinned at 0.5.8 (plan P11), in `Olympus.Simulation.Gpu`; the core library declares `IGpuDevice` and `IGpuDeviceFactory` and never references it, and the app builds the session's GPU (`Services/Simulation/ComputeSetup`). A GPU operator is a twin of a CPU operator with the same name and version (the same algorithm, in f32): the backprojector, the analytic projector, the Monte Carlo transport's batches (`IScatterBatchRunner`; the stopping rule, smoothing and kernel tables stay the CPU's) and OS-SART, now an operator of its own (`IOsSartReconstructor`, `OperatorSet.OsSart`, `CpuOsSart`) on the GPU Joseph projector. `GpuDeviceFactory.Operators` swaps the twins into the CPU `OperatorSet`; every call holds the one device (one GPU job at a time). Stage keys name the operator with its backend (`name@version/Gpu`), so GPU and CPU results are cached apart and CPU keys are unchanged; the reconstruct stage names the OS-SART operator for OS-SART and the backprojector otherwise. SAFIRE-style and ADMIRE-style (`SiemensStyleIr`, D100) stay on the CPU with their own Joseph operators; only their FBP passes (HU calibration, the bone correction's first pass) use the backprojector. The choice is per computer (Settings › Compute: Auto or CPU only, `compute-settings.json`); Preview Image, the Ground truth reference image and the estimate's benchmark run on the CPU. | A twin with the same identity lets the pipeline, fingerprint and tests treat the GPU as a faster operator, and parity tests compare the two directly (`*GpuTests`, explicit tier); one portable API covers Windows (D3D12) and macOS (Metal). | 2026-11-16 |
| D109 | The GPU is opened by a probe (`DeviceProbe`), lazily (the first acquisition, on the job's thread, or Settings, on the thread pool; never on the UI thread), on its own thread with a timeout (20 s, `ComputeSetup.DefaultProbeTimeout`) and behind a crash sentinel (`gpu-probe.sentinel` in the data folder, written before the first native call and deleted when it returns). A sentinel left behind (a crash or a timeout) keeps the GPU off at the next starts with the reason in Settings until Try the GPU Again clears it. Read-backs wait with a timeout too (Dawn's `MapSync`, in nanoseconds); a device that is lost or stops answering throws `GpuDeviceLostException`. | A driver can hang or take the process down on its first native call; a sentinel and a timeout turn either into "the GPU stays off, here is why" instead of a crash loop or a frozen app. | 2026-11-16 |
| D110 | The CPU fallback: a GPU operator call that fails on the GPU (the device lost, or any other GPU error: a shader that does not compile, a rejected bind group) drops the work it recorded but did not submit (`IGpuDevice.DiscardPending`, also on cancellation, which then passes through), turns the GPU off for the session with the reason (one notice, "GPU turned off") and finishes the call on its CPU twin (`GpuOperator<TCpu>.Run`), so the job completes; a request the shaders do not cover runs on the CPU twin too. The fingerprint records where a computed stage's calls actually ran: each GPU operator call is recorded in the stage's `ComputeCallLog` (opened around the stage's work, flowing to its worker threads), so the stage that fell back and every later stage read Cpu, and a stage never takes another stage's or run's call (`IComputeOperator.LastCallBackend` / `LastCallApi` stay as diagnostics only). A stage with no call of its GPU operator reads Cpu (managed code); SAFIRE-style/ADMIRE-style's reconstruct stage always reads Cpu (its engine, D100); a CPU call by design (the transport's kernel tables, `ComputeCallLog.RecordByDesign`) counts only when the operator made no other call in the stage. A GPU set's computed stage keeps its producer beside the result (`StageProducer`, under its own key; `.producer.json` on disk), and a cache hit records it; a result cached without one records the operator its key names. Stage keys still name the GPU operator. | A study's fingerprint must say what ran, not what was asked for; keeping the key unchanged means a job that fell back does not invalidate the cache for the next GPU run. `GpuFallbackFingerprintTests` and `StageBackendFingerprintTests` check it. | 2026-11-16 |
| D111 | The GPU analytic projector reads the phantom as a `RayCastScene` (`RayCastScene.Of`: the compiled regions in winning order, each solid a primitive with its placement and sizes or a CSG node) through read-only accessors on the geometry types (`Csg`, `Solids`, `Transform3`), never a second phantom model; a phantom with a solid it does not know gives null and the CPU projector runs. | One description of the solids keeps the CPU and GPU projectors tracing the same phantom; `RayCastSceneTests` check the scene against the one built from the definition and probe the CPU projector's output hash (unchanged by the accessors). | 2026-11-16 |
| D112 | A GPU operator ships if it is faster than its CPU operator in a Release build at all (the user's rule, 2026-11-16), replacing the plan's "at least 8× on the reference job". Timings compare only in Release: a Debug build slows the CPU path several times over (the reference job's CPU run takes about 25 minutes in Debug, about 4 in Release). Measured in Release on the RTX 5080 with 16 threads (2026-11-16): the transport's scatter stage 3.1×, the analytic projector on the reference job's primary stage 1.2×, the backprojector on the reconstruct stage 2.3×, OS-SART about 96× and the Joseph projector about 61× (8-slice micro-benchmarks), the whole reference job about 2.7–3×. | Debug timings overstated the GPU's lead (Debug slows the CPU path, not the shaders); in Release every twin is still faster than its CPU operator, so all four ship under the rule. | 2026-11-16 |
| D113 | GPU robustness for 2.6.1 (CHG-010). (1) A crash sentinel also guards each GPU operator's first run of a session (`GpuDeviceFactory.Guarded`: `gpu-first-run.sentinel` beside the probe's, written before the call and deleted when it returns or throws, with the operator and the process id); the next probe treats it as a crash unless this process wrote it (a run still going on), and Try the GPU Again clears both files. (2) A buffer or binding over the device's limits throws `GpuCapacityException` before it reaches the GPU (`DawnGpuDevice.CreateBuffer`/`Dispatch`, and the transport's grid and tables up front); that call runs on the CPU twin and the GPU stays on. (3) Closing the GPU (CPU only, or Try the GPU Again) marks the factory closed at once and disposes the device when no call holds the gate, otherwise as that call ends (rechecked after it leaves the gate), so the UI never waits for a job and a call never loses its device; disposing destroys the Dawn device (`WebGPUMarshal.GetHandle(device).Destroy()`), freeing its memory. CPU only never probes, and a GPU that was unavailable or turned off stays so through CPU only and back to Auto, until Try the GPU Again. (4) A shader compile runs on its own thread with a 30 s timeout (`CompileTimeout`; `CreateComputePipelineSync` takes none) and marks the device lost when it hangs. (5) OS-SART waits after each subset and sizes slabs by measured time (first slab one slice, then ≤ 4× growth to about 30 ms a submit). (6) The transport shader's `cell` counts a coordinate within 8 f32 steps of a voxel boundary as on it, so a face snapped in mm at a voxel size f32 cannot represent exactly still maps to the next block by the direction of travel (carrying integer block indices instead was tried and sent every photon out of the grid on the D3D12 back end, cause not found; parity caught it). | A first-dispatch driver crash would otherwise repeat on every study; a too-large grid turned the GPU off for the session; an iteration-long submit could pass the device timeout; f32 face positions of voxel sizes it cannot represent exactly (e.g. 2.2 mm) sent photons back into the block they left until the guard dropped them (2,841 guard events at 2.2 mm and 5,392 at 1.7 mm before, 0 after; GPU/CPU scatter 1.003 at 2.2 mm). Tests: `GpuFallbackFingerprintTests`, `ComputeSetupTests`, `DeviceGpuTests`, `OsSartGpuTests`, `TransportGpuTests`. | 2026-11-17 |
| D114 | The CPU Monte Carlo runs its sparse views concurrently (`CpuScatterBatchRunner.ConcurrentViews` = processor count, each view's batches still parallel inside it), as the GPU runner already did. A view's result depends only on its own batches, so results are bit-identical to one view at a time (`CpuScatterConcurrencyTests`). | One view at a time kept about 5 of 16 cores busy, because a round has only a few batches. | 2026-11-17 |
| D115 | A saved slice index (`ImageAnnotations.SliceIndex`) is a position in the series as it was saved. `ImageSeriesFiles.FrameCount` (additive column, synced; `SyncSchema.Version` 5) records how many frames each file holds, and `SavedSliceMap` finds each saved slice in the files on disk. When a file is missing, report key images and the viewer's measurements stay on their own images; a series saved before frame counts shows them as missing, and the viewer saves no changes while a file is missing. | A missing file moved key images, captions and measurements onto other images (REVIEW.md finding 4). A file identity column on each annotation was more exact but needed a rewrite of every annotation path; frame counts fix the mapping with one column and no change to annotations. | 2026-11-11 |
| D116 | Reference model field lists (2026-11-17 review): one list per modality group, with separate lists for Mammography (Monitor) and Nuclear Medicine (PET) chosen by the model's unit type (`ReferenceModelSchema.FieldsFor(group, unitType)`); each field has a tier (Core counts toward Filled), applies-to unit modalities and a reason shown as its help. Two new kinds: List (stored as text joined with "; ", not a JSON array, because older builds and synced installations read `Data` as a text-to-text map and would drop the whole model's values on an array) and Link (stores the target's sync Uid, the one place a manager reads `Uid`, because local IDs differ between installations and names change). Keys an earlier list used stay readable to formulas as retired field keys (`RetiredKeysFor`: derived from their replacement fields, else the stored value); opening an older model fills the new fields (`Upgrade`) and saving drops the keys they replaced. | Fields that pass four tests (same on every unit, drives physics work, obtainable from documentation, not derivable); no stored value is rewritten at start-up and no suite formula that names an old key breaks. Kinds changed on existing keys (fluoroscopy kapMeter Yes/No to a choice; kvSettings, fieldSizes, pulseRates, gradientAmplitude, slewRate, crystalThickness to number lists) change what a formula naming them reads. | 2026-11-17 |
| D117 | Component catalogues: X-ray detectors, ultrasound transducers and NM collimators are their own reference lists (table `ReferenceComponents`, natural key Kind + Make + Model) with fitted components per unit (table `UnitComponents`, serial number and label); both sync in group B (`SyncSchema.Version` 6) and are audited (entities ReferenceComponent, UnitComponent). A catalogue entry fitted to a unit can't be deleted; deleting a unit removes its fitted components. Separate tables rather than a type column on `ReferenceUnitModels`, whose sync natural key is Make + Model + Modality and whose every query (unit links, fleets, unit editor) would need a filter. | These parts are optional, move between units, are shared across system models and are tested one by one (ACR ultrasound per transducer, NM sensitivity per collimator). | 2026-11-17 |
| D118 | Built-in reference models: the reviewed make and model list (`reports/imaging-equipment-reference/reference-model-characteristics-review.xlsx`, rows Keep, Rename and Verify; Merge names become Other names of their target; Remove left out) is generated by `tools/ReferenceModelGen/gen.py` into the embedded `ReferenceModels/built-in-models.json` and added by `ReferenceModelSeeder.Run` at the end of `EnsureCreated`, after the suite seed (it needs `AppSettings`), then `LinkUnitsToReferenceModels` runs again. Once per catalogue version (`AppSettings['ReferenceModelSeedVersion']`), so a model deleted on purpose stays deleted until a later version; a make and model already in its group (any case) is left alone; Uid computed from group, make and model, fixed seed date (D41), so every installation seeds the same records, joined or not. Only identity data: unit modality, Other names, Specification source, Notes (equipment type; Verify rows say the name is unconfirmed). Not audited (a system seed, like `Admin`); one log line. Off in the test environment (`ReferenceModelSeeder.Enabled`). The monitor list gained Other names and Specification source, without the DICOM strings. | Every practice needs the same few hundred makes and models; typing them was the barrier to linking units. Seeding through the code keeps the database rule (§6, no script writes) and computed Uids keep synced installations from making duplicates. | 2026-11-17 |
| D119 | Per-component tests (2.9.0). A suite test can be marked for each X-ray detector, transducer or collimator (`SuiteTest.ForEach`, suite file key `forEach`, suite schema 5, additive; the reader accepts 1–5; an ordinary test writes no `forEach`, so existing content hashes don't change). `ForEachExpander.Expand(resolved, snapshot)` turns such a test into one instance per fitted component of that kind (fitted order), id `<testId>@<componentKey>` (`UnitComponent.Key`: the sync Uid, else the row ID); `ReleaseManager.ResolveFor`, `AssignmentFor` and `TestSessionFactory` call it, so the editor, reports, Start From Last and Retest Failed see ordinary result rows, and previous ids map to `previousId@key`. A unit with none of that kind fitted gets one row with the test's own id, Not performed, with a note ("No transducers fitted."). The expansion reads the unit attribute snapshot (`TestSessions.UnitAttributes`, D58), which gains the objects `@components` (each fitted component of a used kind by key, with its catalogue values) and `@hybrid` (the hybrid values the suite reads); the `@` prefix because a real unit attribute is called `hybrid` (PET) and attribute keys never start with `@`. Reopening, amending and retesting use the snapshot, so rows and values stay the same after a component is removed. The evaluator's flat unit dictionary carries components as `@key.field` and the hybrid model as `hybrid.field` (`FormulaScope.AddUnitValues(values, componentKey)`). Statistics key by the base test id (`ForEachKinds.BaseId`, `TestStatistics.ByBaseTest`), so all components of all units pool into one average, and a fleet value takes every component of each unit's latest session. All instances are in ONE test session, not one session per component (the user's choice, 2026-11-20: it matches ACR ultrasound reporting and keeps one signature, one report). Limitation: a for-each test has no single result, so another test can't read it as `{test.x.result}` (S427, an error). Report formula and chart blocks that name the suite test draw its first instance's formula and the mean of its instances. Codes F228–F230, S426, S427, W513. | Probes, detectors and collimators are tested one by one, and the physicist should not copy a test per part or lose the per-part history. Expanding from the snapshot keeps every consumer on the ordinary row path and keeps old sessions reproducible. | 2026-11-20 |
| D120 | The file and function reference is part of the architecture documentation but lives beside this file, in `docs/architecture/` (one file per area, a section per folder, a subsection per source file with a member table of inputs, outputs and behaviour); §14 here is the map. One file would be about 3.5 MB, too large to read by section, to diff or to render. The reference describes the code as it is and carries no rules; rules and decisions stay in this file, and the class-level narrative stays in CODEBASE.md. An agent that adds, removes or renames a file or a public member updates that file's subsection in the same change. |
| D121 | **Style is a third appearance axis, built from material tokens.** Settings › Appearance › Style (Modern, Glass, Skeuomorphic, High Contrast, Flat, Classic, Soft, Bold) is separate from Mode and Colours. A style is a `StyleRecipe` in code that sets *material tokens* as mixes of the theme's colour tokens; `UiStyleService` installs them at start-up (`App.Initialize`) and `ThemeService` rebuilds them inside the theme overlay, so one dictionary swap serves a change of Mode, Colours or Style. Rules: a style never names a colour of its own, never changes a colour token, a size, spacing or type (edges stay 1 px; heavier lines are inset shadows), and menus and tooltips stay opaque; views and `Controls.axaml` use material tokens for surfaces, edges and dividers. ShadUI controls take the tokens through styles placed first in `Controls.axaml`. Rejected: a copy of `Controls.axaml` per style (drift), styles inside theme JSON (couples look to palette and cannot hold gradients or shadows), another control library per style (layout would move). A recipe is written once for every colour family, so `Legibility.Guard` moves a surface back toward Modern's colour wherever a palette would otherwise leave text, a status colour or a field's boundary under WCAG contrast: a style may change how things look, never whether they can be read. Styles with a shadow outside a panel's edge (Soft, Bold) add a small style sheet (`Styles/StyleSheets/`) that stops panels clipping. Density (Comfortable / Compact, `UiDensityService`) is a separate setting because it is the only one allowed to change sizes: an overlay of a fixed list of size tokens. Tests hold the rules: Modern equals the old tokens, a style changes materials only, no control moves on any page in any style, and text and field boundaries keep WCAG contrast in every style × colour family (`UiStyleServiceTests`). Plan: project docs `claude/ui-styles-plan.md` and `claude/ui-styles-implementation-plan.md`. |

| D122 | **Phantom analysis of real series** (ADD-015) lives in `Olympus.PhantomQa`, a library that references `Olympus.Simulation` for the phantom models and the Ground truth measures and has no UI, database or DICOM dependency: the app hands it decoded slices (`QaSeries`, built by `PhantomQaSeries` from the viewer's frames). An analyzer (`IPhantomAnalyzer`) takes study-level inputs by role (CT: one axial series; the ACR MRI phantom will take a localizer and two series), finds the phantom and returns stations, ROIs and `QaMetric`s. The ACR CT analyzer fits one `PhantomPlacement` per module and runs `TruthRois` and `AcrCtMetrics` unchanged with no reference; a reversed phantom is handled by turning the volume end over end (`CtVolumes.Reverse`), not by extending `PhantomPlacement`. On real scans three measures differ from the simulator's: the bar-pattern ring is measured (the built-in model's 50 mm is 70 mm on the real phantom), limiting resolution is phase-free (each pattern's fundamental at its own frequency, Rose-type 3σ), and the wire count is a suggestion confirmed by eye; the d′ rows, which need the noise-free reference, are left out. `Truth/` and `Criteria/` stay in `Olympus.Simulation` (its kernel calibration uses them; moving them would make a reference cycle). Results of a saved series are kept as `phantom-analysis.json` in its folder (no schema change; backed up and deleted with it); analysis ROIs are `Annotation.IsTransient` and never saved until Keep ROIs. | One measurement code path for simulated and real images; the library stays testable without the app (painted phantoms at known poses, `AcrCt464Synthetic`) and checked on real scans by an opt-in test (`PhantomAnalysisRealDataTests`). | 2026-11-25 |
| D123 | **ACR MRI large phantom analysis and modality criteria** (ADD-015 Phase 4). `AcrMriLargeAnalyzer` (`Olympus.PhantomQa/Mr/`) takes the 11-slice axial series plus the same study's sagittal localizer (found by `PhantomQaSeries.IsSagittalLocalizer`; the length row is Missing without it) and follows the ACR Phantom Test Guidance (2005) methods literally: edges at half the water signal, slice thickness 0.2·t·b/(t+b) from the two ramps (each the median of its bright rows: the narrow insert rings row to row), slice position as the signed bar difference judged on its size (the bars split at the phantom's centre line, so a bar too short to find is Missing, never the other bar read twice), PIU and ghosting from the guidance's ROIs on slice 7; high-contrast resolution and low-contrast spokes are confirm-by-eye rows. Criteria tables carry a `Modality` (`CriteriaTables.ForModality`), so the Ground truth tab lists only CT tables and the QA tab lists the tables of the analyzer's modality; `acr-mri-2005` has two protocol families (below 3 T, 3 T) with every limit cited to its guidance page, and the family is guessed from the field strength. Enhanced multi-frame files are read per frame by `EnhancedGeometry` inside `PhantomQaSeries` and the QA tab's ROI drawing, not in the viewer core (which still reads top-level tags only). A multi-echo series keeps its last echo (the guidance reads the T2 series on echo 2); a non-finite measurement is Missing, not judged. Analyzer windows can come from the result (MRI levels depend on the scan). | The guidance's own method gives numbers a physicist can check against the paper procedure, even where a smarter edge finder would read the dim end of a 3 T phantom differently; the viewer core keeps one geometry path until enhanced files are supported there too. | 2026-11-26 |
| D124 | **Custom preshielding is credited to the lead line by equal transmission** (A14-21, review decision N8; WP-01a/01b). The Custom preshielding of a primary barrier is typed in mm of the barrier's own material; the barrier line subtracts it as such, and the lead-equivalent line subtracts the lead thickness of equal transmission by the same call's fits (`ArcherCalculator.EqualTransmissionCustomLeadCredit`): 30 mm concrete at 80 kVp = 0.33 mm Pb. Before, the typed mm were subtracted as mm of lead. Table preshielding (NCRP 147 Table 4.6) is unchanged for every material (decision N7). Saved values are never rewritten by the fix: the lead-equivalent review list shows them, displays and reports print the corrected value with the value when approved, and Recalculate corrects drafts with an audit row. |
| D125 | **A lead specification on a non-lead barrier holds at the design energy** (M07-1/M07-2/M07-4, review decision N1; WP-01c). "2 mm Pb" written on a concrete, gypsum, steel, glass or wood barrier is a lead-equivalent requirement, not lead lining: one shared conversion (`LeadSpecification`) takes it to the wall material at the design energy (equal transmission) and that thickness to the check energy, for the point result, "Meets required" (the design's required lead equivalent of a non-lead barrier goes the same way), the survey planner and the void threshold. The design energy (`DesignEnergy.For`) is the data the design was calculated with: radiographic Table A.1 at exactly `BeamKvp` (no snapping or fallback), else the workload-distribution fit, primary or secondary by the barrier's type, as `ArcherCalculator.GetFit` chooses them; CT the CT-scatter fit at a CT kVp the method offers (else Table A.1 at it), as `CtShieldingCalculator` chooses it; nuclear medicine each nuclide of the barrier's included source locations that contribute dose, the most demanding (thickest wall) governing and named. No design energy, or no data at either energy, makes the point Incomplete with the missing data named; the raw number is never used. A Lead barrier and a specification in mm of the wall material are unchanged. Table A.1 rows without lead (40, 45 kVp) fall back to 50 kVp, never the 35 kVp molybdenum row. Saved records are never rewritten: a Complete or Signed verification shows its stored results when opened (it was re-evaluated on opening before) with a notice naming the results that saving or amending would change, a Draft recalculates with a one-line notice when the rule changed a result, and the lead-equivalent review lists the Complete or Signed verifications whose barrier result the rule changes, stored beside new (a deep copy evaluated in memory), wrong passes first, counted in the banner, read-only; amended or unaffected records drop out. |
| D126 | **Thickness text is read strictly** (A15-02; WP-07b). `ThicknessParser` reads a free-text thickness (barrier Existing, Specified, Required (designer); verification Specified) as: a number in ASCII digits (optional whole number and fraction; a comma before exactly three digits, "1,500", is unreadable, "1,5" stays 1.5), then an optional unit (mm, cm, m, in, in., inch, inches, or an inch mark ", '', ″, ”) that a non-letter or the lead group must follow, then the optional lead group directly after it: "Pb" or "lead" and their "eq" / "equivalent" forms ("PbEq", "Pb-eq", "lead equivalent"), bare or in round or square brackets, the only thing that makes it a lead equivalent. Unreadable, never a silent number ("can't read the unit in '<text>'"): a letter or mark after the number that is no unit ("8 CMU" was 80 mm, "1.5 metres" 1500 mm, "6 masonry" 6000 mm, "6 (in)", "6 - in"); a foot mark ("6'", "6′"); other letters starting with pb/lead directly after the unit ("1.5 mm Pbx", "15 mm leaded glass", "15 mm lead-lined plasterboard"); any word starting with "pb" later in the text ("1.5 mm concrete Pb", "1.5 mm, Pb", "1.5 mm gypsum, Pb-lined", "1.5 mm concrete PbE") or "lead" as a word of its own there. Trailing text holding another number is unreadable ("more than one number in '<text>'"). "Pb" or "lead" inside another word later in the text ("2 in gypsum, lead-lined door") is ignored, so that reads as not lead. A bare number is mm only when nothing but the lead group follows it. TryParse never throws. The reason reaches the existing-thickness detail, the outside design's problem and the verification and planner Incomplete reason. The old reader stays as `LegacyThicknessParser` (internal, never used to calculate; the review treats its exceptions as unreadable) so `ThicknessTextReview` can find saved text read differently ("thickness text re-read", computed, never stored): a design that is not a draft shows and prints "Thickness text re-read <date> (software correction): '<text>' was read as <old>, now <new or unreadable>"; such designs and Complete or Signed verifications are listed on the lead-equivalent review under their own section and counted in the banner; a stored verification result is not re-evaluated; drafts just use the rule. Scan of the user's newest backup copy before merging: 38 stored texts, none read differently. |
| D127 | **An Approved shielding design is locked, and a verification keeps the floor plan it was surveyed on** (M03-2, review decision N2; WP-03e). `ShieldingManager.UpdateDesign` refuses a design whose *stored* status is Approved (checked inside its transaction; `ApprovedLockMessage`); the editor opens it read-only with New Revision, and refuses to save before it rewrites the floorplan files if the design was approved meanwhile. `NewRevision` copies the design and its barriers to a Draft numbered one above the highest revision of the unit's designs with that name, with its own copies of the floorplan image, imported drawing and inserted images (the editor rewrites a design's files in place, and deleting a design deletes its files), in one transaction with one Created audit row naming the source revision. `ReturnToDraft` (administrators, a reason, the Shielding page's design "…" menu) is the only way back; audited as Status Approved → "Draft (reason: …)". Setting Approved from Draft or In Review is unchanged; Approved → Archived is `ArchiveDesign` (status only, audited, the design's "…" menu), and an Archived design is locked like an Approved one (`IsLockedStatus`; Return to Draft takes either back). An Approved or Archived design can't be deleted, alone or with its unit ("Return it to Draft first…", `EnsureNoLockedDesigns` in `EquipmentManager.DeleteUnit`); demonstration data removal sets its own marked designs to Draft first, in the transaction that unsigns its verifications. `RecalculateLeadEquivalents` was already Draft-only. Existing Approved designs are locked from now on; nothing is rewritten. `ShieldingVerifications.FloorplanSnapshot` (the one new column; JSON of the design's `FloorplanData` and `FloorplanImagePath`, `VerificationFloorplanSnapshot`) is written on create and on every save while unsigned, kept by amendments, and stored by `Sign` when missing; a Complete or Signed verification's report and editor draw from it ("Floorplan as surveyed"; `DrawnFor`), a Draft's draw today's design with the note. A row without one (saved before) draws today's design with "Plan as of today's design: …". The snapshot owns its images: the floorplan image, imported drawing and inserted images are copied into `Assets/Shielding/Verifications/<id>/floorplan-<n>/` (`VerificationFloorplanFiles`; inside the photo folder, so backups carry them and deleting an unsigned verification removes them), each unsigned save copies afresh and removes the earlier copies (a write that doesn't commit removes what it copied, `PendingCopies`), and a signed verification's copies are never touched. The verification editor draws the snapshot for a Complete or Signed verification and today's design for a Draft. Synced as plain data (catalogue note). Why: editing a design changed the drawing on a signed verification's report, against D24 and D7. A copy-on-revise keeps the approved record intact while letting work continue; storing paths, not image bytes, keeps the column small and follows how `FloorplanData` already stores its files. |
| D128 | **A daily QC check has working days** (M05-2, review decision N5; WP-16). `QcChecks.WorkingDays` (the one new column; mask in §5.3, `QcWorkingDays`) holds a daily check's working days, Monday to Friday by default; a weekly check stores every day and ignores it. A day that is not a working day is never due (`QcDueState.NotDue`, "Not due today") and never missed; the daily missed rule looks at the previous working day (`QualityControl.PreviousDay`), not yesterday, in `DueFor`, `Summary` and the day grid (`QcDayGrid.Cells` puts the Missed mark on that day, leaves other non-working days empty as `QcMark.NotWorkingDay`, and the row shades them, `QcDayCell.IsOffDay`). A check with no working day can't be saved ("Choose at least one working day."). The check editor shows seven day toggles for a daily check; a change is audited (field `WorkingDays`, as text: "Monday to Friday", "Every day", "Mon, Sat"). The upgrade adds the column with every day, then gives the existing daily checks Monday to Friday (N5's default, a visible change the user approved) in the same transaction, only when the column is added; this is not audited (an upgrade step, like the Uid backfill). The mask is not dated: changing a check's working days also changes how its past days are shown (the grid's shading and empty days, and which day the missed rule looks back to), records themselves are untouched. A daily check read with no day in its mask (a row from sync or an import; the editor refuses one) is treated as Monday to Friday. The check editor starts a weekly check's toggles at Monday to Friday, so turning it daily never saves every day by accident. Synced as plain data (catalogue note); `SyncSchema.Version` 6 → 7. Why: a daily check was "Missed yesterday" every Sunday and Monday while the grid shaded weekends. | 2026-11-26 |
| D129 | **The test designer validates after a short pause, not on every keystroke** (A22-08, A22-20, A22-24, A23-06; WP-22a). An edit is still written, snapshotted for Undo and autosaved on every keystroke (D59 unchanged), but the whole-suite validation runs on the UI thread 300 ms after the last edit (`SuiteDraftViewModel.ValidationDelay`, timer from `ValidationTimerFactory`, set by the app; null in tests, which validate at once). `SuiteDraftViewModel.EnsureValidated()` validates at once when an edit is waiting: the page calls it on every screen change, in the leave check, before Publish (after the flush; `PublishSuiteViewModel` also validates the saved draft itself), in the preview pane and before Try This Draft On Unit, so nothing reads stale problems. Undo or Redo validates at once; `Stop` stops the timer and a late tick does nothing. The Input Pages card and the page editor it hosts refresh their list and Problems strips after the same pause (the editor's write still goes into the draft at once; closing the editor refreshes at once). The page's pending-edits flag reads a cheap "edits since the baseline" flag (`HasEditsSinceBaseline`); only the leave check compares the definition's JSON (`HasPendingEdits`). `SuiteDraftViewModel.EditCount` (every edit and every Undo or Redo) keys the scope view model's cache of the layer's resolved suite and pages. One pause runs one validation: the test form, the Input Pages card and a base page's editor filter the draft's own `Problems` (`CurrentProblems`; the draft hands the form its problems after each validation) instead of validating the suite again; only a layer page's editor, checked in a working definition of its own, still validates itself. The test form's live preview also refreshes after the pause (sample values typed into it are kept). The test form and page editor hand their formula editors the same `ValidationContext` while nothing structural changes (`PageEditorViewModel.Signature`: ids, labels, kinds, row shapes, choices, calculated formulas). | Measured (WP-20 baseline, X-ray room suite: 53 tests, 20 pages): a keystroke ran up to three full validations and two whole-suite serialisations, 126 to 181 ms; typing stuttered. A pause keeps one validation per burst of typing on the UI thread (no threading change, D48 reads stay as they are) and keeps the problems exact wherever they are read. | 2026-11-27 |

New decisions get the next number. A reversed decision stays in the table, marked *superseded by Dn*.

---

## 12. Known deviations and debt

Found by analysis on 7 Nov 2026. Fix when the area is next touched (with tests), then remove the row.

| Area | Deviation | Risk | Direction |
|---|---|---|---|
| Backups | Each backup's assets ZIP holds every verification photo again (phase 8, D27), so ten automatic backups keep ten copies. | Backup folder grows with photo count. | The asset backup (D30) now copies photos incrementally; drop them from the per-backup ZIP once a restore can take them from there. |
| Layering | `Floorplan`, `FloorplanItems`, `CalendarTask` (Models) use Avalonia types and `ObservableObject`; `GlobalSearch`, `TestSchedule` use `ExportService`. | Models can't be used without Avalonia; minor. | Accept for floorplan geometry; move `UnitLabel` into Models. |
| Size | No file is over 800 lines except `TestSessionEditorViewModel.cs` (~1.1 k lines, the editor class alone; the input page entry and the images are split out into the partial files `.Pages.cs` and `.Images.cs`, and its card, input, reading, walkthrough, symbol and instrument types each have their own file; the rest is left for the test suites work), but some classes still are, over several partial files: `FloorplanCanvas` with its renderer and palette (~1.9 k lines, four files), `ShieldingDesignEditorViewModel` (~1.5 k, six files; its method inputs and drawing import are child view models, the radiographic workload and the tools are not), `ShieldingVerificationEditorViewModel` (~1.0 k, five files), `AdminViewModel` (~0.9 k, five files), `EquipmentManagerViewModel` (~0.9 k, four files; its unit tabs are child view models). | Hard to change safely. | Split by responsibility when next extended, into child view models that hold no reference to their parent (as the unit tabs and `DrawingImportViewModel` are). |
| Duplication | `UnitReportsViewModel` and `UnitDesignsViewModel` carry the same keyed-load code (`SetUnit`, `Load`, `EnsureLoaded`, `Read`, about 55 lines). | A fix to the keyed-load rule must be made twice. | Extract a small helper when a third keyed tab appears. |
| Errors | `catch (Exception` remains in view models other than `UnitTestingViewModel` (36 counted by `DebtRatchetTests`, which may only fall). | Some failures there bypass `Try` / `Attempt`. | Convert them when the page is next touched; lower `catch-count.txt`. |
| Sync | The draft rule for shared input pages (highest revision wins, equal-revision difference is a conflict) is a requirement on the future sync client; sync is not built (S§8.3). | A client built without the rule loses a physicist's page data on a merge. | Stage 2b carries the rule as an acceptance test of the sync client (see the sync design note §8.7 and "Stage 2b spec must carry"). |
| Sync | `SimulatedStudies`/`SimulationReconstructions` are local-only by catalogue declaration only; no sync code reads `LocalOnlyRows` yet, and their `AuditLog` rows (group C) carry study names. | When the sync engine is built it must honour `LocalOnlyRows` for rows and their audit entries. | Implement in the sync push. |
| Layering | `Services/PageCsvRows.cs` uses `Olympus_2.ViewModels` (found 20 Nov 2026). | A service depends on a view model type. | Pass the rows in as a plain record. |
| Transactions | Saves made of several manager calls without one transaction: account + sites + release pin (`UserEditorViewModel.Save`), delete draft + create draft (New Draft From), task save + card move (review A20-03, A23-04, A19-01). | A failure in the middle leaves a half-written record and a retry that fails differently. | One manager method per user action, one transaction inside it (§6.3). |
| Editors | The shielding design editor still writes onto the live design before the save succeeds (review A19-03, A20-01; the site, unit, instrument and task editors now edit a copy, WP-06). | A refused or failed save leaves unsaved values on screen until a reload. | Edit a copy; apply it to the list object after the manager returns (WP-34c). |
| Sync | The sync catalogue's photo-path rules for sites and units describe the old photo file names (`<name>_<state>`, `<site id>_<serial>`); new photos are saved as `{Name}_{State}_{8 hex}.png` (sites) and `{SiteID}_{Serial}_{8 hex}.png` (units), and old files are not renamed (A19-02, WP-04). The catalogue was not changed. | A sync client that derives a photo's file name from the catalogue rule gets the wrong name for new photos. | Update the catalogue rule (site and unit) when the sync client is built. |
| Audit | Regulated records whose audit entry is thinner than the change: amended shielding verification readings, key images of a signed test, shielding design inputs (review A04-17, A04-23, A05-02). | The trail cannot show what an earlier signed version said. | Audit the old and new values (or keep the superseded rows) in the same transaction. |
| Duplication | The same code in several copies: the drag-start gesture (six views), the site picker (`ShieldingViewModel` and `EquipmentManagerViewModel`), the component and reference-model editors, the photon-transport loop (`MonteCarloScatter` and `DoseSimulation`), the per-`PropertyKind` rules (editor, JSON reader, validator), the QC status rule (three versions) (review A02-04, A19-04, A18-18, A13-03, A06-03, A04-12). | A fix must be made in each copy; some copies already disagree. | One shared helper, control or rule per item, when the area is next touched. |
| Speed | Formula text is re-parsed on every evaluation and the page dependency graph is rebuilt on every call; designer edits re-validate or clone the whole suite on the UI thread (review A07-01, A07-02, A20-04, A20-05, A22-24). | Typing lag in test entry and the test designer on large suites. | A parse cache keyed by formula text and a dependency-graph cache keyed by suite version. |
| Sync | Verification floorplan snapshot files are not carried by sync (paths under the verification's local id, `Verifications/<id>/floorplan-<n>/`, inside the `FloorplanSnapshot` JSON; D127); to be handled when the sync client is built. | A synced verification's report on another installation can't find the snapshot images (missing images are shown as missing). | Declare the snapshot's JSON paths with the verification's folder rule, as `FloorplanData`'s are (design F12). |

The full list behind these rows, with file and line, is the code review of 20 November 2026 (`docs/code-review-2026-11-20/README.md`).

---

## 13. Where new code goes

| Adding | Put it in | And |
|---|---|---|
| A domain concept with data | `Models/<Area>/` type + static manager owning its table(s) | `CreateTables` called from `DatabaseSchema.EnsureCreated`; `EnsureCanEdit` in writes; audit if regulated; migration test; glossary entry. |
| A column | The owning manager's `CreateTables` with `Db.HasColumn` + `ALTER TABLE` | Migration test. |
| A page | `ApplicationPageNames`, `XViewModel : PageViewModel`, `XView`, DI registration, `GoTo…` command | Add to `PageOpeningTests`; sidebar access rule. |
| A dialog | `XViewModel` + `XView`, registered by the page that opens it | Result via `Result` property. |
| A board (cards in columns) on any page | A `BoardViewModel` owned by the page or tab, shown by `Controls/BoardView`; cards and columns are `BoardCardViewModel` / `BoardColumnViewModel` filled by the owner | The board has no reference to its owner (D52): the owner sets `Move` and reloads after a move. Cards of calendar tasks come from `TaskCards`. Classes `Border.BoardColumn`, `Border.BoardCard`, `ListBox.BoardCards`; no per-view board styling. |
| A rule about task boards (who may move, what a column type does, archiving, valid columns) | `Models/Boards/BoardRules.cs` (pure) | Unit tests without a database; the SQL that mirrors a rule (`ArchivedSql`) gets a test that it agrees with the rule. |
| A write to a task or a board | `CalendarTaskRepository` (tasks) or `TaskBoardManager` (boards and columns), taking the acting `User` | Refuse client accounts first; tasks: administrators any, physicists their own; boards: administrators only. Audit in the same transaction. |
| A page or tab load | `Loading.Run(what, read, apply)` in the view model | `LoadErrorBanner` in the view; capture what the load is for, read what can change when the lambda runs (CODEBASE.md §14.1). |
| A command that writes | `Try` / `Attempt` (`TryAsync` / `AttemptAsync` for awaited work) | A fallback sentence for the user; no `catch (Exception` of your own. |
| A message for the user or the log | `NotifyUser` for a toast; `LogService` for a line in the log | No `Console.WriteLine`. |
| A new list | `BulkObservableCollection<T>` and `ReplaceAll` | One change notification per reload. |
| A new child view model | A class with no reference to its parent (D52) | Values and delegates through the constructor; its own `Loading` and banner. |
| A PDF/CSV/export | `Services/` with a plain data record as input | Save through `ExportService`. |
| A calculation | Pure static class in `Models/` or `Services/` with unit tests | No UI or database dependency. |
| Image maths or DICOM reading | Pure code in `Models/Imaging/`; fo-dicom calls only in `Services/Dicom/` | Test with `SyntheticDicom` datasets, never real patient files; heavy work off the UI thread. |
| A DICOM Viewer ribbon group | Its commands and layout in `ViewModels/ViewerRibbonLayout.cs`; the group control is `RibbonGroup` (`Controls/`) | Commands must exist on `DicomViewerViewModel`; add the tab or group to `ViewerRibbonLayout`, not to the page XAML. |
| A ribbon on another page (Test Suites, Report Templates) | `RibbonGroup` (`Controls/`) and the ribbon styles in `Styles/Controls.axaml`; the fixed groups in the page's view (D80) | Every ribbon button has an icon and a label; commands exist on the page's view model; no second ribbon control. |
| A DICOM Viewer dropdown | A control in `Controls/` (as `SeriesPicker`), its flyout using the `FlyoutPresenter.Dropdown` style (`Styles/Controls.axaml`) | Presentation only; its rows are view-model records (`SeriesPickerRow`). |
| A secondary window that shows a page's view model | A window in `Views/` (as `ViewerSidePanelWindow`) given the page's view model | The window never disposes the view model; the page closes it when disposed or when it leaves the screen (D37). |
| A test method | `TestMethods` + `TestEvaluator` | Evaluator tests. |
| A formula function | `FormulaFunctions` | A row in `docs/formula-language.md` §3 / §3.1 (`FormulaGuideTests` enforce both directions) + formula tests. |
| A math layout node | `MathLayout` + `FormulaTypesetter` + `MathRenderer` | Typesetter and renderer tests. |
| Real tests for a unit modality | A suite draft on the Test Suites page, then publish and add to a release | Keep test `id`s stable; legacy `TestProtocols/<file>.json` only feeds the seed and fallback. |
| Suite code (lifecycle, resolution, validation, releases, seed, for-each expansion in `ForEachExpander`) | `Models/Testing/Suites/`; table-agnostic versioning in `Data/VersionedStore.cs` | `EnsureCanEdit` in writes, audit, validator codes tested, no UI dependency. |
| Test Suites page UI | `ViewModels/Designer/TestSuitesViewModel.cs` + `ViewModels/Designer/*`, views in `Views/Designer/` (the page itself is `Views/TestSuitesView.axaml`) | Child view models take values and delegates (D52); page in `PageOpeningTests`. |
| An input page (a table or cells a physicist fills in) | Model, `PageEvaluator`, `PageClipboard` and `MeterImport` in `Models/Testing/Suites/`; the page editor in `ViewModels/Designer/` + `Views/Designer/`; entry in `InputPageEntryView` | The paste parser and the meter import are pure; page values live in the flat `TestResult.Inputs` keys (`PageKeys`, D72); tests as listed in the input pages spec. |
| A test designer pane or editor | A view model in `ViewModels/Designer/` owned by `SuiteDraftViewModel` (or the page), its view in `Views/Designer/` | Edits go through `DraftEditorViewModel<T>` (snapshot undo, autosave, save on leave, D59); validate on the UI thread after the 300 ms pause (`SuiteDraftViewModel.ValidationDelay`), and call `EnsureValidated()` before reading `Problems` right after an edit (D129); draft edits are not audited. |
| A draft editor for another versioned definition (as the report designer is for test report templates) | `DraftEditorViewModel<T>` over `VersionedStore`, wrapped by a draft view model that implements the editor's host interface (`TemplateDraftViewModel` / `ILayoutHost`) | Same save-on-leave rule (D59), including a static `FlushOpenDraft()` called from the exit handler; edits as pure functions that return a new definition (D67). |
| Report designer UI | `ViewModels/Reporting/ReportTemplatesViewModel.cs` + `ViewModels/Reporting/*`, views in `Views/Reporting/` (the page itself is `Views/ReportTemplatesView.axaml`), canvas in `Controls/BlockCanvas*.cs` | Child view models take values and delegates (D52); one generic properties form from `BlockCatalogue`, no form per block type (D67); page in `PageOpeningTests`. |
| A layout edit (insert, move, remove, a property, page or style setting) | A pure function in `Models/Reporting/LayoutEditor.cs` returning a `LayoutEdit` | Placement rules come from `BlockCatalogue`; never mutate the layout in a view model or the canvas (D67). |
| A file that moves suites, templates or releases between installations | A reader and writer next to the model (`SuiteJson`, `TemplateExchange`, `ReleaseBundle`), wrapped by `ExportEnvelope`; the commands in the list or releases view model, the pickers in the view | Strict reader with JSON paths, imports create drafts only, pictures stored before the draft is saved, versions named by content hash in a bundle (D66). A new property goes into the reader's key list as well as the writer. |
| A block type | One `BlockCatalogue` entry (`Models/Reporting/BlockCatalogue.Entries.cs`) and one `IBlockRenderer` listed in the `All` of a block renderer file in `Services/Reporting/Blocks/` | Tests for the renderer and the validator. Nothing else changes: the validator, palette, properties, diff and import read the catalogue. |
| A report token | The name in `ReportTokenNames.All` (`Models/Reporting/ReportTokenNames.cs`) and its value in `ReportContext`, filled by `ReportContextBuilder` only when a block needs it (`Services/Reporting/`) | A test that the name expands; `ReportTokenNames` reports an unknown name with its closest known one. |
| A dialog shown to a signed-in user about their own tests (as the release notes panel) | `XViewModel` + `XView` in `ViewModels/` and `Views/`, opened from `MainViewModel` after sign-in | Read-only apart from the user's own marker (`UserReleaseNotices` through `ReleaseManager`, D60); not administrator-only, not audited. |
| A read-only view of a suite for physicists (View Suite) | `SuiteViewerViewModel` + `SuiteViewerView`, opened from the unit's Testing tab (`UnitTestingViewModel`) | Resolve through `ReleaseManager` / `SuiteResolver`; no writes; clients see nothing new. |
| A new Test Suites page tab or a typeset formula | A tab in `Views/TestSuitesView.axaml`; formulas drawn with `Controls/MathBlock` from `FormulaTypesetter` | Never a second formula parser (D55). |
| Simulation physics, geometry, materials, phantoms or a CPU operator | `Olympus.Simulation/<Area>/` (pure; no Avalonia, SQLite or fo-dicom) | Tests in `Tests/Olympus.Simulation.Tests`; slow physics checks `[Fact(Explicit = true)]` in `*Physics*` classes; files ≤ 800 lines, no `Console.WriteLine` (D87). |
| A reference-data table for the simulation (cross-sections, spectra) | A generator under `tools/` writing an embedded resource with a SHA-256; raw downloads outside the repo | Cite the source in `Olympus.Simulation/Reference/Sources.cs`; a determinism test (D88). |
| A phantom analysis (a new QA phantom or modality) | An `IPhantomAnalyzer` in `Olympus.PhantomQa/<Modality>/`, registered in `PhantomAnalyzers.All`; criteria as JSON beside the CT tables | Pure (no Avalonia, SQLite or fo-dicom; slices come in as `QaSeries`); tests in `Tests/Olympus.PhantomQa.Tests` on painted phantoms at known poses, and an opt-in real-scan test; the DICOM Viewer's QA tab picks it up by modality, and its criteria table carries that modality (D122, D123). |
| A built-in synthetic phantom or simulated unit | Embedded JSON under `Olympus.Simulation/Resources/phantoms/` or `units/`, registered as `key@version` | Never change a released version: add `@2` (D89). |
| A CT simulation stage or recipe | `Olympus.Simulation/Pipeline/` | Key the stage by exactly its inputs (D92); tests use fake operators. |
| Photon transport (Monte Carlo scatter, dose tallies, smoothing, the stopping rule) or a scatter model | `Olympus.Simulation/Physics/Transport/`; kernel scatter and the scatter correction in `Physics/Ct/` (`KernelScatter*`, `ScatterCorrection`) | Explicit `*Physics*` checks against a published value or an independent run (D94); a change to the stopping rule or interpolation re-runs the noise-proxy test (`Phase5ScatterNoiseProxyTests.cs`). |
| A simulation efficiency measure | Behind an option of the stage or operator it speeds up, on in a recipe only after its gate passes | An explicit accuracy-gate test in `Phase5Efficiency*.cs` with the measured saving, and a row in D96. |
| Writing simulated images | `Services/Dicom/DicomSimulationWriter.cs` only | Never `SeriesSaver`; every marker comes from `SimulationMarkers` (D93). |
| A Simulation page panel or study-screen part | A control in `Views/Simulation/Panels/` bound to `StudyScreenViewModel` (or one of its child view models), placed by each workspace view that shows it | Commands on `StudyScreenViewModel` and listed in `SimulationCommands`; `LayoutParityTests` and `StudyScreenLayoutTests` pass in every workspace (D103, D107). |
| A simulation workspace | `ViewModels/Simulation/Workspaces/XWorkspaceViewModel : WorkspaceViewModel` (presentation state only) and `Views/Simulation/Workspaces/XWorkspaceView` with a `Decorator` named `ViewerSlot` | A `SimulationLayout` value with its label and description; add it to `LayoutParityTests.BuiltLayouts` (parity, layout and leak tests); follow the study only while on screen (D103, D104). |
| A GPU operator (the twin of a CPU operator) | `Olympus.Simulation.Gpu/Operators/XGpu : GpuOperator<IX>`, its WGSL in `Olympus.Simulation.Gpu/Shaders/`; swapped in by `GpuDeviceFactory.Operators` | The CPU operator's name and version; every GPU call through `Run` (holds the device, falls back to the CPU twin on a lost device) and anything the shader does not cover through `OnCpu`; an explicit parity test in a `*GpuTests` class against the CPU twin, through `GpuTestDevice` (D108, D110). |
| Anything about the app's GPU (the probe, the compute choice, the GPU's state) | `Services/Simulation/ComputeSetup.cs`; Settings › Compute in `ViewModels/SettingsViewModel.Compute.cs` | Never probe on the UI thread; keep the timeout and the crash sentinel (`DeviceProbe`, D109); tests use `ComputeSetup.UseForTests` with a fake probe. |
| A view that moves between parents (as the hosted viewer between workspaces) | Change what it hides while it is in no parent, or replace a part that was hidden in place when it moves (`DicomViewerView.MoveOutOf`) | A `WeakReference` leak test that draws each step (`CaptureRenderedFrame`) and keeps hidden parts hidden until the old views are collected (D104). |
| Anything that changes this file's rules | This file + a decision record row | Say so in the plan. |

---

## 14. File and function reference

Every source file of the solution is described in `docs/architecture/`: an overview of the file, then a table with one row per type, method, command, event handler and property with logic, giving its inputs, its output and what it does. A view (`.axaml`) is described as a screen: its regions, controls, bindings and user actions. Test files list each test with what it arranges and asserts.

Written from the source at commit `0d8c37f` (version 2.9.3, 20 November 2026): 1,714 files. Keep it true as D120 says. Start at [docs/architecture/README.md](docs/architecture/README.md), which lists every file.

### 14.1 How it is organised

| Level | Holds |
|---|---|
| One file per area (`01-…md` to `12-…md`) | A layer of the desktop project, a library, or a test project. |
| `##` section | One source folder. Starts with a table of its files. |
| `###` subsection | One source file: path, line count, overview, member table. |

### 14.2 Areas

| Area | Reference file | Files | What is in it |
|---|---|---|---|
| Application shell, data layer and styles | [docs/architecture/01-app-shell-data-styles.md](docs/architecture/01-app-shell-data-styles.md) | 25 | Program entry, `App`, fonts, `ViewLocator`; `Data/` (the `Db` helper, schema creation and migration, `GlobalConfig`, lookup tables, `VersionedStore`); `Factories/PageFactory`; the theme tokens and control classes in `Styles/`. |
| Custom controls | [docs/architecture/02-controls.md](docs/architecture/02-controls.md) | 57 | Reusable Avalonia controls: the floorplan canvas and renderer, DICOM image canvas, formula editor and math renderer, block canvas, board view, ribbon groups, pickers, banners and attached behaviours. |
| Models and managers | [docs/architecture/03-models.md](docs/architecture/03-models.md) | 168 | Domain types and the static managers that own the SQL: sites and units, accounts and access, reference data, calendar and boards, QC, dosimetry, shielding, imaging, report templates, simulation records, test sessions, test suites and the formula engine. |
| Services | [docs/architecture/04-services.md](docs/architecture/04-services.md) | 107 | Cross-cutting and platform work: backups, logging, crash handling, exports and PDF reports, shielding calculators, DICOM reading and anonymising, image rendering, report rendering from templates, and the simulation job runner and stores. |
| View models | [docs/architecture/05-viewmodels.md](docs/architecture/05-viewmodels.md) | 235 | One view model per page, tab, pane and dialog: page state, commands, validation and dialog wiring. Sub-folders: `Boards`, `Designer` (Test Suites), `Reporting` (Report Templates), `Simulation`. |
| Views | [docs/architecture/06-views.md](docs/architecture/06-views.md) | 301 | The XAML of every window, page, pane and dialog with its code-behind. Each `.axaml` entry describes the screen: its regions, controls, bindings and user actions. |
| Olympus.Simulation (pure simulation library) | [docs/architecture/07-simulation-library.md](docs/architecture/07-simulation-library.md) | 154 | Geometry, materials and cross-sections, phantoms, rasterisation, CT and X-ray physics, photon transport, reconstruction kernels and iterative methods, the acquisition pipeline, ground truth and pass criteria. No Avalonia, SQLite or fo-dicom. |
| Olympus.Simulation.Gpu (WebGPU back end) | [docs/architecture/08-simulation-gpu.md](docs/architecture/08-simulation-gpu.md) | 19 | The WebGPU device, probe and factory, the GPU twins of the CPU operators and their WGSL shaders. |
| Sync service, sync contracts and tools | [docs/architecture/09-sync-and-tools.md](docs/architecture/09-sync-and-tools.md) | 29 | The shared sync contracts, the ASP.NET Core sync service (accounts, endpoints, row and file storage, backup job) and the data generators under `tools/`. |
| Tests: Olympus_2.Tests | [docs/architecture/10-tests-olympus2.md](docs/architecture/10-tests-olympus2.md) | 495 | The desktop app test project: one row per test and helper, with what each arranges and asserts. |
| Tests: Olympus.Simulation.Tests | [docs/architecture/11-tests-simulation.md](docs/architecture/11-tests-simulation.md) | 118 | The simulation library test project. |
| Tests: Olympus.SyncService.Tests | [docs/architecture/12-tests-syncservice.md](docs/architecture/12-tests-syncservice.md) | 6 | The sync service test project. |

### 14.3 Folders

Each folder is a `##` section of its area file.

#### 14.3.1 Application shell, data layer and styles

| Folder | Files | Lines |
|---|---|---|
| [`(repository root)`](docs/architecture/01-app-shell-data-styles.md#repository-root) | 5 | 340 |
| [`Data`](docs/architecture/01-app-shell-data-styles.md#data) | 17 | 1,788 |
| [`Factories`](docs/architecture/01-app-shell-data-styles.md#factories) | 1 | 10 |
| [`Styles`](docs/architecture/01-app-shell-data-styles.md#styles) | 2 | 2,646 |

#### 14.3.2 Custom controls

| Folder | Files | Lines |
|---|---|---|
| [`Controls`](docs/architecture/02-controls.md#controls) | 57 | 9,962 |

#### 14.3.3 Models and managers

| Folder | Files | Lines |
|---|---|---|
| [`Models`](docs/architecture/03-models.md#models) | 34 | 7,441 |
| [`Models/Audit`](docs/architecture/03-models.md#modelsaudit) | 1 | 148 |
| [`Models/Boards`](docs/architecture/03-models.md#modelsboards) | 4 | 600 |
| [`Models/Dosimetry`](docs/architecture/03-models.md#modelsdosimetry) | 3 | 612 |
| [`Models/Imaging`](docs/architecture/03-models.md#modelsimaging) | 16 | 2,922 |
| [`Models/Qc`](docs/architecture/03-models.md#modelsqc) | 3 | 655 |
| [`Models/Reporting`](docs/architecture/03-models.md#modelsreporting) | 14 | 3,452 |
| [`Models/Shielding`](docs/architecture/03-models.md#modelsshielding) | 3 | 1,402 |
| [`Models/Simulation`](docs/architecture/03-models.md#modelssimulation) | 15 | 2,126 |
| [`Models/Testing`](docs/architecture/03-models.md#modelstesting) | 14 | 3,087 |
| [`Models/Testing/Suites`](docs/architecture/03-models.md#modelstestingsuites) | 36 | 7,897 |
| [`Models/Testing/Suites/Formulas`](docs/architecture/03-models.md#modelstestingsuitesformulas) | 25 | 6,165 |

#### 14.3.4 Services

| Folder | Files | Lines |
|---|---|---|
| [`Services`](docs/architecture/04-services.md#services-1) | 46 | 9,487 |
| [`Services/Dicom`](docs/architecture/04-services.md#servicesdicom) | 18 | 2,992 |
| [`Services/Imaging`](docs/architecture/04-services.md#servicesimaging) | 8 | 1,140 |
| [`Services/Reporting`](docs/architecture/04-services.md#servicesreporting) | 8 | 1,469 |
| [`Services/Reporting/Blocks`](docs/architecture/04-services.md#servicesreportingblocks) | 7 | 1,321 |
| [`Services/Simulation`](docs/architecture/04-services.md#servicessimulation) | 20 | 4,149 |

#### 14.3.5 View models

| Folder | Files | Lines |
|---|---|---|
| [`ViewModels`](docs/architecture/05-viewmodels.md#viewmodels) | 130 | 28,632 |
| [`ViewModels/Boards`](docs/architecture/05-viewmodels.md#viewmodelsboards) | 5 | 1,275 |
| [`ViewModels/Designer`](docs/architecture/05-viewmodels.md#viewmodelsdesigner) | 43 | 11,093 |
| [`ViewModels/Reporting`](docs/architecture/05-viewmodels.md#viewmodelsreporting) | 11 | 3,159 |
| [`ViewModels/Simulation`](docs/architecture/05-viewmodels.md#viewmodelssimulation) | 39 | 7,086 |
| [`ViewModels/Simulation/Workspaces`](docs/architecture/05-viewmodels.md#viewmodelssimulationworkspaces) | 7 | 685 |

#### 14.3.6 Views

| Folder | Files | Lines |
|---|---|---|
| [`Views`](docs/architecture/06-views.md#views-1) | 138 | 16,377 |
| [`Views/Boards`](docs/architecture/06-views.md#viewsboards) | 4 | 379 |
| [`Views/Designer`](docs/architecture/06-views.md#viewsdesigner) | 66 | 5,661 |
| [`Views/Reporting`](docs/architecture/06-views.md#viewsreporting) | 10 | 699 |
| [`Views/Shared`](docs/architecture/06-views.md#viewsshared) | 6 | 765 |
| [`Views/Simulation`](docs/architecture/06-views.md#viewssimulation) | 20 | 1,540 |
| [`Views/Simulation/Panels`](docs/architecture/06-views.md#viewssimulationpanels) | 43 | 1,852 |
| [`Views/Simulation/Workspaces`](docs/architecture/06-views.md#viewssimulationworkspaces) | 12 | 1,302 |
| [`Views/Simulation/Workspaces/Notebook`](docs/architecture/06-views.md#viewssimulationworkspacesnotebook) | 2 | 250 |

#### 14.3.7 Olympus.Simulation (pure simulation library)

| Folder | Files | Lines |
|---|---|---|
| [`Olympus.Simulation/Compute`](docs/architecture/07-simulation-library.md#olympussimulationcompute) | 6 | 548 |
| [`Olympus.Simulation/Criteria`](docs/architecture/07-simulation-library.md#olympussimulationcriteria) | 1 | 167 |
| [`Olympus.Simulation/Geometry`](docs/architecture/07-simulation-library.md#olympussimulationgeometry) | 4 | 494 |
| [`Olympus.Simulation/Io`](docs/architecture/07-simulation-library.md#olympussimulationio) | 4 | 518 |
| [`Olympus.Simulation/Materials`](docs/architecture/07-simulation-library.md#olympussimulationmaterials) | 6 | 535 |
| [`Olympus.Simulation/Numerics`](docs/architecture/07-simulation-library.md#olympussimulationnumerics) | 2 | 160 |
| [`Olympus.Simulation/Phantoms`](docs/architecture/07-simulation-library.md#olympussimulationphantoms) | 6 | 633 |
| [`Olympus.Simulation/Phantoms/BuiltIns`](docs/architecture/07-simulation-library.md#olympussimulationphantomsbuiltins) | 2 | 320 |
| [`Olympus.Simulation/Phantoms/Generators`](docs/architecture/07-simulation-library.md#olympussimulationphantomsgenerators) | 8 | 566 |
| [`Olympus.Simulation/Physics/Ct`](docs/architecture/07-simulation-library.md#olympussimulationphysicsct) | 52 | 7,989 |
| [`Olympus.Simulation/Physics/Ct/ReconKernels`](docs/architecture/07-simulation-library.md#olympussimulationphysicsctreconkernels) | 12 | 1,858 |
| [`Olympus.Simulation/Physics/Transport`](docs/architecture/07-simulation-library.md#olympussimulationphysicstransport) | 15 | 2,802 |
| [`Olympus.Simulation/Physics/Xray`](docs/architecture/07-simulation-library.md#olympussimulationphysicsxray) | 3 | 327 |
| [`Olympus.Simulation/Pipeline`](docs/architecture/07-simulation-library.md#olympussimulationpipeline) | 11 | 1,962 |
| [`Olympus.Simulation/Random`](docs/architecture/07-simulation-library.md#olympussimulationrandom) | 1 | 157 |
| [`Olympus.Simulation/Raster`](docs/architecture/07-simulation-library.md#olympussimulationraster) | 4 | 595 |
| [`Olympus.Simulation/Reference`](docs/architecture/07-simulation-library.md#olympussimulationreference) | 6 | 779 |
| [`Olympus.Simulation/Truth`](docs/architecture/07-simulation-library.md#olympussimulationtruth) | 11 | 1,627 |

#### 14.3.8 Olympus.Simulation.Gpu (WebGPU back end)

| Folder | Files | Lines |
|---|---|---|
| [`Olympus.Simulation.Gpu`](docs/architecture/08-simulation-gpu.md#olympussimulationgpu) | 5 | 853 |
| [`Olympus.Simulation.Gpu/Operators`](docs/architecture/08-simulation-gpu.md#olympussimulationgpuoperators) | 9 | 1,496 |
| [`Olympus.Simulation.Gpu/Shaders`](docs/architecture/08-simulation-gpu.md#olympussimulationgpushaders) | 5 | 1,237 |

#### 14.3.9 Sync service, sync contracts and tools

| Folder | Files | Lines |
|---|---|---|
| [`Olympus.Sync.Contracts`](docs/architecture/09-sync-and-tools.md#olympussynccontracts) | 3 | 525 |
| [`Olympus.SyncService`](docs/architecture/09-sync-and-tools.md#olympussyncservice) | 4 | 152 |
| [`Olympus.SyncService/Accounts`](docs/architecture/09-sync-and-tools.md#olympussyncserviceaccounts) | 4 | 366 |
| [`Olympus.SyncService/Data`](docs/architecture/09-sync-and-tools.md#olympussyncservicedata) | 4 | 254 |
| [`Olympus.SyncService/Endpoints`](docs/architecture/09-sync-and-tools.md#olympussyncserviceendpoints) | 3 | 237 |
| [`Olympus.SyncService/Files`](docs/architecture/09-sync-and-tools.md#olympussyncservicefiles) | 2 | 121 |
| [`tools/FormFactorGen`](docs/architecture/09-sync-and-tools.md#toolsformfactorgen) | 1 | 100 |
| [`tools/IrStrengthCal`](docs/architecture/09-sync-and-tools.md#toolsirstrengthcal) | 3 | 450 |
| [`tools/XsecGen`](docs/architecture/09-sync-and-tools.md#toolsxsecgen) | 5 | 490 |

#### 14.3.10 Tests: Olympus_2.Tests

| Folder | Files | Lines |
|---|---|---|
| [`Tests/Olympus_2.Tests/Calculation`](docs/architecture/10-tests-olympus2.md#testsolympus_2testscalculation) | 12 | 2,640 |
| [`Tests/Olympus_2.Tests/Designer`](docs/architecture/10-tests-olympus2.md#testsolympus_2testsdesigner) | 57 | 10,006 |
| [`Tests/Olympus_2.Tests/Floorplan`](docs/architecture/10-tests-olympus2.md#testsolympus_2testsfloorplan) | 6 | 1,579 |
| [`Tests/Olympus_2.Tests/Imaging`](docs/architecture/10-tests-olympus2.md#testsolympus_2testsimaging) | 53 | 9,363 |
| [`Tests/Olympus_2.Tests/Infrastructure`](docs/architecture/10-tests-olympus2.md#testsolympus_2testsinfrastructure) | 5 | 639 |
| [`Tests/Olympus_2.Tests/Integration`](docs/architecture/10-tests-olympus2.md#testsolympus_2testsintegration) | 26 | 7,124 |
| [`Tests/Olympus_2.Tests/Perf`](docs/architecture/10-tests-olympus2.md#testsolympus_2testsperf) | 3 | 238 |
| [`Tests/Olympus_2.Tests/ReportDesigner`](docs/architecture/10-tests-olympus2.md#testsolympus_2testsreportdesigner) | 4 | 2,956 |
| [`Tests/Olympus_2.Tests/Reporting`](docs/architecture/10-tests-olympus2.md#testsolympus_2testsreporting) | 35 | 8,420 |
| [`Tests/Olympus_2.Tests/Services`](docs/architecture/10-tests-olympus2.md#testsolympus_2testsservices) | 19 | 3,172 |
| [`Tests/Olympus_2.Tests/Simulation`](docs/architecture/10-tests-olympus2.md#testsolympus_2testssimulation) | 62 | 11,356 |
| [`Tests/Olympus_2.Tests/SuiteFormulas`](docs/architecture/10-tests-olympus2.md#testsolympus_2testssuiteformulas) | 33 | 7,927 |
| [`Tests/Olympus_2.Tests/Suites`](docs/architecture/10-tests-olympus2.md#testsolympus_2testssuites) | 53 | 11,316 |
| [`Tests/Olympus_2.Tests/Sync`](docs/architecture/10-tests-olympus2.md#testsolympus_2testssync) | 4 | 805 |
| [`Tests/Olympus_2.Tests/ViewModels`](docs/architecture/10-tests-olympus2.md#testsolympus_2testsviewmodels) | 77 | 20,163 |
| [`Tests/Olympus_2.Tests/Views`](docs/architecture/10-tests-olympus2.md#testsolympus_2testsviews) | 46 | 9,426 |

#### 14.3.11 Tests: Olympus.Simulation.Tests

| Folder | Files | Lines |
|---|---|---|
| [`Tests/Olympus.Simulation.Tests`](docs/architecture/11-tests-simulation.md#testsolympussimulationtests) | 118 | 15,297 |

#### 14.3.12 Tests: Olympus.SyncService.Tests

| Folder | Files | Lines |
|---|---|---|
| [`Tests/Olympus.SyncService.Tests`](docs/architecture/12-tests-syncservice.md#testsolympussyncservicetests) | 6 | 750 |

