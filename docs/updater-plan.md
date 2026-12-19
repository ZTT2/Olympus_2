# In-app updates (Velopack): plan and living handoff

Zack's request (2026-12-13): stop republishing and reinstalling Olympus by hand to get fixes. Olympus checks for a
new version itself, downloads it in the background and asks for a restart.

**This file is the handoff.** Any agent that continues this work reads it first and updates the "Status" section
before it stops. Decision row: D340 in `architecture.md` (number taken at merge; check it is still free).

## Status (update this first)

| Step | State | Notes |
|---|---|---|
| 1. Plan (this file) | done | |
| 2. Update feed on AWS | done | public `s3:GetObject` only (Zack: "do whatever you think", 2026-12-13); listing refused, TLS only. CloudFront refused ("account must be verified") |
| 3. App code (Velopack start-up hook, `AppUpdates`, "Update ready" toast, Settings › About › Updates, exit apply, sync tie-in) | done | `Services/AppUpdates.cs`, `ViewModels/SettingsViewModel.AppUpdates.cs`; 16 tests (`AppUpdaterTests`, `AppUpdateUiTests`) |
| 4. `Packaging/release.ps1` (Windows) and `Packaging/release.sh` (macOS) | done (both used for real releases; `release.sh` published 2.89.1 and 2.89.6 on the Mac, 2.89.6 with a 6 MB delta) | `release.ps1 -DryRun` packs 2.88.3: Setup.exe 219 MB, full package 212 MB |
| 5. Tests, final check, merge to master | done at merge | version 2.89.0 |
| 6. First release on the feed + one-time install on each computer | done | 2.89.0 then 2.89.1 on the Windows feed (2.89.1 delta: 0.56 MB); 2.89.1 on the macOS feed (Zack ran `release.sh` on the Mac after `aws login --profile olympus`). Zack installed on his PC; the Mac installs `Olympus-osx-Setup.pkg` |
| 7. Code signing | later | ask Zack before buying anything |
| 8. Pilot channel (B3.12) | built, not used for real yet | `release.ps1 -Channel pilot` / `release.sh --channel pilot` publish to `win-pilot` / `osx-pilot`; `-Promote` / `--promote` repacks the pilot's files for everyone; Settings › About Olympus › Update channel. See "Pilot channel" |
| 9. Roll back (B3.13) | built, not tried on a real install yet | `Services/AppRollback.cs`; Settings › About Olympus › Roll Back… (administrators). See "Roll back" |
| 10. Release smoke test (B3.14) | built, opt-in, not run on a packed app yet | `Olympus_2 --smoke-test <folder>`; `release.ps1 -SmokeTest` / `release.sh --smoke-test`. See "Smoke test" |

Last agent note (2026-12-13): app side merged (2.89.0) and 2.89.0 is on the feed. Every later merge to master that
changes the app: run `.\Packaging\release.ps1` after the push (it refuses a version the feed already has). When the C: checkout is on another agent's branch, release from a temporary worktree: `git worktree add --detach C:\Dev\Olympus_2-release origin/master`, run the script there, then `git worktree remove`. Not tested
end to end yet: the first real install plus the next version is the test; check `%LocalAppData%\Olympus` and the
Olympus log ("App updates: …" lines). If the hosting changes, change `AppUpdates.FeedUrl` and `$Feed` / `FEED` in both
release scripts together. Bucket policy: `DenyInsecureTransport` + `PublicReadUpdateFeed` (GetObject only);
Block Public Access keeps the two ACL settings on.

## How it works

- **Framework:** [Velopack](https://velopack.io) (`Velopack` NuGet package and the `vpk` .NET tool, both pinned to
  **1.2.161**, the newest stable on 2026-12-13). Windows and macOS, delta updates, restart-to-apply. MIT licence.
- **Start-up hook:** `VelopackApp.Build().Run()` is the first line of `Program.Main`. It handles the install,
  update and uninstall hooks and returns at once on a normal start.
