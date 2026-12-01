# Test suites — Input pages, part E: entry and display

Date: 2026-11-10 · Status: **Draft 2, board answers incorporated** · Follows Stages B, C and D (`docs/specs/test-suites-stage-b.md`, `-stage-c.md`, `-stage-d.md`) · Part of the input pages spec (index: `docs/specs/test-suites-input-pages.md`)

> **Links.** This spec has four files: the index (`test-suites-input-pages.md`, "Index §n") and three parts that each own their rules: **definition** (`test-suites-input-pages-definition.md`, "D§n"), **entry** (`test-suites-input-pages-entry.md`, "E§n") and **storage** (`test-suites-input-pages-storage.md`, "S§n"). A bare "§n" in a part is in that same part. Every rule lives in exactly one part; the others link to it. "§9" is the tests table at the end of each part, which holds only the rows for that part's rules. Wording follows the note headed "Wording follows `glossary.md`" in the index.

This part owns how an input page is designed in the suite editor (the Input Pages card, the page editor, layer scope editing), how readings are entered in the testing dialog (keyboard, paste, rows added while testing, live calculation, meter-file import), and how stored values are displayed and reported.

## 4. Designing a page in the suite editor

Layout (board decision P-Q11, mock-up C for version 1). Behaviour first, no pixel layout.

### 4.1 The Input Pages card

The suite home (the suite header editor, shown when no test is selected, Stage B §8.1) gains an
**Input Pages** card, beside the suite constants and general notes. It lists every input page of the
suite in the scope being edited: name, **Shared** or the owning test, the tests that read it, and a
count of tables and page cells. Actions: **Add Input Page** (creates a shared page); **Open** (edits a shared page in place; for an owned page it goes to its test, §4.2); and, on any page, the whole-page actions **Duplicate**, **Remove**, **Make Shared** (clears `test`) and **Make Owned By…** (allowed only when every reader is that one test; otherwise it is refused with the F221 message; with no reader at all it is allowed and W509 applies). In a layer scope Make Shared and Make Owned By are disabled, because `test` is identity there (§4.5, S420). Both change the definition of a draft and take effect for sessions made under later versions; sessions already made keep their form and nothing stored is converted. Make Shared and Make Owned By change nothing about keys or revisions (S§6.1), only how new sessions lay the page out. Editing the contents of an owned page is not done from the card. **Remove asks first** when stored results carry any stored value on the page (readings, picks or text), in Stage B §6's form: "214 results across 31 units have stored values on this page; they stay readable in the versions they were made under." (a draft removal affects only sessions made under later versions, S§6.2).

### 4.2 Where each page is edited

| Page | Designed from | In the other place |
|---|---|---|
| **Shared** | the Input Pages card **only** | In a test that reads it, the page is shown read-only in the test editor's Input Page panel with the link **Edit in Input Pages**, which opens it in the card. |
| **Owned** by one test | that test's editor, in the **Input Page** panel (Add Input Page there creates an owned page) | The card lists it with its owning test; Open there selects that test and focuses the panel. Its contents are not editable from the card, so each page has one place of editing. |

### 4.3 The page editor

Used in both places, with the same view models. Behaviour: add, remove, reorder and rename columns;
set kind; for a calculated column a `FormulaEditor` with the Formula Reference flyout (Stage B
§8.1) and a typeset preview; for a choice column the `items` list (add, remove, reorder, paste a
list from Excel) and the defaults; for a fixed table the row labels and the defaults per column,
pasted from Excel with the parser of §5.3; for an open table `start` and `maxRows`; `statColumns`
as ticks on reading columns; page cells likewise; the meter-file mapping (header names per column,
row header, skip rows, decimal) in a "Meter file" section of the table.

* **Rename rule** (P-Q7): the **label** of a page, table, column or page cell can change
  at any time. A choice item has no label: it is edited as text and is its own identity (stored values are the item text, S§6.2), so editing or removing one after publish is allowed but gives W512 and old stored values show as "not in list". The **id** of a page, table, column or page cell is
  fixed once created: the editor shows it as read-only text and has no way to change it, so stored
  readings and Fill From Previous, which key on the id, never detach. To get a different id the
  designer adds a new item and removes the old one (removing the old page asks first, §4.1).
* **Live preview**: the real entry view (§5) fed by `demo` values, else defaults, else the rule of
  §6.3, through `PageEvaluator`, so what the designer sees is what the physicist gets; calculated
  cells and errors show as they will, a choice column as its picker.
* The **Problems strip** (Stage B §8.1) lists F218–F227, S414–S424 (S425 only at publish) and the page warnings for the
  edited page, re-run 300 ms after the last change; publish is blocked by errors (D§7.4).
* "Used by" on a page: the tests that read it, derived and read-only.
* The test editor's Identity group gains **Applies when (live)**, a `FormulaEditor` beside the static condition, which accepts choice cells (D§3.6).
* **Removing a test** that owns pages removes those pages with it, after the same ask as Remove page (§4.1); otherwise S416 (D§3.5) would fire on the orphan.
* **Fixed-row labels.** Labels of fixed rows may be edited at any time (P-Q7 covers labels); rows are stored by position, so a relabel or reorder after publish would silently move readings **only** when values are copied across versions. The rule: Fill From Previous, Start from last and retest copy fixed row `n` only when row `n`'s label is equal (ignoring case and spacing) in the source session's resolved page and in the new one; a row whose label differs is skipped and counted in a toast ("2 rows weren't copied: their labels changed"). Within one version nothing moves, because a session resolves through its stamped version (S§6.2).
* **Renaming a test** (Stage B §6, Rename…) also rewrites `pages[].test` of the pages it owns, in the base and in every layer's `addPage`, in the same draft; a layer `patchPage` never names a test (`test` is identity, S420 in D§2.1).
* **Until P5 (guard):** Stage B's Save To Library, Duplicate Test and Add To Suite… already exist but know nothing of pages, and pages can already exist (by import) from P1. From P1 to P4 each of the three **refuses** a test that owns or reads a page or has `applies`, with the message "This test uses input pages; copying them arrives in a later version." so that nothing silently drops pages; P5 replaces the refusal with the behaviour below (Index §10). Stage B's Rename and Remove of a test that owns a page are not blocked: from P1 Rename rewrites `pages[].test` and Remove asks and removes the owned page, by the rules below (a §9 test in the P1 guard row).
* **Duplicate, library:** Duplicate Test (Stage B §8.1) copies a test's owned pages with it, with
  new page ids made unique and the copy's formulas, limits, `applies` and calculated columns rewritten to them. A shared page whose last reader is removed stays in the suite (listed in the card, W509); Duplicate Test never leaves a shared page without readers. Save To Library and Add To Suite… (Stage B §8.4) carry the owned pages in the library entry's wrapper (S§7.2a); Add To Suite makes page ids unique within the suite and rewrites formulas, limits, `applies` and calculated columns exactly as Duplicate Test does; a test that reads a
  shared page is saved with an independent owned copy of it, as library copies are independent.
