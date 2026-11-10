# Test suites — Input pages design spec: tables and cells for several measurements at once

Date: 2026-11-10 · Status: **Draft 1, for board review** · Follows Stages B, C and D (`docs/specs/test-suites-stage-b.md`, `-stage-c.md`, `-stage-d.md`)

An **input page** is a designable, spreadsheet-like page of data collection in a suite definition:
tables (one row per technique or exposure, one column per measurement) and page cells. Tests read
it in their formulas. It lets a physicist enter, say, a whole kVp-accuracy run (five techniques, three
exposures each) in one input page and paste it from Excel, instead of one test with a long list of single
inputs. It is board decision B9; the board's text is the scope of this spec, and nothing beyond it is
designed here (§11 lists what was left out as questions).

It builds on Stage B §3 (multi-reading inputs, flat reading keys) and extends the definition format
from schema version 3 to **4, additively**. Where it touches Stage B, C or D it says so (see
"Agreement with Stages B, C, D"). This spec comes before any implementation plan.

> Wording follows `glossary.md`: a `{…}` name in a formula is a **formula variable**; "test" is one
> check in a suite; "page" alone is overloaded (sidebar page, PDF page), so this spec always says
> **input page**; a column is a **page column**, a cell a **page cell**. Designer layout is written
> "per the chosen mock-up": the mock-ups are produced separately and this spec does not fix them.

## Board decision already taken

| # | Question | Decision |
|---|---|---|
| B9 | Can a test collect many measurements at once? | Yes: a designable **input page** with tables and page cells, owned by one suite test or shared by several; paste from Excel; rows added while testing; calculated columns; row statistics usable in formulas. Built on Stage B §3, schema 3 → 4 additive. |

## 1. The model

An **input page** (`SuitePage`) holds up to 10 **tables** and 50 **page cells**, at least one of either.

| Concept | What it is | Limits |
|---|---|---|
| **Input page** | Named group of tables and cells, with an id (`^[A-Za-z][A-Za-z0-9_]*$`, the rule of test and input ids), a name and, optionally, an owning test. | 0–10 tables and 0–50 page cells per page (at least one of either, S415); 1–20 input pages per suite |
| **Owning test** | `test` = the id of one suite test: the page is part of that test's entry card and exists only with it. `test` absent: the page is **shared** and any test may read it. | A checklist test can't own a page |
| **Table** | Named arrangement of columns and rows. Id unique within the page. | 1–20 columns |
| **Page column** | Id (unique within the table), label, unit, **kind**: `reading` (a number the physicist enters) or `calculated` (a formula over the same row, §3). | |
| **Rows** | `fixed`: the designer lists the rows (a label each, 1–100); the physicist can't add or remove them. `open`: rows are added while testing, up to `maxRows` (1–100, default 50), starting with `start` empty rows (1–20, default 3). | |
| **Page cell** | A single value outside any table: kind `reading` (entered) or `calculated` (a formula, §3). Id unique within the page and different from every table id. | |
| **Row statistic** | Mean, SD, CV, min, max or count over the values of one row of a table (§3.3). Not a stored thing: computed. | |

Rules:

* A **used row** is a row in which the physicist has entered or changed at least one reading cell. A
  prefilled default (below) is shown but does not make a row used by itself; when a row becomes used
  all its default cells are stored with it. Everything a formula reads about "the rows" means the
  used rows, in order.
* A used row with an empty reading cell is **incomplete** (E315): the cells that need a value are
  never silently skipped. A fixed table with no used row, and an open table with none, give E316.
* Reading cells are numbers. Text columns, choices and ticks are not part of B9 (§11, question 6).
* A reading column may carry **defaults** (fixed tables only): the values the designer wants
  prefilled, e.g. the set kVp per row. They are entered data from the first moment (stored and
  editable), not constants.
* **Shared page** = one set of values per session, however many tests read it. Each test that
  reads it shows it in its card; both views edit the same values (§5.5).
* A test reads a page only through formula variables (§3). There is no separate "binding" list: the
  dependency graph (Stage A §4.8) already knows what each formula reads, and the validator (§7.4)
  derives which tests use which page.
* Override layers (Stage A §3) can't patch `pages` in this version (§11, question 5). A layer's
  `add`ed test may read a base page; a left-out test (Stage B §5) leaves its owned pages out with it.

### 1.1 Where it changes in the code

| Concern | Today | Change |
|---|---|---|
| Definition | `SuiteDefinition.cs:17` `CurrentSchemaVersion = 3`; `SuiteDefinition` holds `Tests`, `Constants`, `Overrides`; `SuiteInput` at `:102` | `CurrentSchemaVersion = 4`; `SuiteDefinition.Pages` (`List<SuitePage>`); new classes `SuitePage`, `PageTable`, `PageColumn`, `PageRows`, `PageCell` in `Models/Testing/Suites/SuitePages.cs`. Tests that assert 3, or use 4 as their "newer than this build" sample, are updated in step P1: `SchemaTwoTests.cs:51` and `:70-73`, `SchemaThreeTests.cs:142-149`, `SuiteJsonPropertyTests.cs:121-123` (the newer sample moves to 5). |
| Keys | `ReadingKeys.cs:11-73` (`<id>#n`, `<id>:target`) | New static class `PageKeys` next to it (§6.1). `ReadingKeys.TryParse` returns false for a key starting `@`, so the legacy reader ignores page keys. |
| Scope | `FormulaScope.cs:122` `Inputs`, `Constants`, `Unit` | `FormulaScope.Pages` (§3.4). |

## 2. Definition format: schema version 4

All new properties are optional. A version-1, 2 or 3 definition needs no change and means exactly
what it meant. `pages` is a new top-level array, a sibling of `tests`, `constants` and `overrides`.

