# Sync service, sync contracts and tools

Part of the [Olympus architecture](../../architecture.md) file and function reference (§14). Written from the source at commit `0d8c37f` (version 2.9.3) on 20 November 2026.

The shared sync contracts, the ASP.NET Core sync service (accounts, endpoints, row and file storage, backup job) and the data generators under `tools/`.

Every file has an overview and a table of its members with inputs, outputs and behaviour. Views (`.axaml`) list their regions and controls instead.

## Contents

- [Olympus.Sync.Contracts](#olympussynccontracts) (3 files)
- [Olympus.SyncService](#olympussyncservice) (4 files)
- [Olympus.SyncService/Accounts](#olympussyncserviceaccounts) (6 files)
- [Olympus.SyncService/Data](#olympussyncservicedata) (4 files)
- [Olympus.SyncService/Endpoints](#olympussyncserviceendpoints) (3 files)
- [Olympus.SyncService/Files](#olympussyncservicefiles) (2 files)
- [tools/FormFactorGen](#toolsformfactorgen) (1 files)
- [tools/IrStrengthCal](#toolsirstrengthcal) (3 files)
- [tools/XsecGen](#toolsxsecgen) (5 files)

## Olympus.Sync.Contracts

| File | Lines |
|---|---|
| [PasswordHasher.cs](#passwordhashercs) | 101 |
| [SyncJsonPath.cs](#syncjsonpathcs) | 71 |
| [SyncSchema.cs](#syncschemacs) | 435 |
| [SyncUid.cs](#syncuidcs) | 41 |

### PasswordHasher.cs

`Olympus.Sync.Contracts/PasswordHasher.cs` · 99 lines

PBKDF2-HMAC-SHA256 password hashing shared by the app (Users table) and the sync service. Stored format `pbkdf2-sha256$<iterations>$<salt b64>$<hash b64>`; salt 16 bytes, hash 32 bytes; iteration counts accepted from 1,000 to 10,000,000; default 600,000.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PasswordHasher.Prefix` / `DefaultIterations` | - | - | Format prefix and OWASP work factor. |
| `PasswordHasher.Unusable` | - | const string | A hash-shaped value (600,000 iterations like real hashes, so no timing difference; zero salt, zero hash) that no password verifies and `IsHash` accepts, so `UserManager.UpgradeStoredPasswords` leaves it alone: the sync catalogue's placeholder for `Users.Password`, which never syncs (Q20). |
| `PasswordHasher.Iterations` | - | int | Settable work factor for new hashes (tests lower it). |
| `PasswordHasher.Hash(password)` | `password` | string | Hash with the current `Iterations`. |
| `PasswordHasher.Hash(password, iterations)` | `password`, `iterations` | string | New random salt, derived hash, formatted string; null password throws; iterations outside 1,000 to 10,000,000 (the range `Verify` accepts) throw ArgumentOutOfRangeException. |
| `PasswordHasher.IsHash` | `stored` | bool | True when the value parses as a hash of this class. |
| `PasswordHasher.Verify` | `password`, `stored` | bool | False for null or unparseable (plain-text) values; otherwise derives with the stored iterations and compares in constant time. |
| `PasswordHasher.NeedsRehash` | `stored` | bool | True when unparseable or the iteration count is below `Iterations`. |
| `PasswordHasher.Derive` | `password`, `salt`, `iterations`, `length` | byte[] | `Rfc2898DeriveBytes.Pbkdf2` with SHA-256. |
| `PasswordHasher.TryParse` | `stored`, out iterations, salt, hash | bool | Validates prefix, three parts, iteration range, Base64, salt at least 8 bytes and hash at least 16 bytes. |

### SyncJsonPath.cs

`Olympus.Sync.Contracts/SyncJsonPath.cs` · 71 lines

Reads the file paths a `ColumnKind.JsonPaths` column declares (D145, design F12): `$.A.B`, `$.Items[*].ImagePath` (each array element), `$.FloorplanData|$.UnderlayPath` (JSON inside a string).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SyncJsonPath.Values` | `json`, `path` | IReadOnlyList<string> | The string values the path names; missing, null and non-string values are skipped, text that isn't JSON names none; a malformed path throws FormatException. |

### SyncSchema.cs

`Olympus.Sync.Contracts/SyncSchema.cs` · 435 lines

The shared sync catalogue (design OLY-19): every table and every column classified, so the app can generate Uid columns/triggers and the service can derive access, site paths, natural keys and lock rules. Declares enums `SyncGroup` (A locked, B editable, C append-only, D accounts, E local with synced keys), `ColumnKind`, `PushLevel`, records `ColumnDef` and `TableDef`, and static `SyncSchema` (catalogue version 6, built once into a frozen dictionary). Columns are written in a compact one-word-per-column syntax (`ID#` local key, `Col>Table` link, `Col>?Table` optional link, `Col*pattern` embedded link, `Col@rule` path, `Col!` local only, `Col~` derived, `Col^year` transform, `Col$admin` admin-only). Children (for example `TestResults`, `TestSessionInstruments`) have no Uid and follow their root's group. Pure data; no IO.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SyncGroup`, `ColumnKind`, `PushLevel` (enums) | - | - | Conflict-rule groups; column kinds (LocalKey, Uid, Synced, Link, EmbeddedLink, Path, JsonPaths, LocalOnly, Derived); push levels (Everyone, AdministratorOnly). |
| `ColumnDef` (record) | Name, Kind, Target, Optional, Rule, Placeholder, Transform, Push, JsonPaths | - | One classified column; `JsonPaths` lists the file paths inside a `JsonPaths` column's JSON (D145). |
| `TableDef` (record) | Name, Group, Columns, Parent, ParentColumn, SortKey, NaturalKey, SitePath, LockPredicate, VersionColumn, LocalOnlyRows, HasUid, ClientCanPush, UidBeforeSync, SyncedKeys, Note | - | One catalogue table; `IsChild`, `IsRecord` (has Uid and no parent). |
| `TableDef.Column` | `name` | ColumnDef? | Case-insensitive column lookup. |
| `TableDef.LocalKeyColumn` | - | string? | Name of the LocalKey column. |
| `SyncSchema.Version` / `LocalTablePrefix` / `UidColumn` | - | - | Catalogue version 10 (10: `ShieldingDesigns` group A with `Version`, JSON path columns, photo rules with `[_{hex8}]`, D145; 7: `QcChecks.WorkingDays`; 8: `TestSessions.FormulaRules`, WP-69, and `Users.Password` / `PasswordResetFlag` local-only, WP-73; 9: `ReleaseItemTemplates`, a child of `Releases`, D141), "Sync" prefix of local bookkeeping tables, "Uid". |
| `SyncSchema.Tables` / `Find` | `table` | list / TableDef? | All tables; case-insensitive lookup. |
| `SyncSchema.IsLocalTable` | `table` | bool | Starts with "Sync" and is not catalogued. |
| `SyncSchema.UidTables` | - | IEnumerable<TableDef> | Record roots that get a Uid column added at migration (those that did not have one before sync). |
| `SyncSchema.AuditEntityTable` | `entity` | string? | Table an `AuditLog.Entity` name points at (for example TestSession to TestSessions, TestIssue to TestIssues), or null. |
| `SyncSchema.AuditEntities` | - | FrozenDictionary | The entity-to-table map. |
| `SyncSchema.Build` | - | TableDef[] | Declares all tables; appends a Uid column to roots lacking one; children inherit their root's group. |
| `SyncSchema.Root` / `Child` | name, group/parent, column string and options (`jsonPaths` for `&` columns) | TableDef | Table factories; `Root` throws when a `&` column and its `jsonPaths` entry don't match. |
| `SyncSchema.Parse` / `ParseColumn` | column string / token | list / ColumnDef | Parse the compact column syntax by its marker character. |

### SyncUid.cs

`Olympus.Sync.Contracts/SyncUid.cs` · 41 lines

The record id used on the wire: 32 lowercase hex characters.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SyncUid.Length` | - | 32 | Length constant. |
| `SyncUid.New` | - | string | `Guid.NewGuid().ToString("N")`. |
| `SyncUid.Deterministic` | `table`, `key` (string) | string | First 32 hex characters of SHA-256 of `olympus:<table>:<key>`; same on every installation; throws on empty table or null key. |
| `SyncUid.IsValid` | `uid` (string?) | bool | True for exactly 32 chars of 0-9a-f. |

## Olympus.SyncService

| File | Lines |
|---|---|
| [BackupJob.cs](#backupjobcs) | 104 |
| [DataPaths.cs](#datapathscs) | 22 |
| [Program.cs](#programcs) | 86 |
| [SyncOptions.cs](#syncoptionscs) | 46 |

### BackupJob.cs

`Olympus.SyncService/BackupJob.cs` · 104 lines

Hosted `BackgroundService` that backs up the row store on a timer: `VACUUM INTO backups/rows-<UTC yyyyMMdd-HHmmssfff>.db`, keeping the newest `BackupsToKeep` (at least 1). Blobs are not copied (they never change). Interval 0 turns it off.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BackupJob` (ctor) | `store`, `options`, `time`, `paths`, `log`, `deleteFile` (optional) | - | Takes the backup folder from `DataPaths`; `deleteFile` (default `File.Delete`) lets tests make deletes fail. |
| `BackupJob.RunOnce` | - | string - new file path | Creates the folder, removes leftover `.db.tmp` files, writes the copy to `rows-<time>.db.tmp` and renames it on success, replacing a file of the same name (two runs in one millisecond) (deleting the temp on failure), then deletes older `rows-*.db` beyond the retention count (temps never count); each delete has its own try, so one that fails (logged as a warning) does not stop the rest. |
| `BackupJob.TryRunOnce` | - | string? | `RunOnce` for the timer: logs file, permission (`UnauthorizedAccessException`) and Sqlite errors and returns null, so the service keeps running and tries again at the next interval. |
| `BackupJob.ExecuteAsync` | `stoppingToken` | Task | Waits on a `PeriodicTimer` and calls `TryRunOnce`; exits on cancellation. First backup is after one interval. |

### DataPaths.cs

`Olympus.SyncService/DataPaths.cs` · 22 lines

The folder layout under the configured data folder: `rows.db`, `blobs`, `backups`, `refresh.key`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `DataPaths` (ctor) | `root` | - | Resolves the full root path and derives `RowStore`, `Blobs`, `Backups`, `RefreshKey`. |
| `DataPaths` properties | - | - | `Root`, `RowStore`, `Blobs`, `Backups`, `RefreshKey`. |

### Program.cs

`Olympus.SyncService/Program.cs` · 86 lines

Entry point: binds `SyncOptions`, registers singletons (`TimeProvider`, `DataPaths`, `SqliteDatabase` created with `EnsureCreated`, `IRowStore`, `AccountStore`, `RefreshKey`, `TokenService`, `LoginThrottle`, `AccessLogStore`, `BlobStore`, `StaffOnlyBlobAccess`, `BackupJob` as a hosted service), forces the database and the refresh key to be created at start-up, logs the set-up secret state (a secret under 32 characters is warned about and treated as unset), configures `ForwardedHeadersOptions` from `SyncOptions.TrustedProxies` (no hop limit: walked from the right through listed proxies) and adds `UseForwardedHeaders` only when a valid proxy address is configured (the middleware trusts everyone when its lists are empty); warns about each entry that is not an IP address, throws at start when entries were given but none is valid, and logs which client-address source is in effect; adds `AccessLogMiddleware`, maps the endpoints and runs. Declares `public partial class Program` for test hosting.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| Top-level statements | `args` | - | Service composition and startup as described. |
| `Program` (partial class) | - | - | Empty marker type for `WebApplicationFactory`. |

### SyncOptions.cs

`Olympus.SyncService/SyncOptions.cs` · 46 lines

Configuration section `Sync`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SyncOptions` (class) | - | - | Settings: `DataFolder` ("data"), `PasswordIterations` (600,000), `AccessTokenMinutes` (15), `RefreshTokenDays` (30), `MaxBlobBytes` (512 MB), `MinimumAppVersion` ("2.0.25"), `BackupIntervalHours` (24; 0 = off), `BackupsToKeep` (7), `SetupSecret` (null; required by `/admin/bootstrap`, at least 32 characters or it counts as unset), `TrustedProxies` (empty; proxies whose `X-Forwarded-For` is believed); constants `Section`, `MinSetupSecretLength` (32). No validation. |

## Olympus.SyncService/Accounts

| File | Lines |
|---|---|
| [AccessLevel.cs](#accesslevelcs) | 14 |
| [Account.cs](#accountcs) | 10 |
| [AccountStore.cs](#accountstorecs) | 105 |
| [LoginThrottle.cs](#loginthrottlecs) | 192 |
| [RefreshKey.cs](#refreshkeycs) | 49 |
| [TokenService.cs](#tokenservicecs) | 262 |

### AccessLevel.cs

`Olympus.SyncService/Accounts/AccessLevel.cs` · 14 lines

String constants of the three access levels the desktop app stores.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `AccessLevel` (static class) | - | - | Constants `Administrator`, `Physicist`, `Client`. |
| `AccessLevel.IsValid` | `level` (string?) | bool | True for one of the three names (no caller found). |
| `AccessLevel.IsStaff` | `level` | bool | True for Administrator or Physicist (may push and pull everything). |

### Account.cs

`Olympus.SyncService/Accounts/Account.cs` · 10 lines

Positional record of a sync account row.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Account` (record) | AccountUid, Username, PasswordHash, AccessLevel, PasswordChangeRequired, Disabled | - | A sync account as read from the `Accounts` table. |

### AccountStore.cs

`Olympus.SyncService/Accounts/AccountStore.cs` · 105 lines

SQLite access to the service's `Accounts` table (user name stored lower-cased and trimmed in `UsernameKey`, unique). Singleton; opens a connection per call.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `AccountStore` (ctor) | `db` (SqliteDatabase), `time` (TimeProvider) | - | Stores dependencies. |
| `AccountStore.Any` | - | bool | True when any account exists. |
| `AccountStore.Create` | `username`, `passwordHash`, `accessLevel`, `passwordChangeRequired` | Account? | Inserts an account; null when the user name is taken. |
| `AccountStore.CreateFirst` | `username`, `passwordHash`, `accessLevel` | Account? | Inserts only when the table is empty (check and insert in one statement); null otherwise. |
| `AccountStore.Insert` | as above plus `onlyIfEmpty` (bool) | Account? | `INSERT ... SELECT ... WHERE $checkEmpty = 0 OR NOT EXISTS(...)` with a new GUID uid and UTC time; returns null if no row was inserted or on a constraint error (SQLite code 19). |
| `AccountStore.FindByUsername` | `username` | Account? | Lookup by normalised key. |
| `AccountStore.FindByUid` | `accountUid` | Account? | Lookup by uid. |
| `AccountStore.SetPassword` | `accountUid`, `passwordHash` | void | Stores the hash and clears `PasswordChangeRequired`. |
| `AccountStore.SetDisabled` | `accountUid`, `disabled` | void | Sets the Disabled flag. |
| `AccountStore.Key` | `username` | string | Trim and lower-case invariant. |
| `AccountStore.Find` | `where` (SQL fragment), `value` | Account? | Shared single-row reader. |

### LoginThrottle.cs

`Olympus.SyncService/Accounts/LoginThrottle.cs` · 192 lines

In-memory back-off for password guessing (A09-02). Sliding 15-minute count: 5 attempts per account, 20 per client address; the next attempt is refused with 429 until a wait has passed. A separate per-key back-off level rises with each admitted attempt beyond the limit and falls to 0 only after 15 minutes with no attempt, so the wait after an attempt is 2^(level + 1) seconds capped at 300 (6th attempt waits 2 s, then 4, 8 ... 300) and a patient attacker stays at 300. Attempts are recorded when admitted (before the password is checked), so parallel guesses cannot pass and a correct password during a back-off is refused. When a map (default 50,000 keys) is full, free keys (under the limit, level 0, fewest attempts first) are dropped; held keys are never forgotten and, if nothing is free, a new key is refused with 429 (60 s). IPv6 counts per /64, IPv4-mapped IPv6 as IPv4. Declares `ThrottleDecision`, `ThrottleTicket` and `LoginThrottle`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `LoginThrottle` (ctor) | `time`, `maxTrackedKeys` (50,000) | - | Clock injected (`TimeProvider`). |
| `LoginThrottle.AccountKey` | `username` | string | Trimmed lower-case key, cut to 256 characters. |
| `LoginThrottle.AddressKey` | `address` (IPAddress?) | string | IPv4-mapped folded to IPv4; IPv6 cut to its /64; null gives "unknown". |
| `LoginThrottle.Admit` | `username`, `address` | ThrottleDecision | Refuses (retry seconds) while either key is in back-off or no room can be made for a new key, else records an attempt for both and returns a ticket. Unknown user names are tracked like real ones. |
| `LoginThrottle.Succeeded` | `ticket` | void | Clears the account's record (count and level) and removes that attempt from the address. |
| `LoginThrottle.TrackedAccounts` / `TrackedAddresses` | - | int | Number of keys held. |

### RefreshKey.cs

`Olympus.SyncService/Accounts/RefreshKey.cs` · 49 lines

The server's 32-byte secret for refresh-token chains (M09-5), stored in `refresh.key` in the data folder (owner-only mode on Unix) and created on first run.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `RefreshKey` (ctor) | `path` | - | Loads the key file, or creates it (also when it is missing or not 32 bytes). |
| `RefreshKey.Next` | `token` | string | `HMAC-SHA256(key, token)` in the same URL-safe form as other tokens: the refresh token that follows this one. |

### TokenService.cs

`Olympus.SyncService/Accounts/TokenService.cs` · 262 lines

Sign-in, devices and tokens. Access and refresh tokens are random 256-bit URL-safe values; only their SHA-256 hashes are stored (tables `Devices`, `AccessTokens`). Access tokens last `AccessTokenMinutes` (15), refresh tokens `RefreshTokenDays` (30, sliding, replaced at every refresh). Declares records `TokenPair`, `DeviceInfo`, `AuthContext`, `SignInResult` and enum `SignInStatus`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `TokenPair`, `DeviceInfo`, `AuthContext`, `SignInResult` (records), `SignInStatus` (enum Ok, BadCredentials, PasswordChangeRequired) | - | - | Result and data types. |
| `TokenService` (ctor) | `db`, `accounts`, `options`, `time`, `refreshKey` | - | Creates a dummy password hash (using `PasswordIterations`) so unknown-user sign-ins cost the same time. |
| `TokenService.DummyHash` | - | string | The dummy hash (internal, used by `/auth/password`). |
| `TokenService.SignIn` | `username`, `password`, `deviceName` | SignInResult | Verifies against the account or the dummy hash; bad credentials or disabled gives BadCredentials; a password-change flag gives PasswordChangeRequired; otherwise inserts a `Devices` row and issues tokens in one transaction. |
| `TokenService.Refresh` | `refreshToken` | TokenPair? | In one immediate-mode transaction finds the device by refresh hash; the new refresh token is `RefreshKey.Next` of the presented one and only its hash is stored. A token that matches nothing but whose successor matches a stored hash is a reuse: the device is revoked (M09-5), no grace, so two refreshes with the same token at once revoke it; made-up tokens revoke nothing. Null if unknown, revoked, expired, or the account is missing, disabled or must change password; issues a new access token. |
| `TokenService.FindByRefreshHash` | `connection`, `transaction`, `hash` | tuple? | Device row for a stored refresh hash. |
| `TokenService.Authenticate` | `accessToken` | AuthContext? | Joins `AccessTokens` and non-revoked `Devices`; null when unknown or expired or the account is disabled. |
| `TokenService.RevokeDevice` | `deviceUid` | bool | Marks the device revoked, deletes its access tokens; true when it exists. |
| `TokenService.RevokeInTransaction` | `connection`, `transaction`, `deviceUid` | bool | The revoke steps inside a caller's transaction (also used when a used refresh token is replayed). |
| `TokenService.RevokeOtherDevices` | `accountUid`, `keepDeviceUid` | void | Revokes every non-revoked device of the account except one. |
| `TokenService.ListDevices` | `accountUid` (string?) | IReadOnlyList<DeviceInfo> | Devices of one account or all, oldest first. |
| `TokenService.OwnerOf` | `deviceUid` | string? | Account uid owning the device (via `ListDevices(null)`). |
| `TokenService.IssueAccessToken` | `connection`, `transaction`, `deviceUid`, `refreshToken`, `refreshExpires`, `now` | TokenPair | Purges expired access tokens, inserts a new hashed one, returns the pair. |
| `TokenService.Execute` | `connection`, `transaction`, `sql`, `deviceUid` | int | Runs a `$device` (and `$now` when present) command. |
| `TokenService.Exists` | `connection`, `transaction`, `deviceUid` | bool | True when the device row exists. |
| `TokenService.NewToken` | - | string | 32 random bytes as URL-safe Base64 without padding. |
| `TokenService.Hash` | `token` | string | Upper-case hex SHA-256 of the token text. |

## Olympus.SyncService/Data

| File | Lines |
|---|---|
| [AccessLogStore.cs](#accesslogstorecs) | 61 |
| [IRowStore.cs](#irowstorecs) | 21 |
| [SqliteDatabase.cs](#sqlitedatabasecs) | 107 |
| [SqliteRowStore.cs](#sqliterowstorecs) | 65 |

### AccessLogStore.cs

`Olympus.SyncService/Data/AccessLogStore.cs` · 61 lines

Writes and reads the `AccessLog` table (who asked for what; never patient values). Declares the `AccessLogEntry` record and `AccessLogStore`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `AccessLogEntry` (record) | At, AccountUid, DeviceUid, Method, Path, Status, Tables, RowCount, PatientFieldsSent | - | One log line. |
| `AccessLogStore` (ctor) | `db` | - | Stores the database. |
| `AccessLogStore.Add` | `entry` | void | Inserts one row (synchronous). |
| `AccessLogStore.Recent` | `limit` (int) | IReadOnlyList<AccessLogEntry> | Newest entries first. |

### IRowStore.cs

`Olympus.SyncService/Data/IRowStore.cs` · 21 lines

Interface of the master store: sequence counter, health check and backup.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `IRowStore` (interface) | - | - | Storage contract; implemented by `SqliteRowStore`. |
| `IRowStore.AllocateSeq` | - | long | Next server sequence number, never reused. |
| `IRowStore.CurrentSeq` | - | long | Last number given out. |
| `IRowStore.IsHealthy` | - | bool | True when a simple query works. |
| `IRowStore.BackupTo` | `destinationFile` | void | Writes a consistent copy to a new file. |

### SqliteDatabase.cs

`Olympus.SyncService/Data/SqliteDatabase.cs` · 107 lines

The service's single SQLite file: connection string (pooling), per-connection `busy_timeout = 5000` and `foreign_keys = ON`, WAL journal mode and the schema (tables `ServerState`, `Accounts`, `Devices`, `AccessTokens`, `AccessLog`, `Blobs`; indexes on `Devices.RefreshHash` and `Devices.AccountUid`). Times are stored as fixed-width UTC text.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SqliteDatabase` (ctor) | `path` | - | Builds the connection string. |
| `SqliteDatabase.Path` / `TimeFormat` | - | - | File path; `yyyy-MM-dd'T'HH:mm:ss.fff'Z'`. |
| `SqliteDatabase.ToText` | `time` (DateTimeOffset) | string | UTC text in the fixed format. |
| `SqliteDatabase.FromText` | `text` | DateTimeOffset | Exact parse of that format as UTC (throws on any other format). |
| `SqliteDatabase.Open` | - | SqliteConnection | Opens a connection and sets the pragmas. |
| `SqliteDatabase.EnsureCreated` | - | void | Sets WAL mode and runs the `CREATE ... IF NOT EXISTS` schema, seeding the single `ServerState` row |

### SqliteRowStore.cs

`Olympus.SyncService/Data/SqliteRowStore.cs` · 65 lines

`IRowStore` on SQLite.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SqliteRowStore` (ctor) | `db` | - | Stores the database. |
| `SqliteRowStore.AllocateSeq` | - | long | In one transaction increments `ServerState.Seq` and reads it back. |
| `SqliteRowStore.CurrentSeq` | - | long | Reads `Seq`. |
| `SqliteRowStore.IsHealthy` | - | bool | `CurrentSeq` succeeds (SqliteException gives false). |
| `SqliteRowStore.BackupTo` | `destinationFile` | void | `VACUUM INTO` the file (fails if it exists). |

## Olympus.SyncService/Endpoints

| File | Lines |
|---|---|
| [AccessLogMiddleware.cs](#accesslogmiddlewarecs) | 163 |
| [RequestContext.cs](#requestcontextcs) | 13 |
| [SyncEndpoints.cs](#syncendpointscs) | 181 |

### AccessLogMiddleware.cs

`Olympus.SyncService/Endpoints/AccessLogMiddleware.cs` · 163 lines

ASP.NET middleware that, for every request except `/health`, reads the bearer token, stores the authenticated context in `HttpContext.Items`, runs the pipeline and writes one `AccessLog` row (method, path without query string, status, account and device; no bodies). Fails closed (A09-07, WP-71): the row is written before the first byte of the answer leaves; when it can't be written the answer is the standard error 500 `{"error":"access_log_unavailable"}` instead, nothing of the endpoint's answer or of the exception reaches the client, and the reason is logged (error level).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `AccessLogMiddleware` (ctor) | `next` | - | Stores the next delegate. |
| `AccessLogMiddleware.LogUnavailable` | - | `const string` | `access_log_unavailable`, the error code of the refused answer. |
| `AccessLogMiddleware.InvokeAsync` | `context`, `tokens`, `log`, `time`, `logger` | Task | Skips `/health`; authenticates the `Bearer` token (invalid tokens are ignored); puts an `AccessLogGate` over the response body, calls the pipeline, then completes the body (an answer with no body writes its row there); an endpoint exception writes the row as 500 (a failed write only logged) and is rethrown; the original body is put back. |
| `AccessLogGate` (private, Stream) | `inner`, `context`, `log`, `time`, `logger` | - | The body while the endpoint runs: the first write or flush writes the row with the status then set (`WriteRow`, once); when that fails it clears the endpoint's headers, sends the standard error to the real body and drops every later write. |

### RequestContext.cs

`Olympus.SyncService/Endpoints/RequestContext.cs` · 13 lines

Extension methods carrying the auth context through `HttpContext.Items`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `RequestContext.Auth` | `context` | AuthContext? | The context set by the middleware, or null. |
| `RequestContext.SetAuth` | `context`, `auth` | void | Stores it under key `olympus.auth`. |

### SyncEndpoints.cs

`Olympus.SyncService/Endpoints/SyncEndpoints.cs` · 211 lines

Declares the minimal-API routes and request records (`BootstrapRequest`, `LoginRequest`, `RefreshRequest`, `ChangePasswordRequest`, `ForcedPasswordRequest`, `FileCheckRequest`). Routes: `GET /health`; `POST /admin/bootstrap` (first administrator, once, with the `X-Setup-Secret` header); `POST /auth/login`, `/auth/password` (token-less forced change), `/auth/refresh`, `/auth/logout`; `GET /devices`, `DELETE /devices/{deviceUid}`; `POST /account/password`; `GET /sync/hello`, `POST /sync/push` and `GET /sync/pull` (both 501 stubs); `POST /files/check`, `PUT /files/{sha256}`, `GET /files/{sha256}` (blob store). Endpoint filters `SignedIn` (401) and `Staff` (403) guard the routes. Minimum password length is 8.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SyncEndpoints.MapSyncEndpoints` | `app` (WebApplication) | void | Registers all routes above. |
| `/health` handler | `store` | 200 `{status:ok}` or 503 | Uses `IRowStore.IsHealthy`. |
| `/admin/bootstrap` handler | request, context, accounts, options | 201 with accountUid, 400, 403 (`setup_disabled`, `invalid_setup_secret`) or 409 | Refuses when `SetupSecret` is unset, blank or under 32 characters (`setup_disabled`) or the header differs (constant-time compare of SHA-256 digests), then 409 once any account exists (before validation or hashing), then needs a user name and an 8+ character password and creates the first administrator once. |
| `/auth/login` handler | request, context, tokens, throttle | 200 tokens, 400, 401, 403 `password_change_required`, or 429 `too_many_attempts` with Retry-After | Asks `LoginThrottle.Admit` first (refused before the password is checked), then `TokenService.SignIn`; a right password clears the counter; blank device name becomes "Unnamed device". |
| `/auth/password` handler | request, context, accounts, tokens, throttle, options | 204, 400, 401 or 429 | Same back-off as login; verifies the current password (dummy hash for unknown users), stores a new hash, revokes every device. |
| `SyncEndpoints.SecretMatches` / `ClientAddress` / `TooManyAttempts` | - | - | Constant-time secret compare; the throttle key of the connection's (forwarded, if from a trusted proxy) address; the 429 answer with `Retry-After`. |
| `/auth/refresh` handler | request, tokens | 200, 400 or 401 | Swaps the refresh token. |
| `/auth/logout` handler | context, tokens | 204 | Revokes the caller's device. |
| `/devices` handler | context, tokens | list | Administrators see all devices, others their own; marks the current one. |
| `DELETE /devices/{deviceUid}` handler | `deviceUid`, context, tokens | 204 or 404 | Owner or administrator only; others get 404. |
| `/account/password` handler | request, context, accounts, tokens, options | 204, 400 or 403 | Verifies the current password, stores the new hash, revokes other devices. |
| `SyncEndpoints.MapSyncStubs` | `app` | void | `/sync/hello` (server time, minimum app version, account, seq) and the 501 push/pull stubs. |
| `SyncEndpoints.MapFiles` | `app` | void | `/files/check` (staff; up to 10,000 hashes; returns the missing ones), `PUT /files/{sha256}` (staff; size limit; 201 stored, 200 already stored, 413, 400), `GET /files/{sha256}` (access check; 404 hides missing and not allowed). |
| `SyncEndpoints.SignedIn` | filter context, `next` | ValueTask<object?> | 401 unless an auth context exists. |
| `SyncEndpoints.Staff` | filter context, `next` | ValueTask<object?> | 403 unless staff. |
| `SyncEndpoints.Error` | `status`, `code` | IResult | JSON `{error: code}`. |
| `SyncEndpoints.ToJson` | `pair` | object | Token pair as the response body. |

## Olympus.SyncService/Files

| File | Lines |
|---|---|
| [BlobStore.cs](#blobstorecs) | 103 |
| [IBlobAccess.cs](#iblobaccesscs) | 18 |

### BlobStore.cs

`Olympus.SyncService/Files/BlobStore.cs` · 103 lines

Content-addressed file store `blobs/ab/cd/<sha256>`; uploads go to a unique `.partial` file, are hashed while streaming, then renamed; a `Blobs` row (hash, size, time) is recorded after a successful store. Declares `BlobWriteStatus` (Stored, AlreadyStored, HashMismatch, TooLarge).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `BlobStore` (ctor) | `db`, `root`, `time` | - | Creates the root folder. |
| `BlobStore.IsValidHash` | `hash` | bool | 64 lowercase hex digits (generated regex). |
| `BlobStore.Exists` | `sha256` | bool | File exists. |
| `BlobStore.OpenRead` | `sha256` | Stream? | Async read stream, or null. |
| `BlobStore.Missing` | `hashes` | IReadOnlyList<string> | Distinct hashes with no file. |
| `BlobStore.WriteAsync` | `sha256`, `content` (Stream), `maxBytes`, `cancel` | Task<BlobWriteStatus> | Returns AlreadyStored if present; streams to a partial file counting bytes (TooLarge when over the cap), checks the SHA-256 (HashMismatch), renames (a lost race gives AlreadyStored), records the row; always deletes the partial file. |
| `BlobStore.Record` | `sha256`, `size` | void | Inserts the `Blobs` row if absent. |
| `BlobStore.PathFor` | `sha256` | string | `root/ab/cd/<hash>`. |
| `BlobStore.HashPattern` | - | Regex | `^[0-9a-f]{64}\z`. |

### IBlobAccess.cs

`Olympus.SyncService/Files/IBlobAccess.cs` · 18 lines

Download permission rule for blobs.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `IBlobAccess.CanRead` | `account`, `sha256` | bool | Contract for "may this account read this file". |
| `StaffOnlyBlobAccess` (class) | - | - | Stage 2a rule. |
| `StaffOnlyBlobAccess.CanRead` | `account`, `sha256` | bool | True for administrators and physicists, false for clients. |

## tools/FormFactorGen

| File | Lines |
|---|---|
| [Program.cs](#programcs-1) | 100 |

### Program.cs

`tools/FormFactorGen/Program.cs` · 100 lines

Command-line tool that regenerates `Olympus.Simulation/Resources/scattering-factors.bin` (Hubbell form factors F(x,Z) and scattering functions S(x,Z), Z 1-100) from xraylib's `FF.dat` and `SF.dat`. Usage: `--data <dir> --date yyyy-MM-dd --out <file>`. Top-level statement calls `Cli.Run`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| Top-level statement | `args` | exit code | Runs `Cli.Run` with the console writers. |
| `Cli.SourceTag` | - | string | Fixed provenance text written into the file header. |
| `Cli.Run` | `args`, `output`, `error` | int | Parses `--name value` pairs, checks the date format, reads the two files, calls `Generator.Run`; ArgumentException, IOException, InvalidDataException or FormatException print usage and return 1. |
| `Cli.Run.Required` (local) | `key` | string | Returns the argument or throws ArgumentException. |
| `Generator.MaxZ` | - | 100 | Element count limit. |
| `Generator.Run` | `ffText`, `sfText`, `date`, `outFile`, `log` | string - payload SHA-256 hex | Parses both files, builds one `ScatteringFactorRecord` per element up to the smaller count (max 100), logs node counts, writes the binary through `ScatteringFactorFormat.Write`, writes `<out>.sha256`. |
| `Generator.ParseBlocks` | `text`, `name` | list of (X[], Y[]) | Splits tokens into element blocks (count then `x y d2y` triples); drops nodes whose x does not strictly increase; throws InvalidDataException for a bad count or truncated file. |

## tools/IrStrengthCal

| File | Lines |
|---|---|
| [Program.cs](#programcs-2) | 57 |
| [StrengthTableGenerator.cs](#strengthtablegeneratorcs) | 171 |
| [StrengthTableGenerator.Fit.cs](#strengthtablegeneratorfitcs) | 222 |

### Program.cs

`tools/IrStrengthCal/Program.cs` · 57 lines

Command-line front end of the iterative-reconstruction strength calibration tool that regenerates `Olympus.Simulation/Resources/kernels/ir-strength.json`. Modes: full calibration (`--out`, optional `--threads`, `--unit`, `--groups`, `--profile safire|admire`, `--merge`) or `--refit <table.json> --out <file>`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| Top-level statement | `args` | exit code | Runs `Cli.Run`. |
| `Cli.Run` | `args`, `output`, `error` | int | Parses arguments, runs the generator or the refit; selected exceptions print the usage and return 1. |
| `Cli.ParseArgs` | `args` | (GeneratorOptions, string? RefitFrom) | Reads `--name value` pairs; requires `--out`; threads (0 = all cores, negative rejected); group list; profile (SAFIRE-style default, ADMIRE-style, unknown throws); unit (default `generic-ct-64@1`); merge path; refit path. |

### StrengthTableGenerator.cs

`tools/IrStrengthCal/StrengthTableGenerator.cs` · 171 lines

The solving half of the generator: options, grid planning, calibration of kernels, parallel solving of each grid point, writing the JSON and printing the checks.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `GeneratorOptions` (record) | OutputPath, Unit, Threads, Settings, Groups, WireCheck, Profile, MergeWith | - | Run options; `DefaultUnit` "generic-ct-64@1". |
| `GroupSpec` (record) | Group, Shapes, Family, SharpFamily | - | A shape group of the grid and its kernel families. |
| `PlannedPoint` (record) | Group, Kernel, GridRho50LpPerCm, PixelMm | - | One planned grid point. |
| `StrengthTableGenerator.SafireTargets` | - | double[] | The SAFIRE targets (no caller). |
| `StrengthTableGenerator.AllGroups` | - | GroupSpec[] | regular, fine-noise, vascular-lung, quantitative. |
| `StrengthTableGenerator.Run` | `options`, `log` | IrStrengthTable | Builds the water phantom (ADMIRE uses `AdmireNoiseProbe`), plans and calibrates kernels, solves every point in parallel (finest pixels first), assembles (merging if requested), verifies the JSON reads back, writes it, prints checks. |
| `StrengthTableGenerator.RunRefit` | `inputPath`, `outputPath`, `log` | IrStrengthTable | Reads a table, marks limited points on the default unit, refits and writes it. |
| `StrengthTableGenerator.WriteChecks` | `table`, `log` | void | Logs the points left out of the fit and the leave-one-out results. |
| `StrengthTableGenerator.SolvePoint` | `spec`, `p`, `k`, `phantom`, `settings`, `result` (out) | string - log line | Solves kappa for S1-S5 by bisection; returns the point via `result` (null when the engine refuses the kernel or a target is out of reach, caught InvalidOperationException). |
| `StrengthTableGenerator.Plan` | `groups`, `settings` | List<PlannedPoint> | For every group and grid rho50 picks the whole-number kernel index whose target rho50 is nearest (in log), switching to the sharp family at its first index, and crosses it with the pixel sizes. |
| `StrengthTableGenerator.TargetOf` | `family`, `index` | double | Target rho50 (lp/cm) of a kernel. |
| `StrengthTableGenerator.Calibrate` | `names`, `system`, `wireCheck`, `threads` | Dictionary<string,KernelCalibration> | Calibrates each distinct kernel in parallel (wire check or analytic). |
| `StrengthTableGenerator.Round` | `v` | double | Rounds to 6 significant digits. |

### StrengthTableGenerator.Fit.cs

`tools/IrStrengthCal/StrengthTableGenerator.Fit.cs` · 222 lines

The fit and check half of the generator (partial class `StrengthTableGenerator`) plus `ProfileSpec`. For each shape group and strength S1-S5 it fits ln(kappa x Ni) as a quadratic in rho50 x pixel and pixel size over the usable grid points, fits a separate "limited kernel" model for kernels the engine limits to the pixel Nyquist frequency, and runs leave-one-out checks against the target noise ratios.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ProfileSpec` (record) | Profile, Targets, TargetsSource, RowsCombined, SubSlicesCombined | - | Per-profile calibration targets and provenance. |
| `ProfileSpec.Safire` / `Admire` | - | ProfileSpec | SAFIRE-style targets 0.89-0.46 (von Falck 2013) and ADMIRE-style 0.90-0.47 (Muti 2023, 4 sub-slices). |
| `ProfileSpec.For` | `profile` | ProfileSpec | Admire for AdmireStyle, otherwise Safire. |
| `StrengthTableGenerator.MaxFittedRho50TimesPixel` / `MaxIdentityError` | - | double | Fit eligibility limits (pixel-limited threshold; identity error 0.01). |
| `StrengthTableGenerator.Assemble` | `spec`, `groups`, `plan`, `results`, `settings`, `system`, `mergeWith` | IrStrengthTable | Builds one profile entry from the solved points and merges it with the other profiles of an existing table. |
| `StrengthTableGenerator.Refit` | `existing` | IrStrengthTable | Re-fits every profile from its stored grid points. |
| `StrengthTableGenerator.Table` | `profiles` | IrStrengthTable | Wraps profiles with schema version, name "ir-strength" and description. |
| `StrengthTableGenerator.ExclusionOf` | `p` (point), `profile` | string? | Reason a point is left out of the main fit (limited, rho50 x pixel too high, SAFIRE identity error), else null. |
| `StrengthTableGenerator.AssembleProfile` | `spec`, `groups`, `settings`, `unitKey` | IrStrengthProfileTable | Marks exclusions, fits each strength (`IrStrengthFit.Fit`, rounded), fits the limited-kernel model, runs both leave-one-out checks; throws InvalidOperationException when a group has no fittable point. |
| `StrengthTableGenerator.Rows` / `Phi` | group, points, strength, form / group, point, form | rows / double[] | Regression rows (basis, ln(kappa x Ni)) and the basis of one point. |
| `StrengthTableGenerator.LeaveOneOut` | `g`, `points`, `form`, `targets` | IrStrengthGroupCheck | For each strength and point predicts kappa from the other points and measures the resulting noise-ratio error against the target on the point's own curve; returns max and RMS error and the worst point. |
| `StrengthTableGenerator.FitLimited` | `g`, `limited`, `strengths` | IrLimitedFit? | Fits the limited-kernel model; null when too few points, fewer than two pixel sizes, or the fit is under-determined. |
| `StrengthTableGenerator.LimitedRows` / `LimitedPhi` | as above | rows / double[] | Regression rows and basis for the limited fit. |
| `StrengthTableGenerator.LeaveOneOutLimited` | `g`, `points`, `targets` | IrStrengthGroupCheck | The same check for the limited fit (group name "<group> limited"). |
| `StrengthTableGenerator.MarkLimited` | `table`, `unit` | IrStrengthTable | Recomputes the `Limited` flag and kernel aim rho50 of every point for a table written before they existed; throws InvalidDataException when the unit is not the calibrated one. |
| `StrengthTableGenerator.MarkLimited.K` (local) | `name` | KernelCalibration | Caches `KernelCalibrator.Analytic` per kernel name. |
| `StrengthTableGenerator.RatioOnCurve` | `p`, `kappa` | double | Noise ratio at a kappa by piecewise-linear interpolation through (0, ratio at zero) and the point's (kappa, ratio) pairs, extrapolated linearly. |

## tools/XsecGen

| File | Lines |
|---|---|
| [MuEnTable.cs](#muentablecs) | 49 |
| [Program.cs](#programcs-3) | 61 |
| [TableGenerator.cs](#tablegeneratorcs) | 122 |
| [XcomElementFile.cs](#xcomelementfilecs) | 118 |
| [XcomEvaluator.cs](#xcomevaluatorcs) | 140 |

### MuEnTable.cs

`tools/XsecGen/MuEnTable.cs` · 49 lines

Parser for one NIST NISTIR 5632 element web page, extracting energies (keV) and mu_en/rho (cm2/g) from the `<PRE>` block up to a maximum energy.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `MuEnTable.Row` | - | Regex | Matches a row with optional shell label, energy, mu/rho and mu_en/rho. |
| `MuEnTable.Parse` | `html`, `name`, `maxKeV` | (double[] EnergyKeV, double[] MuEn) | Reads matching rows until the energy exceeds the maximum; an edge row (shell label) must repeat the previous energy and a repeated energy must be labelled, else InvalidDataException; fewer than 25 rows throws (layout changed). |

### Program.cs

`tools/XsecGen/Program.cs` · 61 lines

Command-line front end of XsecGen, which regenerates `Olympus.Simulation/Resources/xcom.bin` from NIST XCOM 3.1 data files (`MDATX3.nnn`, `ATWTS.DAT`) and optionally NISTIR 5632 mu_en pages.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| Top-level statement | `args` | exit code | Runs `Cli.Run`. |
| `Cli.Run` | `args`, `output`, `error` | int | Parses arguments and runs `TableGenerator`; ArgumentException, IOException, InvalidDataException, FormatException print usage and return 1. |
| `Cli.ParseArgs` | `args` | GeneratorOptions | Reads pairs; requires `--xcom`, `--out`, `--date`; optional `--muen`, `--z` (default 1-100). |
| `Cli.ParseArgs.Required` (local) | `key` | string | Argument or ArgumentException. |
| `Cli.ParseZ` | `spec` | int[] | Parses comma lists and ranges (`1-100`, `1,8,82`), checks 1 to 100, returns distinct atomic numbers. |

### TableGenerator.cs

`tools/XsecGen/TableGenerator.cs` · 122 lines

Builds `xcom.bin`: per element, cross sections (coherent, incoherent, photoelectric; converted from barns/atom to cm2/g) on a 100-points-per-decade log grid from 1 to 1000 keV plus every XCOM node and both sides of each absorption edge, with optional mu_en/rho from NISTIR 5632 for Z up to 92.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `GeneratorOptions` (record) | XcomDirectory, MuEnDirectory, OutputFile, GenerationDate, AtomicNumbers | - | Run options. |
| `TableGenerator.Run` | `o`, `log` | string - SHA-256 hex | Validates the date, reads atomic weights, builds each element (checking the file's Z), writes the binary and the `.sha256` file. |
| `TableGenerator.ReadMuEn` | `dir`, `z` | (energy, muEn)? | Reads `zNN.html` when a mu_en directory is given and Z is at most 92. |
| `TableGenerator.BuildElement` | `f` (XcomElementFile), `atomicWeight`, `muEn` | ElementRecord | Edge rows (below and above) from XCOM's own entries, node rows (skipping the edge entries), dense-grid rows from `XcomEvaluator` that are not within 0.2 % of a node/edge, stable sort by energy, conversion to cm2/g (float). |

### XcomElementFile.cs

`tools/XsecGen/XcomElementFile.cs` · 118 lines

Parser for one XCOM 3.1 element data file and for `ATWTS.DAT`. Declares `XcomElementFile` (Z, edge indices/shells/energies, energy grid in eV, coherent, incoherent and photoelectric cross sections in barns/atom, subshell tables), its private `TokenReader`, and `AtomicWeights`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `XcomElementFile` (record) | Z, EdgeIndex, EdgeShell, EdgeEnergyEv, EnergyEv, Coherent, Incoherent, Photoelectric, SubshellEnergyMeV, SubshellPhotoelectric | - | Parsed element file. |
| `XcomElementFile.Parse` | `text`, `name` | XcomElementFile | Cuts at a DOS Ctrl-Z, reads the header, edge data, cross-section columns, pair-production columns (ignored) and subshell segments; rejects trailing data, energies that do not increase (except an edge pair printed as one value), and edge indices that do not match the grid (1e-3 tolerance). |
| `TokenReader` (private class) | `text`, `name` | - | Whitespace-token reader with `AtEnd`, `Next`, `Int`, `Double`, `Ints`, `Doubles`, `Words` (edge labels must start with a letter); throws InvalidDataException when the file ends early. |
| `AtomicWeights.Count` | - | 100 | Elements in ATWTS.DAT. |
| `AtomicWeights.Parse` | `text` | double[] | Reads the Fortran DATA list between slashes (values start on the line after the `DATA` line, data from column 7), requires exactly 100 values; index 0 is Z=1. |

### XcomEvaluator.cs

`tools/XsecGen/XcomEvaluator.cs` · 140 lines

Evaluates an element's cross sections at any energy the way XCOM.f does for "additional energies": natural cubic spline in log-log for scattering (grid without below-edge entries), the same for photoelectric above the K edge, and log-log linear interpolation in the per-subshell tables below it. Declares `XcomEvaluator` and its nested `Spline`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `XcomEvaluator` (ctor) | `f` | - | Builds the scattering splines (below-edge entries dropped, descending log energy), the above-K photoelectric spline and the ascending edge list; checks subshell table count equals edge count. |
| `XcomEvaluator.Coherent` / `Incoherent` | `ev` (eV) | double (barns/atom) | exp of the spline value at ln(energy). |
| `XcomEvaluator.Photoelectric` | `ev` | double | Above-K spline at or above the highest edge (or when there are no edges), else interpolates the subshell segment below the next edge. |
| `XcomEvaluator.Blin` | `s`, `x`, `y` | double | XCOM.f BLIN linear interpolation on an ascending or descending grid, extrapolating from the end segments. |
| `Spline` (nested class) ctor | `x`, `f` | - | Port of XCOM.f SCOF (natural spline, kept 1-based for line-by-line checking); needs at least three points. |
| `Spline.Evaluate` | `s` | double | Evaluates the cubic polynomial of the located segment (extrapolates with the end polynomials). |
| `Spline.Locate` | `s`, `x` | int | 0-based segment index (works for descending grids; end segments outside the grid; binary search with BSPOL tie rules). |

