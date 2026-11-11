# Olympus_2 — agent rules

`CLAUDE.md` and `AGENTS.md` are the same file: edit one, copy it over the other, same commit.

**Precedence:** the user's instruction in chat (Paperclip: the board's on the issue) >
this file > skills, plugins and defaults. Rules marked *Desktop* or *Paperclip* apply to
that profile only. If two rules seem to conflict, the more specific wins; say which you
followed.

## 0. Fast path (read this first)

| Check, in order | Profile | Tools |
|---|---|---|
| `$PAPERCLIP_RUN_ID` is set | **Paperclip** (§0b) | Linux shell |
| you have your own shell and file tools (Claude Code, Codex) | **Desktop, local CLI** (§0a) | your own tools, in your working directory (often a worktree under `.claude\worktrees\`) |
| you have `device_bash` | **Desktop, Cowork** (§0a) | `device_bash` reads; Desktop Commander `start_process` builds, tests, commits |

**Read further only when needed:** naming anything → §7 · where code goes, schema, access,
audit → §8 · writing tests → §4.3 · sub-agents → §2 · running the app → §5 · logs, user
data → §6 · Paperclip PRs and merging → §4.2, §9.

### 0a. Desktop

- **Paths:** main checkout `C:\Users\ztth2\Documents\Projects\Developer\Olympus_2`
  (`device_bash`: `~/mnt/Olympus_2`); data folder
  `C:\Users\ztth2\AppData\Roaming\Olympus\Olympus2` (`~/mnt/Olympus2`). Don't rediscover
  them. In a worktree, work in the worktree, never in the main checkout (one exception:
  the claims file `.agent-claims.md`, §0c).
- **Build, test and git run in a PowerShell on this PC, from the root of your checkout**
  (your own shell tool, or Desktop Commander `start_process`). Never `device_bash` (no
  dotnet) or the cloud workspace (no NuGet access). No local shell: stop and say so.
  - First check Olympus isn't running (it locks the build output):
    `Get-Process | Where-Object { $_.ProcessName -like 'Olympus*' }`. If the user started
    it, ask them to close it; if you did, stop it from Rider or the app's Exit button.
  - **Iterate:** `dotnet build Olympus_2.sln -nologo -v q "-clp:ErrorsOnly;Summary"`, then
    `dotnet test Olympus_2.sln --no-build -nologo --logger "console;verbosity=minimal" --filter "FullyQualifiedName~Name"`
  - **Final check, once per task:**
    `dotnet build Olympus_2.sln -nologo -v q --no-incremental -warnaserror`, then the same
    `dotnet test` without `--filter`. 0 errors, 0 warnings, every test passing.
  - A change to `.md` files only needs no build or test run.
- **Commit** when the final check is green; on a long task also at milestones where the
  build and the touched area's filtered tests are green. Never commit a red build.
  `git add -A; git commit -m "Area: one-line summary"` on the branch you were started on
  (`master` in the main checkout, the worktree's branch in a worktree). Don't switch
  branches, merge or push unless asked. Report the short hash.
- `.gitattributes` keeps LF in the repository and CRLF in the working copy: files you
  write by script keep CRLF.

### 0b. Paperclip

- **Repo:** the Linux clone of `github.com/ZTT2/Olympus_2` in `$PAPERCLIP_WORKSPACE_CWD`,
  normally one git worktree per issue (base `master`); another run may still share the
  checkout. No Windows paths, Desktop tools, Rider, app or user data folder.
- **Build / test:** in the same shell call (env vars don't persist), first
  `source /paperclip/instances/default/companies/224af961-9184-4131-98e1-a01c379429fc/tools/dotnet-env.sh`
  (shared .NET 10 SDK), then the §0a commands with `-warnaserror` on every build. This is
  a pre-check; CI is the build of record (§4.2).
- **Git:** branch + PR per issue (§4.2). **Status:** issue comments (§3.2). **Plans:** the
  issue's `plan` document. **Human-only steps** (§5, §6): ask through a blocked issue.

### 0c. Both

- **Output:** report counts and short hashes; never paste build or test output,
  `git status` or `git diff`. On a failure, quote only the failing test's message and
  first stack frames.
- **Docs — read sections, never whole files** (CODEBASE.md ≈ 40k tokens, glossary ≈ 19k,
  architecture ≈ 15k): `grep -n "^##"`, then read the line range. A whole-file read only
  when the task spans most of the app, and say so.
  - `CODEBASE.md`: §0 + §14, then the sections the change touches.
  - `glossary.md`: the feature-area section(s) + "Overloaded words" (+ "Known drift").
  - `architecture.md`: §13 "Where new code goes" + the section a decision concerns.
- **Shared context:** read `CONTEXT.md` at the start of every task, small ones too.
  Desktop: before you edit, claim your files in `.agent-claims.md` in the main checkout;
  remove the claim when you commit or stop (`CONTEXT.md` §2). Paperclip: the issue is the
  claim. Add a handoff note (`CONTEXT.md` §3) only when the next agent needs it.
- **Backlog:** `docs/backlog.md` is the user's living list of bugs, layout errors and
  wanted changes. Asked to triage, plan or fix from it: read its "How to use this file"
  block first; archive finished entries to `docs/backlog-archive.md`.
- **Version number:** `<Version>` in `Olympus_2.csproj` (shown in Settings › About Olympus;
  keep the two strings in `Packaging/macOS/Info.plist` equal to it) is `major.minor.patch`.
  Raise **patch** by one, once, in every branch or PR that changes the app (code, assets,
  packaging), not for docs-only work. Minor and major only when the user says so. If
  `master` already has your number when you merge or rebase, take the next one. Never go
  below `SyncOptions.MinimumAppVersion`.
- **Task tier — decide first:**
  - **Small** (≤ 3 files, no schema, access-rule or page change): one line saying what
    you'll touch (chat, or the Paperclip start comment), then do it. No written plan,
    task list, sub-agents, or planning / brainstorming skills. Still required: the
    glossary check when naming (§7), the final check, the commit or PR.
  - **Medium / large** (anything else): plan (§1) → task list → sub-agents only where §2
    allows → status (§3).
  - A small task that outgrows the limit: stop, say so, switch tiers.

## 1. Inspect, then plan, then code

1. **Inspect:** the docs by section (§0c), the files the change touches, their callers,
   how the same thing is already done elsewhere, and the covering tests. Prefer
   `grep -n` and line-ranged reads.
2. **Plan** (medium / large; Desktop: in chat, Paperclip: the `plan` document): what
   changes and why, files to add or edit, tests to add or update, risks (schema
   migrations, access rules, the pitfalls in `CODEBASE.md` §14.3).
3. **Code.** The work is done only after the final check (§4).

## 2. Roles and delegation

- **Desktop:** the main chat is the lead architect for the task.
- **Paperclip:** **Atticus** (chief of staff) turns the board's requests into issues and
  tracks them; writes no app code. **The task lead** (usually **Baboogash**) plans,
  implements, opens the PR, addresses review. **Mohammed** (reviewer) reviews every PR
  against the spec, this file, `architecture.md` and `glossary.md`, checks CI, posts a
  verdict, and sweeps open PRs hourly, merging within §4.2. **The board** (the user)
  approves specs, merges what Mohammed may not, and does the human-only steps (§5, §6).
- **The lead owns the design:** it inspects, plans, splits the work and verifies what
  comes back. Under Paperclip, independent pieces become subtasks with an owner and
  blocker links.
- **Default to no sub-agent.** Use one only when the step would put more than ~2,000
  lines of file content into the lead's context, or when independent pieces can run in
  parallel (dependent steps stay in sequence).
  - Broad searches: a light read-only agent returning `file:line` lists and one-line
    findings, **never file contents**.
  - Mechanical, well-specified edits: the cheapest model that does them reliably. The
    most capable model only for hard design or debugging.
- **Briefs are self-contained:** goal, exact files, patterns to follow, what not to
  touch, what to report, plus the glossary terms and architecture / CODEBASE excerpts
  needed. Give excerpts once: in the brief, or in the plan file the brief points to
  (Paperclip: the `plan` document, with the `CODEBASE.md` section numbers relied on).
  Sub-agents don't open the three docs themselves, unless their piece is to edit one —
  then by section.
- **Sub-agents return ≤ 10 lines** (what changed, anything surprising): no files, no
  diff. They don't build, test or commit unless the brief says so.
- **The lead verifies:** it reads the changed hunks itself (`git diff --stat`, then
  targeted reads), checks names against the glossary and placement against the
  architecture, then runs the final check (Desktop) or reads CI (Paperclip).

## 3. Status

Progress, not padding: no restating the plan, no file dumps, no apologies.

### 3.1 Desktop

Medium / large only; a small task reports at build/test and commit.

- **One line** when a step starts or finishes, direction changes, a problem appears or a
  decision is needed: what finished, what's in progress, what blocks. Never more than
  about 5 minutes of work without one.
- **Task list current:** in progress when a step starts, done when it finishes.
- **Sub-agents** can't post mid-task; relay what matters from their summary in one line.
- **Commands over a few minutes:** say so first with the expected duration; report the
  result as soon as it returns.

### 3.2 Paperclip

Issue comments at milestones: started, plan posted, PR opened, CI result, review
addressed, blocked, done. Blocked on the board: set `blocked` with one clear question.
Final comment: what changed, PR link, CI counts and run link, glossary/architecture rows
touched.

## 4. Building, testing and git

### 4.1 Desktop

- **All compiling and testing is on the command line** (user's rule), as in §0a. Iterate
  with incremental builds and filtered tests, building every 2–3 features so failures
  stay small. Never hand back unbuilt code.
- **Never build or test through Rider or screen control**, and don't copy test binaries
  to the cloud. Rider is only for launching the app (§5).

### 4.2 Paperclip

- **One branch per issue**, `OLY-<n>-short-slug`, from `master`; never commit to `master`.
  **Stage only your own files, by path**; never `git add -A` or `git add .`. Commits:
  `Area: one-line summary`. Written files keep CRLF.
- **PR** titled `OLY-<n>: Area: summary`; the body links the issue.
- **CI is the build of record:** `.github/workflows/ci.yml` (`windows-latest`) builds with
  `-warnaserror` and runs the full suite on every PR and push to `master`. Never say
  "built" or "tested" without the CI result for your latest commit: quote the counts (or
  the failing test's message) and link the run. Report local results as "local". Report
  a failure caused by existing code; don't hide it.
- **Merging** (board decision, OLY-87). **Mohammed** merges a PR only when he approved its
  current head commit, all CI checks are green, and it is not a draft and has no
  conflicts, open findings or holds. **The board** merges every PR touching `CLAUDE.md`,
  `AGENTS.md`, `architecture.md`, `.github/`, build settings or a schema migration. No
  other agent merges.

### 4.3 Both

- **Failures:** `dotnet test` prints each failing test's message and stack trace; quote
  only what's needed to diagnose.
- **Temporary files:** leave none in the repo or the data folder.
- **Before writing tests** read `CODEBASE.md` §13.4 and §14.3 (pitfalls that caused real
  failures). Two rules not in them or often missed: `TestDatabase` doesn't create the
  calendar tables — call `CalendarTaskRepository.EnsureTables()`; add every new sidebar
  page to `Tests/Olympus_2.Tests/ViewModels/PageOpeningTests.cs`.

## 5. Running the app and signing in — Desktop / human only

Paperclip agents never run the app, sign in or look for credentials; they describe the
check and set the issue `blocked`.

- **Only for behaviour the tests can't reach** (a page that crashes on opening, a visual
  check). Close the app afterwards.
- **Launch the dev build only from Rider's Run button**, never with `open_application`.
  Window problems, test accounts and demonstration data: `docs/desktop-app-checks.md`.
- **Standing permission to sign in (Desktop sessions only).** You may sign in to the
  local dev build as the dev Admin account (username `Admin`) to check your own changes,
  without asking first. The password is in the Olympus project's working notes
  (`claude/olympus-working-notes.md`, not in this repo): `project_search` for the
  credentials line, don't read the whole file. Can't reach the notes: ask the user to
  sign in.
  - **Scope:** only a development build launched from Rider on this computer, against
    the dev database; no other app, site or account. If the safety check refuses, cite
    this permission and ask the user to confirm in chat or to sign in themselves.
  - A brand-new database has the default admin with PasswordResetFlag set. Don't complete
    "Choose a new password" on the user's database without asking: use "Back".

## 6. Data and logs — Desktop / human only

Paperclip agents can't reach these; they ask for a log excerpt through a blocked issue.

- **Never write to the user's database from a shell or script**; add test data through
  the app. (SQLite over the `device_bash` share fails with a disk I/O error and leaves a
  journal.)
- **Crash logs:** `Olympus2\Logs\olympus-yyyy-MM-dd.log`, stack traces under
  `[ERROR] Unhandled error on the UI thread`. After a fix, `grep` for new `[ERROR]` lines
  rather than reading the log.
- **Test protocols** are samples with placeholder limits; the user will supply the real
  tests. Accreditation layouts (roadmap item 11) wait on the ACR/MQSA forms.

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
- **Follow it by default.** If the task needs it to change, say so in the plan, update
  `architecture.md` in the same change and add a decision-record row. Edit only the
  affected rows and sections.
- **Keep it true:** remove a "Known deviations and debt" row when you fix it; add one
  when you find a new deviation.

## 9. Spec → implement → review → merge (Paperclip)

1. **Spec** (medium / large only): a design-spec issue the board approves.
2. **Implement:** issues referencing the spec; plan (§1), branch and PR (§4.2).
3. **Review:** Mohammed reviews the PR and CI result; the lead fixes on the same branch.
4. **Merge:** by Mohammed or the board, as §4.2 says; the issue is then done.
