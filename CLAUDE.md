# Olympus_2 — rules for Claude

## 0. Fast path (read this first; most tasks need nothing else from this file)

**Which profile am I?** If `$PAPERCLIP_RUN_ID` is set you are a **Paperclip agent**;
otherwise you are a **Desktop session** on the user's PC. Rules marked *Desktop* or
*Paperclip* apply only to that profile; everything else applies to both.

### 0a. Desktop profile (current rules, unchanged)

- **Repo:** `C:\Users\ztth2\Documents\Projects\Developer\Olympus_2`
  (`device_bash`: `~/mnt/Olympus_2`). Data folder:
  `C:\Users\ztth2\AppData\Roaming\Olympus\Olympus2` (`~/mnt/Olympus2`).
  Don't spend calls rediscovering these (`get_device_info`, `list_dir`).
- **Read / search the repo:** `device_bash` (grep, sed, find). It has no dotnet, no sudo.
- **Build / test / git:** Desktop Commander `start_process` (PowerShell), repo root, only.
  - Close Olympus first: `Get-Process | Where-Object { $_.ProcessName -like 'Olympus*' }`.
    A running copy locks the build output: if the user started it, ask them to close it;
    if Claude started it, stop it from Rider or with the app's Exit button.
  - Iterate: `dotnet build Olympus_2.sln -nologo -v q -clp:ErrorsOnly;Summary`
    then `dotnet test Olympus_2.sln --no-build -nologo --logger "console;verbosity=minimal" --filter "FullyQualifiedName~Name"`
  - Finish: `dotnet build Olympus_2.sln -nologo -v q --no-incremental` (0 errors, 0 warnings)
    then the full `dotnet test … --no-build -nologo --logger "console;verbosity=minimal"`.
  - All tests must pass. **Report counts, never paste output**, unless something fails —
    then quote only the failing test's message and first stack frames.
- **Commit** on `master` after every green build: `git add -A; git commit -m "Area: one-line summary"`.
  No `git status` / `git diff` dumps; report the short hash. `.gitattributes` keeps LF in
  the repository and CRLF in the working copy, so scripts that write files keep CRLF.

### 0b. Paperclip profile

- **Repo:** the Linux clone of `github.com/ZTT2/Olympus_2` in `$PAPERCLIP_WORKSPACE_CWD`.
  Each issue normally gets its own git worktree (base `master`); still assume another run
  may share the checkout, and **stage only your own files**. No Windows paths, no
  `device_bash`, no Desktop Commander, no Rider, no app, no user data folder.
  Read and search with normal shell tools (`grep -n`, `sed -n`, `find`).
