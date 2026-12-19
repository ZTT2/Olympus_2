# Ideas batch 3: living handoff

Read this first if you pick the work up. Items and status: [items.md](items.md). Worker brief: [BRIEF.md](BRIEF.md).
Project thread: "Build the 35 batch-3 picks" (Olympus project). Zack's rules: merge and push green work to master
yourself (fetch first, take the next free version and D number); after merging an app change run the Mac release
(`./Packaging/release.sh` on the MacBook via Remote Control, procedure in docs/updater-plan.md); Windows release.ps1
waits until Zack's PC is back (about 2026-12-25).

## Setup (cloud container)
- `apt-get install dotnet-sdk-10.0 powershell` (Ubuntu 24.04 repos); NuGet reachable. Clean Release build ~3 min.
- Workers: one git worktree per group under /home/user/wt/<group>, branch claude/b3-<group>.

## Plan
Waves: (1) G1 + G2 + G3 in parallel → merge. (2) G4 + G5 → merge. (3) G6 + G7 → merge.
Merge order inside a wave: smallest first; renumber SyncSchema and D-NEW rows at merge.

## Log
- 2026-12-18: picks received (35), docs written, baseline check on master 2.104.1 running.
- 2026-12-18: baseline full Run-Tests on master in the cloud: 58 min, one Olympus_2.Tests shard OOM-killed (exit 137) while 3 workers built, JoiningTests sync test timed out under load. Rule from now: workers run the Release build + filtered tests only; the lead runs the full suite at merge with workers idle (try `-Shards 2`). Run-Tests' backlog check calls `powershell`, absent on Linux (harmless).
- 2026-12-19 00:55Z: usage limit hit; all workers stopped and were resumed ~03:55Z. State then: G3 done + review fixes (02a3b58, awaiting full suite + merge); G1 968e10c; G2 d96bec3 (+uncommitted); G4 uncommitted only; G5 2a7554e (B3.21 done). If a session dies, resume from each branch's last commit and the dirty worktree under /home/user/wt.
- 2026-12-19 05:11Z: second usage limit; resumed 08:52Z. State: G1 9eeb915 and G3 02a3b58 reviewed+fixed, merged into integration branch claude/b3-wave1 (worktree /home/user/wt/int, local only, not pushed). G2 459c623 built (Zack approved fetal patient details on the server 2026-12-19, switch on by default), review in progress. G4 review fixes in progress. G5 Release build green, filtered tests pending. Next: merge G2 + G4 into wave1 (renumber SyncSchema 80, 81), full suite, version 2.105.0, push master, Mac release.
- 2026-12-19: wave 1 (G1-G5, B3.01-B3.27) merged on claude/b3-wave1 with master 2.107.2 → 2.109.0, SyncSchema 81 (G1 79, G4 80, G2 81), D384-D387. Merge fixes: TestSessionEditor grid close, OnCallRota break, compliance rail now hosts Radiation Safety via ContentControl, Data menu items moved into master's new toolbar. G2 got a sync-security review (5 fixes in 9be32a7). Later: a client's own Users row still accepts name/contact columns (pre-existing, AccessRules.IsOwnProfileEdit).
- Next: G6 (B3.28-B3.32), then G7 (B3.33-B3.35).
- 2026-12-19: wave 2 (G6a, G6b, G7; B3.28-B3.35) merged on claude/b3-wave2 → 2.111.0, SyncSchema 84 (retention) and 85 (floor map doors), D390-D393. Each group had a security and/or correctness review by a stronger model, two rounds for the PHI scan. Partial: B3.29 (no OCR), B3.32 (photos need a Claude key), B3.35 (2D, no AR anchoring). Later: photo/import attach paths skip the PHI scan; ordinary imported-result undo ignores holds; a client's own Users row accepts name/contact columns.