* Undo/Redo, autosave and save on leave: `DraftEditorViewModel<T>` (Stage B §8.5), unchanged.
* View models in `ViewModels/Designer/`: `InputPagesCardViewModel`, `PageEditorViewModel`,
  `PageTableEditorViewModel`, `PageColumnEditorViewModel`, `PageCellEditorViewModel`. No Avalonia
  type; moves and edits are methods (`MoveColumn(tableId, columnId, index)`), tested without a window.

### 4.4 Entry view in the designer

The same `InputPageEntryView` (§5.1) serves the preview and View Suite (read-only).

### 4.5 Editing a page inside a layer

**Scope picker on the Input Pages screen (P-Q27).** The Input Pages screen has the Scope picker of Stage B §8.2 with the choices **base**, **make** and **model**; it chooses the layer scope in which pages are edited. With the base chosen the base pages are edited; with a make or model chosen the edits are derived into page ops (below).

With a layer chosen in the Scope picker (Stage B §8.2) the Input Pages card shows that scope's
**resolved** pages, each item tinted by origin (base, make layer, model layer) as the outline is. Where each page is designed is §4.2, in a layer scope as in the base. The
administrator edits the resolved page; the op is derived, never written by hand:
`OverrideOpBuilder.DerivePage(SuitePage? basePage, SuitePage? edited) → OverrideOp?` returns `null` when
equal, `addPage` when the base has no such page, `removePage` when the edited one is absent, else the smallest `patchPage` (keyed children, whole arrays where changed, `null` for removed
ids). Property the tests pin: for every pair, `Resolve(base + DerivePage(base, edited)) == edited`. A page added by a layer has no position of its own: it is appended after the base pages in the layer's op order.
Toolbar per page, table and column: **Revert To Base** (drops the keys of the patch below that
item) and, beside each changed field, the base value. Identity fields (id, `test`, kind of a column or page cell, `rows.mode`) are
read-only in a layer (S420, D§2.1).

**Pages that exist only in a layer.** A page the layer adds shows tagged **Added in this layer**; a base page the layer removes shows struck through, tagged **Removed in this layer**, and Revert To Base restores it. Add Input Page in a layer scope writes an `addPage`; Remove on a base page writes a `removePage`; Remove on a layer-added page deletes its `addPage`. A layer-added shared page is edited from the Input Pages card and a layer-added owned page from its owning test in that scope (a base test or a layer-added one), as in §4.2. A removed page that tests still read shows those tests in the Problems strip with F218 until they are removed or changed.


## 5. Entering readings

### 5.1 One shared view

The input page is drawn by **`Views/InputPageEntryView.axaml`**, used by the testing dialog, the
designer's preview and View Suite (read-only), exactly as `TestEntryCard.axaml` (Stage B §8.5) and
`WalkthroughEntryView.axaml` (Stage C §4) are shared. The testing dialog does not get a second implementation. View models:
`InputPageViewModel`, `PageTableViewModel`, `PageRowViewModel`, `PageCellViewModel` in `ViewModels/`,
with no Avalonia type; `TestSessionEditorViewModel.cs:1282` (`TestInputViewModel`) and `:1280-1450`
(collecting the inputs) call them, `TestSessionFactory.cs:48-330` (new session, Start from last, retest) builds them from the resolved
suite, and `LivePreviewViewModel.cs:228-247` feeds them in the designer.

**Where pages are entered in the testing dialog (changed 2026-11-30, replaces "placed in the test's card after the
inputs" and the page home of a shared page).** The Tests tab has a tab strip: first the **Data Entry tab** (badge: how many
tables the session's pages hold, a page's cells counting as one table), then one **section tab** per section of the suite
in suite order (badge: tests done / tests in the section; tests with no section are in "General"). A suite with no input
pages has no Data Entry tab, and one with one section and no pages has no tab strip. The Data Entry tab shows every input
page that a test of the session reads (or owns) once, in suite order (`DataEntryPages`; a retest of some tests leaves out the
pages none of them reads, which are still evaluated as `InputPages` but would be saved under no test; with no such page there
is no Data Entry tab), each with `InputPageEntryView` (entry, paste, meter import, CSV export, undo, row
keys unchanged); at the right of each table's title (and above a page's cells) a **Used by** line names the tests whose
formulas read it (`PageReadAnalysis.ItemsByTest`: a test's own reads plus what its calculated cells and columns read; at
most three names then "+n more", every name in the tooltip; a page no formula reads names its own test; a table's row count
`{…rows}` is not a read of its values). A page whose cells are all calculated (values worked out from its tables, such as
the X-ray station errors) folds them under **Show calculated values (n)**. Pages are never drawn on a test card. A page
owned by a test marked Not performed stays on the Data Entry tab, locked, with the line "Not performed: <test>". The
session opens on the Data Entry tab when it has pages to enter, with the cursor in the first empty reading; a session that
is only viewed, or is already complete, opens on the first section tab.