- **Install location:** Windows `%LocalAppData%\Olympus\current\` (per user, no admin rights); macOS
  `/Applications/Olympus.app`. The data folder does not move (`%AppData%\Olympus\Olympus2`,
  `~/Library/Application Support/Olympus/Olympus2`): an update never touches the database or the assets.
- **Only installed copies update.** A dev build (Rider, `dotnet run`) or an old unzipped copy is not a Velopack
  install (`UpdateManager.IsInstalled` is false): the updater does nothing there, and says so in the log.
- **Launch update (D345, Zack 2026-12-13: "update on launch"):** at start, before the database opens and before the
  main window, Olympus asks the feed (`AppUpdateLaunch.CheckAsync`, at most 3 s). A newer version: a small
  "Updating Olympus to X" window downloads it with a progress bar, installs it (`ApplyUpdatesAndRestart`) and Olympus
  starts again as the new version, with no clicks. **Start Without Updating**, closing that window, a failed download
  or a download over 5 minutes starts Olympus as it is (the background checks below finish the job). Offline or a slow
  feed: no window, the start goes on after 3 s at most. A version downloaded by an earlier run installs at start too
  (Velopack's `AutoApplyOnStartup`, on by default). `OLYMPUS_NO_LAUNCH_UPDATE=1` turns the launch check off.
- **Check:** 30 seconds after start, then every 4 hours while Olympus runs, and at once when the sync service
  refuses this computer because the app version is too old (`upgrade_required`, `SyncOptions.MinimumAppVersion`).
  Settings › About Olympus has **Check for Updates** for a check by hand.
- **Download:** in the background, deltas when the previous version is on the feed (full package otherwise).
  A failed check or download is logged and tried again at the next check; the user sees nothing.
- **Ask:** when a download is ready, a banner on the main window: "Olympus 2.89.0 is ready. Restart Olympus to
  use it." with **Restart Now**. The banner stays until the restart; it does not block work.
- **Apply:** Restart Now calls `WaitExitThenApplyUpdates(restart: true)` and then closes Olympus through the
  normal exit path (sync flush, exit backup, draft save). A plain exit with an update ready applies it silently
  (`restart: false`), so the next start is the new version. The idle lock and an open draft do not stop either.
- **Sync tie-in:** the sync server already refuses an app below `MinimumAppVersion` with "Update Olympus to X or
  later to sync". That refusal now also starts an update check, so the banner usually follows a few seconds later.
- **Names (glossary):** "app update" (a newer Olympus version from the update feed), "update feed" (the hosted
  files), `Services/AppUpdates`. Never "release" (that word means a suite release) or "version" alone.

## Hosting

GitHub Releases is not used. The feed is on AWS, project Region us-east-2, CLI
profile `olympus`.

- **S3 bucket** (us-east-2; its name is `$Bucket` in `Packaging/release.ps1`): versioned (old versions expire after 90 days), SSE-S3,
  HTTPS-only bucket policy. Only Zack's `olympus` profile writes. Made 2026-12-13.
- **Planned: CloudFront** in front of a private bucket. AWS refused it on 2026-12-13 ("Your account must be verified
  before you can add new CloudFront resources": an AWS Support case). Until then the app reads the bucket's own HTTPS
  URL, which needs public read on objects (`s3:GetObject` only, no listing). Zack decides; see the status note.
- The app's feed URL is the constant `AppUpdates.FeedUrl`; the release scripts hold the same URL.
- **Layout:** the bucket root holds what `vpk pack` writes: `releases.win.json`, `releases.osx.json`,
  `Olympus-<version>-full.nupkg`, `Olympus-<version>-delta.nupkg`, `Olympus-win-Setup.exe`,
  `Olympus-osx-Setup.pkg`, `Olympus-win-Portable.zip`, `assets.*.json`, `RELEASES`.
- **Cost:** pennies a month (a 300 MB full package, deltas of a few MB, a handful of computers). CloudFront's
  free tier covers 1 TB out a month.
- **Not used:** the sync server (Caddy). It could serve the files, but every release would need a change on the
  EC2 instance. Nothing changes on the sync server.

## Publishing a new version (Zack, or an agent on Zack's PC)

`Packaging/release.ps1` (Windows, `win-x64`, channel `win`):

1. Reads `<Version>` from `Olympus_2.csproj`; stops if the feed already has it.
2. `dotnet publish -c Release -r win-x64 --self-contained`.
3. `vpk download http --url <FeedUrl> --channel win` (the previous full package, for the delta).
4. `vpk pack --packId Olympus --packVersion <v> --packDir <publish> --mainExe Olympus_2.exe --packTitle Olympus
   --icon "Assets/Icons/Olympus Icon.ico" --channel win`.
5. `aws s3 cp` the new packages and installers first, then `releases.win.json`, `assets.win.json` and
   `RELEASES` last (a client never sees an index that names a missing file), then a CloudFront invalidation for
   the index files.

`Packaging/release.sh` does the same on the Mac for `osx-arm64` (channel `osx`, `--mainExe Olympus_2`, the
`.icns` icon, `Info.plist`). It must run on a Mac: `vpk` needs `codesign` and `pkgbuild` there.

`publish.ps1` and `publish.sh` stay as they are for a plain folder or zip build.

**Options (B3.12, B3.14; none changes a run without them).** Both scripts take the same options (PowerShell / bash):

| Option | What it does |
|---|---|
| `-DryRun` / `--dry-run` | build and pack only; nothing is uploaded (as before) |
| `-SmokeTest` / `--smoke-test` | after the pack, run the packed app's smoke test; a failure stops the run before any upload |
| `-Channel pilot` / `--channel pilot` | publish to the pilot channel (`win-pilot`, `osx-pilot`) instead of everyone's; its own work folder `artifacts/release-<channel>` |
| `-Promote` / `--promote` | put the pilot's `<Version>` on everyone's channel: no build, the pilot run's kept files are packed again |
| `-ShowPlan` / `--show-plan` | print what the run would do (channel, folders, steps) and stop: no build, no network. Safe anywhere |

Checked without AWS: `pwsh -NoProfile -File Packaging/release.ps1 -ShowPlan [options]` and `bash -n Packaging/release.sh`,
`bash Packaging/release.sh --show-plan [options]`.

### Pilot channel (B3.12)

Like the suite pilot group, but for the app itself. Velopack channels on the same bucket: `vpk pack --channel win-pilot`
writes `releases.win-pilot.json`, `Olympus-<v>-win-pilot-full.nupkg` and `Olympus-win-pilot-Setup.exe`, so the two
channels never overwrite each other's files.

1. **Publish to the pilot:** raise `<Version>` as usual, merge, then `.\Packaging\release.ps1 -Channel pilot` (and
   `./Packaging/release.sh --channel pilot` on the Mac). Only computers on the pilot channel see it. The run keeps its
   build (`artifacts\release-win-pilot\publish` plus `version.txt`; on the Mac `artifacts/release-osx-pilot/app/Olympus.app`).
2. **Join the pilot:** Settings › About Olympus › Update channel › Pilot (per computer, saved in `app-updates.json` in the
   per-computer folder `Olympus/AppUpdates`, beside the practice folders: the install is per computer, not per practice).
   A pilot computer checks both channels (`win-pilot` and `win`) and takes the higher version, so it never misses a normal
   release or falls below `MinimumAppVersion`. Everyone sets `win`/`osx` explicitly, so a copy installed from the pilot
   Setup can come back.
3. **Promote:** when the pilot version has been quiet for a few days, `.\Packaging\release.ps1 -Promote` on the same PC
   (and `release.sh --promote` on the Mac). It checks that `releases.win-pilot.json` has `<Version>` and the everyone
   channel does not, packs the kept pilot build again with `--channel win` (the same files, so what ran on the pilot is
   what everyone gets), makes the delta against everyone's previous version and uploads as usual. The kept build gone
   (another pilot run since): release to everyone without `-Promote`.
4. **Leaving the pilot** never goes back to an older version (no downgrade): the computer stays on its pilot version
   until everyone's channel has a version at least as new. After a promote the versions are equal, so nothing installs.
   A pilot version already downloaded and not installed yet is deleted when the new channel does not offer it
   (`AppUpdater.ChannelChangedAsync`), so no exit or start installs it.

### Roll back (B3.13)

Velopack never downgrades by itself, and its download of a new version ends by deleting every other package
(`CleanPackagesExcept`), the installed version's included. So Olympus keeps what it needs in two steps:

- **Before the download** (`AppUpdater.BeforeDownload`, and in the launch update window before its download):
  `AppRollback.KeepPackage` copies the installed version's full package (`*-<version>[-channel]-full.nupkg`) from
  Velopack's packages folder to `Olympus/AppUpdates/previous` (per computer), writes a feed index for it
  (`releases.win.json`, `releases.win-pilot.json`, or the `osx` pair, with SHA-1/SHA-256 and size) and `rollback.json`.
  A second update found before the restart keeps the same package and only changes the target version.
- **Just before the install** (exit path `BeforeApply`, launch window): `AppRollback.KeepSnapshot` takes a database
  snapshot in the open practice's data folder (`Updates/database-before-update.db`: a backup on exit, a file copy at
  launch when the database is closed and its key not read yet) and records the practice on the point.
- Never throws: a failure is logged and the update goes on.
- **Roll back:** Settings › About Olympus › Previous version › Roll Back… (administrators, installed copies, when a
  version is kept and is not the installed one: a point left by an update that never installed is ignored). The
  confirmation says what happens. "Also restore the database snapshot from <date>. Everything entered since then is
  removed" is **off** by default and shows only when the snapshot belongs to the open practice. Roll Back and Restart
  reads the kept folder with `AllowVersionDowngrade` (`IAppUpdateBackend.CheckFolderAsync`), downloads it (a local copy),
  marks the point **pending** (with the restore choice), saves the newer version as `SkipVersion` in `app-updates.json`,
  hands the version to the updater (`AppUpdater.RollBackTo`) and restarts through the normal exit path, which installs it.
  The database is not touched yet.
- **The older version's first start** (`AppRollback.FinishAtStart`, in `App.StartOlympus` before the database opens):
  running the kept version, it restores the snapshot when asked (a file swap of the closed database; the current one is
  copied to Backups as an "Olympus before restore" safety copy; the schema step then upgrades as usual) and deletes the
  kept folder. Still on the newer version (the restart was cancelled or the install failed): the point is no longer
  pending, Roll Back… is offered again and the newer version is no longer skipped.
- The background check and the launch check skip `SkipVersion`; the next higher version installs as usual.
- **Limits:** only the last update can be rolled back. Not tried on a real install yet: the first real roll back is the
  test (check the Olympus log, "App updates: …" lines, and `velopack_Olympus.log`).

### Smoke test (B3.14)

`Olympus_2 --smoke-test <folder>` (`Services/ReleaseSmoke.cs`): a new data folder `<folder>/data` (never the user's, its
own database key), no launch update, no background work, no taskbar list, Windows Hello or exit install. It adds the demonstration data, signs in as the administrator
(no password), opens each sidebar page (`ReleaseSmoke.Pages`, kept equal to the screenshot tests' list by a test) and
after 1.5 s checks: no ERROR line in the log (an unhandled UI error is logged and, in this mode, shows no message box),
the main window's UI scale inside the allowed range (unless forced), equal to `UiScaleService.CurrentScale`, and the
scaled content no larger than the window. It writes `smoke-report.json`, `smoke-report.txt` and `shots/NN <page>.png`,
exits 0 when everything passed and 1 otherwise, and gives up after 8 minutes. A real window, not a headless one: the
scale bugs it is for only show on the real platform.

The scripts run it on the packed app with `-SmokeTest` / `--smoke-test`: Windows extracts `Olympus-<channel>-Portable.zip`
to `artifacts\release-<channel>\packed` and starts its `Olympus_2.exe`; the Mac starts the packed
`Olympus.app/Contents/MacOS/Olympus_2`. Both wait at most 10 minutes, print the text report and stop before the upload
unless `smoke-report.json` says `"Passed": true`. Opt-in for now (Zack's call to make it the default; it takes about a
minute and shows a window).

### After every Windows release: the Mac feed (Zack's yes, 2026-12-13)

The Mac feed must not fall behind. GitHub Actions is not used (it costs money), so after every `release.ps1` run a
thread runs `release.sh` on Zack's MacBook through a Remote Control session in the main checkout
(`/Users/zack/Developer/SoftwareDev/Olympus_2`). No approval needed each time; ask Zack only for the blockers below.

1. **Already running?** `pgrep -fl "release.sh|vpk pack"`. If a run is going, wait for it and go to step 5;
   never start a second one (they share `artifacts/release-osx`).
2. **Up to date:** the main checkout must be on `master` and at `origin/master` (`git fetch origin master`,
   `git status -sb`). On another branch or with local changes: release from a temporary worktree instead,
   `git worktree add --detach .claude/worktrees/release origin/master`, run the script there, then
   `git worktree remove .claude/worktrees/release`.
3. **Tools:** `dotnet --version` (10.x), `aws sts get-caller-identity --profile olympus`. The script installs
   `vpk` itself. AWS refuses (expired sign-in): ask Zack to run `aws login --profile olympus` on the Mac, then go on.
   `dotnet` missing: ask Zack.
4. **Run:** `./Packaging/release.sh` from the checkout root (about 3 minutes; no Olympus needs to be closed, it
   builds into `artifacts/`). "The update feed already has X" means the Mac feed is current: nothing to do.
5. **Check:** `curl -s <FeedUrl>/releases.osx.json` lists the new version with a `Full` package (and a `Delta`
   when the previous version was on the feed); `curl -sI` on the new `.nupkg` returns 200. The installed copy
   (`/Applications/Olympus.app`, `Contents/MacOS/sq.version` channel `osx`) picks it up at its next check (start
   + 30 s, then every 4 hours); its checks are in `~/Library/Logs/velopack_Olympus.log` ("No updates, remote
   version …" until it sees the new one). Olympus's own log says "App updates: downloading …" only when it finds one.
6. Report the version and the delta size in one line. Leave `artifacts/` as it is (ignored by git).


## Rollout (one time per computer)

1. Run `release.ps1` once to put the first version on the feed.
2. On each Windows computer: download `<FeedUrl>/Olympus-win-Setup.exe`, run it. It installs to
   `%LocalAppData%\Olympus` and adds a Start menu shortcut. Delete the old unzipped Olympus folder and its shortcut.
   The data folder stays, so the database, sign-ins and sync set-up carry over.
3. On the Mac: `<FeedUrl>/Olympus-osx-Setup.pkg` (after the first `release.sh`).
4. From then on: merge to master, run `release.ps1`, then `release.sh` on the Mac (see "After every Windows release"). Every computer gets it within
   4 hours, or at the next start.

## Code signing (planned, not bought)

Unsigned for now:

- **Windows:** SmartScreen shows "Windows protected your PC" for `Olympus-win-Setup.exe` once per computer
  (More info › Run anyway). Updates applied by Velopack do not show it again.
- **macOS:** Gatekeeper blocks the unsigned `.pkg` (right-click › Open, or System Settings › Privacy & Security ›
  Open Anyway). `vpk` signs ad hoc; updates downloaded by Velopack carry no quarantine flag.

Options when Zack wants the warnings gone (ask first; each costs money):

- Windows: Azure Trusted Signing (about $10 a month) → `vpk pack --azureTrustedSignFile`. An EV certificate is the
  costlier alternative.
- macOS: Apple Developer Program ($99 a year) → `--signAppIdentity`, `--signInstallIdentity`,
  `--notaryProfile`.

## Risks and checks

- **Feed integrity:** HTTPS plus the SHA-256 in `releases.*.json`. Anyone who can write the bucket can ship a
  version, so only the `olympus` profile writes it. Signing (above) adds authenticity later.
- **The feed is readable by anyone with the URL.** The app holds no secrets (the sync server URL is public).
- **Rollback:** S3 versioning keeps every old index. To pull a bad version, put the previous `releases.win.json`
  back and invalidate; computers that already took it need a new, higher version, or Roll Back… on each computer
  (B3.13, above).
- **Exit path:** the apply waits for Olympus to close. A hung exit (a stuck sync flush has a 30 s limit) only
  delays the update.
- **Two copies:** a computer with both the old unzipped copy and the installed one could run the old one by
  habit. Rollout step 2 deletes it.
- **Dev builds** never update themselves, so tests and Rider runs are not affected.