- **Build / test:** a shared .NET 10 SDK (Linux) is installed for all agents. First run
  `source /paperclip/instances/default/companies/224af961-9184-4131-98e1-a01c379429fc/tools/dotnet-env.sh`
  (one shell call: env vars don't persist between calls), then use the §0a commands
  with `-warnaserror` added to the build. Use it to iterate before pushing. **GitHub
  Actions** (`.github/workflows/ci.yml`, `windows-latest`) builds with `-warnaserror`
  and runs the full suite on every PR and push to `master`; it stays the build of record
  (§4.2). Never stop because Desktop Commander is missing (Desktop-only rule).
- **Git:** branch + PR per issue, never to `master` (§4.2). Status: issue comments (§3.2).
  Plans: the issue's `plan` document. Human-only: §5, §6 — ask through a blocked issue.

### 0c. Both profiles

- **Docs — read sections, never whole files** (CODEBASE.md ≈ 25k tokens, glossary ≈ 9k,
  architecture ≈ 8k). Whole-file reads only when a task spans most of the app, and say so.
  - `CODEBASE.md`: §0 + §14, then only the sections the change touches (`grep -n "^##"`).
  - `glossary.md`: the feature-area section(s) + "Overloaded words" (+ "Known drift").
  - `architecture.md`: §13 "Where new code goes" + the section a decision concerns.
- **Backlog:** `docs/backlog.md` is the user's living list of bugs, layout errors and
  wanted changes. When asked to triage, plan or fix from it, read its "How to use this
  file" block first; archive finished entries to `docs/backlog-archive.md`.
- **Version number:** `<Version>` in `Olympus_2.csproj` (shown in Settings › About Olympus; keep
  the two strings in `Packaging/macOS/Info.plist` equal to it)
  follows semantic versioning, `major.minor.patch`. Raise **patch** by one, once, in every
  branch or PR that changes the app (code, assets, packaging); docs-only work doesn't.
  Minor and major change only when the user says so. If `master` already has your number
  when you merge or rebase, take the next one. Never go below `SyncOptions.MinimumAppVersion`.
- **Task tiers:**
  - **Small** (≤ 3 files, no schema, access-rule or page change): one line (in chat, or
    in the start comment under Paperclip) saying what you'll touch, then do it directly —
    no written plan, no sub-agents, no task list. Status only at build/test and commit/PR.
  - **Medium / large** (anything else): plan → task list → sub-agents only where the rule
    in §2 says so → status as in §3.

## 1. Inspect the repo and make a plan before coding

Before writing or changing any code:

1. **Inspect the repo first.** Read the docs *by section* as in §0, then the files the
   change touches, their callers, how the same kind of thing is already done elsewhere,
   and the tests that cover them. Prefer `grep -n` and line-ranged reads to whole files.
2. **Medium / large tasks: write a short plan and post it** (Desktop: in chat;
   Paperclip: the issue's `plan` document): what changes and why, the files to add or
   edit, the tests to add or update, and the risks (schema migrations, access rules,
   known Avalonia pitfalls in `CODEBASE.md` §14.3). Small tasks: one line.
3. **Only then write code.** Build with 0 errors / 0 warnings and run the full test suite
   (§4) before calling the work done.

## 2. Roles and delegation

- **Desktop:** the main chat is the lead software architect for the task.
- **Paperclip roles:** **Atticus** (chief of staff) turns the board's requests into
  issues, assigns and tracks them; writes no app code. **The task lead** (usually
  **Baboogash**) plans, implements, opens the PR and addresses review. **Mohammed** (code
  reviewer) reviews every PR against the spec, this file, `architecture.md` and
  `glossary.md`, checks CI and posts a verdict; runs an hourly pull request sweep and
  merges approved, green PRs within the limits in §4.2. **The board** (the user)
  approves specs, merges everything else, and does the human-only steps (§5, §6).
- **The lead owns the design.** It inspects the repo, writes the plan, splits the work
  into well-defined pieces, and reviews what comes back. Under Paperclip, independent
  pieces become **Paperclip subtasks** with an owner and blocker links.
- **Default to no sub-agent.** Use one only when doing the step yourself would put more
  than ~2,000 lines of file content into the lead's context, or when two independent
  pieces can run in parallel.
  - Broad searches: a lightweight read-only search agent that returns `file:line` lists
    and one-line findings — **never file contents**.
  - Mechanical, well-specified edits: the cheapest model that can do them reliably;
    it returns a ≤ 10-line summary of what changed, **not the files or a diff**.
  - Reserve the most capable model for genuinely hard design or debugging work.
  - Run independent pieces in parallel; keep dependent steps in sequence.
- **Give each sub-agent or subtask a tight, self-contained brief**: the goal, the exact
  files, the patterns to follow, what not to touch, the relevant glossary terms and
  architecture/CODEBASE excerpts **pasted into the brief** (sub-agents do not re-open
  `CODEBASE.md`, `glossary.md` or `architecture.md`), and what to report back. Under
  Paperclip, put these excerpts and the `CODEBASE.md` section numbers you relied on in
  the issue's `plan` document, so every agent and the reviewer read the same text.
- **Sub-agents do not build or run tests** unless the brief says so; the lead builds.
- **The lead integrates and verifies.** It reviews the returned changes, then builds and
  runs the full test suite (Desktop) or reads the CI result (Paperclip) before the work
  counts as done.

## 3. Report status and progress

Updates are progress, not padding: no restating the plan, no file dumps, no apologies.

### 3.1 Desktop

Post a short status update at least every 5 minutes of work on a medium or large task.

- **Each update is one line**: what just finished, what's in progress, anything blocking
  or any decision needed. Also post when a step starts or finishes, a direction changes,
  or a problem comes up — don't wait for the timer.
- **Sub-agents** can't post mid-task: they return progress notes in their final ≤ 10-line
  summary; the lead relays anything that matters in one line.
- **Keep the task list current**: mark each step in progress when it starts, done when
  it finishes.
- **Long commands:** when a build, test run or search is expected to run for more than a
  few minutes, say so up front, with the expected duration, and report the result as
  soon as it returns.

### 3.2 Paperclip

- **Issue comments** at milestones: started, plan posted, PR opened, CI result, review
  addressed, blocked, done. No 5-minute timer. Blocked on the board: set `blocked` with
  one clear question. Final comment: what changed, PR link, CI counts and run link,
  glossary/architecture rows touched.

## 4. Building, testing and git

### 4.1 Desktop

- **All compiling and testing runs on the command line** (user's rule) with Desktop
  Commander's `start_process` (PowerShell; .NET SDK 10.0.400 and git are installed), from
  the repo root, using the commands in §0a.
- **One final check per task, not per batch:** while iterating, incremental builds and
  filtered tests; at the end of the task, one `--no-incremental` build and one full run.
  Build after every 2–3 features so failures stay small. Never hand back unbuilt code.
- **Never drive Rider or the screen for builds or tests**, and don't copy test binaries
  to the cloud. Take control of the screen only when it is absolutely necessary to check
  the *running* app (§5). **If Desktop Commander isn't available**, stop and say so; don't
  probe other routes (the cloud workspace can't reach api.nuget.org, `device_bash` has no
  dotnet).

### 4.2 Paperclip

- **One branch per issue**, `OLY-<n>-short-slug`, from `master`; never commit to `master`.
  **Stage files explicitly** (`git add <paths>`), never `git add -A` / `git add .`.
  Commits keep `Area: one-line summary`; written files keep CRLF.
- **PR** titled `OLY-<n>: Area: summary`; the body links the issue.
- **CI is the build.** Never say "built" or "tested" without having seen the CI result
  for your latest commit; quote the counts (or the failing test's message) and link the
  run. A failure caused by existing code is reported, not hidden. A local build/test
  with the shared SDK (§0b) is a pre-check; report its counts as "local", not as CI.
- **Merging:** only Mohammed merges, and only a PR he approved for its current head commit,
  with all CI checks green, not a draft, no conflicts and no open findings or holds (board
  decision, OLY-87). PRs that touch `CLAUDE.md`, `architecture.md`, `.github/`, build
  settings or a schema migration wait for the board to merge. Other agents never merge.

### 4.3 Both

- Read failures from the output: `dotnet test` prints each failing test's message and
  stack trace. Quote only what's needed to diagnose. Target: 0 warnings, all tests passing.
- **Temporary files:** don't leave any in the repo or the data folder. Delete what you
  create before finishing.
- **Test-writing notes:**
  - Tests that need Admin call `TestDatabase.SkipAdminPasswordChange()` (or set
    `GlobalConfig.currentUser`). `TestDatabase.Create()` signs out.
  - `TestDatabase` doesn't create the calendar tables: call
    `CalendarTaskRepository.EnsureTables()`.
  - The suite lowers `PasswordHasher.Iterations`; the app uses 600,000.
  - Sites need every NOT NULL column (AddressLine1, ZIP, Shortcode…).
  - Alias `TestResult`, which clashes with `Xunit.TestResult`.
  - Add every new sidebar page to `Tests/Olympus_2.Tests/ViewModels/PageOpeningTests.cs`.
  - Pitfalls that caused real failures are in `CODEBASE.md` §14.3.

## 5. Running the app and signing in — Desktop / human only

Paperclip agents never run the app, sign in or look for credentials (the standing
permission below is Desktop only); they describe the check and set the issue `blocked`.

- **Only when absolutely necessary**: run the app by screen control only for behaviour the
  tests can't reach (a page that crashes on opening, a visual check). Close it again
  afterwards so the next command-line build isn't locked.
- **Launch the dev build only from Rider's Run button** (just left of the bug icon,
  top right). The computer-use `open_application` call can start a second copy. If an
  access approval leaves the desktop in front of Olympus, stop and re-run from Rider. If
  PowerToys Command Palette, Notepad or the desktop sits in front: click into Olympus, or
  `open_application` on Rider.
- **Signing in to check work: standing permission (Desktop sessions only).** Claude may
  sign in to the local dev build with the dev Admin account (username `Admin`) to check
  its own changes, without asking first. The password is in the Olympus project's working
  notes (`claude/olympus-working-notes.md`): `project_search` for the credentials line
  rather than reading the whole file.
  - Scope: only a development build launched from Rider on this computer, against the
    dev database. Not for any other app, site or account. If the safety check refuses it,
    cite this permission and ask the user to confirm in chat, or to sign in themselves.
  - A brand-new database is seeded with the default admin with PasswordResetFlag set.
    Don't complete "Choose a new password" on the user's database without asking: use
    "Back".
- **Test accounts** (dev database, no forced change; shared password in the working
  notes): `test.physicist` (Physicist), `client.provtest` (Prov Test), `client.pic`
  (Providence Imaging Center), `client.both` (both sites), `client.none` (no sites).
- **Demonstration data:** Admin › Demonstration Data (also test equipment, signatures, follow-ups, QC, dosimetry,
  contacts, calendar tasks, shielding designs and verifications) adds 17 DEMO- units, 11 reference
  models and about 67 completed tests; Remove deletes exactly those.

## 6. Data and logs — Desktop / human only

Paperclip agents can't reach these; they ask for a log excerpt through a blocked issue.

- **Never write to the user's database from the Linux shell.** SQLite over the shared
  folder fails with a disk I/O error and leaves a journal. Add test data through the app.
- **Crash logs:** `Olympus2\Logs\olympus-yyyy-MM-dd.log`, with stack traces under
  `[ERROR] Unhandled error on the UI thread`. After a fix, `grep` the log for new
  `[ERROR]` lines rather than reading it.
- **Test protocols** are samples with placeholder limits; the user will supply the real
  tests. Accreditation layouts (roadmap item 11) wait on the ACR/MQSA forms.

## 7. Use the glossary

`glossary.md` defines every domain term, internal concept name and on-screen label
with its technical counterpart, so one concept never has several names and two concepts
never share one.

- **Read the relevant section before naming anything**: a class, member, table, column,
  on-screen label, doc heading or plan step. Use the canonical term in code comments,
  docs, plans, commit messages and reports back to the lead.
- **Update it in the same change** when you add a concept, rename one, or add a label
  whose code name differs. One line per term: definition, on-screen label, code/database
  names, and synonyms to avoid. **Append or edit only the affected rows**; never reflow
  or reformat the file.
- **Never reuse a name** that already means something else in the glossary; check its
  "Overloaded words" section.
- **Record mismatches** you find, or create, in its "Known drift" section rather than
  silently picking a name. Remove a row once the drift is fixed.
- **Sub-agents**: the lead pastes the relevant glossary terms into each brief and checks
  that returned work uses them.

## 8. Use the architecture document

`architecture.md` describes the layers, modules, data architecture, cross-cutting concerns
(access, audit, transactions, errors, threading), the decision record and known debt.

- **Read the relevant section before any architecture-related decision**: where new code
  goes (§13), how layers depend on each other, how data is stored or migrated, how access,
  audit, transactions and errors are handled, adding a page, module, table or service.
- **Follow it by default.** If a task needs the architecture to change, say so in the plan
  (what changes and why), then update `architecture.md` in the same change and add a row
  to its decision record. Edit only the affected rows and sections.
- **Keep it true**: when you fix an item in its "Known deviations and debt" section,
  remove the row; when you find a new deviation, add one.
- **Sub-agents**: the lead pastes the relevant sections into each brief and checks
  returned work against it.

## 9. Spec → implement → review → merge (Paperclip)

1. **Spec** (medium / large only): a design-spec issue the board approves.
2. **Implement**: issues referencing the spec; plan (§1), branch and PR (§4.2).
3. **Review**: Mohammed reviews the PR and CI result; the lead fixes on the same branch.
4. **Merge**: Mohammed merges after approving within the §4.2 limits, otherwise the
   board merges; the issue is then done.
