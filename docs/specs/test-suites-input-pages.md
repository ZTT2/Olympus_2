# Test suites — Input pages design spec: tables and cells for several measurements at once

Date: 2026-11-10 · Status: **Draft 2, board answers incorporated** · Follows Stages B, C and D (`docs/specs/test-suites-stage-b.md`, `-stage-c.md`, `-stage-d.md`)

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

## Board decisions already taken

| # | Question | Decision |
|---|---|---|
| B9 | Can a test collect many measurements at once? | Yes: a designable **input page** with tables and page cells, owned by one suite test or shared by several; paste from Excel; rows added while testing; calculated columns; row statistics usable in formulas. Built on Stage B §3, schema 3 → 4 additive. |
| P-Q1 | Where does a shared page's data live? | Copied into the result of each test that reads it (§6.1). |
| P-Q2 | Column statistics footer row? | No. A calculated page cell such as `mean({data.…})` does it. |
| P-Q3 | Row limit of open tables | `maxRows` defaults to 50; the designer may raise it to 100. |
| P-Q4 | Fixed-row defaults | Entered data: editable while testing and stored (§1). |
| P-Q5 | Can override layers patch input pages? | **Yes**: a layer (make, or make + model) may patch rows, columns and set values (§2.1). *Changed from the draft's recommendation.* |
| P-Q6 | Column kinds | **Changed:** besides numbers, a table may have **choice** columns (a cell picks from a fixed list) and **text** columns; neither can be used in a formula (§1, §3.6). |
| P-Q7 | Renaming after publish | Labels may change; ids are locked once published (§4). |
| P-Q8 | When does the writer write schema 4? | Always, from the first release of this feature, with the plain consequence for `MinimumAppVersion` in §8.3. |
| P-Q9 | Diff | By id where ids exist, by position otherwise (§7.3). |
| P-Q10 | Meter-file import | **Changed:** a meter file can fill a table; mapping and rules in §5.6. |
| P-Q11 | Layout (mock-up C, version 1) | Input pages have their own **Input Pages card** on the suite home; a shared page is edited from that card only; an owned page is edited from its test (§4). |

## 1. The model

An **input page** (`SuitePage`) holds up to 10 **tables** and 50 **page cells**, at least one of either.

