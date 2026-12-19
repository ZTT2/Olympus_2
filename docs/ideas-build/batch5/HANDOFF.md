# Ideas batch 5: living handoff

Read this first if you pick the work up. Items and status: [items.md](items.md). Worker brief: [BRIEF.md](BRIEF.md).
Project thread: "Build the batch 5 picked ideas" (Olympus project). Zack's rules: merge and push green work to master
yourself (fetch first, take the next free version and D number); after merging an app change run the Mac release
(`./Packaging/release.sh` on the MacBook via Remote Control, procedure in docs/updater-plan.md); Windows release.ps1
waits until Zack's PC is back (about 2026-12-25). The batch 3 and batch 4 threads merge to master at the same time:
always fetch before renumbering, and never run a Mac release while another thread's is running.

## Setup (cloud container)
- `apt-get update && apt-get install dotnet-sdk-10.0` (Ubuntu 24.04). PowerShell: tarball
  powershell-7.5.4-linux-x64.tar.gz from GitHub releases to /opt/pwsh, symlink /usr/local/bin/pwsh. NuGet reachable.
- Workers: one git worktree per group under /home/user/wt/<group>, branch claude/b5-<group>. 4 CPUs, 15 GB: at most
  3 workers at once; workers run Release build + filtered tests, the lead runs the full suite at merge with workers idle.

## Plan
Wave 1: G1 (DR detector), G3 (nuclear medicine), G5 (mammo, MR and fluoro dose) → merge.
Wave 2: G2 (CT and MR analysis), G4 (CT patient dose) → merge.
Wave 3: G6 (records, sync and search), G7 (practice tools) → merge.
Merge order inside a wave: smallest first; renumber SyncSchema and D-NEW rows at merge. Each wave raises the minor once.

## Log
- 2026-12-19: picks received (28 of 30: all but #7 Leeds TOR scoring and #24 send reports to PACS). Docs written.
- 2026-12-19: wave 1 started (G1, G3, G5 workers, Sonnet), worktrees under /home/user/wt.
