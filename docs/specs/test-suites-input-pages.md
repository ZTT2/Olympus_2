# Test suites — Input pages design spec: tables and cells for several measurements at once (index)

Date: 2026-11-10 · Status: **Draft 2, board answers incorporated (§11 holds five open questions; question 2 is also a built default)** · Follows Stages B, C and D (`docs/specs/test-suites-stage-b.md`, `-stage-c.md`, `-stage-d.md`)

An **input page** is a designable, spreadsheet-like page of data collection in a suite definition:
tables (one row per technique or exposure, one column per measurement) and page cells. Tests read
it in their formulas. It lets a physicist enter, say, a whole kVp-accuracy run (five techniques,
three exposures each) in one input page and paste it from Excel or import it from a meter file,
instead of one test with a long list of single inputs. It is board decision B9; the board's answers
to the first draft are in the table below and are built into this text.

It builds on Stage B §3 (multi-reading inputs, flat reading keys) and extends the definition format
from schema version 3 to **4, additively**. Where it touches Stage B, C or D it says so (see
"Agreement with Stages B, C, D"). This spec comes before any implementation plan.

> Wording follows `glossary.md`: a `{…}` name in a formula is a **formula variable**; "test" is one
> check in a suite; "page" alone is overloaded (sidebar page, PDF page), so this spec always says
> **input page**; a column is a **page column**, a cell outside any table a **page cell**, a cell in
> a table a **table cell**. "Override" always means an *override layer*.

## Open points for the P6 plan

The P6 plan must answer each point below before any code is written.

**(1) Needs a board choice (marked "Open for P6 plan" in the text)**