| Concept | What it is | Limits |
|---|---|---|
| **Input page** | Named group of tables and page cells, with an id (`^[A-Za-z][A-Za-z0-9_]*$`, the rule of test and input ids), a name and, optionally, an owning test. | 0–10 tables and 0–50 page cells per page (at least one of either, S415); 0–20 input pages per suite |
| **Owning test** | `test` = the id of one suite test: the page belongs to that test's entry card and exists only with it. `test` absent: the page is **shared** and any test may read it. | A checklist test can't own a page |
| **Table** | Named arrangement of columns and rows. Id unique within the page. | 1–20 columns, at least one reading column (S415) |
| **Page column** | Id (unique within the table), label and **kind**: `reading` (a number the physicist enters), `calculated` (a formula over the same row, §3), `choice` (the physicist picks one of the column's `items`) or `text` (up to 200 characters, one line). Reading and calculated columns have a unit. | |
| **Rows** | `fixed`: the designer lists the rows (a label each, 1–100); the physicist can't add or remove them. `open`: rows are added while testing, up to `maxRows` (1–100, default 50), starting with `start` empty rows (1–20, default 3). | |
| **Page cell** | A single value outside any table: kind `reading` or `calculated`. Id unique within the page and different from every table id. | |
| **Row statistic** | Mean, SD, CV, min, max or count over the values of one table row (§3.3). Computed, not stored. | |

Rules:

* A **used row** is a row in which the physicist has entered or changed at least one **reading**
  cell. A choice or text cell never makes a row used. A prefilled default (below) is shown but does
  not make a row used by itself; when a row becomes used, all its default cells are stored with it.
  Everything a formula reads about "the rows" means the used rows, in order.
* A used row with an empty reading cell is **incomplete** (E315): a cell that needs a value is never
  silently skipped. A table with no used row gives E316 where a formula needs rows.
* Reading cells are numbers. **Choice** and **text** columns hold text; they are for recording
  conditions (filter, phantom, grid, comment), appear in the entry and the report, and are **not
  usable in a formula** (F223, §3.6). A value in a choice or text cell of a row that is not used is
  stored as entered and has no effect.
* A column may carry **defaults** (fixed tables only): the values the designer wants prefilled, e.g.
  the set kVp per row, or "None" in a filter column. They are entered data once their row is used:
  stored and editable while testing (P-Q4), not constants.
* **Shared page** = one set of values per session, however many tests read it. Each test that reads
  it shows it in its card (read-only there, §4); all views show the same values (§5.5).
* A test reads a page only through formula variables (§3). There is no separate binding list: the
  dependency graph (Stage A §4.8) already knows what each formula reads, and the validator (§7.4)
  derives which tests use which page.
* Override layers patch pages (§2.1). A test left out by a layer or by `when` (Stage B §5) leaves its
  owned pages out with it.

### 1.1 Where it changes in the code

| Concern | Today | Change |
|---|---|---|
| Definition | `SuiteDefinition.cs:17` `CurrentSchemaVersion = 3`; `SuiteDefinition` holds `Tests`, `Constants`, `Overrides`; `SuiteInput` at `:102` | `CurrentSchemaVersion = 4`; `SuiteDefinition.Pages` (`List<SuitePage>`); new classes `SuitePage`, `PageTable`, `PageColumn`, `PageRows`, `PageCell`, `PageImport` in `Models/Testing/Suites/SuitePages.cs`. Tests that assert 3, or use 4 as their "newer than this build" sample, are updated in step P1: `SchemaTwoTests.cs:51` and `:70-73`, `SchemaThreeTests.cs:142-149`, `SuiteJsonPropertyTests.cs:121-123` (the newer sample moves to 5). |
| Keys | `ReadingKeys.cs:11-73` (`<id>#n`, `<id>:target`) | New static class `PageKeys` next to it (§6.1). `ReadingKeys.TryParse` (`:29-46`) today rejects only keys containing `:`, so it would accept `@p.cell` (index 1) and `@p.t.c#3` as inputs. Step P1 adds a check that returns false for a key starting `@`, with a test. `TestResult.InputsFromJson` (`TestSession.cs:146`) keeps every key unchanged, so page keys round-trip. |
| Scope | `FormulaScope.cs:122` `Inputs`, `Constants`, `Unit` | `FormulaScope.Pages` (§3.4). |
| Layers (P1) | `patchPage` resolves: keyed table, column and cell merge, add, remove, reorder; whole-array replace of `labels`, `defaults`, `items`; `MergePages` on arrays of base objects; identity patch refused (S420); S418, S419, S421; a patch that leaves a formula reading a removed column is F218 in that scope; length mismatch after a `labels` patch is S415 in scope; make then model layer order; a layer's `remove` of an owning test leaves S416 quiet and S418 on a patch of its page; left-out test drops its owned page; a session stamped with a layer resolves the same pages later |
| Layers in the designer (P5) | `DerivePage` property `Resolve(base + Derive) == edited`; Revert To Base; identity fields read-only in a layer |
| Meter import | `Services/MeterImport.cs` (`Parse`: name/value/unit lines; `Apply` to results) | `ParseTable` and `ApplyToTable` beside them (§5.6). |

## 2. Definition format: schema version 4

All new properties are optional. A version-1, 2 or 3 definition needs no change and means exactly
what it meant. `pages` is a new top-level array, a sibling of `tests`, `constants` and `overrides`.

| Path | Type | Default / range |
|---|---|---|
| `pages` | array of page | `[]` (absent = none) |
| `pages[].id` | string | required; id rule; unique among pages |
| `pages[].name` | string | required; shown as the page's heading |
| `pages[].test` | string | absent = shared; else the id of a non-checklist test of this suite |
| `pages[].tables` | array of table | `[]` |
| `pages[].tables[].id` | string | required; id rule; unique within the page and among its page cell ids |
| `…tables[].label` | string | absent = the id |
| `…tables[].rows` | object | required |
| `…rows.mode` | `"fixed"` \| `"open"` | required |
| `…rows.labels` | string[] | `fixed` only: 1–100 entries; the row labels, in order |
| `…rows.start` | integer | `open` only: 1–20; default 3 |
| `…rows.maxRows` | integer | `open` only: 1–100; default 50 |
| `…tables[].rowLabel` | string | heading of the label column of a fixed table; absent = "Row" |
| `…tables[].statColumns` | string[] | ids of the **reading** columns the row statistics (§3.3) cover; absent = every reading column |
| `…tables[].import` | object | meter-file mapping (§5.6); absent = match headers by column label or id |
| `…import.columns` | object | column id → string[] of file header names accepted for it; ids of reading, choice or text columns; a header name appears under one column only |
| `…import.rowHeader` | string | fixed tables: the file header whose cells are the row labels; absent = the first file column when its header equals the table's `rowLabel` (ignoring case), else rows by position |
| `…import.skipRows` | integer | 0–20; lines before the header line; default 0 |
| `…import.decimal` | `"auto"` \| `"comma"` \| `"point"` | `"auto"` |
| `…tables[].columns` | array of column | required; 1–20 |
| `…columns[].id` | string | required; id rule; unique within the table; not `rows`, not `r<number>`, not a row statistic name (§3.3) |
| `…columns[].label` | string | absent = the id |
| `…columns[].unit` | string | `reading` and `calculated` only; absent = none |
| `…columns[].kind` | `"reading"` \| `"calculated"` \| `"choice"` \| `"text"` | `"reading"` |
| `…columns[].formula` | string | `calculated` only, required there (§3.2) |
| `…columns[].decimals` | integer | `calculated` only: 0–6, default 2; the displayed rounding |
| `…columns[].symbol` | string (Typst math) | `reading` and `calculated` only; absent = the id |
| `…columns[].items` | string[] | `choice` only, required there: 1–50 items, each 1–60 characters, no two equal ignoring case |
| `…columns[].defaults` | array | `fixed` tables only; one entry per row, `null` = no default; numbers for `reading`, strings for `choice` (each one of `items`) and `text`; not on `calculated` |
| `…columns[].demo` | array | demonstration values by row (§6.3): numbers for `reading`, strings for `choice` (one of `items`) and `text`; in a `fixed` table length = rows; in an `open` table at most `maxRows`, used from row 1 |
| `pages[].cells` | array of cell | `[]`; 0–50 |
| `…cells[].id` | string | required; id rule; unique within the page and among its table ids |
| `…cells[].label` | string | absent = the id |
| `…cells[].unit` | string | absent = none |
| `…cells[].kind` | `"reading"` \| `"calculated"` | `"reading"` |
| `…cells[].formula` | string | `calculated` only, required there |
| `…cells[].decimals` | integer | `calculated` only: 0–6, default 2 |
| `…cells[].symbol` | string (Typst math) | absent = the id |
| `…cells[].demo` | number | `reading` only |

A schema-4 example that validates against the table above (`…` stands for the path above it; test
properties not shown are as Stage B §7):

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
          "import": {
            "columns": { "kv1": ["Meas 1"], "kv2": ["Meas 2"], "kv3": ["Meas 3"] },
            "rowHeader": "Technique", "skipRows": 0, "decimal": "auto"
          },
          "columns": [
            { "id": "set", "label": "Set", "unit": "kV", "kind": "reading", "defaults": [60, 80, 100, 120] },
            { "id": "kv1", "label": "Exposure 1", "unit": "kV", "kind": "reading" },
            { "id": "kv2", "label": "Exposure 2", "unit": "kV", "kind": "reading" },
            { "id": "kv3", "label": "Exposure 3", "unit": "kV", "kind": "reading" },
            { "id": "filter", "label": "Filter", "kind": "choice", "items": ["None", "Al 1 mm", "Cu 0.1 mm"],
              "defaults": ["None", "None", "None", "None"] },
            { "id": "note", "label": "Note", "kind": "text" },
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
  ],
  "overrides": [
    {
      "make": "Acme",
      "ops": [
        { "op": "patchPage", "id": "kvpRun",
          "set": { "tables": { "exposures": {
            "rows": { "labels": ["70 kVp", "90 kVp", "110 kVp"] },
            "columns": { "set": { "defaults": [70, 90, 110] }, "filter": { "defaults": ["None", "None", "None"] } }
          } } } }
      ]
    }
  ]
}
```

`abs` takes one number, not a list (`FormulaFunctions.cs:15`, `FormulaEvaluator.cs:573`), so the
per-row absolute error is a calculated column, `abserr`, and the test takes the worst of it with
`max`. That checks each row's |error| against 5 %, which a signed `max`/`min` pair would not.

A test whose only data is a page has `"inputs": []`. Today's reader refuses an empty `inputs`
("At least one input is required", `SuiteJson.cs:582`); schema 4 accepts `[]` when the definition
has `pages`, and the validator then raises **S417** for a test with no inputs whose formula, limits
and `when` read no page variable. Older definitions have no `pages`, so their behaviour is unchanged.

**Reader and writer.** `SuiteJson` reads schema 1, 2, 3 and 4 and writes 4 (`SuiteJson.cs:49`; `:282`
refuses a file whose schema is above the current one, so an older build refuses a schema-4 file with
its existing message, which is intended). Unknown properties remain errors (`SuiteJson.cs:395`,
`Known(…)`): `pages` and its children, and the op `patchPage`, are added to the reader's `Known(…)` lists (definition level `:507`, the layer reader) and written by the writer (`:178-184`).

**Published rows are never rewritten.** As in Stage C §1: a published version with schema 1–3 keeps
its stored text and its content hash; the upgrade to the schema-4 object model happens in memory
(`Pages` is an empty list). A schema-4 version hashes its stored text like any other (Stage A §5). A
new draft made from an old version is written as schema 4 (identical apart from `schemaVersion`).

**JSON Schema file.** `docs/specs/olympus-suite.schema.json` gains the rows above: a `pages` array
under the root; `$defs` `page`, `pageTable`, `pageColumn`, `pageRows`, `pageImport`, `pageCell`; the
op `patchPage` in the layer ops; `schemaVersion` accepts 1–4; `additionalProperties: false` on each
new object. `SuiteJsonPropertyTests` (`:9`) checks the schema file against the reader's property lists and is extended for the rows above; a new test validates the example in this section and every seeded definition against the file.

### 2.1 Override layers patch pages

Board decision P-Q5. A layer (make, or make + model; Stage A §3) gets one new op:

| Op | Shape | Effect |
|---|---|---|
| `patchPage` | `{ "op": "patchPage", "id": "<pageId>", "set": { … } }` | Field-level change of a base page, below |

**Granularity: by id, down to the column.** The patch is a JSON Merge Patch (RFC 7396) over the page
with Stage A's keyed-by-id rule extended one level at a time:

* `tables`, a table's `columns`, and `cells` are **objects keyed by id** in a patch, as `inputs` is
  for a test patch (Stage A §3.1): an entry merges into the existing table, column or cell; a new
  id adds it (then a column or cell needs the fields its kind requires in §2, and a table `rows` and
  `columns`: S421); `null` removes it. Optional `tableOrder`, `columnOrder` (per table) and `cellOrder`
  arrays reorder, as `inputOrder` does.
* A **scalar** replaces that property (`label`, `unit`, `formula`, `decimals`, `rows.mode`
  excepted, below); objects merge recursively (`rows: { "maxRows": 80 }` keeps `labels`).
* An **array without ids** is replaced whole, as Stage A does for `equipment` and `walkthrough.steps`:
  `rows.labels`, `defaults`, `demo`, `items`, `statColumns`, `import.columns[…]` lists.
* `id` of a page, table, column or cell, a page's `test`, a column's `kind` and a table's
  `rows.mode` **can't be patched** (S420): they are identity. To change a kind, remove the column and
  add a new one under a new id.

**Why this granularity.** Every layer exists to say "this make uses different techniques": change
the row labels and the set values, add or drop an exposure column. Keyed ids make that a few lines,
and a later base edit to an untouched column still reaches the layer's units. Replacing the whole
page per layer (as steps are) would copy every column into every layer and freeze them against base
fixes; replacing whole tables is the same, one level down. Arrays with no ids (labels, defaults) are
whole-replaced because there is nothing to key on, which is also Stage A's rule. Row labels and the
per-row arrays are parallel, so a patch that changes `rows.labels` must change the affected
`defaults` and `demo` in the same patch; the resolved page is validated as a whole (S415 for a length
mismatch), as Stage A validates every scope as a whole suite.

**Resolution.** `SuiteResolver.ResolveLayers` applies the make layer's ops, then the model layer's,
as for tests. `patchPage` goes through `MergePages(pagesJson, id, set)` modelled on `MergeInputs`
(`SuiteResolver.cs:270-328`): base `tables`, `columns` and `cells` are arrays of objects with ids while a patch keys them by id, so `MergePages` is its own function and special-cases them (the generic `Merge` would replace an array by the patch's object); it finds each item by id and calls `Merge` only for the item's own scalar and object properties. It finds the page by id (case-insensitive), `Merge` object by object,
for each keyed child find, merge, remove or append, then re-order. `ResolvedSuite` gains `Pages`
(the resolved list). A test left out leaves its owned pages out (`ApplyConditions`, `:52`; `Resolve` is `:35`).

**Validation** (draft save, and publish; scope-prefixed as in Stage A §3.2):

| Code | Kind | When |
|---|---|---|
| S418 | error | `patchPage` names a page, table or column that doesn't exist in the scope resolved so far |
| S419 | error | two `patchPage` ops for one page in one layer |
| S420 | error | the patch changes an identity (`id`, `test`, a column `kind`, `rows.mode`) or names a property the kind doesn't have |
| S421 | error | the patch adds a table, column or page cell that is incomplete (a table without `rows` or `columns`, a calculated column without a formula, a choice column without `items`) |

A layer's `remove` of an owning test leaves its owned pages out of that scope: S416 doesn't fire (the page isn't resolved there), and a `patchPage` on such a page in that scope is S418.

A resolved page that is invalid in its scope reports the page codes (S415, S422, F218–F223, F209)
prefixed with the scope. A patch that makes a formula read a removed column is F218 in that scope.
Warning W512 (§7.4) applies per scope too.

**Stored values and ids.** A session stamps the layer keys (Stage A §6 step 4) and resolves through
them forever, so the keys a session stores always name ids of the page as that scope resolved it.
Ids can't be patched, so a layer never renames data; a column the layer removes simply doesn't exist
for that make. Values stored under a key the resolved page lacks (a retest on a unit of another
make, a hand-edited file) are shown read-only as in §6.2 and not copied by Fill From Previous.

**Diff.** `SuiteDiff` reports a layer's `patchPage` per page and per keyed child (§7.3). **Editor:** §4.5.

## 3. Formulas

Page data is read through formula variables of a new family, `data`, and the existing list
functions and properties. No new function is needed: that is the point of the design.

### 3.1 Naming

| What | Formula variable | Value |
|---|---|---|
| A page cell | `{data.<page>.<cell>}` | a number |
| One cell of a table | `{data.<page>.<table>.<column>.<n>}` | a number; `n` is the 1-based row position (as `{x.3}`) |
| The row count | `{data.<page>.<table>.rows}` | a number: the highest row position of a **used** row |
| A whole column | `{data.<page>.<table>.<column>}` | a **list** of the column's values in the used rows |
| One row | `{data.<page>.<table>.r<n>}` | a list of the row's values over the table's `statColumns` |
| A row statistic | `{data.<page>.<table>.r<n>.<stat>}` | a number (§3.3) |

Only reading and calculated columns can be named this way; a choice or text column is F223 (§3.6).

* The root `data` is reserved: an input or constant with id `data` is S414 in a schema-4 suite that
  has pages. A suite without `pages` reads `{data}` exactly as before.
* A column list feeds the existing list functions: `mean({data.kvpRun.exposures.kv1})`,
  `sd(…)`, `max(…)`, `min(…)`, `count(…)`, `median(…)`, `cov(…)`, `percenterror(list, list)`,
  `linearity(list, list)` (Stage B §2.2). The list holds values of used rows only; a calculated
  column holds a value for every used row.
* An index in `{…<column>.<n>}` is the row **position**, not the place among used rows. In a fixed
  table the validator checks it against the row count (F219). At evaluation a position whose row is
  not used is **E318**, and a used row with an empty reading cell is E315, so a gap in an open table
  (§5.4) is never skipped by an index.
* `{data.<page>.<table>.rows}` is the highest row position of a used row (gaps count);
  `count({data.<page>.<table>.<column>})` is the number of used rows. They differ exactly when there
  is a gap.
* Inside a sum or product the bound index is a row position:
  `sum_(i=1)^({data.p.t.rows}) {data.p.t.col.i}`. With a gap this is E318, by design; list functions
  (`mean`, `sd`, `count`) ignore gaps and are the idiom for tables that can have them. (Stage B's
  "`n` = reading count of the first multi-reading input" is unchanged and does not apply to pages:
  `n` must be spelled out.)

### 3.2 Calculated columns and cells

A calculated column's formula is evaluated once per used row; a calculated cell's once. Allowed
variables (any other family is F222; a choice or text column by any route is F223):

* `{<column>}`: the value in this row of another **reading or calculated** column of the same table.
* `{row.mean}`, `{row.sd}`, `{row.cov}`, `{row.min}`, `{row.max}`, `{row.count}`, `{row.sum}`,
  `{row.median}`, `{row.average}` (= mean): the statistics of this row (§3.3); `{row.n}`: this row's
  1-based position. `row.` is valid only in a calculated column (F220).
* `{data.…}` of any reading or calculated column, page cell or row of this or another input page (a choice or text column is F223, not F222).
* `{const.…}`, `{unit.…}` (unit attributes, Stage B §5).
* Not allowed: `{<inputId>}`, `{test.<id>.result}`, `{result}`. An input page is data collection; it does
  not depend on a test's result (F222). A test reading a page is the only direction.

**Cycles.** The dependency graph gains one node per calculated column and calculated cell. A column
that reads another column of its own table by `{col}` depends on that column; one that reads
`{data.p.t.col}` depends on the whole column. A cycle, including a column reading its own list, is
**F209** (Stage A §4.8) with the path listed in page order, naming "page.table.column".

**Rounding.** A calculated value is computed at full precision and is what downstream formulas use.
`decimals` only rounds what the page displays and what the report prints. A test's own result keeps
Stage A's rule (compare at `decimals`, store at `decimals + 2`). Calculated page values are not
stored at all (§6).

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
`sum`, `median`, `n`, `row`, and any `r` followed by digits.

### 3.4 Engine changes

| Where | Change |
|---|---|
| `VariableKind` (FormulaAst) | `Data` and `Row` |
| `FormulaScope.cs:122` | `Pages`: page id → `PageSlots` (page cells, each table's rows × columns with reading values text-parsed, calculated values filled by `PageEvaluator`, the `statColumns`); `FormulaScope.Row` set while one calculated-column row is evaluated. Choice and text columns are not in `PageSlots`. |
| `FormulaValidator.cs:134` (`ListFunctions`) | unchanged: a `data` list variable is a list value like `{x}` of a multi-reading input |
| `FormulaValidator.cs:585` (`ValidateTests`) | takes the resolved `pages`; checks names (F218–F223); the owned-page rule (F221) |
| `FormulaEvaluator.cs:515` | evaluates `Data` and `Row` variables (E314–E318) |
| `SuiteDependencyGraph` | nodes for calculated columns and cells; test → page edges; cycle = F209 |
| `PageEvaluator` (new, `Models/Testing/Suites/Formulas/`) | evaluates all calculated columns and cells of a page in dependency order, once per change, giving each cell a value or a `FormulaError`; used by the dialog (live) and by `SuiteTestEvaluator` |
| `FormulaEditorModel` / `ValidationContext` | completion and highlighting know pages, tables, reading and calculated columns, page cells and row properties (not choice or text columns) |
| `FormulaTypesetter` | a `data` variable prints its column or page cell **symbol** (else the id, upright); `{row.mean}` prints as an overline; `{data.p.t.col.3}` as the symbol with subscript 3 |

### 3.5 Error codes

Checked against the four stage specs and the code (`F` to F217, `E` to E313, `S` to S413, `W` to W508,
`R` 600–607, `I` 506 are taken); the numbers below are the next unused ones in each series.

| Code | When | Message (example) |
|---|---|---|
| F218 | validate | `Unknown page item {data.kvpRun.exposure.kv1} — did you mean exposures?` (also an unknown row property) |
| F219 | validate | `{data.kvpRun.exposures.kv1.7}: the table "Exposures" has 4 rows` |
| F220 | validate | `{row.mean} can only be used in a calculated column` |
| F221 | validate | `'kvpRun' belongs to 'kvpAccuracy'; 'hvl' can't read it` |
| F222 | validate | `A page formula can only use {data.…}, {row.…}, columns of its own table, {const.…} and {unit.…}` |
| F223 | validate | `"Filter" is a choice column and can't be used in a formula` (kind named: choice or text) |
| E314 | evaluate | `"Room temperature" is empty` |
| E315 | evaluate | `Row 3 of "Exposures": "Exposure 2" is empty` |
| E316 | evaluate | `No rows entered in "Exposures"` |
| E317 | evaluate | `"Error", row 2, couldn't be calculated: Division by zero` (the inner message; reading a failed calculated cell) |
| E318 | evaluate | `Row 3 of "Exposures" has no readings` (a row position or `r<n>` that is not a used row) |
| S414 | suite | `'data' is reserved when a suite has input pages` |
| S415 | suite | page structure: a page with no table and no page cell, a table with no reading column, duplicate ids, a reserved column id, a count or `decimals` out of range, `formula` on a column that isn't calculated or none on a calculated one, `defaults` on an open table or a calculated column, a wrong `defaults` length, a `demo` longer than the rows or `maxRows`, `statColumns` naming a missing or non-reading column, `labels` on an open table |
| S416 | suite | `Page 'kvpRun' belongs to 'hvl', which isn't in this suite` (or is a checklist) |
| S417 | suite | `'kvpAccuracy' has no inputs and reads no input page` |
| S418–S421 | suite | page patches in layers (§2.1) |
| S422 | suite | choice or text column structure: `items` missing, empty, longer than 50, an item empty or over 60 characters, two items equal ignoring case, `items` on another kind, a `defaults` or `demo` entry not in `items`, a text default over 200 characters, `unit` or `symbol` on a choice or text column |
| S423 | suite | meter-file mapping (§5.6): `import.columns` names a missing or calculated column, one header under two columns, `rowHeader` on an open table, `skipRows` out of range |
| W509 | suite | `Page 'kvpRun' isn't read by any formula` |
| W510 | suite | `Cell "Room temperature" isn't read by any formula` (a reading column or page cell no formula reads; a column in `statColumns` counts as read when a calculated column of the table uses `{row.…}` or a row statistic is read) |
| W511 | suite | `Page 'shared1' is read by only one test; make it that test's own page?` |
| W512 | suite | `Choice column "Filter" lost the item "Al" that the published version has` (also an item changed in place; stored values keep the old text, §6.2) |

