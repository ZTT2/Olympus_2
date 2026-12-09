# UI/UX unification: build plan

Zack asked on 2026-12-08 for the 240 improvements from the page-by-page review to be built ("make it happen"),
with a plan that lets any agent pick the work up. This file is that plan. It is the single source of truth
for what is next; `items.md` is the single source of truth for what is done.

- Review gallery (findings and 110 annotated mockups): https://claude.ai/artifact/QjLTRFcxbhaQhSbw6NWUsn
- The same material in this folder: `standards.md` (the rules S1-S13, P1-P8), `findings/<page>.md`
  (10 items per page, 30 for the Dashboard, each with file:line evidence), `mockups/<page>/m1-m5.html`
  (open in a browser; `kit/olympus-kit.css` is the mockup kit, not app code).
- Evidence in the findings was read from master 7150cab0 (2.60.0). Master has moved on (2.64.0 added undo for
  deletes, saved views, pop-out windows, focus mode, F1 guides, Ctrl+/ and more). **Re-check each item against
  current master before building it**; if it is already done, mark it `skipped` with the reason.

This is a design task in the sense of AGENTS.md A5: it may add or change colours, fonts and spacing, but only as
tokens in `Styles/Theme.axaml` (both theme dictionaries and `Themes/*.json`) and classes in `Styles/Controls.axaml`,
never as literals in a view.

## The direction (Zack's words, decided)

Dashboard is for visuals, Boards (the Kanban board) is for planning, and the Site Workspace is where all other
physics work happens. Other physics pages (Equipment Manager, QC, Follow-ups, Shielding, Dosimetry, Test Equipment)
become cross-site lists whose rows open in the Site Workspace. Tool, education and client pages keep their place
but share every pattern. The report designer keeps its WYSIWYG page canvas (Zack, 2026-12-08).

## Waves

Each wave ends with a merge to master, a minor version bump and a green final check (AGENTS.md A0a). A wave's
pages are built in parallel, one worktree per page; items on one page share files, so one worker owns a page.

| Wave | What | Worktrees | Depends on |
|---|---|---|---|
| 1a | Foundation, parallel: FND-02 styles, FND-03 side sheet, FND-06 page lifetime, FND-07 key map | `uix-fnd-02`, `-03`, `-06`, `-07` | nothing |
| 1b | Foundation, parallel: FND-01 page header, FND-04 filter bar, FND-05 feedback kit, FND-08 editor frame | `uix-fnd-01`, `-04`, `-05`, `-08` | 1a merged |
| 2 | The hub: Site Workspace (SWS) and Equipment Manager (EQM) | `uix-site-workspace`, `uix-equipment-manager` | 1 |
| 3 | Cross-site lenses: QC, Follow-ups, Shielding, Dosimetry, Test Equipment | one per page | 2 (they hand off to the hub) |
| 4 | Dashboard and Boards in their new roles | `uix-dashboard`, `uix-boards` | 2 |
| 5 | Tool pages: DICOM Viewer, Resources, Test Suites, Report Templates | one per page | 1 |
| 6 | Education: Sim Rad, Sim Med, CBT | one per page | 1 |
| 7 | Client pages: Client Dashboard, Client Report Viewer, Daily QC | one per page | 1 (2 for hand-off ideas) |
| 8 | App-wide: Settings, Administration, the rest of App shell | one per page | 1 |

Waves 5 to 8 only need the foundation, so they may run beside waves 2 to 4 when the PC has room
(at most 4 to 5 workers building at once; each build takes a few minutes of CPU).

## Foundation items (wave 1)

These add shared parts; pages adopt them in their own wave. A foundation worker migrates at most one page as the
proof, and changes no other page's layout.

- **FND-01 PageHeader** (= SHL-08). A `PageHeader` control: title, one-line lead, optional scope chip, actions in
  the fixed order ⋯ overflow (with Refresh F5), secondary, one primary with its shortcut. Fold the nine header-bar
  classes (PanelHeader, SectionHeader, ScreenHeader, ListHeader, GroupHeading, WorkGroupBand, TableHeader,
  ToolbarBand, BarrierHeader) into three, keeping old names as aliases until the page waves remove them.
- **FND-02 Styles** (= SHL-09). One type ramp; five button roles (Primary, Secondary, Ghost, Destructive, Link):
  Outline and Secondary become one; one underline tab style with count badges (TabControl and SubTabs converge,
  Segmented only for view modes); one status pill with tones ok/warn/bad/info/neutral that replaces the StatusBadge
  class and control (keep old names as aliases). Merge identical styles (ItemTitle = RowTitle, FieldLabel =
  Secondary text, define FormLabel).
