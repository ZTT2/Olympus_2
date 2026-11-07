# Olympus_2 — rules for Claude

## Inspect the repo and make a plan before coding

Before writing or changing any code:

1. **Inspect the repo first.** Read `CODEBASE.md`, then the files the change touches,
   their callers, how the same kind of thing is already done elsewhere, and the tests
   that cover them.
2. **Write a short plan and post it in chat**: what changes and why, the files to add or
   edit, the tests to add or update, and the risks (schema migrations, access rules,
   known Avalonia pitfalls in `CODEBASE.md`).
3. **Only then write code.** Build with 0 errors / 0 warnings and run the full test
   suite (see "Building and testing") before calling the work done.

## The main chat is the lead software architect

When given a task, the main chat decides how best to implement it and spins up
sub-agents as needed to carry it out.

- **The lead owns the design.** It inspects the repo, writes the plan (rule above),
  splits the work into well-defined pieces, and reviews what comes back.
- **Use sub-agents only as complex as necessary, to keep token use down.**
  - Small or tightly coupled changes: do them directly, no sub-agent.
  - Broad searches across the repo: a lightweight read-only search agent.
  - Mechanical, well-specified edits: the cheapest model that can do them reliably.
  - Reserve the most capable model for genuinely hard design or debugging work.
  - Run independent pieces in parallel; keep dependent steps in sequence.
- **Give each sub-agent a tight, self-contained brief**: the goal, the exact files,
  the patterns to follow, what not to touch, and what to report back (a short summary,
  not file dumps).
- **The lead integrates and verifies.** It reviews the sub-agents' changes, then builds
  and runs the full test suite itself before the work counts as done.

## Building and testing

- **All compiling and testing runs on the command line** (user's rule), with Desktop
  Commander's `start_process` (PowerShell on Windows; .NET SDK 10.0.400 and git are
  installed), from the repo root:
  - `dotnet build Olympus_2.sln -nologo -v q` (add `--no-incremental` for the final
    check), then `dotnet test Olympus_2.sln --no-build -nologo`.
  - While iterating, narrow with `--filter "FullyQualifiedName~ClassOrTestName"`, but
    always finish with the full suite.
  - Read failures from the output: `dotnet test` prints each failing test's message and
    stack trace.
  - Target: 0 warnings, all tests passing (529 on 2026-11-07, about 40 s).
- **Never drive Rider or the screen for builds or tests**, and don't copy test binaries
  to the cloud. Take control of the screen only when it is absolutely necessary to check
  the *running* app (see "Running the app").
- If Desktop Commander isn't available in a session, say so and ask the user how to
  proceed rather than falling back to the screen. (The cloud workspace can install the
  .NET 10 SDK but can't reach api.nuget.org, so it can't restore packages.)
- The `device_bash` Linux VM has no dotnet and no sudo. Use it only to read and search
  files.
- **Close Olympus before building.** Check with
  `Get-Process | Where-Object { $_.ProcessName -like 'Olympus*' }`. A running copy locks
  the build output: if the user started it, ask them to close it; if Claude started it,
  stop it from Rider or with the app's Exit button.
- **Build in small batches.** Build and run all tests after every 2–3 features. Never
  hand back code that hasn't been built.
- **Commit on `master` after each green build.** `.gitattributes` keeps LF in the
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

## Running the app and signing in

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
  (`claude/olympus-working-notes.md`), not in this repository.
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
- **Demonstration data:** Admin › Demonstration Data adds 17 DEMO- units, 11 reference
  models and about 67 completed tests; Remove deletes exactly those.

## Data and logs

- **Never write to the user's database from the Linux shell.** SQLite over the shared
  folder fails with a disk I/O error and leaves a journal. Add test data through the app.
  The data folder is `C:\Users\ztth2\AppData\Roaming\Olympus\Olympus2`.
- **Crash logs:** `Olympus2\Logs\olympus-yyyy-MM-dd.log`, with stack traces under
  `[ERROR] Unhandled error on the UI thread`. After a fix, check the log for new
  `[ERROR]` lines.
- **Temporary files:** don't leave any in the repo or the data folder. Delete what you
  create before finishing.
- **Test protocols** are samples with placeholder limits; the user will supply the real
  tests. Accreditation layouts (roadmap item 11) wait on the ACR/MQSA forms.

## Use the glossary

`glossary.md` defines every domain term, internal concept name and on-screen label
with its technical counterpart. It exists so that one concept never ends up with
several names, and two concepts never share one.

- **Read it before naming anything**: a class, member, table, column, on-screen label,
  doc heading or plan step. Use the canonical term in code comments, docs, plans,
  commit messages and reports back to the lead.
- **Update it in the same change** when you add a concept, rename one, or add a label
  whose code name differs. One line per term: definition, on-screen label, code/database
  names, and synonyms to avoid.
- **Never reuse a name** that already means something else in the glossary; check its
  "Overloaded words" section.
- **Record mismatches** you find, or create, in its "Known drift" section rather than
  silently picking a name. Remove a row once the drift is fixed.
- **Sub-agents**: the lead includes the relevant glossary terms in each brief and checks
  that returned work uses them.

## Use the architecture document

`architecture.md` describes the app's layers, modules, data architecture, cross-cutting
concerns (access control, audit, transactions, errors, threading), the decision record
and known architectural debt.

- **Read it before any architecture-related decision**: where new code goes, how layers
  depend on each other, how data is stored or migrated, how access, audit, transactions
  and errors are handled, adding a page, module, table or service.
- **Follow it by default.** If a task needs the architecture to change, say so in the plan
  (what changes and why), then update `architecture.md` in the same change and add a row
  to its decision record.
- **Keep it true**: when you fix an item in its "Known deviations and debt" section,
  remove the row; when you find a new deviation, add one.
- **Sub-agents**: the lead includes the relevant sections in each brief and checks
  returned work against it.