- E§7.1: the minimum width of a reading, calculated or choice column before the report table splits into two column groups.
- D§3.2: the result type of `=` / `!=` in calculated columns (may a boolean- or text-valued comparison be a column's whole formula?).

**(2) Corrected in one pass and not re-checked afterwards (the board ended the check rounds)**

- D§1, D§3.1, D§3.3, D§3.5: E316 and E318 are "reference to rows" errors, while E302, E314, E315, E317 and E319 need a value read; W509 (any reference) versus W510 (value read).
- E§5.4, E§5.2: the new-row display rule `max(start, highest stored position + 1)`, where "stored" is any stored value (reading, pick or text) and "used" matters only for E-codes.
- S§6.0: `CopyReadings` (`TestSessionFactory.cs:311`) must copy `@` page keys outside `ReadingKeys.TryParse` (step P3), or Fill From Previous, Start from last and retest drop page values.
- Settled with wording only, also unchecked: E§5.5 (a retest and Fill From Previous take the loaded page of the source session); E§4.1 and E§4.3 (the Remove ask counts any stored value); E§4.3 (S420 and S416 cited with D§2.1 and D§3.5).
- Settled with wording only, also unchecked: S§6.1 (Stage B §5 snapshots only unit attributes, layers come from the stamped version; impossible left-out examples replaced; a hidden owned page is written unchanged including its revision); S§6.0 (what `TryParse` really rejects); S§8.3 and S§9 (`MinimumAppVersion` equals the release's `<Version>` at P1 and P5); S§9 (Make Shared and Make Owned By tests moved to a P5 row); D§2.1 (`rows.labels` patch "should" change `defaults` and `demo`).

**(3) Open board questions (all of §11)**

- §11 question 1: allow `choice` on a page cell (a single choice outside any table); recommended: not in this version.
- §11 question 2: an applies-false test is Not performed and listed (E320, built default, D§3.6) or hidden like a `when` exclusion.
- §11 question 3: merge shared-page sync cell by cell, or keep the sync rule of S§6.1: the highest revision wins, an equal-revision difference within one database is a conflict (Keep This / Keep Other), and two computers saving from the same start are last-writer-wins and not detected; recommended: no merge.
- §11 question 4: release P1 to P5 as one app version (one forced update, S§8.3) or accept a second `MinimumAppVersion` rise at P5.
- §11 question 5: the draft-sync assumption (a P1 computer keeps an unreadable draft with `applies` and does not overwrite it, S§8.3), unverified against `Olympus.SyncService`; confirm in P1.

## Where things are

The spec is split so that every rule lives in exactly one file; read the index first, then the part you need. Links read "D§n", "E§n", "S§n" (a section of the definition, entry or storage part) and "Index §n" (this file).

| Part | File | Sections |
|---|---|---|
| **Definition and formulas (D)** | `test-suites-input-pages-definition.md` | D§1 model, D§2 schema 4, D§2.1 layer page ops, D§3 formulas and every error code, D§7.4 validation at publish, D§8.1 access and audit, the agreement with Stages B, C, D |
| **Entry and display (E)** | `test-suites-input-pages-entry.md` | E§4 the suite editor, E§5 entering readings (keyboard, paste, rows while testing, meter-file import), E§6.3 demonstration data, E§7.1 reports |
| **Storage and sync (S)** | `test-suites-input-pages-storage.md` | S§6 storage, S§6.2a Not performed and `when`, S§7.2 import and export, S§7.2a library rows, S§7.3 diff, S§8.2 schema, S§8.3 sync |

Boundary notes: S§6.2a (what is shown and stored per cause of Not performed) stays whole in S because it is one table; the display half links to E. The agreement table sits in D with links into E and S. The per-step tests (the old §9) are rows in the part that owns each rule.

## Board decisions already taken

| # | Question | Decision |
|---|---|---|
| B9 | Can a test collect many measurements at once? | Yes: a designable **input page** with tables and page cells, owned by one suite test or shared by several; paste from Excel; rows added while testing; calculated columns; row statistics usable in formulas. Built on Stage B §3, schema 3 → 4 additive; the writer always writes schema 4, so a computer on an older build stops syncing altogether until it is updated (S§8.3). |
| P-Q1 | Where does a shared page's data live? | Copied into the result of each test that reads it (S§6.1). |
| P-Q2 | Column statistics footer row? | No. A calculated page cell such as `mean({data.…})` does it. |
| P-Q3 | Row limit of open tables | `maxRows` defaults to 50; the designer may raise it to 100. |
| P-Q4 | Fixed-row defaults | Entered data: editable while testing and stored (D§1). |
| P-Q5 | Can override layers patch input pages? | **Yes**: a layer (make, or make + model) may patch, **add and remove** input pages, down to rows, columns and set values (D§2.1; P-Q13). *Changed from the draft's recommendation.* |
| P-Q6 | Column kinds | **Changed:** besides numbers, a table may have **choice** columns (a cell picks from a fixed list) and **text** columns; a choice value can be compared in `applies`, `cases`, limits and calculated columns (P-Q14), a text value is never usable in a formula (D§1, D§3.6). |
| P-Q7 | Renaming after publish | Labels may change; ids are locked once published (E§4). |
| P-Q8 | When does the writer write schema 4? | Always, from the first release of this feature, with the plain consequence for `MinimumAppVersion` in S§8.3; published and retired rows already stored keep their stored text and export it unchanged (S§7.2). |
| P-Q9 | Diff | By id where ids exist, by position otherwise (S§7.3). |
| P-Q10 | Meter-file import | **Changed:** a meter file can fill a table; mapping and rules in E§5.6. |
| P-Q11 | Layout (mock-up C, version 1) | Input pages have their own **Input Pages card** on the suite home; a shared page is *designed* from that card only; an owned page is edited from its test (E§4). |
| P-Q12 | Choice items in a diff | By text; a pure reorder is reported separately (S§7.3). |
| P-Q13 | Can a layer add and remove whole input pages? | **Yes** (changed): ops `addPage` and `removePage` beside `patchPage` (D§2.1). |
| P-Q14 | Can a choice value be used in a condition? | **Yes** (changed): compared with `=` / `!=` to a text literal, in a new live test condition `applies`, in `cases`, in limits and in calculated columns; never in arithmetic; never in the static `when`; a text column never (D§3.6). |
| P-Q15 | Is the meter-file mapping remembered? | No: only the design-time `import` mapping is stored (E§5.6). |
| P-Q16 | Does a choice or text value alone make a row used? | No (D§1). |
| P-Q17 | Choice and text limits | **Changed:** 50 items, 60 characters per item, 1,000 characters per text cell, 100,000 characters of text per table (D§1, E§5.3, S§6.1; report wrapping E§7.1). |
| P-Q18 | A meter-file import meets a cell that already has a value | **Changed:** ask per import and per cell in the import preview; never silently keep or replace (E§5.6). |


## 10. Steps

**Safety until the designer exists (P1 to P4).** Pages are data until P3 shows them to the physicist, and although P2 evaluates `applies` in the engine and its tests (E320, E307), nothing shows a page to a physicist before P3, so `applies` has no effect on a real session until then. **P1** reads, writes, diffs, exports and imports `pages`, choice and text columns, `import` mappings and the three layer page ops, and a draft always saves; it does **not** know `applies`, so a file with it is refused by the existing unknown-property check. A formula that reads `{data.…}` gets the existing unknown-variable error until P2 teaches the engine the family. **P2** adds `applies` (reader, writer, `Known`, schema row, evaluation). To stop a suite from being published with pages nobody can fill or conditions that never act, the validator raises **S425** (D§3.5) at publish for any `pages`, any layer page op (`patchPage`, `addPage`, `removePage`) in the P1 to P4 builds and any `applies` in the P2 to P4 builds (D§3.5). **S425 stays through P4 and is removed in P5**, which also raises `MinimumAppVersion` (S§8.3): no practice can publish a suite with pages before then, so no installed build between P1 and P5 ever syncs a published suite with pages it cannot fill, and the P3 entry view and P4 meter import are exercised through trial runs of imported drafts (Stage B §8.4); pages are authored by JSON import until P5's designer. Each step stays mergeable: P1 to P4 change nothing a physicist sees in real testing. Real use is unchanged by P1 to P4 except for the `MinimumAppVersion` rise that P1 carries (S§8.3), which is the one effect every practice sees until P5.

Each step is its own branch and a mergeable unit; the board OKs before the next. Counts are
approximate new unit tests.

| Step | Delivers | Spec |
|---|---|---|
| **P1. Format and layers** | Schema 4, `SuitePage` model classes (including choice and text columns and `import`), reader/writer (including empty `inputs` when pages exist), JSON Schema rows, the guard of E§4.3 (Save To Library, Duplicate Test and Add To Suite… refuse a test that owns or reads a page or has `applies` until P5; Rename rewrites `pages[].test` and Remove asks and removes the owned page, from P1), `ReadingKeys.TryParse` rejects `@` keys, validator structure checks S414–S416, S422, S423, W512, the publish guard S425, the layer ops `patchPage`, `addPage` and `removePage` with `MergePages`, S418–S421, S424, the `Known(…)` and `Op(…)` changes of D§2, `SuiteDiff` pages and layer sections, export and import, `MinimumAppVersion`, the three schema tests updated. No page UI except the copy and removal guards of E§4.3 (their refusal message and the Remove ask). (~70) | D§1, D§2, D§2.1, S§7.2–D§7.4, S§8 |
| **P2. Formulas** | `data` and `row` variables, `PageEvaluator`, dependency graph nodes, F218–F226, E314–E320, the test property `applies` (reader, writer, `Known(…)`, schema rows), S417, W509–W511, `applies` evaluation with Not performed propagation, typesetting and completion, `PageClipboard`, F218 in layer scopes. No page UI; formula-editor completion and the paste parser are logic with no screen of their own. (~65) | D§3, E§5.3, D§7.4 |
| **P3. Entry** | `InputPageEntryView`, view models, keyboard, picker for choice columns, paste, rows while testing, live calculation, storage keys, Fill From Previous (including the `CopyReadings` change, S§6.0), demo data, old-session display, the test card's Not-performed state, reason and notices for `applies` (E320, D§3.6), View Suite read-only, shared-page copies with `@<page>#rev` and the conflict view (one Keep button per distinct version). (~60) | E§5.1–E§5.5, S§6 |
| **P4. Meter-file import** | `MeterImport.Split` with a delimiter, `ParseTable`, `ApplyToTable`, the mapping and changes preview (per-cell replace or keep), Import Meter File… on a table, row rules, one undo. (~25) | E§5.6 |
| **P5. Designer** | raises `MinimumAppVersion` to its own version (library wrapper rows, S§7.2a, and publishable pages), the report part (`readings` `showPages`, `ReportContextBuilder` and `TableBlocks`, E§7.1), so that publishable pages are never missing from the report, removal of S425 (pages and `applies` become publishable) and of the P1 copy guard (E§4.3), The Input Pages card, the **Applies when (live)** field, Duplicate Test, Save To Library, Add To Suite… and library rows carrying owned pages (E§4.3, S§7.2a), the Input Page panel in the test editor, the page editor with live preview and Problems strip, shared-page link, Make Shared and Make Owned By, layer scope editing with `DerivePage`, Revert To Base. (~45) | E§4 |
| **P6. Docs** | glossary, `architecture.md` decision rows, `CODEBASE.md`, user guide. (~20) | "Glossary additions" |


## 11. Open questions for the board

The first draft's questions and the layout question are answered (decisions P-Q1 to P-Q18 above);
the points the answers settled (a layer-added page owned by a base test, the text cap, the
meter-import list) are in D§2.1, D§1 and E§5.6. What remains is below. Where a default is already
built it is marked, and it waits for the board's answer.

| # | Question | Recommendation |
|---|---|---|
| 1 | Allow `choice` on a **page cell** (a single choice outside any table), so `applies` need not read a table row such as `filter.1`? | Not in this version; use a one-row fixed table. Revisit with the first real request. |
| 2 | When `applies` is false the test is Not performed and stays listed (E320). Should it instead be hidden like a `when` exclusion? | Not performed and listed: the report and the audit trail show why it wasn't done. *Default built (D§3.6), awaiting the board's answer.* If the board chooses "hidden like `when`": E320 and the Not performed state of an applies-false test go; such a test is left out of the live card list (Stage B §5 style) and its readers get E311; the rule of S§6.2a for E320 goes; its entries stay stored in its result; the tests of §9 "Choice conditions" change from E320/E307 to left-out/E311. |
| 3 | Should shared-page sync merge cell by cell instead of detecting equal-revision conflicts and letting the longer chain, or the last writer, win (S§6.1)? | No: row-level sync is today's behaviour, concurrent entry on one session from two computers is rare, and the conflict view covers the detectable case. |
| 4 | P5 raises `MinimumAppVersion` a second time (P1 raises it first; P-Q8 and B9 cover only that one). Release P1 to P5 to practices as one app version (the steps still merge separately), so there is one forced update, or accept two? | Release P1 to P5 together: one forced update; accept two only if P1 must ship alone. |
| 5 | **Assumption to confirm in P1:** the sync copies a suite draft row as text, so a P1 computer that can't read a draft with `applies` keeps the row, shows it as unreadable and does not overwrite it (S§8.3). I did not verify this against `Olympus.SyncService`. If the service rewrites rows it can't parse, should drafts with `applies` be kept off older builds by the version gate? | Confirm in P1; if the service rewrites unreadable rows, hold `applies` back until P5 so it ships with the second gate rise. |


## Glossary additions

| Term | Definition | Avoid |
|---|---|---|
| Input page | A designable arrangement of tables and page cells in a suite definition, owned by one test or shared, that tests read in formulas. Code `SuitePage`; `schemaVersion` 4; on screen "Input page". | data sheet, worksheet, spreadsheet, form |
| Input Pages card | The card on the suite home in the test designer that lists a suite's input pages; shared pages are edited from it. | |
| Page table | One table of an input page: columns and rows. Code `PageTable`. | sheet |
| Page column | A column of a page table: reading, calculated, choice or text. Code `PageColumn`. | field |
| Choice column / text column | A page column whose cells pick one of its `items` / hold up to 1,000 characters of text. A choice cell can be compared with a text literal in `applies`, `cases`, limits or calculated columns, never in arithmetic or the static `when`; a text column is never usable in a formula (F223). | dropdown column, comment column |
| Choice variable | The formula variable of one cell of a choice column, `{data.<page>.<table>.<column>.<n>}`; text-valued. | choice reference |
| Applies condition | A test's `applies` formula over choice cells, unit attributes and constants, evaluated live in the testing dialog; false makes the test Not performed (E320). On screen "Applies when". Not the static condition `when`. | dynamic condition |
| Page cell | A cell of an input page outside any table (a free cell); reading or calculated. Code `PageCell`. | single value |
| Table cell | One cell of a page table, addressed by column and row position. | |
| Calculated column / calculated cell | A page column or page cell whose value is a formula over its row or the page; never typed in, never stored. | formula column, computed column |
| Used row | A table row that holds at least one stored reading that is not an untouched default (D§1); a choice or text entry never makes a row used. | filled row, active row |
| Row statistic | Mean, SD, CV, min, max, count (also sum, median, range; `.average` = `.mean`) over one table row's values; read as `{data.…r<n>.<stat>}` or `{row.<stat>}`. | row summary, row total |
| Entry | What the physicist puts in an entry cell: a reading (a number) in a reading cell, an item in a choice cell, text in a text cell. | value |
| Page variable | A formula variable of the `data` family (`{data.<page>.…}`). | page reference |
| Shared page | An input page with no owning test, read by several tests; one set of values per session; edited from the Input Pages card. | common page, global page |
| Owning test | The suite test an input page belongs to (`pages[].test`). Never "owner": glossary Known drift says the `Owner` columns mean the primary physicist. | owner |
| Page op | One of the layer ops `patchPage` (a keyed merge patch of an input page), `addPage` and `removePage`, for a make or model. | page override |
| Table mapping | The table's `import` property: file header names per column, row header, lines to skip, decimal rule, for meter-file import. | column map |
| Page key | A flat key in `TestResult.Inputs`: `@<page>.<cell>`, `@<page>.<table>.<column>#<n>` or, for a shared page's copy, `@<page>#rev`. Code `PageKeys`. | |
| Page conflict | Two copies of a shared page with the same revision and different content, after sync; the physicist keeps one (one Keep button per distinct version; Keep This / Keep Other when there are two). | merge |

"Overloaded words": the **page** entry gains input page (sidebar page · PDF page · input page);
**input** gets a new row: input (a test input) · page column · page cell (never "input" for the last two); **reading index** (the position in
a multi-reading input, `<id>#n`) gains "a page key's `#n` is a row position". "Known drift": none added. **Existing rows to change:** *Condition* (glossary Testing table) now has two kinds, the static condition `when` over unit attributes and constants (Stage B §5) and the live applies condition `applies`; *Overloaded words* gains a **condition** row (condition `when` · applies condition); *Propagated Not performed* names E307 and E320 (a false applies condition) as sources, not E307 only; *Reading* also covers a number entered in a reading cell of a page table or page cell. In this spec "value" is plain English for a reading or an entry; the glossary terms are reading (number) and entry (choice or text).