E314–E318 make the test **Incomplete** (Stage B §2.3 rule for E308–E310); a limit or formula
reading a row statistic with too few values uses the existing E304; division by zero in a calculated
column is E302 *in that cell*, shown on the cell and, where read, E317 in the test.

### 3.6 Choice and text columns in formulas

A choice or text column has no formula variable: it is not a number, and Stage B §2.2 allows text in
a formula only as a `cases` label or compared with a text unit attribute. A formula that names one
(`{data.p.t.filter}`, `{data.p.t.filter.2}`, or `{filter}` inside a calculated column) gets
**F223** at validation, naming the column and its kind ("a choice column", "a text column"), and the
completion list leaves them out. `statColumns` can't name them (S415). A text value never reaches the
evaluator, so no evaluate-time code exists for it. Using a choice in a condition is not part of this
version (§11, question 3).

## 4. Designing a page in the suite editor

Layout (board decision P-Q11, mock-up C for version 1). Behaviour first, no pixel layout.

### 4.1 The Input Pages card

The suite home (the suite header editor, shown when no test is selected, Stage B §8.1) gains an
**Input Pages** card, beside the suite constants and general notes. It lists every input page of the
suite in the scope being edited: name, **Shared** or the owning test, the tests that read it, and a
count of tables and page cells. Actions: **Add Input Page** (creates a shared page); **Open** (edits a shared page in place; for an owned page it goes to its test, §4.2); and, on any page, the whole-page actions **Duplicate**, **Remove**, **Make Shared** (clears `test`) and **Make Owned By…** (allowed only when every reader is that one test, F221 otherwise). Editing the contents of an owned page is not done from the card.

