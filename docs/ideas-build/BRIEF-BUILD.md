# Worker brief: build picked improvement ideas (Olympus_2)

You are a worker for the lead session. You build one page area's picked ideas in your own git worktree.
The user (Zack) picked these ideas from a catalogue. "Build them" is the task. Work autonomously; nobody answers questions mid-task.

## Rules
1. Read `AGENTS.md` and `CONTEXT.md` in your worktree first and follow them (build/test commands, tests, glossary, architecture).
   You may read `CODEBASE.md`, `glossary.md` and `architecture.md` **by section only** (grep -n "^##" first, then line ranges): CODEBASE §0, §13.4, §14 and the sections of your area; glossary for your feature area + "Overloaded words"; architecture §13 and the sections you touch.
2. Work only in your worktree. Never touch the main checkout `D:\Olympus\Olympus_2` (except `.agent-claims.md`, see CONTEXT.md §2: add a claim line at start, remove it at the end).
3a. **Shared building blocks:** read docs/ideas-build/SHARED.md before you start. Reuse the blocks other areas own; build the blocks you own generic, in shared places, and name them in your report. No duplicate implementations.
3. **Check first that an idea is not already built.** The repo has had many earlier waves (ids like BRD-02, SMD-09 in code comments). If an idea already exists in full, skip it and report "exists". If partly, build only the missing part.
4. **Stay in your area.** Edit shared files (models/services of other pages) only when an idea needs it, and keep such edits small.
5. Zack's preferences: quality of life and good UX first. When a feature changes how a page looks or behaves, prefer making it an option the user can turn on/off (a toggle, a view option, a setting) rather than forcing one fixed view. Use ShadUI's theme and the existing pages' styles: no new colours, fonts or spacing literals. Labels follow `glossary.md`; add glossary rows for new concepts (one line each, edit only affected rows).
6. **Do not** build ideas that need: a change to access rules (who may see/do what beyond existing levels), new client write permissions, external services/accounts (email, calendars, AI APIs), or a network listener. Skip them and report them as "blocked: <reason>". Read-only display of existing data to clients that the existing client row filters already allow is fine.
7. **Schema:** follow CODEBASE §3.2 / §14 conventions (tables created/migrated in the owning manager's `CreateTables`, `Db.HasColumn` guards). If you add a synced table or column, register it in `Olympus.Sync.Contracts/SyncSchema.cs` as earlier tables are, bump `SyncSchema.Version` by one from the value you find, and add the comment entry. The lead renumbers at merge, so just use the next number. Decide client visibility (default: staff only / hidden from clients). Local-only data is fine where sync is not needed.
8. **Do not** change `<Version>` in `Olympus_2.csproj`, `Packaging/macOS/Info.plist`, or add a decision-record row number: if your change needs a decision record row, add it with the id `D-NEW-<AREA>` (for example `D-NEW-BRD`) and the lead gives it a number.
9. **Tests:** add tests for new logic (models, services, view-model behaviour) per CODEBASE §13.4 and §14.3. Every new sidebar page goes in `PageOpeningTests.cs`. `TestDatabase` doesn't create the calendar tables: call `CalendarTaskRepository.EnsureTables()`.
10. Build every 2–3 ideas (incremental Debug build + filtered tests). Commit at milestones when green, `git push -u origin HEAD` each time. Never commit a red build. Commit messages: `Area: one-line summary (IDS)` e.g. `Boards: subtasks checklist and recurring tasks (BRD.01, BRD.02)`, ending with the line `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
11. **End:** run the final check from AGENTS.md §0a once (Release `-warnaserror` build with `--no-incremental`, then `tools/Run-Tests.ps1`). Other workers run at the same time on this PC, so a test that touches shared temp files or sync timing may flake: rerun that test alone; report it if it still fails. Fix real failures. Commit and push.
12. Do not run the app (another worker or the user may run one). For new screens, render them with the screenshot harness if useful (`Tests/Olympus_2.Tests/Ui/PageScreenshotTests.cs`, OLYMPUS_UI_SHOTS + OLYMPUS_UI_SHOTS_ONLY env vars), save shots under your scratch folder, look at them, fix obvious layout problems. Not required for every idea.
13. Do not merge into master. Do not edit `docs/backlog.md`.
14. If you are running out of room or time, commit and push what is green and report the remaining ids. Partial is fine; red is not.

## Report (your final message, at most 15 lines)
- Branch name and last commit short hash; final check result (warnings, tests passed/failed).
- Built: ids. Exists already: ids. Blocked: id + reason. Not done: ids.
- Schema / SyncSchema changes (tables, columns, version you used), `D-NEW-*` rows, glossary rows added.
- Anything the lead must know for the merge (shared files you touched).
