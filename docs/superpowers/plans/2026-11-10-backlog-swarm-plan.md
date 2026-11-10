# Backlog swarm plan: merge, formula editor, colour LUTs, Test Suites redesign, input pages

> **For the session that runs a phase:** read "Rules for every phase" and your own phase only.
> You are the **lead**: you dispatch agents, build, run tests, read diffs and commit. You write
> no code and no docs yourself. A fix goes back to the agent that owns the file.

**Source:** `docs/backlog.md` entries LAY-002, ADD-005, CHG-006, ADD-006 (triaged and answered
2026-11-10), plus the merge they depend on. **Board decisions** are listed in §2; do not reopen them.

**Goal:** deliver the four entries with the cheapest agents that can do each task, one fresh
session per phase, no loss of what the entries ask for.

## 1. Facts this plan rests on (checked 2026-11-10)

- `master` is at version 2.0.17 and 564 files ahead of branch
  `claude/bug-tracking-document-design-1b3ce9` (PR #56). Merging `master` into that branch gives
  16 conflicts (listed in P0).
- The Test Suites page exists only on `master`: `Views/TestSuitesView.axaml` (tabs Suites,
  Releases, Test Library), `Views/Designer/` (about 15 panes), `ViewModels/Designer/`.
  The suite editor is `SuiteDraftPane.axaml`: outline (320 px) beside the test editor, in a
  fixed 760 px-high area under the suite list. `TestEditorPane.axaml` is one long scroll.
- `Controls/FormulaEditor` (templated control: `Text`, `Context`, `Errors`, `FormulaChanged`;
  completions and error popups built in) is used **five** times in `TestEditorPane.axaml`:
  `ConditionEditor`, `FormulaTextEditor`, `LimitMinEditor`, `LimitMaxEditor`, `LimitPassEditor`.
  `FormulaGuide.Markdown` / `Examples` hold the guide text.
- Designer dialogs are views registered on the page's `DialogManager`
  (`_dialog.Register<PublishSuiteView, PublishSuiteViewModel>()`), shown with
  `dialog.CreateDialog(vm)…Show()`. `Views/Designer/PublishSuiteView.axaml` is the pattern.
- Viewer colours: `ImageRenderer.ToBgra(frame, windowLevel, invert)` is the one place values
  become grey. Callers: `DicomImageCanvas.cs:212` (pane), `DicomViewerViewModel.cs:212`
  (thumbnails), and through `RenderPng`: `DicomViewerViewModel.Sync.cs:206` (PNG export) and
  `ReportImages.cs:121` (report images). Colour frames (`ImageFrame.Rgb`) and MONOCHROME1
  (`InvertDisplay`) already have their own handling.
- Key images are rows of table `ImageAnnotations` (`WindowCentre`, `WindowWidth`, `IsKeyImage`,
  `ShowInReport`); there is no column for a LUT.
- Suite definitions are at schema version 3 (`SuiteDefinition.CurrentSchemaVersion`). Stage B
  spec §3 already defines **multi-reading inputs**; Stage D covers report templates.
- Decision numbers on `master` run to D67. PR #56 added a D54 of its own: it must be renumbered.
- GitHub Actions is not running (billing). Until the board fixes it, every result is **local**.

## 2. Board decisions (2026-11-10)

| # | Decision |
|---|---|
| B1 | Merge `master` into PR #56's branch first; each later phase gets its own branch on top. |
| B2 | Models: every task starts on **Haiku**; after two failed checks that task alone is retried on Sonnet. Tasks marked **S-start** begin on Sonnet. No Opus. |
| B3 | One fresh session per phase. |
| B4 | LAY-002: all five formula boxes get an expand button that opens a large dialog over the page. |
| B5 | ADD-005 LUTs: hot iron, PET rainbow, inverted grey, and a wider standard set. **The DICOM standard palette tables are required from the start**: fetched from the standard and checked, never typed from memory. |
| B6 | ADD-005: LUT is per pane; also in PNG export, report images, a colour bar on the pane, and thumbnails. A thumbnail follows the pane that shows its series (grey when not shown). |
| B7 | ADD-005: a new column on the key image stores its LUT (schema migration; board merges). |
| B8 | CHG-006: mock-ups first, as HTML pages in the app's colours; the board picks one. Brief: review the page as a senior graphic designer would review a junior's deliverable; one task in focus at a time. |
| B9 | ADD-006: tables and free-form cells; a page for one suite test or shared by several; paste from Excel, rows added while testing, calculated columns, row statistics. Spec before plan. Designed together with CHG-006. |

## 3. Rules for every phase

**Lead (the session).** Dispatch, build, test, read the changed hunks (`git diff --stat`, then
targeted reads), commit, update the backlog entry's `Status`. Never edit a source or doc file.
One line of status when a wave starts or ends. Say so before any command over a few minutes.

**Model ladder (B2).** `haiku` first. A task fails its check when the build breaks in its
files or its named tests fail. First failure: send the error text back to the same agent.
Second failure: start a fresh `sonnet` agent with the same brief plus both error texts. A
Sonnet failure stops the wave: report to the board. **S-start** tasks skip the Haiku rung
(a Haiku attempt there would almost certainly be wasted, which costs more than it saves).

**Waves.** Tasks in one wave own different files and are dispatched in one message. Agents do
not build, test or commit (two builds in one checkout collide). After a wave the lead runs the
iterate build and the wave's filter, routes failures by file owner, then commits.

**Briefs.** A brief is: the rules block below, the task row, the files, and the facts from §1
the task needs, pasted. Agents do not open `CODEBASE.md`, `glossary.md` or `architecture.md`
unless the task is to edit one, then by section. Reply ≤ 10 lines: what changed, what was
skipped and why, anything unsure. No diffs, no file contents.

**Rules block (paste into every brief).**
1. Edit only the files named. Anything else you find: report it, don't change it.
2. Use the Edit tool for changes. Never `sed -i` (it strips CR from CRLF files here) and never
   PowerShell `Set-Content -Encoding utf8` (it adds a BOM). Keep CRLF.
3. Glossary terms only: test suite, suite test, suite editor (the draft editor of the Test Suites
   page), formula, formula variable, input, reading, imported series, image series, annotation,
   key image, window/level, grouped list. "Status" is overloaded: always qualify it.
4. Compiled bindings with `x:DataType`; shared classes and tokens from `Styles/Controls.axaml`
   and `Styles/Theme.axaml`; no hard-coded colours or font sizes; buttons and tabs in Title Case.
5. View models hold no Avalonia control type (cell helpers in `Controls/` are the exception).
   `Models/` is pure: no Avalonia.
6. TreeDataGrid column lambdas are expression trees: no `?.`, no `is` patterns, no calls on
   value types.
7. Tests: `[AvaloniaFact]` for anything that makes a control or page view model, `[Fact]`
   otherwise; `using var db = TestDatabase.Create();`; `Sentence_style_names`; never weaken an
   assertion; `TestDatabase` has no calendar tables (`CalendarTaskRepository.EnsureTables()`).
8. Tables and columns are additive (`Db.HasColumn` + `ALTER TABLE`), with a migration test and
   the same change in `Olympus.Sync.Contracts/SyncSchema.cs`.
9. If the task cannot be done as written, stop and say why. Do not improvise a different design.

**Checks.** Iterate: `dotnet build Olympus_2.sln -nologo -v q "-clp:ErrorsOnly;Summary"`, then
`dotnet test … --filter "<the phase's filter>"`. End of phase:
`dotnet build … --no-incremental -warnaserror`, then the full `dotnet test` **twice** (the suite
has had one-in-many failures; twice catches most). Report counts, never output.

**Version and docs.** Each phase branch raises the patch version once (`Olympus_2.csproj` and
both strings in `Packaging/macOS/Info.plist`): one Haiku task in the phase's last wave. The same
task updates the glossary rows, `CODEBASE.md` sections and user-guide page named by the phase.

**Branches.** P0 works on `claude/bug-tracking-document-design-1b3ce9`. Each later phase:
`git switch -c backlog/<phase>` from P0's result (or from `master` once PR #56 is merged).
Push and open a PR only when the board asks.

## 4. Order

| Phase | Entry | Depends on | Can run beside |
|---|---|---|---|
| P0 Merge `master` | PR #56 | — | nothing |
| P1 Formula editor dialog | LAY-002 | P0 | P2, P3, P4 |
| P2 Colour LUTs | ADD-005 | P0 | P1, P3, P4 |
| P3 Redesign critique and mock-ups | CHG-006 (part 1) | P0 | P1, P2, P4 |
| P4 Input page spec | ADD-006 (part 1) | P0; reads P3's critique | P1, P2 |
| **Gate G1** | board picks a mock-up and approves the spec | P3, P4 | |
| P5 Test Suites page rebuild | CHG-006 (part 2) | G1, P1 | P2 |
| P6 Input pages | ADD-006 (part 2) | G1, P5 | P2 |

P3 and P4 produce documents only, so they are safe beside anything. P5 and P6 change the same
page, so they run in sequence. P1 lands before P5 so the rebuild keeps the new dialog.

---

## P0 · Merge `master` into PR #56 (large; all S-start except where marked)

**Why Sonnet:** each conflict needs both sides understood; a wrong pick silently drops work.

**Wave 0 (H, read-only scout, one agent).** Run `git merge master --no-commit`, and for each
conflicted file report: path, number of conflict blocks, and one line per block naming what each
side changed. Do not resolve anything. Return the list only. (The lead then confirms the wave
assignments below still fit; a file not listed goes to the agent owning its folder.)

**Wave 1 (parallel, disjoint files).**

| Task | Model | Files | Rule |
|---|---|---|---|
| 0.1 | H | `Olympus_2.csproj`, `Packaging/macOS/Info.plist` | Take `master`'s content; version becomes **2.0.18** in all three places; keep the "raise the patch number" comment. |
| 0.2 | H | `docs/backlog.md`, `architecture.md` | Backlog: keep this branch's file whole (it is a superset of `master`'s copy; confirm no entry of `master`'s is missing, else add it). Architecture: keep every `master` row; this branch's decision row "D54" (import preload) becomes **D68**; update the two references to "D54" that this branch added in `CODEBASE.md`. |
| 0.3 | S | `ViewModels/EquipmentManagerViewModel.cs` (+ its partials if conflicted), `Tests/…/ViewModels/EquipmentManagerListTests.cs` | Keep `master`'s behaviour changes **and** this branch's grouped lists (`SiteGroups`, `UnitGroups`, `GroupedRows`, `SelectSite`, `SelectUnit`, `_rebuilding`). Where `master` changed how the lists are filled or filtered, apply that change to the grouped version. |
| 0.4 | S | `ViewModels/ShieldingViewModel.cs`, `ViewModels/ShieldingRows.cs`, `Tests/…/ViewModels/ShieldingListTests.cs` | Same rule; keep `DesignRows`, `ShieldingDocumentRow`, `ShowVerificationRows`. The file must stay ≤ 800 lines (rule `No_long_files`): move a region to a partial file if it does not. |
| 0.5 | S | `Tests/…/Imaging/DemoImagesTests.cs`, `…/Imaging/ReportImagesTests.cs`, `…/Integration/DemoDataFeaturesTests.cs`, `…/Services/PracticeBrandTests.cs`, `…/Suites/SuiteStorageTests.cs` | Keep every test of both sides. Same test changed on both sides: `master`'s body, then re-apply this branch's stronger assertion if it still compiles against `master`'s code; list any you could not re-apply. |
| 0.6 | S | `Tests/…/SuiteFormulas/FormulaEvaluatorTests.cs`, `…/Views/FormulaEditorTests.cs`, `…/Formulas/FormulaFunctionsTests.cs` | The last was **deleted on `master`** (the old formula engine went): accept the deletion, and move this branch's added cases only if the code they test still exists (name the ones dropped). The other two: rule of 0.5. |

**Wave 2 (lead).** Build. Compile errors go to the owner of the file (the grouped-list code now
meets 100 commits of `master`: expect renamed members). Filter:
`FullyQualifiedName~EquipmentManager|FullyQualifiedName~Shielding|FullyQualifiedName~Grouped|FullyQualifiedName~Imaging|FullyQualifiedName~Suites|FullyQualifiedName~Formula|FullyQualifiedName~DebtRatchet`.

**Wave 3 (H).** `Tests/…/Infrastructure/DebtAllowLists/*.txt`: only if a ratchet test fails
because a count **fell**; lower the number to the new count. Never raise one.

**Done when:** final check green twice; `git merge` committed as
`Merge master: <one line>`; the lead reports counts and which test changes were dropped.
**Risk:** `master` may have changed the test infrastructure this branch also changed
(`TestEnvironment.cs`, `Db.TestConnectionPragma`). It did not conflict textually; if tests slow
down or fail on set-up, that file goes to a Sonnet agent with both versions.

---

## P1 · LAY-002 Formula editor dialog (small)

**Design (fixed).** A dialog "Edit Formula" over the Test Suites page, about 90 % of the window
(`MinWidth` 900, `MinHeight` 600, stretches). Left, two thirds: the title of the box being
edited (for example "Formula of *Half-value layer*"), a large `FormulaEditor` bound to a working
copy of the text with the same `Context`, and under it the list of its `Errors` (code, message).
Right, one third: the formula guide (`FormulaGuide.Markdown` in the control the page already
uses to show it; if none exists, `Examples` as a list), scrollable. Bottom: **Apply** (primary;
writes the working copy back to the box) and **Cancel** (Esc; discards). Each of the five boxes
gets a `Ghost IconButton` with the `Maximize2` icon and the tooltip "Edit in a Larger Window".

| Wave | Task | Model | Files | What |
|---|---|---|---|---|
| 1 | 1.1 | H | new `ViewModels/Designer/FormulaDialogViewModel.cs` | Properties `Title`, `Text` (working copy), `Context`, `Errors`, `GuideMarkdown`, `Examples`; `ApplyCommand` (invokes an `Action<string>` given by the caller, then closes), `CancelCommand`. Closing follows `PublishSuiteViewModel`. |
| 1 | 1.2 | H | new `Views/Designer/FormulaDialogView.axaml` + `.axaml.cs` | The layout above; pattern `PublishSuiteView.axaml`. Focus goes to the editor when shown. |
| 2 | 1.3 | H | `ViewModels/Designer/TestEditorViewModel.cs`, `ViewModels/Designer/TestSuitesViewModel.cs` | `ExpandFormulaCommand(string which)` for `Condition`, `Formula`, `LimitMin`, `LimitMax`, `LimitPass`: opens the dialog with that box's text, context and a title; Apply sets the property. Register the dialog beside the two existing `Register<…>` lines. If the editor view model has no route to the page's `DialogManager`, report it; do not invent one. |
| 2 | 1.4 | H | `Views/Designer/TestEditorPane.axaml` | Wrap each of the five `FormulaEditor`s in a `Grid ColumnDefinitions="*,Auto"` with the expand button in column 1. No other layout change. |
| 3 | 1.5 | H | new `Tests/…/ViewModels/FormulaDialogTests.cs`; `Tests/…/ViewModels/PageOpeningTests.cs` only if a page was added (none is) | Apply writes back each of the five; Cancel changes nothing; the context passed is the box's own; errors of the working copy are listed; a view test that the dialog view loads (`[AvaloniaFact]`). |
| 3 | 1.6 | H | version, glossary row "Formula dialog", `CODEBASE.md` designer section, user guide for the Test Suites page | As §3. |

Filter: `FullyQualifiedName~FormulaDialog|FullyQualifiedName~Designer|FullyQualifiedName~FormulaEditor`.
**Risk:** 1.3's route to the `DialogManager` (see the task). **Not covered by tests:** how the
dialog looks; the board checks it in the app.

---

## P2 · ADD-005 Colour LUTs (medium; schema change in the last wave)

**Design (fixed).** `Models/Imaging/ColourLut.cs` (pure): `ColourLut(string Name, uint[] Argb)`
with exactly 256 entries, and `ColourLuts.All`, `ColourLuts.Grey` (the default), `ByName(name)`
(unknown or null gives `Grey`). A pane has a `Lut`; a new series resets it to `Grey`. The LUT is
applied after window/level and inversion: index = the 0 to 255 grey the renderer computes today.
Colour frames ignore it. The pane's own **Invert** stays and applies before the LUT.

**LUTs.** Built by formula (each with a test of its end points and three mid points computed by
hand in the test): Grey, Inverted Grey, Hot Iron, Rainbow, Jet, Cool, Bone. **DICOM standard
palettes (B5):** Hot Iron, PET, Hot Metal Blue and PET 20 Step from DICOM PS3.6 Annex B, stored
as data files `Assets/Luts/<name>.lut` (256 lines `r g b`) made by task 2.2 from the standard's
own tables. The formula Hot Iron is replaced by the standard one once 2.2 lands.

| Wave | Task | Model | Files | What |
|---|---|---|---|---|
| 0 | 2.1 | H | new `Models/Imaging/ColourLut.cs`, new `Tests/…/Imaging/ColourLutTests.cs` | The types above and the formula LUTs; every LUT has 256 opaque entries; `ByName` round-trips; Grey equals today's output. |
| 0 | 2.2 | **S-start** | new `Assets/Luts/*.lut`, new `Services/Imaging/LutFiles.cs`, `Olympus_2.csproj` (one `AvaloniaResource`/`Content` item), tests | Fetch the four palette tables from the DICOM standard (PS3.6, Annex B, "Well-known Color Palettes"; the standard's site publishes each as red, green and blue tables). Write the files, a loader, and tests: 256 rows each, first and last rows equal to the published first and last entries, and a SHA-256 of each file pinned in the test. **In the reply give the URL of every table used.** If the tables cannot be fetched, stop: do not type values from memory. *Sonnet because a silent transcription error is the one failure this phase cannot detect by itself.* |
| 1 | 2.3 | H | `Services/Imaging/ImageRenderer.cs`, its tests | `ToBgra(…, ColourLut? lut = null)` and `RenderPng(…, ColourLut? lut = null)`: after the grey value is known, write the LUT's colour; `null` or Grey leaves the bytes exactly as today (test: byte-for-byte equal). |
| 1 | 2.4 | H | `ViewModels/ViewerPaneViewModel.cs`, pane tests | `[ObservableProperty] ColourLut _lut = ColourLuts.Grey`; reset in the two places `Invert = false` is reset; `Lut` raises `ViewChanged` like `Invert` does if it does (check; else nothing). |
| 2 | 2.5 | H | `Controls/DicomImageCanvas.cs` | Pass `pane.Lut` at line ~212; add `nameof(ViewerPaneViewModel.Lut)` to the property names that mark the bitmap stale (line ~109). |
| 2 | 2.6 | H | `ViewModels/DicomViewerViewModel.cs`, `.Sync.cs`, `ViewerRibbonLayout.cs`, `ViewModels/ViewerContextMenu.cs`, tests | `LutOptions` (= `ColourLuts.All`), `SelectedLut` (the active pane's; follows `ActivePane`), `SetLutCommand`; add the command to the ribbon's **Window** group list; PNG export passes `pane.Lut`; the context menu gets a "Colour" group listing the LUTs with the current one checked (same `ViewerMenuEntry` shape as the tools). |
| 2 | 2.7 | H | `Views/DicomViewerView.axaml` (Window group only) | A "Colour" drop-down beside the presets drop-down, bound to `LutOptions` / `SelectedLut`; copy the presets drop-down's markup. |
| 3 | 2.8 | **S-start** | `Models/Imaging/ImageTextLayout.cs`, `Controls/DicomImageCanvas.cs`, `Services/Imaging/ImageRenderer.cs`, tests | Colour bar: a vertical strip on the right edge inside the image, with the window's top and bottom values as labels, placed by the shared image text plan (architecture D53: one layout, two drawers) and drawn by the canvas and by `RenderPng`. Hidden for Grey and when image text is off. *Sonnet: it extends a shared layout that two renderers and many tests depend on.* |
| 3 | 2.9 | H | `ViewModels/DicomViewerViewModel.cs` (thumbnail code only), tests | B6: a series' thumbnail is drawn with the LUT of the pane showing it, Grey otherwise; redraw that one thumbnail when a pane's `Lut` or series changes. |
| 4 | 2.10 | **S-start** | `Models/Imaging/ImageSeriesManager.cs`, `Olympus.Sync.Contracts/SyncSchema.cs`, the sync fixture/migration tests, `Models/Imaging/SavedAnnotation*.cs`, `Services/Imaging/ReportImages.cs`, the code that marks a key image, tests | B7: column `ImageAnnotations.Lut TEXT` (additive, null = Grey), written when a key image is marked or re-saved, read back, passed to `RenderPng` by `ReportImages`. Migration test; sync classification test stays green. *Sonnet: schema, sync contract and signed-session rules meet here.* |
| 5 | 2.11 | H | version, glossary rows "Colour LUT", "Colour bar", `CODEBASE.md` §8.17, `architecture.md` decision row (next free number), viewer user guide | As §3. |

Filter: `FullyQualifiedName~Imaging|FullyQualifiedName~Sync|FullyQualifiedName~Viewer`.
**Gate inside the phase:** the lead compares 2.2's URLs with the standard's own site before
wave 1 is committed, and tells the board which tables were used.
**Board merge:** wave 4 is a schema migration (§4.2 of `CLAUDE.md`).
**Not covered by tests:** how the colours and the colour bar look.

---

## P3 · CHG-006 part 1: critique and mock-ups (documents only)

Output folder: `docs/design/test-suites-redesign/`. Nothing in the app changes.

| Wave | Task | Model | Output | What |
|---|---|---|---|---|
| 0 | 3.1 | H (read-only scout) | reply only | For each file in `Views/Designer/` and `Views/TestSuitesView.axaml`: its panes, what each shows, every hard-coded size, colour or font, and every control not using a shared style class. `file:line` lists, no contents. |
| 1 | 3.2 | **S-start** | `critique.md` | The senior designer's review of the page as a junior's deliverable (B8), from 3.1's list and the views: hierarchy, contrast, density, alignment, consistency with the rest of the app (compare with `Views/EquipmentManagerView.axaml` and `Views/AdminView.axaml`), and flow. For each of the user's tasks (find and open a suite; edit a test; reorder and group tests; set the scope; preview and try; publish; manage releases; use the library) say what gets in the way today. End with ten rules the redesign must meet. *Sonnet: this is judgement, and everything after it is built on it.* |
| 2 | 3.3a–c | **S-start**, three agents in parallel | `mockup-a.html`, `-b.html`, `-c.html` | One self-contained HTML page each (inline CSS, no scripts beyond tab switching, no external files), drawn with the app's tokens (dark: card `#151516`, raised `#202023`, border `#333337`, text `#EDEDED`, muted `#7E7E84`, accent `#7C9CF5`; spacing 4/8/12/16/24/32; fonts 12/13/14/16/18/22) and a light variant via `prefers-color-scheme`. Each shows the same five screens with the same sample suite: suite list, test editor with the formula dialog open, outline, scope, publish. Each must meet the ten rules and keep **one task in focus at a time**. Directions: **A** a step rail (Outline → Edit Test → Scope → Preview → Publish) with one step on screen; **B** master–detail: outline always on the left, one task panel on the right, everything else in dialogs; **C** a suite home page of cards leading to full-page task screens with a breadcrumb back. Each also shows where an **input page** (ADD-006: a table of readings) would be designed and how it looks in the test editor. |
| 3 | 3.4 | H | `README.md` in the folder | One paragraph per mock-up: what it changes, what it costs (which views are rewritten), and the questions the board must answer to pick. |

**Done when:** the three pages open in a browser and the board has the README. **Gate G1 (part
1):** the board picks A, B or C (or a mix) and says what to change.

---

## P4 · ADD-006 part 1: design spec (document only)

Output: `docs/specs/test-suites-input-pages.md`, in the form of `docs/specs/test-suites-stage-b.md`.

| Wave | Task | Model | What |
|---|---|---|---|
| 0 | 4.1 | H (read-only scout) | From `docs/specs/test-suites-stage-b.md` §3 (multi-reading inputs), §7 (definition format), stage C §1 and stage D: the sentences an input page must agree with or change, with section numbers. From code: where `SuiteInput` is defined, serialised (`SuiteJson`), validated (`SuiteValidator`), resolved (`SuiteResolver`), fed to formulas (`FormulaScope`, `ReadingKeys`), shown in the testing dialog and printed. `file:line`, no contents. |
| 1 | 4.2 | **S-start** | The spec, covering exactly B9: (1) the model: an **input page** holding **tables** (columns with a name, unit and kind: reading, calculated; rows fixed by the designer or added while testing) and **free cells**; a page owned by one suite test or shared by several; (2) definition format: schema version 4, additive, old definitions read unchanged; (3) formulas: how a cell, a column and a row statistic (mean, SD, CV, min, max, count) are named as formula variables and functions, with error codes; (4) designing a page in the suite editor (uses P3's chosen layout; say "per the chosen mock-up" where layout matters); (5) entering readings: keyboard movement, paste from Excel (tab- and newline-separated, comma decimals), adding rows, calculated columns live; (6) storage of readings (`TestResults.InputData`) and what an old session shows; (7) reports, import/export, diff, validation at publish; (8) access, audit, sync contract; (9) tests each step must have; (10) steps, each a mergeable unit; (11) open questions for the board. *Sonnet: a data-model design; errors here are the expensive kind.* |
| 2 | 4.3 | H | Consistency check, reply only: every section of 4.1's list is answered by the spec; every new name is free in `glossary.md` ("Overloaded words" included); list contradictions. The lead sends them back to 4.2's agent. |

**Gate G1 (part 2):** the board approves the spec (or sends changes).

---

## P5 · CHG-006 part 2: rebuild the Test Suites page (large; planned in detail after G1)

The task list depends on the mock-up the board picks, so this phase **opens with a planning
task** and the lead posts the result for the board's OK before any code:

| Wave | Task | Model | What |
|---|---|---|---|
| 0 | 5.1 | **S-start** | From the chosen mock-up, `critique.md` and 3.1's scout list: the step plan in this file's form. Fixed by this plan: (a) wave 1 is a **contracts** task that adds the shared style classes and any new shell view model with empty bodies, so later tasks compile against fixed names; (b) one task per pane view, each owning one `.axaml` (+ code-behind), Haiku, parallel; (c) view models change only where navigation changes; behaviour and commands are kept, and every existing designer test stays green unchanged unless it asserted layout; (d) no hard-coded sizes, colours or fonts left in `Views/Designer/` (the scout list is the checklist); (e) the fixed 760 px height in `TestSuitesView.axaml` goes; (f) P1's formula dialog is kept. |
| 1… | per 5.1 | H unless 5.1 marks a task S-start with a reason | |
| last | 5.x | H | A style test: no literal colour, font size or pixel margin in `Views/Designer/*.axaml` outside an allow-list (pattern: `Tests/…/Views/SharedStyleTests.cs`); version, glossary, `CODEBASE.md`, user guide. |

Filter: `FullyQualifiedName~Designer|FullyQualifiedName~Suites|FullyQualifiedName~PageOpening|FullyQualifiedName~SharedStyle`.
**Not covered by tests:** whether it looks right. The lead asks the board to look at each
screen in the app before the phase is called done.

## P6 · ADD-006 part 2: input pages (large; planned from the approved spec)

Opens the same way: task 6.1 (**S-start**) turns the approved spec's steps into waves in this
file's form, under these fixed rules: contracts first (types and signatures of the page model,
JSON, scope names); `Models/` tasks are pure and each has its tests in the same task; schema
version 4 with a migration test and old-definition round-trip test; the formula engine gets its
names and functions before any UI; the suite editor's page designer and the testing dialog's
entry grid are separate tasks with separate files; paste from Excel is a pure parser with table
tests (tabs, newlines, quoted cells, comma decimals) before it is wired to a control; reports
last. Haiku for every task whose inputs and outputs are spelled out; S-start only where 6.1
gives the reason.

---

## 5. What this plan does not cover

- Verifying in the running app: every phase ends with a list of screens for the board to look at.
- CI: results are local until GitHub Actions billing is fixed.
- The open items of earlier entries (CHG-005 follow-ups; the ADD-003 question on unsigned
  sessions; work state outside the Dashboard chart).
- Costs are not estimated in money. Roughly: P0 one scout and six agents; P1 six Haiku tasks;
  P2 eleven tasks, three on Sonnet; P3 one scout, four Sonnet, one Haiku; P4 one scout, one
  Sonnet, one Haiku; P5 and P6 sized by their planning tasks.

## 6. How this plan was revised (26 passes)

Each pass names the weakness found in the previous draft and the change made.

1. Four entries as four tasks → phases with gates, because two entries need a board choice first.
2. The suite designer is not on the PR branch → added P0, the merge, as a prerequisite.
3. P0 as one task → found 16 conflicts by trying the merge; split by file owner.
4. Assumed the conflict contents → added a read-only scout wave so assignments rest on facts.
5. `docs/backlog.md` conflicts as add/add: `master` holds an older copy → rule: keep this branch's superset, check nothing of `master`'s is lost.
6. This branch's decision D54 collides with `master`'s numbering (to D67) → renumber to D68, with its references.
7. Version left to chance → 2.0.18 in P0, one bump per later phase, named task.
8. Fixed model per task → the board chose Haiku-first with a ladder; wrote the ladder and its stop rule.
9. Ladder alone wastes attempts on tasks Haiku will fail → a short S-start list, each with its reason.
10. Lead "integrates" → the board wants no changes from the lead; the lead builds, tests, reads and commits only, and fixes go back to owners.
11. Parallel agents building in one checkout collide (seen in this session) → agents never build; waves with disjoint files; the lead builds between waves.
12. Briefs pointing at the big docs → facts section (§1) pasted into briefs; scouts return `file:line` only.
13. LAY-002 said four boxes → `master` has five; asked the board; all five.
14. LAY-002 dialog as "a bigger box" → fixed design: working copy, Apply/Cancel, errors list, guide beside it, reuse of `FormulaEditor` and `FormulaGuide`, dialog registration pattern named.
15. LAY-002 wiring assumed a route to the dialog manager → made it an explicit stop-and-report point.
16. LUT tables "hot iron etc." → an agent would type 256 × 3 numbers from memory; formula LUTs with hand-checked points, and the board required the standard's tables from the start: a fetch-and-verify task with URLs and pinned hashes.
17. LUT order of operations unstated → after window/level and inversion; colour frames ignore it; Grey must be byte-identical to today (a test).
18. Report images needed the LUT but nothing stores it → a schema column, asked and approved; isolated in its own late wave so the rest does not wait on a board merge.
19. Thumbnails: per-pane LUT versus per-series thumbnail → asked; follows the pane showing the series.
20. Colour bar drawn twice → placed in the shared image text plan (D53) and drawn by both renderers; S-start.
21. CHG-006 "restyle the panes" → the board's feedback is about flow, not paint: critique first, three directions that each keep one task in focus, HTML mock-ups in the app's tokens, board picks.
22. Mock-ups ignored ADD-006 → each must show where an input page is designed and used; P4 reads P3's critique; one joint gate.
23. ADD-006 as a build task → spec first, built on Stage B §3 and schema version 3 → 4; a scout lists what it must agree with; a consistency check after.
24. P5 and P6 with invented task lists → they cannot be known before G1; each opens with a planning task under rules fixed here, so nothing is improvised later.
25. Checks: one final run → twice, because this session met a one-in-many failure; filters named per phase.
26. Session lessons missing → rules block now bans `sed -i` and BOM-writing commands, names the long-file rule, the ratchet rule (never raise a count), and the shared temp folder risk is covered by the fix already made.