### 4.2 Where each page is edited

| Page | Edited from | In the other place |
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

* **Rename rule** (P-Q7): the **label** of a page, table, column, page cell or choice item can change
  at any time. The **id** of a page, table, column or page cell is locked once any published version
  has it, as a test id is. Unlike a test (Stage B §6) there is no `previousIds` for pages: stored
  readings and Fill From Previous key on the id, so a rename would detach them. Before the first
  publish a rename also rewrites the formulas of the same draft that read it; after it the designer
  offers Add New And Remove Old.
* **Live preview**: the real entry view (§5) fed by `demo` values, else defaults, else the rule of
  §6.3, through `PageEvaluator`, so what the designer sees is what the physicist gets; calculated
  cells and errors show as they will, a choice column as its picker.
* The **Problems strip** (Stage B §8.1) lists F218–F223, S414–S423 and the page warnings for the
  edited page, re-run 300 ms after the last change; publish is blocked by errors (§7.4).
* "Used by" on a page: the tests that read it, derived and read-only.
* **Duplicate, library:** Duplicate Test (Stage B §8.1) copies a test's owned pages with it, with
  new page ids made unique and the copy's formulas rewritten to them. Save To Library and Add To
  Suite… (Stage B §8.4) carry the owned pages inside the library entry's `pages`; a test that reads a
  shared page is saved with an independent owned copy of it, as library copies are independent.
* Undo/Redo, autosave and save on leave: `DraftEditorViewModel<T>` (Stage B §8.5), unchanged.
* View models in `ViewModels/Designer/`: `InputPagesCardViewModel`, `PageEditorViewModel`,
  `PageTableEditorViewModel`, `PageColumnEditorViewModel`, `PageCellEditorViewModel`. No Avalonia
  type; moves and edits are methods (`MoveColumn(tableId, columnId, index)`), tested without a window.

### 4.4 Entry view in the designer

The same `InputPageEntryView` (§5.1) serves the preview and View Suite (read-only).

### 4.5 Editing a page inside a layer

With a layer chosen in the Scope picker (Stage B §8.2) the Input Pages card shows that scope's
**resolved** pages, each item tinted by origin (base, make layer, model layer) as the outline is. A
shared page is still edited from the card only; an owned page from its test, in the layer scope. The
administrator edits the resolved page; the op is derived, never written by hand:
`OverrideOpBuilder.DerivePage(SuitePage baseP, SuitePage edited) → OverrideOp?` returns `null` when
equal, else the smallest `patchPage` (keyed children, whole arrays where changed, `null` for removed
ids). Property the tests pin: for every pair, `Resolve(base + DerivePage(base, edited)) == edited`.
Toolbar per page, table and column: **Revert To Base** (drops the keys of the patch below that
item) and, beside each changed field, the base value. Identity fields (id, kind, `rows.mode`) are
read-only in a layer (S420); a base page can't be removed or added by a layer (§11, question 2).