| Path | Type | Default / range |
|---|---|---|
| `pages` | array of page | `[]` (absent = none) |
| `pages[].id` | string | required; id rule; unique among pages; not `data` |
| `pages[].name` | string | required; shown as the page's heading |
| `pages[].test` | string | absent = shared; else the id of a non-checklist test of this suite |
| `pages[].tables` | array of table | `[]` |
| `pages[].tables[].id` | string | required; id rule; unique within the page and among its cell ids |
| `pages[].tables[].label` | string | absent = the id |
| `pages[].tables[].rows` | object | required |
| `…rows.mode` | `"fixed"` \| `"open"` | required |
| `…rows.labels` | string[] | `fixed` only: 1–100 entries; the row labels, in order |
| `…rows.start` | integer | `open` only: 1–20; default 3 |
| `…rows.maxRows` | integer | `open` only: 1–100; default 50 |
| `…tables[].rowLabel` | string | heading of the label column of a fixed table; absent = "Row" |
| `…tables[].statColumns` | string[] | ids of the columns the row statistics (§3.3) cover; absent = every reading column |
| `…tables[].columns` | array of column | required; 1–20 |
| `…columns[].id` | string | required; id rule; unique within the table; not `rows`, not `r<number>`, not a row statistic name (§3.3) |
| `…columns[].label` | string | absent = the id |
| `…columns[].unit` | string | absent = none |
| `…columns[].kind` | `"reading"` \| `"calculated"` | `"reading"` |
| `…columns[].formula` | string | `calculated` only, required there (§3.2) |
| `…columns[].decimals` | integer | `calculated` only: 0–6, default 2; the displayed rounding |
| `…columns[].symbol` | string (Typst math) | absent = the id |
| `…columns[].defaults` | number[] | `reading` column of a `fixed` table only; length = the number of rows |
| `…columns[].demo` | number[] | `reading` column only: demonstration readings by row (§6.3); in a `fixed` table length = rows |
| `pages[].cells` | array of cell | `[]`; 0–50 |
| `…cells[].id` | string | required; id rule; unique within the page and among its table ids |
| `…cells[].label` | string | absent = the id |
| `…cells[].unit` | string | absent = none |
| `…cells[].kind` | `"reading"` \| `"calculated"` | `"reading"` |
| `…cells[].formula` | string | `calculated` only, required there |
| `…cells[].decimals` | integer | `calculated` only: 0–6, default 2 |
| `…cells[].symbol` | string (Typst math) | absent = the id |
| `…cells[].demo` | number | `reading` only |

A schema-4 example that validates against the table above:

```json
{
  "schemaVersion": 4,
  "pages": [
    {
      "id": "kvpRun",
      "name": "Tube potential by technique",
      "test": "kvpAccuracy",
      "tables": [
        {
          "id": "exposures",
          "label": "Exposures",
          "rowLabel": "Technique",
          "rows": { "mode": "fixed", "labels": ["60 kVp", "80 kVp", "100 kVp", "120 kVp"] },
          "statColumns": ["kv1", "kv2", "kv3"],
          "columns": [
            { "id": "set", "label": "Set", "unit": "kV", "kind": "reading", "defaults": [60, 80, 100, 120] },
            { "id": "kv1", "label": "Exposure 1", "unit": "kV", "kind": "reading" },
            { "id": "kv2", "label": "Exposure 2", "unit": "kV", "kind": "reading" },
            { "id": "kv3", "label": "Exposure 3", "unit": "kV", "kind": "reading" },
            { "id": "err", "label": "Error", "unit": "%", "kind": "calculated",
              "formula": "({row.mean} - {set}) / {set} times 100", "decimals": 1 },
            { "id": "cv", "label": "CV", "unit": "%", "kind": "calculated",
              "formula": "{row.cov} times 100", "decimals": 2 },
            { "id": "abserr", "label": "Absolute error", "unit": "%", "kind": "calculated",
              "formula": "abs({err})", "decimals": 1 }
          ]
        }
      ],
      "cells": [
        { "id": "temp", "label": "Room temperature", "unit": "°C", "kind": "reading" }
      ]
    }
  ],
  "tests": [
    {
      "id": "kvpAccuracy", "name": "kVp accuracy", "section": "X-ray output",
      "inputs": [],
      "formula": "max({data.kvpRun.exposures.abserr})", "resultUnit": "%", "decimals": 1,
      "limits": { "max": "5" }
    }
  ]
}
```

