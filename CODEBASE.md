# Olympus Codebase Guide

This guide describes the Olympus desktop application (`Olympus_2`): what it does, how the code is organised, the main classes, functions and variables in each area, how they work together, and the automated test suite.

Terms follow [glossary.md](glossary.md): use the canonical term defined there.
Structure, layering rules and design decisions are in [architecture.md](architecture.md).

Current as of 10 November 2026, through test suites Stages A to D (0 build warnings; test counts per change are in §15).

---

## Contents

0. [Quick reference](#0-quick-reference)
1. [Overview](#1-overview)
2. [Architecture](#2-architecture)
3. [Data layer and database schema](#3-data-layer-and-database-schema)
4. [Configuration and reference data](#4-configuration-and-reference-data)
5. [Accounts, sign-in and access control](#5-accounts-sign-in-and-access-control)
6. [Equipment: sites and units](#6-equipment-sites-and-units)
7. [Resources: reference models and documents](#7-resources-reference-models-and-documents)
8. [Medical physics testing](#8-medical-physics-testing)
9. [Shielding design](#9-shielding-design)
10. [Shared services](#10-shared-services)
11. [Pages, view models and views](#11-pages-view-models-and-views)
12. [How the pieces interact](#12-how-the-pieces-interact)
13. [Test suite](#13-test-suite)
14. [Conventions and extension points](#14-conventions-and-extension-points)
15. [Change history](#15-change-history)

---

## 0. Quick reference

Read this and §14 first; open other sections only for the area a change touches.

| Area | Models / data | Services | View models / views | Tests | Section |
|---|---|---|---|---|---|
| Database & migrations | `Data/Db.cs`, `Data/DatabaseSchema.cs` (core tables); feature tables in each manager's `CreateTables` | — | — | `Infrastructure/` | §3 |
| Config & reference data | `Data/GlobalConfig.cs`, `Data/Modalities.cs`, `Models/ReferenceData.cs`, `Models/ReferenceDataManager.cs` | — | `ReferenceDataEditorViewModels.cs`, `ResourceViewModel.cs`, `ResourceViewModels.cs`, `ResourceLibraryViewModel.cs`, `ResourceArticleViewModel.cs` | `Services/` | §4, §7 |
| Accounts & access | `Models/User.cs`, `UserManager.cs`, `UserAuthentication.cs`, `PasswordHasher.cs`, `ClientAccess.cs` (`EnsureCanEdit()`) | `Services/IdleLock.cs` (idle lock, D227) | `LoginViewModel.cs`, `AdminViewModel*.cs` (`AdminViewModel.IdleLock.cs`: the Idle Lock card), `AdminRows.cs`, `IdleLockViewModel.cs` / `Views/IdleLockView.axaml`, `Views/IdleLockInput.cs` | `ViewModels/`, `Integration/` | §5, §12.4 |
| Sites & units | `Models/EquipmentManager.cs` | — | `EquipmentManagerViewModel*.cs`, `SiteEditorViewModel.cs`; Site Workspace `SiteWorkspaceViewModel*.cs`, `SiteWorkspaceData.cs`, `SiteWorkspaceRows.cs` | `ViewModels/` | §6, §11.3 |
| Testing (protocols, sessions, reports) | `TestProtocols/*.json` (legacy seed source), `Models/Testing/` (`TestProtocol`, `TestEvaluator`, `TestSession`, `TestManager`, `TestSchedule`, `TestInstrument`, `TestIssues`, `TestProtocolService`), `Models/Audit/AuditTrail.cs` | `TestReportService.cs`, `DoseReportService.cs`, `ExportService.cs` | `UnitTestingViewModel.cs`, `UnitReportsViewModel.cs`, `UnitDesignsViewModel.cs`, `UnitImagesViewModel.cs`, `FollowUpViewModels.cs`, `ClientReportViewer*`, `SuiteViewerViewModel.cs` | `Calculation/`, `Services/`, `ViewModels/` | §8.1–8.16, §12.2–12.3 |
| Test suites (suites, releases, test designer, formulas) | `Models/Testing/Suites/` (`SuiteManager`, `ReleaseManager`, `SuiteSeeder`, `PracticeDefaults`, `SuiteResolver`, `SuiteValidator`, `SuiteJson`, `ExportEnvelope`, `ReleaseBundle`, `TestLibrary`, `TestPatterns`), `Models/Testing/Suites/Formulas/`, `Data/VersionedStore.cs` | `ContentImageStore.cs` (step pictures) | `ViewModels/Designer/*`, `Views/Designer/*`, `Views/TestSuitesView.axaml`; `Controls/FormulaEditor`, `MathBlock`, `MathRenderer` | `Suites/`, `SuiteFormulas/`, `Designer/` | §8.18–8.21 |
| Test report templates (renderer, report designer) | `Models/Reporting/` (`ReportLayout`, `LayoutJson`, `BlockCatalogue`, `TemplateValidator`, `ReportTemplateManager`, `TemplateExchange`, `TemplateDiff`, `LayoutEditor`) | `Services/Reporting/` (`ReportRenderer`, `ReportContextBuilder`, `ReportTokens`, `PageMap`, `Blocks/`), `TestReportService.cs` | `ViewModels/Reporting/*`, `Views/Reporting/*`; `Controls/BlockCanvas*.cs` | `Reporting/`, `ReportDesigner/` | §8.8, §8.22 |
| Daily/weekly QC, dosimetry | `Models/Qc/QualityControl.cs`, `Models/Dosimetry/` | — | `QcCheckEditor*`, `DosimetryViewModels.cs` | `Calculation/` | §8.14–8.15 |
| Shielding & floorplan | `Models/Floorplan.cs`, `FloorplanItems.cs`, `Models/Shielding/` (verifications), `Data/Ncrp*.cs`, `RadionuclideTable.cs` | `ShieldingConstants.cs`, `CtShieldingCalculator.cs`, `NmShieldingCalculator.cs`, `ShieldingVerificationCalculator.cs`, `ShieldingVerificationSections.cs`, `SurveyPlanner.cs`, `VerificationPhotoStore.cs` | `ShieldingViewModel.cs`, `ShieldingDesignEditorViewModel*.cs` (six files), `ShieldingMethodInputsViewModel.cs`, `DrawingImportViewModel.cs`, `ShieldingVerificationEditorViewModel*.cs` (five files), `ShieldingVerificationRows.cs`, `ShieldingVerificationSections.cs`; `Controls/FloorplanCanvas*.cs`, `FloorplanRenderer.cs`, `FloorplanPalette.cs`, `FloorplanMarkers.cs` | `Floorplan/`, `Calculation/` | §9 |
| DICOM viewer | `Models/Imaging/` | `Services/Dicom/`, `Services/Imaging/`, `ImageService.cs` | `DicomViewerViewModel*.cs`; `Controls/DicomImageCanvas*.cs` | `Imaging/` | §8.17 |
| Calendar & follow-ups | `Models/CalendarTask.cs`, `CalendarTaskRepository.cs` (`EnsureTables()`) | — | `CalendarDayCell.cs`, `FollowUpViewModels.cs` | `ViewModels/` | §8.9, §8.12 |
| Boards (task boards, unit pipeline) | `Models/Boards/` (`TaskBoard`, `TaskBoardManager`, `BoardRules`, `UnitPipeline`), `Models/CalendarTaskRepository.Boards.cs` | — | `ViewModels/Boards/` (`BoardsViewModel`, `BoardViewModel`, `BoardEditorViewModel`, `UnitTasksViewModel`, `TaskCards`), `DashboardViewModel.Boards.cs` | `Views/Boards/`, `Controls/BoardView.axaml`, `Controls/BoardCardDrag.cs` | architecture D84–D86 |
| Shell, pages, dialogs | `Data/ApplicationPageNames.cs`, `Factories/PageFactory.cs` | `LauncherService.cs`, `CrashHandler.cs`, `BackupService.cs`, `StartupTasks.cs` | `HomeViewModel.cs`, `DashboardViewModel.cs`, `ViewModelBase.cs`, `LoadState.cs`, `Loader.cs`, `UserMessages.cs`, `App.axaml.cs` (registration), `Dialog.Register<>` | `ViewModels/PageOpeningTests.cs`, `Views/` | §2, §11 |
| Styling | — | `ChartStyle.cs`, `ColorParser.cs` | `Styles/Theme.axaml`, `Styles/Controls*.axaml`, `Themes/` | — | §14.1 |

Recipes for adding a page, dialog, table, modality, test method or reference-model field
are in §14.2; pitfalls that caused real failures are in §14.3.

---

## 1. Overview

### 1.1 What Olympus is

Olympus is a desktop application for a medical physics practice. It keeps track of the client sites a practice looks after and the imaging equipment (units) at each site. Around that equipment it supports the physicist's main jobs:

| Area | What it does |
|---|---|
| **Equipment Manager** | Sites and their units, unit details, photos, attached report files. |
| **Testing** | Performance testing of units against JSON-defined protocols, with a step-by-step walkthrough, PDF reports, performance history and comparison with every other unit of the same make and model. |
| **Shielding** | NCRP Report No. 147 shielding designs with a 2D floorplan editor, barrier calculations and PDF reports. |
| **Resources** | Reference unit models (baseline specifications per make and model, CT default protocols, performance averages) and a library of documents per modality, plus a General tab. |
| **Client Report Viewer** | A read-only view of the Equipment Manager for client accounts, limited to the sites assigned to them. |
| **Dashboard** | Four attention tiles, the Needs attention worklist, a chart carousel, units by modality and the schedule. |
| **Admin / Settings** | User accounts, database backup, demonstration data; theme, display scale, own profile and password. |

### 1.2 Technology

| Concern | Technology |
|---|---|
| Runtime | .NET 10 (`net10.0`), C# with nullable reference types |
| UI | Avalonia 12, ShadUI component library (cards, dialogs, toasts, sidebar), Lucide icons |
| MVVM | CommunityToolkit.Mvvm (`[ObservableProperty]`, `[RelayCommand]` source generators) |
| Grids | TreeDataGrid (`FlatTreeDataGridSource<T>`) |
| Charts | LiveChartsCore (SkiaSharp) |
| Database | SQLite via Microsoft.Data.Sqlite (hand-written SQL; no ORM in use) |
| PDF output | QuestPDF (Community licence) |
| PDF viewing | Docnet.Core (PDFium) |
| Dependency injection | Microsoft.Extensions.DependencyInjection (page view models only) |
| Tests | xUnit v3 and Avalonia.Headless (Skia rendering, no window) |

### 1.3 Repository layout

```
Olympus_2/
├── App.axaml(.cs)            Application start-up, DI container, theme
├── Program.cs                Entry point (AppBuilder)
├── ViewLocator.cs            Maps FooViewModel → FooView
├── Olympus_2.csproj          Project file (embeds TestProtocols/*.json)
├── Controls/                 Custom controls (floorplan canvas, colour picker)
├── Data/                     Static configuration, lookup tables, database helpers
├── Factories/                PageFactory (page navigation)
├── Models/                   Domain classes and their SQLite managers
│   ├── Testing/              Test protocols, evaluation, sessions, statistics
│   │   └── Suites/           Test suites, releases, release bundle, formula engine (Formulas/)
│   └── Reporting/            Test report templates: layout, block catalogue, validator, store, file exchange
├── Services/                 Cross-cutting services (reports, export, images, charts …)
├── Styles/                   Theme.axaml (colours, sizes), Controls.axaml (control styles)
├── TestProtocols/            Default test protocol JSON files (one per unit type)
├── ViewModels/               One view model per page or dialog
├── Views/                    Avalonia XAML views and their code-behind
├── Assets/                   Icons, logos (AvaloniaResource)
├── Packaging/                Publish scripts (publish.sh / publish.ps1)
├── Olympus.Simulation/       Phantom-simulation library (geometry, materials, cross-sections, phantoms, raster; no Avalonia, SQLite or fo-dicom)
├── Olympus.Simulation.Gpu/   WebGPU backend for the simulation library (Phase 7)
├── tools/XsecGen/            Builds Olympus.Simulation/Resources/xcom.bin from NIST XCOM (not part of the app)
├── Tests/Olympus.Simulation.Tests/  Simulation library tests (fast; physics checks are explicit)
└── Tests/Olympus_2.Tests/    Unit and integration tests
```

---

## 2. Architecture

### 2.1 Layers

```mermaid
flowchart TB
    V[Views<br/>XAML + code-behind] -->|compiled bindings| VM[ViewModels<br/>ObservableObject]
    VM --> M[Models / managers<br/>EquipmentManager, TestManager …]
    VM --> S[Services<br/>reports, export, charts, images]
    M --> D[Data<br/>Db helper, DatabaseSchema, GlobalConfig]
    S --> M
    D --> DB[(SQLite file)]
    M --> FS[(Assets folder<br/>photos, reports, resources)]
    S --> JSON[(JSON files<br/>protocols, constants, display settings)]
```

* **Views** contain layout only. Code-behind is limited to control-specific work (scrolling to an entry, rendering a Word document, canvas input).
* **View models** hold page state and commands. They call managers and services directly (there is no repository interface layer).
* **Models / managers** own the SQL. Every write method calls `ClientAccess.EnsureCanEdit()` so a client account can never change data, whatever the UI does.
* **Data** holds the database helper (`Db`), schema creation and migration (`DatabaseSchema`), application paths (`GlobalConfig`) and static lookup tables.

### 2.2 Start-up sequence

`Program.Main` → `App.Initialize` → `App.OnFrameworkInitializationCompleted`:

1. Builds the DI container (`App.BuildServices`). `MainViewModel`, `HomeViewModel`, `ResourceViewModel` and a `DialogManager` are singletons. The other page view models are transient (rebuilt on each navigation); the six `IDisposable` pages (Admin, Test Suites, Report Templates, Settings, DICOM Viewer, Simulation) are created with `new` so the container does not keep them, and `HomeViewModel` disposes each when it leaves it.
2. Registers a `Func<ApplicationPageNames, PageViewModel>` factory, wrapped by `PageFactory`.
3. `GlobalConfig.EnsureFolders()` creates the data and asset folders.
4. The suite seed check (`SuiteSeeder.PrepareStartup`): a pending seed takes a before-upgrade backup first (desktop only). Then `DatabaseSchema.EnsureCreated()` creates and upgrades every table, seeds the default administrator, seeds the test suites (`SuiteSeeder.Run`, which then writes the built-in practice defaults once: `PracticeDefaults`, D140) and, last, adds the built-in reference models (`ReferenceModelSeeder.Run`, D118).
5. `TestProtocolService.EnsureFiles()` writes any missing or outdated protocol JSON files.
6. `UiDensityService.Apply(...)` sets the saved Density and `UiStyleService.Apply(...)` the saved Style, then `ThemeService.Apply(...)` applies the saved theme (built once, with the style's materials).
7. Creates `MainWindow` with `MainViewModel` as its data context.
8. Desktop only: posts `StartupTasks.RunDeferred` (at background priority, on the thread pool): the integrity check (`StartupTasks.IntegrityProblem`, shown on Admin › Backups), the scheduled backup, then the asset backup. `LogService.Time` writes a `Start-up: …` line for each step and an `Open page …` line for each page opened.

### 2.3 Navigation

* `MainViewModel.CurrentPage` is either the `LoginViewModel` or the `HomeViewModel`.
* `HomeViewModel.CurrentView` is the page shown inside the sidebar layout; `CurrentPageName` names it and `CurrentRoute` (its name as text) is bound to `Sidebar.CurrentRoute`, so ShadUI highlights the `SidebarItem` whose `Route` matches (a `SidebarItem` is a `RadioButton`). The `GoTo…` commands (one per sidebar page, e.g. `GoToDashboard`, `GoToEquipmentManager`, `GoToQualityControl`, `GoToDicomViewer`; physicist pages return early unless `CanOpenPhysicistApplications`) ask `PageFactory.GetPageViewModel(ApplicationPageNames)` for the page through one `Open(page, title)` helper.
* **Flat sidebar**: every page the account may open is always listed, under the section labels PHYSICS TESTING (Equipment Manager, QC, Follow-ups, Test Equipment), RADIATION SAFETY (Shielding, Dosimetry), PHYSICS TOOLS (DICOM Viewer, Simulation, Resources, Test Suites, Report Templates) and CLIENT APPLICATIONS (Client Report Viewer); Dashboard sits above them with no label. Labels are plain text (`SectionLabel`), hidden when the sidebar is collapsed; nothing opens or closes. The highlight is `CurrentRoute` alone. The sidebar's foot is one account button (`HomeView`: initials, name, role) whose menu holds Settings, Administration (administrators only, set when the menu opens), Sign out and Exit Olympus… (`MainViewModel.ExitCommand`, which asks first).
* `ViewLocator` turns a view model into its view by replacing "ViewModel" with "View" in the type name (`Olympus_2.ViewModels.ShieldingViewModel` → `Olympus_2.Views.ShieldingView`).
* `HomeViewModel.ShowStartPage()` starts physicists and administrators on the Dashboard and clients on the Client Report Viewer.

### 2.4 Dialogs and notifications

Each page owns a ShadUI `DialogManager` and `ToastManager` (exposed as `Dialog` and `Toast`) and hosts them with `<shadUi:DialogHost>` and `<shadUi:ToastHost>`.

* A dialog view model is registered once: `Dialog.Register<UnitEditorView, UnitEditorViewModel>()`.
* It is opened with `Dialog.CreateDialog(vm).Dismissible().WithSuccessCallback(...).Show()`.
* It closes itself with `_dialog.Close(this, new CloseDialogOptions { Success = true })` (success) or `_dialog.Close(this)` (cancel).
* Dialog results are passed back through a `Result` property on the dialog view model.
* A view model shows a toast with `NotifyUser(title, message, success = true)` (`ViewModelBase`; a page overrides `Toasts` to return its `ToastManager`, a child view model overrides `NotifyUser` to hand the toast to its page). It never builds a toast itself.

### 2.5 Data folder

`GlobalConfig` resolves one data folder per platform (override with the `OLYMPUS_DATA_DIR` environment variable):

| Platform | Folder |
|---|---|
| Windows | `%APPDATA%\Olympus\Olympus2` |
| macOS | `~/Library/Application Support/Olympus/Olympus2` |
| Linux | `$XDG_DATA_HOME/Olympus/Olympus2` |

Contents: `Olympus2_Test.db` (the one database file, encrypted with the device key since 2.19.0, D148; the name is historical and kept so existing data is found); `database-encryption.json` (installation id; whether the recovery key was saved) and, on Windows and the Linux fallback, `Secrets/` (the device secret store, §3.1, never backed up); `Backups/Before encryption/` (the one-time upgrade's plain original, deleted after 7 days); `Assets/` (Sites, Units, Personnel, Shielding — with verification photos in `Shielding/Verifications/<id>/` —, Resources, Reports, Practice, Images, `TestSuites/images/` for walkthrough step pictures and `ReportTemplates/images/` for test report template pictures, both content-named PNGs written by `ContentImageStore`, §10); `TestProtocols/*.json`; `shielding-constants.json`; `radionuclide-data.json`; `display-settings.json`; `Recovery/` (the testing dialog's autosave files, `test-u<user>-unit<unit>-<session id or new>.json`, §8.7).

Stored file paths are **portable**: a path inside `Assets` is saved relative to it ("Units/2_SN123_1a2b3c4d.png"; unit photos get a new unique name each time, so a failed save or a shared serial number never replaces another unit's photo) by `GlobalConfig.ToStoredAssetPath` and turned back into a real path by `GlobalConfig.ResolveAssetPath`, which also understands legacy absolute paths written on another OS.

---

## 3. Data layer and database schema

### 3.1 `Data/Db.cs` — SQLite helper

A small static helper so data classes don't repeat connection, parameter and null-handling code.

| Member | Purpose |
|---|---|
| `Open()` / `Open(connectionString)` | Opens a connection to `GlobalConfig.ConnectionString` (or the given string) and sets the busy timeout (5 s); dispose it. Every connection comes from here (`DebtRatchetTests` enforces it; `BackupService` is the exception). |
| `ConnectionStringFor(path, key, readOnly, pooling)` | The connection string of an Olympus database file (D148): a `file:` URI with `CipherParameters` (SQLCipher 4) and the device key as SQLCipher's raw key; a null key opens a plain file. It holds the key: never log it. `FileUri` percent-encodes the path. |
| `CountRows(table)` / `TryCountRows(table, out count)` | Rows in a table (the name is checked against the table list); `TryCountRows` returns false instead of throwing (the Admin system counts). |
| `Command(connection, sql, params (string Name, object? Value)[])` | Builds a parameterised command; values go through `Value()`. |
| `Execute(connection | transaction | sql-only, sql, params)` | Runs a statement; returns rows affected. The transaction overload sets `command.Transaction`. |
| `ScalarLong(connection | transaction, sql, params)` | Runs a scalar query; NULL becomes 0. |
| `Insert(connection | transaction, sql, params)` | Runs an INSERT and returns the new row's id (0 when nothing was inserted). Use it instead of a separate `SELECT last_insert_rowid()`. |
| `Scalar<T>(connection | transaction, sql, params)` | A scalar that is not a number (`Scalar<string>`): the value when it is a `T`, else default. |
| `QueryFirst<T>(connection? | transaction, sql, map, params)` | The first row mapped, or default; reads one row only. |
| `Query<T>(connection?, sql, Func<SqliteDataReader,T> map, params)` | Runs a query and maps each row. |
| `Value(object?)` | null → `DBNull`, `DateTime` → ISO-8601 "O" text, `bool` → 1/0. |
| Reader extensions `Str`, `Int`, `Real`, `Bool`, `Date` | Null-safe column reads (dates parsed from ISO text). |
| `HasColumn(connection, table, column)` | `PRAGMA table_info` check used by migrations. |

Parameters are always passed as `("$name", value)` tuples. Dates are stored as ISO-8601 text; a stored or displayed day is written with `IsoDate.ToIsoDay()` and read with `IsoDate.ParseIsoDay` (`Data/IsoDate.cs`), never a format string. `DbErrors.IsBusy(e)` tells a busy or locked database from other errors. Three managers (`ReferenceDataManager`, `ShieldingManager`, `UserManager`) have a private method named `Db`, so they write `Olympus_2.Data.Db.Open()` in full.

### 3.2 `Data/DatabaseSchema.cs` — creation and migration

`DatabaseSchema.EnsureCreated()` is safe to run at every start-up:

1. Creates `Sites`, `Units` and `Users` if missing.
2. Adds `Units.ReferenceModelID` to older databases and creates the unit indexes.
3. Seeds the default administrator (`EquipmentManager.DefaultAdminUsername`, password hashed, `PasswordResetFlag = 1`), only into an empty `Users` table of a database that has not joined a sync server.
4. Calls `UserManager.UpgradeStoredPasswords()` (hashes plain-text passwords from early builds).
5. Calls the other modules' table creation: `ShieldingManager.CreateTables`, `ReferenceDataManager.CreateTables`, `ClientAccess.CreateTables`, `UnitReportManager.CreateTables`, `TestManager.CreateTables`, `WindowPresetManager.CreateTables`, `SimulationSchema.CreateTables` (the five simulation tables, architecture D90).
6. `CalendarTaskRepository.EnsureTables()` (which adds the board columns to `CalendarTasks` and calls `TaskBoardManager.CreateTables()`: the board tables, the default board, a column for every task that has none), then `SyncStore.EnsureSchema()`: the `Uid` column, index and fill trigger of every record table, computed Uids for seeded rows, `AuditLog.EntityUid` (see architecture §5.3, D41).
   Then the two hot-path indexes (`HotPathIndexesSql`: `IX_UnitReports_Unit`, `IX_CalendarTasks_Start`). There is no schema version (architecture D51).
7. `LinkUnitsToReferenceModels()`: links unlinked units to the reference model with the same make and model (trimmed, case-insensitive); when several match, the lowest `Uid` wins.

`EquipmentManager.createTables()` simply calls `EnsureCreated()` (kept for existing callers and tests). `IsMissingTable(Exception)` recognises SQLite's "no such table" error.

### 3.3 Tables

| Table | Owner | Key columns | Notes |
|---|---|---|---|
| `Sites` | `EquipmentManager` | ID, FacilityName, SiteName, AddressLine1/2, City, State, ZIP, Photopath, Shortcode, CurrentTestStatus, Owner | FacilityName, SiteName, AddressLine1, City, State, ZIP, Shortcode are NOT NULL. Site names are unique (enforced in code). |
| `Units` | `EquipmentManager` | ID, SiteID (TEXT), Modality, Make, Model, SerialNumber, ModelNumber, LocalID, Department, Photopath, Room, LastTested, CurrentStatus, Notes, Owner, **ReferenceModelID**, **TestIntervalMonths**, **ManufactureDate** (date text, read by formulas as `{unit.manufactureDate}`, yyyymmdd) | Serial numbers are unique (enforced in code). LastTested/CurrentStatus are maintained by `TestManager`. |
| `Users` | `UserManager` | ID, FirstName, LastName, Username, Password (PBKDF2 hash), PasswordResetFlag, AccessLevel, Title, Role, Photopath, address fields, Email, Phone, LastLoggedIn | |
| `ClientSites` | `ClientAccess` | (UserID, SiteID) primary key | Sites a client account may view. |
| `PracticeBrand` | `PracticeBrandManager` | Id (always 1), Name, ContactLines (joined with `\n`), LogoPath, UpdatedAt, UpdatedBy | Admin › Practice Brand; administrator-only writes, audited; logo PNG under `Assets/Practice/`, included in backups. |
| `ServiceCalls` | `ServiceCalls` (`Models/ServiceCalls.cs`) | ID, UnitID, OpenedDate, ClosedDate (null while open), Vendor, Description, CreatedDate | The service log (Service Log unit tab, `UnitServiceLogViewModel`); audit entity `ServiceCall`; deleted with the unit. |
| `CbtNodes` | `CbtLibrary` (`Models/Cbt/CbtLibrary.cs`, record `Models/Cbt/CbtNode.cs`) | ID, Library (Medical / Physics), ParentID (null = top of the library; a section of the same library), Kind (Section, Text, Video, Audio, Picture, File, Link; Attachment = a file attached to a Text, its parent, D286; a content kind whose parent is a content block is an addendum, D288), Title, Body (Markdown or Typst of a text block, else a description), FilePath (`Cbt/…` under Assets), Url, SortOrder (0, 1, 2 … among siblings), CreatedBy, CreatedDate, ModifiedDate, Icon (a `CbtIcons` name, sections), Color (a `CbtColors` name, sections), Format (`Typst` or null = Markdown, texts; D288). Synced (group B), audit entity `CbtNode`. |
| `ClinicalProtocols` | `ClinicalProtocols` (`Models/ClinicalProtocols.cs`, record `Models/ClinicalProtocol.cs`) | ID, SiteID, UnitID (null = site library), LibraryProtocolID (set = unit copy), Kind (CT/MR), Name, BodyRegion, PatientGroup, Status, AcrProtocol, ValuesJson (a copy: its own values only), SeriesJson (a copy: null = the library's), Notes, ReviewedDate, ReviewedBy, CreatedDate, ModifiedDate | CT and MR clinical protocols (Protocols unit tab, `UnitProtocolsViewModel`; editor `ClinicalProtocolEditorViewModel`, form `Views/ClinicalProtocolForm.axaml`). Copies are read overlaid on their library protocol. Audit entity `ClinicalProtocol`; a unit's rows are deleted with the unit, a site's library with the site, a library protocol's copies with it. |
| `ReportDeliveries` | `ReportDeliveries` (`Models/Testing/ReportDeliveries.cs`) | ID, SessionID (unique), SentDate, AcknowledgedDate | Mark Sent / Mark Acknowledged on the Testing tab; only for a signed session, kept apart because the session is locked; audited as `TestSession` fields `ReportSentDate` / `ReportAcknowledgedDate`. |
| `UnitReports` | `UnitReportManager` | ID, UnitID, Title, ReportType, ReportDate, FilePath, Notes, AddedBy, AddedDate | Files live under `Assets/Reports/<unit>/`. |
| `SiteDocuments` | `SiteDocumentManager` | ID, SiteID, Title, DocumentType, DocumentDate, FilePath, Notes, AddedBy, AddedDate, ExpiryDate (optional, added by `Db.EnsureColumns`; in the sync column list, `SyncSchema.Version` 24) | Documents of a whole site; expiry state in `SiteDocumentExpiry` (Expired, Expires in n days within 60 days; `GetExpiring` feeds the Dashboard's Site documents group); files under `Assets/SiteDocuments/<site>/`; synced (no client pull); a site with documents is not deleted. |
| `ShieldingDesigns` | `ShieldingManager` | ID, UnitID, Name, Revision, DesignType, Status, Designer, WorkloadDistribution, PatientsPerWeek, WorkloadPerPatient, Notes, Created/ModifiedDate, FloorplanImagePath, FloorplanData (JSON), BeamKvp, TubeOutput, CalculationMethod | Later columns added by `ShieldingManager.EnsureColumn`. |
| `ShieldingBarriers` | `ShieldingManager` | ID, DesignID, WallId, Name, BarrierType, AdjacentArea, Material, Distance, OccupancyFactor, UseFactor, DesignGoal, Thickness, Preshielding, PreshieldingCustom, SecondaryKerma, RequiredThickness, RequiredLeadEquivalent, Notes | |
| `ShieldingVerifications` | `ShieldingVerificationManager` | ID, DesignID, UnitID, Date, Surveyor, Method, Status, Result, ResultReason, Notes, check-source snapshot (SourceInstrumentID, SourceName, SourceNuclide, SourceActivity, SourceActivityUnit, SourceReferenceDate, SourceReferenceTime), SourceCalibrationDue (added in phase 6), SurveyTime (`HH:mm`, nullable; SourceReferenceTime and SurveyTime added for decay to the hour), meter snapshot (MeterInstrumentID, MeterName, MeterSerialNumber, MeterCalibrationDue, MeterMaxReading), ReadingUnit, DetectionMode, Background, ReferenceTolerancePercent, PassFraction, XrayKvp, XrayMas, XrayFiltration, Version, SignedBy, SignedCredentials, SignedDate, Created/ModifiedDate | Created by `ShieldingManager.CreateTables`. Audited (entity `ShieldingVerification`). |
| `ShieldingVerificationBarriers` | `ShieldingVerificationManager` | ID, VerificationID, BarrierKey (wall id or barrier name), BarrierName, Material, SpecifiedThickness, RequiredLeadEquivalent, Result, ResultReason, Notes | Snapshot of the design barrier at the survey. |
| `ShieldingVerificationPoints` | `ShieldingVerificationManager` | ID, VerificationID, BarrierKey, Label, X, Y, SourceDistance, DetectorDistance, OpenDistance, OpenReading, ShieldedReading, PointBackground, CountTimeSeconds, Notes, SortOrder, Transmission, InferredLeadEquivalent, SpecifiedLeadEquivalent, BelowDetection, MeetsRequired, Result, ResultReason | Results stored so signed records don't change. |
| `ReferenceUnitModels` | `ReferenceDataManager` | ID, Modality (group), Make, Model, UnitType, Data (JSON of field values), Notes, Created/ModifiedDate | Unique make + model per modality group. Link field values in Data are sync Uids (D116). |
| `ReferenceComponents` | `ReferenceComponents` | ID, Kind (XrayDetector, Transducer, Collimator), Make, Model, Data (JSON of field values), Notes, Created/ModifiedDate | Component catalogues (D117); unique make + model per kind; audited (entity `ReferenceComponent`); delete refused while fitted to a unit. |
| `UnitComponents` | `ReferenceComponents` | ID, UnitID, ComponentID, SerialNumber, Label, Notes, SortOrder, AddedDate | Fitted components (Components tab); audited (entity `UnitComponent`); deleted with the unit. |
| `Resources` | `ReferenceDataManager` | ID, Modality (group or "General"), SubType, Title, FilePath, Url, Publisher, Year, Description, AddedDate | |
| `TestSessions` | `TestManager` | ID, UnitID, UnitType, ProtocolName, ProtocolVersion, TestDate, TestType, Physicist, Status (Draft/Complete), OverallResult, Notes, Created/ModifiedDate | Index on (UnitID, TestDate). |
| `TestIntervals` | `TestSchedule` | Modality (primary key), IntervalMonths | Standard test interval per modality (0 = not scheduled). |
| `TestInstruments` | `InstrumentManager` | ID, Name, Category, Make, Model, SerialNumber, CalibrationDate, CalibrationDue, CalibratedBy, CertificateNumber, Notes, Retired, Created/ModifiedDate; check sources and meters: Nuclide, Activity, ActivityUnit, ActivityReferenceDate, ActivityReferenceTime (`HH:mm`, nullable, decay to the hour), MaxReading, ReadingUnit (nullable, added in shielding phase 6) | Test equipment, including check sources. |
| `StandardFindings` | `StandardFindings` (`Models/Testing/StandardFindings.cs`) | ID, Title, Finding, Recommendation, Modality (null = any), TestPattern (suite test ids or name words, `;`-separated), Active, Created/ModifiedDate | Standard findings (glossary): synced (`SyncSchema`, group B, no client rows), audited as `StandardFinding`, writes `EnsureCanEdit`; the starter set is seeded once into an empty table under `AppSettings` `StandardFindingsSeedCompleted` (a synced seed marker); `StandardFindings.Enabled` is off in the test run. |
| `TestSessionInstruments` | `InstrumentManager` | (SessionID, InstrumentID) primary key, Name, MakeModel, SerialNumber, CalibrationDue | What each session used, as it was then. |
| `TestSessions` (added columns) | `TestManager` | Version, SignedBy, SignedCredentials, SignedDate, RetestOfSessionID | Sign-off, amendment version and retest link. |
| `TestSessions` (suite columns) | `SuiteSeeder.CreateSuiteSchema` | SuiteVersionID, ReleaseID, OverrideMake, OverrideModel, AssignmentSource, ReportTemplate, UnitAttributes (JSON snapshot of the `{unit.<key>}` values the suite was resolved with, D58), TemplateVersionID (the test report template version the session was stamped with; null = Standard version 1, D63) | Added with the suite tables; stamp which suite version, release, layers and template version a session ran on. |
| `AuditLog` | `AuditTrail` | ID, At (UTC), UserName, Entity, EntityID, Action, Field, OldValue, NewValue | Append-only change history, written in the same transaction as the change. No patient names or MRNs. |
| `TestIssues` | `TestIssues` | ID, SessionID, TestID, TestName, Severity, NotifiedDate, Responsible, OpenedDate, ResolvedDate, Resolution, RetestSessionID, VerificationID (nullable; shielding verification follow-ups, §8.12) | A failed result followed to a fix (Follow-ups page). |
| `ShieldingInspectionItems`, `ShieldingVoids`, `ShieldingVerificationPhotos` | `ShieldingVerificationManager` | see §9.5 (phase 8) | Child tables of a verification, replaced on every save. |
| `ImageSeries`, `ImageSeriesFiles`, `ImageSeriesTests`, `ImageAnnotations` | `ImageSeriesManager` | `ImageSeries`: Uid, UnitID, Kind, ScanSetting, Modality, technique and device, ImageCount, SizeBytes, Folder, SourceUidHash, IsBaseline/BaselineSince/BaselineUntil, TestSessionID, TestIssueID, QcRecordID · see §8.17 | Image series; files under `Assets/Images/<unit>/<uid>/`. |
| `WindowLevelPresets` | `WindowPresetManager` | ID, UserID → `Users`, Modality, Name, Centre, Width, CreatedAt, plus `Uid` (sync) | DICOM Viewer custom window/level presets. Per account: every query is filtered by the signed-in account, and client accounts may write their own rows. Unique on UserID, Modality, Name (case-insensitive). Not audited; deleted with the account (`ForgetUser`, before the user row). Sync group B, client push. |
| `CalendarTasks`, `CalendarTaskAttachments` | `CalendarTaskRepository` (`EnsureTables()`, not `DatabaseSchema`) | tasks: Name, Description, StartAt, EndAt, Notes, AssignedUserID, CreatedByUserID, CreatedAt, IsCompleted, CompletedAt, IsApproved · attachments: TaskID, FileName, ContentType, Data | Dashboard schedule. |
| `TaskBoards`, `TaskBoardColumns` | `TaskBoardManager` (`CreateTables()`, called by `CalendarTaskRepository.EnsureTables()`) | boards: Name, SortOrder, ArchiveAfterDays, IsClosed, IsDefault, CreatedByUserID, CreatedAt · columns: BoardID, Name, ColumnType (ToDo, InProgress, Review, Done), SortOrder, TaskLimit, SeedKey. `CalendarTasks` gained BoardID, ColumnID, CardOrder, IsScheduled, UnitID, SiteID, FollowUpID, AssignedUserName. |
| `SiteContacts` | `SiteContacts` | ID, SiteID, Name, Role, Phone, Email, Notes, IsPrimary | Points of contact; at most one primary per site. |
| `QcChecks`, `QcRecords` | `QualityControl` | checks: UnitID, Frequency, Name, LowLimit, HighLimit, Units, CreatedDate, Active · records: CheckID, UnitID, PerformedDate, PerformedBy, ResultValue, Status, Notes | Daily and weekly QC. |
| `DoseReports`, `DoseReportUnits` | `DoseReports` | SiteID, PatientMRN, PatientName, PatientDOB, ExamType, ExamDate, Physicist, InputsJson, ResultsJson, Method, Notes · (ReportID, UnitID) | Patient dosimetry, filed by site. |
| `DoseNotificationLevels` | `DoseNotificationLevels` | ExamType (primary key, NOCASE), Levels ("; "-joined invariant numbers) | The practice's dose notification levels, one row per exam type, administrators only, audited (D240, D242). |
| `TestSuites`, `TestSuiteVersions` | `SuiteManager` (`Models/Testing/Suites/`) | suites: ID, Modality (unique), Name, Description, CreatedDate/By; versions: suite, number, state (draft/published/retired), definition JSON, hash, change note, publish and retire stamps | One suite per modality; one draft per suite (partial unique index); a published version is immutable (§8.19, D31). Created by the suite seed upgrade. |
| `Releases`, `ReleaseItems`, `ReleaseItemTemplates`, `UserReleasePins`, `UserReleaseNotices` | `ReleaseManager` | releases: ID, Name (unique), State, Notes, ReportTemplate, created/published/retired stamps; items: (ReleaseID, Modality) to SuiteVersionID and TemplateVersionID (null = Standard version 1); make templates: (ReleaseID, Modality, Make) to TemplateVersionID (D141; a child of `Releases` in the sync schema); pins: UserID (primary key), ReleaseID, PinnedDate, PinnedBy; notices: UserID (primary key), ReleaseID, SeenDate | A release bundles one published suite version per modality; a make template gives the units of one make (by brand) their own template version; a user pin overrides the practice default release (D33). A notice is the release whose notes the user last saw in the release notes panel (§8.20); a child of `Users` in the sync schema, deleted with the user, not audited. |
| `ReportTemplates`, `ReportTemplateVersions` | `ReportTemplateManager` (`Models/Reporting/`; `CreateTables` is called from `SuiteSeeder.CreateSuiteSchema`) | templates: ID, Name (unique), Scope (`Any` or a modality), Description, CreatedDate/By; versions: ID, TemplateID, VersionNumber, State (draft / published / retired), SchemaVersion, Layout (JSON, §8.8), ContentHash, BasedOnVersionID, ChangeNote, Source, created, modified, published and retired stamps | Same lifecycle as the suite tables, through `Data/VersionedStore.cs`: one draft per template (partial unique index `UX_ReportTemplateVersions_OneDraft`); a published version is immutable and hashed. Standard version 1 is seeded once (marker `ReportTemplateSeedCompleted`). Publish, retire and import are audited (entity `ReportTemplateVersion`); administrators only. Sync group C (append-only once published). |
| `TestLibrary` | `TestLibrary` (`Models/Testing/Suites/`) | ID, Name, Modality (null fits any modality), Definition (one suite test as JSON), ModifiedDate/By | Practice-wide single suite tests, kept apart from any suite. Copies made into a suite are independent. Not audited. Sync group B (editable records). |
| `TestResults` | `TestManager` | ID, SessionID, TestID, TestName, Section, Method, ResultValue, ResultUnit, Decimals, Status, LimitMin, LimitMax, Notes, InputData (JSON), SortOrder | Index on SessionID. Keeps the name, unit and limits used at the time. |

```mermaid
erDiagram
    Sites ||--o{ Units : "SiteID"
    ReferenceUnitModels ||--o{ Units : "ReferenceModelID"
    Units ||--o{ TestSessions : "UnitID"
    TestSessions ||--o{ TestResults : "SessionID"
    Units ||--o{ ShieldingDesigns : "UnitID"
    ShieldingDesigns ||--o{ ShieldingBarriers : "DesignID"
    ShieldingDesigns ||--o{ ShieldingVerifications : "DesignID"
    ShieldingVerifications ||--o{ ShieldingVerificationPoints : "VerificationID"
    Units ||--o{ UnitReports : "UnitID"
    Users ||--o{ ClientSites : "UserID"
    Sites ||--o{ ClientSites : "SiteID"
```

Relationships are enforced in code, not by SQLite foreign keys: `EquipmentManager.DeleteUnit` removes the unit's reports, unsigned test sessions and results, follow-ups, QC checks and records, image series, shielding designs with their unsigned verifications, and its dose report links, in one transaction, and refuses while the unit has a signed test session or signed verification (D42); `ShieldingManager.DeleteDesign` removes its barriers and unsigned verifications (refuses a design with a signed one); `DeleteSite` removes contacts and `ClientSites` rows in one transaction and refuses while the site has units or dose reports; `UserManager.DeleteUser` removes `ClientSites` rows in one transaction and refuses while calendar tasks refer to the account; `TestManager.DeleteSession` and `ShieldingVerificationManager.Delete` remove the follow-ups; `ReferenceDataManager.DeleteReferenceModel` refuses while units are linked. Files are deleted after the commit through the `List<Action> afterCommit` that the transaction overloads fill.

---

## 4. Configuration and reference data

### 4.1 `Data/GlobalConfig.cs`

| Member | Meaning |
|---|---|
| `appDataFolder`, `appFolder` | Platform data folder and the Olympus folder inside it. |
| `currentUser` | The signed-in `User`, or null. Drives access control everywhere. |
| `assetsRoot`, `assetPath_Sites/Units/Personnel/Shielding/Resources/Reports` | Asset folders. |
| `currentDBPath`, `ConnectionString` | The active database and its quoted connection string. |
| `EnsureFolders()` | Creates the data folder and every asset folder. |
| `ToStoredAssetPath(fullPath)` / `ResolveAssetPath(stored)` | Portable path conversion (see §2.5). |
| `SafeFileName(name, fallback)` | Strips characters that are invalid on any OS. |

### 4.2 `Data/Modalities.cs`

The 19 canonical unit modalities (`XRayRoom`, `XRayPortable`, `FluoroRoom`, `FluoroCArm`, `FluoroMiniCArm`, `FluoroCathLab`, `CT`, `MRI`, `Ultrasound`, `MammoRoom`, `MammoStereotactic`, `MammoMonitor`, `NMGammaCamera`, `NMPET`, `XRayCabinet`, `DentalIntraoral`, `DentalPanoramic`, `DentalCBCT`, `DEXA`) and `All`.

* `Is(value, modality)`: case-insensitive match that also accepts legacy spellings ("Mammography", "Gamma Camera", "PET" …).
* `Normalize(value)`: maps any stored spelling to the canonical name.

### 4.3 `Models/ReferenceData.cs` — `ModalityGroup`

A record `ModalityGroup(Name, Modalities)` groups unit modalities into the nine major modalities used on the Resources page: X-Ray (Room, Portable, Cabinet), Fluoroscopy, CT, MRI, Ultrasound, Mammography, Nuclear Medicine, Dental (Intraoral, Panoramic, CBCT) and Bone Densitometry (DEXA).

| Member | Purpose |
|---|---|
| `All`, `Names` | The seven groups. |
| `ForModality(modality)` | The group a unit modality belongs to. |
| `Find(name)` | A group by name (modalities only). |
| `General`, `GeneralGroup`, `ResourceTabs`, `FindResourceTab(name)`, `IsGeneral` | The extra General tab of the Resources page (documents only). |

### 4.4 Other lookup tables

| File | Contents |
|---|---|
| `Data/UsStates.cs` | `All` states for the site dialogs; `Normalize` fixes an old misspelling. |
| `Data/ShieldingOptions.cs` | Drop-down values for the shielding editor: `DesignTypes`, `Statuses`, `BarrierTypes`, `Materials`, `CalculationMaterials`, `WorkloadDistributions`, `RadiographicModalities`, `IsRadiographic(modality)`. |
| `Data/NcrpTable45.cs` | NCRP 147 Table 4.5: unshielded primary air kerma per patient by workload distribution (`Get`, `Distributions`). |
| `Data/NcrpTable47.cs` | NCRP 147 Table 4.7: secondary air kerma per patient (leakage, side-scatter, forward/backscatter and totals); `Get`, `Kerma(component)`, `Components`, `DefaultComponent`, `Normalize`. |
| `Data/NcrpTableA1.cs` | NCRP 147 Table A.1: Archer fit parameters (α, β, γ) for broad primary beams by kVp (25–150) and material; `Get(kvp, material)`, `KvpValues`, `IsMolybdenumAnode(kvp)`. |
| `Data/RadionuclideTable.cs` | Built-in radionuclide data (21 nuclides): half-life (ICRP 107), Γ and lead layers HVL–MVL (Smith & Stabin 2012), and broad-beam Archer fits by material (AAPM TG-108 for 511 keV; Oumano et al. 2025 for Tc-99m, I-131, Lu-177), each with its citation. Read through `RadionuclideDataService`. |
| `Data/ApplicationPageNames.cs` | Enum of navigable pages. |

---

## 5. Accounts, sign-in and access control

### 5.1 `Models/User.cs`

`User` holds the account fields (`UserId`, `Username`, names, contact details, `AccessLevel`, `LastLogin`, `PasswordResetRequired`) with helpers `IsAdministrator`, `CanUsePhysicistApplications`, `DisplayName`, `AccessLevelName`, `Clone()`.

`AccessLevels`: `Administrator = 0`, `Physicist = 1`, `Client = 2`, `Trainee = 3` (`Default = Physicist`), with `Name`, `Names`, `FromName`, `CanUsePhysicistApplications(level)` and `CanUseEducationApplications(level)`; `User.IsTrainee`, `User.CanUseEducationApplications` (architecture.md D163).

| Level | Can use |
|---|---|
| 0 Administrator | Everything, including the Admin page. |
| 1 Physicist | Physicist applications (Dashboard, Equipment Manager, Shielding, Resources) and client applications. |
| 2 Client | Client Report Viewer and their own Settings only. |
| 3 Trainee | Education pages only: Sim Rad and Sim Physics, Sim Med, CBT, Resources (read-only) and the DICOM Viewer (no Save series). No sites, no site search; starts on Sim Med. Changes only its own Sim Rad work (`Models/Simulation/SimRadAccess.cs`) and, in Sim Med, has a client's rights. |

### 5.2 `Olympus.Sync.Contracts/PasswordHasher.cs`

PBKDF2-HMAC-SHA256 with a random salt, stored as `pbkdf2-sha256$<iterations>$<salt>$<hash>`.

* `Hash(password)`, `Verify(password, stored)` (constant-time; plain text never matches), `IsHash`, `NeedsRehash`.
* `DefaultIterations = 600_000`; the internal `Iterations` is lowered by the test suite for speed.

### 5.3 `Models/UserManager.cs`

CRUD for the `Users` table: `GetUsers`, `GetUser`, `Authenticate`, `RecordSignIn`, `AddUser(user, password)`, `UpdateUser`, `SetPassword(id, password, requireChange)`, `ChangePassword`, `DeleteUser(id, signedInId)` (refuses the last administrator and yourself), `UpgradeStoredPasswords`, `PasswordProblem(password)` (minimum rules).

Access: `AddUser`, `SetPassword` and `DeleteUser` are administrator-only (`ClientAccess.EnsureAdministrator`). `UpdateUser` lets a non-administrator change only their own profile, not its username or access level (Settings › Save Profile). `ChangePassword` works only on your own account. Nobody signed in is allowed (start-up, tests, a forced password change).

### 5.4 `Models/UserAuthentication.cs`

* `SignIn(username, password, out account)` returns a `SignInResult`: `Failed`, `Succeeded` (sets `GlobalConfig.currentUser`) or `PasswordChangeRequired` (the account must choose a new password first).
* `CompletePasswordChange(account, current, new)` saves the new password and signs in.
* `Logout()` clears `currentUser`. `CurrentUserUpdated` / `NotifyCurrentUserUpdated()` let the sidebar refresh after a profile edit.

### 5.5 `Models/ClientAccess.cs` — client site visibility

| Member | Purpose |
|---|---|
| `GetSiteIds(userId)`, `SetSites(userId, siteIds)`, `CountSitesByUser()` | Read and replace a client's site assignments (`ClientSites`). |
| `VisibleSiteIds(user)` | null (every site) for administrators and physicists; the assigned set for clients; empty for trainees. |
| `CanEdit(user)` | True for administrators and physicists. |
| `EnsureCanEdit()` | Throws `UnauthorizedAccessException` when a client or trainee is signed in (`ClientMessage`, `TraineeMessage`). Called by every write method in every manager. Nobody signed in (start-up, tests) is allowed. |
| `EnsureAdministrator(message)` | Throws `UnauthorizedAccessException` when a non-administrator is signed in. Used for account management and `SetSites`. |
| `EnsureClientOfSite(transaction, siteId, technologist)` | The guard of the client writes (D305): a signed-in client account with the site assigned (and, for QC, *Can enter Daily QC*), read in the write's transaction; returns the account. The allow-list itself is `Olympus.Sync.Contracts/ClientWrites.cs`, checked again by the service's `ClientWriteCheck`. |
| `ForgetSite`, `ForgetUser` | Clean-up when a site or account is deleted. |

The same file holds unit report files: `UnitReport` (Id, UnitID, Title, ReportType, ReportDate, FilePath, Notes, AddedBy, AddedDate, `ResolvedFile`, `FileMissing`), `UnitReportTypes.All`, and `UnitReportManager` (`GetReports(unitId)`, `AddReport(report, sourceFile)` which copies the file into `Assets/Reports/<unit>/`, `DeleteReport`, `DeleteReportsForUnit`).

---

## 6. Equipment: sites and units

### 6.1 Models

* `Models/Sites.cs` — `Sites`: `SiteID`, `Name`, `FacilityName`, address fields, `PhotoPath`, `Shortcode`, `CurrentTestStatus`, `Owner` (primary physicist).
* `Models/Units.cs` — `Units`: `id`, `SiteID`, `Modality`, `Make`, `Model`, `SerialNumber`, `ModelNumber`, `LocalID`, `Department`, `Room`, `PhotoPath`, `LastTested`, `CurrentStatus`, `Notes`, `Owner`, `ReferenceModelID`, and (2.59) `RetiredDate`, `RetiredReason`, `ReplacedByUnitID` (synced; `SyncSchema.Version` 25).

### 6.2 `Models/EquipmentManager.cs`

| Member | Purpose |
|---|---|
| `GetSites()`, `GetSite(id)` | Read sites. |
| `AddSite(site)` → bool | Adds unless the name exists; sets `site.SiteID`. |
| `EditSite(site)`, `DeleteSite(id)` | Update / delete (audited; deleting removes contacts and client assignments in one transaction and is refused while the site has units or dose reports). |
| `GetUnits()`, `GetUnit(id)`, `GetUnitsOfModel(referenceModelId)` | Read units. |
| `AddUnit(unit)` → bool | Adds unless the serial number exists; sets `unit.id`. |
| `EditUnit(unit)` | Updates descriptive fields and `ReferenceModelID` (never LastTested/CurrentStatus). |
| `RetireUnit(id, date, reason, replacedBy)`, `ReturnToService(id)`, `SetReplacement(id, by)` (`EquipmentManager.Lifecycle.cs`) | Retire Unit…: sets `ServiceStatus` Retired with `RetiredDate`, `RetiredReason` and `ReplacedByUnitID` (a unit of the same site); Return to Service clears all four. Audited. A retired unit is never due (`DueState.Retired`), hidden from the units lists unless Show retired units is ticked, its test sessions read-only (`UnitTestingViewModel.IsUnitRetired`), and left out of the Dashboard's equipment and due-date charts, the work views, the unit pipeline and the Client Dashboard. `LineageText` gives "Retired on … · Replaced by …" / "Replaces …". The dialogs: `RetireUnitViewModel`, `UnitLifecycleFlow` (shared by the Equipment Manager's unit context menu and the Site Workspace's unit More actions). |
| `CopyComponents(from, to)` | Duplicate Unit: fits the first unit's components to the new one (no serial numbers). `UnitEditorViewModel.ForDuplicate` opens the editor on `Units.DuplicateOf` (site, modality, make, model, reference model, test interval); `ForReplacement` on the retired unit's site, modality and room, and links it on Add Unit. |
| `DeleteUnit(id)` | Deletes the unit and everything that points to it in one transaction; refused (`InvalidOperationException` with the reason) while it has signed tests or signed shielding verifications. |
| `DefaultAdminUsername` / `DefaultAdminPassword` | Seeded account for a fresh database. |

### 6.3 Unit ↔ reference model link

Every unit is meant to be an instance of a reference model on the Resources page:

* The **unit editor** (`UnitEditorViewModel`) lists makes and models from the reference models whose group matches the chosen modality and whose `UnitType` is empty or equal to it. Saving stores `ReferenceModelID`.
* Older units whose make and model aren't reference models keep their values ("legacy" units) and can still be edited; the editor explains that they can't be compared until linked.
* `DatabaseSchema.LinkUnitsToReferenceModels()` links unlinked units automatically when a matching model appears.
* Renaming a reference model renames its units; a model with linked units can't be deleted.

---

## 7. Resources: reference models and documents

### 7.1 Reference unit models (`Models/ReferenceData.cs`)

* `ReferenceModel`: `Id`, `Modality` (group name), `Make`, `Model`, `UnitType`, `Notes`, dates, `Values` (field key → value), indexer `this[key]`, `FilledCount`, `Completeness`, `ToJson()`, `ValuesFromJson()`, `Clone()`.
* `ReferenceModelSchema` (partial: `ReferenceData.cs` logic, `ReferenceModelFields.cs` the lists, `ReferenceModelRetiredKeys.cs` retired keys and `Upgrade`): `ReferenceField(Key, Label, Section, Kind, Unit, Choices, Hint)` with init properties `Tier`, `Why`, `AppliesTo`, `NumericItems`, `LinkTarget`, `LinkMany`; `FieldsFor(group, unitType = null)` (monitor and PET lists inside their groups, fields for other unit types filtered out), `AllFieldsFor(group)`, `SectionsFor(group, unitType)`, `Validate`, `SplitList`, `JoinList`, `NumbersOf`, `TryParseNumber`, `ComponentFieldsFor(target)`, `RetiredKeysFor(group, unitType)`, `Upgrade(model)` (D116). Values are stored as JSON by key, so fields can be added or renamed without a database change; unknown keys are kept and shown under "Other".
* `ReferenceFieldKind`: Text, Number, Choice, YesNo, List ("; "-joined text), Link (sync Uids). `ReferenceFieldTier`: Core (counted by `Completeness`), Recommended, Optional (under More details in the editor).
* `ReferenceComponents` (`Models/ReferenceComponents.cs`): component catalogues (`ReferenceComponent`, kinds X-ray detector, transducer, collimator) and fitted components (`UnitComponent`): `GetComponents`, `AddComponent`, `UpdateComponent`, `DeleteComponent`, `GetFitted`, `Fit`, `UpdateFitted`, `RemoveFitted`, `DeleteForUnit`, `KindForGroup` (D117). Editors: `ReferenceComponentEditorViewModel` (Resources, third view option on the X-Ray, Ultrasound and Nuclear Medicine tabs) and `UnitComponentsViewModel` + `UnitComponentEditorViewModel` (unit Components tab). Field editors shared by both model and catalogue editors: `ViewModels/ReferenceFieldEditors.cs`.

* `ReferenceModelSeeder` (`Models/ReferenceModelSeeder.cs`): the built-in reference models (D118). `Load()` reads the embedded `ReferenceModels/built-in-models.json` (made by `tools/ReferenceModelGen/gen.py` from the review workbook in `reports/imaging-equipment-reference/`); `Run()` adds the missing ones once per catalogue version (`AppSettings['ReferenceModelSeedVersion']`) with computed Uids (`UidOf`, key `KeyOf(group, make, model)`), values from `ValuesOf` (Other names, Specification source). `Enabled` is false in the test environment. To change the list: edit the workbook, raise `CATALOGUE_VERSION` in the script, run it.

### 7.2 Resource documents

* `ResourceItem`: `Modality` (group or General), `SubType`, `Title`, `FilePath` (portable when copied into `Assets/Resources/<tab>/`, absolute when linked), `Url`, `Publisher`, `Year`, `Description`, plus display helpers (`ResolvedFile`, `FileMissing`, `FileType`, `SourceLine`).
* `ResourceSubTypes.All` (modality tabs), `ResourceSubTypes.General` (Shielding, Dosimetry, Radiation Safety, Company Document, Policy / Procedure …), `For(tab)`.

### 7.3 `Models/ReferenceDataManager.cs`

| Member | Purpose |
|---|---|
| `GetReferenceModels(group?)`, `GetReferenceModel(id)` | Read models. |
| `AddReferenceModel(model)` → id | Validates (make, model, known group) and enforces unique make + model per group. |
| `UpdateReferenceModel(model)` | Saves; renames linked units. |
| `CountLinkedUnits(id)`, `DeleteReferenceModel(id)` | Delete refused while units are linked. |
| `GetResources(tab?)`, `AddResource`, `UpdateResource`, `DeleteResource` | Resource CRUD; deleting removes a library copy only when no other resource uses it, never a linked file. |
| `IsInResourceLibrary(path)`, `CopyIntoLibrary(source, tab)` | Library helpers (adds " (2)" etc. to avoid overwriting). |

Every write (add, update, delete, `CopyIntoLibrary`) calls `ClientAccess.EnsureCanEdit()` first.

* `ReferenceUsage` (`Models/ReferenceUsage.cs`): read once per Resources load. `UnitsOf(model)` lists the units that use a reference model (linked, or unlinked with the same make and model, as `PerformanceAverages.FindUnits`) at the sites the account may see (`ClientAccess.VisibleSiteIds`), as `LinkedUnitRef` (site name, unit label); `FittedCount(component)` from `ReferenceComponents.CountFittedByComponent()`.

### 7.4 CT default protocols (`Models/CtProtocols.cs`)

The four ACR CT accreditation protocols (`AcrCtProtocol` records with reference and pass/fail CTDIvol values), the parameters recorded for each (`Parameters`, `ParametersFor`), storage keys in the model's `Values` (`ctp.<protocol>.<parameter>`), and `Evaluate(protocol, ctdivol, phantom)` → `CtdiStatus` (NotEntered, BelowReference, AboveReference, ExceedsPassFail). Shown on CT models by `CtProtocolsViewModel`.

### 7.5 Performance averages (`Models/PerformanceAverages.cs`)

Tabulates the test performance of **every unit of a make and model at every site**:

* `FindUnits(group, referenceModelId, make, model)`: linked units plus unlinked units with the same make and model in the group.
* `Tabulate(group, referenceModelId, make, model)` → `PerformanceSummary` (UnitCount, SiteCount, UnitsWithResults, SessionCount, OverallPassRate, Metrics, Headline, HeadlineTrend).
* `Summarize(...)`: the pure averaging over `ResultPoint`s (uses `TestStatistics`).

---

## 8. Medical physics testing

All testing code lives in `Models/Testing/`, with view models in `ViewModels/` and the PDF in `Services/TestReportService.cs`.

### 8.1 Protocol definitions (JSON)

**Legacy layer.** The app runs tests from resolved suites (§8.19, §8.20); the protocol-file layer below is a fallback and the source of the one-time suite import. Each unit type has one legacy protocol file. Defaults are in the repository's `TestProtocols/` folder, embedded in the assembly (`LogicalName = TestProtocols.<file>`), and written to the data folder's `TestProtocols/` folder by `EnsureFiles` at start-up. The tests a unit runs now come from its suite (§8.19): these files are read only by the suite seed (`LegacyProtocolMapper`) and as the fallback for a modality whose file is rejected (D35). Editing a file after the seed changes no suite.

| Unit type | File |
|---|---|
| X-Ray (Room) / (Portable) | `xray-room.json`, `xray-portable.json` |
| Fluoroscopy (Room) / (C-Arm) / (Mini C-Arm) / (Cath Lab) | `fluoro-room.json`, `fluoro-c-arm.json`, `fluoro-mini-c-arm.json`, `fluoro-cath-lab.json` |
| CT, MRI, Ultrasound | `ct.json`, `mri.json`, `ultrasound.json` |
| Mammography (Room) / (Stereotactic) / (Monitor) | `mammo-room.json`, `mammo-stereotactic.json`, `mammo-monitor.json` |
| Nuclear Medicine (Gamma Camera) / (PET) | `nm-gamma-camera.json`, `nm-pet.json` |

The shipped protocols are **samples with placeholder limits**. They are only the history of each suite (version 1, release "Imported protocols"): the practice suites in `PracticeSuites/` are built in and become version 2 and the practice default release "Practice defaults" (`PracticeDefaults`, D140).

Shape of a protocol file:

```json
{
  "version": 1,
  "unitType": "X-Ray (Room)",
  "name": "Radiographic room annual survey",
  "description": "…",
  "equipment": ["Calibrated multimeter", "…"],
  "generalNotes": ["…"],
  "tests": [
    {
      "id": "kvpAccuracy",
      "name": "kVp accuracy",
      "section": "Generator",
      "reference": "AAPM Report 74",
      "method": "percentError",
      "resultUnit": "%",
      "decimals": 1,
      "inputs": [ { "id": "kv80", "label": "Measured at 80 kVp set", "nominal": 80, "unit": "kVp" } ],
      "limits": { "min": -5, "max": 5 },
      "criteria": "Measured kVp within ±5 % of the set value at every station.",
      "sample": { "spread": 0.012, "bias": 0.004 },
      "walkthrough": {
        "purpose": "…",
        "equipment": ["…"],
        "steps": ["…", "…"],
        "notes": ["…"],
        "manufacturerNotes": [ { "make": "Siemens", "model": "Ysio Max", "note": "…" } ]
      }
    }
  ]
}
```

### 8.2 `TestProtocol.cs` — protocol model

Legacy model (import source and fallback; §8.1). `TestReportService.ProtocolFor` still returns a `TestProtocol`, built from the session's resolved suite, so the report code keeps this type.

| Type | Members |
|---|---|
| `TestProtocol` | `Version`, `UnitType`, `Name`, `Description`, `Equipment`, `GeneralNotes`, `Tests`, `SourceFile` (not serialised), `Find(id)`, `Validate()` (unit type, unique ids, known methods, inputs, targets). |
| `TestDefinition` | `Id`, `Name`, `Section`, `Reference`, `Method`, `ResultUnit`, `Decimals`, `Inputs`, `Limits`, `Criteria`, `Sample`, `Walkthrough`, `IsChecklist`, `HasTargets`, `FormatResult`, `LimitText`. |
| `TestInput` | `Id`, `Label`, `Nominal` (target / set value), `Unit`. |
| `TestLimits` | `Min`, `Max` (either may be open). |
| `TestSample` | Demonstration-data parameters: `Spread`, `Bias`, `Absolute`, `Scale`. |
| `TestWalkthrough` | `Purpose`, `Equipment`, `Steps`, `Notes`, `ManufacturerNotes`. |
| `ManufacturerNote` | `Make`, `Model` (null = all models), `Note`, `AppliesTo(make, model)`, `Heading`. |
| `TestMethods` | Method names and helpers: `NeedsTarget`. |
| `TestFormat` | `Number(value, decimals)` (no "-0.0"), `Limits(min, max, decimals, unit)` ("± 5.0 %", "≥ 2.90 mm Al" …), `WithinLimits`, `TryParse` (current culture or invariant). |

### 8.3 `TestEvaluator.cs` — how results are worked out (legacy)

Kept as the reference for the Step 3 differential test; suite results come from `SuiteTestEvaluator` (§8.18).

Inputs are stored as a dictionary: input id → reading (or checklist answer). A changed target is stored as `<id>:target`; `TestEvaluator.Target(input, values)` returns it or the protocol's nominal value.

| Method | Result | Typical use |
|---|---|---|
| `value` | Average of the readings | HVL, noise, SNR, dose |
| `percentError` | Worst `(measured − target) / target × 100`, sign kept | kVp, timer, distance accuracy |
| `deviation` | Worst `measured − target`, sign kept | CT number of water, slice thickness |
| `cov` | Standard deviation ÷ mean of repeated readings | Exposure reproducibility |
| `linearity` | `(max − min) / (max + min)` of reading ÷ target | mAs linearity |
| `checklist` | No value; passes when no item is "Fail" | Safety, collimation |

`Evaluate(test, values, notPerformed)` returns a `TestEvaluation(Value, Status, Detail)`. The value is rounded to the test's decimals before comparing with the limits.

`TestStatus` holds the statuses (`Pass`, `Fail`, `Incomplete`, `Not performed`), checklist answers (`Pass`, `Fail`, `N/A`) and `Overall(statuses)`: Fail if any test failed; Pass if every test that was performed passed; otherwise Incomplete.

### 8.4 `TestProtocolService.cs` — loading protocols (fallback)

No longer the source of the tests a unit runs: used by `LegacyProtocolMapper` for the seed and as the fallback for a modality whose suite or file is rejected (D35).

| Member | Purpose |
|---|---|
| `FileNames` | Unit type → file name. |
| `Folder` | Data-folder `TestProtocols/` (tests point it at a temporary folder). |
| `For(unitType)` | The protocol for a unit modality (any spelling); cached. |
| `ProblemFor(unitType)` | A message when the file couldn't be used (shown in the testing dialog). |
| `Default(unitType)`, `Parse(json)` | The embedded default, and JSON parsing (camelCase, comments and trailing commas allowed). |
| `EnsureFiles()`, `Reload()`, `PathFor(unitType)` | Write missing files, clear the cache, file path. |

Since Step 5 the testing screens, reports and demonstration data run on the resolved suite: `TestReportService.ProtocolFor` builds the protocol from the stamped suite version, and `UnitTestingViewModel` (`ViewModels/UnitTestingViewModel.Suites.cs`) opens the testing dialog (`TestSessionEditorViewModel`) on a `ResolvedSuite`. `For` remains the reader for a session with no stamped version and for the seed (D35).

Loading rules: a missing file is written from the default. An unreadable or invalid file falls back to the default (with a problem message). When the shipped default has a higher `version`, the old file is kept as `<name>.v<old>.bak.json` and replaced.

### 8.5 `TestSession.cs` and `TestManager.cs` — storage

* `TestSession`: `Id`, `UnitId`, `UnitType`, `ProtocolName`, `ProtocolVersion`, `TestDate`, `TestType` (Annual survey, Acceptance test, Post-repair, Quarterly QC, Other), `Physicist`, `Status` (`Draft` / `Complete`), `OverallResult`, `Notes`, dates, `Results`.
* `TestResult`: the stored outcome of one test with `TestName`, `Section`, `Method`, `ResultValue`, `ResultUnit`, `Decimals`, `Status`, `LimitMin`, `LimitMax`, `Notes`, `Inputs` (JSON), `SortOrder`.
* `ResultPoint`: a flattened completed result (unit, session, date, test, value, status, limits) used for statistics.
* Stamp columns on `TestSessions` (`SuiteVersionID`, `ReleaseID`, `OverrideMake`, `OverrideModel`, `AssignmentSource`, `ReportTemplate`) are added only by the suite seed upgrade, after its before-upgrade backup. `TestManager` reads and writes them only when they exist, so a database without suites works as before.
* `TestSessionFactory` (`Models/Testing/TestSessionFactory.cs`) makes sessions: `NewFromSuite` (a new test on a resolved suite), `StartFromLast` (from the unit's last completed session, carrying its readings across where the tests still match and noting what changed), `CreateRetest` (the failed tests and their dependants). `Stamp` writes the `SuiteAssignment` onto the session.
* `ReleaseManager` (`Models/Testing/Suites/ReleaseManager.cs`) answers the assignment: `ResolveFor(userId, unit)` for a new session (the user's release pin, else the practice default release), `AssignmentFor(session)` for a stamped session.
* Unit attributes: `TestSession.UnitAttributes` holds the snapshot of the `{unit.<key>}` values the suite was resolved with (`UnitAttributeReader`); reopening, amending and retesting resolve with that snapshot.
* Fleet values: `{fleet.<testId>.<stat>}` (mean, min, max, count of the latest result on each other unit of the same make and model; `Models/Testing/Suites/FleetAverages.cs`) travel in the same snapshot under the keys `fleet.<testId>.<stat>`. `UnitAttributeReader.ValuesFor(Units)` adds them; `UsedKeys` collects them.
* Large suites in the testing dialog: a shared input page is drawn only on its **page home** (`TestSessionEditorViewModel.HomeOf`, `RefreshAllPageVisibility`; other readers show a `SharedPageLink` with Go To); the page views on the cards are built after the first frame by `Controls/DeferredContentControl` (background priority, "Loading…" placeholder); and `Views/PageCellTemplateSelector` builds only the controls of a cell's kind. `XRayRoomTrialRunTests` guards the open time.
* Worked example: `docs/examples/xray-room-suite/` converts the radiographic survey spreadsheet into the X-Ray (Room) suite (guide, generator script and suite file; checked by `XRayRoomExampleSuiteTests`).
* Flat reading keys: a multi-reading input stores `<id>#n` per reading in `TestResult.Inputs` (a single reading keeps `<id>`). `Method` stores `informational` for an informational test, whose status is `Recorded`.
* `TestManager.CountStoredResults(testIds, modality)` takes the id set from `ResolvedSuite.IdSet` / `IdsOf` and counts only that modality's sessions. `TestStatistics.Summarize` and `ByYear` join results through `ResolvedSuite.IdsOf`, which returns the whole set (current id first) for a current or a previous id, so a renamed test keeps its stored results even when they are only under an old id.

`TestManager` (static):

| Member | Purpose |
|---|---|
| `CreateTables()` | `TestSessions`, `TestResults` and indexes. |
| `GetSessions(unitId)` | A unit's sessions, newest first, without results. |
| `GetSession(id)` | One session with its results. |
| `SaveSession(session)` | Insert or update; replaces the results; recomputes `OverallResult`; updates the unit's `LastTested` / `CurrentStatus` from its latest **completed** session. One transaction. |
| `DeleteSession(id)` | Deletes and updates the unit's status. |
| `GetResults(unitIds)` | Every result of completed sessions for the units (every unit when null), oldest first. |
| `CountStoredResults(testIds, modality)` | Results and units stored for the test ids, only in sessions of that modality (every modality when null). |
| `UnitsOfModel(referenceModelId)` | Units linked to a model. |

### 8.6 `TestStatistics.cs` — averages

* `Summarize(points)` → one `TestAverage` per test: mean, SD, min, max, number of results and units, pass rate, limits and the latest result. Pass, Fail and Recorded results count in the averages and history; only Pass and Fail count in the pass rate.
* `PassRate(points)`, `ByYear(points, testId)` (each unit averaged first, so busy units don't dominate), `ZScore(unitMean, fleet)`, `StandardDeviation(values)`.

### 8.7 Testing user interface

| View model | View | Role |
|---|---|---|
| `UnitTestingViewModel` | `UnitTestingPanel`, `UnitPerformancePanel`, `UnitComparisonPanel` | The Testing, Performance and Reference Comparisons tabs of the selected unit. |
| `TestSessionEditorViewModel` (+ `TestEntryViewModel`, `TestInputViewModel`, `WalkthroughEntryViewModel`) | `TestSessionEditorView` (walkthrough entry: `Views/WalkthroughEntryView.axaml`) | The testing dialog. |
| `TestSessionEditorViewModel` (pages part, `TestSessionEditorViewModel.Pages.cs`), `PageConflictViewModel`, `PageConflictVersion`, `ExistingFilesViewModel`, `ExistingFileChoice` | `PageConflictView`, `ExistingFilesView` | Pages inside the testing dialog: loads and saves page keys, Fill From Previous for pages, Export Input Pages… (CSV folder), the shared page conflict dialog (one Keep button per version) and the replace-or-keep question for CSV files that exist. |
| `InputPageViewModel`, `PageTableViewModel`, `PageRowViewModel`, `PageCellViewModel`, `PageViewModel`, `PageNavigation` (`PagePosition`, `PageNavigationShape`) | `Views/InputPageEntryView` | Entry of one input page: cells, rows, keyboard moves, paste, undo, choice picker, live calculated cells. |
| `MeterImportPreviewViewModel` (`MeterImportMappingRow`, `ColumnChoice`) | `MeterImportPreviewView` | The Import Meter File… dialog of a table: column mapping, changes preview, per-cell choice, Apply. |
| `SuiteViewerViewModel` | `SuiteViewerView` | The read-only "View Suite" dialog opened from the unit's Testing tab. |
| `SiteSummaryViewModel` | `SiteSummaryView` | Units of one modality at a site, compared. |
| `PerformanceAveragesViewModel` | `PerformanceAveragesView` | Model-wide averages on the Resources page. |

**`UnitTestingViewModel`** — created by `EquipmentManagerViewModel` as its `Testing` property.

* `Load(unit, site)` reads the sessions and the unit's protocol and marks the analysis tabs as stale.
* `ActiveTab` (bound to the unit tab index) builds the Performance tab (`EnsurePerformance`) or the Reference Comparisons tab (`EnsureComparison`) only when shown.
* Test Results tab: `Sessions` / `SessionSource`, `NewTest`, `OpenTest`, `ViewReport`, `ExportReport`, `DeleteSession`. Clients see only completed sessions and can't add, edit or delete.
* Performance tab: `PerformanceTiles`, `PerformanceTests`, `ChartTests` / `SelectedChartTest` → `HistorySeries` (results over time with limit lines), `PassRateSeries`. Results over time (`UnitTestingViewModel.History.cs`): the range picker `HistoryRanges` / `SelectedHistoryRange` (Last 2 years, Last 5 years, All; `Today` is the test seam) and the Control limits toggle `ShowControlLimits`, which adds the mean and ± 2 SD (`ChartStyle.Warning`) and ± 3 SD (`ChartStyle.Error`) dashed lines from every result of the unit for the test, and markers (`ChartStyle.Markers`) on the shown results beyond them; with fewer than 5 results only `ControlLimitsNote` ("Need 5 results for control limits"). The maths is the pure `Models/Testing/ControlLimits.cs` (`ControlBand`, `ControlFlag`, `IsTrending`); `TestAverage.IsTrending` puts the Trending chip (`StatusBadge Warning`) beside a test in the results list.
* Performance tab: a "No longer in suite" group lists tests with stored results that the unit's resolved suite no longer contains.
* Reference Comparisons tab: `ComparisonSummary`, `ComparisonTiles`, `ComparisonRows` (`ComparisonRow(Unit, Fleet)` with `DifferenceText`, `ZScore`, `IsUnusual` at |z| ≥ 2), `DeviationSeries` (z-score bars), `SelectedComparison` → `TrendSeries` (this unit vs model average by year). The fleet is every unit linked to the same reference model at any site, this unit included; for a client account only the units at its own sites (`ClientAccess.VisibleSiteIds`, D298), and the summary says so.
* `Changed` event: raised after a save or delete so the Equipment Manager refreshes the unit's last-tested date and status.
* Start test from another page (`UnitTestingViewModel.Reveal.cs`): `StartNewTest(unitId)` runs New Test for the unit, `RevealSession(unitId, sessionId, open: true)` opens a stored test session; both wait until that unit's tests have loaded when it is not on screen yet (the newest request wins). Pages ask for them through one navigation, `DashboardDestination.NewTest(siteId, unitId)` / `ExistingTest(siteId, unitId, sessionId)` handled by `HomeViewModel.OpenDashboardDestination` (also `HomeViewModel.StartNewTest(siteId, unitId)` and `OpenTestSession(siteId, unitId, sessionId)`): the Dashboard's Start test and Resume, the Site Workspace's Start Test and Open Test, and the site visit plan. Cancel leaves the unit's Test Results tab on screen. `EditorShown` is the test seam.
* View Suite (`UnitTestingViewModel`, `UnitTestingPanel`): a button on the Testing tab that opens `SuiteViewerViewModel` / `SuiteViewerView`, a read-only dialog of the suite this unit gets for the signed-in user (the suite assignment and its layers shown as on the tab): sections, tests, typeset formulas, limits, criteria and walkthrough. It writes nothing and clients see nothing new (spec `docs/specs/test-suites-stage-b.md` §9).

**`TestSessionEditorViewModel`**

* Built from a `TestProtocol`, an optional existing session and a read-only flag.
* `Tests` (one `TestEntryViewModel` per test, in protocol order; `IsFirstInSection` draws section headers) and `Walkthrough` (one `WalkthroughEntryViewModel` per test).
* `TestEntryViewModel`: `Inputs`, `NotPerformed`, `Notes`, `Evaluation` → `Status`, `ResultText`, `Detail`; re-evaluates whenever an input changes. `ShowWalkthroughCommand` jumps to the walkthrough.
* `TestInputViewModel`: `Value` (reading or checklist answer), `Target` (pre-filled from the protocol, only stored when changed), `IsInvalid`.
* `WalkthroughEntryViewModel`: `Steps` (a list of `WalkthroughStepDisplay(Number, Text, ImagePath, Caption)`), `LoadImagesAsync()` (pictures, on the thread pool, newest request wins via `LatestOnly<T>`; called by `TestSessionEditorViewModel.LoadWalkthroughImagesAsync` when the Testing Walkthrough tab is first shown; the images are released when the dialog closes), `UnitNotes` (manufacturer notes for this unit's make and model), `OtherNotes`, `CriteriaText`, `BackToTestCommand`. Calculation block (step B5): `HasCalculation` (a numeric suite test with a formula; false for a checklist or a test with no formula), `CalculationFormula` (the resolved test's formula, override layers applied), `CalculationSymbols` (`SuiteTestSymbols`, the Symbol field of each input and suite constant), `CalculationResultUnit` and `CalculationLimits` (in the Tests tab's wording, following `LimitText`). The view draws it with `Controls/MathBlock` (§8.18). The Tests tab is unchanged.
* Summary counts: `PassCount`, `FailCount`, `IncompleteCount`, `NotPerformedCount`, `OverallResult`, `ProgressText`.
* Navigation: `SelectedTabIndex` and the `ScrollRequested(tab, index)` event, handled in `TestSessionEditorView.axaml.cs` by scrolling the right list to the entry once the tab has been laid out.
* Test autosave (`TestSessionEditorViewModel.Autosave.cs`, `Services/TestSessionRecovery.cs`): while `CanAutosave` (editable, unsigned, not a trial run) a timer from `AutosaveTimerFactory` (the app's `DispatcherDraftTimer`; null in tests, which call `Autosave()` or `UseAutosaveTimer`) looks every `AutosaveInterval` (5 s) and, when `CurrentState()` changed, writes `BuildSession` as JSON to the account's, unit's and session's file under the data folder's `Recovery/` (temporary file, then move); back at the saved state the file goes. Never the database. `Stored` (any save), `CloseWithoutSaving` and `SaveDraftAfterError` delete it; `FinishClosing` stops the timer. `UnitTestingViewModel.ShowEditor` asks `PendingRecovery()` first (a file older than the stored session's `ModifiedDate` is deleted) and offers Recover (`Recover` opens a new dialog on the recovered session, through the stamped suite version, with the stored state as `_savedState` so it counts as unsaved) or Discard. `AutosaveText` ("Autosaved 14:32") shows under the progress in the footer.
* Commands: `SaveDraft`, `Complete`, `ExportPdf`, `Cancel`. `BuildSession(status)` creates the `TestSession` (results for tests no longer in the protocol are kept unchanged; the stored version and signature are copied, so *Export PDF* of a signed test prints them, and `TestManager.SaveSession` sets them again from the database).
* Multi-reading inputs: `TestInputViewModel.Readings` holds one `ReadingViewModel` per slot. Boxes wrap; an "n" input keeps one empty box after the last filled one, up to 50. Enter moves through `NextReading`.
* Fill From Previous and Start from last copy readings by (test id, input id, index), matched through `ResolvedSuite.IdsOf`.
* Summary: `RecordedCount`. The Recorded badge is `StatusBadge.Neutral`. Suite notices show in `SuiteNotices`.
* Tabs and layout (`TestSessionEditorViewModel.Tabs.cs`, `.Groups.cs`): the Tests tab's tab strip is the **Data Entry tab** (`IsDataEntrySelected`, `SelectDataEntryCommand`, badge `DataEntryBadge` "n tables") then one **section tab** per section (`TestGroups`, `TestGroupViewModel.ProgressText` "done / total"). `ShowDataEntryPane` / `ShowSectionPane` say which pane shows; `IsSideBySide` (the **Tabs | Side by side** toggle, kept per account by `Services/TestingLayoutStore.cs`, `AppSettings` key `Testing.<user id>.Layout`) shows both, Data Entry on the left. Every input page a test of the session reads is drawn once on the Data Entry pane (`DataEntryPages`, `DataEntryList`; `InputPages` holds every page, for evaluation); pages are never on a card. Calculated-only page cells fold under `InputPageViewModel.CellsAllCalculated` / `IsCellsExpanded`; `NotPerformedNote` says a page's test is Not performed. `FirstEmptyPageCell` is where the cursor starts on Data Entry; a read-only or complete session opens on the first section. `ShowPageConflictHint` explains a disabled Complete on a section tab. `SuiteNotices` are summed up by `SuiteNoticeSummary` (details in `SuiteNoticeDetails`). `PageTableViewModel.UsedBy` / `InputPageViewModel.CellsUsedBy` name the tests that read a table or the page's cells (from `PageReadAnalysis.ItemsByTest`). On a card: `FormulaText` (typeset with `MathBlock`), `ReadingsUsed` (`ReadingsUsedTable` / `ReadingsUsedRow`, replaced after a page change only when a value changed, `ReadingsUsedTable.SameValues`; a classic reading redraws only the charts that name its test, `TestChartViewModel.NamesAnyOf`), `EditInDataEntryCommand` (`ShowInDataEntry` highlights the table via `IsHighlighted` / `IsCellsHighlighted` and raises `DataEntryScrollRequested`), and `Charts` (`TestChartViewModel`: the report template's `dataChart` blocks given to a test, drawn by `Controls/DataChartView.cs` from `DataChartBlock.Plot(block, scope, accent)` with the live scope; `ChartLayoutSource` is the test seam). `TestSessionEditorView.FitToWindow` sizes the dialog to the window's content area (`ContentAreaIn`: the window's Content, below ShadUI's title bar) less `EditorWindowMargin`: while it is open the page's dialog host is stretched over it (sidebar and header included) with animation-priority values for its margin and its ancestors' clipping, removed when the view is detached (after ShadUI's 0.2 s fade-out) or `RestoreDelay` after `Closing`.

**`SiteSummaryViewModel`**: `ModalityOptions` (modalities present at the site), `SelectedModality`, `ShowLatest` (latest result instead of average), `Tiles`, `TableSource` (one column per unit, built in code), `ChartTests` / `SelectedChartTest` → `TestSeries` (unit averages with limits), `PassRateSeries`.

The test card that the testing dialog and the live preview share is `Views/TestEntryCard.axaml` (§8.21).

The walkthrough entry (one test's steps, manufacturer notes, criteria) is `Views/WalkthroughEntryView.axaml`, moved out of `TestSessionEditorView`. The testing dialog, the walkthrough editor's preview (§8.21) and View Suite use it. Each step shows its number, text, picture (at most 480 px tall, scaled to the entry width) and caption; clicking a picture opens it full size in the document viewer; a missing file shows "Image missing". View Suite shows step pictures too. Pictures come from `ContentImageStore` (`TestSuites/images`, §8.21).

### 8.8 `Services/TestReportService.cs`

`TestReportService.GeneratePdfAsync` (one test session) and `GenerateCombinedPdfAsync` (a day's sessions at a site, for the visit report) are the one entry point. The template version is `session.TemplateVersionID`, or Standard version 1 when it is null (architecture.md D63); it was stamped when the session was created: the release item's make template for the unit's brand, else its default (D141), so no report path resolves a template itself. `ReportContextBuilder` builds the `ReportContext` on the UI thread; `ReportRenderer` (below) draws the PDF on the thread pool. The fixed composer, `TestReportData` and `ReportImages.AttachAsync` were removed in step D2. US Letter, Lato.

**Test report templates (step D1, renderer).** A report is made from a template version: a layout of blocks in header, body and footer regions. Since step D2 every test report PDF is drawn by this renderer; the Standard seed and the golden fixtures below support it.

`Models/Reporting/`: `ReportLayout` (page and style settings, and the blocks of each region; a `ReportBlock` has a type, settings, an optional `When` formula, `Tags` and `hideWhenEmpty`); `LayoutJson` (reads and writes the layout JSON; a file that does not read, such as one with an unknown property or block type, is refused with its JSON path); `BlockCatalogue` (every block type: placement, properties, renderer); `TemplateValidator` (problems as `TemplateProblem` values, picture and font checks passed in through `TemplateChecks`); `ReportTokenNames`; and `ReportTemplateManager`, the store on `VersionedStore` (tables `ReportTemplates`, `ReportTemplateVersions`, §3.3; create, draft, save, publish, retire, delete, `LayoutFor(templateVersionId)` and the file exchange below, each write behind `ClientAccess.EnsureAdministrator`). Related files in the same folder: `BlockPresets`, `BlockSummaries`, `BlockTargets`, `LayoutEditor` and `TemplateDiff` (report designer, §8.22) and `TemplateExchange` (template files, below). Template pictures (the `image` property of the `image` block) are stored by a `ContentImageStore` on `ReportTemplates/images` (§10).

`Services/Reporting/ReportRenderer.cs` (QuestPDF) makes the PDF from a layout and a `ReportContext`, on the thread pool. `Render` draws the header, body and footer regions in order. A block whose `when` formula is false is left out; a block tagged `internal` is left out of a client copy (`RenderOptions.ClientCopy`, the default unless Internal Copy is ticked); a block with `hideWhenEmpty` and no data is left out. A block whose renderer throws is drawn as a visible failed-block box and the report is still made. `ComposeBlocks` draws a list of blocks, and is also used by the columns block.

Block renderers: `Services/Reporting/Blocks/` (`SimpleBlocks`, `PanelBlocks`, `SessionBlocks`, `TableBlocks`, `LayoutBlocks`, and `ReportStyle` for shared styling). Each implements `IBlockRenderer` (`Services/Reporting/IBlockRenderer.cs`) and is listed in its file's `All`, which `BlockRenderers.cs` collects. A renderer reads only the `ReportContext` and draws; it never reads the database.

`ReportContextBuilder` builds the `ReportContext` on the UI thread. The resolved suite, protocol, release name, letterhead and current user are always read; the previous test session, key images, follow-ups, chart history (the newest sessions up to the reported one: later dates, and later sessions of the same date, are left out) and picture bitmaps (formula pictures, line charts drawn off screen, template images through `ContentImageStore`) only when a block of the layout needs them. An optional item that fails is logged and left out; the report is still made.

Input pages in reports (P5): the `readings` block has the boolean option `showPages` (default true; `BlockCatalogue.Entries.cs`). When a `readings` block in the layout has it on, `ReportContextBuilder.PagesOf` fills `ReportContext` with the `ReportPageTable` values of each test's pages (by block id and suite test id, read through `context.PagesFor`; calculated cells are evaluated with `PageEvaluator` for every item (`ReportPageData.SlotsOf`), see §14.3). `TableBlocks` prints each page table under its test; yes/no columns print Yes / No and text wraps. `Services/Reporting/Blocks/PageTableLayout.cs` (`PageTableLayout.Plan`, `PageColumnKind`) works out the widths and splits a wide table into column groups (`MinColumnPt` = 60 pt, board-approved 2026-11-10; the row label column repeats in each group, and 9 columns give 5 + 4).

`ReportTokens` expands `{name}` tokens (names from `ReportTokenNames`) and `[[ ... ]]` optional segments: inside a segment, an empty or unknown token, or a zero count, drops the segment; outside one, a zero count prints `0`. `{page.number}` and `{page.count}` are left for the page layout.

Standard seed: `ReportTemplateManager.SeedStandard` creates the template `Standard` with published version 1 from `ReportTemplates/standard.json`, once, under the marker `ReportTemplateSeedCompleted` in `AppSettings`; the suite seed calls it. A null `TemplateVersionID` means Standard version 1 (architecture.md D63). At start-up `ReportTemplateManager.RefreshBuiltInStandard` replaces a stored Standard version 1 that is still exactly the 2.0.13 built-in; a user's template is never changed (D65).

**Template files and release bundles (Stage D).** `Models/Reporting/TemplateExchange.cs` is the file form of one template version, `Name.olympus-template.json` (pictures embedded as base64 in a top-level `images` property; a ZIP, `.olympus-template.zip` holding `template.json` and `images/*.png`, when that text would pass 20 MB), built on `ExportEnvelope` (§8.19). The JSON holds `format` (`olympus-report-template`), `schemaVersion`, `exportedAt`, `exportedBy`, `app`, `template` (name, scope, description), `version` (number, state, published date, change note, content hash) and `layout`. `Export` embeds every picture the layout names; a picture missing from the Assets folder is left out and listed. `Read` is strict and never throws: it returns a `TemplateFileRead` whose `Errors` are `TemplateFileIssue(Path, Message)` values with the JSON path (`layout.body[2].type`). It refuses an unknown property, an unknown block type, a newer schema, a scope that is neither `Any` nor a modality, and a content hash that does not match the layout, so a half-read file is never stored. `ImagesOf(layout)` lists the stored picture paths a layout names (columns included) and `PrepareImages` stores the file's pictures through a caller-supplied store and points the blocks at the stored names; a block whose picture is not in the file loses it with a warning, and a picture that cannot be stored refuses the import. The manager's side: `ReportTemplateManager.ExportVersionFile(versionId, out isZip, out missingImages)`, `StoreImportedImages(layout, images)` (pictures are stored before the draft that names them), `ImportDraft(read, sourceNote, replaceExistingDraft)` (creates the template when the name is new, refuses a scope that differs from an existing template, refuses over an existing draft unless replacing, audited as `Imported`) and `GetTemplateByName(name)`. Nothing imported is ever published: a physicist or administrator publishes the draft like any other.

`Models/Testing/Suites/ReleaseBundle.cs` is the release bundle, `Name.olympus-release.zip`: `release.json` (`format` `olympus-release-bundle`, `schemaVersion` 1, or 2 when an item has make templates, release name and notes, and per modality the suite file and its content hash, unless the item uses Standard version 1 the template file, name and content hash, and `makeTemplates`: per make the template file, name and content hash) plus `suites/<modality>.olympus-suite.json` and `templates/<name>-v<n>.olympus-template.json` files. It holds no database ids: versions are matched by content hash. `Export(releaseId, out notices)` needs every version to be published or retired (it has a hash) and every picture to be in the Assets folder (a missing one refuses the export, because the content hash could not match again); `Read(bytes)` is strict like the template reader (`ReleaseBundleRead`, with `Errors`; entries over 64 MB refuse it); `Import(bundle)` imports each suite and template file as a draft (audited by the managers; an item that cannot be imported gets its own "refused" line and the others go on), leaves alone what is already here as a published version with that hash or as a draft with that content, and does not replace a draft that has other content (its line says so); `Status(bundle)` gives a `BundleItemStatus` per modality (each side `Published`, `DraftImported` or `Missing`, with a line such as "Version 3 is published" or "Standard (default)"); `CreateRelease(bundle)` makes a draft release (name made unique when taken) with one item per modality, only when every item is published with the bundle's hash. Release bundles are administrator-only, like every other write.

Golden fixtures: `Tests/Olympus_2.Tests/Fixtures/reports/` holds one text file per case (for example `ct-base.txt`, `mri-base.txt`, `key-images.txt`, `retest.txt`, `signed-amended.txt`, `legacy.txt`), which the golden test compares with the renderer's output. The fixtures are frozen from 2.0.13's composer, which is gone; no code writes them, so a changed renderer output is fixed in the renderer, not by regenerating the files.

### 8.9 Due dates (`Models/Testing/TestSchedule.cs`)

* Each modality has a standard interval in months (table `TestIntervals`, Admin › Test Intervals; `DefaultIntervalMonths` = 12 when none is stored). A unit can override it with `Units.TestIntervalMonths` (unit editor › Test interval): null = the standard interval, 0 = not scheduled.
* A unit is due its interval after `Units.LastTested` (its latest completed session). `StateOf(lastTested, months, today)` → `DueState` NotScheduled, NeverTested, Overdue, DueSoon (within `DueSoonDays` = 30) or UpToDate; `Evaluate` gives a retired unit `DueState.Retired` ("Retired", no next due date; `UnitWork` maps it to Not scheduled, but the work views leave retired units out). `Evaluate(unit, intervals, today)` → `DueItem` (next due date, state text, interval text, calendar `TaskName`). `GetSchedule(units, sites, today)` lists every unit, most urgent first.
* `IntervalChoice` (months + label, equal by months) feeds the combo boxes: `ModalityChoices(current)` for the Admin page, `UnitChoices(standard, current)` for the unit editor. Both lists end with "Custom…" (`CustomChoice`, a marker that is never stored): the editors then take a whole number of months, 1 to `MaxCustomMonths` = 120 (`TryParseCustom`); the Admin row saves it on Apply (`ModalityIntervalRow.ApplyCustomCommand`), the unit editor on Save. A stored custom value is listed as its own choice ("Every 14 months").
* Shown on: the Dashboard (attention tiles and the Needs attention worklist; an overdue row's Schedule button opens the New task dialog pre-filled with an all-day "Test due" task for the unit, saved only on Add task; `HasOpenTask`), the unit's Details tab (Next Due, Interval) and the site summary's Next due tile.
* **Exports** (the Today panel's Export menu, `DashboardViewModel.Exports.cs`): *Export to Calendar (.ics)…* (`CalendarExportViewModel` / `CalendarExportView`: Next 30 days, Next 90 days or All future tasks (`CalendarExportRange`, 10 years), Only my tasks for administrators, the units' due dates) writes the schedule's tasks the viewer sees (`GetTasksInRange`) and, optionally, each unit's due date in the range as an all-day "Test due" entry unless the unit has an open task (`CalendarExport.Events` / `Build`). `IcsWriter` (pure, RFC 5545): UID `task-<id>@olympus` / `due-unit-<unitId>@olympus`, DTSTAMP and one SEQUENCE per file (minutes since 2020, so a newer file updates the entries already imported), all-day entries as DATE with DTEND the next day, timed entries in UTC, LOCATION = the site and its address, TEXT escaping, folding at 75 octets. *Billing Export…* (administrators and physicists; `BillingExportViewModel` / `BillingExportView`: first and last month, last month by default, Signed only on by default) writes `BillingRecords.Read` (Complete test sessions tested in the months: site, unit, modality, test type, suite or protocol, test date, signed date, physicist, retest = `RetestOfSessionID` or assignment source `retest`) as `BillingCsv.Build`: one row per test session, a blank line, then the counts per month, site and modality; UTF-8 with a byte-order mark and `CsvWriter` quoting. Tests: `Services/IcsWriterTests.cs`, `Integration/BillingAndCalendarExportTests.cs`.
* **Plan Week** (the Today panel's calendar-range icon, administrators and physicists; `DashboardViewModel.Planning.cs`, `WeekPlanViewModel` / `WeekPlanView`): `ReadWeekPlanInput` reads the units in use, their schedule, `OpenTaskUnitIds` / `OpenTaskNames` and the physicists (the viewer; for an administrator also every `CalendarTaskRepository.GetUsers()` account named as a unit's Primary physicist, `WeekPlanner.IsPrimaryPhysicist`: full name or username, ignoring case). `WeekPlanner` (pure, `Models/Testing/WeekPlanner.cs`): `Candidates` (overdue, never tested or due within the window, default `DefaultWindowDays` = 45, of a site, not on the calendar), `Rank` (per site: most overdue units, then the earliest due date, never tested first), the time per unit from `MinutesByModalityGroup` (the per-modality minutes table: CT 90, MRI 120, X-Ray 45, Mammography 60, Fluoroscopy 60, Ultrasound 30, Nuclear Medicine 90; `OtherMinutes` 60), `Pack` over `WorkingDays` (Monday to Friday, not before today): each site the first free day, then the first day with room up to the daily limit (`DefaultDailyLimitMinutes` = 420); a site that fits nowhere (or alone is over the limit) gets null = Next week. The dialog has Week (this week to in 3 weeks, next week by default), Physicist, Units due within and Daily limit; each site row a tick and a day drop-down; the day totals turn red over the limit. Create Tasks saves `WeekPlanner.Tasks` one by one with `CalendarTaskRepository.SaveTask`: an all-day "Site visit: <site>" task linked to the site and an all-day `DueItem.TaskName` task linked to each unit (work state Scheduled), assigned to the physicist. Tests: `Calculation/WeekPlannerTests.cs`, `Integration/PlanWeekAndWorkloadTests.cs`.
* **Physicist Workload** (`Models/Testing/PhysicistWorkload.cs`; the Units by modality panel's Workload… button, administrators; `WorkloadViewModel` / `WorkloadView`, a viewer dialog): `Build` gives a `WorkloadRow` per primary physicist (units in use grouped by trimmed `Units.Owner`, ignoring case; "No primary physicist" last): sites, units, due in 30 and 90 days (`IsDueWithin`: due soon or up to date), overdue (with never tested), Draft test sessions (`DraftsByUnit`) and open follow-ups. `Sites` lists the sites with units in use and their physicist ("Mixed" when several). Reassign… opens a panel under the list; Reassign calls `EquipmentManager.ReassignSite` (`EquipmentManager.Reassign.cs`, administrators only, one transaction): every unit of the site and the site get the physicist (blank clears), each change an Owner row in the audit trail as a unit or site edit.
* **Work state** (`Models/Testing/UnitWork.cs`): `UnitWork.Of(dueState, SessionProgress, hasOpenTask, hasOpenServiceCall)` → `WorkState`; the first that applies, in this order: a Draft session (Being tested), the latest session Complete and unsigned (Report being finalized), an open service call (Awaiting service), the latest signed session failed with no session naming it in `RetestOfSessionID` (Awaiting retest), an open calendar task named `DueItem.TaskName` (Scheduled; calendar tasks have no unit column, the name is the link), the latest signed session's report delivery sent and not acknowledged (Report sent); otherwise the due state (Done, Due soon, Overdue, Not scheduled). `UnitWork.For(schedule)` reads it for every unit (`SessionProgressByUnit`, `OpenTaskNames`, `ServiceCalls.OpenUnitIds`, `ReportDeliveries.All`). Nothing is stored.
* **Dashboard charts** (`Models/DashboardCharts.cs`, `DashboardViewModel` Charts region): the chart carousel (opened from the Charts button as a flyout; arrows and Go to chart step through it, there are no position dots). `DashboardCharts.Load` builds 31 `DashboardChart`s as data (title, `DashboardChartKind` Pie, Columns, Rows or Line, `ChartValue`s, empty text, `Note` = what is counted and the period; `IsMeasure` when the values are medians, not counts, so a zero is data; `Lines` (`ChartLine`) for a line chart with several lines, drawn with a legend of each line's overall value, `ChartCarousel.HasLineLegend`), in seven groups: equipment (modality, site, make, primary physicist), due dates (work state, due state, overdue by site and by modality, units due per month, time since last test, due in 90 days by physicist (`DueByPhysicist`, row chart, `PhysicistWorkload.IsDueWithin`)), testing (12 months: tests completed per month, overall result, physicist, modality, failed test results per month, most failed tests; report turnaround: `TurnaroundRow` per signed complete session from `TestSessions.SignedDate` and `ReportDeliveries`, `Turnaround` = median days from the test date to signed, sent and acknowledged per month of the test (three lines, a gap in a month without tests), `TurnaroundPhysicists` / `TurnaroundSites` = median days to report sent, slowest first, the rest folded into "Other" with their pooled median; `Median`, `RoundDays` (whole days, a half up)), follow-ups (open by severity, opened per month, open by age), QC (records by result over 30 days, per week over 12 weeks), test equipment (calibration state, category) and radiation safety (shielding designs by status, completed verifications by result, dose reports per month and by exam type). Each chart has a pure builder (unit-tested without a database); `Load` reads through `Read(table, …)`, which gives an empty chart when the area's table does not exist yet. Pies keep the 8 largest groups (`MaxSlices`), row charts 10 (`MaxRows`), the rest "Other". The view model's `Charts` is the shared `ChartCarousel` (`ViewModels/ChartCarousel.cs`, also the Client Dashboard's): one chart at a time (`Index`; `NextCommand` / `PreviousCommand` wrap, `GoToCommand` for the Go to chart dropdown's `Titles` (the view runs it on a pick, then resets the dropdown to its placeholder); `Title`, `Note`, `Position`, `Series`, `XAxes` / `YAxes` (row charts: names on Y, largest on top), `Legend`, `IsPie` / `IsAxes` (any axis chart), `HasData` / `EmptyText`); a reload (`RefreshCommand`, `Load`) keeps the chart shown by its title. The view puts the arrows at the sides of the chart. `ModalityBreakdown` stays the modality chart's slices.

### 8.10 Test equipment (`Models/Testing/TestInstrument.cs`, `InstrumentManager.cs`)

* `TestInstrument`: name, category (`Categories`), make, model, serial number, calibration date and due date, laboratory, certificate number, notes, `IsRetired`. `StateOf(due, day)` → `CalibrationState` NotRecorded, Expired, DueSoon (30 days) or Current.
  * Check sources (category `CheckSourceCategory`, `IsCheckSource`): `Nuclide`, `Activity` + `ActivityUnit` (`ActivityUnits`), `ActivityReferenceDate` and optional `ActivityReferenceTime` (`ActivityReferenceMoment`); `ActivityMBq`, `ActivityOn(at)` / `ActivityMBqOn(at)` (decay-corrected from the moment through the radionuclide data; "now" callers pass `DateTime.Now`), `ActivityDisplay`. Meters (`ReadingCategories`): `MaxReading` + `ReadingUnit` (`ReadingUnits`). `InventoryDetail` is the grid's "Source / range" text ("Cs-137 · 8.54 µCi today", "Max 1,000 µSv/h").
* Table `TestInstruments`; table `TestSessionInstruments` (SessionID, InstrumentID, and a copy of the name, make/model, serial number and calibration due date) so a session's record doesn't change when an instrument is recalibrated. `TestSession.Instruments` (`SessionInstrument` records) is loaded by `TestManager.GetSession` and replaced by `SaveSession`; deleting a session or unit removes its rows.
* `TestManager.SaveSession` refuses to save a **Complete** session that used an instrument whose calibration had expired by the test date (`InstrumentManager.CalibrationProblem`); drafts may.
* `InstrumentManager`: `GetInstruments(includeRetired)`, `GetInstrument`, `GetCheckSources()` (active), `Save` (validates name, dates and `FieldProblem`: positive activity and maximum, each with a known unit), `Delete` (only if no test session or shielding verification used it; otherwise retire), `UsageCount` (sessions + verifications), `GetCalibrationsDue(today)` (Dashboard), `CalibrationProblem(instruments, date, record)` (also used by shielding verifications). `Save` also refuses a reference time outside 00:00–23:59; `CreateTables` adds `ActivityReferenceTime` idempotently; the audit records it as `HH:mm`.
* UI: the **Test Equipment** page (`TestEquipmentViewModel`, physicists and administrators: add, edit, retire, delete; "Source / range" column) with `InstrumentEditorViewModel` (the due date defaults to one year after the calibration date; a Check source section — nuclide, activity and unit, reference date, live `ActivityTodayDisplay` — and, for reading categories, Maximum Reading + unit; fields of other categories aren't stored). `InstrumentEditorViewModel.ForCheckSource(dialog, existing)` is the add/edit check-source dialog (category fixed, "Add Check Source") for the verification editor; register `InstrumentEditorView` with the page's `DialogManager`; the testing dialog's **Test Equipment** tab (`InstrumentChoiceViewModel`: an instrument expired at the test date can't be ticked; a completed session keeps the calibration it recorded, a draft picks up a newer one).
* Equipment kits, checkouts and bookings, constancy (`SyncSchema.Version` 26; tables created by `InstrumentManager.CreateTables`, removed with their instrument by `InstrumentManager.Delete`; staff only, like `TestInstruments`; not audited): **kits** (`Models/Testing/InstrumentKits.cs`: `InstrumentKit` name, modality or any, instrument ids; tables `InstrumentKits` + child `InstrumentKitItems`), edited in the Kits dialog of the page (`InstrumentKitsViewModel` / `InstrumentKitsView`); the testing dialog's Use Kit (`SessionEquipmentViewModel.Kits.cs`: the unit's modality's kits, `Apply` ticks the listed instruments not expired at the test date and writes `KitNote`: ticked, skipped, held by someone else); the site visit plan's `EquipmentWarnings` (`SiteVisitViewModel.Equipment.cs` → pure `InstrumentKits.VisitWarnings`: calibration due before the visit day, retired, booked or checked out by another account). **Checkouts and bookings** (`Models/Testing/InstrumentBookings.cs`, one table `InstrumentBookings`: `Kind` Checkout with `EndDate` null while out, or Booking with a date range; `BookingProblem` refuses an overlap naming the holder; `HeldOn` ignores the signed-in account's own): the page's With and Booked columns, the detail pane's With line and BOOKINGS list, Check Out / Return (signed-in account, today) and Book… (`InstrumentBookingViewModel`), also on the right-click menu (`TestEquipmentViewModel.Bookings.cs`). **Constancy** (`Models/Testing/CheckSourceConstancy.cs`, table `CheckSourceReadings`; no check-source readings were stored anywhere before): Record Reading (`ConstancyReadingViewModel`: date, measured activity and unit, instrument used, notes) and the detail pane's CONSTANCY chart of a check source (`TestEquipmentViewModel.Constancy.cs`: % difference of measured from the certificate activity decayed to the day, `ExpectedActivity` in the reading's unit, ± 5 % warning and ± 10 % action lines, `ChartStyle`).

---

### 8.11 Signing, amendments and the audit trail (`Models/Audit/AuditTrail.cs`)

* `TestManager.Sign` records name, credentials and date on a completed test. A signed test is locked: `SaveSession` refuses a change without `TestSession.AmendmentReason`, bumps `Version`, keeps the signature, and writes the reason to the audit trail. Signed tests can't be deleted.
* Check before signing: `UnitTestingViewModel.Sign` first runs `SignCheckFor` (the stored session, `TestManager.GetPreviousCompleted`, and through the stamped suite version `ResolvedSuite.IdsOf` and `SuiteDependencyGraph.DependsOn`) into the pure `Models/Testing/SignCheck.Find`: Not performed with no note (a test made Not performed by a test it reads is left out), a sharp change (`TestSessionFactory.IsSharpChange` at the suite test's change flag, `changeFlagOf` from the stamped suite, `DriftThresholdOf`) with no note, Fail with no note. Nothing found: Sign Test as before; otherwise `SignCheckViewModel` / `SignCheckView` (registered by `EquipmentManagerViewModel`) lists one line per test with Go to test (opens the testing dialog and `ShowTest(testId)`), Go back and Sign anyway (then Sign Test).
* Sign All (site visit plan, `ViewModels/SiteVisitViewModel.Signing.cs`): `SiteVisitReport.ToSign` (the day's completed, unsigned tests) → one `SignTestViewModel` (general constructor; it only takes the name and credentials) on the plan's `InnerDialog` → `SignCheck.ForStored` per session (the same read as `UnitTestingViewModel.SignCheckFor`) → nothing found: sign; otherwise one `SignCheckViewModel` built from `SignCheckGroup`s (a heading per test session, no Go to test) → Sign anyway → `BulkSign.SignAll`: `ClientAccess.EnsureCanEdit` and the name checks once, then `TestManager.Sign` per session (own transaction and audit entry), one `BulkOutcome` each; a failure is logged and named in the plan's message. `BulkSign.MarkSentAll` does the same with `ReportDeliveries.MarkSent` (Mark Reports Sent on the plan: ticked `VisitSessionRow`s, one Sent on date; Mark all signed as sent on the Test Results tab: the unit, today). The plan's `changed` callback is `UnitTestingViewModel.Refresh`.
* Report email (glossary): Email Report… on the Test Results tab (`UnitTestingViewModel.Email.cs`; a signed test, or a completed unsigned one: Sign and Email runs `SignThen`, the check before signing and Sign Test, then continues) and Email Reports on the visit plan (`SiteVisitViewModel.Email.cs`; the ticked signed reports, one PDF each or the combined visit report). `ReportEmailViewModel` / `ReportEmailView` is the compose dialog (To from `ReportEmail.DefaultRecipient`: the primary contact, else the first with an email address; the body from the constant `ReportEmail.DefaultBodyTemplate`: no stored practice setting, because `AppSettings` takes no new settings and a synced table was out of scope). `ReportEmailSending` writes the email draft (`Services/EmailDraftFile.cs`: hand-written MIME, `X-Unsent: 1`, no From, RFC 2047 subject and file names, base64 in 76-character lines, CRLF; MimeKit is not a dependency) to the temporary reports folder, opens it with `LauncherService.OpenEmailDraftAsync` (`.eml` only), then asks Did you send it?: Yes is `BulkSign.MarkSentAll` with today. PDFs are always client copies. Test seams: `Composer`, `Signer`, `Check`, `Email.Launch`, `Email.PendingYes`.
* `AuditTrail.Record` / `RecordChanges` write inside the caller's transaction. Units, users, sessions, results, contacts, QC, follow-ups and dose reports are audited. Admin › Audit Trail lists the latest 2000 entries.
* Start-up: WAL journal, `busy_timeout` 5 s on every connection (`Db.Open`), `PRAGMA quick_check` logged if it fails.

### 8.12 Follow-ups and retests (`Models/Testing/TestIssues.cs`, `TestSessionFactory.cs`)

* Completing a test session opens one follow-up per failed test result; completing a shielding verification opens one per failed barrier (`TestIssues.OpenForVerification`: SessionID 0, `VerificationID`, TestID `verification:{id}:{barrier key}`, name "Shielding verification · {barrier}"; `Get` joins sessions or verifications for the unit; architecture.md D26) and one per void (`VerificationVoidTestId`: `verification:{id}:void:{void key}`, "Shielding verification · {barrier} · void {label}"); a barrier failing only because of voids gets no barrier follow-up (D27). The Follow-ups page (the detail-pane rule; `FollowUpViewModels.cs`, `.Insights.cs`, `.Timeline.cs`) loads open and resolved follow-ups and shows them two ways under one View switch: **Inbox** (folders Open, Needs site notice, Escalated, Critical, Major, Minor, Resolved and one per site with open ones; the list puts follow-ups whose site was not told first, then escalated ones). **Escalation** (`Models/Testing/FollowUpEscalation.cs`, pure, derived, never stored): an open follow-up whose site is not told after more than `SiteNotToldDays` = 7 days, or a Critical one open more than `CriticalOpenDays` = 30 days; constants, not settings (no Admin section for follow-up limits, and `AppSettings` takes no new settings). Shown as a Fail badge on the inbox row ("Not told 9 days", else "Open 41 days"; `IssueRow.IsEscalated`, `EscalationText`, `EscalationTip`) and as the chip of the Dashboard Needs attention row (`WorkItem.Escalation`, error colour, escalated rows first) and **Timeline** (one lane per unit, a bar from opened to resolved or today, a mark where the site was told; Show Resolved; whole history or Last 6 Weeks; `FollowUpTimelinePanel` in `Views/FollowUpsView.Timeline.cs` places items by share of the range). The insights strip above both counts open follow-ups by age band (stacked by severity) and by site; a bar filters both views (`FollowUpInsightFilter`, removable chip; on the timeline other bars are dimmed). The selected follow-up opens in the pushed detail pane: history, severity and date told (Save Details), resolution, artifact records, and Mark Site Told · Assign · Resolve; its site and unit link to the Site Workspace while `SiteWorkspaceNavigator.IsAvailable`.
* **Corrective action loop**: `TestIssues.ServiceCallID` (nullable, synced, hidden from clients; `SyncSchema.Version` 25) names the service call that fixes a follow-up. The service call editor (`ServiceCallEditorViewModel`) lists the unit's open follow-ups and those already linked under "Follow-ups this call fixes" (`FollowUpChoice`); `ServiceCalls.Add`/`Update` take the ticked IDs (`fixes`, null = leave the links) and audit each change on the follow-up (field `ServiceCall`); deleting a call clears its links. Saving a call newly closed that fixes a follow-up offers Book Retest (`RetestOffer.Show`): `RetestBooking.Book` adds an all-day calendar task today named `DueItem.TaskName` and linked to the unit (nothing when the unit already has an open task). `UnitWork.Of`: a failed signed session without a retest is Scheduled, not Awaiting retest, while a calendar task is open. The Follow-ups detail pane shows the linked call (Service call line, `IssueRow.ServiceCall`), its logged and closed events in the history (`FollowUpHistoryEntry.Service`), the retest resolution text, and Log Service Call (the editor with the follow-up ticked; the page has its own `Dialog`).
* Retest failed tests (unit Test Results tab) opens the testing dialog with only the failed tests; completing it sets `RetestOfSessionID` and links the original's follow-ups. Linking also resolves the original's open follow-ups whose test the retest passed (every result of that test Pass) with "Retest passed on {retest date}" (`TestIssues.ResolvePassedByRetest`, `RetestPassedPrefix`, inside `LinkRetest`'s transaction); a failed or missing test stays open. A retest, like Start From Last, copies the page keys of the earlier session (`TestSessionFactory.CopyPages` → `PageCopier`): the pages of the failed tests start empty (`failedIds`), the other pages are copied once per session, and a toast reports what was dropped.
* **Site response** (D305): `TestIssues.RespondAsClient` lets a client account answer a told, open follow-up of its site (Service booked or Fixed, date, note; columns `ClientResponse*`, read through `ResponseColumns`/`ReadResponse`). The Client Dashboard's follow-up rows have *Respond…*; the Follow-ups page shows it in the detail and history. Client visit and retest requests are `Models/ClientRequests.cs` (Client Report Viewer *Request a Visit*/*Request a Retest*, Client Dashboard *Requests*, staff Dashboard Needs attention *Schedule*/*Decline*, `DashboardViewModel.ClientRequests.cs`).

### 8.13 Testing dialog time-savers and keyboard entry

* Previous values: the newest other completed test (`TestManager.GetPreviousCompleted`) is shown beside each test and in the Summary; a change over 10 % (`TestSessionFactory.IsSharpChange`) is flagged.
* Copy Previous Readings fills only empty fields and ticks the instruments used last time that are still in calibration. Readings are deliberately not pre-filled on open, so a test can't be completed with last year's numbers by accident.
* Import Meter File reads a Name/Value/Unit CSV (`Services/MeterImport.cs`) and fills fields by label, or by test name for single-reading tests.
* Input pages (`Views/InputPageEntryView`, key handling in `OnCellKeyDown`): Tab and Shift+Tab move across cells, Enter and Shift+Enter down and up, Ctrl+Enter adds a row in an open table, Up and Down move between rows, Delete clears a cell (Ctrl+Delete a row), Ctrl+V pastes a block (`PageClipboard`, `PageTableViewModel.PasteText`, `InputPageViewModel.PasteText` / `PasteCellText`), Ctrl+Z undoes the last page change (one paste is one undo). A choice column shows a picker. An open table shows `PageRowRule.DisplayedRows` rows and gains a row while testing; calculated cells update live through `PageEvaluator` (every calculated item, read by a test or not). The header and every row of a table share one grid: the row-label column is a shared size group (`PageRowLabel`, as wide as the widest label) and every column is `PageCellMinWidth` wide with `SpaceSm` between, so cells and calculated values sit centred under their column titles. Page values are stored as the flat `TestResult.Inputs` keys of `PageKeys` (`PageRevisions` loads a shared page, a difference at equal revision opens `PageConflictView`).
* Fill From Previous (`TestSessionEditorViewModel.FillFromPrevious`) copies the readings (`TestSessionFactory.CopyReadings`) and then the page keys (`FillPreviousPages` → `TestSessionFactory.CopyPages` → `PageCopier`); a toast tells what was dropped (rows beyond `maxRows`, missing keys, changed labels, conflicted pages). Start From Last does the same when the session is made.
* Import Meter File on a table (`PageTableViewModel.ImportMeterFile`, `Services/MeterImport.Table.cs`, `MeterImport.Apply.cs`, `Services/TableImportTypes.cs`): `MeterImport.ParseTable` maps file columns to table columns (the table's `Import` settings and aliases), `ApplyToTable` builds a plan, `MeterImportPreviewViewModel` shows the changes and the user ticks the cells to change; `Apply` writes them as one undo step. Nothing is remembered between imports.
* CSV export (P5b): the **Export CSV…** button of one table (`PageTableViewModel`, shown only in a test session) saves that table as one CSV file; **Export Input Pages…** in the testing dialog (`TestSessionEditorViewModel.ExportInputPages`) writes every table of every page, and the page cells, into a folder, one file each. Both use `ViewModels/PageCsvRows` (rows as shown), `PageCsvText` (BOM; an apostrophe before text cells that start with `=`, `+`, `-` or `@`; quoting is `CsvWriter.Field`) and `PageCsvFiles` (file names, writes); `ExistingFilesViewModel` asks Replace or keep when files exist. Both work read-only and write no audit row.
* Keyboard: the cursor starts in the first empty reading; Enter moves to the next reading (`NextInput`, skipping Not performed); the live result, limits and previous value sit beside the first reading of each test; Ctrl+S saves a draft, Ctrl+Enter completes.
* Insert Standard Finding (`Views/StandardFindingPicker`, `StandardFindingPickerViewModel`): an icon button on a failed test's card (`TestEntryViewModel.ShowFindingPicker`, `FindingPicker`) and a button under the session notes (`TestSessionEditorViewModel.SessionFindingPicker`), hidden in a read-only session. Its dropdown reads the practice's standard findings once per dialog (`StandardFindingEntries`) when it opens, lists those for the test (or, by the session notes, for any failed test) first, then the rest for the unit's modality (`StandardFindings.Ordered`), with a filter box; picking one appends `StandardFindings.TextOf` to the notes (`Append`). The entries are kept in the Standard Findings dialog (`StandardFindingsViewModel` / `StandardFindingsView`) opened from the Resources page header.

### 8.14 Daily and weekly QC (`Models/Qc/QualityControl.cs`)

* Checks per unit (daily, or weekly Monday to Sunday) with optional limits; records are Pass/Fail/Recorded. `DueFor` gives Due, Done or Missed; `Summary` gives dashboard counts in two queries. `StandardChecks` offers ACR starting checklists for CT, mammography, MRI and nuclear medicine.
* The QC page is a floor plan (option 15): the site cards first (the shared `SitePicker`, `ViewModels/QualityControlViewModels.SitePicker.cs`; one site opens straight away), then `QualityControlView.axaml`: the `SiteBand` (switcher, totals, the marks' key), the overview (Health rings, Week, Month; `Controls/QcOverviewCharts.cs` draws `QcRing` and `QcDayBar`), the Floor Plan | Model Families switch and the room tiles. All of it is built in `ViewModels/QualityControlViewModels.FloorPlan.cs` (tiles in `ViewModels/QcFloorPlanRows.cs`; groups and rows `FloorPlanGroup<QcRoomTile>` from `ViewModels/FloorPlanRows.cs`, drawn by the shared `Controls/RoomFloorPlan`, which also sets `TileColumns` from its width; D287) from the cells of the pure `Models/Qc/QcSiteOverview.cs`, so it never disagrees with the grid. A tile sets `SelectedUnitChoice` (the single-unit view), shown as `Views/QcUnitDetailBar.axaml` under the tile's row through a DataTemplate for the page's view model; Close or Escape (`ShowAllUnitsCommand`) folds it. Tests: `ViewModels/QcFloorPlanTests.cs`. Inside the bar, the older day grid of option C ("two weeks at a glance") still lives: `QualityControlGridView.axaml` is the grid and `QualityControlDetailView.axaml` the detail (today's value + Record, facts, trend, history; `IsWide` for the single-unit view). The view model's grid state is `ViewModels/QualityControlViewModels.Grid.cs` with the rows in `ViewModels/QcGridRows.cs` (`QcGridUnit`, `QcGridRow`, `QcUnitChoice`); picking a row or mark sets `SelectedUnit`/`SelectedCheck` as the old lists did, so Record, Edit, Retire and images are unchanged. The cells come from the pure `Models/Qc/QcDayGrid.cs` (`QcMark`, `QcDayCell`), fed by one read per site, `QualityControl.RecordsForSite`; the trend's maths is the pure `Models/Qc/QcTrend.cs`. Drawn controls: `Controls/QcDayStrip.cs` (one per row, click and arrow keys), `Controls/QcDayHeader.cs`, `Controls/QcTrendChart.cs`, and `Controls/QcMarks.cs` (`QcPalette` from the theme tokens, `QcMarks.Draw`, `QcMarkIcon` for the legend). Sizes are the `Qc*` tokens in `Styles/Theme.axaml`. Tests: `Calculation/QcDayGridTests.cs`, `Calculation/QcTrendTests.cs`, `ViewModels/QualityControlGridTests.cs`, `Views/QcPageLayoutTests.cs`, `Views/QcDetailPaneTests.cs`.
* **Site technologists** (D305): a client account with `CanEnterDailyQc` opens Daily QC (sidebar *Daily QC* under client applications) for its assigned sites and `Record`s through `ClientAccess.EnsureClientOfSite(..., technologist: true)`; the record has `ReviewState` Awaiting review and `EnteredByUserID`. A physicist's *Mark Reviewed* / *Reject…* adds a row to append-only `QcRecordReviews` (`QualityControl.Review`); `History` shows the newest review. The view-model side is `QualityControlViewModels.Review.cs`.

### 8.15 Dosimetry (`Models/Dosimetry/`)

* `DoseCalculator`: radiograph and fluoroscopy entrance dose (inverse square, backscatter), skin dose from Ka,r, DLP, effective dose (ICRP 102 k-factors, adult), SSDE (AAPM 204 fit), fetal dose (CT in range ≈ CTDIvol; entrance dose × depth-dose fraction; or entered).
* `DoseWorksheet` defines each method's fields and returns results plus the working, used live by the editor and again by the report and its PDF (`Services/DoseReportService.cs`).
* Reports are filed by site and reference units at that site (checked on save). The Client Report Viewer's drop-down switches a site between units and dosimetry reports.
* *Fill from DICOM…* (worksheet column of the dose report editor; From a file… / From a folder…): `DoseHeaderReader` (`Services/Dicom/`) reads the files with fo-dicom (the series with most CTDIvol images wins, so a localizer doesn't; CTDIvol is its mean, scan length from slice positions + one thickness) into `DoseDicomValues`; `DoseReportEditorViewModel.ApplyDicom` fills only empty values (pure rules in `DoseDicomFill`) and shows `FillSummary` ("Filled: … Kept your values: …"). RDSR files are recognised but their CTDIvol/DLP totals are not read (left for the RDSR import).
* `DoseNotificationLevels` (D240, D242): the practice's levels per exam type (`GetAll`, `Set`, `ParseTyped`) and `Check(report, levels)` → `DoseLevelCheck` (Above / Below / No level set / No result) on the exam type's `DoseLevelQuantity` (`Quantities`: ESD mGy, skin dose Gy, DLP mGy·cm, fetal dose mGy). Set in Administration › Practice (`NotificationLevelsRow`).
* The Dosimetry page (redesign C3): page header (site, View switch Levels · Timeline), four `DoseStatTile`s that filter the list, `Controls/DoseChart` (with `DoseChartSeries`, `DoseChartScale`, `DoseChartWindow` in `ViewModels/DosimetryChart.cs`), the grouped list with a Level column, and the detail pane (only with a selection; `DoseLevelGauge`, More: Duplicate Report, Delete Report…). `DoseReportDisplay.Level` holds the check made when the page read the reports.

### 8.16 Other

* Site contacts (`Models/SitePointsOfContact.cs`): edited from the Equipment Manager's Point of Contact panel; read-only for clients.
* Search (`Models/GlobalSearch.cs`): Ctrl+K box in the header. The index is read when the box gets focus, filtered in memory per keystroke, and limited to the account's visible sites. Each sign-in starts with no index, text or results (`HomeViewModel.ResetSearch`); an index load started for an earlier account is dropped. Below the hits comes the Actions group (`Models/SearchActions.cs`, pure: building and matching): Go to every page the account may open (`SearchActions.Pages`, the same checks as the sidebar's `GoTo…` commands; a test fails when a page is missing), Add Site, New task, Sign out, and for the first matching sites and units Plan Visit, Start survey, Open in Site Workspace, New Test and Open in Equipment Manager (accounts that can edit only). `HomeViewModel.RunSearchAction` runs them through the page commands; a dialog step is posted until the page is on screen. New Test goes through `HomeViewModel.StartNewTest` (Test Results tab + `NewTestCommand`), the one place to repoint for a direct testing-dialog path.
* CSV (`Services/CsvWriter.cs`): units and results from the Equipment Manager; formula-like text is prefixed with an apostrophe.
* Site visits (`Models/SiteVisit.cs`): Plan Visit lists units due within 30 days; after each test the plan reappears with what is left; Visit Report combines the day's tests into one PDF (`TestReportService.GenerateCombinedPdfAsync`). Completed today lists the day's tests (`VisitSessionRow`) with Sign All and Mark Reports Sent (§8.11).
* Survey (`Models/Testing/SiteSurvey.cs`, `ViewModels/SiteSurveyViewModel*.cs`, `Views/SiteSurveyView.axaml`): a full-window dialog on the Equipment Manager's `Dialog` (`StartSurveyCommand`, `ShowSurvey`; from the plan's Start Survey, the Site Workspace's `SecondaryAction` and the search action `StartSurvey` through `DashboardDestination.Survey`). The rail is `SurveyUnitRow`s from `SiteSurvey.Read` (the order the survey started with, then the plan's units, then units with a draft or a test of the day); state comes from the sessions (`SiteSurvey.StateOf`: test of the day > skip > draft > To do) and skips with their reasons live in the open view model only (no table). The current unit's `TestSessionEditorViewModel` is shown in place through `ShowInSurvey` (`TestSessionEditorViewModel.Survey.cs`): its save and close go to the survey instead of a `DialogManager` (`CloseDialog`, `CloseForReplacement`), `LeaveForSurvey` saves a draft when moving to another unit, `CarryInstruments` ticks the previous unit's instruments (`SessionEquipmentViewModel.SelectUsed`: listed and not expired) without counting as a change. The view sets the testing card to stretch, hides the key hints and Export PDF. `Views/WindowFill.cs` is the window-filling logic both dialogs share (was in `TestSessionEditorView`). The finish step reuses a `SiteVisitViewModel` (`Visit`) for Sign All, Visit Report and Mark Reports Sent. Tests: `SiteSurveyTests`.

### 8.17 DICOM Viewer (`Services/Dicom/`, `Models/Imaging/`)

A sidebar page (Administrator, Physicist) for looking at and measuring on DICOM image series, and
(sub-project B) image series saved anonymised to units. Imported files stay where they are until
*Save series…* (the unit images panel says *Save to unit…*). The ribbon and side panel share `Controls/ViewerImportButtons`; tool keys live in `ViewModels/ViewerShortcuts.cs` (`ToolKeys`); the pane pans with the middle mouse button through `Controls/MiddleDragPan`. Spec: `docs/superpowers/specs/2026-11-07-dicom-viewer-image-series-design.md`; decisions
D22, D28–D30 in `architecture.md`.

| Piece | Role |
|---|---|
| `DicomSetup` | One-time fo-dicom set-up with the native transcoder (fo-dicom.Codecs); `CodecsAvailable`. |
| `DicomFileReader` | Header without pixel data → `DicomHeader` (+ `DicomImageInfo` geometry and technique), or a skip reason; `ReadTags` for the Header tab. Shared with the DICOM import plan. |
| `DicomTagMap` | Canonical quantities (kVp, mAs, CTDIvol, KAP …) and unit conversions. |
| `DicomSeriesLoader` | Files, folders (recursive), a DICOMDIR's folder or ZIPs (extracted to `%TEMP%/Olympus/ViewerImport/<guid>`, deleted when the page closes) → `ImportedSeries` grouped by Series Instance UID and sorted along the slice normal (instance number when positions are missing, with a warning). |
| `DicomPixelLoader` | One frame → `ImageFrame` in modality units (rescale slope/intercept; HU on CT). Compressed files are transcoded first; a missing codec gives "Codec not available for …". MONOCHROME1 keeps its values and sets `InvertDisplay`; colour frames keep RGB and use luminance for measurements. |
| `WindowLevel`, `WindowPresets` | DICOM linear window function; header window or 1st–99th percentile by default; built-in CT presets (soft tissue, lung, bone, brain, ACR phantom, ACR low contrast; ACR low contrast is W 100 / L 100). Custom presets come from `WindowPresetManager` (below). |
| `ImageGeometry`, `RoiStatistics`, `LineProfile` | Pixel ↔ patient mm, distances and angles with anisotropic spacing; ROI mean/SD (sample)/min/max/area with the pixel-centre rule; bilinear profiles and FWHM. |
| `Annotation`, `OverlayLayout` | Measurements per slice and the shapes that draw them, shared by the canvas (Avalonia) and `ImageRenderer` (SkiaSharp PNG). |
| `FrameCache`, `LatestOnly<T>` | Decoding off the UI thread, two at a time, 40 MB per pane, evicting the frames farthest from the one shown; stale loads are dropped. A frame the preload already decoded (`ready`, below) is returned at once and not counted against the 40 MB. |
| `FastHeaderReader` | The header reader for ordinary image files (`DicomFileReader.Read` tries it first; `ReadWithFoDicom` is the fo-dicom reader and the fallback). One open, one read of the first 64 KB (4 MB at most), a walk over the explicit-VR elements up to the pixel data; the elements go into an fo-dicom data set and through the same `BuildHeader` as a file read by fo-dicom, so the header is identical (pinned by `FastHeaderReaderTests` and, on real files, by the explicit perf test). It returns null, and fo-dicom reads the file, for: implicit VR, big endian or deflated files, no pixel data, a report, text that is not plain ASCII, the radiopharmaceutical or concept-name sequence, an unknown VR, or any error. Private elements never go into its data set; it records out of band only the simulation private creator and a private-block reconstruction (`PrivateReconstruction`: Siemens' method and strength, the technique value `Reconstruction`), fed to the same collector as fo-dicom's data set, so the two readers agree. With `decode` it also decodes a single-frame uncompressed image through the handle it has open (used by the scan's preload). `DicomFileReader.UseFastReader` turns it off. |
| `NativePixelReader`, `NativePixels` | The fast path of `DicomPixelLoader.Load` for uncompressed greyscale pixel data (8 or 16 bits allocated, little-endian, one sample per pixel): the header read (`ReadLargeOnDemand`, values of 1 KB or more left in the file) records where the pixel data is (`DicomHeader.NativePixels`), and the reader takes the frame's bytes from there and converts them in one pass, in double like the fo-dicom path, so the values are identical (pinned by `NativePixelReaderTests`). It returns null for anything else, a short file or a missing one, and `LoadWithFoDicom` then decodes or reports. |
| `SeriesPreloader`, `DecodedFrames` | Every frame decoded ahead of viewing. `DicomSeriesLoader.ScanAsync(…, preloadBudgetBytes)` reads headers on all cores (results keep file order) and, with a budget, decodes each uncompressed single-frame image in the same pass; `PreloadAsync` then decodes what is left (compressed, multi-frame) on all cores. Frames live in `SeriesPreloader.FramesOf(series)` (a weak table keyed by the `ImportedSeries`, so they go when the series does; the page clears them on dispose). Budget: half of the free memory (`DefaultBudgetBytes`; a frame is 4 bytes per pixel); series beyond it are decoded on demand as before. Only the viewer page's import preloads (`DicomViewerViewModel.PreloadTask`). Benchmark: `Tests/…/Perf/DicomImportPerfTests` (explicit, Release, `OLYMPUS_BENCH_DICOM`). |
| `DicomImportWarmUp` | Once per session, when the first viewer is constructed: imports a 48-slice synthetic CT series from a temporary folder in the background (scan, preload, one on-demand load), then deletes the folder and lets the frames go. It exists so the runtime compiles the import code before the user's first import, which otherwise took about a third longer than later ones. A failure is logged and costs only the head start. Off in the test suite (`Enabled`, set in `TestEnvironment`). |
| `DicomViewerViewModel` (+ `.Panels`, `.Sync`, `.Presets`, `.Header`) | Import, series list with thumbnails, skipped files, ribbon (`ViewerRibbonLayout`), Measurements/Profile/Header tabs of the side panel, 1/2/4 panes, slice/W-L/zoom sync, window/level presets (built-in and custom), mirrored ROIs with Δ mean, PNG export; header summary, tag list (read on demand), image text switch. |
| `ViewerPaneViewModel` (+ `.Annotations`) | One pane: slice, window, zoom/pan, cine, annotations; `NearestSliceTo` for sync by position. |
| `Controls/DicomImageCanvas` (+ `.Tools`) | Drawing and mouse input (wheel slice, Ctrl+wheel zoom, middle-drag W/L, right-drag pan, right click = viewer context menu, left = tool). Overlay colors, under-strokes and the label box come from `OverlayPalette` (theme-independent); the measurement and selection ARGB values live in `Services/Imaging/OverlayColors`, shared with the PNG export. A right press released within `DragThreshold` (4 px) is a click: `DicomImageCanvas.Menu.cs` selects the annotation under the pointer and opens the menu built by `ViewerContextMenu.Build` (`ViewerMenuEntry` rows: Delete Measurement when on an annotation, the ribbon's `ToolOptions`, Reset View); hosts without a `DicomViewerViewModel` (black-out editor) get no menu. |
| `RibbonGroup`, `ViewerRibbonLayout` | `RibbonGroup` is the titled group control of the ribbon; `ViewerRibbonLayout` lists the tabs and groups as data (`RibbonTabInfo`, `RibbonGroupInfo`): Home (Tools, Window), Series (Import, Series; not in a viewer window), Layout (Panes, Side panel), Image (Saved image, Export). The ribbon can be hidden (`IsRibbonMinimised`); tab in `SelectedRibbonTab`; theme tokens `RibbonRowHeight`, `RibbonRowPadding`. |
| `SeriesPicker`, `SeriesPickerRow` | Series dropdown in the ribbon's Series group: imported series with thumbnail (`ImportedSeriesRowTemplate`) and their slices (`SeriesRow`, `SliceRow`, `PickerRows`); choosing a series or slice opens it in the active pane (`OpenSliceCommand`). |
| `ViewerSidePanelView`, `ViewerSidePanelWindow`, `SidePanelMode`, `SidePanelLayout` | The Series, Measurements, Profile and Header tabs as one control. Docked (520 px wide); expanded in place (45 % of the space shared with the panes, panes keep at least 480 px, never narrower than the docked 520); or popped out into `ViewerSidePanelWindow` (titled by `SidePanelWindowTitle`). The window shares the page's view model and never disposes it; the page closes it when it is disposed or leaves the screen (`DicomViewerViewModel.IsDisposed`). |
| `WindowPresetManager` | Custom window/level presets (table `WindowLevelPresets`, §3.3): one list per account, cached; `All` = built-in then custom; `Save`, `Delete`, `Changed`. The Presets dropdown and `DicomViewerViewModel.Presets.cs` use it. |
| `SeriesDrag`, `DragThreshold` | Drag a series from the series list (`ViewerSeriesTab.axaml.cs`) onto a pane. `SeriesDrag` is the in-process data format `olympus.imported-series` carrying the `ImportedSeriesItem`; the drag starts after a 4 px move (`DragThreshold`), and a double-click still opens the series. Drop target: `DicomImageCanvas.IsDropTarget` → `DicomViewerViewModel.DropSeries`. OS file and folder drops still import. |
| `ImageTextLayout`, `ImageTextContent`, `ImageTextPlan` | One layout of the image text for the screen and exports (`Models/Imaging/ImageTextLayout.cs`). `ImageTextLayout.Arrange` places the corner text, measurement labels, orientation letters and scale bar into an `ImageTextPlan`; each pane builds an `ImageTextContent` (`ViewerPaneViewModel.ImageText`). `DicomImageCanvas` and `ImageRenderer.RenderPng` only draw the plan, each with its own text measurer. Switch: `DicomViewerViewModel.ShowImageText`. |
| `DicomHeaderSummary`, `TechniqueFormat` | `DicomHeaderSummary` builds the Header tab's summary sections (Series, Device, Technique, Dose, Image) from the header in memory; no patient name or ID. `TechniqueFormat` gives the units of the technique values. |
| `ViewerSeriesTab`, `ViewerHeaderTab`, `ViewerFileDrop` | `ViewerSeriesTab` is the side panel's Series tab (import buttons, progress, series list, skipped files; starts the series drag). `ViewerHeaderTab` shows the header summary and, on demand, the tag list. `ViewerFileDrop` makes the page and the side panel window accept dropped files and folders for import. |
| `SidePanelTab` | The side panel's tabs (`Series`, `Measurements`, `Profile`, `Header`). `DicomViewerViewModel.SelectedSideTab` holds the one shown; Series opens when an import starts or finishes with a series, Measurements when a measurement is finished, Profile when a profile is finished. |
| `ColourLut`, `ColourLuts`, `LutFiles` | Colour LUTs (`Models/Imaging/ColourLut.cs`, pure): a name and 256 ARGB entries. `ColourLuts.All` holds Grey, Inverted Grey, Rainbow, Jet, Cool and Bone (formulas) and the DICOM PS3.6 Annex B palettes Hot Iron, PET, Hot Metal Blue and PET 20 Step, loaded from `Assets/Luts/*.lut` (256 lines `r g b`) by `LutFiles` (`Services/Imaging/`) through a module initializer; formula Hot Iron is only the fallback when the files cannot load. `ByName` maps unknown or null to Grey. Each pane has `ViewerPaneViewModel.Lut` (Grey by default, reset on a new series), applied by `ImageRenderer.ToBgra` and `RenderPng` after window/level and the pane's Invert; colour frames ignore it. The choice is the ribbon's Window group drop-down (`DicomViewerViewModel.LutOptions/SelectedLut/SetLutCommand`) and the Colour group of the pane context menu. |

**Colour bar and LUTs.** `ColourBarPlan` is a vertical strip at the pane's right edge showing the window's top and bottom values; `ImageTextLayout.BuildColourBar` lays it out inside the shared image text plan (`ImageTextContent.WithColourBar`), and the canvas and `ImageRenderer.RenderPng` only draw it (D53). It is hidden for Grey, for colour frames and when image text is off. Thumbnails follow the LUT of the pane showing their series (`DicomViewerViewModel.RefreshThumbnail`). A key image stores its pane's LUT name in `ImageAnnotations.Lut` (TEXT, NULL = Grey, additive migration, also in `Olympus.Sync.Contracts/SyncSchema.cs`); `MarkAsKeyImage` writes it, `ReportImages` renders with it, and PNG export uses the pane's LUT.

While a slice decodes, the pane keeps the previous image dimmed with "Loading slice…", hides the measurements and refuses new ones (`ViewerPaneViewModel.IsFrameCurrent`); when the frame arrives every annotation of that slice is measured on it and mirrors' Δ are refreshed. Loads far from the slice shown are skipped (`FrameCache`), compressed multi-frame objects decode only the frame asked for, ROI statistics are computed when drawing or moving ends, and the Header tab reads the file 150 ms after scrolling stops.

Leaving the page disposes it (`HomeViewModel.OnCurrentViewChanged` disposes any `IDisposable` page), which
frees decoded frames and deletes ZIP temporary folders. `Models.Imaging.PixelPoint` clashes with
`Avalonia.PixelPoint`: alias it in files that use both. Synthetic DICOM for tests comes from
`Services/Imaging/SyntheticDicom` (fake patient TEST^PHANTOM; never real patient files; `Disc`,
`RingArtifact`, `WriteCtSeries`, `WriteMrSeries`).

**Image series (sub-project B).** Saved, anonymised series belonging to a unit (glossary: image series,
test series, artifact record).

| Piece | Role |
|---|---|
| `ImageSeriesManager` (`Models/Imaging/`) | Owns `ImageSeries`, `ImageSeriesFiles` (relative path + SHA-256 + size + `FrameCount`, NULL before D115), `ImageSeriesTests`, `ImageAnnotations`; every table has `Uid`. `SavedSliceMap` (`Services/Imaging/`) turns a saved slice index into the index in the files on disk when a file is missing (reports, viewer; D115). Every write calls `EnsureCanEdit` and audits in the same transaction (entity `ImageSeries`); reads for clients are filtered to their sites and to series whose test session is Complete or absent. Signed sessions lock links (amendment reason needed); unit delete removes rows and files (`DeleteForUnit`); draft delete unlinks (`UnlinkSession`). Baselines: one per unit and scan setting, history kept (`SetBaseline`, `BaselineFor`, `BaselineHistory`). |
| `DicomAnonymiser` (`Services/Dicom/`) | PS3.15 basic profile on a copy: patient name `PHANTOM` (test series) or `ANON` (artifact record); dates, technique, device and geometry kept; private tags and leftover patient text removed, except Siemens' reconstruction method and strength with their creator (D102); UIDs replaced consistently; `SourceUidHash` finds duplicates. |
| `DicomBlackout` + black-out editor | `RequiresBlackout` (burned-in YES; US/XA/RF/SC/OT without the tag; secondary capture; SECONDARY/SCREEN image type); rectangles applied to an uncompressed copy; uncompressed 8-bit YBR images are converted to RGB first, so the RGB label is true outside the rectangles. `BlackoutEditorViewModel` draws, suggests (ultrasound regions) and confirms them. |
| `SeriesUnitCheck` (`Models/Imaging/`) | Wrong-unit check, pure: series Device Serial Number / Station Name / Manufacturer against the unit's serial number, room and make (normalised, letters and digits; one id may hold the other when ≥ 4 characters; rebranded makers aliased). `SaveSeriesViewModel.Save` asks its question through `ConfirmWrongUnit` (Save anyway / Cancel over the dialog; tests replace it) before saving. |
| Import DICOM (`HomeViewModel.DicomDrop.cs`, `ImportDicomViewModel`) | Files or folders dropped anywhere on the shell (`HomeView`'s drop handler; the viewer page and side panel window mark their drops handled, so they keep importing into the viewer) go to `HomeViewModel.DropFiles`: administrators and physicists only (`CanImportDicom`; others get a `UserNotices` notice). `ImportDicomAsync` reads headers with `DicomSeriesLoader.ScanAsync` (thread pool), drops simulated series, and opens *Import DICOM* on the shell's own `HomeViewModel.Dialog` (a `DialogHost` over the whole shell): per series the unit from `SeriesUnitCheck.BestMatch` (also the save dialog's unit guess) and a test (`ImportTestFacts`: the unit's Draft test session, else New test when `ReleaseManager.ResolveFor` gives an assignment, else Just save to unit). Each unit and test group is saved through `SaveSeriesViewModel` with a `SaveSeriesContext` (as the testing dialog's *Add image series…*); New test saves a fresh `TestSessionFactory.NewFromSuite` draft first and deletes it again when nothing was saved. The first test that received images opens with `HomeViewModel.OpenTestSession`. Tests replace `HomeViewModel.ImportDicom`. |
| `SeriesSaver` (`Services/Imaging/`) | Black-out → anonymise → write → hash into `Images/.staging/<uid>` on the thread pool, register rows, then move into `Images/<unit>/<uid>`; any failure or cancel leaves no rows and no files (if even the roll-back fails, the staging copy is kept). `RecoverInterruptedSaves` (start-up, via `StartupTasks.RecoverFiles`) moves the staging copy of a registered series whose folder is missing into place; it never deletes. Opened from *Save to unit…* (viewer) and *Add image series…* (`SaveSeriesViewModel`, `ImageSeriesPicker`, `SaveSeriesContext`). |
| Viewer window | `DicomViewerWindow.OpenAsync(series, slice, compareWithBaseline)` hosts the viewer for saved series (`ViewerHostOptions`: read-only for clients); measurements are saved per slice 0.5 s after a change (`SavedAnnotationMapper`, JSON `{kind, points}`), not audited; key images (`ViewerPaneViewModel.KeyImages`, *Mark as key image*) are audited and ticked *Show in report*. Sign-out closes every viewer window (`DicomViewerWindow.CloseAll`, which saves their measurements first); a save that still arrives after the account that opened the viewer signed out is refused (`DicomViewerViewModel.SignedOutMessage`). |
| Images tab | `UnitImagesViewModel` + `UnitImagesPanel` (Equipment Manager; read-only in the Client Report Viewer): groups by scan setting, baseline history, storage used, *Open*, *Compare with baseline*, *Mark as baseline*, *Edit details*, *Download DICOM (ZIP)* (`SeriesZipExporter`; client downloads logged), *Delete*. |
| Links | Testing dialog › Images tab (`TestSessionEditorViewModel.Images.cs`: linked series, *Add from unit library…*, *Unlink*, test chips, key images with *Show in report*); follow-ups (*Link artifact record*); Daily QC records (`QcHistoryRow`, *Attach image series…*). |
| Report images | `ReportImages.ForSessionAsync` renders the session's key images ticked *Show in report* (window/level, the slice's measurements, ≤ 1024 px, caption "scan setting · slice n/N · position · values"); the `keyImages` block prints them two per row after Readings (`ReportContext.KeyImages`); a missing file prints "Image file missing: …". Used by the Test Results tab, the testing dialog's PDF and the site visit report. |
| Asset backup | `AssetBackupService` (Admin › Backups › Asset backup, `AssetBackupViewModel`): see `architecture.md` §6.6 and D30. |
| Demonstration series | `DemoDataService.AddImages`: per test session of DEMO-CT-401/402/904 "ACR – Adult abdomen" (8 slices) and "Daily water" (4), first year the baseline, 401's latest +6 HU; DEMO-MR-501 "ACR – T1"/"ACR – T2"; a ring-artifact record on 402. Written to `%TEMP%/Olympus/DemoImages`, saved through `SeriesSaver`, removed with the units. |

### 8.18 Formula engine (`Models/Testing/Suites/Formulas/`, `Controls/MathBlock.cs`, `Controls/MathRenderer.cs`, `Controls/FormulaEditor.cs`)

The one formula engine (architecture.md D55; design in `docs/specs/test-suites-stage-b.md` §2). A Typst-subset formula language for suite tests, with `{path}` references to inputs, other tests, unit attributes and constants. Pipeline: `FormulaLexer` → `FormulaParser` → `Expr` tree (`FormulaAst.cs`) → `FormulaValidator` (against a `ValidationContext`) → `FormulaEvaluator` (with `FormulaMath` and `FormulaFunctions`), driven per test by `SuiteTestEvaluator`. Typesetting: `FormulaTypesetter` turns the same `Expr` tree into `MathNode` records (`MathLayout.cs`), drawn by `Controls/MathBlock` and `Controls/MathRenderer` (`RenderPng` for QuestPDF). Problems are values, never exceptions: `FormulaError` (`Code`, `Message`, `Start`, `Length`). Codes are F1xx parse, F2xx validate and E3xx evaluate (spec §2.3 and §4.5); E300 means the formula was not validated. E308–E310, E312 and E313 make a test Incomplete; E311 makes it Not performed. Values are numbers, booleans, lists of numbers and text (`FormulaValue.cs`); a formula's result must be a number or a boolean. Positions are 0-based offsets into the source as typed; the text of a `"string"` has pasted spaces and curly apostrophes normalized. The folder is pure: no Avalonia, SQLite or `GlobalConfig`.

Input pages (P1 to P5): two more variable families. `{data.page.cell}` and `{data.page.table.col.n}` (n from 1) read a value of an input page (the `data` variables); `{row.col}`, `{row.mean}` and `{row.n}` are the row variables of a calculated column, valid only inside one (F220). `PageEvaluator` calculates the calculated cells and columns of a session's pages from `PageSlots` (`CellSlot`, `TableSlots`) and the reading values (`PageEntries`), in dependency order, and `SuiteTestEvaluator` then reads them like inputs. It calculates only the cells and columns that a test reads (`PageReadAnalysis`; see the pitfalls in §14.3). A choice or text cell is compared with `=` or `!=` against an item and needs a row index inside a table; a yes/no column cannot be used in a formula (F227). `PageContext` (`PageItemContext`, `PageTableContext`) is the validation shape of the pages. The page codes: F218 unknown page item, F219 row outside the table, F220 `{row.…}` outside a calculated column, F221 owned page read by another test, F222 family not allowed in a page formula, F223 to F225 text, choice and `applies` limits, F226 `n` in a page formula, F227 yes/no column in a formula; E314 empty page cell, E315 empty table cell, E316 no used rows, E317 a failed page cell, E318 a used row without readings, E319 empty choice, E320 not applicable (a false `applies`; makes the test Not performed with `NotApplicable` set, `SuiteTestEvaluator`). The other E codes make a test Incomplete.

Component and hybrid variables (D119): `{probe.key}`, `{detector.key}` and `{collimator.key}` (`VariableKind.Component`, Name = key, Property = prefix) read a field of the fitted component under test, valid only in a test marked for each of that kind (`ValidationContext.ForEach`, F228; `ComponentAttributes` gives the keys, F229); `{hybrid.key}` (`VariableKind.Hybrid`) reads the CT or MR reference model of the unit's `hybridModel` field (`HybridAttributes`, null = no hybrid link, F230). `FormulaScope.Component`, `.Hybrid` and `.AddUnitValues(values, componentKey)` fill the evaluator's unit dictionary, which carries a component as `@key.field` and the hybrid as `hybrid.field`; a component variable outside a for-each instance is E300, a missing value E310. An input with the id `probe`, `detector`, `collimator` or `hybrid` keeps its meaning. The editor completes `probe.` / `detector.` / `collimator.` in a for-each test and `hybrid.` where the modality has a hybrid link, and highlights them like unit attributes.

The editor: `FormulaEditorModel` (pure) gives highlight runs and completions for a `ValidationContext`. `Controls/FormulaEditor` (`.axaml`) hosts it with a `Context` property and shows highlighting, error tooltips and completion. The guide: `FormulaGuide` loads `docs/formula-language.md`, so `FormulaGuideTests` keep the guide and `FormulaFunctions` in step in both directions.

| Type | File | Role |
|---|---|---|
| `FormulaLexer`, `Token`, `TokenKind`, `LexResult` | `FormulaLexer.cs` | Tokenizes (reads pasted Unicode operators and quotes in place; only the text of a string is normalized). |
| `FormulaParser`, `ParseResult` | `FormulaParser.cs` | Recursive descent to an `Expr` tree; returns errors as values. |
| `Expr` and its subclasses (`NumberExpr`, `StringExpr`, `VariableExpr`, `UnaryExpr`, `BinaryExpr`, `CallExpr`, `GroupExpr`, `BigOperatorExpr`, `BoundIndexExpr`, `ReadingCountExpr`, `CasesExpr`, `SubscriptExpr`, `SymbolExpr`) | `FormulaAst.cs` | The AST: numbers, text, variables, operators, calls, big operators (`sum`, `product`), cases, scripts. |
| `FormulaValidator`, `ValidationContext`, `FormulaProblem` | `FormulaValidator.cs` | Checks a formula against the suite's inputs, other tests, unit attributes and constants (F2xx). |
| `FormulaEvaluator`, `EvalResult`, `FormulaMath` | `FormulaEvaluator.cs`, `FormulaMath.cs` | Evaluates an `Expr` tree against a `FormulaScope` (E3xx). |
| `FormulaFunctions` | `FormulaFunctions.cs` | The function table (names and arity). |
| `FormulaValue` | `FormulaValue.cs` | Values: numbers, booleans, lists of numbers, text. |
| `FormulaScope` | `FormulaScope.cs` | What a formula reads: inputs, other tests' results, unit attributes, constants. |
| `SuiteTestEvaluator`, `SuiteDependencyGraph` | `SuiteTestEvaluator.cs`, `SuiteDependencyGraph.cs` | Evaluates a suite test's result and limits; orders tests that use other tests' results. |
| `FormulaError` | `FormulaError.cs` | Code, message, position and length of a problem; `NotPerformedSource` for E307 and E311. |
| `FormulaTypesetter`, `IFormulaSymbols`, `MathNode` records | `FormulaTypesetter.cs`, `MathLayout.cs` | `Expr` to math layout (row, fraction, scripts, radical, bracket, overline, big operator, cases). |
| `FormulaEditorModel`, `HighlightRun`, `Completion` | `FormulaEditorModel.cs` | Pure highlighting and completion logic for the editor. |
| `FormulaGuide` | `FormulaGuide.cs` | Loads the guide so tests keep it in step with the functions. |
| `ForEachKinds`, `ForEachKeys` | `ForEachKinds.cs` (both) | Pure: the for-each kinds (`detector`, `transducer`, `collimator`), the formula prefix of each (`probe` for a transducer), `BaseId` (the test id before `@`) and the component and hybrid keys a formula may read. |
| `PageEvaluator` | `Formulas/PageEvaluator.cs` | Static: calculates the calculated cells and columns of the pages from the slots and the readings: those a test reads, yes/no and text items, or every item with `everyItem` (displays). |
| `PageSlots` (`CellSlot`, `TableSlots`) | `Formulas/PageSlots.cs` | The values of one page's cells and table rows while evaluating. |
| `PageEntries` | `Formulas/PageEntries.cs` | The entered reading values of the pages (the `data` variables). |
| `PageReadAnalysis` | `Formulas/PageReadAnalysis.cs` | Which tests read which pages, cells and columns (readers, owners, value reads); used by the evaluator, the validator and the copiers. |
| `PageContext`, `PageTableContext`, `PageItemContext` | `Formulas/PageContext.cs` | The page shape the validator checks `{data.…}` and `{row.…}` against. |
| `MathBlock`, `MathRenderer` | `Controls/MathBlock.cs`, `Controls/MathRenderer.cs` | Draws a layout with `DrawingContext` using theme colours; `RenderPng` for QuestPDF; shows raw text in the error colour for an invalid formula. |
| `FormulaEditor` | `Controls/FormulaEditor.cs`, `.axaml` | Editor control with a `Context` property: highlighting, error tooltips and completion. |

### 8.19 Suite lifecycle, resolution and validation (`Models/Testing/Suites/`, `Data/VersionedStore.cs`)

Suites are versioned JSON snapshots (architecture.md D31, D34). Lifecycle rules: one draft per suite (partial unique index, D31); `Publish` numbers the version, hashes the stored definition and writes the publish in one transaction; a published version is immutable; `Retire` is refused while a published release uses the version.

| Type | File | Role |
|---|---|---|
| `SuiteManager`, `SuiteLifecycleException`, `PublishResult` | `SuiteManager.cs` | Create suite, create/save/delete draft, publish, retire, verify hash, import and export a version: `ExportVersionFile(versionId, out isZip, out missingImages)` (pictures embedded), `StoreImportedImages(definition, images)`, `ImportDraft(read, sourceNote, replaceExistingDraft)`. |
| `VersionedStore` | `Data/VersionedStore.cs` | Table-agnostic draft/publish/retire SQL, used by `SuiteManager` and by `ReportTemplateManager` (§8.8). |
| `ExportEnvelope`, `ExportEnvelopeContent` | `ExportEnvelope.cs` | The one file wrapper for every exported suite or template version: `Write` returns plain JSON with the pictures embedded as base64 (`images`: stored path to base64) or, when that text passes 20 MB, a ZIP (JSON entry plus `images/*.png`); `Read` opens either, tells them apart by the ZIP header, limits entries (20 MB each, 256 MB in all), and returns the JSON without `images` plus the pictures keyed by stored path (problems in `Error`, nothing throws); `SuggestedFileName(base, kind, isZip)` gives `Name.olympus-suite.json`, `.olympus-template.json` or the `.zip` form. Format name `olympus-test-suite`. |
| `ReleaseBundle`, `ReleaseBundleRead`, `BundleItem`, `BundleMakeTemplate`, `BundleItemStatus`, `BundleMakeTemplateStatus`, `BundleImportResult` | `ReleaseBundle.cs` | The release bundle `*.olympus-release.zip` (§8.8): export a release with its suite and template files, strict `Read`, `Import` as drafts, `Status` by content hash, `CreateRelease`. |
| `ContentImageStore` | `Services/ContentImageStore.cs` | Content-named PNG store for step and template pictures (§10). |
| `SuiteResolver`, `ResolvedSuite`, `ResolvedTest` | `SuiteResolver.cs`, `ResolvedSuite.cs` | Base, then make, then make + model layers; `ApplyMergePatch`; each test records its origin (base, make, model). Never stored. Layer page ops `addPage`, `patchPage` and `removePage` (constants in `SuiteDefinition`) change `ResolvedSuite.Pages`; `MergePages`/`MergePageObject` merge a `patchPage` set by key (a `null` removes an item, `order` reorders, a new table needs `rows` and `columns`). Op problems: S418 (page or item missing), S419 (two ops on one page in a layer), S420 (invalid patch), S421 (new table incomplete), S424 (page id exists or was removed earlier). |
| `SuiteValidator` | `SuiteValidator.cs` | `Validate(definition, basedOn, history, modality, previous, imageExists, forPublish)`: codes S401–S405, S407, S408 (invalid test id), S413 (readings rule), S426 (for-each kind does not fit the modality, or a for-each test owns an input page), S427 (another test reads a for-each test's `{test.id.result}`), W502–W505, W513 (a for-each test that reads no component value), W514 (a strict limit flag with no limit), I506. W503 is computed only when the earlier versions are passed as `history` (`Publish` does). S406 is a malformed op. Input pages: S414 (`data` reserved), S415 (page structure), S416 (owner missing or a checklist), S417 (a test with no inputs and no page read), S422 (column properties, choice items, entries, text length), S423 (table import mapping), W509–W512 (page or cell not read, page read by one test, choice item lost). S421 and S418–S420, S424 come from the resolver. **S425 was removed**: there is no publish-only page check; the `forPublish` parameter stays (`SuiteManager.Publish` and `PublishSuiteViewModel` pass `true`). |
| `SuiteProblem` | `SuiteProblem.cs` | One finding: code, severity, scope, test id, message. |
| `SuiteDiff`, `SuiteDiffResult`, `ReleaseDiff` | `SuiteDiff.cs`, `ReleaseDiff.cs` | `Compare` between versions (`Summary()`, one line; `SuiteDiffBullets.Build`, the release notes bullets); `ReleaseDiff.Compare` between releases; `ReleaseDiff.CompareTemplates` the default and make template changes. |
| `SuiteJson` | `SuiteJson.cs`, `SuiteJson.Images.cs`, `SuiteJson.Tests.cs` | Schema version 5 (additive: `forEach` on a test; the reader accepts 1–5, the writer writes 5; an ordinary test writes no `forEach`, so older hashes hold). The optional `changeFlagPercent` of a test (the change flag, `SuiteTest.ChangeFlagPercent`, above 0 and at most 1000; Change flag (%) in the test designer's Calculation card) needed no schema change, like `minExclusive`: written only when set, so existing hashes hold, and a test library row reads it leniently. Canonical form and hash, strict reader with JSON-path errors, export, legacy protocol import. Pictures (Stage C): `ImagesOf(definition)` lists the stored step picture paths a suite version names, `PrepareImages` stores a file's pictures and rewrites the step paths (a missing picture is a warning, an unstorable one an error: `ImageImportResult`), `ExportFile` and `ReadFile` (`SuiteFileRead`) go through `ExportEnvelope`. Schema 3 adds `WalkthroughStep` (text, image, caption); older schemas upgrade in memory. Schema 4 adds input pages (additive; the writer always writes 4). Schema: `docs/specs/olympus-suite.schema.json`. |
| `ForEachExpander` | `ForEachExpander.cs` | `KindsFor(modality)` (detectors in X-Ray Room and X-Ray Portable, transducers in Ultrasound, collimators in Gamma Camera) and `Expand(resolved, snapshot)`: one instance per fitted component, id `<testId>@<componentKey>`, name `<test name> — <label or make and model> (<serial>)`; none fitted gives one Not performed row with the test's own id. Called by `ReleaseManager.ResolveFor`, `AssignmentFor` and `TestSessionFactory` (architecture.md D119). |
| `SuitePage`, `PageTable`, `PageRows`, `PageColumn`, `PageCell`, `PageImport` | `SuitePages.cs` | The stored input page model: a page (id, optional owning `Test`), its tables (fixed or open rows, `maxRows`, columns, import settings) and page cells. |
| `SuiteJson` (pages part) | `SuiteJson.Pages.cs` | Strict reading and writing of `pages` in a suite definition, with JSON-path errors. |
| `PageKeys`, `PageKey` | `PageKeys.cs` | The flat `TestResult.Inputs` keys of page values and revisions (`@page#rev`); `TryParse`, `Cell`, `TableCell`; a key's `#n` is a row position. |
| `PageRevisions`, `LoadedPage`, `PageVersion` | `PageRevisions.cs` | Loads a shared page from the results of the tests that read it: highest revision wins, an equal-revision difference is a conflict. |
| `PageCopier`, `IPageCopyTarget`, `PageCopyReport` | `PageCopier.cs` | Copies page keys from a previous session to a new one (Fill From Previous, Start From Last, retest) and reports what was dropped. |
| `TestPageCopier` | `TestPageCopier.cs` | Copies, clones and renames pages with a test (duplicate test, Save To Library, Add To Suite…, Make Shared / Owned By). |
| `LibraryCopy` | `LibraryCopy.cs` | A library test with its owned pages. |
| `PageRevert`, `PageItemPath` | `PageRevert.cs` | Revert To Base of a page or item in a layer. |
| `PageGuard` | `PageGuard.cs` | `OwnedBy(definition, testId)`: the pages a test owns. |
| `PageRowRule` | `PageRowRule.cs` | The open-table display rule: how many rows show while testing. |
| `PageClipboard`, `PastedBlock`, `ParsedPageNumber`, `PagePasteResult` | `PageClipboard.cs` | Pure paste parser (Excel blocks, culture, ambiguous numbers). |
| `PageDemoData` | `PageDemoData.cs` | Sample values for a page (live preview, trial). |

### 8.20 Test Suites page, release pin, seed banner and release notes (`ViewModels/Designer/TestSuitesViewModel.cs`, `ViewModels/Designer/`, `Views/TestSuitesView.axaml`, `Views/Designer/`)

Models added in Stage A (all in `Models/Testing/Suites/`): `SuiteSeeder` (`PrepareStartup`, `Run`, `TryAgain`, `State`, `LastResult`: the one-time import of the legacy protocols as base suites, a release and the practice default, after a before-upgrade backup, D35), `ReleaseManager` (releases, items, practice default, user pins, release notices (`GetNotice`, `SetNoticeSeen`, `EffectiveRelease`, `DeleteNotice`), `ResolveFor`, `AssignmentFor`), `SuiteAssignment` / `AssignmentResult` / `AssignmentSources` (which suite version, release and layers a unit's session uses, or why it is not testable), `OverrideOpBuilder.Derive(baseTest, edited, afterId)` (turns an edit made in a make or make + model scope into an add / replace / remove / patch op), `LegacyProtocolMapper`, `SuiteDefinition` and `SuiteEntities` (the stored shapes).

`PracticeDefaults` (D140, `Models/Testing/Suites/PracticeDefaults.cs`): the built-in practice suites. `Files` lists the 19 embedded suite files (`PracticeSuites.<file>`, from `PracticeSuites/<group>/`) with their template files; `Run` (called by `SuiteSeeder.Run`) writes each as a new published suite version, publishes the templates and makes the release "Practice defaults" the practice default, once (marker `PracticeDefaultsCompleted`, error `PracticeDefaultsLastError`, shown on the suite seed banner). Deduplicated by content hash; release pins untouched; the release item's default template is the first of the suite's templates that passes the release R603 check against the base (`ReleaseManager.TemplateFitProblems`), and a file listed in `PracticeSuiteFile.Makes` is that make's make template, checked against the make's layer (Mammography (Room): Siemens, GE; DEXA: GE, Hologic; D141). A database that has the practice defaults without make templates (2.16.0) gets them once (marker `PracticeMakeTemplatesCompleted`): a new published release "Practice defaults 2", made the default only when the default is a release the practice defaults wrote (`IsBuiltInDefault`: created by the system user, named "Practice defaults…", and last made the default by the system user, the newest `PracticeDefaultRelease` audit row; an administrator's choice, even of that release, is never moved). A third step, marker `PracticeShotTableCompleted` (the X-ray suites' one `shots` table, D142), runs the same `Republish` on a database that got the defaults before it: every file is read again, a version with the same content hash is reused, so only the X-ray (Room, Portable) suites and report templates become new versions, and a new release (e.g. "Practice defaults 3") is published and made the default under the same check; every step sets the markers of the steps before it that are still missing, since it writes the current files. A fourth step, marker `PracticeReportLayoutCompleted` (2.55.1, the report layout fixes: fixed-text Pass Criteria and per-row Pass / Fail columns, one block per ultrasound transducer, merged cells, N/A for a test not performed), runs the same `Republish`. A fifth, marker `PracticeReportLeftoversCompleted` (2.56.1: stereotactic readings at their decimals, the fluoroscopy notification gauges and body outline, NM results by detector column), does the same.

The page (`Views/TestSuitesView.axaml`, administrators only) has three tabs: **Suites**, **Releases** and **Test Library**. The Suites tab shows one full-page **suite screen** at a time (`SuiteScreen`: `SuiteList`, `Versions`, `Outline`, `EditTest`, `Scope`, `Preview`, `InputPages`, `Publish`; "screen", never "task" or "page"). The navigation is described after the table below; the designer screens are in §8.21.

| View model (`ViewModels/Designer/`) | View | Role |
|---|---|---|
| `TestSuitesViewModel` (namespace `Olympus_2.ViewModels`) | `Views/TestSuitesView` (sidebar "Test Suites", `ApplicationPageNames.TestSuites`) | Owns the children below (`List`, `Releases`, `Draft`, `Scope`, `Library`), the current `Screen` and `ShowScreenCommand`; save on leave, `FlushOpenDraft()`; registers the Publish, Suggest From Pattern, Formula and leave check dialogs on `Dialog`. |
| `SuiteListViewModel` | `Views/Designer/SuiteListPane`, `VersionListPane` | Suites by modality with latest version and draft; the version list. `Reload` reads through `Loading.Run` (a failed read keeps the rows and shows the banner), moves the selection once at its end and raises `Reloaded` (`IsReloading` is true meanwhile, so the page ignores the steps); the selected suite's versions load through `Loading.Run` too. |
| `SuiteDraftViewModel` | `SuiteDraftPane` | Draft editor (§8.21): outline, test editor, live preview, validation findings, save, discard, publish, retire, try draft. |
| `TestEditorViewModel`, `InputRowViewModel` | `TestEditorPane` | One test (method, formula, limits, inputs) in the base or the selected scope. |
| `ScopeViewModel`, `TestComparisonViewModel` | `ScopePane`, `TestComparisonPane` | Base / make / make + model layer switch; edits in a layer become override ops through `OverrideOpBuilder`; a layer test beside its base test. |
| `ReleasesViewModel` | `ReleasesPane` | Releases tab (`Refresh` and the item rows load through `Loading.Run`; `ReleasesPane` shows the `LoadErrorBanner`; Save Draft refuses while the items did not load): compose, publish, retire, practice default, coverage gaps; a Template column picks the test report template version per modality (disabled while the suite version is None) and, under it, "Templates for specific makes" (`ReleaseMakeTemplateRow`: a make, suggested from the suite version's make layers, and a template; Add Make Template, remove); publish refuses a template that doesn't fit its suite version (R603: the base for the default, the make's layer for a make template) or modality, and a new test session is stamped with the item's template for the unit's brand (`ReleaseItem.TemplateVersionFor`). Release bundles: Export Release (`ExportReleaseCommand`, any state if every version is published or retired), Import Release (`ImportReleaseCommand`: reads the bundle, imports its suite and template files as drafts, then shows the bundle panel `BundlePanel` in `ReleasesPane.axaml` with `BundleTitle`, `BundleLines` (what the import did per file) and `BundleItems` (a `BundleItemStatus` per modality)), Check Again (`CheckBundleCommand`, after publishing the imported drafts) and Create Release From Bundle (`CreateReleaseFromBundleCommand`, enabled when `CanCreateFromBundle`: every item published here with the bundle's content hash). The file pickers (`PickSavePath`, `PickOpenPath`) are set by `Views/TestSuitesView.axaml.cs`. |
| `PublishSuiteViewModel` | `PublishSuiteView` (the Publish screen: the page's `IsPublishScreen` panel, bound to `Publishing`) | Problems (errors, warnings to acknowledge), change note, version diff, publish, Add To Release. `PublishAsync` flushes the draft before the screen opens. |
| `TestSuitesViewModel.ShowsSuiteToolbar`; `SuiteDraftViewModel` toolbar part (`SuiteDraftViewModel.Toolbar.cs`) | `Views/Designer/SuiteToolbar` (the suite toolbar, redesign C1) | Over every draft screen but Publish (and not for a library test), in the breadcrumb's place: Suites, suite name, draft chip (`DraftChipText`, `DraftChipTip` from `DraftNumber`, `BasedOnNumber`, `MadeOnOpen`, `SavedAt`, set by the page in `OpenDraft`; `SavedAt` moves when the core turns clean), Undo, Redo, problems chip (`ProblemsChipText`, `HasProblemsToShow`; opens Problems), Save Draft, Publish…, Add Test menu, More menu (the other draft screens, Versions, Suite header, Save to library, Try draft on unit). Replaced the suite home and the Tests and Outline ribbon. |
| `InputPagesCardViewModel` (`PageCardRow`, `ScopeChoice`) | `Views/Designer/InputPagesScreen` | The Input Pages card screen: pages of the draft (name, owner, readers, table and cell counts, origin tag); Add, Duplicate, Make Shared, Make Owned By, Revert To Base, remove. The scope picker (Base suite, or a make or make + model layer) switches the pages between the base suite and a layer, where edits become `addPage` / `patchPage` / `removePage` ops. |
| `IPageScope`, `SuitePageScope`, `ScopedPage`, `PageOrigin` | `ViewModels/Designer/` | The page list of a scope (`SuitePageScope` for the base suite) and where each page comes from (`Base`, `MakeLayer`, `ModelLayer`, `AddedInLayer`, `RemovedInLayer`). |
| `LeaveScreenViewModel`, `LeaveChoice` | `LeaveScreenView` (dialog on `Dialog`) | The leave check: Save, Discard or Stay. |
| `BreadcrumbItem` | `TestSuitesViewModel.Breadcrumbs` | One crumb: `Text`, `Target` (a `SuiteScreen`) or `PageTab` (a Test Suites tab; the library crumb uses it). |
| `SuiteEditSource` | (enum: `Suite`, `Layer`, `Library`) | Which editor the Edit Test screen shows: the draft's `Editor`, the layer's `Scope.Editor` or `Library.Editor`. |
| `SuiteDiffViewModel` | `SuiteDiffView` | Rows from `SuiteDiff` / `ReleaseDiff`. |
| `LibraryViewModel` | `LibraryPane` | Test Library tab: save a test in, add to the open draft, delete. |
| `NewTestPatternViewModel` | `NewTestPatternView` (dialog) | Suggest From Pattern. |
| `TryDraftViewModel` | `TryDraftView` (dialog) | Picks the unit for a trial run (§8.21). |
| `SuiteSeedBannerViewModel` | `SuiteSeedBanner` | Seed pending / postponed / failed notice with Try again; shown on Home (`HomeViewModel.SeedBanner`) and Admin (`AdminViewModel.SeedBanner`). |
| `ReleaseNotesViewModel` | `Views/ReleaseNotesView` (dialog "What changed in your tests") | Step B5. Shown from `MainViewModel` after sign-in when the user's `ReleaseManager.EffectiveRelease` differs from the release in their `UserReleaseNotices` row: per modality the user has units for, the suite version change and, as bullets (`ReleaseNoteRow.Bullets`: `SuiteDiffBullets.Build` then the change notes of the versions between and "Report layout changed"): tests added, removed, renamed and changed by name, make/model versions by kind, input pages by name, layer page edits as one count per make/model, suite details; lists stop after six names with "and N more". Dismissing calls `SetNoticeSeen`. The first sign-in after Stage B stores the current release without showing anything. Writing the marker is not administrator-only and not audited. |

Screen navigation (`ViewModels/Designer/TestSuitesViewModel.cs`): `Screen` (a `SuiteScreen`) and `PreviousScreen` drive one visibility bool per screen (`IsSuiteListScreen`, `IsVersionsScreen`, `IsOutlineScreen`, `IsEditTestScreen`, `IsScopeScreen`, `IsPreviewScreen`, `IsPublishScreen`). Open Suite (`OpenSuiteAsync`, suite list row and preview) always lands on `Outline`: a suite with no draft gets one first (`StartDraftAsync`: `SuiteManager.CreateDraft` from the newest published version, else the newest retired one, else empty; then `SuiteListViewModel.ReloadAsync`), and there is no suite home (redesign C1). `ShowScreenCommand(SuiteScreen)` is the way the UI moves between screens: Publish runs `PublishAsync`; Versions needs a selected suite; InputPages opens the Input Pages screen (the screen switch itself is in `TestSuitesViewModel.Navigation.cs`); Preview records `PreviousScreen`; EditTest opens the selected test (`OpenTestAsync`); the others go through `RequestScreenAsync(target, enter, pageTab, library)`. That method is the leave check: when `ComputePending()` is true on an editing screen (EditTest, with edits not saved explicitly; autosave does not count), `LeaveScreenViewModel` asks Save, Discard or Stay, and Stay cancels. Then it refuses a target that needs a draft and none is open, runs `enter`, and calls `ApplyScreen`, which resets the edit source to `Suite` (except for EditTest and Preview), takes the editor baseline for an editing screen and rebuilds `Breadcrumbs`. `ActiveEditor` follows `EditSource`. Library tests open on the same Edit Test screen with `IsLibraryEdit` true and `ShowSuiteLinks` false, so they have no Preview This Test link, no Tests and Outline crumb and no previous or next. `ActiveSaveCommand` saves whichever editor the screen shows. `Back To Test Library` returns through the leave check.

Release pin picker: `UserEditorViewModel` (`ReleasePinOptions`, `NoReleasePinText`, `CanPinRelease`; administrators only) saves or clears the user's `UserReleasePins` row through `ReleaseManager`; a retired current pin stays listed so it is not lost silently.

Edit Formula dialog: the expand button (`Maximize2`, tooltip "Edit in a Larger Window") beside each of the five formula boxes in `Views/Designer/TestEditorPane.axaml` (Condition, Formula, Limit: minimum, Limit: maximum, Limit: pass condition) runs `TestEditorViewModel.ExpandFormulaCommand` (`[RelayCommand]` on `ExpandFormula(string which)`). That opens `FormulaDialogViewModel` (`ViewModels/Designer/FormulaDialogViewModel.cs`) in `FormulaDialogView` (`Views/Designer/FormulaDialogView.axaml` and `.axaml.cs`) on a working copy of the box text, with the box's own validation context, a large `FormulaEditor`, the problems list and the formula guide, shown as formatted sections (`FormulaGuideSections`, `Models/Testing/Suites/Formulas/FormulaGuideSections.cs`). Apply writes the copy back to the box; Cancel (Esc) discards it. The dialog is shown on the `DialogManager` of the Test Suites page: `TestSuitesViewModel` registers `FormulaDialogView` and `SuiteDraftViewModel.DialogProvider` (set to `() => Dialog`) feeds `TestEditorContext.DialogProvider`.

### 8.21 Test designer (`ViewModels/Designer/`, `Views/Designer/`, `Views/TestEntryCard.axaml`, `Controls/DispatcherDraftTimer.cs`)

The test designer is the draft editing of a suite (glossary: test designer; the other screens are in §8.20). Its screens are **Tests and Outline** (`Views/Designer/SuiteDraftPane`: since redesign C1 stage 1 the outline `OutlinePane` with sample result chips (`SuiteSampleResults`, `SuiteDraftViewModel.Samples.cs`, on only when `SuiteDraftViewModel.SampleResultsEnabled`, which `App` sets; worked out at the validation pause tick, after a restore and on opening), the selected test in `Views/Designer/TestEditorScroll` (identity, input and calculation panels in one scroll; under the formula the input page dock `Views/Designer/InputPageDock` on `TestEditorViewModel.PagePicker` (`PagePickerViewModel`; Pick From Page raises `ReferencePicked`, which `TestCalculationPanel` passes to `FormulaEditor.InsertReference` when it is on screen); the walkthrough on its own tab; Full Screen opens Edit Test) the View switch (`TestSuitesViewModel.Views.cs`: `DesignerView` Editor, Graph (`SuiteFormulaGraph`, drawn by `Views/Designer/FormulaGraphCanvas`) or Code (`CodeBlock`s; the selected test's formula and limits bound to `Draft.Editor`), one shared selection, rebuilt on switching and after each validation while shown), and the Preview pane, a detail pane with `LivePreviewPane` (`IsStacked`) shown while `TestSuitesViewModel.IsPreviewPaneOpen` and a test is selected), **Edit Test** (`Views/Designer/EditTestScreen.axaml`: the **Definition** tab holds `TestEditorPane`, the **Walkthrough** tab holds `WalkthroughEditorPane`; previous and next test, Save Test, Preview This Test, Back To Suite or Back To Test Library) and **Preview** (`Views/Designer/PreviewScreen`). The old three-pane layout is gone. `SuiteDraftViewModel` owns the draft and its children: `Core` (a `DraftEditorViewModel<SuiteDefinition>`), `Outline` (`OutlineViewModel`) and `Editor` (`TestEditorViewModel`, null when no test is selected; the right pane then shows the suite header). `TestSuitesViewModel` owns the page, the screens, the leave check and `FlushOpenDraft()`.

| Type | File | Role |
|---|---|---|
| `DraftEditorViewModel<T>` | `ViewModels/Designer/DraftEditorViewModel.cs` | Working copy, `IsDirty`, snapshot undo/redo (100 steps), autosave every 2 minutes through an injected `IDraftTimer`, `Flush()`, `Restored` event. Stage D reuses it for report templates. |
| `IDraftTimer`, `DispatcherDraftTimer` | `Controls/DispatcherDraftTimer.cs` | The timer seam and its dispatcher-based implementation. |
| `OutlineViewModel`, `OutlineSectionViewModel` | `ViewModels/Designer/OutlineViewModel.cs` | Groups (the on-screen name of `SuiteTest.Section`) and tests; `MoveTest(id, section, index)`; add, duplicate, remove, filter. A group collapses and expands with `ToggleGroupCommand` and renames inline with `BeginRenameCommand`, `CommitRenameCommand` and `CancelRenameCommand` (`EditName`). Expanded state is view state only: it survives Rebuild and Reload and is neither saved nor in the definition. View `Views/Designer/OutlinePane`. |
| `TestEditorViewModel` | `ViewModels/Designer/TestEditorViewModel.cs` | One test: Identity, Inputs, Calculation, Limits quick-fill ("Within ± % Of Target": -p/100 × target and p/100 × target), Problems (re-validated 300 ms after the last change); `LastEditedField`. View `TestEditorPane`. |
| `LivePreviewViewModel` | `ViewModels/Designer/LivePreviewViewModel.cs` | Sample readings, "other results" for `{test.…}`, unit attribute samples, and sample component and hybrid values for `{probe.…}`, `{detector.…}`, `{collimator.…}` and `{hybrid.…}`. View `Views/Designer/LivePreviewPane`. |
| `TestEntryCard` | `Views/TestEntryCard.axaml` | The test card and inputs template, shared by `TestSessionEditorView` and the live preview. |
| `WalkthroughEditorViewModel` | `ViewModels/Designer/WalkthroughEditorViewModel.cs` | The walkthrough group: purpose, equipment, notes, steps, manufacturer notes, preview and unit picker. Holds no Avalonia type. View `Views/Designer/WalkthroughEditorPane.axaml`, hosted as the **Walkthrough** tab of `EditTestScreen`. |
| `WalkthroughStepViewModel` | `ViewModels/Designer/WalkthroughStepViewModel.cs` | One step card: text, step image (bytes and stored path), caption; add, duplicate, remove, reorder. `ImageStore` defaults to `ContentImageStore("TestSuites/images")`. |
| `ManufacturerNoteRowViewModel` | `ViewModels/Designer/ManufacturerNoteRowViewModel.cs` | One manufacturer note: make, model ("All models" or a model) and note; make and model suggestions come from existing units and override layers. |
| `TestEditorViewModel` (pages part) | `ViewModels/Designer/TestEditorViewModel.Pages.cs` | The **Input Page** panel of the test editor (the pages the test reads or owns) and the **Applies when** formula (`AppliesWhen`, `AppliesProblem`; stored as `SuiteTest.Applies`, F225). A partial file because of the 800-line debt ratchet. View `Views/Designer/InputPagePanel.axaml`. |
| `TestEditorViewModel` (for-each part) | `ViewModels/Designer/TestEditorViewModel.ForEach.cs` | The **For each** picker on the Definition tab (None / Each X-ray detector / Each transducer / Each collimator), offering only the kinds `ForEachExpander.KindsFor` allows for the suite's modality; it sets `SuiteTest.ForEach` and the formula context's `ForEach`. |
| `PageEditorViewModel`, `PageEditorContext`, `RemovedItem` | `ViewModels/Designer/PageEditorViewModel.cs` | The page editor: tables, columns and page cells, rename, remove, the Problems strip (F218 to F227, S414 to S424, W509 to W512, refreshed 300 ms after the last change) and the live preview of the page (sample values from `PageDemoData`, evaluated with `PageEvaluator`). View `Views/Designer/PageEditorView.axaml`. |
| `PageTableEditorViewModel` (`ImportAlias`, `LayerItemTag`), `PageColumnEditorViewModel`, `PageCellEditorViewModel` | `ViewModels/Designer/` | One table (rows, `maxRows`, import settings), one column (kind, unit, decimals, formula, items, row statistic) and one page cell; each writes into the model it wraps and tells the page editor. |

Pitfalls:
* `DraftEditorViewModel.Restored` fires after undo, redo or a restore. `SuiteDraftViewModel.OnCoreRestored` rebuilds `Outline` and `Editor`, so the views rebind; never keep an editor reference across a restore.
* Undo coalescing: `SuiteDraftViewModel.MarkChanged()` passes `Editor?.LastEditedField` to `DraftEditorViewModel`. Set `LastEditedField` before the edit is marked; edits to the same field within one second are one undo step. It is reset to null on selection change.
* The live preview builds a throwaway `TestSessionEditorViewModel`. Dispose it and call `CrashHandler.UnregisterDraftSaver` for it, or the preview is written to disk as a real test draft.
* Save on leave (architecture.md D59) and the leave check: D59 says there is no navigation veto, but leaving an editing screen with unsaved edits now asks Save, Discard or Stay, and Stay cancels the move. Autosave is not an unsaved edit. D59 needs an update (not edited in this change). `TestSuitesViewModel` still registers `PublishSuiteView` on `Dialog` (line 177); check whether that is still needed now that Publish is a screen. Saves happen in `TestSuitesViewModel.Dispose` (HomeViewModel calls it), on suite or version switch, and in `FlushOpenDraft()` from the `desktopLifetime.Exit` handler in `App.axaml.cs`, before the exit backup. `FlushOpenDraft` is static, so it must not depend on the page being open.
* Ctrl+Z and Ctrl+Y are handled on the tunnel route, so a formula box's own text undo does not take them first.

Designer extras (step B4):

* **Test patterns** (`Models/Testing/Suites/TestPatterns.cs`): `TestPattern` enum; `TestPatternInfo` gives the names and descriptions in Suggest From Pattern order; `TestPatterns.Create(pattern, PatternOptions)` returns a `SuiteTest`. The dialog is `NewTestPatternViewModel`.
* **Test library** (`Models/Testing/Suites/TestLibrary.cs`): static class `TestLibrary` and `LibraryEntry`; table `TestLibrary` is created additively with the suite tables. It is a root table in sync group B (`Olympus.Sync.Contracts/SyncSchema.cs`, editable records). Save To Library copies a test in; Add To Suite… copies it into the draft with a new unique id. The tab is `LibraryViewModel` (Refresh, Rename, Add To Suite…, Delete with a Yes / No confirmation); it takes the open draft through the page's `CurrentDraft` delegate.
* **Suite toolbar** (`Views/Designer/SuiteToolbar`, §8.20) holds Save Draft, Undo, Redo, Publish…, Add Test (Blank test, From a pattern… (the Suggest From Pattern dialog), Duplicate selected test) and More (Suite header, Save selected test to library, Try draft on unit…). Remove, New Group and Rename Group are on the Tests and Outline screen (`SuiteDraftPane`: the selected test's footer, the outline's header). How a draft saves: edits stay in memory until the draft is saved. `Save Draft` (enabled when `IsDirty`) calls `Core.Flush()`, which writes through `SuiteManager.SaveDraft` (administrators only, not audited; a refusal shows in `SaveError`). The draft also saves on leave (see the save-on-leave pitfall below) and autosaves every two minutes (`DraftEditorViewModel.AutosaveInterval`, only when the app has set `SuiteDraftViewModel.TimerFactory`). Validation problems never block a save, only Publish.
* **Trial mode**: `SessionMode.Trial`. `TestSessionEditorViewModel` exposes `Mode`, `IsTrial`, hides session actions when trial, and sets the title "Trial run: nothing is saved". Save, persist and export paths return early when `IsTrial`, and the crash draft saver is not registered. `TryDraftViewModel` picks the unit; `SuiteDraftViewModel.BuildTrialDialog` opens the testing dialog. Any new save or export path in the testing dialog must check `IsTrial`.
* **Layer scope comparison**: `ScopeViewModel` drives the layer scope; `TestComparisonViewModel.Compare` sets up the layer test beside its base test, shown in `Views/Designer/TestComparisonPane`. The tint by origin (base, make layer, model layer) shows in the Scope tab's own list; `OutlineViewModel.SetOrigins` exists but the Draft tab outline (the base suite) is not tinted.
* **Walkthrough editor** (Stage C, `WalkthroughEditorPane`): step pictures are added by Add Picture… (`ImageService.PickImageAsync`), by dropping an image file on a card, or by Ctrl+V; the bytes go through `ContentImageStore.AddAsync` on the pool, so a saved draft never names a file that was not written. Pictures are shown as bytes and stored paths in the view model; the view makes the bitmaps. Reorder is by drag or Alt+Up / Alt+Down. Preview is the testing dialog's own `WalkthroughEntryView`, with Fit To Tablet Width (768 px). A missing picture shows "Image missing" and publish reports it as S410 (spec `docs/specs/test-suites-stage-c.md` §3, §5).
* **Add To Release**: at the end of `PublishSuiteViewModel`. The dialog stays open after publish; Close uses `CancelCommand`, and its result is Success = `HasPublished`.

### 8.22 Report designer (`ViewModels/Reporting/`, `Views/Reporting/`, `Models/Reporting/LayoutEditor.cs`, `Controls/BlockCanvas.cs`)

The report designer is the editor on the Report Templates page (`ApplicationPageNames.ReportTemplates`, sidebar "Report Templates", administrators only; glossary: report designer). It edits one open draft at a time, reusing the draft machinery of §8.21 (`DraftEditorViewModel<T>`) and the version list of §8.20 (`VersionListPane`, generic over `IVersionRow`, base class in `ViewModels/Designer/VersionListViewModel.cs`).

| View model | View | Role |
|---|---|---|
| `ReportTemplatesViewModel` | `Views/ReportTemplatesView` (registered in `App.axaml.cs`) | Owns the children below (`List`, the open designer); static `FlushOpenDraft()` is called from the `desktopLifetime.Exit` handler next to the test designer's (save on leave, architecture.md D59). |
| `TemplateListViewModel` | `Views/Reporting/TemplateListPane` | Templates and their versions: New, New Draft From…, Delete Template, Delete Draft, Retire, Compare, Publish, Export (the generic Export of `VersionListViewModel`; `BuildExport` writes `ReportTemplateManager.ExportVersionFile`) and Import (`ImportAsync`: reads the file with `TemplateExchange.Read`, asks before replacing an existing draft, stores the pictures, then `ImportDraft`; a refused file shows its first problems with their JSON paths and nothing is imported). `PickOpenPath` and `PickSavePath` are set by `Views/ReportTemplatesView.axaml.cs` (file types `*.json`, `*.zip`). The exchange is described in §8.8. |
| `ReportDesignerViewModel` | — | The one open draft: palette, canvas, properties and preview. |
| `TemplateDraftViewModel` | — | Implements `ILayoutHost` (`ViewModels/Reporting/ILayoutHost.cs`) and wraps `DraftEditorViewModel<ReportLayout>`: undo, autosave, save on leave. |
| `PublishTemplateViewModel` | `Views/Reporting/PublishTemplateView` | Problems (errors block publishing), the diff against the previous published version, the change note. |
| `BlockPaletteViewModel` | `Views/Reporting/BlockPalettePane` | Block types from `BlockCatalogue` and the presets. |
| `BlockPropertiesViewModel`, `PropertyFieldViewModel` | `Views/Reporting/BlockPropertiesPane` | One generic form built from `BlockCatalogue`; no form per block type. Page and style settings when nothing is selected; the `when` box; the Internal tick. It reloads its form only on `Layout`, `SelectedBlockId`, `TestChoices` and `SectionChoices` changes, once per applied edit (`ReloadCount` is the test seam). |
| `ReportPreviewViewModel` | `Views/Reporting/ReportPreviewPane` | Test session picker (Complete test sessions of the template's scope), Refresh Preview, Client Copy. The newest render wins (`LatestOnly<T>`, `Models/Imaging/FrameCache.cs`). |

**Edits are pure.** `Models/Reporting/LayoutEditor.cs` (`Insert`, `Move`, `Remove`, `Duplicate`, `SetProp`, `SetWhen`, `SetInternal`, `SetPage`, `SetStyle`) returns a `LayoutEdit`: the new layout, a `Problem` when the catalogue's placement rules forbid the change, and the block id. The input is never mutated. Positions are `BlockTarget` (region, columns block id, column, position); `BlockTargets` finds them (`Locate`, `After`, `EndOf`, `Step`). `BlockPresets` (`Models/Reporting/BlockPresets.cs`) holds the ready-made blocks (key, label, block type, settings); a palette drag carries `preset:<key>`. `BlockSummaries.Summarize` with `SampleFacts` writes the one-line canvas card. `TemplateDiff.Compare` (`Models/Reporting/TemplateDiff.cs`) gives added, removed, moved and changed blocks and page and style changes; `Summary()` gives the one-line form, such as "2 added, 1 removed, 3 changed; page: margins".

**Canvas.** `Controls/BlockCanvas.cs` (+ `BlockCanvas.Sheets.cs`) draws the body as one sheet per page: `BodySheets.Split` (`Models/Reporting/BodySheets.cs`, pure) starts a new sheet after each Page Break block (the break stays the last card of the sheet it ends), each sheet is labelled "Page N", the header is editable on sheet 1 and the footer on the last sheet, and the others show dimmed read-only copies. Sheets are 720 px wide at 100 % and scaled by a `LayoutTransformControl` to the canvas's `Zoom` (percent, 50 to 200 in steps of 25, `ViewModels/Reporting/SheetZoom.cs`; bound two-way to `ReportDesignerViewModel.CanvasZoom`, whose zoom buttons sit over the canvas corner; Ctrl and the mouse wheel step it through `BlockCanvas.ZoomByWheel`), so hit-testing maps bounds through `TransformToVisual`, and the canvas scrolls both ways when a zoomed sheet is wider than it. The Preview tab zooms its page with the viewer's own zoom (`DocumentViewerViewModel.Zoom`, 25 to 300; `ReportPreviewViewModel.Zoom` keeps it across Refresh Preview; `ReportPreviewPane.ZoomByWheel`). `ReportTemplatesViewModel` carries both zooms from one designer to the next; a body `DropList` carries its `Offset` in the body list and a drop below a sheet's Page Break lands before it. An Add Page button under the last sheet and `ReportDesignerViewModel.AddPageCommand` both apply `LayoutEditor.AddPage` (a Page Break at the end of the body, undoable); `ReportDesignerViewModel.PageCount` is the number of sheets. Each block is a card, nested column cards included. `BlockCanvas.Input.cs` handles pointer and keys (Delete, Alt+Up, Alt+Down, Ctrl+D, Up, Down); `BlockDrag.cs` holds the drag payload (a palette type or preset, or an existing block) and the drop indicator. Ctrl+Z, Ctrl+Y, Ctrl+S and Ctrl+P are page shortcuts.

**Paper (WYSIWYG canvas, D289).** With `BlockCanvas.Sample` set (`ReportDesignerViewModel.Sample`, a `SampleReport`: context + key), `Controls/BlockCanvas.Paper.cs` draws every block as a picture made by the real renderer: `Services/Reporting/BlockPictures.cs` puts the block alone on a QuestPDF page as wide as the block is in the report (`ContinuousSize`, or a fixed size for a cover page and a sole cell child) through `ReportRenderer.ComposePicture` inside `ReportRenderer.InPictureState` (the normal pass's thread state), and `GenerateImages` makes the PNG. `Controls/BlockPictureCache.cs` draws them off the UI thread, two at a time, keyed by sample key + block JSON + page and styles + region + size + client copy + DPI (`Synchronous` is the headless test seam); `Changed` makes the canvas draw again. The sample data is `Services/Reporting/SampleReportContext.cs`: `Build(modality, SampleScenario)` makes a unit, site and signed session from `DemoDataService.Specs` and the demonstration reading cases (`DemoDataService.FillSample` on the scope's suite, or the built-in practice suite `PracticeSuite(modality)` for scope Any), so each modality looks like its own report; `ForLayout` adds chart history and pictures, formula pictures (UI thread), input pages, page slots, key images (drawn phantoms) and template images; `DataKey(layout)` says when it must run again. Scenarios: Typical (one failure and its follow-up), All pass, Nothing recorded (a draft), Long text. The paper flows the body over sheets as the PDF does (an estimate, the Preview tab stays exact): a cover page gets its own sheet, a Page Break starts a sheet, a block that does not fit goes to the next sheet ("Page N (the body flows on)"), a heading keeps with the next block, and a long table (`summaryTable`, `readings`, `pageData`, `notes`, `instruments`, `followUps`) goes on over the next sheet as clipped pieces. A columns block shows its whole picture with transparent cells over it (drop lists, child cards). A block the sample leaves out (condition, hide when empty, client copy, skip first page) is a thin dashed strip. Cards keep the outline's gestures; a ghost of the real picture follows a drag (`ShowGhost`). `BlockCanvas.Edit.cs`: double-click (or Enter) on a Text or Heading block opens a box under it; `{` lists the tokens (`OpenToken`, `MatchTokens`), `}` or choosing a token applies the text so the picture shows the value. `View` (`CanvasView`: Pages, Spread, ClientAndInternal) and `Redline` (margins and block sizes in points) are chosen above the canvas with the modality picker (scope Any only) and the scenario chips. The palette's Pictures switch (`BlockPaletteViewModel.ShowPictures`) shows each entry drawn (`Controls/BlockPaletteThumb.cs`). Without a sample (it could not be made, or a test) the canvas draws the cards below.

**Page-break markers.** `ReportRenderer` with `RenderOptions.Anchors` draws each top-level body block inside a QuestPDF `Layers` container; the extra layer holds `@@<blockId>@@` as 1 pt white text (`PageMap.MarkerFor`). Not ⟦⟧: those glyphs do not survive text extraction (`AnchorSpikeTests`). `PageMap` (`Services/Reporting/PageMap.cs`), built with `PageMap.From(PdfText.PageTexts(pdf), layout)`, gives each block's first and last page (`FirstPage`, `LastPage`, `Pages`, `BlocksStartingOn`, `IsFirstOnPage`). `PageOverflow.Compute(layout, map)` (`Services/Reporting/PageOverflow.cs`, pure) turns the map into `PdfPageEnd`s: the PDF pages that end by themselves after a block (not at a Page Break block). The canvas draws them as dashed lines "Page N ends here in the PDF" after that block (exact from the last preview, at block granularity: a page may end inside a long block, the line is then after it); none before the first preview; greyed once the layout changes.

**Practice blocks** (built for the practice suites, `PracticeSuites/`): **Page Data Table** (`pageData`: one input page table, chosen columns `colId | Header | suffix`, `#row` for the row label, `group` super-headers `Header | span`), **Data Chart** (`dataChart`: scatter, line, bar or numberLine from `series` lines `label | x formula | y formula | style`; x or y may be a `;` list of one-number formulas, one point each, for chosen table rows: `ReportDataLines.ListParts`, which does not split inside quoted text; a failing part leaves its point and its pair out, and on a bar or number line keeps its position as a gap so the bars after it stay under their categories, `DataChartBlock.BarSlots` / `Categories`, `points+fit` prints the least-squares line and its equation, reference `lines`), **Cover Page** (`coverPage`: own first page without header or footer; body page numbers start after it; must be the first body block, R604; with `background` set it draws that full-page artwork and sets the words in the practice's Word-cover positions, plus the `copyright` line under the band). Bundled report fonts: `ReportFonts/*.ttf` (Montserrat, SIL OFL), embedded and registered with QuestPDF by `Services/Reporting/ReportFonts.cs`; a template font that ships with Olympus is used even when not installed. Style options for practice layouts: `heading.color` (ink | accent, accent is bold) and `heading.rule`, `text.color` (ink | accent | muted), `summaryTable.testColor`, `pageData.shadeBlanks` (blank cells #D9D9D9); `pageData.row` prints one row only (nothing, and with `hideWhenEmpty` no gap, for an unused row: a block per transducer), a column line `=text | Header` prints fixed text on every row (a Pass Criteria column), `hideColumnWhen` (`colId | condition`, a block condition) and `hideBlankColumns` (every cell blank or N/A) leave a column out and narrow its super-header (`PageDataBlock.ShrinkGroups`), `mergeRepeated` / `mergeBlanks` merge equal neighbours or the blanks under a value into one cell (`PageDataBlock.Spans`, explicit row and column placement); `readingDecimals` prints readings at their column decimals (otherwise as typed), `transpose` turns the table, a column per row (`PageDataBlock.Transpose`); `dataChart` kind `gauge` draws a half dial whose bands run to each series' x, labelled with its name and y (`DataChartBlock.GaugeBands`, also in the live chart); `summaryTable.notPerformedText` (the practice kit prints N/A), `indent` (test ids printed as sub-rows) and `compact` (practice style, about 45 rows on a page); every cartesian data-chart series draws markers; an x axis whose values are all whole numbers ticks in whole numbers, and the x range gets half a step of room where a point sits on its end; `dataChart.grouped` puts bar series side by side per point position under `categories` labels (with a legend); reference-line labels stack clear of each other (`DataChartBlock.LineLabels`). `notes.source` = page prints the entries of `pageItem` (`page.cell` or `page.table.column`, one paragraph per used row; `ReportPageData.ItemTexts`), e.g. a section's comments box from a one-row text-column table. A columns block whose children are all left out is left out itself (`ReportRenderer.LeftOut`): QuestPDF drops a whole `PreventPageBreak` section that ends in a spaced row of empty cells. Sections: a body heading of level L and the blocks up to the next heading of level ≤ L (or a page break) move whole to the next page when they fit on one page (`PreventPageBreak`, probed against the real header and footer). Practice look of the summary page: `infoPanel.style`/`instruments.style` = grid, `summaryTable.style` = practice with `headers` and `statusColor` (a Not performed test prints "N/A"), `notes.style` and `signature.style` = practice (signature image of the signer, only when signed), `rule.width`/`rule.align`, `text.italic`, and `skipFirstPage` on header and footer blocks (QuestPDF SkipOnce). Date tokens `{session.testMonthYear}` ("November 2026") and `{session.testYear}`. Page values are built once per render by `ReportPageData` (`Services/Reporting/ReportPageData.cs`), shared with the readings block. A block `when` reads `{session.*}`, the unit's attributes `{unit.<key>}` (`ReportContext.UnitAttributes`; the session snapshot wins) and `{test.<id>.performed}` (false when the test is Not performed or not in the session; `FormulaScope.TestPerformed`, null outside reports so `.performed` stays an error in suites). Pitfall: arithmetic on a whole page column is not element by element (`{data.p.t.col} * k` fails), so a chart series reads a calculated column.

Tests: `LayoutEditorTests`, `BlockTargetsTests`, `BlockPresetsTests`, `BlockSummariesTests`, `TemplateDiffTests`, `PageMapTests`, `SheetsTests` (Add Page, sheet split, PDF page ends), `BlockCanvasTests`, `BlockCanvasPaperTests` (paper, flow, views, redline, drop, editing on the page), `Reporting/SampleReportContextTests` (sample data per modality and scenario, block pictures), `TemplateExchangeTests` (template file round trip, strict reading with JSON paths, pictures, import as draft), `ExchangeViewRenderTests` (the Import / Export buttons and the release bundle panel render), and `ReportDesigner/` (`TemplateDraftTests`, `BlockPropertiesTests`, `PreviewTests`, `ReportDesignerTests`); the release bundle is covered by `Suites/ReleaseBundleTests`.

### 8.23 Simulation page (`ViewModels/Simulation/`, `Views/Simulation/`, `Services/Simulation/`; architecture.md D103–D107)

The page (`SimulationViewModel`, `SimulationView`) has the Studies, Phantoms and Simulated Units tabs (`StudiesTabViewModel`, `PhantomsTabViewModel`, `SimulatedUnitsTabViewModel`) and opens a study on the study screen. User guide: `docs/user-guide/simulation.md`.

| Part | Where | Notes |
|---|---|---|
| Study screen | `StudyScreenViewModel` (partials `.Setup`, `.Preview`, `.Job`, `.Recon`, `.Kernel`, `.Actions`, `.Browser`, `.Focus`, `.Pipeline`, `.Workspace`), `StudyScreenView` | The one view model of a study in every workspace: header (recipe line, state chip, Primary by state, ⋯), set-up, Preview Image, Acquire and the job strip, reconstructions, ground truth, details, notes. `StudyScreenView` builds the workspace's view with the `ViewLocator` and moves the one `DicomViewerView` into its `ViewerSlot` (`DetachViewer` → `DicomViewerView.MoveOutOf`, then `ApplyViewerChrome` while the viewer is in no view, D104). |
| Workspaces | `ViewModels/Simulation/Workspaces/` (`WorkspaceViewModel`, `Ribbon…`, `Pipeline…` with `PipelineNode` and `PipelineRunValues`, `Instrument…`, `Notebook…`), `Views/Simulation/Workspaces/` | Presentation state only; a workspace view follows the study only while it is on screen (`Activate` / `Deactivate`), so a view switched away can be collected. `SimulationLayout` / `SimulationLayouts` give the names and the menu order. |
| Panels | `Views/Simulation/Panels/` | Set-up sections (`*Section`, `SetupPanel`), `PreviewImageView`, `JobStrip`, `ReconstructionsPanel`, `ReconstructionFilmstrip`, `GroundTruthPanel`, `DetailsPanel`, `KernelPicker`, `StudyBrowser`, `HostedViewerToolbar` (the viewer's ribbon tabs and Measurements in a workspace's own layout), `InstrumentConsole`, `InstrumentDrawer`. |
| Controls | `Controls/` | `StageGraph` and `NodeSlider` (Pipeline canvas), `GantrySchematic` and `ReadoutStepper` (Instrument console), `NotebookCell`, `SentenceEditor` and `SentenceToken` (Teaching notebook), `StageStepper`, `ColourBar`, `WorkspaceGlyph`. |
| Ground truth | `GroundTruthTabViewModel`, `GroundTruthLines`; `Olympus.Simulation/Truth/` | True values from a noise-free reference reconstruction run as a Reference image job; ACR-style metrics (`AcrCtMetrics`) and low-contrast d′ (`LowContrastDetectability`). |
| Jobs and storage | `Services/Simulation/` (`SimulationJobs*`, `SimulationStore`, `DiskStageCache`, `SimulationThumbnails*`, `ExportSimulationStudy`, `SimulationEstimates`, `SimulationDose*`) | App-scoped jobs (acquisitions and reconstructions in one queue; Preview, reference images and dose tables in their own lanes, paused while the CPU is busy); the jobs indicator and flyout in the shell (`JobsIndicatorViewModel`, `JobsFlyoutView`). |

Tests: `Tests/Olympus_2.Tests/Simulation/` — `LayoutParityTests` (commands reached in every workspace and state; `.Leaks.cs`: 20-switch, every-pair and Measurements leak tests), `StudyScreenLayoutTests` (image budget, text, KernelPicker, Pipeline inspector at the laptop's sizes), `PipelineWorkspaceTests`, `PipelineNodeValuesTests`, `InstrumentWorkspaceTests`, `NotebookWorkspaceTests`, `StudyPreviewTests`, `StudyJobTests`, `ReconstructionsTests`, `GroundTruthTabTests`, `SimulationPageTests`.

## 9. Shielding design

### 9.1 Models

* `ShieldingDesign` (`Models/ShieldingDesign.cs`): name, revision, type, status, designer, calculation method, workload distribution, patients per week, workload per patient, `BeamKvp` (Table A.1 fits) or `TubeOutput` (measured output), CT workload (`HeadProceduresPerWeek`, `BodyProceduresPerWeek`, `HeadDlp`, `BodyDlp`, `CtKvp`, `CtContrastRepeatPercent`; `IsCt`), `NmHourlyCheck` (`IsNm`), outside designer (`OutsideDesigner`, `OutsideCompany`, `OutsideReportReference`; `IsOutside`), notes, floorplan image path and `FloorplanData` JSON, `Barriers`, `TotalWorkload`.
* `ShieldingBarrier`: one wall/door/window: type (Primary/Secondary), adjacent area, material, distance, occupancy factor T, use factor U, design goal P, existing thickness, preshielding, K_sec¹ component, calculated required thickness and lead equivalent, `WallId` (when generated from a floorplan wall), `SummaryLine`.
* `ShieldingManager`: `CreateTables` (with column migrations), `GetDesignsForUnit`, `GetDesignCountsByUnit`, `GetDesign` (with barriers), `AddDesign`, `UpdateDesign` (replaces barriers), `DeleteDesign` (also removes image files).

### 9.2 Calculation (`Services/ShieldingConstants.cs`)

* `ShieldingConstants` / `ShieldingConstantsService`: `shielding-constants.json` in the data folder holds workload-distribution constants and Archer parameters by material (primary and secondary) and Table 4.6 preshielding values. A template is written when missing. `Current`, `Reload()`, `Distribution(name)`, `Parameters(distribution, primary, material)`, `PreshieldingFor(option, material)`, `PreshieldingOptions`.
* `ArcherCalculator`:
  * `Transmission(x, α, β, γ)` = [(1 + β/α)e^(αγx) − β/α]^(−1/γ).
  * `Thickness(B, α, β, γ)` is its inverse.
  * `Calculate(BarrierInputs)` → `BarrierResult` (required thickness, lead equivalent, warnings, or a message explaining why no thickness could be given). Primary kerma comes from tube output, Table 4.5 or the constants file; secondary kerma from Table 4.7; Table A.1 fits are used when a beam kVp is set.
  * Several sources (`BarrierInputs.Sources`, a list of `SourceContribution`: label, distance, patients per week, workload per patient): K(0) = Σ K¹ᵢ·U·Nᵢ/dᵢ² is summed before B = P/(T·K(0)) is solved (architecture.md D20). A one-item list is the same as giving its distance and workload directly; a source that can't be calculated is named in the problem.
* CT (`Data/NcrpCtData.cs`, `Services/CtShieldingCalculator.cs`; architecture.md D21): NCRP 147 §5.6 DLP method. K¹sec(head) = κ_head·DLP, K¹sec(body) = 1.2·κ_body·DLP, × (1 + contrast %); `WeeklyKermaAt1m`; K(0) = Σ sᵢ·K¹/dᵢ² over `SourceShare`s (`FloorplanModel.CtSharesFor`: every source an equal share) or K¹/d² from the barrier's distance; CT-scatter Archer fits for lead and concrete at 120/140 kVp, Table A.1 fallback for other materials with a warning; primary barriers calculated as secondary with a note. Same `BarrierResult` as the radiographic calculation. Values are transcribed from secondary sources (AAPM lectures) and listed in the shielding plan for checking.
* Nuclear medicine (`Services/NmShieldingCalculator.cs`; architecture.md D23): AAPM TG-108 method for any nuclide. Per source location (`NmSourceInput` from `FloorplanModel.NmSourcesFor(wall)`, or `NmSourcesAt(d)` for hand-entered rows): D = N·A₀·F·f_body·v·Γ·t·R_t/d² with `ReductionFactor`; each location through its own nuclide's `Radionuclide.Transmission`; thickness and lead equivalent solved by bisection (`Solve`) from T·ΣDᵢBᵢ(x) = P (mSv/wk); optional 0.02 mSv-in-any-hour check for P < 0.1 (first hour at each location, no T), the larger thickness governs. Missing nuclide data or fits are reported. `Radionuclide.DoseRateConstant` (TG-108 0.143 for F-18; else air-kerma Γ as dose, noted), `DefaultBodyTransmission` (0.64 positron emitters, else 1).
* Outside designs (`Services/OutsideDesign.cs`): `RequirementFrom(text, material)` reads the designer's requirement with `ThicknessParser` ("mm Pb" on a non-lead barrier is kept as a lead equivalent only); nothing is calculated.
* `ShieldingOptions.ShieldedModalities` / `IsShielded`: radiographic modalities plus gamma camera and PET (the Shielding page's "Shielded modalities" filter and unit count).
* `ThicknessParser`: reads free-text thickness ("1/16 in Pb", "0.8 mm Pb", "6 in") and `AdditionalNeeded(existing, required, requiredLead, material)`.
* Calculation method (`ShieldingDesign.CalculationMethod`, `ShieldingOptions.CalculationMethods`): NCRP 147 Radiographic, NCRP 147 CT, Nuclear Medicine (TG-108 method), Outside design. A null value (older designs) means radiographic (`EffectiveCalculationMethod`). `AvailableCalculationMethods` lists the ones the editor can calculate; `DefaultCalculationMethodFor(modality)` only returns one of those. The editor's picker is hidden while only one is available.
* Radionuclide data (`Services/RadionuclideData.cs`): `RadionuclideDataService` merges `RadionuclideTable` with `radionuclide-data.json` in the data folder (overrides by nuclide name, extra materials and nuclides; a template is written when missing; unreadable files fall back to the built-in table). `Radionuclide`: `AirKermaRateConstant` (µGy·m²/(MBq·h), from Γ at 8.76 mGy/R), `DecayFactor`, `ActivityAt`, `AirKermaRate(MBq, m)`, `Transmission(material, mm)`, `Thickness(material, B)`, `LeadEquivalent(B)`, `LeadEquivalentOf(material, mm)`, `HasData`, `DataSource` (citation, marked "user-entered" for file values). Lead without an Archer fit uses the lead layers (log-linear between HVL, QVL, TVL, CVL, MVL). Materials without data return null rather than a guess.

### 9.3 Floorplan

* `Models/Floorplan.cs`: `FloorplanModel` (walls, zones, items, `Sources`, grid settings, imported drawing; `ToJson` / `FromJson` — older JSON with a single `"Source"` is read into the list through `LegacySource`, which is never written), `FloorplanWall` (end points, kind Wall/Door/Window, barrier spec, `SourceIds` = sources singled out, null = all, label offset and rotation), `FloorplanZone` (own file `Models/FloorplanZone.cs`: a rectangle, or any polygon once `Outline` is set — corners as fractions of the X/Y/Width/Height box, so moving, resizing and Set Scale need no special case, null = the rectangle older designs saved; `Corners`, `SetCorners`, `MakeRectangle`, `Contains`, `FloorArea`, `LabelPoint`; occupancy, controlled/uncontrolled → design goal; `Polygon2D` helpers beside it, D292), `FloorplanSource` (`Id`, `Kind` from `FloorplanSourceKinds` — X-ray tube, CT isocentre, NM source location — position, label, own workload, `LinkedItemId`), `SourceContribution`, `FloorplanChangeTracker` (one `Changed` event for any edit, sources included), `WallKinds`, `Geometry2D`.
  * Sources per barrier: `IncludedSources(wall)`, `NearestSource(wall)`, `DistanceFor(wall)` (nearest included source) and `DistanceFor(wall, source)`, `AdjacentZoneFor(wall)` (beyond the nearest included source).
  * Workload shares: `ContributionsFor(wall, N, W)` — with one source, the design's workload; with several, a source with its own patients per week uses it (and its own W when set), and the rest share the design's N equally (counted over all sources, so singling one out keeps its share). `CombinedSourcesFor` returns null when the barrier is calculated from its own distance (no wall, fewer than two sources, nothing to share); the editor and the report both call it.
  * `RemoveSource` (also drops it from walls' `SourceIds`), `SourceLabel` ("Source n" when unlabelled), `LinkSource(item)` / `LinkedSourceFor(item)` / `SyncLinkedSources()` (source locations follow their symbol's centre and go when it is deleted), `Rescale(factor)` (Set Scale: imported drawing width, wall ends, zones, source and item positions; item sizes unchanged).
* `Models/FloorplanItems.cs`: `FloorplanItem` (symbols, text boxes, images; rotation, mirroring, local/world transforms, hit testing, `FitText`) and the `FloorplanSymbols` catalogue, grouped Architecture, X-ray (table, tube, bucky), CT (gantry, couch), Fluoroscopy (R&F table, mobile/mini/fixed C-arm, rolling and ceiling shields), Nuclear medicine (SPECT camera, PET/CT gantry, imaging table, uptake chair, dose calibrator, L-block, fume hood/hot cell, shielded waste, source safe), Furniture & IT, People, Annotation. `Symbol.SourceKind` marks symbols that offer "Use as source location".
* `Controls/FloorplanCanvas.cs`: a CAD-style control. Styled properties `Model`, `Tool` (`FloorplanTool`: Select, Wall, Door, Window, Zone, ZoneFill, Source, Pan, Insert, SetScale), `SelectedItem`, `IsReadOnly`, `SnapToGrid`, `ShowDistances`, `ShowGrid`, `InsertKind`, `NewSourceKind`, `MeasuredLength` (Set Scale: the distance between the two clicked points, two-way), `Underlay`, `CursorText`, zoom (`Scale` pixels per metre, `ZoomPercent`, `ZoomBy`, `ZoomToFit`). The Source tool adds a source per click (clicking an existing one picks it up); dragging a linked source carries its symbol. Distance lines run from the selected source, or else from each wall's nearest included source. Its pointer and keyboard input is in `FloorplanCanvas.Input.cs`; areas of any shape in `FloorplanCanvas.Zones.cs` (D292: the Zone tool drags a rectangle or clicks corner by corner — first corner, double-click or Enter finishes, Backspace steps back, Esc drops the corners; a selected area shows corner handles and a "+" on each edge, a rectangle's corners still resize it unless Alt is held, a corner dropped on a neighbour or into line is removed; the ZoneFill tool calls `Models/FloorplanZoneFill.Trace`, which flood-fills a 5 cm raster up to the barriers, traces and simplifies the edge and snaps corners to wall ends and crossings, refusing a space that leaks off the plan), drawn by `FloorplanRenderer.Zones.cs`. The files beside it: `FloorplanPalette.cs` (`FloorplanView`, the world ↔ screen mapping, and `FloorplanPalette`, `Screen` and `Print`) and `FloorplanRenderer.cs` (shared by the canvas and PNG export: walls with mitred joins via `WallOutline`, zones, distances, labels).
* `Controls/FloorplanItemRenderer.cs`: draws symbols, text and images and their selection handles.

### 9.4 Editor, page and report

* `ShieldingViewModel` (Shielding page): site → unit → design lists, design summary, `NewDesign`, `ViewDesign`, `EditDesign`, `DeleteDesign`, `GenerateReport`. The summary's **Verifications** list (`VerificationList` of `VerificationListRow`: date, method, status, result dot) under the selected design: `NewVerification` (needs barriers; opens the start verification dialog, `ShieldingVerificationStartViewModel`, for date and surveyor, then the editor on Start — nothing is saved until the editor saves), `OpenVerification` (also double-click), `DeleteVerification` (not when signed); the list refreshes when the editor closes after a save. The design-goals panel binds `DesignGoals` (`DesignGoalSummary.For(method)` in `Data/ShieldingOptions.cs`): NCRP 147 mGy/wk for radiographic, CT and no selection; AAPM TG-108 mSv/wk for NM; no values for outside designs.
* `ShieldingDesignEditorViewModel` (partial class in seven files: `.cs`, `.State.cs`, `.CalculationMethod.cs`, `.Tools.cs`, `.Exports.cs`, `.FloorplanSync.cs`, `.Page.cs`; children `MethodInputs`, `Workload` (`RadiographicWorkloadViewModel`: the radiographic workload — `WorkloadDistribution`, `PatientsPerWeekText`, `WorkloadPerPatientText`, `BeamKvpChoice` → `BeamKvp`, `TubeOutputText` with `TubeOutputHint`, `TotalWorkloadDisplay`, `TransmissionSourceHint`; `ShowStored`, `FillFromSource`; raises `Changed` so the editor recalculates) and `DrawingImport`; shown as a page of the Shielding page with Back To Designs and a leave prompt (`IPageLeaveGuard`), mode `ShieldingEditorMode` Create/Edit/View): design fields, `Barriers` (`BarrierRowViewModel` rows recalculated whenever an input changes; rows generated from floorplan walls stay linked to them and combine their included sources), floorplan tools and selection (`SetTool`, `CancelTool` — Escape anywhere in the editor view returns Insert, the drawing tools, Pan and Set Scale to Select, after the canvas's own handling —, `InsertSymbol`, `InsertImage`, rotate, mirror, duplicate, arrange, wall-label commands), `ExportFloorplanPng`, `GenerateReport`, `Save`.
  * Sources: `NewSourceKind` (from the calculation method), `SourceKindNames` / `SelectedSourceKindName`, the barrier's Sources checklist (`SelectedWallSourceChoices` of `SourceChoice`, `ShowWallSourceChoices` when there are two or more sources, at least one stays ticked, all ticked = null), `HasSeveralSources` (one source still fills in the Design tab's workload). `UseAsSourceLocation`, `UnlinkSource`, `CanUseAsSourceLocation`, `IsSourceLocation`, `SelectedSourceLinkDisplay`; linked sources are synced on every floorplan change.
  * CT: `IsCtMethod` / `IsRadiographicMethod` switch the Design tab between the CT workload (on `MethodInputs`, a `ShieldingMethodInputsViewModel` child view model: `HeadProceduresText`, `BodyProceduresText`, `HeadDlpText`, `BodyDlpText`, `CtKvpChoice` → `CtKvp`, `CtContrastPercentText`, `CtWeeklyKermaDisplay`) and the radiographic one (on `Workload`); switching to CT pre-fills Table 5.2 DLPs, 40 % and 120 kVp where empty. Rows get `IsCtMethod` (`ShowPreshielding`, `ShowSecondaryKerma`, `UsesUseFactor`); `CalculateCt` builds `CtBarrierInputs` with `Floorplan.CtSharesFor`. Save validates the CT numbers.
  * Nuclear medicine: `IsNmMethod`, `MethodInputs.NmHourlyCheck`, `DesignGoalHeader` (mSv/wk), the source panel's NM fields (`NuclideOptions`, `SelectedSourceActivityMciDisplay`, `SelectedSourceBodyTransmissionText` / `…Hint`), `DefaultNuclide` (F-18 for PET, else Tc-99m) filled into new locations; `CalculateNm`.
  * Outside designs: `IsOutsideMethod`, outside designer fields (`MethodInputs.OutsideDesigner`, `OutsideCompany`, `OutsideReportReference`), `MethodColumnHeader` / `RequiredColumnHeader`; rows' `IsOutsideMethod`, `SpecifiedThickness`, `RequiredByDesigner` (typed into the Required column), `ShowCalculatedRequired`. Rows share `HidesRadiographicInputs` / `MethodCellText` across CT, NM and outside.
  * `SymbolGroups` (static): the Symbols menu built from the catalogue (`SymbolMenuGroup` / `SymbolMenuItem` with the Lucide icon), Annotation excluded.
  * Imported drawing (`DrawingImport`, a `DrawingImportViewModel` child view model; `ImportFloorplanImage` stays on the editor): `ImportFloorplanPdf` (→ `LoadPdfDrawingAsync(bytes)`, page 1, then the Set Scale tool), `NextPdfPage` / `PreviousPdfPage`, `HasPdfPages`, `PdfPageDisplay`; the PDF is kept only while the editor is open, and the chosen page is saved as the PNG underlay.
  * Set Scale (also on `DrawingImport`): `MeasuredScaleLength` (from the canvas), `ScaleRealDistanceText` (read by `LengthParser`: m, cm, mm, ft, in, 12' 6"), `ScalePreviewDisplay`, `ApplyScale` (→ `Floorplan.Rescale`), `CancelScale`; leaving the tool clears the measurement.
* `Services/DocumentReaders.cs` › `PdfDrawingImporter`: `PageCount(bytes)`, `RenderPage(bytes, index)` at 200 dpi, capped at 6000 px on the long side (`ScaleFor`). `ImageService.PickPdfAsync` returns the picked PDF's bytes. `Services/LengthParser.cs`: `ParseMetres`.
* `ShieldingReportService`: `CreateData(site, unit, design)` (renders the floorplan on the UI thread) and `GeneratePdf` (US Letter landscape): info panels, barrier requirements, floorplan, zones, calculation details (per-source kerma when sources are combined), method. Barrier results use the same `CombinedSourcesFor` inputs as the editor. NM designs get a TG-108 panel, a source-locations table, TG-108 method lines and P in mSv/wk; outside designs an outside-design panel, Specified and Required (designer) columns and their own method lines. CT designs get a CT workload panel, CT method lines and "CT scatter (DLP)" in place of U and preshielding; `CalculateBarrier` (internal) exposes one barrier's result for tests.

### 9.5 Shielding verification (`Models/Shielding/`, `Services/ShieldingVerificationCalculator.cs`; architecture.md D24)

Phase 5 of the shielding verification plan: model, storage and calculation; Phase 6 the inventory and planner; Phase 7 the editor; Phase 8 the barrier sections, voids and photos (below).

* `ShieldingVerification`: design, unit, date, surveyor, `Method` (`VerificationMethods`: Check source / X-ray beam), `Status` (`VerificationStatuses`: Draft → Complete → Signed), `Result` / `ResultReason`, check-source snapshot (instrument id, name, nuclide, activity + `ActivityUnits`, reference date and optional reference time; `SourceActivityMBq`), optional `SurveyTime`; `SurveyMoment` and `SourceReferenceMoment` are date + time (the date alone when no time; `ReferenceTimes.Combine`), meter snapshot (id, name, serial, calibration due, maximum reading), `ReadingUnit` (`ReadingUnits`: µSv/h, µGy/h, mR/h, µR/h, cpm and the integrated µSv, µGy, mR, µR; conversions through air kerma at 8.76 mGy/R), `DetectionMode` (`DetectionModes`), background, reference tolerance (20 %, 0 = off), pass fraction (0.9), x-ray kVp, mAs and filtration, version and signature, transient `AmendmentReason`; `Barriers`, `Points`, `PointsFor(barrier)`.
* `ShieldingVerificationBarrier`: one design barrier, keyed by `BarrierKey` = the barrier's `WallId`, else its name (design barrier IDs change on every design save). `From(barrier)` snapshots name, material, specified shielding (`SpecifiedThickness`, else the existing `Thickness`) and the required lead equivalent (or the required thickness for lead).
* `ShieldingVerificationPoint`: label, floorplan position, source-to-barrier and barrier-to-detector distances (`ShieldedDistance` = their sum), optional `OpenDistance`, open and shielded readings, point background, count time, notes; stored results: `Transmission`, `InferredLeadEquivalent`, `SpecifiedLeadEquivalent`, `BelowDetection`, `MeetsRequired`, `Result`, `ResultReason`, `InferredDisplay` ("≥ X mm Pb" when below detection).
* `VerificationResults`: Pass, Fail, Inconclusive, Incomplete, Not tested; `Rank` / `Worst` (Fail is worst).
* `ShieldingVerificationManager` (static): `CreateTables` (called from `ShieldingManager.CreateTables`), `GetForDesign`, `GetForUnit`, `Get` (with barriers and points), `BarriersFromDesign(design)` (one per key), `Save` (validates; replaces barriers and points; signed → needs `AmendmentReason`, bumps `Version`, keeps the signature; an unsigned save never stores a signature), `Sign` (Complete only), `Delete` (not when signed), `DeleteForDesign` / `DeleteForUnit` (inside the caller's transaction). Every write calls `EnsureCanEdit` and is audited as `ShieldingVerification` (Created, Changed fields, Signed, Amended Version + Reason, Deleted).
* `ShieldingVerificationCalculator` (pure):
  * `VerificationEnergy`: `ForNuclide` (radionuclide data curves) or `ForKvp` (NCRP 147 Table A.1 at the nearest tabulated kVp, with a note); `Transmission`, `Thickness`, `LeadThickness(B)`, `LeadEquivalentOf(material, mm)`, `Label` (quoted with every lead equivalent). `EnergyFor(verification, out problem)`.
  * `EvaluatePoint` → `PointEvaluation`: net readings (point background, else the verification's); open reading corrected by (d_open/d_shielded)² when taken elsewhere; B = net shielded / net open; inferred Pb-eq at the check energy; specified Pb-eq of the specified material at the same energy (`ThicknessParser`); Pass when inferred ≥ pass fraction × specified, else Fail. Below detection — count mode with a count time: Currie L_D = 2.71 + 4.65√B (`CurrieDetectionLimit`); otherwise a net shielded reading ≤ 0, bounded by the background — gives a lower bound: Pass or Inconclusive. Missing readings, distances, specification or data → Incomplete with the reason. Warnings: a reading over the meter maximum; an open reading outside the tolerance of `ExpectedOpenReading` (Γ·A(t)/d² from `DecayCorrectedActivityMBq` in rate units, or tube output × mAs/60/d² for x-ray in integrated units; none for counts). `Apply` copies it onto the point.
  * `Evaluate(verification, design)`: every point; each barrier takes its worst point (none → Not tested); the verification takes its worst barrier, and any untested barrier makes it Incomplete rather than Pass.
* Phase 6: `ShieldingVerification.UseCheckSource(instrument)` / `UseMeter(instrument)` copy the inventory snapshot (the meter maximum only when its unit matches the verification's); `UsedInstruments` → `ShieldingVerificationManager.Save` refuses a Complete verification whose meter or (check-source method) check source had expired by the verification date (`InstrumentManager.CalibrationProblem`); drafts may.
* Phase 7 UI — `ShieldingVerificationEditorViewModel` (dialog from the Shielding page; its own `Dialog` manager for the check-source and sign dialogs, with `InstrumentEditorView` and `SignTestView` registered):
  * Setup: `Date` (`CalendarDatePicker`), `Surveyor`, `Method`; `CheckSources` / `SelectedCheckSource` → `UseCheckSource` (`CheckSourceText` with the activity decay-corrected to the survey date), `AddCheckSource` / `EditCheckSource` (`InstrumentEditorViewModel.ForCheckSource`; `CheckSourceSaved` reloads and selects it); `Meters` / `SelectedMeter` → `UseMeter`, a meter expired at the survey date is refused at selection; `InstrumentWarning` when the date puts the meter or check source out of calibration (Complete is refused by the manager); `ReadingUnit` (`ReadingUnitOptions`: rates and cpm for a check source, integrated units for x-ray; the method switches it), `DetectionMode` (follows the unit), `BackgroundText`, `TolerancePercentText`, `PassPercentText`, x-ray `XrayKvpText`, `XrayMasText`, `XrayFiltration` with `TubeOutputDisplay`; `Notes`.
  * Planner (check-source method; `ShowPlanner`): `PlannerSourceDistanceText`, `PlannerDetectorDistanceText`, `PlannerCountTimeText`, `PlannerDetectionLimitText`, `PlannerCountsPerUnitText` → `PlannerRows` (`PlannerRow.From`: expected open/shielded, detection limit, detectable, minimum activity or counting time, maximum activity, the inventory sources `StrongEnough`) and each barrier's one-line `PlanText`. Nothing is stored.
  * Measurements: read-only `FloorplanCanvas` with `Markers` (one `FloorplanMarker` per placed point, coloured by result), `SelectedMarkerTag` ↔ `SelectedPoint`, `PickCommand`; `IsPlacingPoints` (Place Points) adds a point where a wall is clicked (`AddPointTo`, the planner's distances as defaults), otherwise a click selects the wall's barrier; `AddPoint` (floors, ceilings: no position), `RemovePoint`. `Barriers` (`VerificationBarrierViewModel`: `IsOnFloorplan` when its key is a floorplan wall id, `SpecificationText`, `Result`, `ResultBrush`) and the selected barrier's `Points` (`VerificationPointViewModel`: text fields for label, distances, readings, point background, count time, notes; live `ExpectedOpenText` — shown from the distances before any reading —, `TransmissionText`, `InferredText`, `Result`, `ResultReason`, `WarningsText`). Every edit runs `Recalculate` (`ShieldingVerificationCalculator.Evaluate` + `EvaluatePoint`) and redraws the markers. A draft picks up barriers added to the design since; a completed one keeps its own.
  * Results: `OverallResult`, `OverallReason`, `EnergyText`, per-barrier results with reasons.
  * `Save(status)` (Save Draft, Complete; Ctrl+S saves a draft): unreadable numbers and a pass percentage outside 0–100 are refused before saving; manager errors (expired instruments) are shown and the status is restored; completing reports how many failed barriers went to Follow-ups. `Sign` (`SignTestViewModel` general constructor → `ShieldingVerificationManager.Sign`; needs a saved Complete with no unsaved changes), `Signed`, `Amend` / `SaveAmendment` (needs `AmendmentReason`) / `CancelAmendment`; `IsEditable` = Admin or Physicist and (unsigned or amending). `Close` asks before discarding unsaved changes.
* `Controls/FloorplanMarkers.cs`: `FloorplanMarker` (world X/Y, label, `FloorplanMarkerState` Pending/Pass/Fail/Warning, `Tag`), `FloorplanPick` (world point + wall), `FloorplanMarkerRenderer` (`Render`, `HitTest`, `BrushFor`: grey, green, red, amber). `FloorplanCanvas` draws them over the floorplan (`Markers`, `SelectedMarkerTag`); on a read-only canvas a click picks a marker, else runs `PickCommand` with the point and the wall under it (`WallAt`, symbols ignored); `WorldToScreen` for tests.
* `SignTestViewModel(dialog, title, summary, defaultSigner, sign)`: the sign dialog for any record (test sessions use the original constructor).
* Phase 8 — barrier sections, voids and photos (architecture.md D27):
  * Model (`Models/Shielding/ShieldingVerificationSections.cs`): `InspectionStages`, `InspectionItemResults` (Pass, Fail, N/A), `InspectionItems` (six coded items with names and hints), `VoidTestMethods`, `VoidTestCoverages`, `VoidTestResults`, `PhotoOwnerKinds` (Verification, Point, Inspection, Void); `ShieldingInspectionItem` (barrier key, item code, result, notes; `HasContent`), `ShieldingVoid` (`VoidKey`, barrier key, label, X/Y, height above floor, description, reading, approximate size, notes; `DisplayName(i)` → "V1"), `ShieldingVerificationPhoto` (owner kind, barrier key, owner key = point key / item code / void key, portable `FilePath`, caption, order, added date). `ShieldingVerification.InspectionItems`, `Voids`, `Photos`, `InspectionFor`, `VoidsFor`, `PhotosFor`. Barriers gain `ThicknessResult`, `InspectionStage`, `InspectionHeight` / `InspectionFullHeight` (`UseDefaultInspectionHeight`, `InspectionHeightText`; 2.1 m, full height for NM), `InspectionResult`, `VoidTestResult` (as entered), `VoidTestMethod`, `VoidTestCoverage`, `VoidBaseline`, `VoidThresholdFactor`, `VoidThreshold`; points gain `PointKey`.
  * Storage: `CreateTables` adds the barrier columns (`BarrierSectionColumns`), `PointKey` and the tables `ShieldingInspectionItems`, `ShieldingVoids`, `ShieldingVerificationPhotos`, and removes week-old staging folders. `Save` validates the new values, replaces the children (inspection items only with content), audits `Voids`, `Photos`, `FailedInspectionItems` and `BarrierResults`, then moves staged photos into place and (unsigned only) deletes unreferenced files. `BarriersFromDesign(design, nuclearMedicine)` sets the default height. `Delete` removes the photo folder; `DeleteForDesign` / `DeleteForUnit` return the deleted IDs so the caller removes the folders after committing.
  * `Services/ShieldingVerificationSections.cs` (pure): `EvaluateInspection`, `MedianShieldedReading`, `ExpectedShieldedForSpecification` (expected open × transmission of the specification at the check energy), `EvaluateVoidTest` → `VoidTestEvaluation` (result, reason, baseline, threshold = lower of factor × baseline and expected-for-specification × 1.1 + background, basis, suggested points), `Combine` (worst of tested sections). `ShieldingVerificationCalculator.Evaluate` stores the section results on each barrier.
  * `Services/VerificationPhotoStore.cs`: `Root`, `FolderFor(id)`, `StagingFolder(session)`, `Import(file, id, session)` (JPEG, PNG, BMP, GIF, WebP; unique names), `MoveIntoPlace`, `RemoveUnreferenced`, `DeleteFolder(s)`, `DeleteStaging`, `CleanStaleStaging` (both keep the staged files a stored photo still refers to: `ShieldingVerificationManager.StagedPhotoFiles()`). `MoveIntoPlace` counts the photos it could not move; `ShieldingVerificationManager.Save` returns that count, the editor reports it, and the next save tries again.
  * View models (`ViewModels/ShieldingVerificationSections.cs`): `VerificationSectionContext` (current verification, staging session, change callback, read-only, photos imported since the last save), `PhotoListViewModel` / `PhotoItemViewModel` (thumbnails decoded at 192 px, captions, Add Photos, Remove, Open), `BarrierInspectionViewModel` / `InspectionItemViewModel`, `BarrierVoidTestViewModel` (choices, baseline placeholder from the points, threshold text and basis, `Suggestions` with Record as Void, `AddVoid`, `RemoveVoid`) / `VoidViewModel`. `VerificationBarrierViewModel` owns `Inspection` and `VoidTest` (and its notes now mark the editor changed); `VerificationPointViewModel.Photos`.
  * Editor: `IsPlacingVoids` (Place Voids; exclusive with Place Points) and `AddVoid` / `RemoveVoid`; void ✕ markers (`FloorplanMarkerState.Void`) select their void; `BarrierTabIndex` (Thickness, Inspection, Void Test, Notes); `VerificationPhotos` on the Setup tab; removing a point removes its photos; `DiscardUnsavedPhotos` on Close deletes photos added since the last save and the staging folder. Unreadable inspection heights, void numbers and a threshold factor ≤ 1 block saving.
* `Services/SurveyPlanner.cs` (pure, guidance only; architecture.md D25): `Plan(barrier, PlannerSource, PlannerSettings)` → `BarrierPlan` at the check source's nuclide: expected open reading Γ·A(t)/d² (d = source→barrier + barrier→detector, 0.3 m + 0.3 m by default), transmission and lead equivalent of the specification, expected shielded reading, detection limit (`PlannerSettings.DetectionLimit`, else Currie L_D in count mode with a counting time, else the background in rate mode), `Detectable`, `MinimumActivityMBq`, `MinimumCountTimeSeconds` (count mode; solves S·t = 2.71 + 4.65√(B·t)), `MaximumActivityMBq` and `OverMaximum` against the meter maximum, `Problem` and `Warnings`. Counts need `CountsPerMicroSievertPerHour`. `PlanAll`, `StrongEnough(barrier, candidates, settings)` (suitable sources, weakest first), `FromInventory`, `PlannerSource.From(instrument | verification)`, `PlannerSettings.From(verification, …)`.

---

* Verification PDF: `ShieldingVerificationReportService.CreateData` prepares the selected saved verification, current design floorplan with point/void markers, photo bytes and practice letterhead on the UI thread. `GeneratePdf` / `Generate` use QuestPDF on the pool, showing stored results without recalculation, signature/version, thickness, inspection, voids and photo captions. Missing assets are identified in the PDF. `ShieldingViewModel.GenerateVerificationReportCommand` reloads the record, checks its design/unit association and saves through `ExportService`; `ShieldingView` exposes **Verification PDF** beside the verification list. Tests: `Services/ShieldingVerificationReportTests.cs`.

* Local report previews: **View Report** in the design header and verification toolbar uses the same report services as PDF export, then opens `DocumentViewerViewModel` with paging, zoom and Open in app. `ViewDesignReportCommand` and `ViewVerificationReportCommand` reload the selected saved record and validate its association. Each preview owns a unique temporary PDF; the viewer deletes it after releasing its renderer, including when closed during loading. Existing save and editor commands remain separate. Tests: `ViewModels/ShieldingReportPreviewTests.cs`.

## 10. Shared services

| Service | Purpose and main members |
|---|---|
| `ExportService` | `UnitLabel(unit)`, `DefaultFileName(site, unit, kind, revision, ext)`, `SaveAsync(anchor, title, name, type, produce)` (save dialog; content produced before the file is opened), `RenderFloorplanPng`, `ToPng`, `PngFile`, `PdfFile`, `CsvFile`, `IcsFile`. |
| `ImageService` | `TryLoad(storedPath)` (never throws), `PickImageAsync(anchor, title)`, `SavePng(bitmap, folder, name)` → portable path. |
| `LauncherService` | `OpenFileAsync`, `OpenFolderAsync`, `OpenUrlAsync`, `TryMakeWebUri`. |
| `VideoEngine` | `TryGet()` → the shared `LibVLC` instance or null (starts once from the native folder the VideoLAN packages copy, logs a failure once); `Enabled`. Used by `VideoPlayerViewModel` (frames into a `WriteableBitmap`), D286. |
| `CbtViewStore` | Per-account CBT page choices in local `AppSettings`: `LoadCards` / `SaveCards` (Page or Cards; the old value `shelves` reads as Cards), `LoadDescriptions` / `SaveDescriptions` (the Cards view's description line), `LoadPanel` / `SavePanel` (the side panel, open by default), `LoadRecent` / `SaveRecent` (six "Library:section id" pages). Never throws; nothing is kept when no one is signed in. |
| `TypstRenderer` | `Render(source, files)` → `TypstResult` (PNG pages at 144 ppi, or `TypstError`s with the user's line numbers): a CBT text in Typst on an A4-wide page whose height follows the text, through `TypstInterop` (D288); Typst's own fonts, no packages, attached files by name; one engine made on first use (a native load failure becomes an error message, logged once); the last 24 results cached; one compile at a time. |
| `DocumentReaders` | `DocumentTypes.KindOf(path)` (Pdf, Word, Image, Text, Unsupported), `PdfRenderer` (PDFium page rendering on white), `DocxReader.Read` (paragraphs, headings, lists, tables, images) → `DocxDocument`. Used by `DocumentViewerViewModel`. |
| `ContentImageStore` | One per Assets subfolder (`TestSuites/images` for walkthrough step pictures, `ReportTemplates/images` for template pictures). `AddAsync(sourceBytes, ct)` (decodes, scales to at most 1600 px on the long side, writes `<hash>.png`; sources up to 20 MB), `AddStoredAsync(pngBytes, ct)` (an already stored-format PNG, used by imports), `Resolve(storedPath)` (null for an empty, rooted or `..` path), `Exists`, `ReadBytes`, `Sweep(referenced, olderThan)`. A file is named by content, never overwritten or edited, and nothing throws for a missing folder or file. `SuiteImageSweep.SweepImages` (`SuiteManager.cs`, run from `App.axaml.cs` after start-up) sweeps only the step pictures (unreferenced and older than 30 days); template pictures are not swept. |
| `PdfText` | `PageTexts(pdf)`: the text of each page of a PDF (PDFium through Docnet), for the golden report test and `PageMap` (§8.22). |
| `ChartStyle` | Shared LiveCharts look: colours read from the theme tokens (`Primary`, `Secondary`, `Limit`, `Palette`, `Background`, `Token(key, fallback)`, `Blend`), `Axis(labels, labeler)`, `Line`, `LimitLine`, `Columns`, `Rows`, `AddLimits(series, key, min, max, count)`, `ShortName`; and `ChartKey` (legend entries). |
| `ColorParser` | Hex / rgb() / hsl() / named colours for the colour picker. |
| `UiScaleService` / `DisplaySettings` | Fits the UI to the screen (one uniform scale against a reference size), user multiplier or fixed scale, full screen; `display-settings.json`; `OLYMPUS_UI_SCALE` override. |
| `ThemeService` | JSON colour themes (`Themes/*.json`: Dark, Light, Aurora, Nord and Synthwave in dark and light) plus System (`Apply`, `Normalize`, `ToVariant`). |
| `UiStyleService` | The Style (Settings › Appearance › Style): the list of `StyleRecipe`s (`Services/UiStyles/`: `Modern`, `Glass`, `DeepGlass`, `Crystal`, `Skeuomorphic`, `HighContrast`, `Flat`, `Classic`, `Soft`, `Bold`), `Apply`, `Normalize`, `Refresh`, and the material tokens made from the theme's colours (`Install`, `Resolve`, `AddMaterials`), kept readable by `Legibility.Guard`; architecture D121. |
| `UiDensityService` | The Density (Settings › Appearance › Density): Comfortable or Compact, an overlay of the size tokens in `CompactTokens` (`Apply`, `Normalize`). |
| `DemoDataService` | `Add(today, seed)` adds the demonstration fleet (`DemoDataService.Fleet.cs`): five facilities (created when missing, with a photo; `MainSite` Cedar Ridge Regional Medical Center, `SecondSite` Summit Outpatient Imaging) and about 206 `DEMO-` units of every modality, each with a photo (embedded `DemoData/photos/*.jpg`, copied to Assets/Units/Demo) and a reference model (an existing make and model is reused and only its blank capability fields filled, recorded in AppSettings `DemoDataFilledReferenceFields`; missing ones are created, marked). Each unit gets one to three years of tests on its resolved suite (per-unit random stream from the serial): on a practice suite from a demonstration reading case (`DemoDataService.Practice.cs`, embedded `DemoData/demo-readings.json`: cleanest case first, readings moved ~0.6 %, choices and checklists answered, tests the case lacks or fails marked Not performed, ~10 % made to fail, ~6 % of latest tests left in progress), otherwise from each test's `sample` settings. Then (`DemoDataService.Records.cs`, `.Shielding.cs`; `DemoDataExtras` counts them) test instruments recorded on each test with the calibration valid on its date, signatures (every third unit's latest test left unsigned), resolved follow-ups and up to two retests, overdue (XR-103, PX-903) and due-soon (US-601) units and NM-801's 6-month interval, ACR QC checklists with ~6 weeks of records, six dosimetry reports, site contacts, calendar tasks for the signed-in account, and calculated shielding designs for XR-101 (radiographic), CT-401 (CT) and NM-801 (TG-108) with a signed verification of room 101 (west wall fails, follow-up opened) and a CT draft. A second random stream (seed + 1) keeps the history and image series unchanged. `Remove()` deletes exactly those (units by serial prefix; follow-ups and QC of those units explicitly, since `DeleteUnit` doesn't; other records by the "[Demonstration data]" marker or `DEMO-` MRNs), blanks the filled fields, deletes the facilities at their demonstration address once empty and the unused photos; `IsInstalled()`. `FullFleet` (off in the test run) limits it to the original 17 units. |
| `TestReportService` / `ShieldingReportService` | PDF reports (see §8.8, §9.4). `Services/Reporting/` (`ReportRenderer`, `ReportContextBuilder`, `ReportTokens`, `PageMap`, `Blocks/`) is the block renderer behind `TestReportService` (§8.8). |
| `LogService` | Daily log files in the data folder's `Logs` folder (`olympus-yyyy-MM-dd.log`, `DaysToKeep` = 14). `Start()` (desktop app only) copies everything written to the console into the log; `Info` / `Warn` / `Error(message, exception)` write to the log file only, not the console; `Time(name)` (use in a `using`) logs `name: N ms` (start-up steps, each opened page); `Prune`, `Files`. |
| `StartupTasks` | `RecoverFiles()`: synchronous before the sign-in window, the interrupted image saves first, then the simulation staging sweep. `RunDeferred(now)`: the work whose cost grows with the database, run on the thread pool after the window is shown (integrity check, scheduled backup, asset backup); `IntegrityProblem` holds SQLite's first finding, shown on Admin › Backups. `RunOnExit(now)`: on closing, the exit backup and then the asset backup (a system task, so it also runs under a client account). |
| `PhotoLoader` | A stored photo decoded to a limited width in the background, with a cache of recent bitmaps keyed by path, file time and size (`TryGetCached` reads it without decoding). |
| `CrashHandler` | Installed at start-up in the desktop app: logs unhandled errors (UI thread, background tasks, the process), saves the open test as a draft (the testing dialog registers itself with `RegisterDraftSaver`; a completed test is never turned back into a draft) and shows a message instead of closing. More than five UI errors in ten seconds lets the app close. |
| `Services/Sync/` (multi-user sync, app side; 3b) | `AppSync` (the one `SyncScheduler`: `RunStarted`, `RunFinished`; `StatusChanged` after a set-up or conflict change), `AppSyncSetup` (the signed-in account's `SyncContext`, `IsSetUpFor`, `ScheduledContextFor`; test seams `HttpForTests`, `DeviceForTests`), `SyncSettings` (address, device name in `SyncState`), `DeviceTokenStore` (a token per account), `SyncJoining` (founding upload, join), `SyncSignIn` (online sign-in), `SyncConflictList` (a non-administrator's own conflicts by `SyncConflicts.Account`, an administrator's all; `Dismiss`, `Summary`), `SyncConflictActions` (Use This Version, Rename), `SyncRecordInfo` (a record's Uid, who last changed it), `SyncFiles` (Stage 4: upload before push, staged hash-checked and resumable download after pull, `DownloadSeriesAsync`, `SeriesState`, `RemoveOrphans`; D200–D202), `SeriesDownload` (the viewer's download-on-open, *Not available offline*; D201). The engine (`SyncEngine`, `SyncApplier`, `SyncPacker`, `SyncTranslator`) reads only its `SyncContext` (D154); the packer sends only the run's account's outbox rows and unnamed ones (`SyncOutbox.Account`, stamped from `SyncSession`, which `UserAuthentication` sets at sign-in and sign-out; D192). Screens: Multi-user Sync (`MultiUserSyncViewModel` with `SyncConflictsViewModel`, in Admin and in every other account's Settings), the sidebar indicator (`SyncStatusViewModel`, `SyncStatusFlyoutView`), the editors' reload banner (`RecordChangedBannerViewModel`, `Controls/RecordChangedBanner`). D189–D192, D200–D203. A client account pushes an update as only the allow-list columns of its rule (`SyncPacker.ClientRow`, D305). |
| `BackupService` / `BackupSettings` | Copies of the database in the data folder's `Backups` folder (SQLite online backup). `RunScheduledBackup` when the last automatic backup is older than `IntervalHours` (run after the window is shown by `StartupTasks.RunDeferred`, which also runs the integrity check and the asset backup); `Serialised(action)` makes backups, restore and the integrity check take turns; `RunExitBackup` on exit when the database changed since (the later write time of the database file and its `-wal` file, `LastDatabaseWrite`: a commit stays in the write-ahead log until a checkpoint); `Prune` keeps the newest `KeepCount` automatic backups (manual ones are never pruned). `Validate(path)` (integrity check + core tables) and `Restore(path)` (safety copy of the current database first, schema upgrade after, raises `DatabaseRestored`, which signs everyone out). Each backup also writes `<backup> assets.zip` beside it with `IncludedAssetFolders` (shielding verification photos, staging excluded; `WriteAssets`, `AssetsPathFor`, `BackupInfo.HasAssets`); `Prune` deletes it with its backup and `Restore` extracts it (`RestoreAssets`: included folders only, same-named files replaced, nothing deleted). Settings in `backup-settings.json`; Admin › Backups. |

---

## 11. Pages, view models and views

### 11.1 Shell

| View model | View | Notes |
|---|---|---|
| `MainViewModel` | `MainWindow` | `CurrentPage` (login or home), `CurrentUser`, `IsAdministrator`, `CanUsePhysicistApplications`, `Login`, `Logout`, `Exit`, `RefreshCurrentUser`. |
| `LoginViewModel` | `LoginView` | Two steps: sign in, then (when flagged) choose a new password (`BeginPasswordChange`, `TryCompletePasswordChange`, `CancelPasswordChange`). |
| `IPageLeaveGuard` | — | Implemented by pages that must ask before they are left with unsaved changes (the Shielding page while a design is open in its editor); `HomeViewModel` consults it before the shell changes page (sidebar, search, account menu). |
| `HomeViewModel` | `HomeView` | Sidebar and `CurrentView`; `GoTo…` commands; `CurrentPageName`, `CurrentRoute` (flat sidebar, §2.3); `CanOpenPhysicistApplications`, `CanOpenAdmin`. |
| `PageViewModel` / `ViewModelBase` | — | Base classes (`ObservableObject`). `ViewModelBase` (every page, dialog and child view model) has `Loading` (`LoadState`), `NotifyUser`, `Attempt` / `Try` / `AttemptAsync` / `TryAsync` (§14.1). |

### 11.2 Pages

| Page | View model | Main state and commands |
|---|---|---|
| Dashboard | `DashboardViewModel` (partial: `.Worklist.cs`, `.Calendar.cs`, `.Drafts.cs`; `DashboardWorklist.cs`) | Attention tiles (`AllTiles`, `ActiveFilter`), the worklist (`WorklistTitle`, `WorkAction`; Start test asks for `DashboardDestination.NewTest`; a Site documents row (`AttentionKind.DocumentExpiry`, no tile on the page) asks for `DashboardDestination.SiteDocument`, which the shell opens as the Site Workspace's Documents tab with the row selected via `SiteWorkspaceViewModel.Show(site, unit, tab, row)`), the chart carousel, `ModalityBreakdown`, the Day / Week / Month schedule, and My open drafts (`MyOpenDrafts` from `OpenDrafts.For(user)`: Draft test sessions whose `Physicist` is the account's display name, newest first, with "n / m done"; `ResumeDraftCommand` asks for `DashboardDestination.ExistingTest`; hidden when empty and for clients). |
| Boards | `Boards.BoardsViewModel` (+ `BoardViewModel`, `BoardEditorViewModel`, `TaskCards`, `WeekDayCell`) | `Tabs` / `SelectedTab` (a tab per task board, then My tasks, Unit pipeline, Archive; the last tab is remembered per sign-in), `Board` (shown by `Controls/BoardView`; `Move` = `MoveCard`), filters (`SelectedAssignee`, `FilterText`), `AddTask`, `OpenCard`, `ApproveCard`, `EditColumns`, `AddBoard`, `CloseBoard`, the week strip (`WeekDays`, `DropOnDay`, `ToggleWeekStrip`), the archive (`ArchivedTasks`, `ReopenArchivedTask`), `OpenUnit` (set by `HomeViewModel`). |
| Equipment Manager | `EquipmentManagerViewModel` | See §11.3. |
| Client Report Viewer | `ClientReportViewerViewModel` (inherits the Equipment Manager) | `IsReadOnly = true`, `VisibleSiteIds()` from `ClientAccess`, `ScopeText`, `Reload`. Tabs: Details, Test Results, Performance, Reference Comparisons, Shielding Designs, Reports. |
| Shielding | `ShieldingViewModel` | §9.4. |
| Resources | `ResourceViewModel` → `Tabs` of `ModalityResourcesViewModel`; `Library` (`ResourceLibraryViewModel`) | View switch `IsLibraryView` / `IsSimpleView` (Library is the default; the detail-pane rule). Library: `SearchText`, `Scope` (`LibraryScope`), `Categories` (tree, entries built when a node opens; a tab's reference models sit under manufacturer and product line nodes, `LibraryBranch`, opened per session in `_openNodes`), the Manufacturer, Product Line and Site filters (`ManufacturerOptions`, `SelectedManufacturer`, `ProductLineOptions`, `SelectedProductLine`, `SiteOptions`, `SelectedSite` in `ResourceLibraryViewModel.SiteFilter.cs`, `ClearFilters`; the Simple table filters through `ModalityResourcesViewModel.LibraryModelFilter`; one choice per tab in `_tabFilters`, applied by `PassesModelFilter(tab, model)` (D293); `ResourceLibraryViewModel.Filters.cs`, derivation in `Models/ProductLines.cs`), `Results` (at most 100), `Overview` (models in a section per manufacturer, product lines as `LibraryOverviewLine` headings; `ResourceLibraryViewModel.Overview.cs`), and the reading view of `Article`. Simple: one tab per `ModalityGroup.ResourceTabs` with category segments (`SelectedView`: Reference Models, Components, Documents; General shows documents only), filters (`FilterText`, `SubTypeFilter`), lists, and the detail pane while `HasSelection`. Both views read the selected tab's `Article` (`ResourceArticleViewModel`: chips, completeness, `Sections` from `BuildSections`, linked units from `ReferenceUsage`, notes, record), so the selection carries over; `SelectItem(item)` and `ResourceViewModel.Open(tab, item)` select an entry (clearing a filter that hides it). Commands: `Create`, `Edit`, `Delete`, `View`, `OpenFile`, `OpenFolder`, `OpenUrl`, `ClearSelection`, `ShowInLibrary` (buttons in `ResourceEntryActions`). Performance Averages and CT protocols: detail-pane tabs (`DetailsTabIndex`) and reading-view sections (`IsPerformanceShown`). |
| Admin | `AdminViewModel` | Accounts (`Users`, `AddUser`, `EditUser`, `ResetPassword`, `DeleteUser`), database (`Counts`, `BackupDatabase`, `BackupTo`, `OpenDataFolder`), demonstration data (`AddDemoData`, `RemoveDemoData`), Multi-user Sync (`MultiUserSync`, §10 `Services/Sync/`). |
| Settings | `SettingsViewModel` | Theme, display scale (`ApplyDisplay`, `ResetDisplay`), own profile (`SaveProfile`), password (`ChangePassword`), about (version, paths); a physicist's Multi-user Sync (`MultiUserSync`, `CanUseMultiUserSync`; D191). |
| Daily QC | `QualityControlViewModel` (+ `QcCheckEditorViewModel`) | §8.14. |
| Follow-ups | `FollowUpsViewModel` | §8.12. |
| Site Workspace | `SiteWorkspaceViewModel` (partial: `.Tabs.cs`, `.Details.cs`, `.Overview.cs`, `.SitePicker.cs`, `.UnitsFloorPlan.cs`; `SiteWorkspaceData.cs` reads, `SiteWorkspaceRows.cs` rows, `UnitSpecs.cs` the unit and reference model facts) | The Site Workspace decision: the site picker's facility cards (`IsSitePickerOpen`, `SiteCards` through `SitePickerCards`; open when no last record, or from All Sites), the "Sites and units" tree (`Nodes`, `SelectedNode`; sites, then modality group lines (`WorkspaceNode.IsGroup`, folded per site and modality, not records), then units; filters `FilterText`, `ModalityFilter`, `StatusFilter`, `ShowRetired`), Tests rows and details with Open Test (the session in the testing dialog over the Equipment Manager's Testing tab, `DashboardDestination.ExistingTest`) and View Report (client-copy PDF in the document viewer), the Unit details card with the reference model's values inline and Expand (`SpecSheetViewModel`), the record header (`HeaderBadges`, `PrimaryAction`, `MoreActions`), `Tabs` / `SelectedTab`, a list tab's `Rows` / `SelectedRow` with the pushed `Detail`, the Units tab's List / Floor Plan switch (`IsUnitsFloorPlan`, kept per account by `Services/SiteWorkspaceViewStore`; `UnitFloorGroups` of `WorkspaceUnitTile` drawn by `Controls/RoomFloorPlan`, a tile selects its row; D287), the Overview cards and the Reference Model tab. Reads only (`SiteWorkspaceData.ReadTree` / `ReadRecord`, pass counts `SessionResultCounts`); actions open the existing dialogs or go through `OpenElsewhere` (set by `HomeViewModel`, a `DashboardDestination`). `Show(siteId, unitId)` is what `SiteWorkspaceNavigator`, search and the Equipment Manager link call; the last record is remembered per sign-in. |
| Dosimetry | `DosimetryViewModel` (+ `DoseReportEditorViewModel`) | §8.15. |
| DICOM Viewer | `DicomViewerViewModel` | §8.17. Disposed when the page is left. |
| Simulation | `Simulation.SimulationViewModel` (+ `StudiesTabViewModel`, `PhantomsTabViewModel`, `SimulatedUnitsTabViewModel`, `StudyScreenViewModel`) | §8.23. The study screen's view model is disposed when the study is left; its jobs run on in the app. |
| Test Equipment | `TestEquipmentViewModel` (+ `InstrumentEditorViewModel`) | §8.10. |
| Sim Med | `SimMedViewModel` (+ `SimMed.PatientMonitorViewModel` as `Monitor`) | The instructor console: `Presets` / `ApplyPreset`, `Transitions` / `SelectedTransition`, the vitals fields with `Apply` / `Revert` (`IsDirty`, `ValidationMessage`), `CycleNibp`, `ShowMonitor`. Nothing stored. Disposed when the page is left. `SimMedView` opens `Views/PatientMonitorWindow` (unowned; full screen on another screen via `ChooseScreen`) and closes it on detach, on dispose and with the main window; the window calls `Monitor.Advance` once per animation frame and redraws its six `Controls/WaveformTrace`s. Pure parts in `Models/SimMed/` (`PatientVitals`, `PatientPresets`, `VitalsRamp`, `PatientWaveforms`, `SweepBuffer`), and the Sim Med engine `PatientPhysiology` with its catalogues (`SimDrugs`, `Comorbidities`, `Interventions`, `Complications`, `CardiacRhythms`, `AbcdeFindings`, `BuiltInScenarios`; D150, D151); the monitor steps the engine with the instructor's ramped vitals (`Monitor.Physiology`) and draws the ECG with `RhythmGenerator` (lead V1 shown when `ShowV1`); the console drives the engine: workspaces Prepare, Run, Treat, Imaging, Assess, Plan with the phase bar, ABCDE rail, score strip and Resus bay sheet (`Views/SimMed/`, `Controls/SimScoreView`, `Controls/SimTrendView`), and the order bar parsed by `SimOrderParser`; scenarios, saved drugs and comorbidities and finished runs are stored by `SimMedStore` (tables `SimMed*`, synced, owner rules in `SimMedAccess`; D152); Prepare edits, copies and deletes scenarios (`ScenarioEditor`) and the saved drugs and comorbidities (`DrugEditor`, `ComorbidityEditor`); Plan › Runs records the run (`SimRunRecorder`: events and a 1 s trend with the rhythm) and saves it with its team and trainees; a saved run opens in Plan › Review (scored by `SimRunReview`) with a PDF debrief (`SimMedDebriefService`) and a CSV; scenarios export and import as files; panels pop out into windows of their own for touchscreens (`SimMedPanelWindow`, remembered in the display settings; D153); Imaging shows the orders beside one read-only hosted viewer (`SimMedViewModel.ImagingViewer`, its one `DicomViewerView` moved into whichever `SimMedImagingView` is on screen; Open images lands there; D184); every signed-in account opens Sim Med (clients from Client applications); colours are the `PatientMonitor*` tokens (the same in every theme). |
| CBT | `CbtViewModel` (+ `CbtItemViewModel`, `CbtOutlineItem`, `CbtCrumb`, `CbtSearchResult`, `CbtRecentPage`; dialogs `CbtItemEditorViewModel`, `VideoPlayerViewModel`) | The CBT library (architecture D285, D286, D288): Page or Cards view, the Cards view's description line and side panel (`InspectedRow`, `InspectedAddendum`), and Recently viewed kept per account by `Services/CbtViewStore`; Search, Recently viewed and Browse (`Outline`) panels; drag-to-place in `CbtView.axaml.cs` (`MoveToPlace`); video files play in `VideoPlayerView` when `Services/VideoEngine.TryGet()` has LibVLC, else in the computer's player. `Library` / `SectionId` is where the page is (kept for the next visit); one `CbtLibrary.GetAll()` read builds the breadcrumb (`Crumbs`), the outline (`Outline`, `SelectedOutline` navigates) and the page's blocks (`Items`). Item commands take the clicked button (`$self`) and read its `DataContext`. Reloads itself when sync changes `CbtNodes` (`AppSyncNotifier.Changed`), so it is `IDisposable`. Markdown text blocks render through `Controls/CbtTextView` from `Models/Cbt/CbtMarkdown`, Typst ones as page images from `Services/TypstRenderer` (`CbtItemViewModel.LoadTypstAsync`); each content block carries its addenda (`CbtItemViewModel.Addenda`). Menus in flyouts bind through `#PageRoot` (a flyout is outside the page's visual tree). |
| Test Suites | `TestSuitesViewModel` (+ `Designer/*`) | §8.20. |
| Report Templates | `ReportTemplatesViewModel` (+ `Reporting/*`) | §8.22. |

Sidebar order and visibility (`Views/HomeView.axaml`): Dashboard; PHYSICS TESTING — Equipment Manager, Site Workspace, QC, Follow-ups, Test Equipment; RADIATION SAFETY — Shielding, Dosimetry; PHYSICS TOOLS — DICOM Viewer, Resources, and for administrators only Test Suites and Report Templates (all of these for Administrator and Physicist accounts); CLIENT APPLICATIONS (everyone) — Client Report Viewer. At the foot, the account button's menu: Settings (everyone), Administration (administrators only), Sign out, Exit Olympus…. End-user guides per page: [docs/user-guide/](docs/user-guide/README.md).

### 11.3 Equipment Manager in detail

`EquipmentManagerViewModel` holds:

* **Sites**: `SiteList`, `Source` (grid), `SiteFilterString`, selected-site fields (`SiteName`, `SiteAddress`, `Shortcode`, `ParentFacility`, `SiteOwner`, `SitePhoto`) and per-modality counts (`XRayRoomCount` … `NMPETCount`, `TotalUnitCount`). Commands `AddNewSite`, `EditSelectedSite`, `DeleteSelectedSite`, `LoadSource`, `ShowSiteSummary`.
* **Units**: `UnitList`, `SourceUnit` (filtered to the selected site), `UnitFilterString`, `SelectedUnit` (a `SelectedUnitDetails` record of what the Unit Details panel shows: modality, make, model, serial number, last test date, status … `Photopath`; null when no unit is selected) and `UnitPhoto`. Commands `AddNewUnit`, `EditSelectedUnit` (both open `UnitEditorViewModel`), `DeleteSelectedUnit`.
* **Unit tabs**: `SelectedUnitTabIndex` (Details 0, Test Results 1, Performance 2, Reference Comparisons 3, Reports 4, Images 5, Service Log 6; the Client Report Viewer adds Shielding Designs before Reports and has no Service Log, `ServiceLogTabIndex` -1) → `Testing.ActiveTab`; `Testing` (`UnitTestingViewModel`); `ReportsTab` (`UnitReportsViewModel`: `AddReport`, `ViewReport`, `DeleteReport`); `DesignsTab` (`UnitDesignsViewModel`: `ViewDesignReport`; the Client Report Viewer's Shielding Designs tab); `Images` (`UnitImagesViewModel`). The tabs are child view models: they hold no reference to the page, take values and delegates through their constructors, have their own `Loading` and banner, and `ReportsTab` and `DesignsTab` read when first shown for the selected unit (`EnsureLoaded`).
* **Access**: virtual `IsReadOnly`, `CanEdit`, virtual `VisibleSiteIds()`.

Shared views (`Views/Shared/`): `SitePicker` (filter box, States filter and `SiteCard` list; the cards, states, summary and card photos come from a `SitePickerCards` each page owns, with its own card builder: `EquipmentManagerViewModel.SiteCards.cs` and `ShieldingViewModel.SitePicker.cs`), `SiteBand` (the site name strip with the Site details flyout), `OpenSiteBand` (the open site's band with its switcher and unit counts, Equipment Manager and Client Report Viewer; each page supplies its site actions), `SiteUnitCounts` (the flyout's unit counts, Equipment Manager and Client Report Viewer) and `UnitDetailsCard` (the selected unit's details).

Dialogs registered: `SiteEditorView`, `UnitEditorView`, `UnitReportEditorView`, `DocumentViewerView`, `TestSessionEditorView`, `SiteSummaryView`.

### 11.4 Dialogs

| Dialog view model | Purpose |
|---|---|
| `SiteEditorViewModel` | Add Site and Edit Site (one dialog: a null site adds, otherwise that site is edited); site details and photo (required fields through `RequiredFields`). |
| `UnitEditorViewModel` | Add or edit a unit with modality → make → model dropdowns (`MakeOptions`, `ModelOptions`, `ReferenceHint`), photo, `Save` (sets `ReferenceModelID`; reports duplicate serials). Required fields through `RequiredFields`. |
| `UnitReportEditorViewModel` | Attach a report file to a unit. |
| `SiteDocumentEditorViewModel` | Add Document / Edit Document for a site document (Site Workspace, Documents tab); a new one copies its file in, editing never changes the file. Expires on (`ExpiryDate`) is optional. |
| `TestSessionEditorViewModel` | Testing dialog (§8.7). |
| `SiteSummaryViewModel` | Site/modality comparison (§8.7). |
| `SuiteViewerViewModel` | Read-only View Suite dialog of a unit's suite (§8.7). |
| `ReleaseNotesViewModel` | "What changed in your tests" panel shown by `MainViewModel` after sign-in (§8.20). |
| `DocumentViewerViewModel` | Shows PDF (page by page), Word, images and text with zoom; `LoadAsync`, `OpenExternally`. Optional `ownsTemporaryFile` deletes a generated preview after disposal/loading completes; ordinary document files are retained. |
| `ReferenceModelEditorViewModel` | Reference model form built from the schema (`Sections` of `ReferenceFieldEditor`), Performance Averages tab, CT protocols tab, `BuildModel`, `Save`. |
| `ReferenceFieldSections` | Static helper both reference editors (model and component) use: `Build(fields, valueOf, linksFor)` makes the Core/Recommended and Optional sections (link lists asked once per target), `ValidateFields` joins the field messages, `All`, `SafeLinks` (a database failure gives an empty list). The field templates they draw with are the shared `Styles/ReferenceFieldTemplates.axaml`. |
| `ResourceEditorViewModel` | Resource details, file (copy into library or link) and/or web address. |
| `UserEditorViewModel`, `SetPasswordViewModel` | Account editing with site checklist for clients (`SiteChoices`); administrator password reset. |
| `ShieldingDesignEditorViewModel` | Shielding design editor page (§9.4). |
| `ShieldingVerificationStartViewModel`, `ShieldingVerificationEditorViewModel` | Start verification dialog and verification editor (§9.4, §9.5). |
| `SignTestViewModel` | Sign dialog for test sessions and shielding verifications (§8.11, §9.5). |
| `SignCheckViewModel` | Check Before Signing: the tests to look at before Sign Test, with Go to test, Go back and Sign anyway (§8.11). |
| `InstrumentEditorViewModel`, `QcCheckEditorViewModel`, `DoseReportEditorViewModel` | Instrument and check source, QC check, dose report (§8.10, §8.14, §8.15). |
| `SaveSeriesViewModel`, `BlackoutEditorViewModel`, `ImageSeriesDetailsViewModel`, `ImageSeriesLinkViewModel` | Save an image series, black-out editor, *Edit details*, link series to a test session (§8.17). |

Every date a dialog or form takes is a `Controls/DateField` (a calendar drop-down that also takes a typed yyyy-mm-dd date; template in `Styles/Controls.axaml`) bound to a `DateTime?` view-model property, never a text box. An empty required date says `Required: <field>` (for example Test date, Exam date); text that is not a date gets the field's own message. Sim Med / Sim Rad pages are not covered.

---

## 12. How the pieces interact

### 12.1 Selecting a unit in the Equipment Manager

```mermaid
sequenceDiagram
    participant Grid as Units grid
    participant EM as EquipmentManagerViewModel
    participant UT as UnitTestingViewModel
    participant TM as TestManager
    participant PS as TestProtocolService
    Grid->>EM: RowSelection changed
    EM->>EM: UpdateSelectedUnit() (detail fields, photo)
    EM->>EM: ShowReportsAndDesigns(unit)
    EM->>UT: Load(unit, site)
    UT->>PS: For(unit.Modality)
    UT->>TM: GetSessions(unitId)
    Note over UT: Performance and comparison marked stale
    Grid-->>EM: user opens Performance tab
    EM->>UT: ActiveTab = 2
    UT->>TM: GetResults([unitId])
    UT->>UT: TestStatistics.Summarize → tiles, table, charts
```

### 12.2 Running a test

1. **New Test** → `UnitTestingViewModel.OpenEditor` creates a `TestSessionEditorViewModel` from the unit's protocol and shows `TestSessionEditorView`.
2. Typing a reading sets `TestInputViewModel.Value` → `TestEntryViewModel.Evaluate()` → `TestEvaluator.Evaluate` → status and result update; the session totals update through `UpdateSummary()`.
3. **Walkthrough** link → `ShowWalkthrough(index)` → `SelectedTabIndex = 1` and `ScrollRequested` → the view scrolls to the entry.
4. **Save Draft** / **Complete** → `BuildSession(status)` → `TestManager.SaveSession` (results replaced, unit status updated) → dialog closes with success.
5. The success callback calls `UnitTestingViewModel.Refresh()` → `Load` again and the `Changed` event → `EquipmentManagerViewModel.RefreshSelectedUnitStatus()` updates "Last tested" and "Status".
6. Completed results now feed the unit's Performance tab, its Reference Comparisons, the site summary and the model's Performance Averages on the Resources page.

### 12.3 From protocol to report

```mermaid
flowchart LR
    J[TestProtocols/*.json] --> PS[TestProtocolService]
    PS --> ED[TestSessionEditorViewModel]
    ED -->|readings| EV[TestEvaluator]
    EV --> ED
    ED -->|BuildSession| TM[TestManager.SaveSession]
    TM --> DB[(TestSessions / TestResults)]
    DB -->|GetResults| ST[TestStatistics]
    ST --> UT[Unit tabs]
    ST --> SS[Site summary]
    ST --> PA[PerformanceAverages]
    DB --> RS[TestReportService → ReportRenderer → PDF]
    PS --> RS
```

### 12.4 Access control

`GlobalConfig.currentUser` is set at sign-in. Pages read it for visibility (`HomeViewModel.CanOpenPhysicistApplications`, `CanOpenEducationApplications`, `ClientAccess.VisibleSiteIds`), view models for read-only state (`IsReadOnly`, `CanEdit`), and every manager write method calls `ClientAccess.EnsureCanEdit()` as the final guard (Sim Rad writes call `SimRadAccess`, which also lets a trainee change its own work).

---

## 13. Test suite

### 13.1 Description

`Tests/Olympus_2.Tests` is an xUnit v3 project that references the application project. It contains **771 test cases** (7 Nov 2026; theories count once per data row; the folder counts below date from 6 Nov) covering calculations, data storage, view models and rendered views. Tests run without a window on Avalonia's headless platform, so they also run on build servers.

| Folder | Test cases | Focus |
|---|---|---|
| `Calculation/` | 55 | NCRP 147 tables and the Archer barrier calculation. |
| `Floorplan/` | 80 | Floorplan model, geometry, wall joins, rendering, labels, text boxes, images. |
| `Integration/` | 68 | SQLite storage for equipment, accounts, shielding, reference data; testing module end to end. |
| `Services/` | 83 | Paths, options, constants file, UI scale, export names, thickness and colour parsing. |
| `ViewModels/` | 98 | Page and dialog view models: accounts, settings, admin, client viewer, resources, reference models, documents, shielding editor. |
| `Views/` | 18 | Page view models, view loading and floorplan canvas interaction. |

The folders above date from 6 Nov. Test suites and report templates added these (the counts per change are in §15): `SuiteFormulas/` (formula lexer, parser, validator, evaluator, typesetter, editor model, guide), `Suites/` (suite lifecycle, resolver, validator, seed, releases, release notices, test library, schema 2 and 3, step pictures and the sweep, `ReleaseBundleTests`), `Designer/` (test designer and Test Suites page view models and rendered views), `Reporting/` (template model, validator, tokens, renderer and block renderers, the golden Standard test, client copy, `LayoutEditor`, `TemplateDiff`, `PageMap`, `TemplateExchangeTests`, `ExchangeViewRenderTests`), `ReportDesigner/` (report designer view models), and `Fixtures/reports/` (frozen golden text, §8.8).

Run the whole suite with `tools/Run-Tests.ps1` from the repository root, after `dotnet build Olympus_2.sln -c Release` (or pass `-Build`): about two minutes on the 8-core development PC. It runs every test project at once and splits `Olympus_2.Tests` over processor count − 2 processes (`-Shards`), each process running its tests one at a time in its own data folder (§13.2); classes are dealt out by their recorded run time (`Tests/test-timings.json`; a class over 15 s is recorded and dealt out method by method; refresh with `-UpdateTimings`). It runs the Release build (the simulation and image-analysis tests are numeric code, two to six times faster optimised) with three runtime settings that only change speed (`DOTNET_TieredPGO=0`, `DOTNET_gcConcurrent=0`, a 64 MB first GC generation). `-Class '*Name*'` runs matching classes only; reports and each process's output are in `artifacts/test-results/`. Rider (Tests › Run All Tests from Solution) and plain `dotnet test` still work, one test at a time on Debug: about 16 minutes (2 December 2026).

* Rewrite the debt ratchet lists from the current source (lead only, after a clean-up lands; the command is in `DebtRatchetTests`' summary): `$env:OLYMPUS_DEBT_UPDATE='1'; dotnet test Olympus_2.sln --no-build -nologo --logger "console;verbosity=minimal" --filter "FullyQualifiedName~DebtRatchetTests"; $env:OLYMPUS_DEBT_UPDATE=$null`.
* Page timings on a practice-sized database (`StressData`; explicit, so `dotnet test` skips them), from the repository root after a build: `dotnet Tests/Olympus_2.Tests/bin/Debug/net10.0/Olympus_2.Tests.dll -explicit only -class "Olympus_2.Tests.Perf.PagePerfTests" -diagnostics`.

### 13.2 Test infrastructure (`Infrastructure/TestEnvironment.cs`)

* **`[assembly: CollectionBehavior(DisableTestParallelization = true)]`**: tests share static state (`GlobalConfig`, the SQLite file, Avalonia's UI thread), so they run one at a time within a process. `tools/Run-Tests.ps1` gets its speed from several processes instead (§13.1): each has its own temp data folder, so they never meet.
* **`[assembly: AvaloniaTestIsolation(PerAssembly)]`**: one headless `App` per test process, not a new one per `[AvaloniaFact]` (Avalonia's default, which rebuilt the platform and the app before each of ~2,000 UI tests and, under load, could fail a test's clean-up with "The calling thread cannot access this object"). So a test that touches an Avalonia object (a view model holding a `TreeDataGrid` selection, a control) must be an `[AvaloniaFact]` / `[AvaloniaTheory]`: a plain `[Fact]` runs on another thread than the shared app's UI thread. A test that changes the app's theme, style or density puts it back (`UiStyleServiceTests.Restore`).
* **`HeadlessSettle.Window(window)`**: after `window.Show()`, runs the UI thread's jobs until the window's layout stops changing and no photo is decoding (cap 1.5 s). Use it instead of a fixed `Thread.Sleep` loop when a test needs a page fully loaded; the fixed 6 × 120 ms wait it replaced made the page-by-page style and density tests take minutes.
* **`TestAppBuilder`**: the headless Avalonia app used by `[AvaloniaFact]` tests: the real `App` with Skia rendering and the Inter font, so views, themes and bitmaps behave as in the program.
* **`TestEnvironment.Initialise()`** (module initializer, runs before any test):
  * points `OLYMPUS_DATA_DIR` at a throw-away temp folder, so the real database and settings are never touched;
  * clears `OLYMPUS_UI_SCALE`;
  * lowers `PasswordHasher.Iterations` to 1,000;
  * fixes the culture to en-US;
  * deletes the temp folder at exit.

  `UseInvariantNumbers()` re-applies en-US on the UI thread.
* **`SignedOutAfterEachTestAttribute`** (`Infrastructure/SignedOutAfterEachTest.cs`, applied to the whole assembly): signs out after every test, because the run order is random and a test that left an account signed in would change the next one's result.
* **`TestDatabase`** (`IDisposable`):
  * `Create()` gives a fresh, fully migrated database file (a copy of a template built once per run; `Create(includeSuites: true)` still builds and seeds per test), signs out (`currentUser = null`) and restores the previous path on dispose.
  * `RenameTable(from, to)` makes a page's read fail and work again (the load-failure tests).
  * `Open()` opens a connection to it.
  * `AddSiteAndUnit(siteName, serial)` adds a site and a Siemens Ysio X-ray room unit.
  * `SkipAdminPasswordChange()` clears the seeded admin's forced password change.
* **`TestingTestData`** (in `Integration/TestingTests.cs`):
  * `CompleteSession(unit, date, scale, status)` saves a session with every test at its nominal reading (optionally scaled).
  * `AddReferenceModel`, `AddUnit`, `AddSite` are shorthand used by the testing, averages and comparison tests.

Test kinds:

* `[Fact]` and `[Theory]` with `[InlineData]` for pure logic and database tests.
* `[AvaloniaFact]` for anything that needs the UI thread: view models that create LiveCharts objects or dialogs, and views rendered with `window.CaptureRenderedFrame()`.

### 13.3 Detailed breakdown

#### Calculation

**`ArcherCalculatorTests`** — the NCRP 147 barrier calculation.

* `Thickness` is the inverse of `Transmission`; transmission is 1 at zero thickness and falls with thickness; no thickness is needed when the required transmission is ≥ 1.
* Lead at 100 kVp matches published transmission.
* Primary barriers: from tube output; from Table 4.5 kerma scaled by workload; concrete reports a lead equivalent.
* Table and custom preshielding are subtracted, and never make the requirement negative.
* Secondary barriers: kerma from the selected Table 4.7 component; use factor and preshielding ignored; leakage-only needing no shielding; Table A.1 fits carry a primary-beam warning; mammography kVp carries a molybdenum-anode warning.
* Error reporting: missing inputs, materials without data, gaps in Table A.1 (reported, not guessed), distributions without Table 4.5 entries, secondary barriers without a distribution, and a primary use factor of zero.

**`RadionuclideTableTests`, `RadionuclideDataServiceTests`, `CalculationMethodTests`** — radionuclide data and the design's calculation method; `IsShortLived`, Tc-99m 6 h → 50 %, the UTC interval across a daylight-saving change, skipped and repeated local times, `ReferenceTimes` combine/format/parse.

* Every nuclide has a half-life, Γ, increasing lead layers and cited fits; names are unique; common check sources are present.
* Γ → air kerma conversion, inverse square, decay; the TG-108 concrete fit reproduces the published 511 keV transmission at 10 and 20 cm and 10 cm ≈ 6.9 mm Pb; each Archer lead fit is within 15 % of Smith & Stabin's HVL.
* Thickness inverts transmission for every curve; transmission falls with thickness; lead layers hit their tabulated points; materials without data return null; citations.
* radionuclide-data.json: template written, overrides and additions merged (incomplete fits and nuclides without a half-life ignored), unreadable file falls back.
* Calculation method: null means radiographic, defaults are always available, database round trip, editor default and save.

**`CtShieldingTests`** — the CT lead fit reproduces the published 1.70 mm and 0.6 mm Pb examples; per-procedure kermas of the NCRP example; a barrier solved from the weekly kerma; 140 kVp and concrete fits with a lead equivalent; Table A.1 fallback with a warning for other materials; primary treated as secondary; head-only and body-only workloads; missing inputs reported; isocentres share the workload; `CtSharesFor`; database round trip.

**`NmShieldingTests`** — TG-108's F-18 dose rate constant and patient attenuation; R_t = 0.832 for an hour of F-18; one patient an hour at 1 m; closed-form agreement for one nuclide; decay before arrival, vials, voiding, body transmission, distance; mixed nuclides each through their own curve (transmitted dose equals the goal); concrete with a lead equivalent; the hourly limit governing only in uncontrolled areas; unknown nuclides, missing inputs and fits reported; `NmSourcesFor`; `DoseRateConstant` from the data file.

**`SurveyPlannerTests`** — expected open reading against Γ·A/d² and the Cs-137 constant; transmission of 1/16 in Pb; reading units and inverse square; decay correction; minimum activity round trip with a user detection limit; Currie counting time (S = 10 cpm over 30 cpm → 421 s) and the meter-response requirement; meter-maximum warning and largest usable activity; strong-enough inventory sources; missing data reported; settings and source from a verification.

**`VerificationSectionsTests`** — inspection Not tested / Incomplete / Fail / Pass with stage and height; full height for NM; any void fails the void test; threshold from the median baseline (and edited baseline and factor) and the lower of that and the specification + 10 %; suggested points; worst of tested sections; `Evaluate` per barrier.

**`VerificationCalculatorTests`** — Cs-137 transmission gives the published lead HVL, TVL and MVL; the 0.9 × specified pass rule and a custom pass fraction; background and point background; inverse-square correction of the open reading (and the missing-distance case); gypsum converted to lead at Tc-99m; the x-ray method on Table A.1 at the nearest kVp; below-detection lower bounds (Pass or Inconclusive) and Currie's L_D in count mode; incomplete inputs; the open-reading cross-check and its tolerance; decay correction; unit conversions; the x-ray reference reading; meter-maximum warnings; meets-required; barrier and verification aggregation; barrier keys and snapshots; `Worst`.

**`CombinedSourcesTests`** — several sources on one barrier: one listed source equals its own distance and workload; kerma is summed before the thickness is found; two equal sources double the kerma; own or design workload per patient; a failing source names itself; secondary barriers combine too.

**`NcrpTableA1Tests`, `NcrpTable45Tests`, `NcrpTable47Tests`** — the transcribed NCRP tables.

* Table A.1: all 146 fits present, kVp range 25–150, spot values, α falling with kVp, null for gaps, the molybdenum range.
* Table 4.5: primary kerma per patient, nulls, case-insensitive lookup.
* Table 4.7: the rad-room row, all nine distributions, totals never below their parts, the neuroangiography alias, the conservative default.

#### Floorplan

**`FloorplanSourcesTests`** — the source list: a design saved with one source loads into the list; sources, kinds, links and per-wall selections round-trip and the old property isn't written; all sources included unless singled out (stale ids fall back to all); distance and area from the nearest included source; workload shares; one source isn't combined; removing a source clears selections; change tracking; numbered labels.

**`SymbolCatalogueAndSourceLocationTests`** — every symbol has a real Lucide icon and a valid source kind; planned groups and sizes; the Symbols menu lists every symbol by group; equipment that can be a source location (and furniture that can't); linked sources follow their symbol and go with it. `RenderingTests` also checks that every symbol draws in its own colour.

**`PdfImportAndScaleTests`** — lengths in m/cm/mm/ft/in and nonsense refused; `Rescale` moves everything traced but keeps symbol sizes; Set Scale apply, bad input and cancel; 200 dpi with the 6000 px cap; a two-page PDF renders at the drawing resolution; import shows page 1, steps through pages and starts Set Scale; one-page and broken PDFs.

**`WallKindTests`, `BarrierOutlineTests`, `BarrierAndGridRenderingTests`, `ZoomAndGridCommandTests`** (`BarrierJoinAndGridTests.cs`).

* Wall kinds normalise and save; older designs load as walls.
* Wall outlines: doors and windows thinner; square caps; L-corners and angled corners mitred; T-junctions trimmed; doors butt flat; three-way joins; sharp-angle fallback; zero-length walls; convex hull.
* Rooms render with joins; grid opacity and any grid size render.
* Zoom limits and anchor point; fit after zoom; grid presets; door and window tools.

**`GeometryTests`, `FloorplanModelTests`, `WallLabelModelTests`, `FloorplanChangeTrackerTests`, `FloorplanItemTests`** (`FloorplanModelTests.cs`).

* Distances to the occupied point beyond the wall (and none without a source).
* Adjacent zone detected or chosen; zone design goals by area type; `IsEmpty`.
* JSON round trip, bad JSON → empty plan, older JSON still loads.
* Readable label angles and offsets; the change tracker reports every kind of change until disposed.
* Item transforms with rotation and mirroring, hit tolerance, clone, the symbol catalogue.

**`RenderingTests`, `WallLabelGeometryTests`, `TextBoxTests`, `ImageServiceTests`** (`RenderingTests.cs`).

* PNG export (empty plan → no bitmap, size, grid off, colours).
* Every symbol, text box and image in any orientation; item colours; handles follow rotation.
* Label placement, text, rotation hit testing and handles; clamped wall thickness.
* Text boxes fit their text and keep their top edge (but not when loaded or for symbols).
* PNG assets saved with portable paths; missing images load as null.

#### Integration

**`DatabaseTests.cs`**

* `EquipmentManagerTests`: site and unit CRUD, duplicate names and serials ignored, creating tables twice is harmless.
* `UserAuthenticationTests`: a fresh database's default administrator must choose a new password and is created once; wrong credentials rejected; plain-text passwords from older databases are hashed and still work.
* `ShieldingManagerTests`: design round trip with all fields and barriers, barrier replacement, per-unit listing and counts, image files deleted with the design, old databases migrated.

**`CheckSourceInventoryTests.cs`** — check-source and meter fields round trip; invalid fields refused; decay correction and the grid text; instruments used by a verification can only be retired; verification snapshots of source and meter; an expired meter or check source blocks completion (drafts allowed); older databases get the new columns; the check-source dialog shows today's activity and saves; meter fields kept only for meters.

**`VerificationFollowUpTests.cs`** — a completed verification opens one follow-up per failed barrier, once (also after signing and amending), listed with its unit; drafts open none and a deleted verification's follow-ups drop out; older `TestIssues` tables get `VerificationID`; the read-only canvas picks markers and reports clicked walls; the general sign dialog needs name and credentials.

**`ShieldingVerificationSectionsStorageTests.cs`** — sections, inspection items, voids and photos round trip (staged photos moved in, stable point and void keys); removed photo files deleted on an unsigned save, kept after signing, amendment audit; deleting a verification, design or unit removes its photo folder and child rows; discarded staging; void follow-ups (none for a barrier failing only by voids); default inspection heights; invalid section values; Phase 7 databases migrated.

**`ShieldingVerificationTests.cs`** — verification round trip (snapshots, barriers, points, stored results, audit); points replaced and newest-first listing; signing only when complete, signed verifications locked, amendments with a reason bump the version and are audited; an unsigned save can't claim a signature; drafts deleted with their rows; deleting a design or unit removes its verifications (and the unit's designs); invalid verifications refused; older databases get the tables.

**`OrphansAndAuditTests.cs`** — `DeleteChecks.AssertNoOrphans` (one query per link between tables); unit, session, site and account deletes leave no orphan rows; D-6 refusal of a unit with a signed test; atomic deletes (a trigger makes the last step fail and everything rolls back); one audit test per newly audited action (sites, units, accounts, reference models, resources, designs, instruments, calendar tasks); a scan that no audit text holds a local row ID.

**`ReferenceDataTests.cs`**

* `ReferenceSchemaTests`: each unit modality belongs to exactly one group; per-group fields with unique keys; labels with units; validation by field kind; values round trip and keep unknown keys; completeness; resource display helpers; web address checks.
* `ReferenceDataDatabaseTests`: model and resource CRUD and validation, unique make and model per group, files copied without overwriting, library copies deleted but linked files never, shared library files kept until the last resource goes, repeatable table creation.

**`ReportAndModelTests.cs`**

* `ShieldingDesignModelTests`: workload and display helpers, barrier summary lines.
* `ShieldingReportTests`: the PDF has metadata, minimal designs still report, the floorplan image is embedded, writing to a stream works.

**`TestingTests.cs`** — the testing module.

* `TestProtocolTests`
  * Every one of the 14 unit types has a valid default protocol, with a walkthrough and criteria for every test, and minor modalities differ (portables have the exposure-cord test).
  * Protocol files are written to the folder, edited files are used after `Reload`, a broken file falls back to the default with a problem message, and an older file version is backed up and replaced.
* `TestEvaluatorTests` — every method:
  * percentError keeps the sign of the worst error, and a changed target is honoured;
  * deviation, cov and linearity values are correct;
  * value tests round before comparing with limits;
  * invalid input is Incomplete; not performed; checklist Incomplete / Pass / Fail;
  * `TestStatus.Overall`; limit formatting.
* `TestSessionStorageTests`
  * Drafts don't set LastTested or appear in results; completed sessions reload with inputs and dates.
  * Unit status follows the latest completed session; editing replaces results; deleting updates the unit; deleting a unit removes its tests.
  * An old `Units` table gains `ReferenceModelID` and is linked by trimmed, case-insensitive make and model (twice is safe).
  * Reference models in use can't be deleted, and renames reach their units.
* `TestStatisticsTests`: mean, SD, z-score and latest value for a three-unit fleet.
* `TestingViewModelTests`
  * Unit editor: options filtered by modality and unit type, make spelling matched, MRI with no models explained, save links the reference model, duplicate serials reported, legacy units keep their make and model.
  * Test dialog: live status and result text, invalid input flagged, targets pre-filled, checklist and not-performed handling, walkthrough jump and back, draft saved with the right date and inputs (unchanged targets not stored), reopening restores readings, PDF starts with `%PDF`.
  * Walkthrough manufacturer notes picked by make and model.
  * Clients get a read-only dialog that can't save.
  * Unit tabs: sessions, lazily built performance and comparison across two sites, unlinked units explained, clients see completed sessions only.
  * Site summary: modality options, one column per unit, charts, a modality with no results.
  * Demonstration data: creates its facilities, adds ≥ 15 units with history and photos, links an existing unit, fills only the blank fields of an existing reference model, is added only once, removes cleanly (facilities, photos, filled fields) and leaves other units unlinked.
  * Demonstration fleet (`DemoDataFleetTests`, practice defaults and `FullFleet` on, added once and timed): five facilities in five states with photos and ten contacts, ≥ 200 units of every modality each with a photo and a reference model, 1–3 full tests per unit on the Practice defaults release with 3–16 % failing, some in progress, most signed, Not performed marks; every test re-evaluates to its stored statuses with no Incomplete result or formula error; a signed report of every modality renders with no E/F code; the fleet, its photos and reading cases are fixed and shipped.
  * Demonstration data, newer features (`DemoDataFeaturesTests`): instruments with expired/due-soon/retired states and in-calibration snapshots on every test, signatures, resolved follow-ups and a linked retest, overdue/due-soon/override due states, QC with missed and failing records, six calculated dosimetry reports, contacts and calendar tasks, added once; three shielding designs whose every barrier calculates, a signed failing verification with its follow-up and a CT draft; Remove empties every related table and Add works again.
  * General resources tab: resources only, its own types, no reference models allowed.
  * Rendering: the testing dialog (all tabs and a walkthrough jump), the site summary, the Equipment Manager on every unit tab, and the unit editor.

#### Services

**`VerificationPhotoBackupTests.cs`** — backups write verification photos (not staged ones) to an assets ZIP beside the database and the ZIP isn't listed as a backup; no photos, no ZIP; pruning removes it; restoring brings photos back; entries outside the included folders (or escaping Assets) are ignored.

**`ConfigAndOptionsTests.cs`**

* `GlobalConfigTests`: isolated data folder, safe file names, portable and legacy asset paths, connection string.
* `OptionsTests`: legacy modality names, case-insensitive matching, US states, calculation materials, radiographic modalities, Table 4.7 coverage.
* `ShieldingConstantsServiceTests`: template file with Table 4.6 preshielding, option order, entries for every distribution and material, Archer completeness.
* `UiScaleServiceTests`: scale fits and clamps, environment override, detection description.
* `ExportNamingTests`: default file names and unsafe characters.

**`ParserTests.cs`**

* `ThicknessParserTests`: common notations (mm, inches, fractions, Pb, decimal commas), rejects non-thicknesses, additional = required − existing (never below zero), blank existing, lead lining compared as lead equivalent.
* `ColorParserTests`: hex, rgb(), hsl() and named colours, invalid input, formatting and round trips.

#### ViewModels

**`AccountsAndSettingsTests.cs`**

* `UserModelTests`, `UserManagerTests`: display names, access levels, password rules; account CRUD, sign-in timestamps, unique usernames, always one administrator, password reset and change.
* `LoginLogoutAndNavigationTests`, `ClientAccessTests`: logout returns to login, only administrators open Admin, profile edits update the sidebar, clients only get client applications.
* `AdminPageTests`: account list and database counts, backup, account editor.
* `SettingsPageTests`: theme normalisation and saving, display changes wait for Apply, password change, no account → profile disabled.
* `AccountPageViewTests`: Admin, Settings and account dialogs render in both themes; the light theme swaps the palette; the sidebar shows Admin only to administrators.
* `PasswordHashingTests`: salted hashes, malformed values never verify, the recommended work factor with rehash on sign-in, every path stores a hash.
* `ForcedPasswordChangeTests`: a flagged account must choose a new password, Back leaves nobody signed in, an administrator reset applies at the next sign-in.

**`ClientReportViewerTests.cs`**

* Clients see only their sites; client accounts can't change anything (every write method throws).
* The viewer is read-only and limited; reports and designs are listed; administrators assign sites in the account editor.
* The viewer and the Equipment Manager render with no add, edit or delete buttons for clients.

**`ReferenceTabsAndViewerTests.cs`**

* `PerformanceAveragesTests`: averaging from completed results (means, SD, ranges, pass rates, sessions, units, yearly trend, not-performed excluded); finding linked and unlinked units of a model; the tab's tiles, table and charts once units are tested, and its empty messages.
* `CtProtocolTests`: ACR CTDIvol values, the reference and pass/fail check, the CT editor saving protocols with the model.
* `ReferenceTabsTests`: Performance Averages computed when the tab opens and recomputed when the make or model changes; the details panel's read-only tabs; the tabbed editor and details render in both themes.
* `DocumentViewerTests`: file kinds; Word reading (headings, lists, tables, pictures); PDF pages rendered on white one at a time; transparency flattening; the viewer shows each kind, explains unsupported files, and opens resources' files.

**`ResourcePageTests.cs`**

* `ResourcePageTests`: one tab per major modality plus General; the models/resources drop-down; filtering; model details by section; delete confirmation wording; saved items replace or append; every tab renders.
* `ReferenceEditorTests`: the model form is built from the schema; validation; editing and saving; duplicates reported; the resource editor copies, links or uses only a web address; editor dialogs render.
* `ShieldingPhotoAndBrandingTests`: the shielding header shows site and unit photos; the logo and icon are packaged.

**`ShieldingDesignEditorViewModelTests.cs`**

* New-design defaults and the Table A.1 kVp list.
* Barrier rows calculate required and additional shielding; secondary rows use the chosen Table 4.7 component; problems are summarised.
* Drawn walls become linked barrier rows with calculated geometry, and table edits write back to the wall; hand-entered rows can be removed but drawn ones can't.
* Wall label commands; symbol commands (arm, rotate, mirror, duplicate, arrange, delete); text box fitting; the floorplan-content flag.
* `CancelTool` returns every temporary tool to Select (and clears a Set Scale measurement); the design-goals panel text for each calculation method.

**`CtDesignEditorTests.cs`**

* A CT unit starts a CT design with Table 5.2 values and the CT isocentre source kind; the weekly kerma display; CT barriers calculated from the isocentre and the CT kVp; primary rows treated as secondary; switching method fills defaults and keeps entered values; bad CT numbers refused on save; save and reopen; the report calculates CT barriers the same way.

**`NmDesignEditorTests.cs`** — NM units default to TG-108; NM settings and default nuclides; barriers from the source locations; the hourly check; hand-entered rows at their own distance; mCi and body-transmission helpers; save and reopen; the report calculates the same.

**`OutsideDesignAndFilterTests.cs`** — requirements read from the designer's text; blank and unreadable requirements; specified and required recorded with Additional; save, reopen and report; shielded modalities; the Shielding page lists gamma cameras and PET but not MRI.

**`ShieldingVerificationSectionsEditorTests.cs`** — Place Voids adds a ✕ and fails the barrier, marker selection and removal; suggested voids recorded; threshold factor validation; inspection checklist result, save and reload, height validation; barrier notes mark the editor changed; NM full height; photos staged then moved, removed with their point; discarded photos deleted; signed verifications lock the sections until amended; the four barrier tabs render with voids and photos.

**`ShieldingVerificationEditorTests.cs`** — a new verification starts from the design (barriers on the floorplan and listed, surveyor, today); inventory choices take snapshots and an expired meter is refused; the planner follows the check source and distances and is hidden for x-ray (reading unit switched); clicking a wall in Place Points mode adds a point with a marker whose colour and results follow the readings; Add Point for floors; marker selection selects barrier and point; unreadable numbers block saving; Draft → Complete (follow-up) → Sign (locked) → Amend (reason, version 2); an expired check source blocks Complete but not a draft; an added check source is chosen at once; users who can't edit see it read-only; a draft picks up new design barriers; the editor view renders all three tabs with the marker, and the page's list row texts.

**`ShieldingSourcesEditorTests.cs`**

* A second source adds to a barrier; singling sources out in the checklist; at least one source stays included and ticking all clears the selection; one source still fills in the design workload; deleting a source updates barriers; source kind from the calculation method.
* Use as source location: the linked source moves with its symbol, can be unlinked, and goes when the symbol is deleted.
* View mode locks everything; saving requires a name and valid numbers; saved designs reopen for editing and viewing; saving writes the design, barriers and floorplan.

#### Views

**`ViewAndCanvasTests.cs`**

* `PageViewModelTests`: Dashboard counts, Equipment Manager and Shielding site lists, login parameters.
* `ViewTests`: main pages load and render; the shielding dialog loads both tabs; the colour picker shows its value.
* `FloorplanCanvasInteractionTests` (pointer events on the real canvas):
  * drawing a wall creates a barrier row, and the door and window tools draw those kinds;
  * zooming allows finer placement, and the mouse wheel zooms inside the dialog;
  * a click without dragging creates nothing; drawing a zone and placing the source;
  * the Source tool adds sources and picks up existing ones; Set Scale reports the length between two clicks;
  * inserting and moving symbols, and placing a text box returns to Select;
  * dragging a label moves only the label, and clicking it keeps it automatic;
  * Delete removes the selection;
  * Escape pressed in a text box (canvas not focused) cancels Insert and the Wall tool.

### 13.4 Writing new tests

* Use `using var db = TestDatabase.Create();` at the start of any test that touches the database.
* Shared helpers are in `Tests/Olympus_2.Tests/TestSupport` (`AdminDatabaseTests`, `FakeTimer`, `RepoRoot`, `TestCulture`, `TestUsers`, `TestWindows`): use them before writing a private copy.
* Use `[AvaloniaFact]` for anything that builds view models with charts or dialogs, or renders a view.
* Fill every NOT NULL site column (`AddressLine1`, `ZIP`, `Shortcode` …) when adding sites directly.
* In test files, `TestResult` clashes with `Xunit.TestResult`: alias it (`using TestResult = Olympus_2.Models.Testing.TestResult;`).
* To test as a client, set `GlobalConfig.currentUser` and reset it to null in a `finally` block.

---

## 14. Conventions and extension points

### 14.1 Conventions

* **MVVM source generators**: a private field `_fooBar` with `[ObservableProperty]` generates `FooBar` and `partial void OnFooBarChanged(...)`; a private method with `[RelayCommand]` generates `FooCommand` (async methods generate `AsyncRelayCommand`, with a `Control? anchor` parameter for pickers and save dialogs).
* **Compiled bindings**: every view and data template declares `x:DataType`.
* **Styling**: colours and sizes come from `Styles/Theme.axaml` resources (`ForegroundColor`, `MutedColor`, `SpaceMd` …) and shared classes in `Styles/Controls.axaml` (`Panel`, `PanelHeader`, `GroupLabel`, `FieldLabel`, `Hint`, `IconButton`, `ButtonContent` …).
* **Shared classes** (`Styles/Controls.axaml`; use these instead of local copies):
  * Text roles (match `SelectableTextBlock` too): `PageTitle`, `Title`, `SectionTitle`, `PanelTitle`, `GroupLabel`, `Body`, `Secondary`, `FieldLabel`, `FieldValue` (+ `.Empty`), `StatValue`, `TileValue`, `ItemTitle`, `PanelIntro`, `ErrorText`, `Hint`, `FormLabel` (label stacked above a control without `ControlAssist.Label`).
  * Surfaces: `Panel`, `PanelHeader`, `Callout` (+ `.Warning`), `StackPanel.EmptyState` (icon, text, action), `HDivider` (+ `.Subtle`), `VDivider` (+ `.Toolbar`: a short divider between groups of toolbar buttons); `Grid.MetricRow`, `Grid.CountRow`. A notes box or other inset text block is a `Callout`, not a `PhotoFrame`.
  * Grid rows and list items are styled once for every page: hover `PrimaryColor10`; selected `AccentColor20` with a `SelectedRowEdgeThickness` accent edge (architecture.md D39). Grid column headers are `FontSizeSmall`, semibold, `ForegroundLeadColor`, over a `BorderColor` line. Don't restyle these per view.
  * `Border.StatusBadge` + `.Pass` / `.Fail` / `.Warning` / `.Pending` / `.Neutral` / `.Accent`: a pill with a `TextBlock` and an optional `LucideIcon` (12 px; CircleCheck, CircleX, TriangleAlert, Clock) in a horizontal `StackPanel`. `Border.Avatar`, `LucideIcon.FilterIcon`.
   * Size tokens (`Styles/Theme.axaml`): `IconSizeSm/Md/Lg`, `BadgePadding`, `BadgeIconSize`, `DialogWidthSm/Md/Lg/Xl`, `DialogBodyMaxHeight`, `EditorTabBodyHeight`, `ScrollGutter`, `DetailLabelWidth` (220), `InsetRowPadding`, `SidePanelWidth`, `InspectorWidth`, `SelectedRowEdgeThickness`, `ToolbarDividerMargin`, `FilterBoxWidthWide`, `NotesMinHeight`, `HelpTipPadding`, `FieldCellPadding`, `OverlayMargin`, `OverlayPadding`, `FlyoutWidthSm`. New colour keys go in both `Theme.axaml` dictionaries and all 8 `Themes/*.json`.
* **Page layout** (the list pages: Equipment Manager, Shielding, Dosimetry, Test Equipment, Daily QC, Resources, Follow-ups, Client Report Viewer):
  * Toolbar order in a panel header: Add, Edit, other actions, `VDivider.Toolbar` (4 or more buttons), Delete, Reload last. A button with a list shortcut names the key in its tooltip ("Reload (F5)"). Add is a `Primary` button labelled "Add" where the list is the page's subject, and an `Outline IconButton` with `Plus` in the narrow multi-list pages (Equipment Manager, Shielding).
  * No permission hides a button (`IsVisible`); nothing selected disables it (`IsEnabled`).
  * Every empty or nothing-selected area is a `StackPanel.EmptyState` (icon, text, optional hint and action button); never a bare centred `Hint`. A filtered list has two separate states that never show together: "nothing at all" (`HasNo…`) and "the filter hides everything" (`NoMatches` / `No…Match`, icon `Search`, a "Clear Filter" button bound to `Clear…FilterCommand`).
  * List shortcuts (`Controls/ListShortcuts.cs`, glossary): set `ListShortcuts.AddCommand` / `EditCommand` / `DeleteCommand` / `ReloadCommand` / `OpenCommand` / `FilterBox` on the panel's `Border` (or on a grid for a shortcut of its own); never handle `DoubleTapped` or these keys in code-behind. A command wired to a shortcut must itself refuse (return early or explain in a toast) when nothing is selected or the user can't edit: the toolbar button's `IsEnabled` does not protect it.
  * List context menus (glossary): a list's `ContextMenu` repeats the page's buttons for the row (same label, command, `IsEnabled` / `IsVisible`, `InputGesture` for its list shortcut), and the list sets `controls:ListContextMenu.SelectsRow="True"` (`Controls/ListContextMenu.cs`) so a right press selects the row first. Rows without a selection (Dashboard Needs attention, board cards, site cards) put the menu on the row's own template and pass the row as the command parameter. Tests: `ListContextMenuTests`, `ListContextMenuPageTests`.
  * A state shown in a view's XAML is a `controls:StatusBadge Kind="Pass" Text="..."` (optional `Icon`; default icon from `StatusBadgeCell.IconFor`), one per state in a `Panel` with `IsVisible` bound to the view model's flag; its template root is `Border.StatusBadge` (`Controls/StatusBadge.cs`).
  * A state shown in a grid column is a `StatusBadgeCell.Create(text, class)` template column (`Controls/StatusBadgeCell.cs`), sortable through `TemplateColumnOptions.CompareAscending` / `CompareDescending`. Grid columns are resizable (`CanUserResize = true`).
  * `PageLayoutGuardTests` read the pages' markup and fail on the old patterns (bare centred hints, the ShadUI search icon, `DoubleTapped=`, padded `PhotoFrame` notes boxes).
  * A live count or summary is a `Hint` beside the panel title. Help is one `PanelIntro` sentence; anything longer goes in a `Border.HelpTip` (info icon with a tooltip) beside the title.
  * Filter boxes: `LucideIcon.FilterIcon` in `InnerRightContent`, a placeholder that names the fields, `FilterBoxMinWidth` (in a star column) or `FilterBoxWidthWide` (in an Auto column).
  * Details panes: a group is an UPPERCASE `GroupLabel` with an `HDivider` under it; notes and descriptions sit in a `Callout` (`NotesMinHeight`); a `ListBox` that fills a panel has `BorderThickness="0"`.
* **Label case**: buttons and tabs use Title Case ("Save Profile", "New Test"); field labels use sentence case ("Serial number").
* **Writes are guarded**: every manager method that changes data calls `ClientAccess.EnsureCanEdit()`.
* **Portable paths** for anything under `Assets`; never store absolute paths for copied files.
* **Dates** are stored as ISO-8601 text; in view models a day is written with `ToIsoDay()` (`Data/IsoDate.cs`), not `ToString("yyyy-MM-dd")` (Models and Services still hold about two dozen of the latter; convert them when you touch them).
* **Reads in a view model** go through `Loading.Run(what, read, apply)` (`ViewModelBase.Loading`, a `LoadState`), with a `LoadErrorBanner` in the view. A failed load keeps the rows shown, logs, and shows the banner with Retry. Capture what the load is for (an id, a filter) before `Run`; read what can change (the selection to restore, today's date) when the lambda runs, because Retry runs the lambdas again later. The read lambda returns plain data and touches no view model state; row view models are built in `apply`.
* **Writes in a view model** go through `Try(title, action, success, failure)` (toast on failure, and on success when a message is given) or `Attempt(action, fallback)` (returns null or the sentence to show, for a dialog's `ValidationMessage`); `TryAsync` / `AttemptAsync` for awaited work. They log the error and show `UserMessages.For(e, fallback)`. Don't write your own `catch (Exception` unless the command does real recovery that `Try` cannot express.
* **Toasts** go through `NotifyUser(title, message, success = true)`; pass `success: false` for a plain (non-success) toast such as a validation message. A page overrides `Toasts`; a child view model shown inside a page overrides `NotifyUser` to hand its toasts to the page. Per-page `Notify` / `ShowToast` helpers are gone except a one-line shim in `SettingsViewModel`.
* **Grid columns** that are read-only, resizable and sortable text use `GridColumns.WithReadOnlyText(header, getter)`.
* **Grouped lists** (glossary) show group header rows with a count ("MRI (6)") over their item rows, expanded on open. `GroupedRows.Build(items, label, key, subKey?, order?, subOrder?)` makes the `GroupRow<T>` rows (up to two levels; an empty grouping value goes to "Unspecified", last); `GridColumns.Grouped(rows, header)` makes the `HierarchicalTreeDataGridSource` with the expander column (`GroupHeaderCell`, style `Border.GroupHeader`), `WithItemText` / `WithItemTemplate` add columns that are empty on header rows; `GroupedRows.Select(source, rows, match)` selects an item inside its groups. A page keeps its flat list (filters and other code read it), rebuilds its groups wherever that list is filled, and reads the selection as `SelectedItem?.Item` (a header row selects no item). Grouped: sites (State › Facility) and units (modality, with Room) on the Equipment Manager, Client Report Viewer and Shielding page; follow-ups (site › severity); dose reports (exam type); test equipment (instrument type). The Shielding page's designs grid is a tree of its own: each shielding design with its shielding verifications under it (`ShieldingDocumentRow`, `DesignRows`; selecting a verification row selects its design and that verification in the details pane; `ShowVerificationRows` keeps the rows in step after a save, signature or delete).
* **Lists** that are replaced as a whole are `BulkObservableCollection<T>` and `ReplaceAll(items)`: one change notification, not `Clear()` then `Add()` in a loop.
* **Small text helpers** are `Models/TextTools.cs` (`NullIfBlank`, `TextOr`, `Plural`, `PluralWord`, `Norm`, `ContainsText`): trimmed-or-NULL text for a column, a constant fallback, "1 unit" / "4 units", the "same text" key, a filter match. Do not add a private copy. A copy that does not trim stays separate (stored text would change). A best-effort delete is `Services/Cleanup.cs`.
* **Logging** is `LogService.Info/Warn/Error`, never `Console.WriteLine` (`DebtRatchetTests` fail on it, and on a raw `SqliteConnection` outside `Db.Open`).
* **Managers are static, stateless classes** called by class name (`EquipmentManager.GetSites()`); a new manager is static too (architecture D47).
* **Builds** must have zero warnings.

### 14.2 Adding or changing things

| To… | Change |
|---|---|
| Replace the sample tests with real ones | Edit the files in `TestProtocols/`, increase `version` so existing installations take the new default (their old file is backed up), and keep test `id`s stable where results should stay comparable. |
| Add a test method | Add a constant to `TestMethods` and a case to `TestEvaluator.EvaluateNumeric`. |
| Add a unit modality | Add it to `Modalities`, a `ModalityGroup`, `TestProtocolService.FileNames` and a protocol file. |
| Add a reference model field | Add it to the group's array in `Models/ReferenceModelFields.cs` with its `Tier`, `Why` and (when it applies to some unit types only) `AppliesTo` (no database change). Renaming or removing a key: add a `RetiredReferenceKey` in `ReferenceModelRetiredKeys.cs` so formulas that name it still read it, and a case in `Upgrade` when the new field can be filled from it. |
| Add a table or column | Create it in the owning manager's `CreateTables` (or `DatabaseSchema` for core tables) with `CREATE … IF NOT EXISTS` / `Db.HasColumn` + `ALTER TABLE`, and add a migration test. |
| Add a page | Add an `ApplicationPageNames` value, a `PageViewModel` and matching view, register it in `App.BuildServices` (an `IDisposable` page is created with `new` there, and joins the list in `ShellPageLifetimeTests`), add a `GoTo…` command to `HomeViewModel`, and add its guide to `docs/user-guide/` (and the index). |
| Add a dialog | Create `XxxViewModel` / `XxxView`, register with `Dialog.Register<XxxView, XxxViewModel>()` on the page that opens it. |
| Add a formula function | Add it to `FormulaFunctions` (name, signature, arity), implement it in `FormulaEvaluator`, add a row to `docs/formula-language.md` §3 or §3.1 (`FormulaGuideTests` fail if either side is missing), and add tests. |
| Add a report token | Add the name to `ReportTokenNames.All` (`Models/Reporting/ReportTokenNames.cs`) and its value to `ReportContext`, filled by `ReportContextBuilder` only when a block needs it. A test that the name expands (`ReportTokensTests`). An unknown name is reported with its closest known one. |
| Add a field to the template file or release bundle | Both readers are strict (an unknown property refuses the file), so a new top-level or nested property must be added to the reader's key list (`TopKeys`, `TemplateKeys`, `VersionKeys` in `TemplateExchange`; `TopKeys` in `ReleaseBundle`) as well as the writer, and a newer `schemaVersion` is refused with `LayoutJson.NewerSchemaMessage`. Add a round-trip and a refusal test. |
| Add a block type | One entry in `Models/Reporting/BlockCatalogue.Entries.cs` (placement, typed properties with defaults and choices, tags). One `IBlockRenderer` in a file of `Services/Reporting/Blocks/`, added to that file's `All` (`Services/Reporting/BlockRenderers.cs` joins the lists; a new file needs an entry there). One summary line in `Models/Reporting/BlockSummaries.cs`. Tests in `Tests/Olympus_2.Tests/Reporting/`. Nothing else: the validator, palette, properties form and diff read the catalogue. |

### 14.3 Known pitfalls

Each of these caused a real build failure or crash.

* **Sync triggers (D146): after a table rebuild or a column rename, call `SyncTriggers.Install`.** A rebuilt table loses its `sync_*` triggers silently (start-up reinstalls them, but only at the next start). SQLite refuses `DROP COLUMN` on a column a trigger names: call `SyncTriggers.DropAll` first (tests that make an older schema use `TestSchema.Alter`). A new table or column must be in `SyncSchema` (the coverage test says so) and is tracked automatically. Write transactions use `Db.BeginWrite`, never `BeginTransaction()` (`WriteTransactionGuardTests`), and a check that decides a write is read inside it. A data fix that every installation computes for itself runs in `SyncStore.Untracked`.
* **A new seeder (or a table seeded when it is created) must do nothing while `SyncStore.IsJoinPending` (D166)**, and a new seed marker goes in the `AppSettings` synced keys. A joining database that seeds before its first full pull pushes its copies over the service's records (a renamed default board comes back as "Tasks", suites fail on their Uids).

* **Database encryption (D148): never build a connection string by hand.** Use `Db.ConnectionStringFor(path, key)` (the installation's own: `GlobalConfig.ConnectionString`); a `new SqliteConnectionStringBuilder { DataSource = path }` opens the encrypted file as "file is not a database" (SQLite error 26), and a plain one written with it is a plain copy of the data. A file a test opens by path uses `TestEnvironment.ConnectionStringFor(path)` (no key for a plain file, else `TestEnvironment.TestKey`). The backup API copies between encrypted databases (even with different keys) but refuses plain to encrypted: encrypt a plain file with `DatabaseEncryption.EncryptCopy`. A read-only open of a WAL-mode file leaves `-wal`/`-shm` beside it; `DatabaseEncryption.CanOpen` opens with `immutable=1` so a key check leaves nothing. Never log `GlobalConfig.ConnectionString`.

* **Don't use Avalonia `TimePicker`** (and avoid `DatePicker`). With Olympus's brush-based theme resources, `TimePicker` throws `InvalidCastException: ImmutableSolidColorBrush → Color` on any theme-variant refresh. Use `CalendarDatePicker` plus a `ComboBox` of times.
* **TreeDataGrid column lambdas are expression trees.** No `is` patterns (use `== null`), and no method calls on a value type (`r => r.DaysOpen.ToString(...)`, `r => r.Date.ToString(...)`): these compile but throw `ArgumentException: Expression of type 'System.Int32' cannot be used for return type 'System.Object'` when the page opens. Bind to a plain property instead (`r => r.DaysOpen`, a `…Text` property).
* **A binding on the element that sets `DataContext="{Binding X}"` resolves against X's type** (AVLN2000). Put `IsVisible` and similar page-level bindings on a wrapping `Panel`.
* **Register dialogs before opening them**: ShadUI throws if a view model has no registered view.
* **`CalendarTasks.AssignedUserID` is a real foreign key** (`REFERENCES Users(ID)`, and foreign keys are enforced): it can't be 0 or point at a deleted account. Deleting an account passes its archived tasks to the administrator who deletes it (`CalendarTaskRepository.ForgetUser`).
* **A finished task is not deleted.** `MarkComplete` and `Approve` return true when the task is now finished (it leaves the schedule); code that assumed the row is gone must not. Every calendar query uses `OnCalendarSql` (dated, not finished); every board query uses `NOT ArchivedSql`, which needs the alias `b` for `TaskBoards` and the parameter `$now`.
* **A static that outlives a test changes the next test**: the Boards page remembers its last tab with the signed-in `User` object (`ConditionalWeakTable`), not by user ID, because test databases reuse IDs.
* **A page test that compares or counts controls must not race the report designer's block pictures.** `BlockPictureCache` draws them off the UI thread and keeps them in a shared static cache, so the first Report Templates page shows grey stand-ins and later ones the cached pictures (about 1,400 against 4,500 controls). Set `BlockPictureCache.Synchronous = true` for the test and put the old value back (as `UiStyleServiceTests.No_style_moves_a_control_on_any_page` does).
* **ShadUI buttons have a fixed height**: card-style buttons need `Height="NaN"`.
* **Tests:** `[InlineData]` for a `double?` parameter needs `100.0`, not `100`; `Assert.Contains(expected, actual)` takes the expected value first; pages for physicists need a signed-in user; view models that show a validation message should clear it at the start of `Save`.
* **`TestDatabase.Create()` gives a database as before the test-suites upgrade; `TestDatabase.Create(includeSuites: true)` seeds the 19 test suites** (seeding every test database added about 45 s to the full run, so it is opt-in). The built-in practice defaults (D140) are off in the test run (`PracticeDefaults.Enabled = false` in `TestEnvironment`): a seeded test database has only "Imported protocols"; `PracticeDefaultsTests` turn them on. `DatabaseSchema.EnsureCreated()` without arguments seeds the suites from Step 5, as start-up does, so a test that calls it directly passes `includeSuites: false` to keep the old database. Tests that change the Backups folder or `TestProtocolService.Folder` restore them (see `Tests/Olympus_2.Tests/Suites/SuiteTestHelpers.cs`).
* **Every sidebar page** must be added to `Tests/Olympus_2.Tests/ViewModels/PageOpeningTests.cs`, which constructs each page signed in as Admin and catches crashes that only happen at runtime.
* **`DragDrop.DoDragDropAsync` needs the `PointerPressedEventArgs` of the press.** Keep the press args from the pointer-pressed event until the drag threshold is passed, then pass them in (`ViewerSeriesTab.axaml.cs`).
* **`Button.Segment.Active` does not match a `ToggleButton`.** Selectors match the control's own type, so a `ToggleButton` needs its own selector.
* **A lambda kept for Retry must not capture what can change.** `Loading.Run` runs the same read and apply again on Retry, so a selection to restore or today's date captured before `Run` would be stale (or a row object that no longer exists). Read them inside the lambda that uses them (the selection to restore in `apply`, before `ReplaceAll`).
* **A `Margin` on a hidden `LoadErrorBanner` still takes room.** The banner's gap is inside the control; give it no `Margin`.
* **`ReplaceAll` resets a list bound two-way to a selection**, so the selection goes to null and back and whatever hangs off it is cleared and reloaded. "Keeps its rows when a reload fails" holds for the list being reloaded, not for the lists below it.
* **A block renderer reads only the `ReportContext`.** It never reads the database or a file; anything it needs is added to `ReportContext` and filled by `ReportContextBuilder` (only when a block of the layout needs it). A renderer that throws is drawn as a failed-block box, so a test must check for that box, not only for "no exception".
* **Don't regenerate the golden fixtures** (`Fixtures/reports/`, §8.8): they were frozen from 2.0.13's composer, which is gone. A changed renderer output is fixed in the renderer; the built-in Standard version 1 is the one stored template that `RefreshBuiltInStandard` may correct (architecture.md D65).
* **Pictures are stored before the draft that names them** (suite import, template import, the walkthrough editor): `StoreImportedImages` / `ContentImageStore.AddAsync` first, then save. A saved draft must never name a file that was not written. Template pictures are not swept; step pictures are (`SuiteImageSweep`).
* **Imports never publish and never half-import.** A file or bundle that fails the strict reader stores nothing; a good one becomes a draft (or drafts) that an administrator publishes. A bundle matches versions by content hash, never by database id.
* **Page-break markers use `@@<blockId>@@`, not ⟦⟧** (those glyphs do not survive PDF text extraction, `AnchorSpikeTests`).
* **`AppSettings` has no table in the running app** unless the suite steps of `DatabaseSchema.EnsureCreated` have run (`Data/AppSettings.cs`). Don't store new settings there. One exception: the idle lock's `IdleLockMinutes` (D227), which reads as its default while the table is missing and is written only from the Admin page, after start-up has made it.
* **The formula evaluator calculates only the page cells and columns that a test reads, unless asked for every item.** Every display of a page passes `everyItem: true` to `PageEvaluator.Evaluate` (testing dialog `RebuildPageSlots` and the formula rules check, View Suite `SuiteViewerPageSet`, `PageEditorViewModel.RefreshPreview`, `ReportPageData.SlotsOf`); without it an unread calculated item (such as the x-ray ESE page's AD column) stays empty.
* **Page variables.** A calculated column uses `{row.mean}` and `{row.n}` (and `{row.col}`); a table cell is `{data.page.table.col.n}` with n from 1; comparing a choice column needs a row index.
* **`Padding` and `Margin` in `Views/Designer` must be a `Thickness` resource** (`InsetRowPadding`), not a `Double` space token: the cast fails at runtime, not at build.
* **`TextBox.Watermark` is obsolete**: use `PlaceholderText` (a build error under `-warnaserror`).
* **xUnit analyzers xUnit2029 and xUnit2030 are errors**: use `Assert.Contains` / `Assert.DoesNotContain` with a predicate, not `Assert.Empty` / `Assert.NotEmpty` on a `Where`.
* **`ViewModels/Designer/TestEditorViewModel` is split** (`TestEditorViewModel.Pages.cs`) because of the 800-line `DebtRatchet` (`DebtRatchetTests`). Add new members of the page panel there.
* **A control hidden in place keeps its old composition visuals.** A `Border` caches the composition visual it last drew with, and a hidden subtree is not synced again until it is shown, so a part hidden while its view sat in one parent keeps that parent (and its whole view) alive after the view moves (`DicomViewerView.MoveOutOf`, architecture.md D104). A leak test must draw each step (`CaptureRenderedFrame`): without rendering there are no composition visuals and the leak does not show.
* **After Avalonia XAML edits the first incremental build can report spurious errors.** Use `--no-incremental` for the final check.
* **Tests that save to the test library** need `TestDatabase.Create(includeSuites: true)` and a test with an `Id` and a `Name`.
* **A for-each test's result rows have instance ids `testId@key`**: code that groups or looks up results by suite test id uses `ForEachKinds.BaseId` (statistics, fleet values).

---

## 15. Change history

| Date | Change | Tests passing |
|---|---|---|
| 2026-11-05 | Cross-platform support, resolution-based UI scaling, dark grayscale layout. Shielding design: colours, editable thickness on drawn barriers, PNG export, grid toggle, QuestPDF report. | — |
| 2026-11-06 | Password hashing (PBKDF2) with a forced first change. Resources: tabbed reference-model dialog, performance averages, CT ACR protocols, document viewer. Client Report Viewer with client-to-site links. Database layer refactor; units linked to reference models. Per-modality testing with JSON protocols and PDF reports; Performance tab; Resources General tab; demonstration data. JSON themes with Nord light and dark. | 387 → 402 |
| 2026-11-06 | Dashboard Schedule panel rebuilt (fixed the add-task crash caused by `TimePicker`). | 426 |
| 2026-11-07 | Automatic backups, logging and crash handling; test due dates per modality and unit; test equipment tracking. | 450 |
| 2026-11-07 | Remaining roadmap items: audit trail, SQLite hardening, signed and amended reports, follow-ups and retests, previous values and drift flags, meter CSV import, daily QC, Ctrl+K search, CSV export, site visits, site contacts, dosimetry, keyboard entry. Fixed 5 C# and 2 XAML compile errors, 8 test failures, and the Follow-ups and Dosimetry crashes on opening (TreeDataGrid lambdas). | 516 → 528 |
| 2026-11-07 | Work committed to git; `.gitattributes` added (LF in the repository, CRLF on Windows); old worktrees removed. | 528 |
| 2026-11-07 | Access guards: `ReferenceDataManager` writes call `EnsureCanEdit`; account management is administrator-only at model level (`ClientAccess.EnsureAdministrator`), with own-profile and own-password exceptions. | 529 |
| 2026-11-07 | Shielding verification, phase 1 of 10 (plan in the Olympus project docs): built-in radionuclide data with citations and `radionuclide-data.json` overrides; calculation method on shielding designs (only radiographic is offered for now). | 553 |
| 2026-11-07 | Shielding verification, phase 2: floorplan source list (older single-source designs load); every barrier combines all included sources, with a per-barrier Sources checklist (architecture.md D20); source kinds; 17 CT, fluoroscopy and nuclear medicine symbols and a Symbols menu built from the catalogue; Use as source location; Import PDF (200 dpi, 6000 px cap, page stepper); Set Scale (drawing and traced geometry together). | 573 → 622 |
| 2026-11-07 | Shielding verification, phase 3: NCRP 147 CT designs (DLP method) — CT workload on the Design tab, CT-scatter fits at 120/140 kVp, isocentres sharing the workload, CT report panels and method (architecture.md D21). | 622 → 650 |
| 2026-11-07 | Shielding verification, phase 4: nuclear medicine designs (AAPM TG-108, any nuclide, per-location workload, mixed nuclides solved numerically, 0.02 mSv-in-any-hour check; architecture.md D23); outside designs (recorded, not calculated); "Shielded modalities" filter adds gamma camera and PET. | 650 → 771 (with the DICOM work) |
| 2026-11-07 | DICOM Viewer (sub-project A of the image series spec): shared fo-dicom reader, series import (files, folders, DICOMDIR, ZIP), slices, window/level, header, measurements (distance, angle, ellipse/rectangle/freehand ROI, profile + FWHM, probe, text), 1/2/4 synchronised panes with mirrored ROIs, PNG export. | 779 |
| 2026-11-07 | Shielding verification, phase 5: verification model, storage and calculator (check source or x-ray beam; inferred vs specified lead equivalent at the check energy; below-detection lower bounds; signing, amendments, audit; architecture.md D24). Deleting a unit now also deletes its shielding designs. | 803 → 831 |
| 2026-11-07 | Shielding verification, phase 6: check sources in the Test Equipment inventory (nuclide, activity, reference date, activity today; meter maximum reading) and the add/edit check-source dialog; expired meters and check sources block completed verifications; survey planner (architecture.md D25). Shielding page design-goals panel follows the calculation method; Escape anywhere in the design editor cancels temporary tools. | 831 → 861 |
| 2026-11-07 | Shielding verification, phase 8: barrier sections (Thickness, Inspection, Void test; worst of tested sections), inspection checklist with stage and height, void test with threshold, suggested voids and ✕ markers, void follow-ups, barrier notes, photos per verification, point, inspection item and void (staged, portable, in backup assets ZIPs; architecture.md D27). | 993 → 1002 (with the DICOM work) |
| 2026-11-07 | Shielding verification, phase 7: verification editor (Setup with inventory check source and meter, survey planner; Measurements with points placed on the floorplan, live expected values and results, coloured markers; Results), Verifications list on the Shielding page, Draft → Complete → Signed with amendments, failed barriers open follow-ups (architecture.md D26), general sign dialog. | 861 → 878 |
| 2026-11-07 | Image series (sub-project B of the DICOM spec, plan B runs 1–3): viewer polish; anonymised image series saved to units (anonymiser, black-out editor, staging saver, SHA-256 registration; architecture.md D28); viewer window for saved series with saved measurements and key images; Images tab with baselines (D29) and DICOM ZIP; testing dialog, follow-up and Daily QC links; client Images tab; key images in test reports (*Show in report*); incremental asset backup (D30); demonstration series. | 1027 (25 added by the last run, incl. 4 review fixes) |
| 2026-11-08 | Docs only: drift check of CODEBASE, architecture and glossary against `master`; end-user guide per sidebar page in `docs/user-guide/`. | — |
| 2026-11-08 | Layout consistency, wave 1 (shared styles): a wider step between card, panel header and border in Dark and Light; Nord Dark's border no longer equals its panel header; one accent look for selected grid rows and list items (architecture.md D39) with a hover fill; quieter grid column headers; `VDivider.Toolbar`; `AccentColor20`. | 1742 |
| 2026-11-08 | Layout consistency, wave 2 (markup of the list pages, §14.1 "Page layout"): one toolbar order and Add-button rule; `EmptyState` for every empty and nothing-selected area; counts beside the panel title and long help behind a `HelpTip`; one filter-box look; group headings with a line under them and `Callout` notes boxes; sentence-case field labels in the details panes. Shielding: "Report" is now "Export PDF" and the verification toolbar is icon buttons. Daily QC: the History panel no longer stacks two empty messages. | 1742 |
| 2026-11-08 | Layout consistency, wave 3 (behaviour): list shortcuts on every list page (`Controls/ListShortcuts.cs`, architecture.md D40) replacing the per-page double-click code; filters for Follow-ups and Test Equipment; a "no match" state with Clear Filter on every filtered list, separate from "nothing yet"; status badges in the Test Equipment, Shielding designs and Follow-ups grids (`Controls/StatusBadgeCell.cs`); resizable columns everywhere; Daily QC and Dosimetry say when no site is chosen; `PageLayoutGuardTests`. | 1817 |
| 2026-11-09 | Test suites, Stage A (steps 2 to 6): versioned suites and releases (`SuiteManager`, `ReleaseManager`, `VersionedStore`), the seed that imports the 14 legacy protocols as published version 1 after a before-upgrade backup, resolution with make and make + model layers, validation, diff, import and export, session stamping, the Test Suites page, release pin and seed banner (architecture.md D31 to D36). | — |
| 2026-11-09 | Test suites, Stage B (up to version 2.0.9): the one formula engine in `Models/Testing/Suites/Formulas/` with typeset formulas (`MathBlock`), formula editor, test designer (outline, test editor, live preview, undo, autosave, save on leave), test library, patterns, layer scope comparison, trial run, multi-reading inputs and previous id, Recorded status, unit attributes, release notes panel and View Suite for physicists (D55 to D60). | — |
| 2026-11-10 | Test suites, Stage C (version 2.0.10 to 2.0.13): walkthrough steps with pictures (schema 3), `ContentImageStore` and the start-up sweep, S410 to S412, step diff, export and import with pictures through `ExportEnvelope`, the walkthrough editor with preview, step pictures in the testing dialog and View Suite (D61). | — |
| 2026-11-10 | Test report templates, Stage D (version 2.0.13 to 2.0.16): block-based reports (`Models/Reporting/`, `Services/Reporting/`), `ReportTemplates` and `ReportTemplateVersions`, `TemplateVersionID` on release items and test sessions, the Standard template and golden test, every report PDF drawn by `ReportRenderer`, client copy by default, the report designer on the Report Templates page (`LayoutEditor`, `BlockCanvas`, `TemplateDiff`, page-break markers), template files (`*.olympus-template.json`) and release bundles (`*.olympus-release.zip`) (D62 to D65). | — |
| 2026-11-14 | Boards (version 2.5.0): task boards with typed columns whose cards are the calendar tasks, My tasks, the read-only unit pipeline, the archive, the week strip, a unit's Tasks tab, undated tasks, task links, and the Schedule's column chips and board filter. Finished tasks are kept and archived by derivation (architecture D84–D86). | 5,896 |
| 2026-11-16 | Simulation page, Phase 6 (version 2.5.6, part of 2.6.0): the page with Studies, Phantoms and Simulated Units, the study screen with Preview Image, Acquire, the job strip and jobs indicator, Reconstruct…, Ground truth (ACR-style metrics, d′) and Details, storage and Settings › Simulation, in four workspaces (Ribbon console, Pipeline canvas, Instrument console, Teaching notebook) over one view model and one moved viewer (architecture.md D103–D107). | — |
| 2026-11-20 | Per-component tests (version 2.9.0): for-each tests per X-ray detector, transducer or collimator in one session, component and hybrid formula variables, suite schema 5, F228–F230, S426, S427, W513 (architecture D119). | — |
| 2026-11-30 | Make templates (version 2.17.0): a release item names a template version per make, matched by brand (`ReleaseItemTemplates`, `ReleaseItem.TemplateVersionFor`), checked against the make's layer at publish, carried by release bundles (schema 2) and synced (`SyncSchema.Version` 9); the practice defaults give Siemens and GE mammography and GE and Hologic DEXA units their own templates, and a 2.16.0 database gets them once in "Practice defaults 2" (architecture D141). | 9,075 |
| 2026-11-30 | X-ray shot table (branch claude/shot-table): the X-Ray (Room) and (Portable) practice suites' Data Entry is one `technique.shots` table of seven shots instead of four station tables; `PracticeDefaults` third step (marker `PracticeShotTableCompleted`) publishes the new X-ray suite and report template versions on existing databases; a `dataChart` series may be a `;` list (architecture D142). | — |
| 2026-12-08 | Practice report layout fixes (version 2.55.1, branch claude/report-gaps): page data table options `row`, fixed-text columns, `hideColumnWhen`, `hideBlankColumns`, `mergeRepeated`, `mergeBlanks`; summary table `notPerformedText`, `indent`, `compact`; fluoroscopy suites gain the kVp table's tube current and the O-arm radiographic mode's per-row Pass / Fail and Comments; `PracticeDefaults` fourth step (marker `PracticeReportLayoutCompleted`). | — |
| 2026-12-08 | Practice report leftovers (version 2.56.1): page data table options `readingDecimals` and `transpose`; data chart kind `gauge` (report and live chart); stereotactic readings at their decimals; fluoroscopy notification gauges and the body outline beside the ESE rate chart; NM results by detector column; `PracticeDefaults` fifth step (marker `PracticeReportLeftoversCompleted`). | — |