A **section tab** shows the test cards of its section. Under the card's header row (number and name, "Criteria: … ·
reference", Limit and Previous, result and status) a card shows the test's formula typeset in an inset box (a long formula
scrolls sideways, and down past `CardFormulaMaxHeight`), then
**Readings used**: one compact read-only table per page table the formula reads (the columns it reads, every column for
a row reference, only rows with a value) and one for the page cells it reads, with the live values. Under it **Edit in
Data Entry** (**Show in Data Entry** on a session that is only viewed: shows the Data Entry tab, scrolls to the first table
the test reads, or the cells when it reads no table or cell to enter, and highlights it with the accent edge) and
**Walkthrough**. Readings used is replaced only when one of its values changed, and a reading of a test's own inputs (no
page changed) redraws only the charts that name that test's result. A test's own inputs (not on a page) stay on the card as before. When the session's report template
has `dataChart` blocks, each chart is drawn on the card of the test it belongs to: the test its formulas or `when` name,
else the test reading most of the page columns and cells it plots (an exact column counts twice a whole-table row
reference; a test whose name is the chart's title first, else the first in suite order; a `;` list is read part by part); it is drawn from the live values with the report's own series, reference lines, axis ranges and kinds
(`DataChartBlock.Plot`, `Controls/DataChartView.cs`), once it has more than one point. The designer's live preview uses
the same card, without Edit in Data Entry.

**Layout toggle.** The band under the tabs has **Tabs | Side by side** (only when the session has pages). Side by side
puts the Data Entry pane on the left and the selected section on the right, each scrolling on its own; the tab strip
then lists only the sections. The choice is kept per account (`TestingLayoutStore`, `AppSettings` key
`Testing.<user id>.Layout`). While a page has a conflict, a section tab says why Complete is unavailable, with **Go to Data
Entry**. The suite notices above the tabs sum up the "no value" lines (one per test whose condition reads an empty unit
field) in one line, "6 tests are included because this unit has no value for …", with the lines under **Details**
(`SuiteNoticeSummary`).

**Dialog size.** The testing dialog fills the window's content area (below the window's title bar and caption buttons) less
`EditorWindowMargin`. It is shown over a page's dialog host, which covers only the page area, so while it is open that host
is stretched over the content area at animation priority (its own margin and its ancestors' clipping are left as set) and put
back when the dialog is taken off the screen after its fade-out (or `RestoreDelay` after Closing, should that not happen).

Reading cells are numeric reading fields as Stage B §3 describes for readings. Calculated cells and
the row label are read-only, muted, and never take focus by Tab. A choice cell is a **picker** (its default shows as an ordinary selected item, D§3.6); a text cell a wrapping text field that grows to four lines and then scrolls (newlines are replaced by a space on entry and paste; typing past 1,000 characters is refused at the limit with a toast "Text is limited to 1,000 characters", and a paste is cut, §5.3). Error markers: a calculated cell with an error is marked on the cell (which code shows on the cell and which in the test: D§3.5); an E315 marks the empty reading cells that the failing formula reads; E314 marks the empty page cell; E316 shows a note on the table ("No rows entered"); E318 marks the row label; E319 marks the empty choice cell; E320 is not a cell marker, it appears on the test card. The tooltip is the message with the code.

### 5.2 Keyboard

| Key | Action |
|---|---|
| Tab / Shift+Tab | next / previous entry cell (reading, choice, text): left to right, then the next row, then the next table, page cell, then the next input of the card |
| Enter | the cell below in the same column; in an open table on the last displayed row it stays (Enter never creates a row and never moves up; a new row appears when a value is stored, §5.4) |
| Shift+Enter | the cell above in the same column; on the first row it stays |
| Enter in an input's reading fields (outside a table) | unchanged from Stage B §3: the next reading, then the next input |
| Enter / Shift+Enter in a page cell (outside a table) | the next / previous reading page cell in page order, as Tab does |
| Up / Down | the cell above / below (in a reading or text field only when the caret is at the start / end of the text; in a choice picker they change the selection) |
| Typing in a choice picker | selects the first item that starts with the typed text, ignoring case |
| Enter on the last displayed row at `maxRows`, or Ctrl+Enter when the new row (§5.4) does not exist because the display is at `maxRows` | the cursor stays where it is and a toast says "row limit" |
| Ctrl+Enter | moves to the new row of an open table (§5.4), or stays if that row is at or above the cursor row (empty rows above it, gaps included, are never targets); it exists already, so nothing is added and an empty row is never used; a row is never inserted in the middle, because that would renumber the stored `#n` keys (§5.4) |
| Ctrl+Enter with nothing stored; Enter and Ctrl+Enter on a fixed table | an open table with nothing stored: Ctrl+Enter goes to row 1 (§5.4); a fixed table never adds a row: Enter moves to the cell below, and on the last row to the next table, page cell or input, as Tab does; Ctrl+Enter does nothing |
| Delete | clear the cell: an empty cell has no key; what Delete does to a defaulted choice or text cell is D§3.6 |
| Ctrl+Delete | clear the row's entered cells; a row that is then empty stays a gap or a start row; the display shrinks by itself as §5.4 says, so an emptied last row beyond the start rows is simply no longer shown |
| Ctrl+V | paste (§5.3) |
| Ctrl+Z | undo the last paste, meter-file import (from P4) or row clear (one level, per session view; not typed edits) |

### 5.3 Paste from Excel

* Source: the text on the clipboard, in Excel's TSV form: cells by tab, rows by newline (`\r\n` or `\n`). A field that starts with `"` is quoted (Excel quotes a cell that contains a tab, a newline or a quote): it runs to the closing quote, may contain tabs and newlines, and `""` inside it is a literal quote; newlines inside a quoted field become a space (the entry rule of §5.1).
  A trailing newline is ignored. A single value with no tab or newline pastes as typing would: a number by the number rules below, a choice cell by the choice rule, a text cell by the text rule (the same parsers as a multi-cell paste).
* Target: the pasted block starts at the focused entry cell and fills right and down. Columns of
  the block map to the table's **entry** columns (reading, choice, text) in order, skipping
  calculated columns. Rows map to rows; in an open table rows are added as needed up to `maxRows`;
  beyond the last column or the last row of a fixed table (or `maxRows`) the rest is dropped and a
  toast says how many cells.
* **Numbers** (reading columns): read by `PageClipboard.ParseNumber`, **not** by `TestFormat.TryParse` (which is culture-first and lenient: under a '.' culture it would read `12,5` as 125). Surrounding spaces, a `%` suffix and a unit suffix equal to the column's unit are removed; text with an exponent (`1e-3`) is read as such; a leading sign (`-` or `+`) is removed first and the rules below apply to the rest (`-1,5` is -1.5, `-1,234` is ambiguous like `1,234`). Then: with **both** separators (`1,234.5`, `1.234,5`) the last one is the decimal and the other a thousands separator; with **no** separator it is an integer; with **exactly one** separator (comma or point): if 1 or 2 digits, or 4 or more, follow it, it is the **decimal separator** (`12,5` is 12.5 under any culture; `0,123` is 0.123, because an integer part of 0 can't be a thousands group); if exactly three digits follow it and the integer part is not 0 (`1,234`, `1.234`) it is **ambiguous** (1.234 or 1234), read as the dialog's culture reads it (a ',' decimal culture takes ',' as the decimal and '.' as thousands, a '.' culture the reverse) and **flagged** under either culture (amber cell, and "2 ambiguous values stored as read (first: 1,234 stored as 1234)" in the paste summary). 
  Zero digits after a single separator (`12.`, `12,`) is not a number; repeated same separators (`1,234,567`) are thousands grouping when every group after the first has exactly three digits, otherwise not a number; a `%` suffix is removed and the number stored as written (`50%` stores 50). A cell that still doesn't parse is **not stored** and **never clears** the value the cell already held: the pasted text shows in red in the cell as an unsaved draft until the physicist leaves it, when the previous stored reading (or empty) shows again; it is counted in the toast ("3 cells weren't numbers"), and no report or export ever prints a draft.
