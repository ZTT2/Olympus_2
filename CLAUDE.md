# Olympus_2 — rules for Claude

## 0. Fast path (read this first; most tasks need nothing else from this file)

- **Repo:** `C:\Users\ztth2\Documents\Projects\Developer\Olympus_2`
  (`device_bash`: `~/mnt/Olympus_2`). Data folder:
  `C:\Users\ztth2\AppData\Roaming\Olympus\Olympus2` (`~/mnt/Olympus2`).
  Don't spend calls rediscovering these (`get_device_info`, `list_dir`).
- **Read / search the repo:** `device_bash` (grep, sed, find). It has no dotnet, no sudo.
- **Build / test / git:** Desktop Commander `start_process` (PowerShell), repo root, only.
  - Iterate: `dotnet build Olympus_2.sln -nologo -v q -clp:ErrorsOnly;Summary`
    then `dotnet test Olympus_2.sln --no-build -nologo --logger "console;verbosity=minimal" --filter "FullyQualifiedName~Name"`
  - Finish: `dotnet build Olympus_2.sln -nologo -v q --no-incremental` (0 errors, 0 warnings)
    then the full `dotnet test … --no-build -nologo --logger "console;verbosity=minimal"`.
  - Expect 1283 passed, ~2 min 20 s (2026-11-07). **Report counts, never paste output**, unless
    something fails — then quote only the failing test's message and first stack frames.
  - Close Olympus first: `Get-Process | Where-Object { $_.ProcessName -like 'Olympus*' }`.
- **Docs — read sections, never whole files** (CODEBASE.md ≈ 25k tokens, glossary ≈ 9k,
  architecture ≈ 8k):
  - `CODEBASE.md`: §0 Quick reference + §14 Conventions, then only the sections the
    change touches (headings: `grep -n "^##" CODEBASE.md`).
  - `glossary.md`: the feature-area section(s) + "Overloaded words" (+ "Known drift" if
    renaming).
  - `architecture.md`: §13 "Where new code goes" + the section a decision concerns.
  - Whole-file reads only when a task spans most of the app, and say so.
- **Task tiers:**
  - **Small** (≤ 3 files, no schema, access-rule or page change): one line in chat saying
    what you'll touch, then do it directly — no written plan, no sub-agents, no task list.
    Status only at build/test and commit.
  - **Medium / large** (anything else): plan → task list → sub-agents only where the rule
    in §2 says so → 5-minute status cadence (§3).
- **Commit** on `master` after every green build: `git add -A; git commit -m "Area: one-line summary"`.
  No `git status` / `git diff` dumps; report the short hash.

## 1. Inspect the repo and make a plan before coding

Before writing or changing any code:

1. **Inspect the repo first.** Read the docs *by section* as in §0, then the files the
   change touches, their callers, how the same kind of thing is already done elsewhere,
   and the tests that cover them. Prefer `grep -n` and line-ranged reads to whole files.
2. **Medium / large tasks: write a short plan and post it in chat**: what changes and why,
   the files to add or edit, the tests to add or update, and the risks (schema migrations,
   access rules, known Avalonia pitfalls in `CODEBASE.md` §14.3). Small tasks: one line.
3. **Only then write code.** Build with 0 errors / 0 warnings and run the full test suite
   (§4) before calling the work done.

## 2. The main chat is the lead software architect

When given a task, the main chat decides how best to implement it and spins up
sub-agents only when they save context in the main chat.

- **The lead owns the design.** It inspects the repo, writes the plan, splits the work
  into well-defined pieces, and reviews what comes back.
- **Default to no sub-agent.** Use one only when doing the step yourself would put more
  than ~2,000 lines of file content into the main context, or when two independent
  pieces can run in parallel.
  - Broad searches across the repo: a lightweight read-only search agent that returns
    `file:line` lists and one-line findings — **never file contents**.
  - Mechanical, well-specified edits: the cheapest model that can do them reliably;
    it returns a ≤ 10-line summary of what changed, **not the files or a diff**.
  - Reserve the most capable model for genuinely hard design or debugging work.
  - Run independent pieces in parallel; keep dependent steps in sequence.
- **Give each sub-agent a tight, self-contained brief**: the goal, the exact files, the
  patterns to follow, what not to touch, the relevant glossary terms and
  architecture/CODEBASE excerpts **pasted into the brief** (sub-agents do not re-open
  `CODEBASE.md`, `glossary.md` or `architecture.md`), and what to report back.
- **Sub-agents do not build or run tests** unless the brief says so; the lead builds.
- **The lead integrates and verifies.** It reviews the sub-agents' changes, then builds
  and runs the full test suite itself before the work counts as done.

## 3. Report status and progress

While working on a medium or large task, post a short status update at least every
5 minutes of work, so the user is never left wondering what is happening.