## 5. Entering readings

### 5.1 One shared view

The input page is drawn by **`Views/InputPageEntryView.axaml`**, used by the testing dialog, the
designer's preview and View Suite (read-only), exactly as `TestEntryCard.axaml` (Stage B §8.5) and
`WalkthroughEntryView.axaml` (Stage C §4) are shared. It is placed in the test's card after the
inputs. The testing dialog does not get a second implementation. View models:
`InputPageViewModel`, `PageTableViewModel`, `PageRowViewModel`, `PageCellViewModel` in `ViewModels/`,
with no Avalonia type; `TestSessionEditorViewModel.cs:1282` (`TestInputViewModel`) and `:1280-1450`
(collecting the inputs) call them, `TestSessionFactory.cs:48-330` builds them from the resolved
suite, and `LivePreviewViewModel.cs:228-247` feeds them in the designer.

Reading cells are numeric reading fields as Stage B §3 describes for readings. Calculated cells and
the row label are read-only, muted, and never take focus by Tab. A choice cell is a **picker**; a
text cell a one-line text field. A cell with an error (E302, E315, E317) shows a marker; its tooltip
is the message with the code.

### 5.2 Keyboard

| Key | Action |
|---|---|
| Tab / Shift+Tab | next / previous entry cell (reading, choice, text): left to right, then the next row, then the next table, page cell, then the next input of the card |
| Enter / Shift+Enter | the cell below / above in the same column; at the last used row of an open table, adds a row (up to `maxRows`) and moves into it |
| Up / Down | the cell above / below (in a reading or text field only when the caret is at the start / end of the text; in a choice picker they change the selection) |
| Typing in a choice picker | selects the first item that starts with the typed text, ignoring case |
| Ctrl+Enter | add a row below the current one (open table) |
| Delete | clear the cell (a choice cell becomes empty) |
| Ctrl+Delete | clear the row's entered cells; an open table's last row that is then empty disappears, a middle row stays as a gap (§5.4) |
| Ctrl+V | paste (§5.3) |
| Ctrl+Z | undo the last paste, meter-file import or row clear (one level, per session view; not typed edits) |

### 5.3 Paste from Excel

* Source: the text on the clipboard. Rows are separated by newline (`\r\n` or `\n`), cells by tab.
  A trailing newline is ignored. A single value with no tab or newline pastes as typing would.
* Target: the pasted block starts at the focused entry cell and fills right and down. Columns of
  the block map to the table's **entry** columns (reading, choice, text) in order, skipping
  calculated columns. Rows map to rows; in an open table rows are added as needed up to `maxRows`;
  beyond the last column or the last row of a fixed table (or `maxRows`) the rest is dropped and a
  toast says how many cells.
* **Numbers** (reading columns): parsed with `TestFormat.TryParse` (the dialog's culture rule), then,
  if that fails, the invariant forms: a comma decimal (`12,5`) is read as 12.5 when the text has no
  point; with both (`1,234.5` or `1.234,5`) the last separator is the decimal and the other is a
  thousands separator; surrounding spaces, a `%` suffix and a unit suffix equal to the column's unit
  are removed. A cell that still doesn't parse is **not stored**, is marked invalid (red, the text
  kept in the cell until edited) and counted in the toast ("3 cells weren't numbers").
* **Choice columns**: the cell text is trimmed, inner whitespace collapsed, and matched to an item
  **exactly, ignoring case**; the stored value is the item's own spelling. **No match**: not
  stored, marked invalid and counted ("2 cells weren't in the list"). An empty clipboard cell leaves
  the target unchanged.
* **Text columns**: stored as pasted, trimmed; over 200 characters is cut and counted.
* **Header rows**: if the whole first pasted row is non-numeric in every reading column it would
  fill, and the next row is numeric there, the first row is dropped and the toast says so.
* **Empty cells** in the clipboard text leave the target unchanged (they do not clear).
* A paste that starts on a page cell puts the first value there and any further values into the
  following reading page cells in page order; what is left is dropped with the count in the toast.
* The whole paste is one operation: entered values are written, calculated cells recompute once.
* The same parser is the designer's paste for `defaults`, `demo` and `items`; it is
  `PageClipboard.Parse(string text, CultureInfo culture) → PastedBlock` and
  `PageClipboard.ApplyTo(PastedBlock, PageTable, int row, int column)` (pure, in
  `Models/Testing/Suites/PageClipboard.cs`), and is what tests pin.

### 5.4 Rows added while testing

An open table shows `start` rows plus an always-empty **new row** at the end (until `maxRows`), like
the empty reading Stage B §3 shows after the last filled one of an `"n"` input; a table also starts
with `start` rows, which Stage B §3 has no equivalent for. Entering a reading in the new row makes it used (a choice or text entry alone does not, §1) and
shows the next new row. Rows are numbered 1…; a used row is never renumbered while the dialog is
open. Clearing a row in the middle leaves a gap: it is simply not used, its position stays (`.3`
remains row 3), and the stored keys keep their numbers (§6.1). A fixed table never changes row count.

### 5.5 Calculated columns live

On every change of an entry cell the dialog calls `PageEvaluator` for that input page after 100 ms of quiet
(a table is at most 100 rows × 20 columns and a page at most 10 tables, so it runs synchronously on the UI thread), then
re-evaluates the tests that read the page, so the card's result, status and limits update as the
physicist types. A shared page is one `InputPageViewModel` per session, referenced by each reading
test's card (read-only in the designer, §4.2; editable in each card in the testing dialog),
so the same edit shows everywhere. A calculated cell is never typed into.

**Existing dialog behaviours.** "Fill From Previous" and Start from last (Stage B §3) copy a page by
key (§6.1: test id, page id, table id, column id, row index); an open table's previous rows are
copied up to `maxRows`; keys the resolved page lacks are not copied; a copied choice value that is
no longer in the column's `items` is kept and shown as "not in list" (§6.2). Retest takes the first
session's page values by key as it does inputs.

### 5.6 Meter-file import into a table

Board decision P-Q10. The testing dialog's existing **Import meter readings (CSV)** (one reading per
line, matched to a field by name: `Services/MeterImport.cs`, `ImportMeterFile`, `TestSessionEditorViewModel.cs:479-504`, and `ApplyReadings`, `:511-544`)
is **unchanged** and keeps filling inputs. Each table gets its own **Import Meter File…** button,
which fills that table.

**Where the mapping is defined.** At design time, optionally, in the table's `import` property (§2):
the file header names accepted per column, the row-label header, lines to skip, the decimal rule.
Stored in the suite definition (so versioned, diffed and exported with it). At import time the
dialog shows a **mapping preview**: each file column against a table column, pre-filled from the
design-time aliases, then from header text equal to a column's label or id, ignoring case, and with a
trailing `(unit)` removed. The physicist may change any pairing or set one to "ignore" for this
import. That per-import choice is **not stored**: the session keeps only the values (§6.1), and the
next import starts from the design-time mapping again (§11, question 4).

**Reading the file.** `MeterImport.ParseTable(string text, PageTable table, PageImport? mapping) →
TableImportResult(Rows, Warnings, Mapping)`:

* The delimiter is the one of `,`, `;`, tab that occurs most outside quotes in the header line;
  quotes as in `MeterImport.Split` (doubled quotes inside).
