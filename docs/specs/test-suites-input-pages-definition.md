# Test suites — Input pages, part D: definition and formulas

Date: 2026-11-10 · Status: **Draft 2, board answers incorporated** · Follows Stages B, C and D (`docs/specs/test-suites-stage-b.md`, `-stage-c.md`, `-stage-d.md`) · Part of the input pages spec (index: `docs/specs/test-suites-input-pages.md`)

> **Links.** This spec has four files: the index (`test-suites-input-pages.md`, "Index §n") and three parts that each own their rules: **definition** (`test-suites-input-pages-definition.md`, "D§n"), **entry** (`test-suites-input-pages-entry.md`, "E§n") and **storage** (`test-suites-input-pages-storage.md`, "S§n"). A bare "§n" in a part is in that same part. Every rule lives in exactly one part; the others link to it. "§9" is the tests table at the end of each part, which holds only the rows for that part's rules. Wording follows the note headed "Wording follows `glossary.md`" in the index.

This part owns what an input page is, the schema-4 definition format, override layers' page ops, the formula language over pages, every error code, validation at publish, access and audit, and the agreement with Stages B, C and D.

## 1. The model

An **input page** (`SuitePage`) holds up to 10 **tables** and 50 **page cells**, at least one of either.

| Concept | What it is | Limits |
|---|---|---|
| **Input page** | Named group of tables and page cells, with an id (page ids have their own rule `^[A-Za-z][A-Za-z0-9_]*$`; test and input ids keep the code rule `^[a-z][A-Za-z0-9]*`; P-Q24), a name and, optionally, an owning test. | 0–10 tables and 0–50 page cells per page (at least one of either, S415); 0–20 input pages per suite |
| **Owning test** | `test` = the id of one suite test: the page belongs to that test's entry card and exists only with it. `test` absent: the page is **shared** and any test may read it. | A checklist test can't own a page |
| **Table** | Named arrangement of columns and rows. Id unique within the page. | 1–20 columns, at least one reading, choice or text column (S415); without a reading column a row is used when a choice or text cell has an entry |
| **Page column** | Id (unique within the table), label and **kind**: `reading` (a number the physicist enters), `calculated` (a formula over the same row, §3), `choice` (the physicist picks one of the column's `items`) or `text` (up to 1,000 characters). Reading and calculated columns may have a unit. | |
| **Rows** | `fixed`: the designer lists the rows (a label each, 1–100); the physicist can't add or remove them. `open`: rows are added while testing, up to `maxRows` (1–100, default 50), starting with `start` empty rows (1–20, default 3). | |
| **Page cell** | A single value outside any table: kind `reading` or `calculated`. Id unique within the page and different from every table id. | |
| **Row statistic** | Mean, SD, CV, min, max or count (also sum, median, range) over the values of one table row (§3.3). Computed, not stored. | |

Rules:

* A **used row** (one definition, used everywhere): a row that holds at least one **stored reading** that is not an untouched default, that is, a stored value of a **reading** column that has no default for that row or differs from its default. A choice or text pick or entry never counts and never makes a row used (it does make the row displayed; how many rows are displayed is E§5.4 only). A prefilled default is shown but does not make a row used by itself (a choice default is still the cell's value for every choice read, §3.6); when a row becomes used, all its default cells are stored with it; clearing a row's entered cells (E§5.2) makes it not used again. ("Used" is derived from the stored values at all times, in the dialog as after a reload: typing a value equal to the default, and nothing else, leaves the row not used; that edge is accepted.) A column list reads the used rows, in order; a row statistic reads one row, which must be used (an unused `r<n>` is E318 in a table that has used rows, E316 first otherwise, §1); `{…rows}` and a cell index use row **positions** (§3.1).
* **"Value read" and "row reference" (two terms).** A **value read** is a test formula, limit or `applies` using a value, directly or through calculated columns and calculated page cells that are themselves read. A **row reference** is a use of the rows of a table (`count`, `rows`, a row list `{…r<n>}`, an `r<n>` form, a cell index) in a formula that is itself read; it needs no value. E302, E314, E315, E317 and E319 are raised **only on a value read**; E316 is raised by a row reference to a table with no used row (the trigger is stated once, below); E318 only when the table has used rows and the position asked for is not a used row. A calculated column or calculated page cell that nothing reads is display-only: it evaluates to blank and shows no error. Yes/no calculated columns and page cells are the exception: they evaluate for display even when no formula reads them (user decision, 2026-11-10). **W509 counts any reference** (value read or row reference); **W510 counts value reads only** (its own wording is stated once in §3.5).
* **E315 rule (one rule):** an empty reading cell **of a table** is **E315** (an empty page cell is E314, §3.5) when it is read (above), in a used row: through a column list or a row list (`{…r<n>}`, over `statColumns`) read by a function that needs its values (every list function except `count`, which never raises E315: §3.1, §3.3), a cell index, a row statistic over `statColumns` (every statistic except `.count`, which never raises E315), or a read calculated column that names it. An empty reading cell that nothing reads is not an error. A cell a formula reads is never silently skipped. **E316 and E318, one precedence:** **E316 trigger (stated here only):** E316 is checked first and means the table has **no used row at all**: it is raised whenever a formula reads a column list (including `count`), a row list `{…r<n>}`, `rows`, a row statistic or a numeric cell index of that table (a choice cell read is exempt, §3.6), never a silent 0, so `sum_(i=1)^({…rows})` can't quietly sum nothing. **E318** means the table has used rows but the position asked for (a cell index or `r<n>`) is not one of them.
* Reading cells are numbers. **Choice** and **text** columns hold text; they record conditions
  (filter, phantom, grid, comment), appear in the entry and, for used rows, in the report, and are never used in
  arithmetic. A **choice** cell may be compared with `=` or `!=` to a text literal in `applies`, in `cases`, in a limit or in a calculated column (§3.6); a **text** column is not usable in any
  formula (F223). A text cell holds up to 1,000 characters and a table's text cells up to 100,000
  characters in all. A pick or entry in a choice or text cell is stored as entered whether or not its row is used and is read by choice reads at once (§3.6); it only never makes a row used.
* A column may carry **defaults** (fixed tables only): the values the designer wants prefilled, e.g.
  the set kVp per row, or "None" in a filter column. They are entered data once their row is used:
  stored and editable while testing (P-Q4), not constants. Clearing a defaulted **reading** cell removes its stored value: the cell is then empty (E315 where a formula reads it) and the default is not restored; only choice and text cells restore their default (§3.6).
* **Shared page** = one set of values per session, however many tests read it. Each test that reads
  it shows it in its card (read-only in the suite editor, E§4.2; filled in every reader's card in the testing dialog, E§5.5); all views show the same values.
* A test reads a page only through formula variables (§3). There is no separate binding list: the
  dependency graph (Stage A §4.8) already knows what each formula reads, and the validator (§7.4)
  derives which tests use which page.
* Override layers patch, add and remove input pages (§2.1). A test left out by a layer or by `when` (Stage B §5) leaves its
  owned pages out with it.


### 1.1 Where it changes in the code

| Concern | Today | Change |
|---|---|---|
| Definition | `SuiteDefinition.cs:17` `CurrentSchemaVersion = 3`; `SuiteDefinition` holds `Tests`, `Constants`, `Overrides`; `SuiteInput` at `:102` | `CurrentSchemaVersion = 4`; `SuiteDefinition.Pages` (`List<SuitePage>`); new classes `SuitePage`, `PageTable`, `PageColumn`, `PageRows`, `PageCell`, `PageImport` in `Models/Testing/Suites/SuitePages.cs`. Tests that assert 3, or use 4 as their "newer than this build" sample, are updated in step P1: `SchemaTwoTests.cs:51` and `:70-73`, `SchemaThreeTests.cs:142-149`, `SuiteJsonPropertyTests.cs:121-123` (the newer sample moves to 5). |
| Scope | `FormulaScope.cs:122` `Inputs`, `Constants`, `Unit` | `FormulaScope.Pages` (§3.4). |
| Layers | `SuiteResolver.cs:270-328` `Merge` and `MergeInputs` (input patches keyed by id) | `MergePages` on the same pattern (§2.1) |

## 2. Definition format: schema version 4

All new properties are optional on an existing definition (a page that is present needs the sub-properties marked required below). A version-1, 2 or 3 definition needs no change and means exactly
what it meant. `pages` is a new top-level array, a sibling of `tests`, `constants` and `overrides`.

| Path | Type | Default / range |
|---|---|---|
| `pages` | array of page | `[]` (absent = none); 0–20, more is S415 |
| `pages[].id` | string | required; id rule; unique among pages |
| `pages[].name` | string | required; shown as the page's heading |
| `pages[].test` | string | absent = shared; else the id of a non-checklist test of this suite |
| `pages[].tables` | array of table | `[]`; 0–10, more is S415 |
| `pages[].tables[].id` | string | required; id rule; unique within the page and among its page cell ids |
| `…tables[].label` | string | absent = the id |
| `…tables[].rows` | object | required |
| `…rows.mode` | `"fixed"` \| `"open"` | required |
| `…rows.labels` | string[] | `fixed` only: 1–100 entries; the row labels, in order |
| `…rows.start` | integer | `open` only: 1–20; default 3 |
| `…rows.maxRows` | integer | `open` only: 1–100; default 50 |
| `…tables[].rowLabel` | string | heading of the label column of a fixed table; absent = "Row" |
| `…tables[].statColumns` | string[] | ids of the **reading** columns the row statistics (§3.3) cover; absent = every reading column |
| `…tables[].import` | object | meter-file mapping (E§5.6); absent = match headers by column label or id |
| `…import.columns` | object | column id → string[] of file header names accepted for it; ids of reading, choice or text columns; a header name appears under one column only |
| `…import.rowHeader` | string | fixed tables: the file header whose cells are the row labels; absent = the first file column when its header equals the table's `rowLabel` (ignoring case), else rows by position |
| `…import.skipRows` | integer | 0–20; lines before the header line; default 0 |
| `…import.decimal` | `"auto"` \| `"comma"` \| `"point"` | `"auto"` |
| `…tables[].columns` | array of column | required; 1–20 |
| `…columns[].id` | string | required; id rule; unique within the table; not one of the names reserved in §3.3 (`rows`, `row`, `n`, `r<number>` and the statistic names `mean`, `average`, `sd`, `cov`, `min`, `max`, `count`, `sum`, `median`, `range`, `first`, `last`, `worst`) |
| `…columns[].label` | string | absent = the id |
| `…columns[].unit` | string | `reading` and `calculated` only; absent = none |
| `…columns[].kind` | `"reading"` \| `"calculated"` \| `"choice"` \| `"text"` | `"reading"` |
| `…columns[].formula` | string | `calculated` only, required there (§3.2) |
| `…columns[].decimals` | integer | `calculated` only: 0–6, default 2; the displayed rounding |
| `…columns[].symbol` | string (Typst math) | `reading` and `calculated` only; absent = the id |
| `…columns[].items` | string[] | `choice` only, required there: 1–50 items, each 1–60 characters, no two equal after normalisation (trim, collapse inner spaces, ignore case; the one form used for uniqueness, paste matching, `=` / `!=` comparison and the diff) |
| `…columns[].defaults` | array | `fixed` tables only; one entry per row, `null` = no default; numbers for `reading`, strings for `choice` (each one of `items`) and `text`; not on `calculated` |
| `…columns[].demo` | array | demonstration values by row, used by the designer preview and the demonstration data only, never to prefill a real session (that is `defaults`) (E§6.3); not allowed on a calculated column (S415): numbers for `reading`, strings for `choice` (one of `items`) and `text`; in a `fixed` table at most the number of rows (rows beyond it come from the series of E§6.3); in an `open` table at most `maxRows`, of which only the first `start` are used (E§6.3) |
| `pages[].cells` | array of cell | `[]`; 0–50, more is S415 |
| `…cells[].id` | string | required; id rule; unique within the page and among its table ids |
| `…cells[].label` | string | absent = the id |
| `…cells[].unit` | string | absent = none |
| `…cells[].kind` | `"reading"` \| `"calculated"` | `"reading"` |
| `…cells[].formula` | string | `calculated` only, required there |
| `…cells[].decimals` | integer | `calculated` only: 0–6, default 2 |
| `…cells[].symbol` | string (Typst math) | absent = the id |
| `…cells[].demo` | number | `reading` only |
| `tests[].applies` | string (boolean formula) | absent = always applies; a live condition over choice cells, `{unit.…}` and `{const.…}` (§3.6) |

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
      "applies": "{data.kvpRun.exposures.filter.1} = \"None\"",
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
    },
    {
      "make": "Beta",
      "ops": [
        { "op": "addPage",
          "page": { "id": "extra", "name": "Extra readings",
                    "cells": [ { "id": "ref1", "label": "Reference reading", "unit": "mGy" } ] } }
      ]
    }
  ]
}
```

The example is schema-valid, and in P1 passes the structure checks (the test's `applies` line is read and written from step P2; in P1 the same example without that line is the fixture, §9 and Index §10; its formulas are checked from P2); the validator gives it, from P2, the warnings W509 (page `extra` is read by no formula) and W510 (`temp` and `ref1` are read by no formula).

`abs` takes one number, not a list (`FormulaFunctions.cs:15`, `FormulaEvaluator.cs:573`), so the
per-row absolute error is a calculated column, `abserr`, and the test takes the worst of it with
`max`. That checks each row's `abs(error)` against 5 %, which a signed `max`/`min` pair would not.

A test whose only data is a page has `"inputs": []`. Today's reader refuses an empty `inputs`
("At least one input is required", `SuiteJson.cs:582`); schema 4 accepts `[]` when the definition
has `pages`, and the validator then raises **S417** (from P2; S425 blocks publishing until then) for a test with no inputs whose formula, limits
and `applies` read no page variable. Older definitions have no `pages`, so their behaviour is unchanged.

**Reader and writer.** `SuiteJson` reads schema 1, 2, 3 and 4 and writes 4 (`SuiteJson.cs:49`; `:282`
refuses a file whose schema is above the current one, so an older build refuses a schema-4 file with
its existing message, which is intended). Unknown properties are checked in **one place**: the reader's `Known(JsonObject, path, params string[] allowed)` (`SuiteJson.cs:395`), which each object reader calls with its own list. The writer (`:170-190` test properties, `:231` ops, `:153` layers) has no such lists; it emits what the model holds. Step P1 changes: the test reader (`SuiteJson.cs:582`, "At least one input is required") accepts an empty `inputs` when the definition has `pages`; the definition list at `:507` gains `"pages"`; step P2 adds `"applies"` to the test list at `:556`; a new `Pages(…)` reader with its own `Known` list for each of page, table, rows, import, column and page cell; the op list at `:764` gains `"page"`, and `Op(…)` (`:762-780`) accepts `addPage`, `patchPage` and `removePage` (its "Must be add, replace, remove or patch" message and the required-property checks extend: `patchPage` and `removePage` need `id`, `addPage` needs `page`, `patchPage` needs `set`); `OverrideOp` gains `Page`; the writer gets the matching emitters. These `Known` lists are also what the schema test compares (`SuiteJsonPropertyTests.cs:9`), so the JSON Schema file changes with them.

**Published rows are never rewritten.** As in Stage C §1: a published version with schema 1–3 keeps
its stored text and its content hash; the upgrade to the schema-4 object model happens in memory
(`Pages` is an empty list), and its export: S§7.2. A schema-4 version hashes its stored text like any other (Stage A §5). A
new draft made from an old version is written as schema 4 (identical apart from `schemaVersion`).

**JSON Schema file.** `docs/specs/olympus-suite.schema.json` gains the rows above: a `pages` array
under the root; `$defs` `page`, `pageTable`, `pageColumn`, `pageRows`, `pageImport`, `pageCell`; the ops `patchPage`, `addPage` and `removePage` in the layer ops, (and in P2 the test property `applies`); `schemaVersion` accepts 1–4; `additionalProperties: false` on each
new object. `SuiteJsonPropertyTests` (`:9`) checks the schema file against the reader's property lists and is extended for the rows above; a new test validates the example in this section and every seeded definition against the file.

### 2.1 Override layers: patch, add and remove input pages

Board decisions P-Q5 and P-Q13. A layer (make, or make + model; Stage A §3) gets three new ops beside
Stage A §3.1's `add`, `replace`, `remove` and `patch`:

| Op | Shape | Effect |
|---|---|---|
| `patchPage` | `{ "op": "patchPage", "id": "<pageId>", "set": { … } }` | Field-level change of an input page that exists in the scope, below |
| `addPage` | `{ "op": "addPage", "page": { …full page… } }` | Adds a page for this scope; its id must never have existed in the scope resolved so far, even if an earlier layer removed it (S424): a removed id can't be re-added, so no stored copy of a removed page is ever read as another page |
| `removePage` | `{ "op": "removePage", "id": "<pageId>" }` | Leaves the page out for this scope |

**Granularity of `patchPage`: by id, down to the column.** The patch is a JSON Merge Patch
(RFC 7396) over the page with Stage A's keyed-by-id rule extended one level at a time:

* `tables`, a table's `columns`, and `cells` are **objects keyed by id** in a patch, as `inputs` is for a
  test patch (Stage A §3.1): an entry merges into the existing table, column or page cell; a new id
  adds it (a table must come with `rows` and `columns`: S421; a column or cell with the fields its kind requires in §2, which the scope's whole-page check reports as S415 or S422); `null` removes it. Optional `tableOrder`, `columnOrder` (per table) and `cellOrder`
  arrays reorder, as `inputOrder` does.
* A **scalar** replaces that property; objects merge recursively (`rows: { "maxRows": 80 }` keeps
  `labels`).
* An **array without ids** is replaced whole, as Stage A does for `equipment` and `walkthrough.steps`:
  `rows.labels`, `defaults`, `demo`, `items`, `statColumns`, `import.columns[…]` lists.
* `id` of a page, table, column or page cell, a page's `test`, a column's or page cell's `kind` and a table's
  `rows.mode` **can't be patched** (S420): they are identity. To change a kind, remove the column
  and add a new one under a new id.

**An added page may be owned by a base test.** `addPage` with `test` set may name any test that exists in the scope, whether it is a base test or one the layer adds (S416 only requires that it exists in the scope and isn't a checklist); the page then belongs to that test in this scope only, and F221 applies as usual.

**Why this granularity.** Every layer exists to say "this make uses different techniques": change
the row labels and the set values, add or drop an exposure column. Keyed ids make that a few lines,
and a later base edit to an untouched column still reaches the layer's units. Replacing the whole
page per layer would copy every column into every layer and freeze them against base fixes; replacing
whole tables is the same, one level down. Arrays with no ids are replaced whole because there is
nothing to key on, which is also Stage A's rule. Row labels and the per-row arrays are parallel, so a
patch that changes `rows.labels` should change the affected `defaults` (a wrong length is S415) and `demo` (a shorter `demo` is valid: no error) in the same patch;
the resolved page is validated as a whole (S415 for a length mismatch), as Stage A validates every
scope as a whole suite. A page that is wanted whole for one make is `removePage` plus `addPage` under a
new id, or simply `addPage` of a page the base lacks.

**Resolution and order.** `SuiteResolver.ResolveLayers` applies the make layer, then the model layer
on top of it. Within a layer, test ops and page ops touch different lists (`Tests`, `Pages`) and each
list's ops are applied in the order listed; because the resolved scope is validated **as a whole**
afterwards, a layer's test ops are applied first and then its page ops (so a `removePage` of a page owned by a test the same layer removes sees that test already gone: S418), and otherwise the order between a page op and a test op doesn't matter (a layer may `add` a test that
reads a page the same layer `addPage`s, or `remove` a test and the page it owned). The model layer sees
the pages the make layer added or patched and may patch or remove them; it can't `addPage` an id the
make layer already added (S424). S418, S424 and S416 are checked at validation, where no unit is known, on the scope after the layer's ops **including** the drop of owned pages of tests the layer `remove`s, but **before** any `when` is applied, treating every `when` outcome as possible. `ApplyConditions` runs later, at resolve time for a unit, and drops the owned pages of tests that `when` leaves out; that drop raises no code. §9 pins both (`ApplyConditions`: `SuiteResolver.cs:52`; `Resolve`: `:35`). In both cases the owned pages of a left-out test leave with it; no stored data is involved.

`patchPage` goes through `MergePages(pagesJson, id, set)`, modelled on `MergeInputs`
(`SuiteResolver.cs:270-328`): base `tables`, `columns` and `cells` are arrays of objects with ids while a
patch keys them by id, so `MergePages` is its own function and special-cases them (the generic
`Merge` would replace an array by the patch's object); it finds each item by id and calls `Merge`
only for the item's own scalar and object properties. `addPage` appends a deep copy of the page (after
the id check); `removePage` removes it. `ResolvedSuite` gains `Pages`.

**Tests that read a page the scope no longer has.** A layer that removes a page leaves every formula
that reads it unresolved in that scope, and **F218** (§3.5, delivered with the formulas in P2) reports it ("Unknown page
item {data.kvpRun.…}: the page was removed by layer 'Acme'") on each reader in that scope, prefixed with the scope. A test the same layer `remove`s is no longer a reader; a `replace`d test's replacement is checked like any other, so it can't read the removed page either. This is an **error**: publish is blocked
(Stage B §10: the draft still saves). No code beyond F218 is needed. If such a definition were ever
resolved at run time (it can't be published), the evaluator gives the existing E300 "Unknown
variable" and the test is Incomplete; resolving never throws. Pages a removed test owned simply
leave with it, with no error.

**Validation** (draft save, and publish; scope-prefixed as in Stage A §3.2):

| Code | Kind | When |
|---|---|---|
| S418 | error | `patchPage` or `removePage` names a page, table, column or page cell that doesn't exist in the scope resolved so far (including a page owned by a test this layer removed), or a `tableOrder`, `columnOrder` or `cellOrder` entry naming an id that doesn't exist |
| S419 | error | two page ops for one page id in one layer, in any combination (two `addPage` with one id, or a `removePage` and an `addPage` of one id, are S419, not S424: to replace a page a layer removes it and adds one under a **new** id) |
| S420 | error | the patch changes an identity (`id`, `test`, a column's or page cell's `kind`, `rows.mode`) or names a property that doesn't exist in §2 at all (a property that exists but is wrong for the kind, such as `formula` on a reading column, is found on the resolved page as S415 or S422, not S420) |
| S421 | error | the patch adds a table without `rows` or `columns` (a column or page cell the patch adds that lacks what its kind needs is reported by the scope's whole-page check as S415 or S422, one code per condition) |
| S424 | error | `addPage` names an id that exists in, or was removed from, the scope resolved so far (the base or an earlier layer) |

A resolved page that is invalid in its scope reports the page codes (S415, S416, S422, F218–F227, F209)
prefixed with the scope; S416 is checked in every scope (an added page whose `test` isn't in the scope
is S416 there; an owning test removed by the layer takes the page with it and is not S416). A patch
that makes a formula read a removed column is F218 in that scope. Warning W512 (§3.5) applies per scope.

**Stored values and ids.** A session stamps the layer keys (Stage A §6 step 4) and resolves through
them forever, so the keys a session stores always name ids of the page as that scope resolved it.
Ids can't be patched, so a layer never renames data; a column or page a layer removes simply doesn't
exist for that make. Values stored under a key the resolved page lacks (a retest on a unit of another
make, a hand-edited file) are shown read-only as in S§6.2 and not copied by Fill From Previous.

**Diff.** `SuiteDiff` reports a layer's page ops per page and per keyed child (S§7.3). **Editor:** E§4.5.


## 3. Formulas

Page data is read through formula variables of a new family, `data`, and the existing list
functions and properties. No new function is needed: that is the point of the design.

### 3.1 Naming

| What | Formula variable | Value |
|---|---|---|
| A page cell | `{data.<page>.<cell>}` | a number |
| One cell of a table | `{data.<page>.<table>.<column>.<n>}` | a number for a reading or calculated column, text for a choice cell (§3.6); `n` is the 1-based row position (as `{x.3}`) |
| The highest used position | `{data.<page>.<table>.rows}` | a number: the highest row position of a **used** row (E316 trigger: §1) |
| A whole column | `{data.<page>.<table>.<column>}` | a **list** of the column's values in the used rows |
| One row | `{data.<page>.<table>.r<n>}` | a list of the row's values over the table's `statColumns` (errors: §1) |
| A row statistic | `{data.<page>.<table>.r<n>.<stat>}` | a number (§3.3) |

Reading and calculated columns can be named every way in this table. A choice column can be named only as a single cell (`{data.<page>.<table>.<column>.<n>}`, or `{<column>}` inside a calculated column of its table) and only compared with `=` or `!=` to a `"text"` literal (§3.6); a text column can't be named (F223).

* The root `data` is reserved: an input or constant with id `data` is S414 in a schema-4 suite that
  has pages. A suite without `pages` reads `{data}` exactly as before.
* A column list feeds the existing list functions: `mean({data.kvpRun.exposures.kv1})`,
  `sd(…)`, `max(…)`, `min(…)`, `count(…)`, `median(…)`, `cov(…)`, `percenterror(list, list)`,
  `linearity(list, list)` (Stage B §2.2). The list holds the values of the used rows; a used row whose cell **in the column read** is empty is **E315**, never skipped (empty cells in columns the formula doesn't read are not an error, §1); a calculated
  column holds, for each used row, its value or the error of its formula there (E302 and the like), and reading the list is E317 for the first row that failed.
* An index in `{…<column>.<n>}` is the row **position**, not the place among used rows. In a fixed
  table the validator checks it against the label count, in an open table against `maxRows` (F219). At evaluation a position whose row is
  not used is **E318** (E316 comes first, §1), and a used row with an empty reading cell is E315, so a gap in an open table
  (E§5.4) is never skipped by an index. (Choice reads: §3.6.)
* `{data.<page>.<table>.rows}` is the highest row position of a used row (gaps count);
  `count({data.<page>.<table>.<column>})` is the number of **used rows** (it counts rows, not values, so it never raises E315; **`count` never raises E315 or E317 anywhere** (it counts used rows even when some calculated cells failed): of a column list it is the number of used rows, of a row list or as `.count` the number of `statColumns`; E316 trigger: §1). They differ exactly when there
  is a gap. Use `rows` only as the bound of an index sum; use `count` when a quantity of rows is meant.
* Inside a sum or product the bound index is a row position:
  `sum_(i=1)^({data.p.t.rows}) {data.p.t.col.i}`. With a gap this is E318, by design; list functions
  (`mean`, `sd`, `count`) ignore gaps between rows (but `mean`, `sd` and the other value-reading functions still raise E315 for an empty cell of the column in a used row) and are the idiom for tables that can have them. (Stage B's
  "`n` = reading count of the first multi-reading input" is unchanged and does not apply to pages:
  `n` must be spelled out: a bare `n` in a page formula is **F226**.)

### 3.2 Calculated columns and cells

A calculated column's formula is evaluated once per used row; a calculated cell's once. Allowed
variables (any other family is F222; a text column, or a choice column used otherwise than §3.6 allows, is F223):

* `{<column>}`: the value in this row of another **reading or calculated** column of the same table, or of a **choice** column of it in a comparison (§3.6).
* `{row.mean}`, `{row.sd}`, `{row.cov}`, `{row.min}`, `{row.max}`, `{row.count}`, `{row.sum}`,
  `{row.median}`, `{row.range}`, `{row.average}` (= mean): the statistics of this row (§3.3); `{row.n}`: this row's
  1-based position. `row.` is valid only in a calculated column (F220). The formula parser has an opt-in **`rowVariables`** parse flag (P-Q26): `{row.…}` is accepted only where the caller sets it, that is, when parsing a calculated column; everywhere else (tests, limits, `applies`, page cells) it is F220.
* `{data.…}` of any reading or calculated column, page cell or row of this or another input page (a choice column only as §3.6 allows; a text column is F223, not F222).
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
stored at all (S§6).

**A comparison as the whole formula (board decision, 2026-11-10).** A comparison (`=` or `!=`, §3.6) may be the **whole** formula of a calculated column, and gives a yes/no (**boolean**) value per used row; a calculated cell is the same. Yes/no calculated columns and page cells evaluate for display even when no formula reads them (user decision, 2026-11-10). Such a **boolean column** shows as the words Yes / No (E§5.5, E§7.1) and is only for display and the record: it can't be used in arithmetic, in a statistic (mean, sum, SD, min, max, median, range, `count`, over it or as `{row.…}`), in a list function, in a limit or as an operand of another comparison, in any formula; naming it there is **F227** (§3.5). A boolean column holds no number, so the numeric rules of this part (rounding, `decimals`, E315 and E317 for a value read) never apply to it; `decimals` and `unit` have no effect on it.

### 3.3 Row statistics

Over the table's `statColumns` (default: every reading column) of one **used** row; a row list read by `mean`, `sd` and the other value-reading functions follows the same E315 rule. An empty cell among the `statColumns` of a used row is E315 (every statistic except `.count` reads them all), so a statistic never silently changes its sample size. `r<n>` of a row
that is not used is E318 in a table that has used rows (a row with no readings has no statistics, not zeros), and E316 in a table that has none (§1); `{row.…}` is only
evaluated for used rows.

| Property | Meaning | Needs |
|---|---|---|
| `.mean` (also `.average`) | arithmetic mean | 1 value |
| `.sd` | sample standard deviation | 2 values (E304 otherwise, the existing code) |
| `.cov` | coefficient of variation, `sd / mean`; on screen **CV** | 2 values; mean ≠ 0 (E302) |
| `.min`, `.max` | extremes | 1 value |
| `.count` | the number of `statColumns` of the row | it counts columns, not values (the `count` rule is in §1); kept so formulas read like input properties |
| `.sum`, `.median` | as the input properties of Stage B §2.2 | 1 value |
| `.range` | `max − min` | 1 value |

These are the names Stage B §2.2 gives to the input properties, so one name means one thing. Names
**reserved for column ids** (S415): `rows`, `mean`, `average`, `sd`, `cov`, `min`, `max`, `count`,
`sum`, `median`, `range`, `first`, `last`, `worst`, `n`, `row`, and any `r` followed by digits. (`.first`, `.last` and `.worst` of Stage B §2.2 are not offered on rows: the order of columns is not a reading order, and `worst` needs a target.)

### 3.4 Engine changes

| Where | Change |
|---|---|
| `VariableKind` (FormulaAst) | `Data` and `Row` |
| `FormulaScope.cs:122` | `Pages`: page id → `PageSlots` (page cells, each table's rows × columns with reading values text-parsed, calculated values filled by `PageEvaluator`, the `statColumns`); `FormulaScope.Row` set while one calculated-column row is evaluated. Choice cells are in `PageSlots` as text; text columns are not. |
| `FormulaValidator.cs:134` (`ListFunctions`) | unchanged: a `data` list variable is a list value like `{x}` of a multi-reading input |
| `FormulaValidator.cs:585` (`ValidateTests`) | takes the resolved `pages`; checks names (F218–F227); the owned-page rule (F221) |
| `FormulaEvaluator.cs:153` (`Variable`; `:515` is the big-operator index check, unchanged) | evaluates `Data` and `Row` variables (E314–E320) and the text comparison of a choice cell |
| `SuiteTestEvaluator` | evaluates a test's `applies` first (§3.6): false = Not performed (E320; propagation: §3.5) |
| `SuiteDependencyGraph` | nodes for calculated columns and cells; test → page edges; cycle = F209 |
| `PageEvaluator` (new, `Models/Testing/Suites/Formulas/`) | evaluates all calculated columns and cells of a page in dependency order, once per change, giving each cell a value or a `FormulaError`; used by the dialog (live) and by `SuiteTestEvaluator` |
| `FormulaEditorModel` / `ValidationContext` | completion and highlighting know pages, tables, reading and calculated columns, page cells and row properties (choice cells for comparisons; not text columns) |
| `FormulaTypesetter` | a `data` variable prints its column or page cell **symbol** (else the id, upright); `{row.mean}` prints as an overline; `{data.p.t.col.3}` as the symbol with subscript 3 |

### 3.5 Error codes

Checked against the four stage specs and the code (`F` to F217, `E` to E313, `S` to S413, `W` to W508,
`R` 600–607, `I` 506 are taken); the numbers below are the next unused ones in each series.

| Code | When | Message (example) |
|---|---|---|
| F218 | validate | `Unknown page item {data.kvpRun.exposure.kv1} — did you mean exposures?` (also an unknown row property, or an item the scope's layer removed: the message says which) |
| F219 | validate | `{data.kvpRun.exposures.kv1.7}: the table "Exposures" has 4 row labels` (an open table is checked against `maxRows`) |
| F220 | validate | `{row.mean} can only be used in a calculated column` |
| F221 | validate | `'kvpRun' belongs to 'kvpAccuracy'; 'hvl' can't read it` |
| F222 | validate | `A page formula can only use {data.…}, {row.…}, columns of its own table, {const.…} and {unit.…}` |
| F223 | validate (one code, two messages; it supersedes Stage B §2.3's F212 for a choice or text table cell, while F212 stays for every other type mismatch) | `"Notes" is a text column and can't be used in a formula`; or `"Filter" is a choice column: it can only be compared with = or != to a "text" literal` (a choice cell in arithmetic, a list function, `<`, or as a whole column) |
| F224 | validate | `"Ag" is not an item of "Filter"` (a literal compared with a choice cell); or `"Filter" can only be compared with an item of its list, not with 5` (a choice cell compared with a number or another variable) |
| F225 | validate | `applies can only use choice cells, {unit.…} and {const.…}` (any other family; a text column is F223 here as everywhere) |
| F226 | validate | `n has no meaning in a page formula; write the number or count({…})` |
| F227 | validate | `"Matches" is a yes/no column and can't be used in a formula` (a calculated column whose whole formula is a comparison, §3.2, named in arithmetic, a statistic, a list function, a limit, `cases` or another comparison, or as a whole column list) |
| E314 | evaluate | `"Room temperature" is empty` (when read, §1) |
| E315 | evaluate | `Row 3 of "Exposures": "Exposure 2" is empty` (when read, §1) |
| E316 | evaluate | `No rows entered in "Exposures"` (when referenced in a read formula, §1) |
| E317 | evaluate | `"Error", row 2, couldn't be calculated: Division by zero` (one error with several display places, stated once here: the failed calculated cell shows its own code, E302, E315 and the like; a calculated column or calculated page cell that reads it, and the test that reads any of them, shows E317 naming the failed cell and its code; a calculated page cell has no row, so its message names the cell only) |
| E318 | evaluate | `Row 3 of "Exposures" has no readings entered` (when referenced in a read formula; the E316/E318 precedence is in §1) |
| E319 | evaluate | `"Filter", row 2, is not chosen` (a choice cell with no entry and no default, when read, §1) |
| E320 | evaluate | `Not applicable: "Filter" is "None"` (the test's `applies` is false; the test stays listed as Not performed, board decision P-Q20) |
| S414 | suite | `'data' is reserved when a suite has input pages` |
| S415 | suite | page structure: more than 10 tables or 50 page cells in a page, more than 20 input pages in a scope (the base, or a layer whose `addPage` would exceed it), a page with no table and no page cell, a table with no reading column, duplicate ids, a reserved column id, a count out of range, `decimals` out of range on a calculated column or calculated page cell, `start` above `maxRows`, `start` or `maxRows` on a fixed table, `decimals` on a reading column or a reading page cell, `demo` on a calculated column or a calculated page cell, `items` on a reading or calculated column, a property of §2 on the wrong kind of a **reading or calculated** column or a page cell (the same on a choice or text column is S422), also in a layer patch, found on the resolved page, `formula` on a reading column or none on a calculated one, `defaults` on an open table or a calculated column, a wrong `defaults` length, a `demo` longer than the rows or `maxRows`, `statColumns` naming a missing or non-reading column or empty, `rowLabel` on an open table, `labels` on an open table |
| S416 | suite | `Page 'kvpRun' belongs to 'hvl', which isn't in this suite` (or is a checklist); checked in every scope |
| S417 | suite | `'kvpAccuracy' has no inputs and reads no input page` |
| S418–S421, S424 | suite | defined in §2.1 only; not restated here |
| S422 | suite | choice or text column structure (one code per condition: a property that is wrong for a choice or text column is S422; one that is wrong for a reading or calculated column or a page cell is S415): `items` missing, empty, longer than 50, an item empty or over 60 characters, two items equal after normalisation (trim, collapse inner spaces, ignore case), a `defaults` or `demo` entry not in `items`, a text default over 1,000 characters, text defaults or `demo` taking one table over 100,000 characters in all (the same cap is enforced at entry by refusing the text with a toast), any of `formula`, `decimals`, `unit`, `symbol` (a value out of range included) or, on a text column, `items` |
| S425 | suite | transitional publish guard: the code and its message are defined here (error at publish, never on save); the steps in which it fires are defined in Index §10. |
| S423 | suite | meter-file mapping (E§5.6): `import.columns` names a missing or calculated column, one header under two columns, `rowHeader` on an open table, `skipRows` out of range |
| W509 | suite | `Page 'kvpRun' isn't read by any formula` (a page is read when a test's formula, limit or `applies` reads one of its items, directly or through the calculated columns and cells that it reads; W509 and W511 are computed on the base and on each scope before any `when` is applied, treating every `when` outcome as possible) |
| W510 | suite | `Cell "Room temperature" isn't read by any formula` (W510's own wording, stated once here: no formula **reads a value** of the reading column or page cell (a "value read", §1), where `count` and `.count` are row references, not value reads, so a column read only by them is warned; an unread calculated column or calculated page cell, such as `cv` in the example, is display only and is never warned about, and a reading column read only by an unread calculated column counts as unread; a column in `statColumns` counts as read only when a row statistic other than `.count` is read by a formula that is itself read (a calculated column that uses `{row.mean}` but is display-only does not make it read; `{row.n}` and `.count` read no values)) |
| W511 | suite | `Page 'shared1' is read by only one test; make it that test's own page?` (shared pages only: an owned page is read by its owner alone, F221) |
| W512 | suite | `Choice column "Filter" lost the item "Al" that the published version has` (also an item changed in place; stored values keep the old text, S§6.2) |

**W509 versus W510:** W509 counts any reference to a page (a page referenced only by `count` is silent under W509); W510 counts only value reads, so that page's reading column is warned under W510.

All **structure codes** (every S4xx, whose message names the cause) give one code per kind of structure, and the message says which rule was broken. "One code per condition" elsewhere in this spec means that no condition is reported by two codes.

E314–E319 make the test **Incomplete** (Stage B §2.3 rule for E308–E310). E320 makes it **Not performed**. **Evaluation result (stated here only, P-Q26):** when `applies` is false the evaluation result carries a **`NotApplicable`** flag and a **`Notice`**; the test list and the report still show the test as Not performed with the reason (E320). Stage B §2.3 says E311 "propagates exactly like E307"; this spec gives E320 the same propagation as E307: a test that reads the result of an E320 test gets E307 ("Not performed: needs "X", which was not performed"). E311 keeps its Stage B meaning: it is on the **reader** of a test that `when` or a layer left out of the suite ("…which doesn't apply to this unit", Stage B §2.3 and E§5). A limit or formula
reading a row statistic with too few values uses the existing E304; division by zero in a calculated
column is E302 where the cell is read (§1; a display-only cell shows blank) and E317 in the test that reads it.

### 3.6 Choice and text columns in formulas and conditions

Board decisions P-Q6 and P-Q14. Stage B §2.2 allows text in a formula only as a `cases` label or
compared with a text unit attribute, and Stage B §5 compares text with `=` or `!=` against a
`"text"` literal, case-insensitively. A choice cell follows Stage B §5 and additionally trims and collapses inner spaces (the normal form of the `items` in §2).

* **Text columns** have no formula variable at all: naming one is **F223**, naming the column and
  that it is a text column. They are for the record only.
* **Choice variable.** One cell of a choice column is `{data.<page>.<table>.<column>.<n>}` (row `n`,
  1-based, as a numeric cell), or `{<column>}` inside a calculated column of the same table (this
  row). Its value is **text**.
* **Allowed uses**, all `=` or `!=` against a `"text"` literal (compared in the normalised form: trimmed, inner spaces collapsed, ignoring case): in a test's
  `applies` condition (below); in the condition of a `cases(…)` in a test formula, in `limits.min`,
  `limits.max` and `limits.pass` (so a limit can depend on a filter:
  `cases(5 "if" {data.p.t.filter.1} = "None", 7 "otherwise")`), and in the formula of a calculated
  column or page cell. Anything else (arithmetic, a list function, `<` or `>`, the whole column as a list) is **F223**, decided first by the operator or function (`{filter.1} < 5` is F223).
  A comparison with a number or another variable, or with a literal that is not an item
  of the column's `items` in that scope, is **F224**, only for `=` / `!=` (`{filter.1} = 5` is F224) (checked again per layer scope, because a layer may
  patch `items`).
* **Not in `when`.** The static condition `when` (Stage B §5) is evaluated when the session is
  created, before any reading exists, and stays over `{unit.…}` and `{const.…}` only (F216).
* **`applies`** (new test property, §2): a boolean formula over choice cells, `{unit.…}` and
  `{const.…}` (a reading or calculated cell, `{test.…}` or any other family is **F225**; a text column is F223 here as everywhere), evaluated live in the testing dialog by
  `SuiteTestEvaluator` before the test's own formula. **True**: the test is normal. **False**: the
  test is **Not performed** with **E320** ("Not applicable: "Filter" is "None""), which does not count
  against a pass (propagation to readers of its result: §3.5); its owned pages stay visible and editable (S§6.2a); a test marked Not performed by the physicist is not evaluated for `applies` (the mark takes precedence); its card stays listed and shows
  the reason (unlike `when`, which removes the test). The condition is re-evaluated on every entry
  change, so choosing the filter switches the test.
* **A choice cell's value (one rule).** A choice cell's value is its stored pick if there is one, else the entry for its row in the column's own `defaults` if the column has one, else empty. This is independent of whether the row is used: a pick is stored and read at once, a displayed default is the value every choice read sees (so a displayed "None" never runs a test that `!= "None"` would exclude), and clearing a defaulted cell restores its default, so a defaulted cell is never empty. Choice reads are therefore never subject to E316 or E318.
* **Text columns follow the same value rule** as choice columns (stored entry, else the row's default, else empty), but are never read by a formula.
* **Empty cell.** `applies` never ends in an error: a failure to evaluate it keeps the test with a notice, and a false `applies` is not a failure: it is the Not-performed result, an E-series code (E320). In `applies`, a choice cell with no pick and no default **keeps the test** and shows the notice "'<test>' applies because "Filter" isn't chosen yet." (Stage B §5's rule for a missing value in a condition). The same cell in a formula, limit or calculated column is **E319** and the test is Incomplete (Stage B §5's rule for a missing value in a formula or limit).
* **A value not in the list.** A **stored** value that is no longer an item (removed in a later version, S§6.2) is compared by its stored text, so it equals a literal that spells it and nothing else; it is only marked "not in list" in the entry. A **formula** that names a removed item as a literal is different: it is F224 when the version that removed the item is validated (literals are checked against the scope's current items), so a condition can't silently outlive its item.
* The dependency graph gets the usual test → page edge. `applies` may read the test's own page.

A choice or text value never reaches arithmetic, so no numeric evaluate-time code exists for them.


## 7. Validation (this part holds §7.4)

### 7.4 Validation at publish

The codes are defined once: F, E, S and W codes in §3.5, the layer page ops S418–S421 and S424 in §2.1, the transitional S425 in §3.5. F209 (a cycle among calculated columns and cells; a page never reads a test, so no test is in a cycle through a page) is described in §3.2.

The publish codes table of Stage C §5 (S410–S412) is unchanged; these codes are added to the same
list and the same Problems strip. `SuiteValidator.cs:19`, `:48` calls the page checks after the test
checks, for the base and for every scope. A draft with problems always saves (Stage B §10). Publish
is blocked by errors only.


## 8. Access and audit (this part holds §8.1)

### 8.1 Access and audit

* Writing a suite (pages and layer patches included) needs `ClientAccess.EnsureAdministrator`;
  entering readings and importing a meter file needs what entering readings needs (physicists,
  administrators); clients see only the report. View Suite shows pages read-only to physicists.
* Audit: unchanged entities. The publish entry's diff summary (`SuiteDiff.Summary()`) includes the
  pages section. Reading entry and meter-file import are not audited separately, as today.


## 9. Tests (rows for this part)

Every step: 0 errors, 0 warnings, the whole suite green (CLAUDE.md §0a). The step in brackets after each row's name is the one of Index §10 that writes its tests. This file holds only the rows for the rules it owns.

| Area | Tests |
|---|---|
| Model and JSON (P1) | S425 raised on publish and not on save; round trip of the §2 example without its `applies` line; old schema 1, 2, 3 text reads unchanged and hashes unchanged; unknown property under `pages` is an error; every limit (counts, ranges, ids); S414–S416, S422, S423, S424 raised and not raised; the reader's `Known(…)` lists accept `pages` and the three page ops and refuse a misspelling of each, and in P1 refuse `applies`; the example and all seeded definitions validate against the JSON Schema file; `SchemaTwoTests`, `SchemaThreeTests` and `SuiteJsonPropertyTests` updated (§1.1): current is 4, "newer" is 5 |
| Page ids (P1, P2) | `PageIdAcceptsUnderscore` and `PageIdAcceptsCapitalFirstLetter` (`Kvp_Run`, `KvpRun`, `_kvp` refused, `1kvp` refused; a test or input id keeps `^[a-z][A-Za-z0-9]*`); `PageKeyWithUnderscoreAndCapital` round-trips the keys of S§6.1 (P1); `FormulaDataVariableWithUnderscoreAndCapital` parses and evaluates `{data.Kvp_Run.Exposures.kv1.2}` (P2); the diff of S§7.3 matches such ids by id |
| S425 removal (P5) | S425 is not raised in a P5 build: a suite with pages, layer page ops and `applies` publishes; before P5 each of them is refused at publish and still saves as a draft |
| Model and JSON, `applies` (P2) | round trip of the full §2 example; `applies` accepted, written and refused again if misspelled; schema file row; S425 for `applies` (P2 to P4) |
| Reader/writer (P1) | a test with `inputs: []` is accepted when the definition has `pages` and refused when it has none; schema above 4 refused; a published schema-3 row isn't rewritten by a read; an unchanged draft made from an old version writes schema 4 |
| Layers (P1) | `addPage` and `removePage` resolve (add, remove, make then model order, a model layer patching a make-layer page, S424 for a repeated id); a removed owning test takes its page without S416; `patchPage` resolves: keyed table, column and cell merge, add, remove, reorder; whole-array replace of `labels`, `defaults`, `items`; `MergePages` on arrays of base objects; identity patch refused (S420); S418, S419, S421; length mismatch after a `labels` patch is S415 in scope; make then model layer order; a layer's `remove` of an owning test leaves S416 quiet and S418 on a patch of its page; a `patchPage` or `removePage` on a page owned by a test that `when` would leave out passes validation (no S418, no S416) and, at resolve for a unit where `when` is false, the page is dropped without a code; left-out test drops its owned page; a session stamped with a layer resolves the same pages later |
| Layers and formulas (P2) | readers of a removed page, and a formula reading a column a patch removed, are F218 in that scope; the evaluator gives E300 without throwing |
| Formulas (P2) | a choice cell in arithmetic is F223, not F212, and other type mismatches stay F212; each form of §3.1 evaluates; list functions over a column; `{row.…}` properties; each of F218–F227, E314–E320, S417, W509–W511 raised and not raised; F227 for a yes/no column in arithmetic, a statistic, a list function, a limit, `cases` and another comparison, and a yes/no column that is the whole column formula is accepted; F223 for a choice and for a text column, by column, by index and as `{col}` in a calculated column; completion omits them; cycle through two columns = F209; `data` input id in a suite without pages still works |
| `PageEvaluator` (P2) | `count` of a column list or row list raises no E315 or E317 and is E316 with no used row; calculated column per used row; open table with a gap (E318 by index, fine by list); fixed and open row counts; an empty cell that a formula reads in a used row = E315, and an empty cell nothing reads is no error; no used row = E316 before any E318 (a row statistic, `rows`, a column list and a cell index of an empty table), an unused position in a table with used rows = E318; calculated error propagates as E317; full-precision downstream, rounded display; choice and text values ignored; a page of 10 tables of 100 × 20 within a time budget |
| Applies result and `rowVariables` (P2) | a false `applies` gives an evaluation result with `NotApplicable` true and a `Notice`, and the test is listed Not performed with E320; a true `applies` has neither; `{row.mean}` parses with `rowVariables` set and is F220 without it (a test formula, a limit, `applies`, a page cell) |
| Typesetting and completion (P2) | a `data` variable typesets as its column or page cell symbol, `{row.mean}` as an overline, `{…col.3}` with subscript 3; completion lists pages, tables, reading and calculated columns, page cells, choice cells (for comparisons) and row properties, and never a text column |
| Choice and text, definition (P1) | items validation (empty, duplicate after normalisation such as "None" and " none", default not in list, over limits, 1,000-character text, the 100,000-character table cap); W512 |
| Choice conditions (P2) | a defaulted choice cell reads its default whether or not its row is used and `!= "None"` excludes the test while "None" shows; a pick is read at once and stored regardless of row use; clearing a defaulted cell restores the default; a choice cell with no pick and no default: `applies` keeps the test with the notice, a formula gets E319; choice reads never raise E316 or E318; `applies` true, false (E320, Not performed, dependent gets E307), empty cell (kept with notice), a not-in-list value; a choice in `cases` of a limit and of a test formula and of a calculated column; E319 for an empty choice in a formula; F223 for arithmetic, a list function, `<` and a whole column, and for any text column; F224 for a literal that is not an item and for a comparison with a number; F225 for `applies` over a reading cell, and F223 (not F225) for a text column in `applies`; `when` still refuses a choice (F216) |

## Agreement with Stages B, C, D

| Sentence (stage, section) | Here |
|---|---|
| B §3: keys `<id>#n`, 1-based; `<id>:target` | **Kept.** Page keys are a separate family (`@…#n`) that can't collide. |
| B §3: `"n"` = the highest filled index; an empty reading below it is E301 | **Kept** for inputs. For open tables the value of `rows` is the highest *used* position (§1; a row holding only a choice or text value is displayed but not used, P-Q16); an empty reading that a formula reads in a used row is the new E315, not E301. |
| B §3: dialog readings are numeric boxes; "Fill From Previous" and Start from last key on (test id, input id, index) | **Kept, extended**: pages use (test id, page id, table id, column id, row index). |
| B §8.4: `TestLibrary.Definition` is one test, schema as Stage B §7 | **Extended**: unchanged for a test without owned pages; a schema-4 wrapper `{ test, pages }` for one that owns pages (S§7.2a). |
| B §3: Enter moves to the next reading, then the next input | **Changed for page cells**: in a table, Enter moves to the cell below (Shift+Enter above), Tab moves right; inputs keep Stage B's Enter (E§5.2). |
| B §3: the report prints readings comma-separated with the mean | **Kept** for inputs; pages print as tables (`showPages`). |
| B §3: a fixed-count input gets that many demo readings | **Kept**; pages get E§6.3's rule. |
| B §3: meter file import fills the first empty reading of the matching input | **Kept** for inputs; tables get their own import (E§5.6). |
| B §7: schema 2 property table; unknown properties are errors | **Kept**: same table form, same strictness, for schema 4. |
| B §2.2: `n` is the reading count of the first multi-reading input | **Kept for inputs; not extended**: with pages `n` is spelled out (§3.1). |
| B §2.2: text only as a `cases` label or against a text unit attribute | **Extended**: a text column is not a formula variable (F223); a choice cell may be compared with `=` / `!=` to a text literal, as Stage B §5 does for unit attributes (§3.6). |
| B §2.3: type mismatches (a list where a number is needed, text in arithmetic) stay F212 | **Kept**, except that a choice or text table cell in arithmetic or a list function is F223. |
| B §2.3: E308–E310 make a test Incomplete | **Kept**; E314–E319 do the same; E320 and its propagation: §3.5. |
| B §8.2: a layer scope edits the resolved suite and the op is derived | **Kept**, extended to pages (E§4.5). |
| B §10: schema changes are additive and `SyncSchema` lists every added table and column (Stage B adds `TestLibrary`, `UserReleaseNotices` and `TestSessions.UnitAttributes`) | **Kept**: this feature adds none (S§8.2, S§8.3). |
| B §8.5: the testing dialog's cards are shared views | **Kept**: `InputPageEntryView` is shared the same way. |
| A §3.1: ops `add`, `replace`, `remove`, `patch`; `patch` is a Merge Patch, `inputs` keyed by id, other arrays replaced whole | **Kept, extended**: `patchPage` keys tables, columns and page cells by id, id-less arrays replaced whole; `addPage` and `removePage` add and remove whole pages (§2.1). |
| A §3.2: two ops on one id in a layer is an error (S402); an `add` of an existing id is an error (S403) | **Kept** for pages: S419 and S424. |
| B §5: the condition `when` is a boolean formula over `{unit.…}` and `{const.…}`, evaluated when the session is created | **Kept** (F216 unchanged). The new `applies` is a separate live condition over choice cells. |
| B §5: text is compared with `=` / `!=` against a `"text"` literal, ignoring case | **Kept, extended** to choice cells (§3.6). |
| B §5: a missing value in a condition keeps the test with a notice; in a formula or limit it is Incomplete | **Kept**: an empty choice cell does the same (notice in `applies`, E319 elsewhere). |
| B §7: `SuiteJson` reads schema 1 and 2 and writes 2; C §1: reads 1–3 and writes 3 | **Superseded**: schema 4 reads 1–4 and writes 4; each earlier statement stays true of its own stage. |
| C §1: reader accepts 1–3, writes 3 | **Changed**: accepts 1–4, writes 4. |
| C §1: published rows are never rewritten; upgrade in memory; hash over stored text | **Kept** (§2). |
| C §1: an override patch replaces `walkthrough.steps` whole | **Kept** for steps; page patches are finer, by id, justified in §2.1. |
| C §1: diff by position | **Kept for things without ids**; ids where they exist; choice items by text (S§7.3). |
| C §4: shared entry view for the dialog, designer preview and View Suite | **Kept** (E§5.1). |
| C §5: S410–S412 | **Kept**; this spec adds S414–S425, F218–F227, W509–W512. |
| C §6: `ExportEnvelope`; ZIP over 20 MB | **Kept**: pages ride in the definition; no new field. |
| D §2.1: additive columns listed in SyncSchema | **Kept**: none needed. |
| D §3.1: `readings` and `summaryTable` blocks | **Changed**: `readings` gains `showPages`; `summaryTable` unchanged. |
| D §5.2: sessions stamp the template version; retests reuse | **Kept**; Stage A §6 step 4 stamps the suite version and layer keys, which is why old sessions keep their pages. |
| A §8.1: import always creates a draft suite version; D §7.3: the same for template and release-bundle import, and a bundle matches content hashes | **Kept**. |