(`…` stands for the path above it; test properties not shown are as Stage B §7. `abs` takes one number, not a list (`FormulaFunctions.cs:15`, `FormulaEvaluator.cs:573`), so the per-row absolute error is a calculated column, `abserr`, and the test takes the worst of it with `maxRows`. That checks each row's |error| against 5 %, which a signed `maxRows`/`min` pair would not.)

A test whose only data is a page has `"inputs": []`. Today's reader refuses an empty `inputs` ("At least one input is required", `SuiteJson.cs:581`); schema 4 accepts `[]` when the definition has `pages`, and the validator then raises **S417** for a test with no inputs whose formula, limits and `when` read no page variable. Older definitions have no `pages`, so their behaviour is unchanged.

**Reader and writer.** `SuiteJson` reads schema 1, 2, 3 and 4 and writes 4 (`SuiteJson.cs:49`,
`:282` refuses a file whose schema is above the current one; an older build therefore refuses a
schema-4 file with its existing message, which is the intended behaviour). Unknown properties remain
errors (`SuiteJson.cs:399`, `Known(…)`): `pages` and its children are added to the known-property
lists at `:178-184` (writer) and `:265`, `:587-630` (reader).

**Published rows are never rewritten.** As in Stage C §1: a published version with schema 1–3 keeps
its stored text and its content hash; the upgrade to the schema-4 object model happens in memory
(`Pages` is an empty list); an unchanged re-publish of old text is not offered. A schema-4 version
hashes its stored text like any other (Stage A §5). A new draft made from an old version is
written as schema 4 (identical apart from `schemaVersion`).

**JSON Schema file.** `docs/specs/olympus-suite.schema.json` gains the rows above: a `pages` array
under the root; `$defs` `page`, `pageTable`, `pageColumn`, `pageRows`, `pageCell`; `schemaVersion`
accepts 1–4; `additionalProperties: false` on each new object. A test (`SuiteJsonSchemaTests`)
validates the example in this section and every seeded definition against the file, as Stage B does
for schema 2.

## 3. Formulas

Page data is read through formula variables of a new family, `data`, and the existing list
functions and properties. No new function is needed: that is the point of the design.

### 3.1 Naming

| What | Formula variable | Value |
|---|---|---|
| A page cell | `{data.<page>.<cell>}` | a number |
| One cell of a table | `{data.<page>.<table>.<column>.<n>}` | a number; `n` is the 1-based row position (as `{x.3}`) |
| The row count | `{data.<page>.<table>.rows}` | a number: the highest row position with a value |
| A whole column | `{data.<page>.<table>.<column>}` | a **list** of the column's values in the used rows |
| One row | `{data.<page>.<table>.r<n>}` | a list of the row's values over the table's `statColumns` |
| A row statistic | `{data.<page>.<table>.r<n>.<stat>}` | a number (§3.3) |

* The root `data` is reserved: an input or constant with id `data` is S414 in a schema-4 suite that
  has pages. A suite without `pages` reads `{data}` exactly as before (an input named `data` keeps
  working).
* A column list feeds the existing list functions: `mean({data.kvpRun.exposures.kv1})`,
  `sd(…)`, `max(…)`, `min(…)`, `count(…)`, `median(…)`, `cov(…)`, `percenterror(list, list)`,
  `linearity(list, list)` (Stage B §2.2). The list holds values of used rows only; a calculated
  column holds a value for every used row.
* An index in `{…<column>.<n>}` is the row **position**, not the place among used rows. In a fixed
  table the validator checks it against the row count (F219). At evaluation a position whose row is
  not used is **E318**, and a used row with an empty reading cell is E315, so a gap in an open table
  (§5.4) is never skipped by an index.
* `{data.<page>.<table>.rows}` is a number: the highest row position that has a value (gaps count);
  `count({data.<page>.<table>.<column>})` is the number of used rows. They differ exactly when there
  is a gap.
* Inside a sum or product the bound index is a row position: `sum_(i=1)^({data.p.t.rows}) {data.p.t.col.i}`.
  With a gap this is E318, by design; list functions (`mean`, `sd`, `count`) ignore gaps and are the
  idiom for tables that can have them. (Stage B's "`n` = reading count of the first multi-reading
  input" is unchanged and does not apply to pages: `n` must be spelled out.)

### 3.2 Calculated columns and cells

A calculated column's formula is evaluated once per used row; a calculated cell's once. Allowed
variables (anything else is F222):

* `{<column>}`: the value in this row of another column **of the same table** (reading or calculated).
* `{row.mean}`, `{row.sd}`, `{row.cov}`, `{row.min}`, `{row.max}`, `{row.count}`, `{row.sum}`,
  `{row.median}`, `{row.average}` (= mean): the statistics of this row (§3.3); `{row.n}`: this row's 1-based position. `row.`
  is valid only in a calculated column (F220).
* `{data.…}` of any column, cell or row of this or another page (so a column can use the page's
  page cells or another column's statistics: `{data.kvpRun.temp}`, `mean({data.kvpRun.exposures.kv1})`).
* `{const.…}`, `{unit.…}` (unit attributes, Stage B §5).
* Not allowed: `{<inputId>}`, `{test.<id>.result}`, `{result}`. A page is data collection; it does
  not depend on a test's result (F222). A test reading a page is the only direction.

**Cycles.** The dependency graph gains one node per calculated column and calculated cell. A column
that reads another column of its own table by `{col}` depends on that column; one that reads
`{data.p.t.col}` depends on the whole column. A cycle, including a column reading its own list, is
**F209** with the path listed in page order (the existing code; the message names "page.table.column").

**Rounding.** A calculated value is computed at full precision and is what downstream formulas use.
`decimals` only rounds what the page displays and what the report prints. (A test's own result keeps
Stage A's rule: compare at `decimals`, store at `decimals + 2`.) Contrast with "stored rounded
values" in Stage A §4: page calculated values are not stored at all (§6).

### 3.3 Row statistics

Over the table's `statColumns` (default: every reading column) of one **used** row. An empty reading
cell in a used row is E315, so a statistic never silently changes its sample size. `r<n>` of a row
that is not used is E318 (a row with no readings has no statistics, not zeros); `{row.…}` is only
evaluated for used rows.

| Property | Meaning | Needs |
|---|---|---|
| `.mean` (also `.average`) | arithmetic mean | 1 value |
| `.sd` | sample standard deviation | 2 values (E304 otherwise, the existing code) |
| `.cov` | coefficient of variation, `sd / mean`; on screen **CV** | 2 values; mean ≠ 0 (E302) |
| `.min`, `.max` | extremes | 1 value |
| `.count` | number of values | 0 or more |
| `.sum`, `.median` | as the input properties of Stage B §2.2 | 1 value |

These are the names Stage B §2.2 gives to the input properties, so one name means one thing. Names
**reserved for column ids** (S415): `rows`, `mean`, `average`, `sd`, `cov`, `min`, `max`, `count`,
`sum`, `median`, `n`, and any `r` followed by digits.

### 3.4 Engine changes

| Where | Change |
|---|---|
| `VariableKind` (FormulaAst) | `Data` and `Row` |
| `FormulaScope.cs:122` | `Pages`: a dictionary page id → `PageSlots` holding the cell values, each table's rows × columns (reading values text-parsed, calculated values filled by `PageEvaluator`) and the `statColumns`; `FormulaScope.Row` set while one calculated column row is evaluated |
| `FormulaValidator.cs:134` (`ListFunctions`) | unchanged: a `data` list variable is a list value like `{x}` of a multi-reading input |
| `FormulaValidator.cs:585` (`ValidateTests`) | takes the suite's `pages`; checks names (F218–F222); the test list gains the owned-page rule (F221) |
| `FormulaEvaluator.cs:515` | evaluates `Data` and `Row` variables (E314–E318); big-operator index check unchanged |
| `SuiteDependencyGraph` | nodes for calculated columns and cells; test → page node edges; cycle = F209 |
| `PageEvaluator` (new, `Models/Testing/Suites/Formulas/`) | evaluates all calculated columns and cells of a page in dependency order, once per change, giving each cell a value or a `FormulaError`; used by the dialog (live) and by `SuiteTestEvaluator` |
| `FormulaEditorModel` / `ValidationContext` | completion and highlighting know pages, tables, columns, cells and row properties |
| `FormulaTypesetter` | a `data` variable prints its column or cell **symbol** (`symbol`, else the id, upright); `{row.mean}` prints as an overline; `{data.p.t.col.3}` as the symbol with subscript 3 |

### 3.5 Error codes

Checked against the four stage specs and the code (`F` to F217, `E` to E313, `S` to S413, `W` to W508,
`R` 600–607, `I` 506 are taken); the numbers below are the next unused ones in each series.

| Code | When | Message (example) |
|---|---|---|
| F218 | validate | `Unknown page item {data.kvpRun.exposure.kv1} — did you mean exposures?` (also an unknown row property) |
| F219 | validate | `{data.kvpRun.exposures.kv1.7}: the table "Exposures" has 4 rows` |
| F220 | validate | `{row.mean} can only be used in a calculated column` |
| F221 | validate | `'kvpRun' belongs to 'kvpAccuracy'; 'hvl' can't read it` (a page owned by one test read by another) |
| F222 | validate | `A page formula can only use {data.…}, {row.…}, columns of its own table, {const.…} and {unit.…}` |
| E314 | evaluate | `"Room temperature" is empty` |
| E315 | evaluate | `Row 3 of "Exposures": "Exposure 2" is empty` |
| E318 | evaluate | `Row 3 of "Exposures" has no readings` (a row position or `r<n>` that is not a used row) |
| E316 | evaluate | `No rows entered in "Exposures"` |
| E317 | evaluate | `"Error", row 2, couldn't be calculated: Division by zero` (the inner message; reading a failed calculated cell) |
| S414 | suite | `'data' is reserved when a suite has input pages` |
| S415 | suite | page structure: a page with no table and no page cell, duplicate ids, a reserved column id, a count out of range, `formula` on a reading column or none on a calculated one, `defaults` on an open table or on a calculated column, wrong `defaults`/`demo` length, `statColumns` naming a missing or calculated column, `labels` on an open table |
| S417 | suite | `'kvpAccuracy' has no inputs and reads no input page` |
| S416 | suite | `Page 'kvpRun' belongs to 'hvl', which isn't in this suite` (or is a checklist) |
| W509 | suite | `Page 'kvpRun' isn't read by any formula` |
| W510 | suite | `Cell "Room temperature" isn't read by any formula` (a reading column or page cell no formula reads; a column in `statColumns` counts as read when a calculated column of the table uses `{row.…}` or a row statistic is read) |
| W511 | suite | `Page 'shared1' is read by only one test; make it that test's own page?` |

E314–E318 make the test **Incomplete** (Stage B §2.3 rule for E308–E310); a limit or formula
reading a row statistic with too few values uses the existing E304; division by zero in a calculated
column is E302 *in that cell*, shown on the cell and, where read, E317 in the test.

## 4. Designing a page in the suite editor

Layout is **per the chosen mock-up**. The behaviour this spec fixes, whatever the layout:

* Pages are edited in the test designer (Stage B §8), administrators only. A page owned by a test
  is reached from that test's editor; a shared page from the suite header editor. Add Page,
  Duplicate, Remove, Rename (the id of a page, table, column or cell is locked once any published version has it, as a test id is. Unlike a test (Stage B §6) there is no `previousIds` for pages: stored readings and Fill From Previous key on the id, so a rename would detach them (§11, question 7). Before the first publish a rename also rewrites the formulas of the same draft that read it; after it the designer offers Add New And Remove Old instead).
* Table editing: add, remove, reorder and rename columns; set kind; for a calculated column a
  `FormulaEditor` with the Formula Reference flyout (Stage B §8.1) and a typeset preview; for a
  fixed table the row labels, and the defaults per reading column, in a list where the designer can
  paste a column of values from Excel (the same parser as §5.3); for an open table `start` and
  `maxRows`; `statColumns` as ticks on the columns; page cells likewise.
* **Live preview**: the real entry view (§5) fed by sample readings (`demo`, else the column's
  `defaults`, else the rule of §6.3) through `PageEvaluator`, so what the designer sees is what the
  physicist gets; calculated cells and errors show as they will.
* The **Problems strip** (Stage B §8.1) lists F218–F222, S414–S416 and the page warnings for the
  edited page, re-run 300 ms after the last change; publish is blocked by errors (§7.4).
* "Used by" list on a page: which tests read it, derived (read-only).
* **Duplicate, library:** Duplicate Test (Stage B §8.1) copies a test's owned pages with it, with new page ids made unique and the copy's formulas rewritten to them. Save To Library and Add To Suite… (§8.4) carry the owned pages inside the library entry's `pages`; a test that reads a shared page is saved with an independent owned copy of it, as library copies are independent.
* Undo/Redo, autosave and save on leave: `DraftEditorViewModel<T>` (Stage B §8.5), unchanged.
* View models in `ViewModels/Designer/`: `PagesEditorViewModel`, `PageEditorViewModel`,
  `PageTableEditorViewModel`, `PageColumnEditorViewModel`, `PageCellEditorViewModel`. No Avalonia
  type; moves and edits are methods (`MoveColumn(tableId, columnId, index)`), tested without a window.
* In a layer scope (Stage B §8.2) the pages group is read-only with "Pages can't be overridden"
  (§11, question 5).

## 5. Entering readings

### 5.1 One shared view

The input page is drawn by **`Views/InputPageEntryView.axaml`**, used by the testing dialog, the
designer's live preview and View Suite (read-only), exactly as `TestEntryCard.axaml` (Stage B §8.5)
and `WalkthroughEntryView.axaml` (Stage C §4) are shared. It is placed in the test's card after the
inputs. The testing dialog does not get a second implementation. View models:
`InputPageViewModel`, `PageTableViewModel`, `PageRowViewModel`, `PageCellViewModel` in
`ViewModels/`, with no Avalonia type; `TestSessionEditorViewModel.cs:1282` (`TestInputViewModel`)
and `:1280-1450` (collecting the inputs) call them, `TestSessionFactory.cs:48-330` builds them from
the resolved suite, and `LivePreviewViewModel.cs:228-247` feeds them in the designer.

Reading cells are numeric reading fields as Stage B §3 describes for readings. Calculated cells and the row
label are read-only, muted, and never take focus by Tab. A cell with an error (E302, E315, E317)
shows a marker; its tooltip is the message with the code.

### 5.2 Keyboard

| Key | Action |
|---|---|
| Tab / Shift+Tab | next / previous reading cell: left to right, then the next row, then the next table, cell, then the next input of the card |
| Enter / Shift+Enter | the cell below / above in the same column; at the last used row of an open table with a value, adds a row (up to `maxRows`) and moves into it |
| Up / Down | the cell above / below (also inside a caret in a numeric reading field only when the caret is at the start / end of the text) |
| Ctrl+Enter | add a row below the current one (open table) |
| Delete | clear the cell |
| Ctrl+Delete | clear the row's readings; an open table's last row that is then empty disappears, a middle row stays as a gap (§5.4) |
| Ctrl+V | paste (§5.3) |
| Ctrl+Z | undo the last paste or row clear (one level, per session view; not for typed edits) |

### 5.3 Paste from Excel

* Source: the text on the clipboard. Rows are separated by newline (`\r\n` or `\n`), cells by tab.
  A trailing newline is ignored. A single value with no tab or newline pastes as typing would.
* Target: the pasted block starts at the focused reading cell and fills right and down. Columns of
  the block map to the table's **reading** columns in order, skipping calculated columns. Rows map to
  rows; in an open table rows are added as needed up to `maxRows`; beyond the last column or the last row
  of a fixed table (or `maxRows`) the rest is dropped and a toast says how many cells.
* **Numbers**: parsed with `TestFormat.TryParse` (the dialog's culture rule), then, if that fails,
  the invariant forms: a comma decimal (`12,5`) is read as 12.5 when the text has no point; with both
  (`1,234.5` or `1.234,5`) the last separator is the decimal and the other is a thousands separator;
  a leading or trailing space, a `%` suffix and a unit suffix equal to the column's unit are
  removed. A cell that still doesn't parse is **not stored**, is marked invalid (red, the text kept in
  the cell until edited) and counted in the toast ("3 cells weren't numbers").
* **Header rows**: if the whole first pasted row is non-numeric and the next row is numeric, the first
  row is dropped and the toast says so.
* **Empty cells** in the clipboard text leave the target unchanged (they do not clear).
* A paste that starts on a page cell puts the first value there and any further values into the following reading page cells in page order; what is left is dropped with the count in the toast.
* The whole paste is one operation: entered values are written, calculated cells recompute once.
* The same parser is the designer's paste for `defaults` and `demo` (§4); it is
  `PageClipboard.Parse(string text, CultureInfo culture) → PastedBlock` (pure, in
  `Models/Testing/Suites/PageClipboard.cs`) and is what tests pin.

### 5.4 Rows added while testing

An open table shows `start` rows plus an always-empty **new row** at the end (until `maxRows`), like the empty reading Stage B §3 shows after the last filled one of an `"n"` input; a table also starts with `start` rows, which Stage B §3 has no equivalent for. Typing into the new row makes it used and shows the next new row. Rows
are numbered 1…; a used row is never renumbered while the dialog is open. Clearing a row in the
middle leaves a gap: it is simply not used, its position stays (`.3` remains row 3), and the stored
keys keep their numbers (§6.1). A fixed table never changes row count.

### 5.5 Calculated columns live

On every change of a reading cell the dialog calls `PageEvaluator` for that page after 100 ms of
quiet (the page is at most 100 rows × 20 columns, so it runs synchronously on the UI thread), then
re-evaluates the tests that read the page, so the card's result, status and limits update as the
physicist types. A shared page is one `InputPageViewModel` per session, referenced by each reading
test's card, so the same edit shows everywhere. A calculated cell is never typed into.

**Existing dialog behaviours.** "Fill From Previous" and Start from last (Stage B §3) copy a page
by key (§6.1: test id, page id, table id, column id, row index); an open table's previous rows are
copied up to `maxRows`. Meter file import does not fill pages in this version. Retest takes the first
session's page values by key as it does inputs.

## 6. Storage

### 6.1 `TestResults.InputData`

`TestResult.Inputs` stays `Dictionary<string, string?>` (`TestSession.cs:111`, `TestManager.cs:54`
`InputData TEXT`, `:140`, `:314`). Page values are further flat keys, in the style of Stage B §3:

| Key | Holds |
|---|---|
| `@<page>.<cell>` | a page cell's reading |
| `@<page>.<table>.<column>#<n>` | one reading cell of a table; `n` = 1-based row position |

* `@` can't occur in an id, `.` can't occur in an id, so no key collides with `<id>`, `<id>#n` or
  `<id>:target`. `ReadingKeys.TryParse` (`ReadingKeys.cs:29`) returns false for a key starting `@`,
  so every existing reader (CSV export, history, the legacy reader) ignores page keys; each gets a
  test with a page session.
* Written with a point decimal and the stored number text as typed after parsing (`12.5`), like readings.
* **Calculated columns and cells are not stored.** They are recomputed from the readings and the
  definition stamped on the session, so they cannot drift. Row statistics likewise.
* **Where**: an owned page is stored in its owning test's `TestResult`. A **shared page is stored in every
  test result that reads it** (identical copies, written together by the session saver). On load the
  copy in the earliest result by `SortOrder` wins and a difference is logged; this keeps each result
  readable on its own (history, client view, export) without a new table.
* A cleared cell has no key; an empty string is never stored.
* The count of rows of an open table = the highest `n` that has a value (as `"n"` readings).

### 6.2 What an old session shows

* A session made under a schema 1–3 version has no `@` keys and its definition has no pages: it
  renders and amends exactly as before; this spec changes nothing for it (a test in the hidden
  checks: open and re-save the seeded sessions byte-identically in `InputData`).
* A session made under a schema-4 version keeps resolving through its stamped version (Stage A §6 step 4 stamps the suite version, Stage B §5 the unit attributes, Stage D §5.2 the template version), so its pages are always as designed then, whatever
  later versions do to the page.
* `@` keys in a result whose resolved test has no such page (a page deleted in a later version that
  somehow resolves, or a file edited by hand): shown read-only under the test as "Recorded data not
  in this version's pages" with the raw key and value; never dropped, never an error.
* An older **app build** receiving a schema-4 version over sync can't read it (§8.3); the minimum
  app version is raised so that does not happen silently.

### 6.2a Test kinds, Not performed and `when`

* An informational test (Stage B §4) may own or read a page: Recorded when it has a value.
* A test that is Not performed (marked, or E311) hides its owned pages and stores no keys for them; a shared page still shows in its other readers.
* A test left out by `when` (Stage B §5) shows no pages. If every reader of a shared page is left out, the page isn't shown.

### 6.3 Demonstration data

For each page the demonstration data fills: a reading column from `demo` (by row), else from
`defaults`, else `round(10 × (1 + 0.05 × row) , 1)` with the row position starting at 1 (a plain
deterministic series, no randomness, so tests are repeatable); a page cell from `demo`, else 10. A
fixed table gets all its rows; an open table gets its `start` rows.

## 7. Reports, import and export, diff, validation

### 7.1 Reports (BlockCatalogue)

* **`readings` block** (Stage D §3.1): a new property **`showPages`** (default `true`) that prints
  each input page owned by or read by a test of the block's sections, under that test, as one PDF
  table per page table: the row label (fixed tables), then every column with its unit in the header,
  calculated columns at their `decimals`, used rows only; page cells as a two-column label/value list. A
  shared page is printed once, under the first test (suite order) that reads it. Table headers repeat
  across PDF pages. `ReportContextBuilder.cs:380-433` builds the readings model (it gains a `Pages`
  list per test), `TableBlocks.cs:35-84` draws it; a template without the property gets the default,
  and a session without pages prints exactly what it printed. Template schema stays 1 (an optional
  property with a default), so no template version changes and `BlockCatalogue.Entries.cs:88` gains
  the one property row.
* `ReportRenderer.cs:306-309` (the readings text "12.1, 12.3, 12.2 (mean 12.2)") is unchanged for
  multi-reading inputs.
* **`summaryTable` block**: unchanged. One row per test, as today; a page-reading test shows its
  result, limits and status like any other. A test with a page and no inputs has no readings text
  in the Result cell. A test pins this.
* A page shows only in `showPages` = true; Stage D's token and `when` variables are unchanged.

### 7.2 Import and export

* A suite export (`ExportEnvelope.cs:61`, `:116`) carries `pages` inside the definition: no new
  envelope field. The writer always writes the current schema, so every file written by this build says `schemaVersion` 4, with or without pages; the reader accepts 1–4.
* Import creates drafts (Stage D §7.3). A release bundle's content hashes (`ReleaseBundle.cs:241`)
  cover the stored suite text as before, so a schema-4 suite matches itself after a round trip.
* A schema-4 file offered to an older build is refused by that build's reader with its existing
  message (`SuiteJson.cs:282`).

### 7.3 Diff

`SuiteDiff.cs:107`, `:333-351` gain a `pages` section. Pages, tables, columns and cells carry ids,
so they are matched **by id** (an id is a stable identity, like a test id); added, removed and
changed are reported with the changed property. Things without ids are compared **by position**, as
Stage C §1 compares walkthrough steps: the fixed row `labels`, `defaults` and `demo` arrays, and a
column's place in the table ("moved 2 → 4"). `Summary()` adds "pages N" and the per-property
phrases ("page kvpRun: column err formula changed; row 3 label changed").

### 7.4 Validation at publish

| Code | Kind | Meaning |
|---|---|---|
| S414 | error | reserved `data` |
| S415 | error | page structure |
| S416 | error | owning test missing or a checklist |
| S417 | error | no inputs and no page read |
| F218–F222 | error | formulas that read a page (also in every calculated column and cell) |
| F209 | error | a cycle through calculated columns, cells and tests |
| W509–W511 | warning | unused page, unused column or page cell, shared page with one reader |

The publish codes table of Stage C §5 (S410–S412) is unchanged; these codes are added to the same
list and the same Problems strip. `SuiteValidator.cs:19`, `:48` calls the page checks after the test checks; a
draft with problems always saves (Stage B §10). Publish is blocked by errors only.

## 8. Access, audit, sync

### 8.1 Access and audit

* Writing a suite (pages included) needs `ClientAccess.EnsureAdministrator`; entering readings on
  pages needs what entering readings needs (physicists, administrators); clients see only the
  report. View Suite shows pages read-only to physicists.
* Audit: unchanged entities. The publish entry's diff summary (`SuiteDiff.Summary()`) includes the
  pages section. Reading entry is not audited separately, as today.

### 8.2 Schema

No table is added, no column is added. Pages live in `TestSuiteVersions.Definition` (TEXT) and
readings in `TestResults.InputData` (TEXT). `TestSuiteVersions.SchemaVersion` accepts 4.

### 8.3 Sync contract

`Olympus.Sync.Contracts.SyncSchema` (`SyncSchema.cs:116-283`) lists tables and columns and needs **no
additive column** for this feature. The contract that matters:

* `SyncOptions.MinimumAppVersion` is raised to the first version that can read schema 4, in the
  same change that first lets the app *write* schema 4. The writer always writes the current
  schema, so step P1 raises it (§11, question 8).
* A sync schema test asserts that `TestResults` still lists `InputData` and `TestSuiteVersions` still
  lists `Definition` and `SchemaVersion`, and that no column named `Pages*` exists (nothing was added by
  mistake).
* Conflict handling is per `TestResults` row as today; copies of a shared page in several rows
  (§6.1) are written together and read by the earliest-row rule.

## 9. Tests each step must have

Every step: 0 errors, 0 warnings, the whole suite green (CLAUDE.md §0a).

| Area | Tests |
|---|---|
| Model and JSON | round trip of the §2 example; old schema 1, 2, 3 text reads unchanged and hashes unchanged; unknown property under `pages` is an error; every limit (counts, ranges, ids); S414–S416 raised and not raised; example and all seeded definitions validate against the JSON Schema file; `SchemaTwoTests`, `SchemaThreeTests` and `SuiteJsonPropertyTests` updated (§1.1): current is 4, "newer" is 5 |
| Reader/writer | schema above 4 refused; a published schema-3 row isn't rewritten by a read; an unchanged draft made from an old version writes schema 4 |
| Formulas | each form of §3.1 evaluates; list functions over a column; `{row.…}` properties; each of F218–F222, E314–E318, S417, W509–W511 raised and not raised; cycle through two columns = F209; `data` input id in a suite without pages still works |
| `PageEvaluator` | calculated column per used row; open table with a gap; fixed and open row counts; incomplete row = E315; no rows = E316; calc error propagates as E317; full-precision downstream, rounded display; 100 × 20 page within a time budget |
| `PageClipboard` | tabs and newlines; `\r\n`; trailing newline; comma decimals; `1,234.5` and `1.234,5`; units and `%` suffix; header row dropped; invalid cells counted; skips calculated columns; overflow dropped with count; empty cells don't clear |
| View models | Tab/Enter order including skipping calculated cells; new row appears and caps at `maxRows`; one paste = one recompute; shared page edited from two cards; Fill From Previous and Start from last copy by key; Ctrl+Z undoes a paste |
| Storage | key format; legacy `ReadingKeys.TryParse` ignores `@`; CSV export and history with a page session; shared page copies identical and earliest wins; seeded old sessions re-save byte-identically |
| Reports | `readings` block with `showPages` true/false; shared page printed once; header repeat across PDF pages (text extraction); Standard template golden test unchanged for a session without pages; summaryTable unchanged |
| Export/import/diff | export and import round trip equal hash; bundle matches content hash; diff by id and by position (row labels, defaults); older-build refusal message |
| Designer | add, move, remove, rename column; formula problems show in the strip; live preview equals the dialog's view model for the same data; F221 for a second test reading an owned page |
| Sync | `SyncSchemaTests` per §8.3; `MinimumAppVersion` not below the version of step P1 |
| `PageOpeningTests` | no new sidebar page, so unchanged; the Test Suites page still opens with a schema-4 draft |

## 10. Steps

Each step is its own branch and a mergeable unit; the board OKs before the next. Counts are
approximate new unit tests.

| Step | Delivers | Spec |
|---|---|---|
| **P1. Format** | Schema 4, `SuitePage` model classes, reader/writer, JSON Schema rows, validator structure checks S414–S416, `SuiteDiff` pages section, export and import, `MinimumAppVersion`, `SchemaTwoTests` updated. No UI. (~45) | §1, §2, §7.2–§7.4, §8 |
| **P2. Formulas** | `data` and `row` variables, `PageEvaluator`, dependency graph nodes, F218–F222, E314–E318, S417, W509–W511, typesetting and completion, `PageClipboard`. No UI. (~60) | §3, §5.3, §7.4 |
| **P3. Entry** | `InputPageEntryView`, view models, keyboard, paste, rows while testing, live calculation, storage keys, Fill From Previous, demo data, old-session display, View Suite read-only. (~45) | §5, §6 |
| **P4. Designer** | Pages editor in the test designer (per the chosen mock-up), live preview, Problems strip, "used by", defaults and demo paste. (~35) | §4 |
| **P5. Reports and docs** | `readings` `showPages`, `ReportContextBuilder` and `TableBlocks`, glossary, `architecture.md` decision rows, `CODEBASE.md`, user guide. (~20) | §7.1, "Glossary additions" |

## 11. Open questions for the board

Each has a recommended default; it is built unless the board says otherwise.

| # | Question | Recommendation |
|---|---|---|
| 1 | Where does a shared page's data live: copies in every reading test's result (§6.1), or one row in a new table? | Copies in every result: no table, each result readable alone. |
| 2 | Should a table show column statistics in a footer row (mean, SD of each column) on screen and in the report? B9 asks only for row statistics in formulas. | Not in this version; a calculated cell `mean({data.…})` does it today. |
| 3 | Row limit for open tables: 50 (as `"n"` readings) or higher? | `maxRows` default 50, up to 100. |
| 4 | Do fixed-row `defaults` count as entered data (stored, editable), as written here, or as design constants? | Entered data, so a physicist can correct a set value. |
| 5 | May override layers (make or model) patch pages, e.g. different techniques for one make? | Not in this version; a layer may add or remove a test that reads a base page. Revisit with the first real request. |
| 6 | Text and choice columns (e.g. "filter: Al / Cu")? | No: numbers only, per B9. A free note column is a later addition. |
| 7 | Rename of a page, table or column id after publish: `previousIds`, as tests have (Stage B §6)? | No: ids are locked once published (§4), because page values are keyed by the id and a rename would detach history and Fill From Previous. |
| 8 | When does the writer start writing schema 4? | Always (the writer writes the current schema); `MinimumAppVersion` is raised in P1, accepting that a practice must update every installed app before syncing. |
| 9 | A table diff: by id (as here) or purely by position (Stage C's rule for steps)? | By id where ids exist, by position for labels, defaults and samples. |
| 10 | Meter file import into a page (the existing import fills the first empty reading of an input)? | Not in this version. |

## Agreement with Stages B, C, D

| Sentence (stage, section) | Here |
|---|---|
| B §3: keys `<id>#n`, 1-based; `<id>:target` | **Kept.** Page keys are a separate family (`@…#n`) that can't collide. |
| B §3: `"n"` = the highest filled index; an empty reading below it is E301 | **Kept** for inputs. For open tables the same count rule applies to rows; an empty reading in a used row is the new E315, not E301. |
| B §3: dialog readings are numeric reading fields; "Fill From Previous" and Start from last key on (test id, input id, index) | **Kept, extended**: pages use (test id, page id, table id, column id, row index). |
| B §3: the report prints readings comma-separated with the mean | **Kept** for inputs; pages print as tables (`showPages`). |
| B §3: a fixed-count input gets that many demo readings | **Kept**; pages get §6.3's rule. |
| B §7: schema 2 property table; unknown properties are errors | **Kept**: same table form, same strictness, for schema 4. |
| B §2.2: `n` is the reading count of the first multi-reading input | **Kept for inputs; not extended**: with pages `n` is spelled out (§3.1). |
| B §2.3: E308–E310 make a test Incomplete | **Kept**; E314–E318 do the same. |
| B §10: no new column; `SyncSchema` lists additive columns | **Kept**: this feature adds none (§8.2, §8.3). |
| B §8.5: the testing dialog's cards are shared views | **Kept**: `InputPageEntryView` is shared the same way. |
| C §1: reader accepts 1–3, writes 3 | **Changed**: accepts 1–4, writes 4. |
| C §1: published rows are never rewritten; upgrade in memory; hash over stored text | **Kept** (§2). |
| C §1: an override patch replaces `walkthrough.steps` whole | **Kept**; layers don't patch pages (§11, question 5). |
| C §1: diff by position | **Kept for things without ids**; ids where they exist (§7.3). |
| C §4: shared entry view for the dialog, designer preview and View Suite | **Kept** (§5.1). |
| C §5: S410–S412 | **Kept**; this spec adds S414–S417, F218–F222, W509–W511. |
| C §6: `ExportEnvelope`; ZIP over 20 MB | **Kept**: pages ride in the definition; no new field. |
| D §2.1: additive columns listed in SyncSchema | **Kept**: none needed. |
| D §3.1: `readings` and `summaryTable` blocks | **Changed**: `readings` gains `showPages`; `summaryTable` unchanged. |
| D §5.2: sessions stamp the template version; retests reuse | **Kept**; the same stamping rule is why old sessions keep their pages. |
| D §7.3: import creates drafts; bundle matches content hashes | **Kept**. |

## Glossary additions

| Term | Definition | Avoid |
|---|---|---|
| Input page | A designable arrangement of tables and page cells in a suite definition, owned by one test or shared, that tests read in formulas. Code `SuitePage`; `schemaVersion` 4; on screen "Input page". | data sheet, worksheet, spreadsheet, form |
| Page table | One table of an input page: columns and rows. Code `PageTable`. | sheet |
| Page column | A column of a page table: reading or calculated. Code `PageColumn`. | field |
| Page cell | A cell of an input page outside any table (a free cell); reading or calculated. Code `PageCell`. | single value |
| Calculated column / calculated cell | A page column or cell whose value is a formula over its row or the page; never typed in, never stored. | formula column, computed column |
| Used row | A table row in which at least one reading cell has a value. | filled row, active row |
| Row statistic | Mean, SD, CV, min, max, count (also sum, median; `.average` = `.mean`) over one table row's values; read as `{data.…r<n>.<stat>}` or `{row.<stat>}`. | row summary, row total |
| Table cell | One reading or calculated cell of a page table, addressed by column and row position. | | |
| Owning test | The suite test whose entry card an input page belongs to (`pages[].test`). Not "owner" (glossary Known drift). | | |
| Page variable | A formula variable of the `data` family (`{data.<page>.…}`). | page reference |
| Shared page | An input page with no owning test, read by several tests; one set of values per session. | common page, global page |
| Page key | A flat key `@<page>.<…>` in `TestResult.Inputs`. Code `PageKeys`. | |

"Overloaded words": the **page** entry gains input page (sidebar page · PDF page · input page); **input** (a test input) gains "never a page cell or page column"; **reading index** (the position in a multi-reading input, `<id>#n`) gains "a page key's `#n` is a row position".
"Known drift": none added.