* `skipRows` lines are skipped; the next line is the header.
* A line directly after the header whose non-empty cells are all units (equal, ignoring case, to a
  mapped column's unit, in parentheses or not) is a **unit row** and is skipped.
* Numbers follow the `decimal` rule: `auto` uses the paste rules of §5.3 (comma decimal accepted,
  thousands separators resolved, `%` and unit suffix removed), `comma` reads `1,5` as 1.5 and `.` as a
  thousands separator, `point` the reverse. (The old name/value import reads invariant only; that
  stays.) A cell that isn't a number, or a choice cell with no matching item, is **not stored** and is
  listed in the warnings with its line and column, never dropped silently.
* Blank lines are ignored; a line with fewer cells than the mapped columns fills what it has.

**Rows.**

| Table | File rows | Effect |
|---|---|---|
| Fixed, `rowHeader` set (or a first file column equal to the table's `rowLabel`) | matched to rows by **label**, ignoring case and whitespace | a file row with no matching label is skipped with a warning; table rows the file doesn't mention stay as they are |
| Fixed, otherwise | by **position**: file row 1 → table row 1 | **too many**: the extra file rows are dropped and counted in the preview and toast; **too few**: the remaining table rows stay empty and, being unused, cause no E315 |
| Open | appended **after the last used row** | rows are added up to `maxRows`; **too many**: dropped at the limit and counted; **too few**: nothing else changes |

A table cell that **already has a value** is not overwritten: it is kept, and the preview says how
many cells were kept and offers **Replace Existing Values** (off by default). Imported cells are
entered data: they are stored like typed ones; imported reading cells mark their rows used (choice and text cells alone do not, §1), and recompute calculated cells
once. The whole import is one operation (Ctrl+Z).

**Tests** (§9): delimiter detection, header and unit rows, skipRows, decimal comma and `1.234,5`,
aliases and label matching, a file with extra, missing and reordered columns, fixed by label and by
position with too many and too few rows, open appended after used rows and cut at `maxRows`, existing
values kept, invalid cells listed, choice and text columns, one undo.

## 6. Storage

### 6.1 `TestResults.InputData`

`TestResult.Inputs` stays `Dictionary<string, string?>` (`TestSession.cs:128`, `TestManager.cs:54`
`InputData TEXT`, `:140`, `:314`). Page values are further flat keys, in the style of Stage B §3:

| Key | Holds |
|---|---|
| `@<page>.<cell>` | a page cell's reading |
| `@<page>.<table>.<column>#<n>` | one entry cell of a table (reading, choice or text); `n` = 1-based row position |

* `@` and `.` can't occur in an id, so no key collides with `<id>`, `<id>#n` or `<id>:target`.
  After the P1 change to `ReadingKeys.TryParse` (§1.1) every reader that enumerates keys through it (CSV export, history) skips page keys, while `InputsFromJson` keeps them; each reader gets a test with a page session.
* A number is written with a point decimal as parsed (`12.5`), like readings. A **choice value is
  stored as the item's text**, not its position, so reordering the list never changes data. A text
  value is stored as entered.
* A cleared cell has no key; an empty string is never stored.
* **Calculated columns and cells are not stored.** They are recomputed from the readings and the
  definition stamped on the session, so they cannot drift. Row statistics likewise.
* **Where**: an owned page is stored in its owning test's `TestResult`. A **shared page is stored in
  every test result that reads it** (identical copies, written together by the session saver; P-Q1).
  On load the copy in the earliest result by `SortOrder` wins and a difference is logged.
* The row count of an open table = the highest `n` of a used row (a row with an entered reading; a choice or text value alone doesn't count), as `"n"` readings count the highest filled index.

### 6.2 What an old session shows

* A session made under a schema 1–3 version has no `@` keys and its definition has no pages: it
  renders and amends exactly as before (a test re-saves the seeded sessions byte-identically in
  `InputData`).
* A session made under a schema-4 version keeps resolving through its stamped version and layer keys
  (Stage A §6 step 4; Stage B §5 for unit attributes; Stage D §5.2 for the template version), so its
  pages are always as designed then, whatever later versions do to the page. A retest or a
  Fill From Previous that moves values onto a newer version copies by key (§5.5).
* `@` keys whose page, table or column the resolved test doesn't have (a layer removed it, a hand-edited
  file): shown read-only under the test as "Recorded data not in this version's pages", with the raw
  key and value; never dropped, never an error.
* **A choice change after publish.** Items may be added, reordered or removed in a later version
  (removal or an item edited in place is W512). A stored choice value is text, so a value that is no
  longer an item still shows, marked "not in list", counts as entered, prints in the report as stored,
  and can only be changed by picking an item. Old sessions are untouched because they resolve
  through their stamped version.
* An older **app build** receiving a schema-4 version over sync can't read it (§8.3).

### 6.2a Test kinds, Not performed and `when`

* An informational test (Stage B §4) may own or read a page: Recorded when it has a value.
* A test that is Not performed (marked, or E311) hides its owned input pages and stores no keys for them; a
  shared page still shows in its other readers.
* A Not performed, left-out or excluded reader **doesn't store its copy** of a shared page: the values are stored in the copies of the readers that are performed and included (identical, §6.1); if none is, nothing is stored.
* A test left out by `when` (Stage B §5) or by a layer shows no pages. If every reader of a shared
  page is left out, the page isn't shown.

### 6.3 Demonstration data

For each page the demonstration data fills: a reading column from `demo` (by row; rows beyond its length from the series below), else from
`defaults`, else `round(10 × (1 + 0.05 × row), 1)` with the row position starting at 1 (a plain
deterministic series, no randomness); a choice column from `demo`, else `defaults`, else the items in
turn (`items[(row − 1) mod count]`); a text column from `demo`, else `defaults`, else "Sample " and the
row number; a page cell from `demo`, else 10. A fixed table gets all its rows; an open table gets its
`start` rows.

## 7. Reports, import and export, diff, validation

### 7.1 Reports (BlockCatalogue)

* **`readings` block** (Stage D §3.1): a new property **`showPages`** (default `true`) that prints
  each input page owned by or read by a test of the block's sections, under that test, as one PDF
  table per page table: the row label (fixed tables), then every column with its unit in the header,
  calculated columns at their `decimals`, choice and text columns as their text, used rows only; page cells as a two-column
  label/value list. A shared page is printed once, under the first test (suite order) that reads it.
  Table headers repeat across PDF pages. `ReportContextBuilder.cs:380-433` builds the readings model
  (it gains a `Pages` list per test), `Services/Reporting/Blocks/TableBlocks.cs:35-84` draws it; a template without the
  property gets the default, and a session without pages prints exactly what it printed. Template
  schema stays 1 (an optional property with a default); `BlockCatalogue.Entries.cs:88` gains the one
  property row. A stored choice value not in the list prints as stored.
* `Services/Reporting/Blocks/TableBlocks.cs:45` and `:69` (the readings text "12.1, 12.3, 12.2 (mean 12.2)") is unchanged for
  multi-reading inputs.
* **`summaryTable` block**: unchanged. One row per test, as today; a page-reading test shows its
  result, limits and status like any other, with no readings text in the Result cell. A test pins this.

### 7.2 Import and export

* A suite export (`ExportEnvelope.cs:61`, `:116`) carries `pages` and `patchPage` ops inside the
  definition: no new envelope field. The writer always writes the current schema, so every file
  written by this build says `schemaVersion` 4, with or without pages; the reader accepts 1–4.
* Import creates drafts, as suite import does (Stage A step 4; Stage D §7.3 says the same for template import). A release bundle's content hashes (`ReleaseBundle.cs:241`, `Read`) match the hash of the stored suite text as before, so a schema-4 suite matches itself after a round trip.
* A schema-4 file offered to an older build is refused by that build's reader with its existing
  message (`SuiteJson.cs:282`). Choice items and meter mappings are plain definition text and need no
  special handling.

### 7.3 Diff

`SuiteDiff.cs:107`, `:333-351` gain a `pages` section and report layer ops (P-Q9). Pages, tables,
columns and page cells carry ids, so they are matched **by id**; added, removed and changed are
reported with the changed property. Things without ids are compared **by position**, as Stage C §1
compares walkthrough steps: fixed row `labels`, `defaults` and `demo`, and a column's place in the
table ("moved 2 → 4"). Choice `items` are the one exception: an item is its own identity (it is what
is stored), so they are compared **by text** ("item added: Cu 0.1 mm; item removed: Al") and a pure
reorder is reported as "items reordered" (§11, question 1). A layer's `patchPage` is reported as
"layer Acme: page kvpRun: table exposures: row labels replaced; column set defaults replaced; column
kv3 removed". `Summary()` adds "pages N" and the per-property phrases.

### 7.4 Validation at publish

| Code | Kind | Meaning |
|---|---|---|
| S414, S415, S416 | error | reserved `data`; page structure; owning test missing or a checklist |
| S417 | error | no inputs and no page read |
| S418–S421 | error | layer page patches |
| S422 | error | choice or text column structure |
| S423 | error | meter-file mapping |
| F218–F223 | error | formulas that read a page (also in every calculated column and cell); a choice or text column in a formula |
| F209 | error | a cycle through calculated columns, cells and tests |
| W509–W512 | warning | unused page; unused column or page cell; shared page with one reader; a choice item dropped or edited |

The publish codes table of Stage C §5 (S410–S412) is unchanged; these codes are added to the same
list and the same Problems strip. `SuiteValidator.cs:19`, `:48` calls the page checks after the test
checks, for the base and for every scope. A draft with problems always saves (Stage B §10). Publish
is blocked by errors only.

## 8. Access, audit, sync

### 8.1 Access and audit

* Writing a suite (pages and layer patches included) needs `ClientAccess.EnsureAdministrator`;
  entering readings and importing a meter file needs what entering readings needs (physicists,
  administrators); clients see only the report. View Suite shows pages read-only to physicists.
* Audit: unchanged entities. The publish entry's diff summary (`SuiteDiff.Summary()`) includes the
  pages section. Reading entry and meter-file import are not audited separately, as today.

### 8.2 Schema

No table is added, no column is added. Pages live in `TestSuiteVersions.Definition` (TEXT) and
readings in `TestResults.InputData` (TEXT). `TestSuiteVersions.SchemaVersion` accepts 4.

### 8.3 Sync contract

`Olympus.Sync.Contracts.SyncSchema` (`SyncSchema.cs:116-283`) lists tables and columns and needs **no
additive column** for this feature. The contract that matters (P-Q8):

* The writer always writes the current schema, so **from the first release of step P1 every suite
  version this app saves is schema 4, whether or not it has pages.** `SyncOptions.MinimumAppVersion`
  is raised to that release's version in the same change. The plain consequence: **every installed
  copy of the app, on every computer that syncs, must be updated to that version before it can sync
  again; a computer left on an older version stops syncing (it is refused, not corrupted) until it
  is updated.** This applies to every practice, including one that never creates an input page.
* A sync schema test asserts that `TestResults` still lists `InputData` and `TestSuiteVersions` still
  lists `Definition` and `SchemaVersion`, that no column named `Pages*` exists, and that
  `MinimumAppVersion` is at least the version of step P1.
* Conflict handling is per `TestResults` row as today; copies of a shared page in several rows
  (§6.1) are written together and read by the earliest-row rule.

## 9. Tests each step must have

Every step: 0 errors, 0 warnings, the whole suite green (CLAUDE.md §0a). The rows below are by area; each is written in the step of §10 that delivers the code: Model and JSON, Reader/writer, Layers (P1), Sync → P1; Formulas, `PageEvaluator`, `PageClipboard` → P2; Choice and text (validation → P1, entry and picker → P3), View models, Storage → P3; Meter import → P4; Designer, Layers in the designer → P5; Reports → P6.

| Area | Tests |
|---|---|
| Model and JSON | round trip of the §2 example; old schema 1, 2, 3 text reads unchanged and hashes unchanged; unknown property under `pages` is an error; every limit (counts, ranges, ids); S414–S416, S422, S423 raised and not raised; the example and all seeded definitions validate against the JSON Schema file; `SchemaTwoTests`, `SchemaThreeTests` and `SuiteJsonPropertyTests` updated (§1.1): current is 4, "newer" is 5 |
| Reader/writer | schema above 4 refused; a published schema-3 row isn't rewritten by a read; an unchanged draft made from an old version writes schema 4 |
| Layers | `patchPage` resolves: keyed table, column and cell merge, add, remove, reorder; whole-array replace of `labels`, `defaults`, `items`; identity patch refused (S420); S418, S419, S421; a patch that leaves a formula reading a removed column is F218 in that scope; length mismatch after a `labels` patch is S415 in scope; make then model layer order; `DerivePage` property `Resolve(base + Derive) == edited`; left-out test drops its owned page; a session stamped with a layer resolves the same pages later |
| Formulas | each form of §3.1 evaluates; list functions over a column; `{row.…}` properties; each of F218–F223, E314–E318, S417, W509–W512 raised and not raised; F223 for a choice and for a text column, by column, by index and as `{col}` in a calculated column; completion omits them; cycle through two columns = F209; `data` input id in a suite without pages still works |
| `PageEvaluator` | calculated column per used row; open table with a gap (E318 by index, fine by list); fixed and open row counts; incomplete row = E315; no rows = E316; calculated error propagates as E317; full-precision downstream, rounded display; choice and text values ignored; a page of 10 tables of 100 × 20 within a time budget |
| `PageClipboard` | tabs and newlines; `\r\n`; trailing newline; comma decimals; `1,234.5` and `1.234,5`; units and `%` suffix; header row dropped; invalid cells counted; maps to entry columns skipping calculated; choice exact match ignoring case, no match not stored and counted; text trimmed and cut; overflow dropped with count; empty cells don't clear; start on a page cell |
| Choice and text | items validation (empty, duplicate ignoring case, default not in list, over limits); picker selection by typing; a stored value no longer in the list shown "not in list" and kept; reorder of items doesn't change stored data; W512; demonstration data for each kind; report prints text |
| Meter import | the rows listed in §5.6, plus design-time aliases beat header equality and a per-import change; the old name/value import unchanged |
| View models | Tab/Enter order including skipping calculated cells; new row appears and caps at `maxRows`; one paste = one recompute; shared page edited from two cards; Fill From Previous and Start from last copy by key; Ctrl+Z undoes a paste and an import |
| Storage | key format (number, choice text, text); legacy `ReadingKeys.TryParse` ignores `@`; CSV export and history with a page session; shared page copies identical and earliest wins; seeded old sessions re-save byte-identically |
| Reports | `readings` block with `showPages` true/false; shared page printed once; header repeat across PDF pages (text extraction); Standard template golden test unchanged for a session without pages; summaryTable unchanged |
| Export/import/diff | export and import round trip equal hash; bundle matches content hash; diff by id, by position (row labels, defaults), by text (items) and for a layer `patchPage`; older-build refusal message |
| Designer | add, move, remove, rename column; Input Pages card lists owned and shared; a shared page is read-only in a reading test with the "Edit in Input Pages" link; an owned page is edited from its test; Make Shared and Make Owned By; formula problems show in the strip; live preview equals the dialog's view model; F221 for a second test reading an owned page; label rename allowed after publish, id rename refused |
| Sync | `SyncSchemaTests` per §8.3; `MinimumAppVersion` not below the version of step P1 |
| `PageOpeningTests` | no new sidebar page, so unchanged; the Test Suites page still opens with a schema-4 draft |

## 10. Steps

Each step is its own branch and a mergeable unit; the board OKs before the next. Counts are
approximate new unit tests.

| Step | Delivers | Spec |
|---|---|---|
| **P1. Format and layers** | Schema 4, `SuitePage` model classes (including choice and text columns and `import`), reader/writer, JSON Schema rows, `ReadingKeys.TryParse` rejects `@` keys, validator structure checks S414–S416, S422, S423, the layer op `patchPage` with `MergePages` and S418–S421, `SuiteDiff` pages and layer sections, export and import, `MinimumAppVersion`, the three schema tests updated. No UI. (~70) | §1, §2, §2.1, §7.2–§7.4, §8 |
| **P2. Formulas** | `data` and `row` variables, `PageEvaluator`, dependency graph nodes, F218–F223, E314–E318, S417, W509–W512, typesetting and completion, `PageClipboard`. No UI. (~65) | §3, §5.3, §7.4 |
| **P3. Entry** | `InputPageEntryView`, view models, keyboard, picker for choice columns, paste, rows while testing, live calculation, storage keys, Fill From Previous, demo data, old-session display, View Suite read-only. (~50) | §5.1–§5.5, §6 |
| **P4. Meter-file import** | `MeterImport.ParseTable`, mapping preview, Import Meter File… on a table, row rules, one undo. (~25) | §5.6 |
| **P5. Designer** | The Input Pages card, the Input Page panel in the test editor, the page editor with live preview and Problems strip, shared-page link, Make Shared and Make Owned By, layer scope editing with `DerivePage`, Revert To Base. (~45) | §4 |
| **P6. Reports and docs** | `readings` `showPages`, `ReportContextBuilder` and `TableBlocks`, glossary, `architecture.md` decision rows, `CODEBASE.md`, user guide. (~20) | §7.1, "Glossary additions" |

## 11. Open questions for the board

The first draft's ten questions and the layout question are answered (decisions P-Q1 to P-Q11 above). These are new, raised by
the changes; each has a recommended default that is built unless the board says otherwise.

| # | Question | Recommendation |
|---|---|---|
| 1 | Choice `items` in a diff: by text (as written), or by position like other id-less arrays? Position would report every item after an insertion as changed. | By text, with "reordered" reported separately. |
| 2 | May a layer add or remove a whole input page (not just patch one)? | No: a layer patches a base page; a layer's added test reads a base page. Revisit with the first real request. |
| 3 | May a choice value be used in a condition or a test formula (e.g. a filter choice changing a limit)? | Not in this version (F223). If wanted, a later `cases`-style text comparison like Stage B §5's text unit attributes. |
| 4 | Should the physicist's per-import meter-file mapping be remembered per unit and table? | No: the design-time `import` aliases cover repeat imports. |
| 5 | Should a choice or text value alone make a row used? | No (§1): only readings do, so a pre-set filter never makes an empty row incomplete. |
| 6 | Limits: 50 choice items, 60 characters per item, 200 characters of text. | As written. |
| 7 | When a physicist's imported file has a value in a cell that already holds one, keep the old value (default) or replace? | Keep, with the preview's **Replace Existing Values** switch. |

## Agreement with Stages B, C, D

| Sentence (stage, section) | Here |
|---|---|
| B §3: keys `<id>#n`, 1-based; `<id>:target` | **Kept.** Page keys are a separate family (`@…#n`) that can't collide. |
| B §3: `"n"` = the highest filled index; an empty reading below it is E301 | **Kept** for inputs. For open tables the same count rule applies to rows; an empty reading in a used row is the new E315, not E301. |
| B §3: dialog readings are numeric boxes; "Fill From Previous" and Start from last key on (test id, input id, index) | **Kept, extended**: pages use (test id, page id, table id, column id, row index). |
| B §3: the report prints readings comma-separated with the mean | **Kept** for inputs; pages print as tables (`showPages`). |
| B §3: a fixed-count input gets that many demo readings | **Kept**; pages get §6.3's rule. |
| B §3: meter file import fills the first empty reading of the matching input | **Kept** for inputs; tables get their own import (§5.6). |
| B §7: schema 2 property table; unknown properties are errors | **Kept**: same table form, same strictness, for schema 4. |
| B §2.2: `n` is the reading count of the first multi-reading input | **Kept for inputs; not extended**: with pages `n` is spelled out (§3.1). |
| B §2.2: text only as a `cases` label or against a text unit attribute | **Kept**: choice and text columns are not formula variables (F223). |
| B §2.3: E308–E310 make a test Incomplete | **Kept**; E314–E318 do the same. |
| B §8.2: a layer scope edits the resolved suite and the op is derived | **Kept**, extended to pages (§4.5). |
| B §10: no new column; `SyncSchema` lists additive columns | **Kept**: this feature adds none (§8.2, §8.3). |
| B §8.5: the testing dialog's cards are shared views | **Kept**: `InputPageEntryView` is shared the same way. |
| A §3.1: `patch` is a Merge Patch, `inputs` keyed by id, other arrays replaced whole | **Kept, extended**: `patchPage` keys tables, columns and page cells by id; id-less arrays replaced whole (§2.1). |
| C §1: reader accepts 1–3, writes 3 | **Changed**: accepts 1–4, writes 4. |
| C §1: published rows are never rewritten; upgrade in memory; hash over stored text | **Kept** (§2). |
| C §1: an override patch replaces `walkthrough.steps` whole | **Kept** for steps; page patches are finer, by id, justified in §2.1. |
| C §1: diff by position | **Kept for things without ids**; ids where they exist; choice items by text (§7.3). |
| C §4: shared entry view for the dialog, designer preview and View Suite | **Kept** (§5.1). |
| C §5: S410–S412 | **Kept**; this spec adds S414–S423, F218–F223, W509–W512. |
| C §6: `ExportEnvelope`; ZIP over 20 MB | **Kept**: pages ride in the definition; no new field. |
| D §2.1: additive columns listed in SyncSchema | **Kept**: none needed. |
| D §3.1: `readings` and `summaryTable` blocks | **Changed**: `readings` gains `showPages`; `summaryTable` unchanged. |
| D §5.2: sessions stamp the template version; retests reuse | **Kept**; Stage A §6 step 4 stamps the suite version and layer keys, which is why old sessions keep their pages. |
| D §7.3: import creates drafts; bundle matches content hashes | **Kept**. |

## Glossary additions

| Term | Definition | Avoid |
|---|---|---|
| Input page | A designable arrangement of tables and page cells in a suite definition, owned by one test or shared, that tests read in formulas. Code `SuitePage`; `schemaVersion` 4; on screen "Input page". | data sheet, worksheet, spreadsheet, form |
| Input Pages card | The card on the suite home in the test designer that lists a suite's input pages; shared pages are edited from it. | |
| Page table | One table of an input page: columns and rows. Code `PageTable`. | sheet |
| Page column | A column of a page table: reading, calculated, choice or text. Code `PageColumn`. | field |
| Choice column / text column | A page column whose cells pick one of its `items` / hold up to 200 characters of text. Not usable in a formula (F223). | dropdown column, comment column |
| Page cell | A cell of an input page outside any table (a free cell); reading or calculated. Code `PageCell`. | single value |
| Table cell | One cell of a page table, addressed by column and row position. | |
| Calculated column / calculated cell | A page column or page cell whose value is a formula over its row or the page; never typed in, never stored. | formula column, computed column |
| Used row | A table row in which at least one reading cell has been entered. | filled row, active row |
| Row statistic | Mean, SD, CV, min, max, count (also sum, median; `.average` = `.mean`) over one table row's values; read as `{data.…r<n>.<stat>}` or `{row.<stat>}`. | row summary, row total |
| Page variable | A formula variable of the `data` family (`{data.<page>.…}`). | page reference |
| Shared page | An input page with no owning test, read by several tests; one set of values per session; edited from the Input Pages card. | common page, global page |
| Owning test | The suite test an input page belongs to (`pages[].test`). Never "owner" (the glossary's `Owner` columns drift means primary physicist). | owner |
| Page patch | The layer op `patchPage`: a keyed merge patch of one base input page for a make or model. Code `patchPage`. | page override |
| Table mapping | The table's `import` property: file header names per column, row header, lines to skip, decimal rule, for meter-file import. | column map |
| Page key | A flat key `@<page>.<…>` in `TestResult.Inputs`. Code `PageKeys`. | |

"Overloaded words": the **page** entry gains input page (sidebar page · PDF page · input page);
**input** gets a new row (a test input, never a page cell or page column; the Testing table defines Input but Overloaded words has no row for it); **reading index** (the position in
a multi-reading input, `<id>#n`) gains "a page key's `#n` is a row position". "Known drift": none
added.