* **Choice columns**: the cell text is trimmed, inner whitespace collapsed, and matched to an item
  **exactly, ignoring case**; the stored value is the item's own spelling. **No match**: not
  stored, the cell's existing item (or empty) is **kept**, the pasted text shows in red as a draft until the physicist leaves the cell, and it is counted ("2 cells weren't in the list"). An empty clipboard cell leaves
  the target unchanged.
* **Text columns**: stored as pasted, trimmed; with newlines replaced by a space; over 1,000 characters is cut and counted, and text that would take the table past 100,000 characters in all is refused with a toast.
* **Header rows**: the first pasted row is a header and is dropped (the toast says so) when, among the reading-column cells it would fill, at least one is non-empty text containing a letter and none is a number or number-like text (`12,` is an invalid number, never a header), and the next row is numeric there. Empty cells count as neither; a first row of only choice or text values or blanks is data.
* **Empty cells** in the clipboard text leave the target unchanged (they do not clear). A paste writes over existing values, defaults included, without asking: it is a deliberate overwrite like typing (the meter-file import asks per cell instead, §5.6).
* A paste that starts on a page cell puts the first value there and any further values into the
  following reading page cells in page order; what is left is dropped with the count in the toast.
* The whole paste is one operation: entered values are written, calculated cells recompute once.
* The same parser is the designer's paste for `defaults`, `demo` and `items`; it is
  `PageClipboard.Parse(string text, CultureInfo culture) → PastedBlock` and
  `PageClipboard.ApplyTo(PastedBlock, PageTable, int row, int column)` and `PageClipboard.ParseNumber(string text, CultureInfo culture)` (a value, an ambiguous flag, or invalid) (pure, in
  `Models/Testing/Suites/PageClipboard.cs`), and is what tests pin.

### 5.4 Rows added while testing

**The display rule (stated here only; every other place links to this section).** An open table shows **displayed rows = min(maxRows, max(start, highest stored position + 1))**: the `start` rows at first and the **new row** beyond the highest stored position, like
the empty reading Stage B §3 shows after the last filled one of an `"n"` input; a table also starts
with `start` rows, which Stage B §3 has no equivalent for. A row holding any stored value (a reading, a choice pick or text) is displayed, so a paste or import into a row beyond the display shows that row; "stored" here means any stored value; "used" (D§1) matters only for the E-codes. The `start` rows always stay on screen, and the display is exactly the formula above (the `min` stops the new row at `maxRows`; `start` is never above `maxRows`, S415). Worked examples (open table):

| # | Stored | `start` | `maxRows` | Displayed rows |
|---|---|---|---|---|
| 1 | nothing | 3 | 50 | 3 (the `start` rows) |
| 2 | rows 1 and 3 | 3 | 50 | 4 (row 4 is the new row; row 2 stays a gap) |
| 3 | rows 1 to 50 | 3 | 50 | 50 (the formula without `min` gives 51) |
| 4 | highest position 5 | 20 | 100 | 20 (the `start` rows stay) |
| 5 | a text-only row at 7 (no reading) | 3 | 50 | 8 (a stored text makes the row displayed; `rows` is not changed, D§1) |

Ctrl+Enter goes to the first row after the highest stored position (or stays); Enter only moves one cell down and stays on the last displayed row (§5.2). Rows are numbered 1…; a used row is never renumbered while the dialog is
open. Clearing a row in the middle leaves a gap: it is simply not used, its position stays (`#3`
remains row 3), and the stored keys keep their numbers (S§6.1). A fixed table never changes row count.

### 5.5 Calculated columns live

On every change of an entry cell the dialog calls `PageEvaluator` for that input page after 100 ms of quiet
(a table is at most 100 rows × 20 columns and a page at most 10 tables, so it runs synchronously on the UI thread), then
re-evaluates the tests that read the page, so the card's result, status and limits update as the
physicist types. A shared page is one `InputPageViewModel` per session, referenced by each reading
test's card (read-only in the suite editor, §4.2; in the testing dialog it is filled in from every reader's card, with S§6.2a for a marked reader),
so the same edit shows everywhere. A calculated cell is never typed into.