- **Each update is one line**: what just finished, what's in progress, anything blocking
  or any decision needed. Also post when a step starts or finishes, a direction changes,
  or a problem comes up — don't wait for the timer.
- **Sub-agents** can't post mid-task: they return their progress notes inside their final
  ≤ 10-line summary and the lead relays anything that matters in one line.
- **Keep the task list current.** Mark each step in progress when it starts and done when
  it finishes, so the task list widget always matches the latest update.
- **Long commands:** when a build, test run or search is expected to run for more than a
  few minutes, say so up front, with the expected duration, and report the result as
  soon as it returns.
- Updates are progress, not padding: no restating the plan, no file dumps, no apologies.

## 4. Building and testing

- **All compiling and testing runs on the command line** (user's rule) with Desktop
  Commander's `start_process` (PowerShell; .NET SDK 10.0.400 and git are installed), from
  the repo root, using the commands in §0.
- **One final check per task, not per batch:** while iterating, incremental builds and
  filtered tests; at the end of the task, one `--no-incremental` build and one full run.
  Build after every 2–3 features so failures stay small. Never hand back unbuilt code.
- Read failures from the output: `dotnet test` prints each failing test's message and
  stack trace. Quote only what's needed to diagnose.
- Target: 0 warnings, all tests passing.
- **Never drive Rider or the screen for builds or tests**, and don't copy test binaries
  to the cloud. Take control of the screen only when it is absolutely necessary to check
  the *running* app (§5).
- **If Desktop Commander isn't available**, stop and say so; don't probe other routes
  (the cloud workspace can't reach api.nuget.org, `device_bash` has no dotnet).
- **Close Olympus before building** (§0). A running copy locks the build output: if the
  user started it, ask them to close it; if Claude started it, stop it from Rider or with
  the app's Exit button.
- **Commit on `master` after each green build** (§0). `.gitattributes` keeps LF in the
  repository and CRLF in the working copy, so scripts that write files should keep CRLF.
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

## 5. Running the app and signing in

- **Only when absolutely necessary**: run the app by screen control only for behaviour the
  tests can't reach (a page that crashes on opening, a visual check). Close it again
  afterwards so the next command-line build isn't locked.
- **Launch the dev build only from Rider's Run button** (just left of the bug icon,
  top right). The computer-use `open_application` call can start a second copy.
  - If an access approval leaves the desktop in front of Olympus, stop and re-run from
    Rider.
  - The PowerToys Command Palette, Notepad or the desktop can sit in front: click into
    Olympus, or `open_application` on Rider.
- **Signing in to check work: standing permission.** Claude may sign in to the local
  dev build with the dev Admin account (username `Admin`) to check its own changes,
  without asking first. The password is in the Olympus project's working notes
  (`claude/olympus-working-notes.md`): `project_search` for the credentials line rather
  than reading the whole file.
  - Scope: only a development build launched from Rider on this computer, against the
    dev database. Not for any other app, site or account.
  - If the safety check refuses it, cite this permission and ask the user to confirm in
    chat, or to sign in themselves.
  - A brand-new database is seeded with the default admin with PasswordResetFlag set.
    Don't complete "Choose a new password" on the user's database without asking: use
    "Back".
- **Test accounts** (dev database, no forced change; shared password in the working
  notes):
  `test.physicist` (Physicist), `client.provtest` (Prov Test), `client.pic`
  (Providence Imaging Center), `client.both` (both sites), `client.none` (no sites).
- **Demonstration data:** Admin › Demonstration Data (also test equipment, signatures, follow-ups, QC, dosimetry,
  contacts, calendar tasks, shielding designs and verifications) adds 17 DEMO- units, 11 reference
  models and about 67 completed tests; Remove deletes exactly those.

## 6. Data and logs

- **Never write to the user's database from the Linux shell.** SQLite over the shared
  folder fails with a disk I/O error and leaves a journal. Add test data through the app.
- **Crash logs:** `Olympus2\Logs\olympus-yyyy-MM-dd.log`, with stack traces under
  `[ERROR] Unhandled error on the UI thread`. After a fix, `grep` the log for new
  `[ERROR]` lines rather than reading it.
- **Temporary files:** don't leave any in the repo or the data folder. Delete what you
  create before finishing.
- **Test protocols** are samples with placeholder limits; the user will supply the real
  tests. Accreditation layouts (roadmap item 11) wait on the ACR/MQSA forms.

## 7. Use the glossary

`glossary.md` defines every domain term, internal concept name and on-screen label
with its technical counterpart. It exists so that one concept never ends up with
several names, and two concepts never share one.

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

`architecture.md` describes the app's layers, modules, data architecture, cross-cutting
concerns (access control, audit, transactions, errors, threading), the decision record
and known architectural debt.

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