- **FND-03 SideSheet** (S4). A docked right-hand sheet host any page can use: it pushes content aside instead of
  covering it, has a header (title, ⋯ with destructive actions), body, and footer in the order status, Cancel,
  secondary, primary (Ctrl+S / Ctrl+Enter, Esc closes and asks only when there are unsaved changes). Migrate one
  small editor as proof (Test Equipment's instrument editor is a good candidate).
- **FND-04 FilterBar** (S2, S3). Search box (Ctrl+F, 200 ms debounce, search off the UI thread), filter chips
  with Clear all, view switch and sort slots, and a bulk-action bar that replaces it while rows are multi-selected.
  Works with the existing saved views (2.63.0).
- **FND-05 Feedback kit** (S7). Generalise the 2.63.0 undo-delete toast to any reversible action
  (`IUndoableAction` or similar), a page `Banner` (info/warn/bad, with action), `Skeleton` rows/tiles, and an
  `EmptyState` with one next action. Rule: never show 0 before the number is known.
- **FND-06 Page lifetime** (= SHL-02, P1-P3). Keep page view models alive between visits (today
  HomeViewModel.cs:100, 371 recreate them) and refresh in the background; a lazy-tab helper so a tab loads on first
  open off the UI thread; a `VirtualizingStackPanel`-based list style for ItemsControl lists.
- **FND-07 Key map and verbs** (S10, S12). One documented key map (Ctrl+N page primary, Ctrl+Shift+N secondary
  create, F2 edit, Delete, Enter open, Ctrl+Enter open in hub/confirm, Ctrl+S, Ctrl+P publish, F5 refresh, Esc,
  Ctrl+1..n tabs) checked by a test that finds duplicate bindings on one page; fix the clashes the review found
  (Equipment Manager Ctrl+N x4, Shielding Ctrl+N x2, Test Suites Ctrl+P). One verb per action in glossary.md.
- **FND-08 EditorFrame** (S11). Back with the path, title and state pill, save-state line, one stage primary.
  Prove it on one editor (the dose report editor is small).

## How a worker runs (handoff-safe)

1. Read `docs/design/uiux-unification/worker-brief.md` (the full rules), then this plan, `standards.md`, your
   page's `findings/<page>.md` and mockups.
2. Claim your page in `.agent-claims.md` (main checkout) and set your rows in `items.md` to `doing`.
3. Build item by item. After each item: build, filtered tests, commit, push, and set its row to `done` with the
   short hash (same commit). An item already done on master: `skipped` with the reason.
4. **Running low on context or time?** Stop at a green commit, write a handoff note at the end of your page's
   section in `handoffs.md` (what is done, what is half-done, the next step, any trap), push, and say so in your
   report. The lead starts a new worker on the same worktree with that note.
5. Never edit another page's files beyond what a foundation part needs; never touch master directly.

## How the lead runs a wave

1. Create the worktrees from current origin/master (`git worktree add .claude/worktrees/uix-<page> -b claude/uix-<page> origin/master`).
2. Start one worker per page with the worker brief and the page slug.
3. When all workers report, a merge agent merges the branches into `claude/uix-waveN`, resolves conflicts,
   bumps the minor version, runs the Release `-warnaserror` build and `tools/Run-Tests.ps1`, and pushes to master
   (Zack: merge green work automatically, don't ask).
4. Update the CHG-015 backlog entry, this plan's wave table (add a Status column note) and project memory
   (`improvements-build`-style note in `ui-review` memory).
5. Prune the wave's worktrees after merge.

## Status

Track per item in `items.md`; per wave here:

| Wave | Status | Version | Merge commit |
|---|---|---|---|
| 1a | merged | 2.65.0 | 3917adf0 |
| 1b | merged | 2.66.0 | 17b9d6c6 |
| 2 | merged | 2.67.0 | b940fd82 (with wave 5) |
| 3 | merged | 2.68.0 | claude/uix-final |
| 4 | merged | 2.68.0 | claude/uix-final |
| 5 | merged | 2.67.0 | b940fd82 |
| 6 | merged | 2.68.0 | claude/uix-final |
| 7 | merged | 2.68.0 | claude/uix-final |
| 8 | merged | 2.68.0 | claude/uix-final |
| Leftovers round 2 | merged | 2.69.0 | claude/uix-r2-final |
| Leftovers round 3 | merged | 2.70.0 | claude/uix-r2-final (with round 2; full test run green) |

All 22 pages are built and every item in `items.md` is done, except DOS-03 (skipped: the dose report editor stays in the
EditorFrame, S11). Smaller follow-ups each page noted are in `handoffs.md`.
