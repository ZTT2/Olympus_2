# Application shell, data layer and styles

Part of the [Olympus architecture](../../architecture.md) file and function reference (§14). Written from the source at commit `0d8c37f` (version 2.9.3) on 20 November 2026.

Program entry, `App`, fonts, `ViewLocator`; `Data/` (the `Db` helper, schema creation and migration, `GlobalConfig`, lookup tables, `VersionedStore`); `Factories/PageFactory`; the theme tokens and control classes in `Styles/`.

Every file has an overview and a table of its members with inputs, outputs and behaviour. Views (`.axaml`) list their regions and controls instead.

## Contents

- [(repository root)](#repository-root) (5 files)
- [Data](#data) (20 files)
- [Factories](#factories) (1 files)
- [Styles](#styles) (2 files)

## (repository root)

| File | Lines |
|---|---|
| [App.axaml](#appaxaml) | 34 |
| [App.axaml.cs](#appaxamlcs) | 204 |
| [AppFonts.cs](#appfontscs) | 36 |
| [Program.cs](#programcs) | 39 |
| [ViewLocator.cs](#viewlocatorcs) | 37 |

### App.axaml

`App.axaml` · 34 lines

The Avalonia application root (`Olympus_2.App`). It forces the dark theme variant at start (the saved theme is applied later in code), registers `ViewLocator` as an application-wide data template, merges the token dictionary `Olympus.Look/Styles/Theme.axaml` and the `FormulaEditor` control theme into the resources, and lists the style stack in order: FluentTheme, ShadUI `ShadTheme` (so ShadUI wins), the TreeDataGrid Fluent theme, then Olympus's `Styles/DesktopControls.axaml`.

| Region / control | Bound to | Purpose |
|---|---|---|
| `Application.DataTemplates` / `local:ViewLocator` | view model type name | Maps any `ViewModelBase` to its view |
| `Application.Resources` merged dictionaries | `Olympus.Look/Styles/Theme.axaml`, `Controls/FormulaEditor.axaml` | Palette, type scale, spacing tokens, formula editor theme |
| `Application.Styles` | FluentTheme, `themes:ShadTheme`, TreeDataGrid Fluent, `Olympus.Look/Styles/Controls.axaml`, `Styles/DesktopControls.axaml` | Base templates, ShadUI look, grid theme, shared Olympus classes |

### App.axaml.cs

`App.axaml.cs` · 204 lines

Code-behind of the application: `Initialize` loads the XAML, `OnFrameworkInitializationCompleted` builds the DI container, prepares local storage and shows the main window. Registers the page view models (singletons: Main, Home, Resource, DialogManager; the rest transient, except the six `IDisposable` pages, which the page factory creates with `new`) and a `Func<ApplicationPageNames, PageViewModel>` used by `PageFactory`. Desktop-only work (logging, crash handler, draft autosave timers, background image sweep, simulation recovery, exit backup) is skipped under the headless test runner. Owns no tables itself; calls into `DatabaseSchema`, `SuiteSeeder`, `SimulationJobs`, `StartupTasks`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `App` (class) | - | - | Avalonia `Application` subclass |
| `App.Initialize` | - | void | Registers accessible-name rules (`AccessibleNames.Register`) before any XAML loads, then `AvaloniaXamlLoader.Load(this)` |
| `App.BuildServices` (internal static) | - | `ServiceProvider` | Builds the `ServiceCollection`: page view models, `DialogManager`, `PageFactory`, and the page-name switch that throws `InvalidOperationException` for an unknown name. Administration, Test Suites, Report Templates, Settings, DICOM Viewer and Simulation are `IDisposable` and are created with `new` in the switch, not resolved: the container would keep each disposable transient it creates until it is itself disposed (process exit, A17-01). `HomeViewModel` disposes them when it leaves them. Tests call it (`ShellPageLifetimeTests`). |
| `App.OnFrameworkInitializationCompleted` | - | void | (1) `BuildServices()`. (2) Sets `Loader.RunHeavyInline` = headless. (3) Desktop: starts `LogService`, `CrashHandler`, sets `SuiteDraftViewModel`/`TemplateDraftViewModel.TimerFactory` and `SuiteDraftViewModel.ValidationTimerFactory` (the designer's validation pause, D129) to `DispatcherDraftTimer`. (4) Logs OS, data folder, DB path. (5) Timed "schema" block in a try/catch: `GlobalConfig.EnsureFolders`, `SuiteSeeder.PrepareStartup` (backup before suite upgrade), `DatabaseSchema.EnsureCreated(includeSuites)`, desktop only: pool task `SuiteImageSweep.SweepImages`, `SimulationJobs.RecoverAtStartup`, `StartupTasks.RecoverFiles` (image saves interrupted between registering and moving are finished first, then `SimulationStore.Default.SweepStaging`); then `SimulationStorageSettings.LoadAndApply`. Failure is logged ("Could not initialise local storage") and start-up continues. (6) Desktop: `Exit` handler cancels simulation jobs (`CancelAllAndWait`), flushes open Test Suite and Report Template drafts, runs `StartupTasks.RunOnExit`. (7) `TestProtocolService.EnsureFiles` (logged on failure). (8) `ThemeService.Apply` with the saved theme and colours. (9) Desktop: creates `MainWindow` with `MainViewModel`, posts `StartupTasks.RunDeferred` on the thread pool at Background priority. (10) `base.OnFrameworkInitializationCompleted`. |
| local lambda `names => names switch {...}` (in `BuildServices`) | `names` (`ApplicationPageNames`) - page to create | `PageViewModel` from the container, or a new one for the six disposable pages | One arm per enum member; unmapped values throw |
| local lambda `Task.Run(() => SweepImages...)` | - | - | Orphan sweep of test suite pictures (`TestSuites/images`); logs an error on failure |

### AppFonts.cs

`AppFonts.cs` · 36 lines

Internal static class that registers the bundled IBM Plex Sans (embedded collection `fonts:IBMPlexSans` from `avares://Olympus.Look/Assets/Fonts`) and Inter, sets IBM Plex Sans as the default family and Inter as fallback so metrics are identical on every OS. Used by `Program.BuildAvaloniaApp` and the headless test app.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `AppFonts` (static class) | - | - | Font setup |
| `AppFonts.MonoFamilyNames` | - | `const string` | The monospace stack `Cascadia Mono, Consolas, Menlo, monospace` (the colour picker's readouts; the formula editor and code chips repeat it in XAML) |
| `AppFonts.DefaultFamilyName` / `FallbackFamilyName` | - | `const string` | `fonts:IBMPlexSans#IBM Plex Sans` and `fonts:Inter#Inter` |
| `AppFonts.WithOlympusFonts` | `builder` (`AppBuilder`) - extension target | `AppBuilder` - same builder | Calls `WithInterFont`, adds the Plex `EmbeddedFontCollection`, sets `FontManagerOptions` default family and Inter fallback |

### Program.cs

`Program.cs` · 39 lines

Entry point. `Main` (STA) starts the Avalonia classic desktop lifetime; any exception that escapes is logged by `LogService.Error`, `CrashHandler.TrySaveDraft` is called and the exception is rethrown. `BuildAvaloniaApp` configures `App` with platform detection, developer tools in Debug, the Olympus fonts and trace logging.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Program` (sealed class) | - | - | Entry |
| `Program.Main` | `args` (string[]) | void | As above |
| `Program.BuildAvaloniaApp` | - | `AppBuilder` | `Configure<App>().UsePlatformDetect().WithDeveloperTools()(DEBUG).WithOlympusFonts().LogToTrace()`; also used by the designer and tests |

### ViewLocator.cs

`ViewLocator.cs` · 37 lines

Avalonia data template that maps a view model to its view by name: the view model's full type name with every "ViewModel" replaced by "View" (so `Olympus_2.ViewModels.Boards.BoardsViewModel` gives `Olympus_2.Views.Boards.BoardsView`), looked up with `Type.GetType` and created with `Activator.CreateInstance`. Marked `RequiresUnreferencedCode`. Registered in `App.axaml`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ViewLocator` (class, `IDataTemplate`) | - | - | View resolver |
| `ViewLocator.Build` | `param` (object?) - a view model | `Control?` | Null for null; the new view; or a `TextBlock` "Not Found: <name>" if the type is missing |
| `ViewLocator.Match` | `data` (object?) | `bool` | True when `data is ViewModelBase` |

## Data

| File | Lines |
|---|---|
| [ApplicationPageNames.cs](#applicationpagenamescs) | 23 |
| [AppSettings.cs](#appsettingscs) | 72 |
| [DatabaseKey.cs](#databasekeycs) | 124 |
| [DatabaseSchema.cs](#databaseschemacs) | 285 |
| [Db.cs](#dbcs) | 341 |
| [DbErrors.cs](#dberrorscs) | 15 |
| [DeviceSecrets.cs](#devicesecretscs) | 192 |
| [DeviceSecrets.Unix.cs](#devicesecretsunixcs) | 240 |
| [GlobalConfig.cs](#globalconfigcs) | 408 |
| [IsoDate.cs](#isodatecs) | 16 |
| [Modalities.cs](#modalitiescs) | 56 |
| [NcrpCtData.cs](#ncrpctdatacs) | 64 |
| [NcrpTable45.cs](#ncrptable45cs) | 40 |
| [NcrpTable47.cs](#ncrptable47cs) | 89 |
| [NcrpTableA1.cs](#ncrptablea1cs) | 187 |
| [RadionuclideTable.cs](#radionuclidetablecs) | 138 |
| [ShieldingMaterials.cs](#shieldingmaterialscs) | 47 |
| [ShieldingOptions.cs](#shieldingoptionscs) | 106 |
| [SyncStore.cs](#syncstorecs) | 323 |
| [SyncTriggers.cs](#synctriggerscs) | 262 |
| [UsStates.cs](#usstatescs) | 19 |
| [VersionedStore.cs](#versionedstorecs) | 49 |

### ApplicationPageNames.cs

`Data/ApplicationPageNames.cs` · 23 lines

Enum of every navigable page. Used by `PageFactory`, the sidebar/navigation code and the DI switch in `App`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ApplicationPageNames` (enum) | - | - | Login, Dashboard, EquipmentManager, Home, Resource, Shielding, Admin, TestSuites, Settings, ClientReportViewer, TestEquipment, QualityControl, Dosimetry, FollowUps, DicomViewer, ReportTemplates, Boards, Simulation |

### AppSettings.cs

`Data/AppSettings.cs` · 72 lines

Static key/value store in the SQLite table `AppSettings (Key TEXT PK, Value TEXT, Uid)` so settings travel with backups. Keys: `DefaultReleaseID`, `SuiteSeedCompleted`, `SuiteSeedLastError`, `SuiteSeedFallbacks`, `PracticeDefaultsCompleted`, `PracticeMakeTemplatesCompleted` (D141), `PracticeShotTableCompleted` (D142), `PracticeDefaultsLastError`. The table is created by `SuiteSeeder.CreateSuiteSchema` (`TableSql`); `Uid` is added by `SyncStore.EnsureSchema` and set to a deterministic value computed from the key.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `AppSettings` (static class) | - | - | Setting access |
| Key constants | - | `const string` | `DefaultReleaseId`, `SuiteSeedCompleted`, `SuiteSeedLastError`, `SuiteSeedFallbacks` |
| `AppSettings.TableSql` | - | internal `const string` | `CREATE TABLE IF NOT EXISTS AppSettings` (no Uid column) |
| `AppSettings.Get(string)` | `key` (string) | `string?` - value or null | Opens a connection and reads; null when key or table is missing |
| `AppSettings.Get(SqliteConnection, string)` | `connection`, `key` | `string?` | `SELECT Value`; catches "no such table" (`DatabaseSchema.IsMissingTable`) and answers null; value non-string returns null |
| `AppSettings.Get(SqliteTransaction, string)` | `transaction`, `key` | `string?` | `SELECT Value` inside the caller's transaction |
| `AppSettings.Set(SqliteConnection, string, string?)` | `connection`, `key`, `value` (null stores NULL) | void | Upsert with `Uid = SyncStore.SettingUid(key)`; updates only Value on conflict |
| `AppSettings.Set(SqliteTransaction, string, string?)` | `transaction`, `key`, `value` | void | Same upsert inside a transaction |
| `AppSettings.Remove(SqliteTransaction, string)` | `transaction`, `key` | void | `DELETE ... WHERE Key = $k` |
| `AppSettings.Remove(SqliteConnection, string)` | `connection`, `key` | void | Same without a transaction |
| `AppSettings.Upsert` (private const) | - | `string` | The INSERT ... ON CONFLICT(Key) DO UPDATE SQL |

### DatabaseKey.cs

`Data/DatabaseKey.cs` · 124 lines

The 256-bit key of the encrypted database (D148): the **device key**, and its text form, the **recovery key**. Immutable, compares in constant time and never prints its bytes (`ToString` gives "DatabaseKey").

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DatabaseKey` (sealed class) | - | - | The key; `Length` = 32 bytes |
| `DatabaseKey.Create` | - | `DatabaseKey` | New random key (`RandomNumberGenerator`) |
| `DatabaseKey.FromBytes` / `ToBytes` | 32 bytes / - | `DatabaseKey` / `byte[]` (copy) | Wrap or copy the bytes; wrong length throws |
| `DatabaseKey.ToRawKey` | - | `string` | `x'<64 hex>'`, the form SQLite3MC takes as a raw key |
| `DatabaseKey.ToRecoveryKey` | - | `string` | 55 Crockford base-32 characters in 11 groups of five, with a checksum |
| `DatabaseKey.ParseRecoveryKey` | `text`, `problem` (out string?) | `DatabaseKey?` | Accepts any case, spaces, dashes and look-alike letters (O for 0, I and L for 1); null with a reason when too short, wrong character or checksum fails |
| `Equals` / `GetHashCode` / `ToString` | - | - | Fixed-time compare; hash of the first four bytes; fixed text |

### DatabaseSchema.cs

`Data/DatabaseSchema.cs` · 285 lines

Creates and upgrades the whole database in one place; safe to run on every start. Owns the core tables `Sites`, `Units`, `Users` (SQL constants), their indexes (`IX_Units_Site`, `IX_Units_Reference`) and the hot-path indexes `IX_UnitReports_Unit`, `IX_CalendarTasks_Start`; delegates every other table to its manager's `CreateTables`. Also seeds the default administrator, enables WAL, links units to reference models, runs the integrity check and caches whether the suite seed is pending.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DatabaseSchema` (static class) | - | - | Schema owner |
| `SitesSql`, `UnitsSql`, `UsersSql`, `IndexesSql`, `HotPathIndexesSql` | - | private `const string` | DDL for Sites, Units, Users and index sets |
| `DatabaseSchema.EnsureCreated` | `includeSuites` (bool, default true) - false postpones the suite tables/seed | void | Enables WAL; creates Sites/Units/Users; adds `Units.ReferenceModelID` and `ManufactureDate` if missing; creates indexes; seeds Admin; `UserManager.UpgradeStoredPasswords`; calls each manager's `CreateTables` (audit, issues, contacts, QC, dose, shielding, reference data/components, client access, unit reports, tests, deliveries, service calls, schedule, instruments, brand, imaging, window presets, simulation); `CalendarTaskRepository.EnsureTables`; `SyncStore.EnsureSchema`; hot-path indexes; `LinkUnitsToReferenceModels`; `SuiteSeeder.Run` when `includeSuites`; `ReferenceModelSeeder.Run` and a second link pass if it added rows |
| `DatabaseSchema.SuiteSeedPending` | - | `bool` | Cached `ReadSuiteSeedPending` answer (first call per run) |
| `DatabaseSchema.SetSuiteSeedPendingCache` | `value` (bool?) - null forgets the cache | void (internal) | Lets `SuiteSeeder` clear or set the cache |
| `DatabaseSchema.ReadSuiteSeedPending` | - | `bool` (private) | False when the DB file is absent, `TestSessions` has no row (or table missing), else true when `AppSettings.SuiteSeedCompleted` is null. Read-only, creates nothing |
| `DatabaseSchema.LinkUnitsToReferenceModels` | - | `int` - rows updated | Sets `Units.ReferenceModelID` for unlinked units to the `ReferenceUnitModels` row with equal trimmed, case-insensitive Make and Model; lowest `Uid` wins |
| `DatabaseSchema.SeedDefaultAdministrator` | `connection` | void (private) | If `Users` is empty and the DB has not joined a sync server, inserts the `Admin` row (hashed default password, reset flag 1, access level 0) with a deterministic Uid when the Uid column already exists |
| `DatabaseSchema.EnableWriteAheadLog` | `connection` | void (private) | `PRAGMA journal_mode = WAL`; logs a warning if the mode is not `wal` |
| `DatabaseSchema.CheckIntegrity` | - | `string?` - null when sound, else the first `quick_check` finding | Runs `PRAGMA quick_check`; SqliteException text is returned as the finding; logs an error on failure |
| `DatabaseSchema.IsMissingTable` | `e` (Exception) | `bool` | True for a `SqliteException` whose message contains "no such table" |

### Db.cs

`Data/Db.cs` · 341 lines

Static helpers over Microsoft.Data.Sqlite.Core (with the SQLite3 Multiple Ciphers native library, D148) so data classes share connection, parameter and null handling. Parameters are `("$name", value)` tuples; `null` becomes `DBNull`, `DateTime` becomes ISO-8601 "O" text, `bool` becomes 1/0. Every connection gets `PRAGMA busy_timeout = 5000`. Reader extensions (`Str`, `Int`, `Real`, `Bool`, `Date`) read nullable values culture-invariantly.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Db` (static class) | - | - | SQL helper |
| `Db.BusyTimeoutMs` | - | `const int` = 5000 | Wait for a lock before failing |
| `Db.TestConnectionPragma` | - | `string?` (internal static) | Test-only extra statement run on each new connection |
| `Db.TestStatementCount` | - | `AsyncLocal<StrongBox<int>?>` (internal static) | Test-only: while set on the current flow, `Command` adds one per statement (query-count tests, WP-23); null in the app |
| `Db.Open` | - / `connectionString` | `SqliteConnection` (open) | New connection from `GlobalConfig.ConnectionString` (or the given string: the sync engine's overload, OLY-19 §11.1); sets busy timeout and the test pragma; caller disposes |
| `Db.ConnectionStringFor` | `path`, `key` (DatabaseKey?), `readOnly`, `pooling` | `string` | Connection string for a database file: a `file:` URI from `FileUri` and, when `key` is not null, `Password` set to the key's raw hex form (`x'...'`). `GlobalConfig.ConnectionString` and the sync service use it |
| `Db.CipherParameters` | - | `const string` (internal) | `cipher=sqlcipher&legacy=4`: the SQLCipher 4 format on every connection |
| `Db.FileUri` | `path`, `extra` (string) | `string` (internal) | The path as a SQLite `file:` URI with `CipherParameters`; escapes spaces, `%`, `#` and `?` so a data folder like "Application Support" opens |
| `Db.BeginWrite` | `connection` | `SqliteTransaction` | `BEGIN IMMEDIATE`: every write transaction in app code (D146; `WriteTransactionGuardTests`), so no other connection writes between a check and the write |
| `Db.Command` | `connection`, `sql`, `parameters` | `SqliteCommand` | Counts the statement when `TestStatementCount` is set, creates the command and adds every parameter through `Value()` |
| `Db.Execute(SqliteConnection, ...)` | `connection`, `sql`, `parameters` | `int` - rows affected | `ExecuteNonQuery` |
| `Db.Command(SqliteTransaction, ...)` | `transaction`, `sql`, `parameters` | `SqliteCommand` (private) | `Command` on the transaction's connection with `Transaction` set; every transaction overload builds its command here (WP-62) |
| `Db.Execute(SqliteTransaction, ...)` | `transaction`, `sql`, `parameters` | `int` | Same, command bound to the transaction |
| `Db.Execute(string, ...)` | `sql`, `parameters` | `int` | Opens its own connection |
| `Db.ScalarLong(SqliteTransaction, ...)` | `transaction`, `sql`, `parameters` | `long` - 0 for NULL | `ExecuteScalar` converted invariantly |
| `Db.ScalarLong(SqliteConnection, ...)` | `connection`, `sql`, `parameters` | `long` | Same without a transaction |
| `Db.ToLong` | `value` (object?) | `long` (private) | Null/DBNull becomes 0 |
| `Db.Insert(SqliteTransaction, ...)` | `transaction`, `sql` (an INSERT), `parameters` | `long` - the new row's id, 0 when no row was inserted | `ExecuteNonQuery`, then `SELECT last_insert_rowid()` straight after on the same connection (a trigger's insert does not change it; an `INSERT … SELECT … WHERE NOT EXISTS` that found its row gives 0). Every new-id read in the app goes through it (WP-62, 39 sites) |
| `Db.Insert(SqliteConnection, ...)` | `connection`, `sql`, `parameters` | `long` | Same without a transaction (`TestLibrary.Add`) |
| `Db.Scalar<T>(SqliteConnection \| SqliteTransaction, ...)` | `connection` or `transaction`, `sql`, `parameters` | `T?` | First column of the first row when it is a `T`, else default (no row, NULL or another type, like C# `as`); SQLite gives text as `string`, whole numbers as `long` |
| `Db.Query<T>(SqliteConnection, ...)` | `connection`, `sql`, `map` (row reader to T), `parameters` | `List<T>` | Reads all rows |
| `Db.Query<T>(SqliteTransaction, ...)` | `transaction`, `sql`, `map`, `parameters` | `List<T>` | Same within a transaction |
| `Db.Query<T>(string, ...)` | `sql`, `map`, `parameters` | `List<T>` | Opens its own connection |
| `Db.QueryFirst<T>(SqliteConnection \| SqliteTransaction \| string, ...)` | as `Query<T>` | `T?` - default when there is no row | Maps the first row only; the other rows are not read |
| `Db.ReadAll` / `Db.ReadFirst` | `command`, `map` | `List<T>` / `T?` (private) | The reader loops `Query` and `QueryFirst` share |
| `Db.Value` | `value` (object?) | `object` | null to DBNull, DateTime to "O" text, bool to 1/0, else unchanged |
| `Db.Str` / `Int` / `Real` / `Bool` | `r` (SqliteDataReader), `i` (column ordinal) | `string?` / `int?` / `double?` / `bool?` | NULL to null; values converted with invariant culture; `Bool` is `Int != 0` |
| `Db.Date` | `r`, `i` | `DateTime?` | `DateTime.TryParse` invariant, RoundtripKind; unreadable gives null |
| `Db.TableExists` | `connection`, `table` | `bool` | Looks in `sqlite_master` |
| `Db.CountRows` | `table` (string) | `long` | Resolves the name case-insensitively against `sqlite_master`, quotes the stored name, `COUNT(*)`; throws `ArgumentException` when no such table |
| `Db.TryCountRows` | `table`, `count` (out long) | `bool` | Catches ArgumentException/SqliteException/InvalidOperationException; count 0 on failure |
| `Db.HasColumn` | `connection`, `table`, `column` | `bool` | `PRAGMA table_info(table)` name match, case-insensitive (table name is interpolated; callers pass constants) |
| `Db.EnsureColumns` | `connection`, `table`, `params (Column, Definition)[]` | `int` (columns added) | Reads `PRAGMA table_info(table)` once, then `ALTER TABLE ... ADD COLUMN` for each column not present (case-insensitive), in the order given. SQLite appends added columns, so the call order is the stored column order (pinned by `FixtureMigrationTests`). |

### DbErrors.cs

`Data/DbErrors.cs` · 15 lines

Classifies SQLite errors for view models.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DbErrors` (static class) | - | - | Error classifier |
| `DbErrors.IsBusy` | `e` (Exception) | `bool` | True for `SqliteException` with error code 5 (BUSY) or 6 (LOCKED) |

### DeviceSecrets.cs

`Data/DeviceSecrets.cs` · 192 lines

Where this computer keeps its secrets (D148): the device key and, later, the sync refresh token. `DeviceSecrets.ForThisComputer` picks the store for the OS; the others serve tests and the fallback. Names are checked (letters, digits, `-`, `_`); files are written to a temporary file and moved into place.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `IDeviceSecrets` (interface) | - | - | `Read(name)` (`byte[]?`, null when missing or unreadable), `Write(name, value)`, `Delete(name)` |
| `DeviceSecrets.DatabaseKeyName` / `RefreshTokenName` | `installationId` | `string` | `database-key-<id>` and `sync-refresh-token-<id>` |
| `DeviceSecrets.ForThisComputer` | `folder` (data folder) | `IDeviceSecrets` | Windows `DpapiSecrets`; macOS `KeychainSecrets`; Linux `LibsecretSecrets` when `secret-tool` and a secret service answer, else `UserOnlyFileSecrets` |
| `DeviceSecrets.CheckName`, `WriteAtomically` | name; path, content, mode | internal | Name guard; temp file then move, optional Unix mode |
| `DpapiSecrets` | `folder` | `IDeviceSecrets` | `<folder>/Secrets/<name>.dpapi`, protected with DPAPI for the current Windows account; a blob from another account reads as missing |
| `UserOnlyFileSecrets` | `folder` | `IDeviceSecrets` | `<folder>/Secrets/<name>.secret`; folder mode 0700, file 0600 (Unix) |
| `InMemorySecrets` | - | `IDeviceSecrets` | Dictionary, for tests |

### DeviceSecrets.Unix.cs

`Data/DeviceSecrets.Unix.cs` · 240 lines

The macOS and Linux stores. Not yet run on a Mac (see `CROSS_PLATFORM.md`).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `KeychainSecrets` | - | `IDeviceSecrets` | macOS login Keychain, service "Olympus", account = name, through the Security framework generic-password calls (P/Invoke); a refused call throws `InvalidOperationException` with the status |
| `LibsecretSecrets` | - | `IDeviceSecrets` | Linux libsecret through the `secret-tool` program (store, lookup, clear); the secret goes in on standard input |
| `LibsecretSecrets.IsAvailable` | - | `bool` | `secret-tool` exists and a lookup does not fail for lack of a secret service |

### GlobalConfig.cs

`Data/GlobalConfig.cs` · 351 lines

Application-wide paths and state. Resolves the data folder per OS (Windows `%APPDATA%\Olympus\Olympus2`, macOS `Application Support`, Linux XDG data home; `OLYMPUS_DATA_DIR` overrides), the Assets sub-folders, the database file (`Olympus2.db` or `Olympus2_Test.db`, chosen by `appState`), the signed-in `User`, simulation cache sizes, and asset-path helpers. All fields are mutable statics (tests reassign them). `appState` is `"Design"` by default and nothing in the app sets `"Prod"`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `GlobalConfig` (static class) | - | - | Paths and state |
| State fields | - | static fields | `appDataFolder`, `appFolder`, `appState`, `currentUser` (User?), `assetsRoot` and `assetPath_Sites/Units/Personnel/Shielding/Resources/Reports/Images`, `databaseKey` (volatile `DatabaseKey?`: the device key once `DatabaseEncryption.Prepare` or `Unlock` has set it), `simulationCacheQuotaBytes`, `simulationStageCacheCapBytes`, `dbLocation_prod`, `dbLocation_test` |
| `DefaultSimulationCacheQuotaBytes`, `DefaultSimulationStageCacheCapBytes` | - | `const long` | 20 GiB and 5 GiB |
| `GlobalConfig.currentDBPath` | - | `string` (property) | `dbLocation_prod` when `appState == "Prod"`, otherwise `dbLocation_test` |
| `GlobalConfig.ConnectionString` | - | `string` (property) | `Db.ConnectionStringFor(path, databaseKey)` text (so it holds the key once the database is unlocked), cached in one immutable record keyed by path so a change of path rebuilds it and cross-thread readers see a consistent pair |
| `ConnectionStringCache` | `Path` (string?), `Value` (string) | private record | Cache entry |
| `GlobalConfig.ResolveBaseDataFolder` | - | `string` (private) | Windows ApplicationData; else LocalApplicationData (created), falling back to Library/Application Support or ~/.local/share |
| `GlobalConfig.ResolveAppFolder` | - | `string` (private) | `OLYMPUS_DATA_DIR` full path, or `<base>/Olympus/Olympus2` |
| `GlobalConfig.EnsureFolders` | - | void | Creates the data folder and each asset folder (not `Reports`' children) if missing |
| `GlobalConfig.UseDataFolder` (internal) | `folder` | `IDisposable` | Points `appFolder`, `assetsRoot`, every `assetPath_*`, `dbLocation_test` and `TestProtocolService.Folder` at `folder` until disposed, then restores them (D154; the two-installation harness, a separate design copy) |
| `GlobalConfig.ToStoredAssetPath` | `fullPath` (string) | `string` | Path relative to `assetsRoot` with `/` separators; returns the input unchanged when outside Assets |
| `GlobalConfig.ResolveAssetPath` | `stored` (string?) - path as stored in the DB; overload with `allowNetworkPath` (bool) | `string?` - existing file or null | A network or device path (`IsNetworkOrDevicePath`) is never probed where it is unless `allowNetworkPath` (only `ResourceItem.ResolvedFile`, a file the user linked where it is), but still maps into local Assets by its `/Assets/` part or bare name, which never touches the network (a roaming-profile `\\server\share\…\Assets\Sites\x.png` finds Assets/Sites/x.png) (WP-67). Tries a fully qualified existing path (not for a network or device path unless allowed; never a drive-relative "Z:x.png"; through `RootedFileExistsForTests`, an AsyncLocal test seam, when set); portable relative path under Assets; legacy absolute path after `/Assets/`; finally the bare file name in each asset sub-folder. A segment or bare name holding ':' ("Sites/Z:/x.png", "Z:x.png") is never combined (WP-67 review). Exceptions are logged and give null |
| `GlobalConfig.ResolveAssetFileIn` | `stored` (string?), `folder` (string) - a folder under Assets | `string?` | `ResolveAssetPath`, but only a file inside `folder`: the rooted probe is skipped for a path outside it and each fallback candidate must be inside it, so a legacy absolute path outside still finds its local Assets copy. For stored paths that are read and shown or put in reports: `ImageService.TryLoad`, `PhotoLoader` (Assets), `PracticeBrandManager.LoadLogo` (`LogoFolder`), `UnitReport.ResolvedFile` (`assetPath_Reports`) (WP-67 review); `VerificationPhotoStore.Resolve` (`Root`), and every copy-in or delete of a stored path in its owner's folder: `ImageService.DeleteStored`, the practice logo delete, a deleted unit's reports, a deleted design's files (`assetPath_Shielding`, still only directly in it), a new revision's and a floorplan snapshot's copies (Assets), snapshot clean-up, discarded and staged verification photos (WP-67 second review) |
| `GlobalConfig.SafeFileName` | `name` (string?), `fallback` (string, default "image") | `string` | Trims, replaces Windows-invalid and control characters with `_`, trims trailing dots/spaces; fallback when empty |
| `GlobalConfig.IsUnder` | `path` (string?), `folder` (string) | bool | True when the full path is strictly inside the full folder path, compared with a trailing separator ("Reports_old" is not inside "Reports"; the folder itself is not inside); case-insensitive on Windows only; blank or malformed paths give false. Every delete of a file or folder named by a stored path checks it first (WP-66) |
| `GlobalConfig.IsNetworkOrDevicePath` | `path` (string?); internal overload with `macOS` (bool) for tests | bool | After leading spaces: two leading separators in any mix (`\\server\share`, `//server`, `\\?\…`, `\\.\…`); a separator, `?`, `??` or `.` and a separator (`\??\UNC\server\…`, `/??/`, `\.\`); on macOS also a path in `/net` or `/Network` (autofs, case ignored) (WP-67). A file check resolves `..` first, so the path is also checked with its `.`/`..` segments resolved: string-only with '/' for the macOS rule (`/Users/../net/h/x` counts, on any OS for tests), `Path.GetFullPath` of a rooted path on Windows (a path it cannot normalise counts) (WP-67 second review). Not network paths, by design: macOS `/Volumes/…`, a Windows mapped drive (`Z:\…`) and `/home/…` are shares the user mounted and chose, already mounted, so a check does not trigger a new connection |
| `GlobalConfig.IsDirectlyIn` | `path` (string?), `folder` (string) | bool | `IsUnder` and the file's parent folder is the folder itself (Assets/Shielding/Verifications/… is not directly in Assets/Shielding) |
| `GlobalConfig.CombineUnderAssets` | `relative` (string, `/`-separated) | `string` (private) | `Path.Combine(assetsRoot, parts...)` |

### IsoDate.cs

`Data/IsoDate.cs` · 16 lines

The single day format (yyyy-MM-dd) for storage and file names, independent of culture.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `IsoDate` (static class) | - | - | Day format helpers; `DayFormat` const = "yyyy-MM-dd" |
| `IsoDate.ToIsoDay` | `day` (DateTime) - extension | `string` | Invariant-culture yyyy-MM-dd |
| `IsoDate.ParseIsoDay` | `text` (string?) | `DateTime?` | Exact-format parse; anything else null |

### Modalities.cs

`Data/Modalities.cs` · 56 lines

Canonical modality names used by the unit editor combo boxes and counts, with recognition of legacy spellings.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Modalities` (static class) | - | - | Canonical names |
| Name constants | - | `const string` | XRayRoom, XRayPortable, FluoroRoom, FluoroCArm, FluoroMiniCArm, FluoroCathLab, CT, MRI, Ultrasound, MammoRoom, MammoStereotactic, MammoMonitor, NMGammaCamera, NMPET |
| `Modalities.All` | - | `string[]` | The 19 canonical names in display order |
| `Modalities.Is` | `value` (string?), `modality` (string) canonical | `bool` | Case-insensitive equal to the modality or to its legacy spelling ("Mammography", "Mammography Monitor", "Gamma Camera", "PET"); blank value false |
| `Modalities.Normalize` | `value` (string?) | `string?` | First canonical name `Is` accepts, otherwise the input unchanged |

### NcrpCtData.cs

`Data/NcrpCtData.cs` · 64 lines

Constants and Archer-equation fits for NCRP Report 147 section 5.6 CT scanner shielding by the DLP method (kappa head 9e-5 and body 3e-4 cm^-1, body factor 1.2, typical DLPs 1200 and 550 mGy cm, contrast allowance, Simpkin fits at 120 and 140 kVp for lead and concrete). The comment states the values are to be confirmed against the published report. Used by `CtShieldingCalculator`, the shielding editor and report service.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `NcrpCtData` (static class) | - | - | CT shielding data |
| Constants | - | `const` | `KappaHead`, `KappaBody`, `BodyFactor`, `TypicalHeadDlp`, `TypicalBodyDlp`, `TypicalContrastRepeatPercent` (40), `DefaultKvp` (120), `Citation`; `KvpValues` {120, 140} |
| `NcrpCtData.Fit` | `Alpha`, `Beta`, `Gamma` (double) | readonly record struct | Archer parameters (mm^-1, mm^-1, dimensionless) |
| `NcrpCtData.Fits` | - | `IReadOnlyDictionary<(int Kvp, string Material), Fit>` | Four entries: (120/140, Lead/Concrete); case-sensitive keys |
| `NcrpCtData.Get` | `kvp` (int), `material` (string?) | `Fit?` | Lookup; the material must be a listed name spelled exactly (`ShieldingMaterials.IsListed`, D130); null for other kVp or material |
| `NcrpCtData.HeadKermaPerProcedure` | `dlp` (double, mGy cm) | `double` mGy at 1 m | kappa_head x DLP |
| `NcrpCtData.BodyKermaPerProcedure` | `dlp` (double) | `double` mGy at 1 m | 1.2 x kappa_body x DLP |
| `NcrpCtData.ContrastFactor` | `percent` (double?) | `double` | 1 + percent/100 for positive percent, else 1 |

### NcrpTable45.cs

`Data/NcrpTable45.cs` · 40 lines

NCRP 147 Table 4.5: unshielded primary air kerma per patient at 1 m (mGy/patient) and normalised workload (mA min/patient) for four workload distributions.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `NcrpTable45` (static class) | - | - | Table 4.5 |
| `NcrpTable45.Row` | `WorkloadPerPatient`, `PrimaryKerma` (double) | sealed record | One table row |
| `NcrpTable45.Distributions` | - | `IReadOnlyCollection<string>` | Names with a primary kerma (Rad Room chest bucky, Rad Room floor or other barriers, Rad Tube R&F room, Chest Room) |
| `NcrpTable45.Get` | `distribution` (string?) | `Row?` | Case-insensitive lookup; null for blank or absent (e.g. "Rad Room (all barriers)") |

### NcrpTable47.cs

`Data/NcrpTable47.cs` · 89 lines

NCRP 147 Table 4.7: unshielded leakage, side-scatter, forward/backscatter and combined secondary air kerma (mGy/patient at 1 m) for nine workload distributions, with field size and field distance.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `NcrpTable47` (static class) | - | - | Table 4.7 |
| Component name constants | - | `const string` | `Leakage`, `SideScatter`, `LeakageSideScatter`, `ForwardBackscatter`, `LeakageForwardBackscatter`; `DefaultComponent` = the last (most conservative) |
| `NcrpTable47.Components` | - | `string[]` | Selectable components, most used first |
| `NcrpTable47.Row` | `WorkloadPerPatient`, `FieldArea` (cm2), `FieldDistance` (m), `Leakage`, `SideScatter`, `LeakageSideScatter`, `ForwardBackscatter`, `LeakageForwardBackscatter` | sealed record | One distribution |
| `NcrpTable47.Row.Kerma` | `component` (string?) | `double?` | The kerma for the named component; null if unknown name |
| `NcrpTable47.Get` | `distribution` (string?) | `Row?` | Case-insensitive; "Neuroangiography" is mapped to "Peripheral Angiography"; blank or absent gives null |
| `NcrpTable47.Normalize` | `component` (string?) | `string` | The component if it is in `Components`, else `DefaultComponent` |

### NcrpTableA1.cs

`Data/NcrpTableA1.cs` · 187 lines

NCRP 147 Table A.1: 146 Archer-equation fits (alpha, beta in mm^-1, gamma) of broad primary-beam transmission for Lead, Concrete, Gypsum Wallboard, Steel, Plate Glass and Wood at 25-150 kVp in 5 kVp steps (25-35 kVp molybdenum anode; no lead or other materials at 40 and 45 kVp). Wood beta is negative from 115 kVp as published.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `NcrpTableA1` (static class) | - | - | Table A.1 |
| `NcrpTableA1.Fit` | `Alpha`, `Beta`, `Gamma` (double) | readonly record struct | Archer parameters |
| `NcrpTableA1.Fits` | - | `IReadOnlyDictionary<(int Kvp, string Material), Fit>` | All fits, case-sensitive material keys |
| `NcrpTableA1.KvpValues` | - | `int[]` | Distinct sorted kVp values in the table |
| `NcrpTableA1.Get` | `kvp` (int), `material` (string?) | `Fit?` | Lookup; the material must be a listed name spelled exactly (`ShieldingMaterials.IsListed`, D130); null when the pair is absent |
| `NcrpTableA1.IsMolybdenumAnode` | `kvp` (int) | `bool` | True for kvp <= 35 |

### RadionuclideTable.cs

`Data/RadionuclideTable.cs` · 138 lines

Built-in radionuclide data for check sources and nuclear medicine shielding: half-life (hours), exposure-rate constant (R cm2/(mCi h)), lead layers (HVL, QVL, TVL, CVL, MVL in mm from Smith and Stabin 2012) and Archer fits per material (TG-108 for 511 keV positron emitters, Oumano 2025 for Tc-99m, I-131, Lu-177). Can be overridden by `radionuclide-data.json` through `Services/RadionuclideData`. 21 entries; Rb-82 and Na-22 carry no fits because of higher-energy gammas.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `RadionuclideTable` (static class) | - | - | Built-in data |
| Source constants | - | `const string` | `Tg108`, `Oumano2025`, `SmithStabin2012`, `Icrp107` |
| `RadionuclideTable.Fit` | `Alpha`, `Beta`, `Gamma` (double), `Source` (string) | readonly record struct | Archer fit with citation |
| `RadionuclideTable.LeadLayers` | `Hvl`, `Qvl`, `Tvl`, `Cvl`, `Mvl` (double mm) | readonly record struct | Lead thickness for transmission 1/2, 1/4, 1/10, 1/100, 1/1000 |
| `RadionuclideTable.Entry` | `Name`, `HalfLifeHours`, `ExposureRateConstant`, `Lead`, `Fits` (dictionary), `Note`, `DoseRateConstant` (double?, uSv m2/(MBq h)) | sealed record | One nuclide |
| `F18DoseRateConstant` | - | `const double` 0.143 | TG-108 F-18 constant |
| `RadionuclideTable.IsAnnihilation` | `e` (Entry) | `bool` | True when the entry's fit dictionary is the shared 511 keV one (reference equality) |
| `Year`, `Day`, `Minute` | - | private `const double` | Hour conversions (365.25 d year) |
| `Annihilation`, `None` | - | private fit dictionaries | Shared 511 keV fits (Lead, Concrete, Steel) and an empty dictionary |
| `RadionuclideTable.Entries` | - | `IReadOnlyList<Entry>` | F-18, Ga-68, Ge-68, C-11, N-13, Rb-82, Na-22, Tc-99m, I-131, Lu-177, I-123, I-125, In-111, Tl-201, Ga-67, Co-57, Ba-133, Cs-137 (Gamma x 0.9436), Co-60, Ir-192, Am-241 |

### ShieldingMaterials.cs

`Data/ShieldingMaterials.cs` · 47 lines

The shielding (barrier) materials of the design editor's drop-down list and the one rule a physics lookup matches a stored material name by: ordinal, against the fixed list (D130, WP-71). Every writer stores the list's spelling, so another casing or surrounding spaces match nothing.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ShieldingMaterials` (static class) | - | - | Material names and matching |
| Name constants | - | `const string` | `Lead`, `Concrete`, `GypsumWallboard` ("Gypsum Wallboard"), `Steel`, `PlateGlass` ("Plate Glass"), `Wood`, `Other` |
| `ShieldingMaterials.All` | - | `string[]` | The list in drop-down order (also `ShieldingOptions.Materials`) |
| `ShieldingMaterials.Comparer` | - | `StringComparer` | `StringComparer.Ordinal` |
| `ShieldingMaterials.Is` | `material` (string?), `name` (string) | `bool` | Ordinal equality |
| `ShieldingMaterials.IsLead` | `material` (string?) | `bool` | `Is(material, Lead)` |
| `ShieldingMaterials.IsListed` | `material` (string?) | `bool` | One of `All`, spelled exactly; null false |
| `ShieldingMaterials.TryGet<T>` | `table` (IReadOnlyDictionary<string, T>), `material` (string?) | `bool`, `out T` | Looks a listed material up in a table keyed by material, whatever the table's own comparer (the nuclide fits ignore case for the file reader) |

### ShieldingOptions.cs

`Data/ShieldingOptions.cs` · 106 lines

Drop-down choices and classification helpers for the shielding design editor, plus the `DesignGoalSummary` record shown in the Shielding page's goals panel.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ShieldingOptions` (static class) | - | - | Option lists |
| `DesignTypes`, `Statuses`, `BarrierTypes`, `Materials`, `WorkloadDistributions` | - | `string[]` | Editor choices (Materials ends with "Other"; distributions include Neuroangiography and Other) |
| Method constants | - | `const string` | `MethodRadiographic`, `MethodCt`, `MethodNuclearMedicine`, `MethodOutside` |
| `CalculationMethods` | - | `string[]` | The four methods the design editor offers |
| `ShieldingOptions.EffectiveCalculationMethod` | `stored` (string?) | `string` | Radiographic when blank, else the stored value |
| `ShieldingOptions.DefaultCalculationMethodFor` | `modality` (string?) | `string` | CT gives CT method; gamma camera or PET gives nuclear medicine; anything else radiographic; falls back to radiographic if not in the available list |
| `CalculationMaterials` | - | `string[]` | Materials minus "Other" |
| `Materials` | - | `string[]` | `ShieldingMaterials.All` (Lead, Concrete, Gypsum Wallboard, Steel, Plate Glass, Wood, Other); matched by exact spelling (D130) |
| `RadiographicModalities`, `ShieldedModalities` | - | `string[]` | X-ray producing modalities; those plus gamma camera and PET |
| `ShieldingOptions.IsRadiographic` / `IsShielded` | `modality` (string?) | `bool` | Any list entry matched through `Modalities.Is` (legacy spellings count) |
| `DesignGoalSummary` | `Title`, `Controlled`, `Uncontrolled` (string?), `Hint` | sealed record | Goals panel text |
| `DesignGoalSummary.ShowValues` | - | `bool` | `Controlled is not null` |
| `DesignGoalSummary.For` | `calculationMethod` (string?) | `DesignGoalSummary` | NM: TG-108 0.1 and 0.02 mSv/wk; Outside: no values; otherwise NCRP 147 0.1 and 0.02 mGy/wk |

### SyncTriggers.cs

`Data/SyncTriggers.cs` · 262 lines

The change-tracking triggers generated from `SyncSchema` (OLY-19 §5.1, D146): per record table `sync_<T>_ai` (Uid fill, rule M2, queue), `sync_<T>_au` (queue when a synced column changed), `sync_<T>_ad` (outbox row dropped; delete marker only for a record the server knows, rule M1, with `ParentUid` from the deleted row's own key), `sync_<T>_af` (register a changed path); a child queues its root. Nothing is queued while `SyncApplying` holds a row or for a local-only row (P4).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SyncTriggers.Prefix` | - | const | "sync_": `Install` drops every trigger with it |
| `SyncTriggers.Install` | `connection`, `force` | int | Recreates the set when its signature (`SyncState.Triggers`) or count differs; returns how many it created |
| `SyncTriggers.DropAll` | `connection` | int | Drops every `sync_*` trigger (before a `DROP COLUMN` or rebuild; `Install` recreates them) |
| `SyncTriggers.Installed` | `connection` | List<string> | Names of the installed `sync_*` triggers |
| `SyncTriggers.Generate` | `connection` | list of (name, SQL) | The triggers for the catalogue tables this database has |
| `SyncTriggers.LocalPredicate` | `TableDef` | string? (internal) | The SQL condition that makes a row local-only: `LocalOnlyRows`, unsynced keys of group E, audit entries about local-only rows |
| `SyncTriggers.DeleteParent` | `TableDef` | (table, column) (internal) | The parent a delete marker names: the first hop of the site path, else the first required link to a record table |

### SyncStore.cs

`Data/SyncStore.cs` · 323 lines

Local side of multi-user sync. Stage 1b: a `Uid` TEXT column on every table in `SyncSchema.UidTables` with a unique index `UX_<table>_Uid`, deterministic Uids for seeded rows, `AuditLog.EntityUid`, the pre-upgrade backup. Stage 1c (D146): the change-tracking tables `SyncOutbox`, `SyncDeleteMarkers`, `SyncRowState`, `SyncApplying`, `SyncAttachments`, `SyncState`, a stale `SyncApplying` row removed at start-up, and the triggers (`SyncTriggers.Install`, which also fills the Uid on insert). Stage 3a (D154): `SyncInbox`, `SyncUnresolvedLinks`, `SyncConflicts`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SyncStore` (static class) | - | - | Sync schema |
| `SchemaVersion`, `PracticeBrandKey`, `TriggersKey` | - | `const` | 3 (1: Uids; 2: change tracking; 3: the engine's inbox, unresolved links and conflicts), "singleton", "Triggers" (the `SyncState` key of the installed triggers' signature) |
| `UserDataTables` | - | private `string[]` | Tables whose rows trigger the pre-upgrade backup |
| `SyncStore.EnsureSchema()` | - | void | Opens a connection and calls the overload |
| `SyncStore.EnsureSchema(SqliteConnection)` | `connection` | void | Computes `upgrading` (user_version < 1) and tables lacking Uid; backup if upgrading, pending and data present; per existing table in one transaction: ALTER ADD COLUMN, deterministic backfill, random fill of NULLs, unique index, trigger; then audit backfill and user_version |
| `TrackingTablesSql` | - | private `string[]` | `CREATE TABLE IF NOT EXISTS` for the 1c tables (OLY-19 §4.3; `SyncAttachments` has `LocalPath`, `ColumnName`, `ModifiedTicks`) and the 3a tables |
| `SyncStore.GetState` / `SetState` | `connection` or `transaction`, `key`, (`value`) | `string?` / void | Read or upsert a `SyncState` value |
| `SyncStore.Untracked<T>` | `connection`, `work` (Func<SqliteTransaction,T>) | T | One `BeginWrite` transaction with a `SyncApplying` row that is never committed, so the triggers queue nothing (start-up data fixes; the applier from 3a) |
| `SyncStore.Seeded` | `table`, `key` (string) | `string` | `SyncUid.Deterministic` |
| `SuiteUid`, `SuiteVersionUid`, `IntervalUid`, `SettingUid`, `PracticeBrandUid` | modality / version number / key | `string` | Deterministic Uids for a suite, suite version (`modality:n`), test interval (trimmed lower-case modality), setting and the brand singleton |
| `SyncStore.TestIssueUid` | `transaction`, `sessionId` (int), `testId` (string) | `string` | Session-based: deterministic from the session Uid and test id; otherwise for `verification:<id>:...` ids from the verification's Uid; random `SyncUid.New()` when the owner is not found |
| `VerificationTestId` | - | private Regex | `^verification:(\d+):(.*)$` |
| `SyncStore.BackfillDeterministic` | `t` (transaction), `table` (string) | void (private) | Per-table switch setting deterministic Uids: Users (Admin), AppSettings, TestIntervals, PracticeBrand (Id 1), TestSuites, TestSuiteVersions (system-created, numbered), Releases (imported release), TaskBoards (default), TaskBoardColumns (seed keys), TestIssues (guarding duplicates with NOT EXISTS) |
| `SyncStore.BackfillAuditEntityUid` | `connection` | void (private) | For each `SyncSchema.AuditEntities` pair, sets `AuditLog.EntityUid` from the record's Uid where `EntityID` is an integer string |
| `SyncStore.IsJoined` | `connection` | `bool` | True when `SyncState` exists and `Key='Joined'` is "1", "true" or "True" |
| `SyncStore.UserVersion` | `connection` | `long` (private) | `PRAGMA user_version` |
| `SyncStore.HasUserData` | `connection` | `bool` (private) | Any `UserDataTables` table has a row |
| `SyncStore.TryBackupBeforeUpgrade` | - | void (private) | `BackupService.CreateBackup(PreUpgradePrefix, now)` if the DB file exists; logs Sqlite/IO/access errors and continues |
| `SyncStore.PreUpgradePrefix` | - | `string` | `BackupService.ManualPrefix + "before sync upgrade "` |

### UsStates.cs

`Data/UsStates.cs` · 19 lines

State names for the Add/Edit Site dialogs.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `UsStates` (static class) | - | - | State list |
| `UsStates.All` | - | `string[]` | 50 states plus District of Columbia, alphabetical |
| `UsStates.Normalize` | `value` (string?) | `string?` | "Deleware" becomes "Delaware"; else unchanged |

### VersionedStore.cs

`Data/VersionedStore.cs` · 49 lines

Shared draft / published / retired bookkeeping for a versions table (`TestSuiteVersions` with owner `SuiteID`, `ReportTemplateVersions` with `TemplateID`). The constructor validates table and owner column against fixed lists, so interpolated SQL is safe. All methods take the caller's transaction.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `VersionedStore` (sealed class) | `table` (string), `ownerColumn` (string) | - | Throws `ArgumentException` for names outside the allowed lists |
| `VersionedStore.NextVersionNumber` | `tr`, `ownerId` (int) | `int?` | `MAX(VersionNumber)+1` for that owner (1 when none) |
| `VersionedStore.MarkPublished` | `tr`, `id`, `versionNumber`, `hash`, `changeNote`, `by`, `when` | void | Sets State 'Published', VersionNumber, ContentHash, ChangeNote, PublishedDate/By, ModifiedDate |
| `VersionedStore.MarkRetired` | `tr`, `id`, `by`, `when` | void | Sets State 'Retired', RetiredDate/By, ModifiedDate |
| `VersionedStore.DeleteDraft` | `tr`, `id` | `bool` | Deletes only when State = 'Draft'; true when a row went |
| `VersionedStore.StateOf` | `tr`, `id` | `string?` | The row's State or null |

## Factories

| File | Lines |
|---|---|
| [PageFactory.cs](#pagefactorycs) | 10 |

### PageFactory.cs

`Factories/PageFactory.cs` · 10 lines

Thin wrapper over the page-creation delegate registered in `App`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PageFactory` (class) | `factory` (`Func<ApplicationPageNames, PageViewModel>`) primary constructor | - | Holds the delegate |
| `PageFactory.GetPageViewModel` | `pageName` (ApplicationPageNames) | `PageViewModel` | Invokes the delegate (container resolves the view model) |

## Styles

| File | Lines |
|---|---|
| [Controls.axaml](#controlsaxaml) | 1953 |
| [Theme.axaml](#themeaxaml) | 693 |
| [ReferenceFieldTemplates.axaml](#referencefieldtemplatesaxaml) | 94 |

### Controls.axaml

`Olympus.Look/Styles/Controls.axaml` · 1953 lines

Application-wide style sheet (1953 lines) of shared Olympus classes, applied after ShadUI. Views set a class (for example `Classes="Panel"`, `Classes="StatusBadge Pass"`) instead of per-control fonts, colours or sizes. Everything reads `DynamicResource` tokens from `Theme.axaml`, so Light/Dark and the extra palettes work. Sections in order: the shared `ImportedSeriesRowTemplate` (thumbnail, title, detail, group, warning line for DICOM series lists); base font sizes and input overrides for ShadUI controls; dialog heading and confirm-dialog fonts; keyboard focus ring; text roles; surfaces and dividers; dialog header and footer templates; empty states; tab styles (SubTabs underline tabs, Strip tabs with a scrolling single-row template); DICOM viewer ribbon; dropdown, flyout and menu surfaces; icons, avatar, status badges; icon and destructive buttons; sidebar current-page look; data grid and list row hover/selection; Test Suites screens (breadcrumb, home card, group rows, step cards, origin rows, page tables, screen header, sections, page ribbon, zebra lists, icon/code/value chips); date field template; dashboard tiles and worklist; site cards; boards; simulation classes (Info badge, segmented control, stage stepper, recipe line, read-only dashes, jobs indicator, worklist row, colour bar).

| Region / control | Bound to | Purpose |
|---|---|---|
| `ImportedSeriesRowTemplate` (DataTemplate) | `ImportedSeriesItem`: `Thumbnail`, `Title`, `Detail`, `Group`, `HasWarnings` | One imported DICOM series row, shared by the viewer's series list and the picker |
| Base font setters (`Window`, `:is(Button)`, `:is(TextBox)`, `ComboBox`, `ShadUI CardTitle/CardDescription`, `DialogHost` selectors) | `FontSize*`, `LineHeightBody`, `InputMinHeight`, `InputBorderColor` | Bring ShadUI controls to the type scale; fix input heights; confirm dialog title/message sizes |
| `shadUi\|DialogHost.HasDialogHeader` | class set by `Controls/DialogHeader` | Hides ShadUI's X button and Esc key when the dialog has its own header |
| Focus ring (`FocusAdorner`) | `FocusRingColor` | 2 px ring on keyboard focus for buttons, inputs, tabs, list items, grid rows |
| Text roles `PageTitle`, `PanelTitle`, `DialogTitle`, `SectionLabel`, `GroupLabel`, `Body`, `Secondary`, `FieldLabel(.Stacked)`, `FieldValue(.Empty)`, `StatValue`, `TileValue`, `Hint`, `ItemTitle`, `PanelIntro`, `ErrorText`, `RowTitle`, `ScreenLead`, `DialogLead` | `FontSize*`, `ForegroundColor`/`ForegroundLeadColor`/`MutedColor`/`ErrorForegroundColor` | Typographic classes for TextBlocks |
| `Grid.MetricRow`, `Grid.CountRow` | token margins | Label/value rows in performance panels and site summary |
| `Border.Panel(.Padded/.FormCard)`, `PanelHeader`, `PhotoFrame`, `Callout(.Warning)`, `KeyChip`, `Rectangle.VDivider/HDivider` | `CardBackgroundColor`, `BorderColor`, `PanelCornerRadius` | Card surface, header strip, photo frame, inset note, keyboard-shortcut chip, dividers |
| `TextBox/AutoCompleteBox/CalendarDatePicker/ComboBox.Error` | `ErrorColor` | Red edge for an invalid input |
| `controls\|DialogHeader` template | `Title`, `Lead`, `ShowRequiredLegend`, `CloseCommand` | Title, lead sentence, "* required" legend, Close button (tooltip "Close") |
| `controls\|DialogFooter` template | `Message`, `ShowKeyHints`, `PrimaryCommand`, `PrimaryText`, `PrimaryIcon`, `IsPrimaryEnabled`, `CancelCommand`, `CancelText` | Error message left, Ctrl+S / Esc key hints, Cancel (Outline) and Primary buttons; Primary hidden when no command |
| `StackPanel.EmptyState` | - | Centred icon, title, hint and optional action for empty lists |
| `TabControl.SubTabs`, `TabControl.Strip` (template + tab items) | `AccentColor`, `PrimaryColor`, `CardBackgroundColor` | Underline tabs; one-row horizontally scrolling tab strip joined to its content |
| `ScrollViewer.RibbonRow`, `StackPanel.RibbonGroups/RibbonControls`, `controls\|RibbonGroup`, `ListBox.RibbonTools`, `Border.RibbonTool`, `Button/ToggleButton.RibbonTile`, `StackPanel.RibbonTileContent` | `RibbonRowHeight`, `RibbonTile*` | DICOM Viewer ribbon rows, groups with trailing divider, tool tiles, compact tiles |
| `Rectangle.PickerCurrentEdge`, `Grid.PickerSliceRow`, `Button.PresetRow`, `Border.DropdownSurface`, `FlyoutPresenter.Dropdown`, `MenuFlyoutPresenter/ContextMenu/MenuItem(.Destructive)` | card tokens | Series picker rows, preset dropdown rows, dropdown and menu look (hover SurfaceRaised, destructive items in error colours) |
| `TextBox.Search` + `LucideIcon.SearchIcon`, `Border.HelpTip`, `Border.Avatar(.Large)`, `Border.StatusBadge` + `.Pass/.Warning/.Fail/.Accent/.Pending/.Neutral/.Info` | `Badge*`, status `*BackgroundColor`/`*ForegroundColor` | Search box look and its icon, info-icon tooltip target, initials circle, status chip variants |
| `Button.IconButton`, `Button.SidebarAccountButton(.Collapsed)`, `shadUi\|SidebarItem:checked`, `Button.Outline`, `Button.Destructive`, `StackPanel.ButtonContent`, `Button.PhotoPicker`, `Button.Segment.Active` | `IconButtonSize`, `AccentColor10`, `DestructiveColor` | Button variants and the sidebar's current-page highlight (accent fill and 3 px edge) |
| `TreeDataGrid`, `TreeDataGridColumnHeader`, `TreeDataGridRow(.GroupHeaderRow)`, `ListBoxItem` hover/selected | `SurfaceRaisedColor`, `AccentColor20`, `SelectedRowEdgeThickness` | Grid and list hover and selection cues; ShadUI's own hover/selection and tick hidden |
| `Border.GroupHeader`, `Border.GroupRow`, `Button.Chevron` | token colours | Collapsible group header rows |
| `Border.ScreenHeader(.Large)`, `Panel.ScreenBody`, `StackPanel/Grid.Sections`, `Border.SectionHeader/Body/Footer`, `StackPanel.Breadcrumb` + `Button.Crumb`, `TextBlock.CrumbSeparator/CrumbCurrent` | `Screen*`, `Section*` tokens | Redesigned screen anatomy and breadcrumb trail |
| `Border.HomeCard(.Attention/.Blocked/.Unavailable)`, `Border.StepCard`, `Border.StepDropZone`, `Rectangle.DropLine` | `PanelShadow`, status tints | Suite home tiles, walkthrough step cards, drag landing line |
| `TextBox.Reading`, `TextBox.PageCell(.Error/.Draft/.Ambiguous)`, `TextBlock.PageCalculated/PageRowLabel/PageColumnTitle/PageColumnUnit`, `Border.PageTable/PageNote/ProblemStrip` | `PageCellMinWidth`, `FieldCellPadding` | Input table cells and labels in test pages |
| `Border.OriginRow(.Make/.Model)`, `Border.OriginKey` | `InfoColor10`, `WarningColor10` | Row tint by the layer that set a value |
| `Grid.GridSm`, `GridSplitter.Side`, `StackPanel.StackXxs/Xs/Sm/Md`, `:is(Control).GapBottomXs/Sm/GapRightSm`, `TextBlock.Struck` | spacing tokens | Spacing and utility classes |
| `ListBox.Zebra`, `Border.ZebraRow`, `Border.ListHeader` | `BorderColor30`, `ListRowPadding` | Striped table-like lists with a transparent selection edge |
| `Border.IconTile`, `Border.CodeChip`, `Border.ValueChip`, `ToggleButton.ChoiceChip` | `CardIconTileSize`, `BadgePadding` | Icon tile, monospace code chip, reference-model list value and choice chips |
| `controls\|DateField` template | `Label`, `IsReadOnly`, `PlaceholderText`, `SelectedDate`, `ShownError` | Labelled CalendarDatePicker (yyyy-MM-dd) with error line |
| `Border.PillFace`, `Button.Ghost.AttentionTile`, `Border.TileFace`, `TextBlock.TileValue.Severe/Due`, `Border.WorkGroupBand`, `TextBlock.WorkGroupTitle`, `Border.WorkRow` | `TileActiveBorderThickness`, `RowHeightTall` | Dashboard attention tiles, week pills and worklist rows |
| `Button.Ghost.SiteCard`, `Border.SiteCardFace(.Add)`, `Rectangle.SiteCardDash`, `StackPanel.DetailField`, `Border.GoalsBox` | `SiteCard*` tokens | Site picker cards and the dashed Add Site card, detail field and goals box |
| `Border.BoardColumn(.DropTarget)`, `Border.BoardCard`, `ListBox.BoardCards`, `Border.BoardDay(.Today/.DropTarget)` | `Board*` tokens | Kanban columns, cards (focus ring and selection edge) and week-strip days |
| `RadioButton.Segment`, `Border.Segmented` | `Segment*` tokens | Segmented control (checked segment looks like a selected row) |
| `ItemsControl.StageStepper`, `StackPanel.StageStep` | `controls:StageStep`: `IsDone`, `IsRunning`, `IsFailed`, `Tip`, `Icon`, `Text` | Wrapping stage stepper with state colours; first separator hidden |
| `ItemsControl.RecipeLine`, `Button.RecipePart`, `TextBlock.RecipeSeparator` | `RecipePart*` tokens | Study recipe sub-line of link-like parts |
| `Rectangle.SetupLockedDash`, `Panel.SetupLocked`, `Rectangle.PickerDash`, `Panel.PickerOutlined` | `BorderColor`, `SiteCardDashRadius` | Read-only simulation Set-up look (dashed outline, borderless fields) |
| `Button.JobsIndicator(.Compact)` | `InfoBackgroundColor`, `InfoColor60` | "Simulation 42 %" pill in the shell that opens the jobs flyout |
| `Border.WorklistRow`, `Border.WorklistThumbnail` | `WorklistRowMinHeight`, `WorklistThumbnailSize` | Simulation worklist rows (text wraps, never trims) |
| `controls\|ColourBar`, `TextBlock.ColourBarLabel` | `LowLabel`, `MidLabel`, `HighLabel`, `ColourBarHeight` | Diverging colour strip (filled in code) with three captions |

### ReferenceFieldTemplates.axaml

`Styles/ReferenceFieldTemplates.axaml` · 100 lines

Resource dictionary merged into the resources of `ReferenceModelEditorView` and `ReferenceComponentEditorView` (WP-32): `FieldTemplate` (one `ReferenceFieldEditor` by kind: text or number with the check mark, choice, link, choice-list chips, free-list / multi-link chips) and `FieldSectionTemplate` (a section header over its fields in a three-column grid). `CtProtocolsView` keeps its own.

### Theme.axaml

`Olympus.Look/Styles/Theme.axaml` · 693 lines

Resource dictionary of design tokens, in 2560x1440 reference-canvas pixels (MainWindow scales the whole UI). Theme dictionaries `Dark` and `Light` each define the same 116 keys: surfaces, text, lines, interaction, theme roles (primary, secondary, destructive), status colours (info, success, warning, error each with 60/20/10/5 alpha steps, foreground and background pairs), accent, media (image viewport, document page), chart series 1-8 and limit colour, pass/fail/warning/pending result colours with foregrounds, formula syntax colours, switch/tab colours, the simulation diverging colour scale, Fluent `SystemAccentColor*` overrides, `IsDarkTheme` and `PanelShadow`. Outside the theme dictionaries it defines corner radii, the type scale (Caption 16 to Display 60, `LineHeightBody`, `InputMinHeight`, `FontFamilyReading`), spacing and many per-screen sizes and thicknesses grouped by screen (dialogs, ribbon, Test Suites, QC, Dashboard, DICOM Viewer, list pages, site band/card, Shielding, floor plan, verification editor, unit tabs). Consumed through `DynamicResource` by `Controls.axaml`, views and code (`ThemeService` swaps palettes by key).

| Region / control | Bound to | Purpose |
|---|---|---|
| `ThemeDictionaries["Dark"]` | colour/brush keys (`WindowBackgroundColor`, `CardBackgroundColor`, `AccentColor`, `ErrorForegroundColor` ...) | Teal-accent dark palette |
| `ThemeDictionaries["Light"]` | same keys | Light palette; every key must exist in both |
| Corner radius keys | `SmCornerRadius` 8, `MdCornerRadius` 12, `LgCornerRadius` 10, `XlCornerRadius` 14, `FullCornerRadius`, `PanelCornerRadius` 16 | Rounding scale |
| Typography keys | `FontSizeCaption` ... `FontSizeDisplay`, `LineHeightBody`, `InputMinHeight`, `FontFamilyReading` | Type scale |
| Spacing keys | `SpaceXs`..`Space2Xl`, `StackGap(Sm)`, `ScrollbarGutter`, padding/margin thicknesses | Spacing scale and paddings |
| Component sizes | icon, row, sidebar, board, dialog, ribbon, screen, QC, dashboard, viewer, shielding, unit-tab keys | Per-component dimensions used by views and Controls.axaml |

