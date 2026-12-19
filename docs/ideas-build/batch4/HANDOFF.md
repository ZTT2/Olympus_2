# Ideas batch 4: living handoff

Read this first if you pick the work up. Items and status: [items.md](items.md). Worker brief: [BRIEF.md](BRIEF.md).
Project thread: "Build the 17 experimental idea picks" (Olympus project). Zack's rules: merge and push green work to master
yourself (fetch first, take the next free version and D number); after merging an app change run the Mac release
(`./Packaging/release.sh` on the MacBook via Remote Control, procedure in docs/updater-plan.md); Windows release.ps1
waits until Zack's PC is back (about 2026-12-25). The batch 3 thread is merging to master at the same time: always
fetch before renumbering, and do not run a Mac release while theirs is running.

## Setup (cloud container)
- `apt-get install dotnet-sdk-10.0` (Ubuntu 24.04 repos). PowerShell: tarball from GitHub releases
  (powershell-7.5.4-linux-x64.tar.gz) to /opt/pwsh, symlink /usr/local/bin/pwsh. NuGet reachable.
- `dotnet workload install wasm-tools` or the Olympus.Browser project fails the Release build.
- Workers: one git worktree per group under /home/user/wt/<group>, branch claude/b4-<group>.

## Plan
Wave 1: G1 (results over time), G2 (records and trust), G3 (CT imaging physics) in parallel → merge.
Wave 2: G4 (MR and clinical-image QA), G5 (rules and Claude) → merge.
Merge order inside a wave: smallest first; renumber SyncSchema and D-NEW rows at merge. Each wave raises the minor once.

## Log
- 2026-12-18: picks received (17 of 20), docs written; baseline check on master 2.104.1.
- 2026-12-19: baseline on Linux: Release build 0 warnings; tests 2489 passed, 1 failed, 3 skipped (45 min on 4 CPUs).
  Known Linux-only failure, not ours: SaveFailureRecoveryTests.A_staged_photo_that_could_not_be_moved_survives_closing_the_editor
  (FileShare.None does not block a move on Linux). Also symlink `powershell` to pwsh for the backlog check.
- Wave 1 started: G1, G3 workers on Opus, G2 on Sonnet; worktrees /home/user/wt/g1..g3.
- 2026-12-19: wave 1 workers done (usage limits stopped them twice; resumed with SendMessage). Integration branch
  claude/b4-wave1 = origin/master a3d0f2a + g1 + g2 + g3, version 2.108.0, SyncSchema 79 (G2 image hashes) and 80 (G3 size),
  D383 (G2) and D384 (G3). Release build clean. Sync review: no HIGH; 2 MEDIUM + LOWs being fixed on claude/b4-w1fix.
  Wave 2 started from claude/b4-wave1: worktrees /home/user/wt/g4 (Opus), /home/user/wt/g5 (Sonnet).
- Container: build with -m:2 and run tests with `Run-Tests.ps1 -Shards 2` or processes get OOM-killed (15 GB).
  More Linux-only failures seen by workers: SimMedRemoteTests x2 (no sockets), TestingDialogExtras photo name,
  TextHelperStoredBytes (timezone), ExportSchedule CSV line endings, ShieldingMaterialName hash, MissingDatabase.
- Disk: each worktree with a build is 5-11 GB; allowance ~69 GB. Remove merged worktrees promptly.
- 2026-12-19: batch 3 wave 1 landed on master first (2.109.0, SyncSchema 79-81, D383-D387). Wave 1 renumbered at merge:
  version 2.110.0, SyncSchema 82 (G2 image hashes) and 83 (G3 patient size, local only), D388 (G2), D389 (G3).
  Test failures that also fail on master (checked on origin/master a3d0f2a): InputPageEntryViewTests x2,
  NativePixelReaderTests import, DesignerViewsTests graph view, UiStyleServiceTests.No_style_moves_a_control parts 3/5/6(/9).

### 2026-12-19: wave 1 on master
- Merged to master as 21386c6d (2.110.0, SyncSchema 83, D388/D389). Built: B4.01-B4.04, B4.07, B4.08, B4.12, B4.13, B4.14, B4.20.
- Full Olympus_2.Tests did not finish in the cloud (90-min limit). The other test projects are all green. Filtered runs show no new failures against master.
- Mac release: coordinating with the batch 3 thread, which is releasing 2.109.0. The aim is one release.sh run for 2.110.0.
- Wave 2 (G4: B4.05, B4.06; G5: B4.09, B4.10, B4.15, B4.16, B4.18) is building from 3ca6da96. At merge, rebase onto master, take SyncSchema 84+, D390+ and version 2.111.0.
- Open LOW sync findings: #5 (display-name check), #7 (Entity vs EntityUid), #8 (more LiveWatch tests).

### 2026-12-19: wave 2 on master (2.111.0)
- G4 (B4.05 MR distortion map, B4.06 clinical CT image noise) and G5 (B4.09 fault-finder, B4.10 harmonisation, B4.15 draft from standard, B4.16 ask the regulations, B4.18 model lore). SyncSchema 84 (ClinicalNoiseUnits, ClinicalNoiseSeries), D390 (G4), D391 (G5).
- The G4 sync security review's 7 findings are fixed: clinical images now go to a memory stream (no temp file), Protocol Name only, the series hash is local only, the date is kept to the day, and the audit entry is on the Unit. Left over: the calling-AE allow-list for the clinical AE title.
- The G5 Opus review's 10 findings are fixed in fe448b55.
- Final check on Linux: Release build 0 warnings. Run-Tests -Shards 3 gave 16688 passed, 16 failed, 82 skipped. All 16 are Linux-only, flaky or also fail on master. SharedStyleTests x3 pass when run alone.
- Partial: harmonisation targets aren't saved, and it has no noise data source. Draft From Standard has no DB-backed "Add to draft" test.
- All 17 picks are built. Windows release.ps1 waits for Zack's PC.
