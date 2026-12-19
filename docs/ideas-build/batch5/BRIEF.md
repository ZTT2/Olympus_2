# Worker brief: ideas batch 5 (cloud build)

You are a worker for the lead session. You build one group of items from [items.md](items.md) in your own git
worktree. Zack picked every item. Work autonomously: nobody answers questions mid-task.

**Follow [../BRIEF-BUILD.md](../BRIEF-BUILD.md)** (rules 1 to 14) and the QoL changes in [../qol/BRIEF.md](../qol/BRIEF.md)
items 2 to 12, with these changes for the cloud container:

1. **Folder.** Linux container, no Windows paths. Main checkout `/home/user/olympus_2` (do not edit it).
   Your worktree: `/home/user/wt/<group>` on branch `claude/b5-<group>` (the lead created it). Start every Bash command
   with `cd /home/user/wt/<group> &&`. Use absolute paths in Read/Edit/Write/Grep/Glob. Skip `.agent-claims.md`.
2. **Commands.** Iterate: `dotnet build Olympus_2.sln -nologo -v q "-clp:ErrorsOnly;Summary"` and filtered
   `dotnet test Tests/Olympus_2.Tests --no-build -nologo --filter "FullyQualifiedName~X"`. Final check once at the end:
   `dotnet build Olympus_2.sln -c Release -nologo -v q --no-incremental -warnaserror` then
   `pwsh -NoProfile -File tools/Run-Tests.ps1`. Other workers build on the same 4 CPUs: expect slow builds, and run a
   flaky-looking failure alone before digging. Give long commands a 10 minute timeout.
3. **Windows-only behaviour** (screen picking, serial ports, Hello) must compile and degrade on Linux/macOS.
4. **Push** with `git -c push.negotiate=true push -u origin HEAD`. Commit messages end with
   `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
5. **Network:** NuGet works. No other downloads at runtime in tests. Never deploy, send email, or call paid APIs.
6. **Decision rows** `D-NEW-B5<group>`; **SyncSchema**: use the next number from what you find; the lead renumbers.
7. Product choices: simplest reasonable behaviour, off by default when it could surprise. One line per choice in the report.
8. Do not edit items.md, HANDOFF.md, docs/backlog.md, `<Version>` or Info.plist.
9. Start no sub-agents. If you run low on room, commit and push what is green and report what is left.

## Report (at most 20 lines)
Branch and last hash · final check numbers · per item: built / partial (what is left) / skipped (why) · choices ·
SyncSchema number, tables, client access · new packages · D-NEW rows · shared files touched.

## Batch 4 extras
- These are experimental, physics-heavy items. Get the physics right and cite the method (AAPM report number, paper) in code comments and the glossary row. When unsure of a published constant, make it an editable setting rather than inventing one.
- Every new analysis gets unit tests with synthetic inputs whose answer is known (e.g. a generated grid with a known warp, a synthetic tapered phantom with known mA).
- Claude-backed features (G5) follow the RES.06 pattern: key in Administration, rules fallback, nothing personal sent, results marked AI-made. Tests never call the API.
- Batch 5 specifics: many items read **raw (For Processing) images**. Put one shared "raw image required" check (Presentation Intent Type / Pixel Intensity Relationship, plus a linearity note) in Olympus.PhantomQa and reuse it; the G1 worker owns it, others call it if present or add a small local check.
- New analysers go in `Olympus.PhantomQa/<Modality>/` like the existing ones (`PhantomAnalysis` shape, keys, Manual rows for by-eye parts) and plug into the DICOM viewer's phantom analysis menu the same way the existing analysers do. Where a practice suite already has a typed row for the quantity, the analysis fills that row instead of adding a new one.
- Patient data: anything that reads clinical images (B5.21) computes on arrival and keeps only numbers, never pixels or patient identifiers, opt-in per unit, off by default.
