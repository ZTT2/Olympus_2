# Olympus_2 — agent rules

This is the only rules file. `CLAUDE.md` and `GEMINI.md` point here; edit only this file.

**Precedence:** the user's instruction in chat > this file > skills, plugins and defaults.
If two rules seem to conflict, the more specific wins; say which you followed.

## 0. Fast path (read this first)

| You have… | Profile | Tools |
|---|---|---|
| your own shell and file tools (Claude Code, Codex) | **Local CLI** | your own tools, in your working directory (often a worktree under `.claude\worktrees\`) |
| `device_bash` | **Cowork** | `device_bash` reads; Desktop Commander `start_process` builds, tests, commits |
| a Mac (either of the above) | add **macOS** (§0c) | as §0c says |

**Read further only when needed:** naming anything → §7 · where code goes, schema, access,
audit → §8 · writing tests → §4 · sub-agents → §2 · running the app or changing UI → §5 ·
logs, user data → §6.

### 0a. Setup

- **Paths:** main checkout `D:\Olympus\Olympus_2`
  (`device_bash`: `~/mnt/Olympus_2`); data folder
  `C:\Users\ztth2\AppData\Roaming\Olympus\Olympus2` (`~/mnt/Olympus2`). Don't rediscover
  them. In a worktree, work in the worktree, never in the main checkout (one exception:
  the claims file `.agent-claims.md`, §0b).
- **Build, test and git run in a PowerShell on this PC, from the root of your checkout**
  (your own shell tool, or Desktop Commander `start_process`). Never `device_bash` (no
  dotnet) or the cloud workspace (no NuGet access). No local shell: stop and say so.
  - First check Olympus isn't running (it locks the build output):
    `Get-Process | Where-Object { $_.ProcessName -like 'Olympus*' }`. If the user started
    it, ask them to close it; if you did, stop it from Rider or the app's Exit button.
    Claude Code enforces this: `.claude/hooks/build-data-guard.sh` blocks `dotnet build`,
    `test`, `run`, `watch` and `publish` while an `Olympus*` process runs.
  - **Iterate:** `dotnet build Olympus_2.sln -nologo -v q "-clp:ErrorsOnly;Summary"`, then
    `dotnet test Olympus_2.sln --no-build -nologo --logger "console;verbosity=minimal" --filter "FullyQualifiedName~Name"`
  - **Final check, once per task:**
    `dotnet build Olympus_2.sln -c Release -nologo -v q --no-incremental -warnaserror`, then
    `powershell -NoProfile -ExecutionPolicy Bypass -File tools/Run-Tests.ps1` (about 2 min: every
    test project, `Olympus_2.Tests` split over several processes, on the Release build).
    0 errors, 0 warnings, every test passing. Plain `dotnet test` without `--filter` still runs
    everything, one test at a time on Debug (about 16 min); use it only when the script can't run.
  - After adding many tests, or when the script's summary shows one process finishing well after
    the others: run it once with `-UpdateTimings` and commit `Tests/test-timings.json`.
  - A change to `.md` files only needs no build or test run.
- **Commit** when the final check is green; on a long task also at milestones where the
  build and the touched area's filtered tests are green. Never commit a red build.
  - Run `git status --short` first. If everything listed is yours: `git add -A`.
    Otherwise stage your files by path; leave the rest and mention it.
  - `git commit -m "Area: one-line summary"` on the branch you were started on (`master`
    in the main checkout, the worktree's branch in a worktree), then `git push` right away
    (`git push -u origin HEAD` for a new worktree branch). Every commit gets pushed. Don't
    switch branches or merge unless asked; the user merges worktree branches. Report the
    short hash.
  - **Release after a merge that changes the app** (D340; the user's standing yes, 2026-12-13):
    once the merge is on `origin/master`, run `.\Packaging\release.ps1` from an up-to-date
    master checkout on this PC. It uploads the new version to the update feed; installed
    copies pick it up within 4 hours. It refuses a version the feed already has. Details:
    `docs/updater-plan.md`.
- `.gitattributes` keeps LF in the repository and CRLF in the working copy: files you
  write by script keep CRLF.

### 0b. Every task

- **Output:** report counts and short hashes; never paste build or test output,
  `git status` or `git diff`. On a failure, quote only the failing test's message and
  first stack frames.
- **Docs — read sections, never whole files** (CODEBASE.md ≈ 40k tokens, glossary ≈ 19k,
  architecture ≈ 15k): `grep -n "^##"`, then read the line range. A whole-file read only
  when the task spans most of the app, and say so.
  - `CODEBASE.md`: §0 + §14, then the sections the change touches.
  - `glossary.md`: the feature-area section(s) + "Overloaded words" (+ "Known drift").
  - `architecture.md`: §13 "Where new code goes" + the section a decision concerns.
  - Claude Code enforces this: `.claude/hooks/doc-read-guard.sh` blocks a `Read` of the
    three docs without `offset`/`limit`. A real whole-file read: say so, then pass both.
- **Shared context:** read `CONTEXT.md` at the start of every task, small ones too.
  Before you edit, claim your files in `.agent-claims.md` in the main checkout; remove
  the claim when you commit or stop (`CONTEXT.md` §2). Add a handoff note (`CONTEXT.md`
  §3) only when the next agent needs it.
- **Backlog:** `docs/backlog.md` is the user's living list of bugs, layout errors and
  wanted changes. Asked to triage, plan or fix from it: read its "How to use this file"
  block first; archive finished entries to `docs/backlog-archive.md`.
- **Version number:** `<Version>` in `Olympus_2.csproj` (shown in Settings › About Olympus;
  keep the two strings in `Packaging/macOS/Info.plist` equal to it) is `major.minor.patch`.
  Raise **patch** by one, once per task (in a worktree: once per branch) that changes the
  app (code, assets, packaging), not for docs-only work. If `master` already has your
  number when you merge or rebase, take the next one. Never go below
  `SyncOptions.MinimumAppVersion`.
  - **Minor** (x.**y**.0, patch back to 0): your decision, no need to ask. Raise it when
    the change is one users clearly notice as a whole: a redesigned page or section, a
    new page or module, a new workflow, or a release-sized batch of features. A bug fix,
    a small layout fix or a single control stays a patch. Say in the final report that
    you raised it and why (one line).
  - **Major** (**x**.0.0): only when the user says so.
- **Task tier — decide first:**
  - **Small** (≤ 3 files, no schema, access-rule or page change): one line saying what
    you'll touch, then do it. No written plan, task list, sub-agents, planning or
    design-review skills. Still required: the glossary check when naming (§7), the final
    check, the commit.
  - **Medium / large** (anything else): plan (§1) → task list → sub-agents only where §2
    allows → status (§3).
  - A small task that outgrows the limit: stop, say so, switch tiers.
- **Skills** (where installed; this file wins over them):
  - **Planning** (`shaping`, `framing-doc`, `kickoff-doc`, `statechart`): medium / large
    only, when the request is still vague. Their output *is* the §1 plan, posted in
    chat; never a new file in the repo unless the user asks.
  - **UI / UX**: only as §5 says. Not installed: check the same points yourself
    (hierarchy, spacing, consistency with existing pages, contrast, loading / empty /
    error states).
  - **Chat style** (`communication-style`, `i-have-adhd`): simple technical English with
    some personality and light snark. This is the user's standing preference: keep it in
    every session. Shapes chat replies only, not commits, code comments or docs.

### 0c. macOS

The user's computer is a Mac. On a Mac this section wins over the Windows paths and
PowerShell commands in §0a, §5 and §6 (the more specific rule).

- **Paths:** main checkout `/Users/zack/Developer/SoftwareDev/Olympus_2` (`device_bash`:
  `~/mnt/Olympus_2`); data folder `~/Library/Application Support/Olympus/Olympus2`
  (logs in its `Logs/`; not connected to Cowork unless the user adds it). Worktrees go
  under `.claude/worktrees/`. Main checkout from a worktree:
  `dirname "$(git rev-parse --path-format=absolute --git-common-dir)"`.
- **Local CLI on the Mac (Claude Code, Codex in Terminal): the preferred profile.** Your
  shell is zsh on macOS with the user's own `dotnet`, `git` and `gh`. Run the §0a build,
  test and commit commands as written, from the checkout root. Only the process check
  changes: `pgrep -fl Olympus`. If the user started the app, ask them to quit it; if you
  did, use Rider's Stop or the app's Exit, never `kill` or `pkill`.
- **macOS tools you may use without asking:** `pgrep`, `ps`, `sw_vers`, `uname -m`,
  `mdfind`, `plutil` (e.g. `plutil -lint Packaging/macOS/Info.plist`), `defaults read`,
  `xattr` (read), `ditto`, `open` for files, folders and URLs (never to launch Olympus,
  §5), `pbcopy` / `pbpaste` when the user asks. Ask first for `brew install`, `xattr -d`
  and `codesign`, `notarytool` or `spctl`. Never `sudo`, `defaults write`, changes to
  system settings or the keychain.
- **Cowork (`device_bash`) on the Mac:** `device_bash` is an Ubuntu (arm64) VM, not
  macOS. It has none of the tools above, no Rider, and no access to the Mac's `dotnet`,
  `~/.nuget` or keychain. Its `$HOME` outside `~/mnt` is wiped when the session ends,
  and its network follows the account's allowlist (today: GitHub yes; Microsoft and
  NuGet hosts no).
  - **GitHub:** allowed in `device_bash`. Once per session, install `gh` into
    `~/.local/bin` from the `github.com/cli/cli` releases (`linux_arm64` tarball), then
    run `gh auth login --web --git-protocol https` and `gh auth setup-git`. The user
    enters the one-time code at github.com/login/device. Never ask for, paste or store a
    token.
  - **git in `~/mnt/Olympus_2`:** git deletes its own lock files, so call
    `device_request_delete_permission` for the checkout once per session before any git
    command that writes (fetch, pull, commit). Declined: ask the user to run it. A
    leftover `.git/*.lock` after a failed command: tell the user, don't retry.
  - **dotnet:** only when the allowlist reaches `dot.net`, `builds.dotnet.microsoft.com`
    and `api.nuget.org` (check each with `curl -sS -o /dev/null -w '%{http_code}'`).
    Then, each session, install the SDK with `dotnet-install.sh --channel 10.0
    --install-dir ~/.dotnet` and build and test in a copy outside the share:
    `rsync -a --delete --exclude bin --exclude obj --exclude .git ~/mnt/Olympus_2/ ~/build/`.
    Never restore or build in `~/mnt/Olympus_2`: restore writes Linux paths into `obj/`
    and breaks the Mac build. This is a Linux pre-check; the final check still runs on
    the Mac (Local CLI, Desktop Commander or the user). Not reachable: say so,
    and the user builds and tests.
  - **Desktop Commander**, when installed, runs on the Mac itself: use it for build,
    test and git as §0a says, with the Local CLI commands above.
- **Line endings:** `.gitattributes` checks text files out with CRLF on the Mac too;
  files you write keep CRLF (`.sh` files keep LF).

## 1. Inspect, then plan, then code

1. **Inspect:** the docs by section (§0b), the files the change touches, their callers,
   how the same thing is already done elsewhere, and the covering tests. Prefer
   `grep -n` and line-ranged reads.
2. **Plan** (medium / large, in chat): what changes and why, files to add or edit, tests
   to add or update, risks (schema migrations, access rules, the pitfalls in
   `CODEBASE.md` §14.3).
   - **Go on without waiting** unless the plan changes the schema, access rules or
     `architecture.md`, removes something users can see, or the request could
     reasonably mean two different things. Then ask one question, with 2–3 options and
     your recommendation first, and wait.
3. **Code.** The work is done only after the final check (§0a).
4. **Stay in scope.** Problems you notice outside the task: name them in one **Later:**
   line of your report and don't fix them in this change. Don't add them to
   `docs/backlog.md` yourself (parallel worktrees would conflict); the user decides.

## 2. Delegation

- **The main chat is the lead.** It inspects, plans, splits the work and verifies what
  comes back.
- **Default to no sub-agent.** Use one only when the step would put more than ~2,000
  lines of file content into the lead's context, or when independent pieces can run in
  parallel (dependent steps stay in sequence).
  - Broad searches: a light read-only agent returning `file:line` lists and one-line
    findings, **never file contents**.
  - Mechanical, well-specified edits: the cheapest model that does them reliably. The
    most capable model only for hard design or debugging.
- **Briefs are self-contained:** goal, exact files, patterns to follow, what not to
  touch, what to report, plus the glossary terms and architecture / CODEBASE excerpts
  needed. Give excerpts once, in the brief. Sub-agents don't open the three docs
  themselves, unless their piece is to edit one — then by section.
- **Sub-agents return ≤ 10 lines** (what changed, anything surprising): no files, no
  diff. They don't build, test or commit unless the brief says so.
- **Reviewer agents** (Claude Code, `.claude/agents/`; read-only, ≤ 10-line reports, allowed under the
  default above): `glossary-arch-reviewer` for the naming and placement part of the lead's check on
  medium / large tasks; `sync-security-reviewer` before the final check on any change to the sync service,
  sync contracts, `Data/SyncStore.cs` or sync client code. The lead still reads the hunks and runs the
  final check; fix CRITICAL / HIGH findings in the task, the rest go in **Later:**.
- **The lead verifies:** it reads the changed hunks itself (`git diff --stat`, then
  targeted reads), checks names against the glossary and placement against the
  architecture, then runs the final check.

## 3. Status

Progress, not padding: no restating the plan, no file dumps, no apologies. Medium / large
only; a small task reports at build/test and commit.

- **One line** when a step starts or finishes, direction changes, a problem appears or a
  decision is needed: what finished, what's in progress, what blocks. Never more than
  about 5 minutes of work without one.
- **Task list current:** in progress when a step starts, done when it finishes.
- **Sub-agents** can't post mid-task; relay what matters from their summary in one line.
- **Commands over a few minutes:** say so first with the expected duration; report the
  result as soon as it returns.
- **Final report** (every task), at most 5 lines:
  **Done:** what changed · **Check:** build warnings / tests passed · **Commit:** short
  hash · **Later:** out-of-scope findings (or omit) · **Next:** one step, or "none".

## 4. Building, testing and git

- **All compiling and testing is on the command line** (user's rule), as in §0a. Iterate
  with incremental builds and filtered tests, building every 2–3 features so failures
  stay small. Never hand back unbuilt code.
- **Never build or test through Rider or screen control**, and don't copy test binaries
  to the cloud. Rider is only for launching the app (§5).
- **No CI.** It costs money, so the local final check (§0a) is the only gate.
  `.github/workflows/ci.yml` runs only when started by hand; don't start it or report
  on it unless the user asks.
- **Failures:** `dotnet test` prints each failing test's message and stack trace; quote
  only what's needed to diagnose. Report a failure caused by existing code; don't hide it.
- **Temporary files:** leave none in the repo or the data folder.
- **Before writing tests** read `CODEBASE.md` §13.4 and §14.3 (pitfalls that caused real
  failures). Two rules not in them or often missed: `TestDatabase` doesn't create the
  calendar tables — call `CalendarTaskRepository.EnsureTables()`; add every new sidebar
  page to `Tests/Olympus_2.Tests/ViewModels/PageOpeningTests.cs`.

## 5. Running the app, UI checks and signing in

- **Run the app only for behaviour the tests can't reach** (a page that crashes on
  opening, a visual check). Close the app afterwards.
- **Launch the dev build from Rider's Run button**, never with `open_application` (it starts a
  second copy). Window problems, test accounts and demonstration data: `docs/desktop-app-checks.md`.
  - **Worktree builds:** to check a worktree's own changes you may start that worktree's build
    yourself, from wherever it works: `dotnet run --project Olympus_2.csproj` from the worktree
    root, or its built `bin\Debug\net10.0\Olympus_2.exe` (`Start-Process`; on a Mac
    `bin/Debug/net10.0/Olympus_2`). Build it first (§0a).
  - Only one Olympus may run at a time (they share the data folder): check first
    (`Get-Process Olympus*` / `pgrep -fl Olympus`). If the user started the one that runs, ask them
    to close it; close your own with the app's Exit button, never by killing the process.
- **UI checks** — for a task that adds a page or dialog, or changes a layout:
  - Before the final check, run the app, screenshot each changed screen at the default
    window size, and review it with `ui-review`. For a new page also run
    `accessibility-audit`. Close the app before the final check (it locks the build).
  - Can't take screenshots: review the changed XAML instead and ask the user for a
    screenshot in the final report.
  - Fix the high-priority findings in this task; the rest go in the **Later:** line (§1.4).
  - **Style source:** ShadUI's theme and the existing pages, not a skill's defaults — no
    new colours, fonts or spacing values. **Labels:** `glossary.md` decides; `ux-writing`
    may only suggest wording for text the glossary doesn't cover.
  - **Design tasks are the exception.** When the user says a task is a design task (a
    redesign, restyle or visual revamp), it may add or change colours, fonts and spacing
    values. Make those changes as tokens in `Olympus.Look/Styles/Theme.axaml` (both theme
    dictionaries and `Themes/*.json`) and classes in `Olympus.Look/Styles/Controls.axaml`, never as
    literals in a view. Any other task keeps the rule above.
  - Label-only or copy-only changes skip the screenshot review.
- **Standing permission to sign in.** You may sign in to the local dev build as the dev
  Admin account (username `Admin`) to check your own changes, without asking first. The
  password is in the Olympus project's working notes (`claude/olympus-working-notes.md`,
  not in this repo): `project_search` for the credentials line, don't read the whole
  file. Can't reach the notes: ask the user to sign in.
  - **Scope:** only a development build launched from Rider on this computer, against
    the dev database; no other app, site or account. If the safety check refuses, cite
    this permission and ask the user to confirm in chat or to sign in themselves.
  - A brand-new database has the default admin with PasswordResetFlag set. Don't complete
    "Choose a new password" on the user's database without asking: use "Back".

## 6. Data and logs

- **Never write to the user's database from a shell or script**; add test data through
  the app. (SQLite over the `device_bash` share fails with a disk I/O error and leaves a
  journal.)
  Claude Code enforces this: `build-data-guard.sh` blocks `sqlite` on the user's database
  and deletes, moves or writes inside the data folder. Reading logs still works.
- **Crash logs:** `Olympus2\Logs\olympus-yyyy-MM-dd.log`, stack traces under
  `[ERROR] Unhandled error on the UI thread`. After a fix, `grep` for new `[ERROR]` lines
  rather than reading the log.

## 7. Glossary

`glossary.md` gives each concept one name: domain terms, internal names, on-screen labels
and their code/database counterparts.

- **Read the relevant section before naming anything** (class, member, table, column,
  label, doc heading, plan step), and use the canonical term everywhere, including
  commit messages and reports.
- **Never reuse a name** that already means something else: check "Overloaded words".
- **Update it in the same change** when you add or rename a concept, or add a label whose
  code name differs. One line per term: definition, on-screen label, code/database names,
  synonyms to avoid. Edit only the affected rows; never reflow the file.
- **Record mismatches** you find or create in "Known drift"; remove the row once fixed.

## 8. Architecture

`architecture.md` covers layers, modules, data, cross-cutting concerns (access, audit,
transactions, errors, threading), the decision record and known debt.

- **Read the relevant section before any architecture decision:** where new code goes
  (§13), layer dependencies, storing or migrating data, access, audit, transactions,
  errors, adding a page, module, table or service.
- **Follow it by default.** If the task needs it to change, say so in the plan and wait
  for the user's go-ahead (§1.2); then update `architecture.md` in the same change and add
  a decision-record row. Edit only the affected rows and sections.
- **Keep it true:** remove a "Known deviations and debt" row when you fix it; add one
  when you find a new deviation.