**A yes/no column (the display rule).** A calculated column or cell whose whole formula is a comparison (D§3.2) shows the word **Yes** (true) or **No** (false) in the entry view, read-only like any calculated cell, left-aligned, with no unit and no rounding. An empty used row where the comparison can't be made (a choice cell with no pick and no default, E319) shows the usual error marker, not Yes or No. The column is never stored; D§3.2 says where it can't be used (F227).

**Existing dialog behaviours.** "Fill From Previous" and Start from last (Stage B §3) copy a page by
key (the stored keys of S§6.1 within each test's result: test id, page id, table id, column id, row index; the test id is matched through `ResolvedSuite.IdsOf`, {id} ∪ previousIds, Stage B §6, as for inputs); a fixed table's rows follow the label rule of §4.3 (a skipped row is counted in the toast below), and a retest follows it too; an open table's previous rows are
copied up to `maxRows`; keys the resolved page lacks are not copied; rows beyond `maxRows`, keys the resolved page lacks and rows skipped by the label rule are counted and shown in one toast, never dropped silently; a copied choice value that is
no longer in the column's `items` is kept and shown as "not in list" (S§6.2). A retest takes the page values by key from the loaded page of the session being retested, as it does inputs. A shared page that has an **unresolved conflict** (S§6.1) in the source session is **not copied** by Fill From Previous, Start from last or retest: the new session's page starts empty, with its defaults, and a toast says why. For a **shared** page the source is the loaded page of the source session (S§6.1: the highest-revision copy), never one reader's raw copy, and only the cell keys are copied: **`@<page>#rev` is not**; the new session's page has no `#rev` (revision 0) and its first save writes revision 1 (one more than the highest loaded, S§6.1), then n+1 on each save (S§6.1).

### 5.6 Meter-file import into a table

Board decision P-Q10. The testing dialog's existing **Import meter readings (CSV)** (one reading per
line, matched to a field by name: `Services/MeterImport.cs`, `ImportMeterFile`, `TestSessionEditorViewModel.cs:479-504`, and `ApplyReadings`, `:511-544`)
is **unchanged** and keeps filling inputs. Each table gets its own **Import Meter File…** button,
which fills that table.

**Where the mapping is defined.** At design time, optionally, in the table's `import` property (D§2):
the file header names accepted per column, the row-label header, lines to skip, the decimal rule.
Stored in the suite definition (so versioned, diffed and exported with it). At import time the
dialog shows a **mapping preview**: each file column against a table column, pre-filled from the
design-time aliases, then from header text equal to a column's label or id, ignoring case, and with a
trailing `(unit)` removed. The physicist may change any pairing or set one to "ignore" for this
import. That per-import choice is **not stored**: the session keeps only the values (S§6.1), and the
next import starts from the design-time mapping again (P-Q15).

**Reading the file.** `MeterImport.ParseTable(string text, PageTable table, PageImport? mapping) →
TableImportResult(Rows, Warnings, Mapping)`:

* The delimiter is the one of `,`, `;`, tab that occurs most outside quotes in the header line;
  quotes as in `MeterImport.Split` (doubled quotes inside), which gains a delimiter parameter.
