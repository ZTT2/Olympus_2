# Tests: Olympus.SyncService.Tests

Part of the [Olympus architecture](../../architecture.md) file and function reference (§14). Written from the source at commit `0d8c37f` (version 2.9.3) on 20 November 2026.

The sync service test project.

Every file has an overview and a table of its members with inputs, outputs and behaviour. Views (`.axaml`) list their regions and controls instead.

## Contents

- [Tests/Olympus.SyncService.Tests](#testsolympussyncservicetests) (7 files)

## Tests/Olympus.SyncService.Tests

| File | Lines |
|---|---|
| [AccessLogFailureTests.cs](#accesslogfailuretestscs) | 126 |
| [AuthTests.cs](#authtestscs) | 429 |
| [FileTests.cs](#filetestscs) | 181 |
| [HashTests.cs](#hashtestscs) | 28 |
| [MinimumAppVersionTests.cs](#minimumappversiontestscs) | 47 |
| [OperationsTests.cs](#operationstestscs) | 170 |
| [ServiceFixture.cs](#servicefixturecs) | 154 |
| [ThrottleTests.cs](#throttletestscs) | 344 |

### AccessLogFailureTests.cs

`Tests/Olympus.SyncService.Tests/AccessLogFailureTests.cs` · 126 lines

The access log fails closed (A09-07, WP-71): the AccessLog table is dropped after sign-in so every later insert fails. A capturing `ILoggerProvider` (warnings and above) is added through the fixture's `services` hook.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `A_request_whose_access_log_row_cannot_be_written_gets_the_standard_500_and_none_of_its_answer` | Signed-in GET `/sync/hello` with the log broken | 500 `access_log_unavailable`; body has no account uid, `serverTime` or exception text; the reason is logged with the path |
| `A_file_download_is_refused_too_when_its_access_log_row_cannot_be_written` | Upload, break the log, GET `/files/{hash}` | 500 `access_log_unavailable`; none of the file's bytes |
| `An_answer_without_a_body_and_an_error_answer_are_refused_too` | Second PUT of a stored file (200, no body) and an anonymous hello (401) with the log broken | Both 500 `access_log_unavailable` |
| `With_the_access_log_working_the_answer_is_unchanged_and_logged` | Signed-in hello | 200 with the account; one row, `/sync/hello` 200 |

### AuthTests.cs

`Tests/Olympus.SyncService.Tests/AuthTests.cs` · 429 lines

Black-box HTTP tests of the sync service's accounts and authentication (bootstrap, login, forced password change, tokens and expiry, refresh rotation, device revocation, logout, device list, password change, disabled accounts, stubbed push/pull). Each test class instance builds its own `ServiceFixture` (temp data folder, in-process `WebApplicationFactory<Program>`, `ManualTime` clock) and disposes it; tests are `[Fact]` and async.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Bootstrap_CreatesTheFirstAdministratorOnce` | POST `/admin/bootstrap` twice | 201 then 409 with error "already_bootstrapped"; login (case-insensitive user name) works |
| `Bootstrap_WithRequestsAtTheSameTime_CreatesOnlyOneAdministrator` | 8 parallel bootstrap requests | Exactly one 201, all others 409 |
| `ForcedPasswordChange_NeedsNoTokenAndThenAllowsSignIn` | Account with `passwordChangeRequired`; POST `/auth/password` wrong, weak, valid | 401, 400, 204; old password login 401, new password 200 |
| `Bootstrap_RefusesABlankUserName` | Username "  " | 400 |
| `Login_WithABlankUserNameOrNoPassword_IsABadRequest` | Blank user name; missing password | 400 both |
| `Bootstrap_WithoutASetupSecretInTheConfiguration_IsRefused` | No `Sync:SetupSecret`; any or empty header | 403 `setup_disabled`, no account |
| `Bootstrap_WithASetupSecretShorterThan32Characters_IsRefusedEvenWhenItMatches` | 31-character secret, matching header | 403 `setup_disabled`, no account |
| `Bootstrap_WithAMissingOrWrongSecret_IsRefusedAndCreatesNothing` (theory) | No header, empty, wrong, trailing space, wrong case | 403 `invalid_setup_secret`, no account |
| `Bootstrap_OnceAnAccountExists_RefusesBeforeLookingAtTheBody` | Account exists; invalid body; wrong secret | 409 despite the invalid body; wrong secret still 403 |
| `RefreshToken_ThatWasNeverIssued_RevokesNothing` | Garbage tokens, an access token as refresh token | 401 each; the device still works and refreshes |
| `RefreshToken_Reuse_IsStillDetectedAfterARestartWithTheSameKeyFile` | Second host on the same data folder | Replay 401 and the newer token dead; `refresh.key` is 32 bytes |
| `AStoreWithoutAKeyFile_StillRefreshes_AndGetsAKeyThatDetectsReuseFromThenOn` | Key file deleted, host restarted | New key; old-style token refreshes 200; its replay 401 and the new token dead |
| `TwoRefreshesWithTheSameTokenAtOnce_RevokeTheDevice_WithNoGracePeriod` | Two parallel refreshes, five rounds | One 200, one 401; the winner's tokens are revoked too |
| `RefreshToken_Reused_RevokesThatDevice_ButNotTheAccountsOtherDevices` | Refresh twice with the same token | 401; the newer refresh token and access token die; the other device keeps working |
| `Bootstrap_RefusesAShortPassword` | Password "short" | 400 |
| `Login_WithGoodCredentials_ReturnsTokensAndTheyWork` | Physicist account, sign in as "PHYS" | `/sync/hello` 200 with accessLevel "Physicist" |
| `Login_WrongPasswordUnknownUserAndDisabledAccount_AllGetTheSameAnswer` | Wrong password, unknown user, disabled account | Each 401 with error "invalid_credentials" |
| `Login_WhenPasswordChangeIsRequired_GivesNoToken` | Forced-change account | 403 "password_change_required" |
| `ProtectedEndpoints_RefuseMissingAndUnknownTokens` | No token; bogus token | 401 both |
| `AccessToken_ExpiresAfterFifteenMinutes_AndRefreshGivesANewOne` | Advance clock 14 then 2 minutes; refresh | 200 at 14 min, 401 at 16; refresh 200 with same device uid and a working token |
| `RefreshToken_CanBeUsedOnce` | Refresh twice with the same token | 200 then 401 |
| `RefreshToken_SlidesForThirtyDays_ThenExpires` | Refresh at day 25, day 50, then 31 days later | 200, 200, then 401 |
| `Refresh_WithAnUnknownToken_IsRefused` | Token "nope" | 401 |
| `Administrator_CanRevokeAnyDevice_AndItsTokensStopAtOnce` | Admin deletes physicist's laptop device | 204; the device's access and refresh tokens give 401 |
| `NonAdministrator_CanRevokeOnlyOwnDevices` | Physicist deletes another user's device, then own second device | 404 and other device still works; own 204 and then 401 |
| `Logout_RevokesTheCallingDevice` | POST `/auth/logout` | 204 then 401 |
| `DeviceList_ShowsOwnDevicesToUsers_AndAllToAdministrators` | Admin and physicist sessions | Physicist sees 1 device, admin sees 2 |
| `PasswordChange_RevokesOtherDevices_KeepsThisOne_AndSwitchesThePassword` | Two devices; POST `/account/password` wrong then valid | 403 then 204; current device stays, other device 401; old password login 401, new 200 |
| `DisabledAccount_LosesAccessAtOnce` | `SetDisabled` after sign-in | Access 401 and refresh 401 |
| `Accounts_UserNamesAreUniqueWithoutCase` (sync [Fact]) | Create "Phys" then "PHYS" via `AccountStore` | Second `Create` returns null |
| `SyncPushAndPull_AreStubbedUntilStage2b` | Signed-in and anonymous push/pull | 501 NotImplemented when signed in; 401 anonymous |

### FileTests.cs

`Tests/Olympus.SyncService.Tests/FileTests.cs` · 181 lines

Black-box tests of the content-addressed file endpoints (`PUT /files/{hash}`, `GET /files/{hash}`, `POST /files/check`). Its fixture sets `Sync:MaxBlobBytes = 1000`. Helpers: `Content(text)` (bytes and lowercase SHA-256 hex), `PutAsync`, `MissingAsync`, and a nested `ForwardOnlyStream` (non-seekable MemoryStream).

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Upload_ThenCheck_ThenDownload_RoundTrips` | Physicist uploads "image data" | Missing before, 201 on upload, nothing missing after, download returns identical bytes |
| `Upload_StoresTheFileUnderItsHashPath_AndASecondUploadChangesNothing` | Upload twice | File at `blobs/ab/cd/<hash>`; second upload 200; last-write time and bytes unchanged; only one blob file |
| `Upload_WithTheWrongHash_IsRefused_AndLeavesNothingBehind` | Claimed hash differs from content | 400 "hash_mismatch"; still missing; blobs folder empty |
| `Upload_AboveTheLimit_IsRefused_AndLeavesNothingBehind` | 1500 bytes with a 1000 limit | 413; blobs folder empty |
| `Upload_AboveTheLimit_WithoutAContentLength_IsRefused_AndLeavesNothingBehind` | Non-seekable stream (no Content-Length) | 413; blobs folder empty |
| `Check_RefusesMoreThanTenThousandHashes` | 10,000 and 10,001 hashes | 200 then 400 |
| `BadHashes_AreRefusedBeforeTouchingTheDisk` (Theory: "ABCDEF", a 65-char string ending in x, an upper-case 64-hex) | GET and PUT with each | 400 both |
| `Check_RefusesBadHashes` | `"../x"` in the hash list | 400 |
| `ClientAccount_CannotUploadCheckOrDownload` | Staff uploads a file; client tries PUT, check, GET (existing and missing) | 403, 403, 404, 404 |
| `Files_NeedASignedInAccount` | No token on PUT, GET, check | 401 each |
| `Download_OfAMissingFile_IsNotFound` | Unknown valid hash | 404 |

### HashTests.cs

`Tests/Olympus.SyncService.Tests/HashTests.cs` · 28 lines

Pure unit tests (no HTTP) for `BlobStore.IsValidHash` and `PasswordHasher`.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `IsValidHash_AcceptsOnlyLowercaseSha256Hex` (Theory) | "..", "", null, upper-case 64-hex, lower-case 64-hex, lower-case with trailing newline | False, False, False, False, True, False |
| `PasswordHashing_VerifiesTheAppsHashFormat` | A fixed `pbkdf2-sha256$1000$...` hash produced by the desktop app; "plain text" as a hash | Verify true for "correct horse", false for "wrong" and for a non-hash string; round-trip of `Hash("x", 1000)` verifies |

### MinimumAppVersionTests.cs

`Tests/Olympus.SyncService.Tests/MinimumAppVersionTests.cs` · 47 lines

Release-consistency checks reading the repo files: `SyncOptions.MinimumAppVersion` against `Olympus_2.csproj` `<Version>` and `Packaging/macOS/Info.plist`. Plain [Fact]s; helper `RepoRoot()` walks up to a folder containing a `.sln`.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `RepoRoot`, `AppVersion`, `PlistString(key)` helpers | Parse csproj and plist XML | Version / plist string |
| `Minimum_app_version_is_the_input_pages_release_and_not_above_the_app_version` | `new SyncOptions().MinimumAppVersion` | Equals 2.0.25 and is not above the app version |
| `Info_plist_version_strings_equal_the_app_version` | Plist keys `CFBundleVersion`, `CFBundleShortVersionString` | Both equal the csproj version |

### OperationsTests.cs

`Tests/Olympus.SyncService.Tests/OperationsTests.cs` · 170 lines

Black-box and component tests of operational features: health, access log, server sequence allocation, backups. Its fixture sets `Sync:BackupsToKeep = 2`.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `Health_AnswersWithoutSignIn_AndIsNotLogged` | GET `/health` anonymous | 200; access log empty |
| `AccessLog_HasOneRowPerRequest_WithAccountDeviceAndStatus_AndNoBodies` | Anonymous hello, bad login, good login, hello with a query string | 4 rows newest first; newest path `/sync/hello` (no query) 200 with account and device uid; login 200 with no account; login 401; hello 401 without account; `PatientFieldsSent` false on all |
| `AllocateSeq_GivesUniqueNumbersWithoutGaps_UnderParallelCallers` (sync [Fact]) | `IRowStore.AllocateSeq` 8 threads x 25 | Sequence is exactly 1..200 with no gaps or duplicates; `CurrentSeq` 200 (0 at start) |
| `Backup_WhenDeletingAnOldFileIsRefused_StillWritesTheNewOneAndPrunesTheRest` | Injected delete that throws `UnauthorizedAccessException` for one old file (any OS) | New backup written; the other old file removed; no exception |
| `Backup_WritesToATempFileAndRenames_AFailedCopyLeavesNothingAndTempsDoNotCount` | Store whose copy fails halfway; a stale `.db.tmp` | `IOException`, folder empty afterwards; later runs keep only 2 `.db` files and no temps |
| `Backup_WhenTheFolderCannotBeUsed_TryRunOnceLogsAndReturnsNull` | A file where the `backups` folder should be | `TryRunOnce` returns null without throwing; works again once the file is gone |
| `Backup_WritesAReadableCopy_AndKeepsOnlyTheNewest` (sync [Fact]) | Run `BackupJob.RunOnce` three times a day apart | First backup deleted, two files remain; newest opens in SQLite and its Accounts row is "phys" |

### ThrottleTests.cs

`Tests/Olympus.SyncService.Tests/ThrottleTests.cs` · 344 lines

Sign-in back-off (A09-02) through the endpoints, with the manual clock: 429 and Retry-After after 5 failures, correct password refused during back-off, doubling wait capped at 300 s, a patient attacker staying at 300 s until 15 quiet minutes, refused attempts not extending the wait, reset of count and level on success, 15-minute expiry, identical answers for unknown names, key normalisation, per-account isolation, the 20-per-address limit, IPv6 /64 sharing and IPv4-mapped addresses, forwarded headers ignored unless the connection is a trusted proxy (several hops walked from the right), invalid proxy entries, shared limit on `/auth/password`, 400s not counted, and (on `LoginThrottle` directly) bounded memory, eviction order (held keys never forgotten, new keys refused when nothing is free), expiry and parallel admission.

### ServiceFixture.cs

`ServiceFixture.cs` and `SyncDriver.cs` are also compiled into `Tests/Olympus.Browser.Tests` (`ClientSessionTests`).

`Tests/Olympus.SyncService.Tests/ServiceFixture.cs` · 154 lines

Shared infrastructure for the sync service tests; no test methods.

| Test / helper | Arranges (inputs) | Asserts (expected output) |
|---|---|---|
| `ManualTime : TimeProvider` | Starts 2026-11-08 12:00 UTC; `Advance(span)` | Controllable clock |
| `Session` record | Device uid, access token, refresh token | Data holder |
| `ServiceFixture(configure, services)` (IDisposable) | `services` (optional) adds test services after the fixture's own;  Temp folder `olympus-sync-tests-<guid>`; settings `Sync:DataFolder`, `PasswordIterations` 1000, `BackupIntervalHours` 0, `SetupSecret` (a 39-character value), plus caller overrides; `WebApplicationFactory<Program>` with the manual clock as `TimeProvider`; creates the client | Exposes `Folder`, `Time`, `Client`; a startup filter gives every request the connection address 10.0.0.1 (`ConnectionAddress`) |
| `Get<T>()` | Resolves a service | The service |
| `AddAccount(username, level, passwordChangeRequired)` | Creates an account via `AccountStore` with `PasswordHasher.Hash("correct horse", 1000)` | The created `Account` |
| `BootstrapAsync`, `LoginFromAsync` | POST `/admin/bootstrap` with the set-up secret header; login with an `X-Forwarded-For` address | Response |
| `LoginAsync`, `SignInAsync`, `ReadSessionAsync` | POST `/auth/login`; parse tokens | Response / `Session` |
| `SendAsync`, `GetAsync` | Request with optional bearer token | Response |
| `ErrorOf(response)` | Parses `{ "error": ... }` | The error code or null |
| `Dispose()` | Disposes client and factory, clears SQLite pools, deletes the temp folder (ignores `IOException`) | Cleanup |

