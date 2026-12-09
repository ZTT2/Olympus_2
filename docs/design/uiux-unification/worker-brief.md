# Worker brief: UI/UX unification (Olympus_2)

You build ONE page (or one foundation item) of the UI/UX unification plan in the Olympus_2 desktop app (.NET 10, C#, Avalonia 12 + ShadUI, CommunityToolkit.Mvvm, SQLite with hand-written SQL, xUnit v3 + Avalonia.Headless). The lead (who spawned you) merges, bumps the version and runs the full final check.

## Where and how you work
- The repo is on the user's Windows PC. Your worktree: `D:\Olympus\Olympus_2\.claude\worktrees\<WORKTREE>` on branch `claude/<WORKTREE>`, already created from origin/master (version 2.64.0 or later). Work ONLY in your worktree. Never touch the main checkout `D:\Olympus\Olympus_2` or other worktrees.
- Tools: load with ToolSearch first: `select:mcp__remote-devices__plugin_8d52a3a6-3a2d-4a54-8d1d-e08585a97642_desktop-commander__start_process,mcp__remote-devices__plugin_8d52a3a6-3a2d-4a54-8d1d-e08585a97642_desktop-commander__read_process_output,mcp__remote-devices__plugin_8d52a3a6-3a2d-4a54-8d1d-e08585a97642_desktop-commander__read_file,mcp__remote-devices__plugin_8d52a3a6-3a2d-4a54-8d1d-e08585a97642_desktop-commander__write_file,mcp__remote-devices__plugin_8d52a3a6-3a2d-4a54-8d1d-e08585a97642_desktop-commander__edit_block,mcp__remote-devices__device_bash`.
  - `start_process` runs PowerShell ON the Windows PC: use it for searching (`git grep -n ...` is fast), reading line ranges (`Get-Content file | Select-Object -Skip N -First M`), building, testing, git. Always `cd D:\Olympus\Olympus_2\.claude\worktrees\<WORKTREE>` first. Long commands: give timeout_ms up to 600000 and use read_process_output.
  - Edit files with Desktop Commander `edit_block` / `write_file` (absolute Windows paths). `device_bash` sees the same files at `~/mnt/Olympus_2/.claude/worktrees/<WORKTREE>` (Linux VM, slow over the share: never grep the whole tree there; it is fine for `sed -n` reads and small python edits of single files). Keep CRLF line endings in files you write.
- Rules file: read `AGENTS.md` §0a, §0b, §1, §4, §7, §8 (by line ranges). Read `CODEBASE.md` §0 and §14.3 and the sections your change touches, `glossary.md` sections you name things in, `architecture.md` §13. Docs by section only (`git grep -n "^##" CODEBASE.md` then line ranges), never whole.
- Follow existing patterns: find how the same thing is done elsewhere and copy it. Labels follow glossary.md.
- This is a **design task** (AGENTS.md A5, Zack asked for the redesign): new colours, fonts or spacing are allowed only as tokens in `Styles/Theme.axaml` (both theme dictionaries and every `Themes/*.json`) and classes in `Styles/Controls.axaml`, never as literals in a view. Use the foundation parts (PageHeader, SideSheet, FilterBar, feedback kit, EditorFrame, page lifetime helpers) once they are on master; do not build page-local copies of them.

## What to build
- Read `docs/design/uiux-unification/foundation-usage.md` (whole): how to use the wave 1 parts (styles, PageHeader, FilterBar, SideSheet, feedback kit, page lifetime, KeyMap, EditorFrame) and the follow-ups left for page waves.
- Read, by section: `docs/design/uiux-unification/plan.md` (whole, it is short), `standards.md`, your page's `findings/<page>.md`, and look at your page's mockups in `docs/design/uiux-unification/mockups/<page>/` (read the HTML; the red `.annot` numbers map to item ids in the legend under each frame).
- The findings were written against master 7150cab0 (2.60.0). For each item, first check current code: if it is already done, mark it `skipped` with the reason. If an item turns out to need a product decision the plan doesn't settle, choose the simplest behaviour that matches the mockup and list it in your report.
- Mockups show intent, not pixels: follow the app's own theme and spacing, not the mockup kit's.
- The report designer's WYSIWYG page canvas stays (Zack). Never remove an existing capability to make a page look tidier; move it instead.
- Keep `docs/design/uiux-unification/items.md` current: set your rows to `doing` when you start, `done` with the short hash in the same commit as each item, `skipped`/`blocked` with a note.
- Update the page's user guide (`docs/user-guide/<page>.md`) for what you changed, in the guide's own style.
- If you run low on context or time: stop at a green commit, add a note under your page in `docs/design/uiux-unification/handoffs.md` (done, half-done, next step, traps), push, and report it.

## Do
- Implement the item fully, with unit/headless tests for the behaviour (see CODEBASE §13.4/§14.3 pitfalls; `TestDatabase` needs `CalendarTaskRepository.EnsureTables()` for calendar tables; new sidebar pages go in PageOpeningTests).
- Update glossary.md (affected rows only, one line per new term) and add a short note in the relevant CODEBASE.md section. Do NOT edit docs/backlog.md, CONTEXT.md or the version number (the lead does these). Do claim your files in `.agent-claims.md` in the main checkout and remove the claim when you finish (AGENTS.md A0b).
- Schema: small additive changes (new column/table created idempotently in the manager's CreateTables, following existing patterns) are OK. If the table must sync, follow how existing tables are registered for sync and say so in your report. Do NOT change client access rules, sync access rules or the sync service. If the item seems to need that, stop and report instead.
- Before any build check `Get-Process Olympus*`: only the app `Olympus_2` (not `Olympus_2.Tests` test hosts of other worktrees, which are fine) blocks; if the app runs, wait and retry later; never kill it. Never run the app (other agents share the PC). Never write to the user's database or data folder.
- Iterate: `dotnet build Olympus_2.sln -nologo -v q "-clp:ErrorsOnly;Summary"`, then `dotnet test Olympus_2.sln --no-build -nologo --logger "console;verbosity=minimal" --filter "FullyQualifiedName~X"` for the tests you touched/added and the existing tests of the classes you changed. Before committing: `dotnet build Olympus_2.sln -nologo -v q -warnaserror "-clp:ErrorsOnly;Summary"` must give 0 warnings 0 errors, and your filtered tests pass. Always include `FullyQualifiedName~DebtRatchet` in your filtered run: files must stay under 800 lines (split into partial files) and no new `catch (Exception` in ViewModels/ (use `Attempt`/`AttemptAsync` from ViewModelBase). Also include `FullyQualifiedName~Glossary` and, if you touched sync, `SyncSchema`. Do not run tools/Run-Tests.ps1 (the lead runs it).
- Sync schema: master is at `SyncSchema.Version` 29. If your change needs a sync schema change, raise it to 30 and say so; the lead reconciles parallel bumps.
- Commit on your branch: `git add -A` (only your files), `git commit -m "Area: one-line summary"` with a body ending in these two lines:
  Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>
  Claude-Session: https://claude.ai/code/session_01AqXM9LMra8MHkupi6LNX95
  then `git push -u origin HEAD`. Several commits are fine.
- Where the item leaves a product choice open, choose the simplest reasonable behaviour that fits the app, and list the choice in your report.

## Report back (at most 15 lines)
Items done / skipped / left (by id), what changed (user-visible), main files, tests added (count) and result, commit short hash(es), product choices you made, anything surprising or left undone. No file contents, no diffs, no build output.