* `skipRows` lines are skipped; the next line is the header.
* A line directly after the header whose non-empty cells are all units (equal, ignoring case, to a
  mapped column's unit, in parentheses or not) is a **unit row** and is skipped.
* Numbers follow the `decimal` rule: `auto` uses the paste rules of §5.3 (comma decimal accepted,
  thousands separators resolved, `%` and unit suffix removed), `comma` reads `1,5` as 1.5 and `.` as a
  thousands separator, `point` the reverse. (The old name/value import reads invariant only; that
  stays.) A cell that isn't a number, or a choice cell with no matching item (matching and text rules: §5.3), is **not stored** and is
  listed in the warnings with its line and column, never dropped silently.
* Blank lines are ignored; a line with fewer cells than the mapped columns fills what it has.

**Rows.**

| Table | File rows | Effect |
|---|---|---|
| Fixed, `rowHeader` set (or a first file column equal to the table's `rowLabel`) | matched to rows by **label**, ignoring case and whitespace | a file row with no matching label is skipped with a warning; table rows the file doesn't mention stay as they are |
| Fixed, otherwise | by **position**: file row 1 → table row 1 | **too many**: the extra file rows are dropped and counted in the preview and toast; **too few**: the remaining table rows stay empty and, being unused, cause no E315 |
| Open | appended **after the highest stored position** | rows are added up to `maxRows`; **too many**: dropped at the limit, counted and shown in the preview summary and the toast (never dropped silently); **too few**: nothing else changes |

**A cell that already holds a value (P-Q18).** The import never keeps or replaces such a value
silently; it asks, per import, in the **import preview** (the same dialog as the mapping preview):

* Values going into **empty** cells need no question: they are applied, and the preview shows their
  count. A new value equal to the existing one is not a change and is not listed. An empty cell in the file leaves the target unchanged (as paste does, §5.3). The rule is by what is **stored**: any stored value is an existing value and is asked about, whatever its origin, including an untouched default of a row that is already used (defaults are stored when the row becomes used, D§1). A prefilled default of a row that is **not used** is only displayed, not stored, so for import it is not a stored value and the import fills over it (a choice default is still the cell's value for formula reads, D§3.6); such a cell is listed in the changes list only when the file's value differs from the default (marked "default", **ticked by default**, since a default is not an entry), and the physicist can untick any; a file value equal to the default is not a change; nothing is replaced without being listed.
* Every other change is listed in a table, one line per cell: row (label or position), column, **old
  value**, **new value**, and a tick box. **One default rule:** cells that would change an entered value (any stored value, including a stored untouched default of a used row) are **unticked**, so pressing Apply changes none of
  them until the physicist has chosen; displayed defaults of unused rows (below) are **ticked**: the listing rule is stated above. **Select All** and **Select None** apply to the whole list
  ("apply to all"); the list can be sorted by column to tick one column's cells together.
* The Apply button states the result ("Apply: 24 new values, 3 replaced"; a displayed default that the file replaces counts as replaced, and a value into a cell with neither a stored value nor a default is new); Cancel changes nothing.
  Cells the physicist leaves unticked keep their old value, and the toast afterwards says how many.
* Imported cells are entered data: stored like typed ones; imported reading cells mark their rows
  used (choice and text cells alone do not, D§1); calculated cells recompute once. The whole import,
  with the ticked replacements, is one operation (undo: §5.2).
(Paste, §5.3, is a deliberate overwrite like typing and doesn't ask.)

**What the existing meter-import code covers.** `MeterImport.Parse` (`Services/MeterImport.cs:27`)
reads one reading per line from a file with a Name and a Value column, invariant numbers only, and
refuses a table header with a warning; `Apply` (`:85`) copies a reading into the session result whose
test name matches; `ImportMeterFile` and `ApplyReadings` in `TestSessionEditorViewModel` call them. They
**stay unchanged** and keep serving inputs, but they **cannot serve a table**: no header-to-column
mapping, no multi-column rows, no row matching, no decimal comma, no choice or text cells. What must
change is exactly: `Split` (`:119`, `internal static List<string> Split(string line)`, comma only)
gets an optional `char delimiter = ','` (existing callers unaffected); and new members are added beside
it: `DetectDelimiter`, `ParseTable` and `ApplyToTable`, plus the table's own command in the view model.

**Tests** (§9): delimiter detection, header and unit rows, skipRows, decimal comma, `1.234,5` and the ambiguous `1,234` (read per culture and flagged in the preview; not flagged when the mapping fixes `decimal` to `comma` or `point`),
aliases and label matching, a file with extra, missing and reordered columns, fixed by label and by
position with too many and too few rows, open appended after used rows and cut at `maxRows`, existing values asked per cell (listed with old and new value, stored values unticked, displayed defaults of unused rows ticked and listed only when the file differs, Select All and Select None, Apply with none ticked changes only the empty cells, Cancel changes nothing, equal values not listed), `Split` with a delimiter leaves the old callers' behaviour, invalid cells listed, choice and text columns, one undo.


### 5.7 CSV export

Board decision P-Q25; step P5b (Index §10). This part owns the rules; the storage part only links.

* **Two commands.** **Export CSV…** on each table in the entry view writes that one table to one file. **Export Input Pages…** on the test session exports every table of every input page of the session, one file per table, into a folder the user chooses. Both are on the entry view, in the testing dialog and (read-only data) in a finished session; neither changes data.
* **File names.** `<test id>-<page>-<table>.csv`; page cells go into `<test id>-<page>-cells.csv` (two columns: label, value), written only for a page that has page cells. A shared page is exported under the first test (suite order) that reads it, as in the report (§7.1). Two names that clash inside the export (same name after the file-name clean-up) get a suffix `-2`, `-3` and so on before `.csv`. **Files that already exist in the folder (board rule 3, 2026-11-10):** the folder export asks ONE time for the whole export, with the list of the existing files, and offers **Replace All**, **Keep Both** (a number suffix on the new files) and **Cancel**; Cancel writes no file. No file is overwritten and no suffix is added without that answer; with no existing file nothing is asked. The single-table command offers the same name in the Save dialog, which asks about replacing a file itself.
* **Content, as shown.** One header row (the column labels, with the unit in brackets), then the displayed rows only (§5.4 rule): the row label first on a fixed table, then entered readings, choice and text cells and calculated columns; a yes/no column as the words Yes / No (§5.5); a cell with an error shows its code (`E315`), an empty cell is empty. Numbers have a point as the decimal separator (invariant culture), at the column's `decimals` for a calculated column and as entered for a reading.
* **Format.** Standard CSV (RFC 4180): a field with a comma, a quote or a line break is quoted, a quote inside is doubled, the line end is the one of `CsvWriter.Build` (`AppendLine`: the OS line end, CRLF on Windows and LF on macOS, like every existing export). **Rule 1, formula-like text (board, 2026-11-10):** text that starts with = + - @ tab or CR gets an apostrophe in front, as `CsvWriter.Field` does (`Services/CsvWriter.cs:26-35`), so Excel does not run it as a formula; a number stays a number (any text that parses as a number, also a negative one such as `-2.1`, is left unchanged). Text cells (text columns, choice text, labels) get the guard; numbers do not. **Rule 2, BOM (board, 2026-11-10):** the file is UTF-8 **with** a byte-order mark, like the existing exports (`System.Text.Encoding.UTF8.GetPreamble()` in front of the bytes, `EquipmentManagerViewModel.SiteTools.cs:110`, `SiteViewModels.cs:225`), so Excel shows `µ`, `°` and accents. The "no BOM" rule is for source and docs files, not for this export. **Rule 3** is under File names (one ask for files that exist). **Writer (settled from the code):** reuse `CsvWriter.Build` and `CsvWriter.Field`; `Field` already does the quoting (comma, quote, CR, LF), the apostrophe guard and keeps numbers, and the strings are built with `CultureInfo.InvariantCulture` before the call; `CsvWriter.Number` is not used (fixed `F4`, not "as shown"). There is no separate table writer: a thin helper in a new file (step P5b, `Services/PageCsvText.cs`) builds the rows "as shown", calls `CsvWriter.Build` and adds the BOM.
* **Audit.** An export writes no audit event: the existing CSV exports (`ExportResultsCsv`, `ExportCsv`) write none (they only show a "Saved …" notice), and this export mirrors that. It shows the same notice with the folder or file name.
* **Page keys.** The results CSV export (`CsvWriter.Results`) does not read page keys (S§6.1); this section is the only way page values leave as CSV.

**Tests** (§9, step P5b): the single-table and all-tables commands; one file per table with the name rule and the `-2` suffix on a clash; page cells file only when the page has page cells, two columns; header and row label; only displayed rows (§5.4 examples 2 and 5); choice and text cells as text; yes/no column as Yes / No; an error cell shows its code; invariant culture under a comma-decimal culture; a field with a comma, a quote and a line break is quoted and doubled; the line end of `CsvWriter.Build` and the BOM as the first three bytes (EF BB BF); a text cell starting with `=` gets an apostrophe and a negative number is unchanged; the one ask for existing files in the folder export: no ask when none exists, one ask with the list, Replace All overwrites, Keep Both writes numbered copies and leaves the old files, Cancel writes no file; a page id with an underscore and a capital first letter in the file name; a shared page exported once; no audit row written; the results CSV export unchanged on a session with pages.

### 5.8 Where it changes in the code

| Concern | Today | Change |
|---|---|---|
| Meter import | `Services/MeterImport.cs` (`Parse`: name/value/unit lines; `Apply` to results) | `ParseTable` and `ApplyToTable` beside them (§5.6). |
| CSV export | `Services/CsvWriter.cs` (`Build`, `Field`, `Results`) | `CsvWriter` is reused unchanged; a thin helper in a new file `Services/PageCsvText.cs` and the row builder `Services/PageCsvRows.cs` sit beside it (§5.7); the save dialogs follow `ExportCsv` in `EquipmentManagerViewModel.SiteTools.cs`, the one ask for existing files follows `LeaveScreenViewModel` (`ViewModels/Designer/LeaveScreenViewModel.cs`). |

## 6. Display of demonstration data (this part holds §6.3)

### 6.3 Demonstration data

For each page the **designer preview, View Suite and the app's demonstration data** (never a real session) fill: a reading column from `demo` (by row; rows beyond its length from the series below), else from
`defaults`, else `round(10 × (1 + 0.05 × row), 1)` with the row position starting at 1 (a plain
deterministic series, no randomness); a choice column from `demo`, else `defaults`, else the items in
turn (`items[(row − 1) mod count]`); a text column from `demo`, else `defaults`, else "Sample " and the
row number; a page cell from `demo`, else 10. A fixed table gets all its rows; an open table gets its
`start` rows.


## 7. Reports (this part holds §7.1)

### 7.1 Reports (BlockCatalogue)

* **`readings` block** (Stage D §3.1): a new property **`showPages`** (default `true`) that prints
  each input page owned by or read by a test of the block's sections, under that test (a shared page is the exception, below), as one PDF
  table per page table: the row label (fixed tables), then every column with its unit in the header,
  calculated columns at their `decimals` (a yes/no column, D§3.2, as the words Yes / No, E§5.5), choice and text columns as their text, for used rows only (a choice or text value stored in a row that is not used stays stored and is not printed); page cells as a two-column
  label/value list. A shared page is printed once, under the first test (suite order) that reads it **and passes the block's `sections` filter**; a shared page none of the block's tests reads isn't printed by it.
  Table headers repeat across PDF pages. `Services/Reporting/ReportContextBuilder.cs` builds the readings model: its readings-block loop (`:301-307`, which applies the block's `sections` filter per test) gains the pages, while `ReadingText` (`:380-433`) stays the text of multi-reading inputs, `Services/Reporting/Blocks/TableBlocks.cs:35-84` draws it; a template without the
  property gets the default, and a session without pages prints exactly what it printed. Template
  schema stays 1 (an optional property with a default); `BlockCatalogue.Entries.cs:88` gains the one
  property row. A stored choice value not in the list prints as stored. **Long text**: a text or choice cell wraps inside its column, breaking a word at the column edge if it must; it is never truncated. A choice column's natural width is its longest item up to 25 % of the table width, and longer items wrap. Reading, calculated and choice columns take their natural width and the text columns share the remainder equally, each at least 12 % of the table width; when the columns don't fit at those minimums the reading, calculated and choice columns are narrowed first (minimum width: below), and a table that still doesn't fit is printed as column groups one below the other, each repeating the row label; a row grows with its tallest cell; a row is not split across PDF pages unless it is taller than a page, and then it is split at a line.
* **Minimum column width and column groups (approved by the board, P-Q28; a rendered report test in P5 confirms it and the value changes only if text is cut).** A reading, calculated, choice or yes/no column is at least **60 pt** wide (QuestPDF points), including 10 pt of cell padding (5 each side), so 50 pt for text; text columns keep their 12 % minimum. Evidence: the defaults are Letter portrait 612 x 792 pt with 43.2 pt margins, Lato 9 pt base and 8 pt table text (`Models/Reporting/ReportLayout.cs:13-25`, `Services/Reporting/Blocks/ReportStyle.cs:82-87`, `Services/Reporting/Blocks/TableBlocks.cs:224`, `:320-336`). Usable width: Letter portrait 525.6 pt, Letter landscape 705.6 pt, A4 portrait 508.9 pt, A4 landscape 755.9 pt. **Rule:** when the sum of the column minimums is more than the usable width, the table is split into column groups, each repeating the row label; the columns are split as evenly as possible (9 columns give 5 + 4). Example: Letter portrait with an 80 pt label column leaves 445.6 pt, so 7 columns fit and 8 or more split; Letter landscape fits 10. No column grouping exists in `TableBlocks.cs` today (only `ShowEntire` at `:296`), so the split is new code in P5. The Lato glyph widths were estimated, so the P5 rendered test must confirm that 60 pt is enough.
* `Services/Reporting/Blocks/TableBlocks.cs:45` and `:69` (the readings text "12.1, 12.3, 12.2 (mean 12.2)") is unchanged for
  multi-reading inputs.
* **`summaryTable` block**: unchanged. One row per test, as today; a page-reading test shows its
  result, limits and status like any other, with no readings text in the Result cell. A test pins this.


## 9. Tests (rows for this part)

Every step: 0 errors, 0 warnings, the whole suite green (CLAUDE.md §0a). The step in brackets after each row's name is the one of Index §10 that writes its tests. This file holds only the rows for the rules it owns.

| Area | Tests |
|---|---|
| Copy guard (P1 to P4) | renaming a test rewrites `pages[].test`; removing a test that owns a page asks and removes the page; Save To Library, Duplicate Test and Add To Suite… refuse a test that owns or reads a page or has `applies` with the stated message and change nothing; a test with no pages copies as before; in a P5 build the guard is gone |
| Layers in the designer (P5) | `DerivePage` property `Resolve(base + Derive) == edited` for add, remove and patch; "Added in this layer" and "Removed in this layer" tags and Revert To Base; identity fields read-only in a layer |
| `PageClipboard` (P2) | tabs and newlines; `\r\n`; trailing newline; comma decimals; `1,234.5` and `1.234,5`; `12,5` is 12.5 under both a '.' and a ',' culture; `1,234` and `1.234` read per culture and flagged ambiguous under both; `0,123` is 0.123; `12.` and `12,` are not numbers; `1,234,567` is 1234567 and `1,23,4` is not a number; `50%` stores 50; `-1,5` is -1.5 and `-1,234` is flagged ambiguous; a quoted multi-line cell stays one cell with its newline as a space, `""` is a quote, a quoted cell may contain a tab; units and `%` suffix; header row dropped; invalid cells counted; maps to entry columns skipping calculated; choice exact match ignoring case, no match not stored and counted; text trimmed and cut; overflow dropped with count; empty cells don't clear; start on a page cell |
| View Suite (P3) | pages are shown read-only to a physicist: tables, calculated cells computed from sample data, choice items, import mapping not shown; no cell takes input |
| Yes/no column (P3, P5) | a calculated column that is a comparison shows Yes / No in the entry view, read-only and never stored; E319 marker instead of Yes / No where the choice cell is empty; the report prints Yes / No (P5); F227 itself is tested in D§9 |
| Choice and text, entry (P3) | the card of an applies-false test shows Not performed with its reason and its pages stay fillable; the notice defined in D§3.6 shows; a choice or text entry alone doesn't make a row used (no E315, no statistic, no `rows` count, P-Q16); picker selection by typing; a stored value no longer in the list shown "not in list" and kept; reorder of items doesn't change stored data; demonstration data for each kind; a text cell wraps and takes newlines as a space |
| Meter import (P4) | the rows listed in §5.6, plus design-time aliases beat header equality and a per-import change; one undo (Ctrl+Z) restores the table; the old name/value import unchanged |
| View models (P3) | a page with an unresolved conflict is not copied by Fill From Previous, Start from last or retest (toast says why); Up/Down and Shift+Enter move between rows in a table, a choice picker takes Up/Down as selection; Enter and Ctrl+Enter at `maxRows` stay with a "row limit" toast; Ctrl+Z undoes the last paste or row clear and nothing else (the meter import's undo is tested in P4); Ctrl+Delete clears the row's entered cells (the last empty row of an open table disappears, a middle row stays as a gap, stored keys removed); Ctrl+Enter moves to the always-empty new row, never adds a second, never inserts mid-table; Enter on a page cell moves to the next reading page cell; fixed rows are copied across versions only where the label still matches, others skipped and counted; Tab/Enter order including skipping calculated cells; new row appears and caps at `maxRows`; one paste = one recompute; shared page edited from two cards; Fill From Previous and Start from last copy by key; Ctrl+Z undoes a paste |
| CSV export (P5b) | the rows listed under §5.7: names `CsvExportOneTable`, `CsvExportAllTablesOneFilePerTable`, `CsvExportNameClashGetsSuffix`, `CsvExportPageCellsFile`, `CsvExportDisplayedRowsOnly`, `CsvExportYesNoAndChoiceAndText`, `CsvExportErrorCellShowsCode`, `CsvExportInvariantCulture`, `CsvExportQuotingAndLineEnd`, `CsvExportBomFirstThreeBytes`, `CsvExportPageIdUnderscoreAndCapital`, `CsvExportSharedPageOnce`, `CsvExportWritesNoAuditEvent`, `CsvExportFormulaTextGetsApostrophe`, `CsvExportNegativeNumberUnchanged`, `CsvExportExistingFilesAskOnce` (no ask when none exists; one ask with the list; Replace All; Keep Both; Cancel writes no file), `ResultsCsvUnchangedWithPages` |
| Scope picker (P5) | the Input Pages screen offers base, make and model; choosing a layer scope shows that scope's resolved pages and writes derived page ops |
| Reports (P5) | long text wraps and is never truncated; a row taller than the rest; `readings` block with `showPages` true/false; shared page printed once; header repeat across PDF pages (text extraction); Standard template golden test unchanged for a session without pages; summaryTable unchanged |
| Designer (P5) | Remove on a page with stored readings asks first, with the counts; renaming a test rewrites `pages[].test` of its owned pages (base and layer `addPage`); page and layer-op writes refuse a non-administrator (D§8.1) and library saves refuse one too (S§7.2a); the Applies when (live) field accepts choice cells and shows F225 for anything else; Duplicate Test copies owned pages with unique ids and rewritten formulas; Save To Library and Add To Suite… carry them and an independent owned copy of a shared page; add, move, remove, rename column; Input Pages card lists owned and shared; a shared page is read-only in a reading test with the "Edit in Input Pages" link; an owned page is edited from its test; Make Shared and Make Owned By; formula problems show in the strip; live preview equals the dialog's view model; F221 for a second test reading an owned page; label rename allowed after publish, id rename refused; `DerivePage` round trip and Revert To Base are in the Layers in the designer row |
| Testing dialog tabs (2026-11-30) | `TestingTabsTests`: tab strip and badges, Used by, Readings used with live values, Edit in Data Entry, Side by side kept per account, no Data Entry tab without pages, chart owner and live points, the X-ray practice charts and their owners, a retest's Data Entry pages, a view-only session on the first section, the first empty page reading, no redraw for a classic reading, the X-ray repeat shots on shot 2's Set mAs and the folded calculated cells, the suite notice summary; `TestingTabsScreenshotTests`: the dialog sized to the window over a page host, screenshots with OLYMPUS_UI_SHOTS; `TestingDialogStretchTests`: the host stretched over the content area (not a title bar), put back on Closing and on detach |
| `PageOpeningTests` (P5) | no new sidebar page, so unchanged; the Test Suites page still opens with a schema-4 draft |
