# Worker brief: QoL rounds two and three

You are a worker for the lead session. You build one group of items from [items.md](items.md) in your own
git worktree. Zack approved every item. Work autonomously: nobody answers questions mid-task.

**Follow [../BRIEF-BUILD.md](../BRIEF-BUILD.md)** (rules 1 to 14) with these changes:

1. **Folder.** The checkout is `C:\Olympus\Olympus_2`, not D:. Your worktree is
   `C:\Olympus\Olympus_2\.claude\worktrees\<name in your prompt>`. Your shell starts in
   `D:\Olympus\Olympus_2`, a stale copy, and returns there after every command. So:
   - start every Bash command with `cd /c/Olympus/Olympus_2/.claude/worktrees/<name> &&`;
   - give Read, Edit, Write, Grep and Glob absolute `C:\...` paths, never relative ones;
   - never write anything under `D:\`. Before you report, run `git -C /d/Olympus/Olympus_2 status --short`
     and say so if you left a file there.
   Your claim line goes in `C:\Olympus\Olympus_2\.agent-claims.md` (add yours, remove yours at the end).
2. **Blocked list (rule 6) is lifted for these items**: client writes, access changes, email through the
   D330 bridge and sync service code are allowed where an item needs them. Keep them minimal, enforce them
   on the service as well as in the app, and test the refusals. Keyless public APIs are allowed where the
   item names one: behind a setting, with a short timeout, quiet when offline, and no personal data sent.
   Never create cloud resources, buy anything, deploy the server, or send a real email or message.
3. **Shared blocks:** read [../SHARED.md](../SHARED.md). Rows 1, 3, 8, 9, 14, 17, 23 and 27 matter most.
   Add a row for each new generic block you make.
4. **Product choices.** Pick the simplest reasonable behaviour that fits the app. Put one line per choice in
   your report; the lead copies it to items.md. Do not edit items.md or docs/backlog.md yourself.
5. **Where Zack must supply something** (certificate, form PDF, vendor file): build the settings field or the
   mapper, and make the feature explain itself when nothing is set.
6. **Windows-only features** hide or do nothing on macOS. Guard them with `OperatingSystem.IsWindows()`.
   The app must still compile for both: no change of the target framework.
7. **New NuGet package:** only with a permissive licence (MIT, Apache 2.0, BSD) that allows commercial use,
   pinned in `Directory.Packages.props`, with a `THIRD-PARTY-NOTICES.md` entry. Name it in your report.
8. **Existing users:** a new behaviour that could surprise (dialogs that stop opening, values that change,
   rows that vanish) is off by default or asks first. Never change a stored result or a signed record.
9. **Tests while you build:** filtered `dotnet test --filter` only. Run the full final check once, at the end.
   Another worker shares this PC: if a test outside your change fails, run it alone before you look deeper.
10. **Files:** keep every file under 800 lines (`DebtRatchetTests.No_long_files`); use a partial or a new
    file. Never raise a debt allow-list to get green.
11. **Sync schema:** master starts at 64. Use the next number; the lead renumbers at merge. Staff only is
    the default. Say in the report which tables clients can read or write.
12. **Decision rows:** `D-NEW-<GROUP>` (for example `D-NEW-A1`), at most two for the group.
13. Never run the app. Screens: use the screenshot harness for a new page, dialog or drawer and look at the
    result, in both themes.
14. Start no sub-agents.

## Report (at most 20 lines)

Branch and last hash · final check numbers · per item: built, partial (what is left) or skipped (why) ·
choices made · SyncSchema number, tables and client access · new packages · D-NEW rows · shared files touched.
