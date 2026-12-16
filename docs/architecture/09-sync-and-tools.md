# Sync service, sync contracts and tools

Part of the [Olympus architecture](../../architecture.md) file and function reference (§14). Written from the source at commit `0d8c37f` (version 2.9.3) on 20 November 2026.

The shared sync contracts, the ASP.NET Core sync service (accounts, endpoints, row and file storage, backup job) and the data generators under `tools/`.

Every file has an overview and a table of its members with inputs, outputs and behaviour. Views (`.axaml`) list their regions and controls instead.

## Contents

- [Olympus.Sync.Contracts](#olympussynccontracts) (8 files)
- [Olympus.SyncService](#olympussyncservice) (4 files)
- [Olympus.SyncService/Accounts](#olympussyncserviceaccounts) (6 files)
- [Olympus.SyncService/Data](#olympussyncservicedata) (4 files)
- [Olympus.SyncService/Endpoints](#olympussyncserviceendpoints) (3 files)
- [Olympus.SyncService/Files](#olympussyncservicefiles) (3 files)
- [Olympus.SyncService/Sync](#olympussyncservicesync) (5 files)
- [Olympus.Browser](#olympusbrowser) (by folder)
- [Olympus.Look](#olympuslook) (by folder)
- [tools/FormFactorGen](#toolsformfactorgen) (1 files)
- [tools/IrStrengthCal](#toolsirstrengthcal) (3 files)
- [tools/XsecGen](#toolsxsecgen) (5 files)

## Olympus.Sync.Contracts

| File | Lines |
|---|---|
| [ConflictResolver.cs](#conflictresolvercs) | 157 |
| [PasswordHasher.cs](#passwordhashercs) | 101 |
| [RowPredicate.cs](#rowpredicatecs) | 242 |
| [SyncJsonPath.cs](#syncjsonpathcs) | 71 |
| [SyncPayload.cs](#syncpayloadcs) | 101 |
| [SyncSchema.cs](#syncschemacs) | 512 |
| [SyncUid.cs](#syncuidcs) | 41 |
| [SyncWire.cs](#syncwirecs) | 99 |

### ConflictResolver.cs

`Olympus.Sync.Contracts/ConflictResolver.cs` · 157 lines

The pure conflict rules of design OLY-19 §8: whole-record last write wins, with the append-only, insert-only and lifecycle exceptions. The service checks access, catalogue versions, parents and natural keys first; this class decides only between the incoming change and the stored version. Also declares the records `StoredRecord`, `IncomingRecord`, `Resolution` and `DeleteMember`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `StoredRecord` (record) | Seq, Deleted, ChangedAt, Payload, PayloadHash | - | The server's current version of a record. |
| `IncomingRecord` (record) | BaseSeq, ChangedAt, Payload, PayloadHash, InsertOnly | - | An incoming upsert, after merging it into the stored payload. |
| `Resolution` (record) | Status, Reason, Unchanged, Restores, Overwrites | - | The answer; `Accept`, `NoChange`, `Lose` and `Reject(reason)` are the usual values. |
| `DeleteMember` (record) | Table, Uid, BaseSeq, Stored | - | One member of a delete group, with the server's version of it. |
| `ConflictResolver.MaxClockLead` | - | TimeSpan | Five minutes: how far ahead of the server clock a change time may be. |
| `ConflictResolver.ClampChangedAt` | `changedAt`, `serverNow` | DateTimeOffset | Replaces a time more than `MaxClockLead` ahead with the server time, then cuts it to milliseconds. |
| `ConflictResolver.Milliseconds` | `t` | DateTimeOffset | UTC, cut to whole milliseconds. |
| `ConflictResolver.IsLocked` | `table`, `payload` | bool | True when the table has a lock predicate and the payload's root meets it. |
| `ConflictResolver.VersionOf` | `table`, `payload` | long | The record's version column; 1 when absent. |
| `ConflictResolver.ResolveUpsert` | `table`, `incoming`, `stored` | Resolution | Decides an upsert: a new record is accepted; insert-only never overwrites; an edit beats a delete and restores its group; an identical payload is unchanged; a lifecycle-only edit of a locked row is an ordinary edit; append-only and locked rows lose or are rejected; the rest use last write wins. |
| `ConflictResolver.ResolveDeleteGroup` | `members`, `liveDescendantsOutsideGroup` | Resolution | Accepts a delete group only when its live members are unchanged, it covers every live descendant and no locked record refuses deletion; a group with no live member is unchanged. |

### PasswordHasher.cs

`Olympus.Sync.Contracts/PasswordHasher.cs` · 101 lines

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

### RowPredicate.cs

`Olympus.Sync.Contracts/RowPredicate.cs` · 242 lines

A row condition from the catalogue (a lock predicate or a client row filter), checked against a JSON payload where SQL cannot run. The language is the small part of SQL the catalogue uses (`IS [NOT] NULL`, equality, `IN`, `AND`, `OR`, brackets, `1 = 1`, `1 = 0`) plus `Col>Table` links, which hold when the linked row is visible to the client. Anything outside that language is rejected when the catalogue loads.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `RowPredicate.Parse` | `text` | RowPredicate | Parses a condition once and caches it by its text. |
| `RowPredicate.Text` | - | string | The condition as written in the catalogue. |
| `RowPredicate.LinkTerms` | - | IReadOnlyList<(string Column, string Table)> | The `Col>Table` terms the row's visibility depends on. |
| `RowPredicate.Matches` | `row`, `linkVisible` (optional) | bool | Evaluates the condition on a row; `linkVisible` answers whether a linked row is visible to the client. |
| `RowPredicate.ToString` | - | string | The condition text. |

### SyncJsonPath.cs

`Olympus.Sync.Contracts/SyncJsonPath.cs` · 71 lines

Reads the file paths a `ColumnKind.JsonPaths` column declares (D145, design F12): `$.A.B`, `$.Items[*].ImagePath` (each array element), `$.FloorplanData|$.UnderlayPath` (JSON inside a string).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SyncJsonPath.Values` | `json`, `path` | IReadOnlyList<string> | The string values the path names; missing, null and non-string values are skipped, text that isn't JSON names none; a malformed path throws FormatException. |

### SyncPayload.cs

`Olympus.Sync.Contracts/SyncPayload.cs` · 101 lines

A record's payload as the sync service stores it: the root's synced columns in `row` and its aggregate children in `children`, in one canonical form that both sides hash (§6.2).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SyncPayload.Compose` | `table`, `row`, `children` | JsonObject | Builds `{"row", "children"}`; an aggregate root always holds one array per child table. |
| `SyncPayload.Row` | `payload` | JsonObject | The `row` part (empty when absent). |
| `SyncPayload.Children` | `payload` | JsonObject? | The `children` part, or null. |
| `SyncPayload.Merge` | `table`, `stored`, `row`, `children` | JsonObject | Merges an incoming row and its children into the stored payload (partial rows, §6.2). |
| `SyncPayload.Canonical` | `node` | string | The canonical JSON text of a node. |
| `SyncPayload.Hash` | `node` | string | Hash of the canonical text, used for the no-op filter and the unchanged-payload check. |
| `SyncPayload.LinkUid` | `row`, `column` | string? | The Uid inside a link column (`{"uid": ...}`). |
| `SyncPayload.Integer` | `row`, `column` | long? | An integer column's value. |

### SyncSchema.cs

`Olympus.Sync.Contracts/SyncSchema.cs` · 512 lines

The shared sync catalogue (design OLY-19): every table and every column classified, so the app can generate Uid columns/triggers and the service can derive access, site paths, natural keys and lock rules. Declares enums `SyncGroup` (A locked, B editable, C append-only, D accounts, E local with synced keys), `ColumnKind`, `PushLevel`, records `ColumnDef` and `TableDef`, and static `SyncSchema` (catalogue version 11, built once into a frozen dictionary). Columns are written in a compact one-word-per-column syntax (`ID#` local key, `Col>Table` link, `Col>?Table` optional link, `Col*pattern` embedded link, `Col@rule` path, `Col!` local only, `Col~` derived, `Col^year` transform, `Col$admin` admin-only). Children (for example `TestResults`, `TestSessionInstruments`) have no Uid and follow their root's group. Pure data; no IO.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SyncGroup`, `ColumnKind`, `PushLevel` (enums) | - | - | Conflict-rule groups; column kinds (LocalKey, Uid, Synced, Link, EmbeddedLink, Path, JsonPaths, LocalOnly, Derived); push levels (Everyone, AdministratorOnly). |
| `ColumnDef` (record) | Name, Kind, Target, Optional, Rule, Placeholder, Transform, Push, JsonPaths | - | One classified column; `JsonPaths` lists the file paths inside a `JsonPaths` column's JSON (D145). |
| `TableDef` (record) | Name, Group, Columns, Parent, ParentColumn, SortKey, NaturalKey, SitePath, LockPredicate, VersionColumn, LocalOnlyRows, HasUid, ClientCanPush, UidBeforeSync, SyncedKeys, Note, ClientRows, RefuseLockedDelete, Owner, LifecycleColumns | - | One catalogue table; `IsChild`, `IsRecord` (has Uid and no parent). |
| `TableDef.Lock` / `TableDef.ClientFilter` | - | RowPredicate? | The parsed `LockPredicate` (the record is locked when it matches) and `ClientRows` (the client row filter); null when absent. |
| `TableDef.ParentLink` | - | ColumnDef? | The link that names the record a row belongs to for delete groups and restores (§8.4). |
| `TableDef.HasOwner` / `TableDef.IsLifecycleColumn` | `column` (second only) | bool | True when an `Owner` column is set; true for a column listed in `LifecycleColumns`. |
| `TableDef.Column` | `name` | ColumnDef? | Case-insensitive column lookup. |
| `TableDef.LocalKeyColumn` | - | string? | Name of the LocalKey column. |
| `SyncSchema.Version` / `LocalTablePrefix` / `UidColumn` | - | - | Catalogue version 11 (11: client row filters (`ClientRows`, `Owner`), `RefuseLockedDelete` on signed sessions and verifications, lock predicates of the draftable group C tables, D147; 10: `ShieldingDesigns` group A, JSON path columns, photo rules with the 8-hex suffix, D145; 9: `ReleaseItemTemplates`, D141; 8: `TestSessions.FormulaRules`, WP-69, and `Users.Password` / `PasswordResetFlag` local only, WP-73; 7: `QcChecks.WorkingDays`); "Sync" prefix of local bookkeeping tables, "Uid". |
| `SyncSchema.Tables` / `Find` | `table` | list / TableDef? | All tables; case-insensitive lookup. |
| `SyncSchema.IsLocalTable` | `table` | bool | Starts with "Sync" and is not catalogued. |
| `SyncSchema.MinimumPushVersion` | `table` | int | The lowest catalogue version an installation may push an aggregate with (1 unless raised: 5 for `ImageSeries`, 9 for `Releases`). |
| `NewerColumns.LeaveOutUnknown` | table, row, pulledWith | - | Takes the empty values of columns newer than the last full pull out of a row to send; add a line for every new column of an existing table. |
| `SyncSchema.ChildrenOf` | `table` | IReadOnlyList<TableDef> | The aggregate children of a root, in catalogue order. |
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

### SyncWire.cs

`Olympus.Sync.Contracts/SyncWire.cs` · 99 lines

Wire types of `POST /sync/push` and `GET /sync/pull` (§6.2, §6.3): the request and answer records, the change operations, statuses and reasons.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SyncOp` (static class) | - | - | Operation names `Upsert` and `Delete`. |
| `PushRequest` (record) | BatchId, CatalogueVersion, Changes | - | Push body; at most 200 upserts and 2000 delete markers per batch. |
| `PushChange` (record) | Table, Uid, Op, BaseSeq, ChangedAt, Row, Children, ParentUid, InsertOnly | - | One change; a delete sends only its marker. |
| `ChangeStatus` (static class) | - | - | Constants `Accepted`, `Lost`, `Rejected`, `Skipped` and `Retry`. |
| `ChangeReason` (static class) | - | - | Constants giving why a change was lost, rejected or skipped. |
| `ChangeResult` (record) | Uid, Status, Seq, Reason, Payload, Restored, OtherUid | - | The answer to one change. |
| `PushResponse` (record) | BatchId, Results | - | The push answer, one result per change. |
| `PulledChange` (record) | Table, Uid, Seq, Op, ChangedAt, ChangedBy, Row, Children | - | One change in a pull page; a delete carries no payload. |
| `PullResponse` (record) | Changes, More, LastSeq | - | The pull answer, in Seq order; `More` when the page is full. |

## Olympus.SyncService

| File | Lines |
|---|---|
| [BackupJob.cs](#backupjobcs) | 104 |
| [DataPaths.cs](#datapathscs) | 22 |
| [Program.cs](#programcs) | 90 |
| [SyncOptions.cs](#syncoptionscs) | 52 |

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

`Olympus.SyncService/Program.cs` · 90 lines

Entry point: binds `SyncOptions`, registers singletons (`TimeProvider`, `DataPaths`, `SqliteDatabase` created with `EnsureCreated`, `IRowStore`, `AccountStore`, `RefreshKey`, `TokenService`, `LoginThrottle`, `AccessLogStore`, `BlobStore`, `ClientScopes`, `PushService`, `PullService`, `IBlobAccess` (as `RowStoreBlobAccess`), `BackupJob` and `BlobCleanupJob` (D203) as hosted services), forces the database and the refresh key to be created at start-up, logs the set-up secret state (a secret under 32 characters is warned about and treated as unset), configures `ForwardedHeadersOptions` from `SyncOptions.TrustedProxies` (no hop limit: walked from the right through listed proxies) and adds `UseForwardedHeaders` only when a valid proxy address is configured (the middleware trusts everyone when its lists are empty); warns about each entry that is not an IP address, throws at start when entries were given but none is valid, and logs which client-address source is in effect; adds `AccessLogMiddleware`, then `PushSizeLimitMiddleware` (D211), maps the endpoints and runs. Declares `public partial class Program` for test hosting.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| Top-level statements | `args` | - | Service composition and startup as described. |
| `Program` (partial class) | - | - | Empty marker type for `WebApplicationFactory`. |

### SyncOptions.cs

`Olympus.SyncService/SyncOptions.cs` · 52 lines

Configuration section `Sync`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SyncOptions` (class) | - | - | Settings: `DataFolder` ("data"), `PasswordIterations` (600,000), `AccessTokenMinutes` (15), `RefreshTokenDays` (30), `MaxBlobBytes` (512 MB), `MaxPushBytes` (32 MB; the `/sync/push` body cap, D211), `MinimumAppVersion` ("2.76.0": suites in file format 6, D308), `BackupIntervalHours` (24; 0 = off), `BackupsToKeep` (7), `UnreferencedFileDays` (90; 0 = off; D203), `SetupSecret` (null; required by `/admin/bootstrap`, at least 32 characters or it counts as unset), `TrustedProxies` (empty; proxies whose `X-Forwarded-For` is believed), `RequireEncryptedInstallations` (false since D334; true refuses a sign-in whose installation does not report an encrypted database), `BrowserOrigins` (empty; page origins allowed to call the service across origins, CORS), `BrowserAppFolder` (unset: `browser` beside the service files; the browser client served at `/app/`); constants `Section`, `MinSetupSecretLength` (32). No validation. |

## Olympus.SyncService/Accounts

| File | Lines |
|---|---|
| [AccessLevel.cs](#accesslevelcs) | 14 |
| [Account.cs](#accountcs) | 16 |
| [AccountStore.cs](#accountstorecs) | 130 |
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

`Olympus.SyncService/Accounts/Account.cs` · 16 lines

Positional record of a sync account row.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `Account` (record) | AccountUid, Username, PasswordHash, AccessLevel, PasswordChangeRequired, Disabled, UserUid, ScopeResetRequired | - | A sync account as read from the `Accounts` table. `UserUid` is its synced `Users` record (null for the bootstrap administrator before the founding upload); `ScopeResetRequired` makes a client account pull its whole scope again. |

### AccountStore.cs

`Olympus.SyncService/Accounts/AccountStore.cs` · 130 lines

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
| `AccountStore.FindByUserUid` | `userUid` | Account? | Account of a synced `Users` record. |
| `AccountStore.SetTemporaryPassword` | `accountUid`, `passwordHash` | void | Stores an administrator's temporary password; the account must choose a new one at its next sign-in. |
| `AccountStore.ClearScopeReset` | `accountUid` | void | Clears the scope-reset flag once the client account has started pulling its whole scope. |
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
| [IRowStore.cs](#irowstorecs) | 139 |
| [SqliteDatabase.cs](#sqlitedatabasecs) | 198 |
| [SqliteRowStore.cs](#sqliterowstorecs) | 318 |

### AccessLogStore.cs

`Olympus.SyncService/Data/AccessLogStore.cs` · 61 lines

Writes and reads the `AccessLog` table (who asked for what; never patient values). Declares the `AccessLogEntry` record and `AccessLogStore`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `AccessLogEntry` (record) | At, AccountUid, DeviceUid, Method, Path, Status, Tables, RowCount, PatientFieldsSent, Refused (optional) | - | One log line. `Refused`: changes of a push refused as forbidden (column added by `EnsureColumn`; D211). |
| `AccessLogStore` (ctor) | `db` | - | Stores the database. |
| `AccessLogStore.Add` | `entry` | void | Inserts one row (synchronous). |
| `AccessLogStore.Recent` | `limit` (int) | IReadOnlyList<AccessLogEntry> | Newest entries first. |

### IRowStore.cs

`Olympus.SyncService/Data/IRowStore.cs` · 139 lines

Interface of the master store: sequence counter, health check, backup, the serialised write transaction, and the rows with their conflicts and batches. Also declares the records `StoredRow`, `RowScope` and `ConflictEntry` and the interface `IRowWriter`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `IRowStore` (interface) | - | - | Storage contract; implemented by `SqliteRowStore`. |
| `IRowStore.AllocateSeq` | - | long | Next server sequence number, never reused. |
| `IRowStore.CurrentSeq` | - | long | Last number given out. |
| `IRowStore.IsHealthy` | - | bool | True when a simple query works. |
| `IRowStore.BackupTo` | `destinationFile` | void | Writes a consistent copy to a new file. |
| `StoredRow` (record) | Table, Uid, Seq, SiteUid, ParentUid, OwnerUid, VisibleVia, NaturalKey, ClientVisible, Deleted, DeleteGroup, PayloadHash, Payload, ChangedAt, DeviceChangedAt, ChangedBy, DeviceUid | - | The latest version of a record, with the columns the service derives on push. |
| `RowScope` (record) | SiteUids, SiteTables, GlobalTables, OwnerUid | - | What a client account may pull; a null scope means everything (staff). |
| `ConflictEntry` (record) | At, Table, Uid, Kind, WinnerSeq, WinnerChangedBy, WinnerDeviceUid, LoserPayload, LoserChangedAt, LoserChangedBy, LoserDeviceUid | - | A recorded sync conflict: who lost what to which version. |
| `IRowStore.BeginWrite` | - | IRowWriter | Starts the one write transaction at a time (pushes are serialised); blocks until the previous writer has finished. |
| `IRowStore.Find` | `uid` | StoredRow? | The record, live or deleted, or null. |
| `IRowStore.ReadAfter` | `after`, `limit`, `scope` | IReadOnlyList<StoredRow> | Rows after a Seq, in Seq order, at most `limit`, within the scope. |
| `IRowStore.IsFileInScope` | `sha256`, `scope` | bool | True when a live record in the scope names the file. |
| `IRowWriter` (interface : IDisposable) | - | - | The write transaction; disposing without `Commit` rolls back. |
| `IRowWriter.AllocateSeq` | - | long | The next Seq, inside the transaction. |
| `IRowWriter.Find` | `uid` | StoredRow? | The record inside the transaction. |
| `IRowWriter.Put` | `row`, `fileHashes` | void | Inserts or replaces the record and the list of files it names. |
| `IRowWriter.AddHistory` | `version`, `reason`, `recordedAt` | void | Keeps a version that is replaced or lost. |
| `IRowWriter.AddConflict` | `conflict` | void | Records a conflict. |
| `IRowWriter.Children` | `parentUid` | IReadOnlyList<StoredRow> | Records whose ParentUid matches, live or deleted. |
| `IRowWriter.InDeleteGroup` | `deleteGroup` | IReadOnlyList<StoredRow> | Members of a delete group. |
| `IRowWriter.LiveWithKey` | `table`, `naturalKey`, `exceptUid` | StoredRow? | A live record with the natural key, other than `exceptUid`. |
| `IRowWriter.VisibleVia` | `uid` | IReadOnlyList<StoredRow> | Records whose client visibility follows `uid`. |
| `IRowWriter.MoveDescendants` | `uid`, `siteUid` | void | Sets SiteUid on every descendant after a record moves site. |
| `IRowWriter.BatchResponse` | `deviceUid`, `batchId` | string? | The stored answer of a repeated batch. |
| `IRowWriter.SaveBatch` | `deviceUid`, `batchId`, `accountUid`, `response`, `at` | void | Stores a batch's answer. |
| `IRowWriter.Savepoint` / `RollbackTo` / `Release` | `name` | void | Named savepoints, so one change is all-or-nothing. |
| `IRowWriter.SyncAccount` | `userUid`, `username`, `accessLevel`, `deleted`, `now` | bool | Keeps the account of a synced `Users` record in step; false for an access level the service does not know. |
| `IRowWriter.RequireScopeReset` | `userUid` | void | Flags one client account (or all, when null) to pull its scope again. |
| `IRowWriter.Commit` | - | void | Commits the transaction. |

### SqliteDatabase.cs

`Olympus.SyncService/Data/SqliteDatabase.cs` · 198 lines

The service's single SQLite file: connection string (pooling), per-connection `busy_timeout = 5000` and `foreign_keys = ON`, WAL journal mode and the schema (tables `ServerState`, `Accounts`, `Devices`, `AccessTokens`, `AccessLog`, `Blobs`, `Rows`, `RowFiles`, `RowHistory`, `Conflicts` and `Batches`; indexes on `Devices.RefreshHash` and `Devices.AccountUid`). Times are stored as fixed-width UTC text.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SqliteDatabase` (ctor) | `path` | - | Builds the connection string. |
| `SqliteDatabase.Path` / `TimeFormat` | - | - | File path; `yyyy-MM-dd'T'HH:mm:ss.fff'Z'`. |
| `SqliteDatabase.ToText` | `time` (DateTimeOffset) | string | UTC text in the fixed format. |
| `SqliteDatabase.FromText` | `text` | DateTimeOffset | Exact parse of that format as UTC (throws on any other format). |
| `SqliteDatabase.Open` | - | SqliteConnection | Opens a connection and sets the pragmas. |
| `SqliteDatabase.EnsureCreated` | - | void | Sets WAL mode and runs the `CREATE ... IF NOT EXISTS` schema, seeding the single `ServerState` row |

### SqliteRowStore.cs

`Olympus.SyncService/Data/SqliteRowStore.cs` · 318 lines

`IRowStore` on SQLite.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SqliteRowStore` (ctor) | `db` | - | Stores the database. |
| `SqliteRowStore.AllocateSeq` | - | long | In one transaction increments `ServerState.Seq` and reads it back. |
| `SqliteRowStore.CurrentSeq` | - | long | Reads `Seq`. |
| `SqliteRowStore.IsHealthy` | - | bool | `CurrentSeq` succeeds (SqliteException gives false). |
| `SqliteRowStore.BackupTo` | `destinationFile` | void | `VACUUM INTO` the file (fails if it exists). |
| `SqliteRowStore.BeginWrite` | - | IRowWriter | Takes the in-process gate, then `BEGIN IMMEDIATE`, and returns a `Writer`. |
| `SqliteRowStore.Find` | `uid` | StoredRow? | Reads one record, live or deleted. |
| `SqliteRowStore.ReadAfter` | `after`, `limit`, `scope` | IReadOnlyList<StoredRow> | Pages rows by Seq, with the client scope applied in SQL. |
| `SqliteRowStore.IsFileInScope` | `sha256`, `scope` | bool | True when a live record in the scope names the file (`RowFiles`). |
| `SqliteRowStore.Writer` (private nested class) | - | - | The write transaction: the `IRowWriter` members run on one open connection; disposing without `Commit` rolls back. |

## Olympus.SyncService/Endpoints

| File | Lines |
|---|---|
| [AccessLogMiddleware.cs](#accesslogmiddlewarecs) | 164 |
| [RequestContext.cs](#requestcontextcs) | 22 |
| [SyncEndpoints.cs](#syncendpointscs) | 258 |

### AccessLogMiddleware.cs

`Olympus.SyncService/Endpoints/AccessLogMiddleware.cs` · 164 lines

ASP.NET middleware that, for every request except `/health`, reads the bearer token, stores the authenticated context in `HttpContext.Items`, runs the pipeline and writes one `AccessLog` row (method, path without query string, status, account and device; no bodies). Fails closed (A09-07, WP-71): the row is written before the first byte of the answer leaves; when it can't be written the answer is the standard error 500 `{"error":"access_log_unavailable"}` instead, nothing of the endpoint's answer or of the exception reaches the client, and the reason is logged (error level).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `AccessLogMiddleware` (ctor) | `next` | - | Stores the next delegate. |
| `AccessLogMiddleware.LogUnavailable` | - | `const string` | `access_log_unavailable`, the error code of the refused answer. |
| `AccessLogMiddleware.InvokeAsync` | `context`, `tokens`, `log`, `time`, `logger` | Task | Skips `/health`; authenticates the `Bearer` token (invalid tokens are ignored); puts an `AccessLogGate` over the response body, calls the pipeline, then completes the body (an answer with no body writes its row there); an endpoint exception writes the row as 500 (a failed write only logged) and is rethrown; the original body is put back. |
| `AccessLogGate` (private, Stream) | `inner`, `context`, `log`, `time`, `logger` | - | The body while the endpoint runs: the first write or flush writes the row with the status then set (`WriteRow`, once); when that fails it clears the endpoint's headers, sends the standard error to the real body and drops every later write. |

### PushSizeLimitMiddleware.cs

`Olympus.SyncService/Endpoints/PushSizeLimitMiddleware.cs`

Caps the body of `POST /sync/push` at `SyncOptions.MaxPushBytes` before the binder reads it (D211): a declared `Content-Length` over the cap is answered 413 `{"error":"too_large"}`; otherwise the server's own body-size limit (`IHttpMaxRequestBodySizeFeature`) is set to the cap, which stops a chunked body at the same size. Runs after `AccessLogMiddleware`, so the refusal is logged.

### RequestContext.cs

`Olympus.SyncService/Endpoints/RequestContext.cs` · 22 lines

Extension methods carrying the auth context through `HttpContext.Items`.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `RequestContext.Auth` | `context` | AuthContext? | The context set by the middleware, or null. |
| `RequestContext.SetAuth` | `context`, `auth` | void | Stores it under key `olympus.auth`. |
| `RequestContext.SetLogDetail` | `context`, `tables`, `rows` | void | The tables and row count the access log records for a push or pull (names only, never values). |
| `RequestContext.LogDetail` | `context` | (string?, int?) | What `SetLogDetail` stored, or nulls. |

### SyncEndpoints.cs

`Olympus.SyncService/Endpoints/SyncEndpoints.cs` · 258 lines

Declares the minimal-API routes and request records (`BootstrapRequest`, `LoginRequest`, `RefreshRequest`, `ChangePasswordRequest`, `ForcedPasswordRequest`, `FileCheckRequest`, `AdminPasswordRequest`). Routes: `GET /health`; `POST /admin/bootstrap` (first administrator, once, with the `X-Setup-Secret` header); `POST /auth/login`, `/auth/password` (token-less forced change), `/auth/refresh`, `/auth/logout`; `GET /devices`, `DELETE /devices/{deviceUid}`; `POST /account/password`; `POST /admin/accounts/{userUid}/password` (an administrator's temporary password); `GET /sync/hello`, `POST /sync/push` and `GET /sync/pull`; `POST /files/check`, `PUT /files/{sha256}`, `GET /files/{sha256}` (blob store). Endpoint filters `SignedIn` (401), `Staff` (403) and `Administrator` (403) guard the routes. Minimum password length is 8.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `SyncEndpoints.MapSyncEndpoints` | `app` (WebApplication) | void | Registers all routes above. |
| `/health` handler | `store` | 200 `{status:ok}` or 503 | Uses `IRowStore.IsHealthy`. |
| `/admin/bootstrap` handler | request, context, accounts, options | 201 with accountUid, 400, 403 (`setup_disabled`, `invalid_setup_secret`) or 409 | Refuses when `SetupSecret` is unset, blank or under 32 characters (`setup_disabled`) or the header differs (constant-time compare of SHA-256 digests), then 409 once any account exists (before validation or hashing), then needs a user name and an 8+ character password and creates the first administrator once. |
| `/auth/login` handler | request, context, tokens, throttle, options | 200 tokens, 400, 401, 403 `password_change_required` or `installation_not_encrypted`, or 429 `too_many_attempts` with Retry-After | Asks `LoginThrottle.Admit` first (refused before the password is checked), then `TokenService.SignIn`; a right password clears the counter; blank device name becomes "Unnamed device"; an installation that does not report `DatabaseEncrypted` is refused only when `Sync:RequireEncryptedInstallations` is on (off by default, D334). |
| `/auth/password` handler | request, context, accounts, tokens, throttle, options | 204, 400, 401 or 429 | Same back-off as login; verifies the current password (dummy hash for unknown users), stores a new hash, revokes every device. |
| `SyncEndpoints.SecretMatches` / `ClientAddress` / `TooManyAttempts` | - | - | Constant-time secret compare; the throttle key of the connection's (forwarded, if from a trusted proxy) address; the 429 answer with `Retry-After`. |
| `/auth/refresh` handler | request, tokens | 200, 400 or 401 | Swaps the refresh token. |
| `/auth/logout` handler | context, tokens | 204 | Revokes the caller's device. |
| `/devices` handler | context, tokens | list | Administrators see all devices, others their own; marks the current one. |
| `DELETE /devices/{deviceUid}` handler | `deviceUid`, context, tokens | 204 or 404 | Owner or administrator only; others get 404. |
| `/account/password` handler | request, context, accounts, tokens, options | 204, 400 or 403 | Verifies the current password, stores the new hash, revokes other devices. |
| `/admin/accounts/{userUid}/password` handler | `userUid`, request, accounts, tokens, options | 204, 400, 404 | Stores a temporary password on the account of a synced `Users` record (D147); the account must choose a new one at its next sign-in, and all its devices are signed out. Administrators only. |
| `SyncEndpoints.MapSync` (private) | `app` | void | Registers `GET /sync/hello` (server time, minimum app version, catalogue and minimum push versions, account, access level, assigned sites, scope-reset flag, `pullOffsetSeconds`, seq), `POST /sync/push` and `GET /sync/pull`; all need sign-in. |
| `SyncEndpoints.PullOffsetSeconds` | `deviceUid` | int | A fixed offset in [0, 300) seconds from the device Uid, so installations do not all pull in the same minute (§10.1). |
| `SyncEndpoints.MapFiles` | `app` | void | `/files/check` (staff; up to 10,000 hashes; returns the missing ones), `PUT /files/{sha256}` (staff; size limit; 201 stored, 200 already stored, 413, 400), `GET /files/{sha256}` (access check; 404 hides missing and not allowed). |
| `SyncEndpoints.SignedIn` | filter context, `next` | ValueTask<object?> | 401 unless an auth context exists. |
| `SyncEndpoints.Staff` | filter context, `next` | ValueTask<object?> | 403 unless staff. |
| `SyncEndpoints.Administrator` | filter context, `next` | ValueTask<object?> | 403 unless the account is an administrator. |
| `SyncEndpoints.Error` | `status`, `code` | IResult | JSON `{error: code}`. |
| `SyncEndpoints.ToJson` | `pair` | object | Token pair as the response body. |
| `LoginRequest` (record) | Username, Password, DeviceName, DatabaseEncrypted | - | Sign-in body; `DatabaseEncrypted` says whether the installation's database is encrypted (rev. 2 §4.2). |
| `AdminPasswordRequest` (record) | NewPassword | - | Body of `POST /admin/accounts/{userUid}/password`. |

## Olympus.SyncService/Files

| File | Lines |
|---|---|
| [BlobStore.cs](#blobstorecs) | 103 |
| [IBlobAccess.cs](#iblobaccesscs) | 18 |
| [RowStoreBlobAccess.cs](#rowstoreblobaccesscs) | 16 |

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

### RowStoreBlobAccess.cs

`Olympus.SyncService/Files/RowStoreBlobAccess.cs` · 16 lines

Download rule that follows the rows (§10.2): staff read every file; a client account reads a file only when a live record in its scope names it, never because of who uploaded it.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `RowStoreBlobAccess` (ctor) | `store`, `scopes` | - | Stores the row store and the client scopes; registered as `IBlobAccess`. |
| `RowStoreBlobAccess.CanRead` | `account`, `sha256` | bool | True for staff (no scope); otherwise true when `IsFileInScope` finds a live record in the account's scope that names the file. |

## Olympus.SyncService/Sync

| File | Lines |
|---|---|
| [AccessRules.cs](#accessrulescs) | 58 |
| [ClientScopes.cs](#clientscopescs) | 36 |
| [PullService.cs](#pullservicecs) | 35 |
| [PushService.cs](#pushservicecs) | 414 |
| [RowDerivation.cs](#rowderivationcs) | 73 |

### AccessRules.cs

`Olympus.SyncService/Sync/AccessRules.cs` · 58 lines

Who may push and delete what (§10.2, D18). Administrators may do everything. Physicists may do everything except change other accounts, and on their own `Users` record only the shared columns. Client accounts may change only their own `Users` record and the rows they own. The password never travels (Q20).

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `AccessRules.CanUpsert` | `account`, `table`, `uid`, `merged`, `stored`, `storedPayload` | bool | Administrators: true. `Users` rows go to the own-profile check. Other staff: true. A client account: only when it owns the row. |
| `AccessRules.CanDelete` | `account`, `table`, `stored` | bool | Administrators: true; `Users` never; other staff: true; a client account: only rows it owns. |
| `AccessRules.OwnerOf` | `table`, `uid`, `row` | string? | The account a row belongs to (`TableDef.Owner`): the row's own Uid for `Users`, else its owner link; null without an owner. |

### ClientScopes.cs

`Olympus.SyncService/Sync/ClientScopes.cs` · 36 lines

A client account's scope (§10.2): the sites assigned to it, the catalogue's client tables within those sites and whole, and the rows it owns. Staff accounts have no scope.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `ClientScopes` (ctor) | `store` | - | Stores the row store. |
| `ClientScopes.SiteTables` | - | IReadOnlyList<string> | Record tables with a client row filter and a site path: pulled within the account's sites. |
| `ClientScopes.GlobalTables` | - | IReadOnlyList<string> | Record tables with a client row filter and no site path: pulled whole. |
| `ClientScopes.For` | `account` | RowScope? | Null for an administrator or physicist; otherwise the assigned sites, the two table lists and the account's user Uid as owner. |
| `ClientScopes.AssignedSites` | `account` | IReadOnlyList<string> | The site Uids in the synced `ClientSites` of the account's `Users` record; none until that record has synced. |

### PullService.cs

`Olympus.SyncService/Sync/PullService.cs` · 35 lines

`GET /sync/pull?after=&limit=` (§6.3, §10.2): the latest version of each record changed after the cursor, in Seq order. Staff get everything. A client account gets its scope, and a delete marker for a record of its scope that was deleted or no longer passes its filters. Patient fields never reach the service, so none leave it.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PullService` (ctor) | `store`, `scopes`, `accounts` | - | Stores the dependencies. |
| `PullService.DefaultLimit` / `MaxLimit` | - | int | 500 each; a page holds at most 500 changes. |
| `PullService.Pull` | `account`, `after`, `limit` | PullResponse | Reads one page after the cursor within the account's scope (limit clamped to 1 to 500); `More` when a row beyond the page exists; a client account's first pull from the start clears its scope-reset flag. |

### PushService.cs

`Olympus.SyncService/Sync/PushService.cs` · 414 lines

`POST /sync/push` (§6.2, §8): one serialised write transaction per batch. Per change, in order: access (§10.2), catalogue version (§6.6), forbidden columns, parents (retry or restore), the resolver (§8), natural keys (§8.5), then the write with a new Seq, its history, conflicts and side effects. A delete group is judged whole (§8.4). A repeated batch gets its stored answer.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `PushOutcome` (record) | Response, Error | - | The push answer, or the reason (400) it was refused. |
| `PushService` (ctor) | `store`, `time` | - | Stores the row store and the clock. |
| `PushService.Push` | `auth`, `request` | PushOutcome | Refuses a malformed batch (400); answers a repeated batch with its stored answer; otherwise runs every change in one write transaction and saves the batch's answer. |
| `PushService.Pulled` | `row` (StoredRow) | PulledChange | A stored record as a pull sends it: a delete marker, or the row and its children. |
| `Run` (private nested class) | `w`, `auth`, `request`, `now` | - | One batch's work inside the write transaction. |
| `Run.Upsert` | `change` | ChangeResult | Judges one upsert: access, catalogue version, forbidden columns, parents, resolver, natural keys, then the write. |
| `Run.DeleteGroup` | `markers`, `topUid` | IEnumerable<(int Index, ChangeResult Result)> | Judges a delete group as a whole (§8.4) and answers each of its markers. |

### RowDerivation.cs

`Olympus.SyncService/Sync/RowDerivation.cs` · 73 lines

The columns the service derives from a payload on push (§10.1), so that pulls, scopes, delete groups and duplicate checks are plain queries: site, parent, owner, visibility, natural key and the files a record names.

| Member | Inputs | Output | What it does |
|---|---|---|---|
| `RowDerivation.SiteUid` | `w`, `table`, `uid`, `row` | string? | The site from the catalogue's site path; the first alternative that resolves wins. Null for a global table or when nothing resolves. |
| `RowDerivation.ParentUid` | `table`, `row` | string? | The record named by the table's `ParentLink` column. |
| `RowDerivation.VisibleVia` | `table`, `row` | string? | The Uid of the record that client visibility follows (the first `Col>Table` term of the client filter). |
| `RowDerivation.NaturalKey` | `table`, `row` | string? | The natural key with case and surrounding spaces removed; null when every part is empty. |
| `RowDerivation.ClientVisible` | `w`, `table`, `row` | bool | True when a client account may see the record under the catalogue's client row filter. |
| `RowDerivation.FileHashes` | `node` | IReadOnlyCollection<string> | The SHA-256 of every file reference in the payload, children included. |

## Olympus.Browser

The browser client (D363): an Avalonia WebAssembly app (`net10.0-browser`) that the sync service serves at `/app/`. Described by folder; [its README](../../Olympus.Browser/README.md) has the rules and how to run it. Tests: `Tests/Olympus.Browser.Tests`.

| File or folder | What it does |
|---|---|
| `Program.cs`, `App.axaml(.cs)`, `BrowserFonts.cs` | Start with the page's address; the shared look (`LookResources.Install`), page templates, IBM Plex Sans. |
| `BrowserIcons.cs`, `Assets/Icons.txt` | Icon data for Lucide.Avalonia, which a browser cannot unpack itself (no Brotli in .NET there). |
| `BrowserSignIn.cs`, `wwwroot/signin.js` | The sign-in form is HTML over the canvas; `SignInViewModel` says what it shows and gets what is typed with the button. |
| `wwwroot/keyboard.js` | Keeps the page still and fitted when a phone's keyboard opens, and keeps a word that is still being composed. |
| `BrowserHistory.cs`, `wwwroot/history.js` | One browser history entry per step of `ShellViewModel.BackDepth`; Back calls `GoBack`, Forward is undone. |
| `Services/ServiceAddress` | The service's address: the page's origin, or `?api=` when the page and that service are both on this computer. |
| `Services/ClientApi`, `ClientSession`, `WireJson` | Sign-in and the new-password step; the signed-in calls, tokens in memory, one refresh for calls made together, `Expired` once when the service no longer takes the sign-in. |
| `Services/ClientProblems` | `ClientProblemException` (its message is a sentence for the person), `SessionOverException`, `PageText`. |
| `Services/IdleSignOut` | Active, Warning (the last minute), TimedOut after 15 minutes; input cannot undo TimedOut. |
| `ViewModels/ShellViewModel` | Sign-in or page, navigation, back stack, unread badge, idle sign-out; `Leave` drops all pages. |
| `ViewModels/PageViewModel` and its pages | `ReloadAsync` with loading, empty and problem states; Dashboard, Units (search, filter chips), Unit detail, Messages (drafts per conversation, mark read, send). |
| `ViewModels/UnitStatusWord` | The word, sentence and colour of a due state; `PageFormat` for dates. |
| `Views/`, `Styles/` | One view per page on the shared look; `ShellView` scales itself and sets the width classes; `Browser.axaml` holds only what a web page adds, and the width rules. |

## Olympus.Look

The look the desktop app and the browser client share (D-NEW). It references Avalonia, ShadUI and Lucide.Avalonia only.

| File or folder | What it does |
|---|---|
| `Styles/` | Tokens (`Theme.axaml`), shared classes (`Controls.axaml`), header bars, colour coding, larger click targets, reduced motion, the style sheets of Soft and Bold. |
| `UiStyles/` | The style recipes, `Legibility`, and `StyleResources`, which makes the material tokens of a Style from the colours in use. |
| `PageHues.cs` | Section and page hues, icons and header motifs, and their shades. `ColourCodingService` (desktop) adds the per-account level. |
| `Controls/PageHeader` | The page header; the desktop's `Controls/PageHeader` adds the key map. |
| `LookResources.cs` | The default look (Crystal, Balanced) for an app without settings: the browser client. |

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

