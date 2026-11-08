# Versioned test suites — Stage A design spec

Date: 2026-11-08 · Status: **proposed, awaiting board approval** (OLY-2) · Stage A step 1 of 6

Stage A replaces the sample test protocols (`TestProtocols/*.json`, placeholder limits) with
versioned, administrator-defined **test suites** stored in the database: a model, a formula engine,
a version lifecycle, releases, assignment, version diff and JSON import/export, plus the minimum
admin screens to drive them. The designer UI (Stage B), walkthrough editor (C) and report designer
(D) are out of scope.

This spec is the Stage A cut of the wider design in
`docs/superpowers/specs/2026-11-07-test-suite-designer-design.md` (sub-projects S1 and S2) and of
`docs/formula-language.md`. Where Stage A narrows or departs from them it says so (§11). Nothing
here is built yet; glossary and architecture changes land with the code (§10).

> Wording: "test" means one check in a suite (kVp accuracy). The xUnit project is "unit tests".
> "Draft" is qualified every time: *Draft test session* (existing) vs *draft suite version* vs
> *draft release*.

---

## 1. Entities

| Entity | What it is | Code (proposed) | Storage |
|---|---|---|---|
| **Test suite** | The tests for one unit modality. Exactly one per modality (14). Replaces *test protocol*. | `TestSuite` | `TestSuites` |
| **Suite version** | One revision of a suite: draft, published (immutable) or retired. Holds a complete **suite definition**. | `SuiteVersion` | `TestSuiteVersions` |
| **Suite definition** | The JSON document of a version: header (name, description, equipment, general notes, constants), ordered tests, override layers. | `SuiteDefinition` | `TestSuiteVersions.Definition` |
| **Test** | One check: stable `id`, name, section, kind (`numeric` / `checklist`), inputs, formula, result unit, decimals, limits, criteria, reference, walkthrough, demo sample. | `SuiteTest` | inside the definition |
| **Input** | One reading slot of a test: `id`, label, unit, nominal (target). One reading per input in Stage A (§4.7). | `SuiteInput` | inside the test |
| **Limits** | `min` and/or `max` as numeric formulas, *or* a boolean `pass` formula. | `SuiteLimits` | inside the test |
| **Constant** | A suite-level named number (`{const.mmAlPerMmCu}`). | `SuiteConstant` | inside the definition |
| **Override layer** | Changes for one make, or one make + model, as delta ops over the base tests. | `OverrideLayer`, `OverrideOp` | inside the definition (versioned with the base) |
| **Resolved suite** | The tests a given unit actually gets: base → make layer → make + model layer. Never stored; re-derivable because versions are immutable. | `ResolvedSuite`, `SuiteResolver` | — |
| **Release** | A bundle: per modality, one published suite version, plus one report-template reference. Draft / published / retired. | `Release`, `ReleaseItem` | `Releases`, `ReleaseItems` |
| **Practice default release** | The release every user gets unless pinned. Exactly one, always published. | `ReleaseManager.DefaultRelease` | `AppSettings['DefaultReleaseID']` |
| **Pinned release** (per-user pin) | A published release assigned to one user, overriding the default. | `UserReleasePin` | `UserReleasePins` |
| **Report-template reference** | Text naming the report layout a release uses. Stage A has one value, `standard` (today's fixed PDF); Stage D adds real templates. | `Release.ReportTemplate` | `Releases.ReportTemplate` |

**Stable test ids.** A test's `id` is its identity across every version of its suite: results,
history charts, statistics, follow-ups and diffs join on it. Rules: `^[a-z][A-Za-z0-9]*$`, ≤ 40
chars, unique within the definition (case-insensitive); once a version containing it is published
the id can never be changed. Removing a test and later re-adding the same id means *the same test
returns* (the validator warns). Renaming with `previousIds` is deferred to Stage B. All 87 shipped
test ids and 174 input ids already satisfy the pattern (checked).

---

## 2. SQLite schema and migration

### 2.1 New tables (additive, `CREATE TABLE IF NOT EXISTS`, no foreign keys — architecture D3/D4)

| Table | Owner | Columns |
|---|---|---|
| `TestSuites` | `SuiteManager` | ID, Modality TEXT UNIQUE (canonical `Modalities` name), Name, Description, CreatedDate, CreatedBy |
| `TestSuiteVersions` | `SuiteManager` | ID, SuiteID, VersionNumber INTEGER NULL (assigned at publish; NULL while draft), State TEXT (`Draft`/`Published`/`Retired`), SchemaVersion INTEGER, Definition TEXT (JSON), ContentHash TEXT (SHA-256 of canonical JSON, set at publish), BasedOnVersionID INTEGER NULL, ChangeNote, Source TEXT (e.g. `Imported from ct.json (protocol version 1)`), CreatedDate, CreatedBy, ModifiedDate, PublishedDate, PublishedBy, RetiredDate, RetiredBy. Unique index (SuiteID, VersionNumber). |
| `Releases` | `ReleaseManager` | ID, Name TEXT UNIQUE, State, Notes, ReportTemplate TEXT NOT NULL DEFAULT 'standard', CreatedDate, CreatedBy, PublishedDate, PublishedBy, RetiredDate, RetiredBy |
| `ReleaseItems` | `ReleaseManager` | ReleaseID, Modality, SuiteVersionID — PK (ReleaseID, Modality) |
| `UserReleasePins` | `ReleaseManager` | UserID PK, ReleaseID, PinnedDate, PinnedBy |
| `AppSettings` | `Data/AppSettings.cs` (new, created from `DatabaseSchema`) | Key TEXT PK, Value TEXT — `DefaultReleaseID`, `SuiteSeedCompleted` |

A separate pin table (rather than `Users.ReleaseID`) keeps `Users` owned by `UserManager` and
records who pinned whom and when.

### 2.2 Added columns (`Db.HasColumn` + `ALTER TABLE`)

| Table | Columns | Meaning |
|---|---|---|
| `TestSessions` | SuiteVersionID INTEGER, ReleaseID INTEGER, OverrideMake TEXT, OverrideModel TEXT, AssignmentSource TEXT, ReportTemplate TEXT | What the session was run against: version, release, the override layers that matched (so a later make/model edit on the unit doesn't change it), and how it was chosen: `pin`, `default`, `pinFallback`, `retest`, `legacy`. |

`ProtocolName` / `ProtocolVersion` keep being written (suite name, version number) so existing lists,
CSV exports and search keep working. `TestResults` is unchanged: it already snapshots name, unit,
decimals and the *evaluated* limits (D7); new rows write `Method` = `formula` or `checklist`. No
formula-text snapshot is needed because a session's version is immutable and never deleted.

### 2.3 Migration and seed (first start-up after upgrade)

Run from `DatabaseSchema.EnsureCreated()` after `TestManager.CreateTables`, idempotent, guarded by
`AppSettings['SuiteSeedCompleted']`:

1. Create the tables and columns above.
2. The desktop start-up takes a normal database backup first when the seed is about to run and the
   database has test sessions (desktop lifetime only, D10; the unit-test environment skips it).
3. **One transaction:** for each of the 14 modalities take the *effective* protocol exactly as the
   app uses it today (`TestProtocolService.For`: the data-folder copy if valid, else the embedded
   default), map it (§8.3), and insert the suite and its **published version 1** (`PublishedBy` =
   `system`, change note and `Source` = `Imported from <file> (protocol version N)`). Create the
   published release **"Imported protocols"** with all 14 v1 items and `ReportTemplate = standard`,
   and set it as the practice default. Back-fill every `TestSessions` row with
   `SuiteVersionID IS NULL` to v1 of its normalised modality, `AssignmentSource = legacy`. Write
   audit entries (user `system`). Set the marker.
4. If a local protocol file can't be mapped, use the embedded default for that modality and log a
   warning; a modality is never left without a suite.
5. The data-folder `TestProtocols/` files are **left untouched** but no longer read at run time
   (they can still be imported, §8.4). `TestProtocolService` survives only as the legacy reader.
6. **Self-check (no data change):** every Complete test session is re-evaluated against its v1 and
   any test whose value or status differs from the stored result is logged as `[WARN]` with the
   session and test id.

### 2.4 Existing data (proposed default — open question Q2)

* **Completed sessions keep their placeholder results exactly as stored.** Results are never
  recomputed or migrated to a later suite version; display, statistics, reports and follow-ups use
  the stored rows as today. They are linked to the imported v1, which *is* the placeholder protocol,
  so labels and criteria on the report don't change.
* Signing and amendments are unchanged (D14): an amendment re-opens the session on its own v1.
  The golden and self-check tests (§2.3 step 6, §9 Step 3) make sure v1 formulas reproduce the
  stored values.
* **Draft test sessions** created before the upgrade finish on v1 (identical tests); new sessions get
  the assigned version (§6).
* Units, reference models, intervals, follow-ups: unchanged.

---

## 3. Override merge rules (delta-style)

An override layer stores only what it changes. Layers live inside the suite definition, so they are
versioned, published and diffed with the base.

```json
{ "make": "Siemens", "model": null,       "note": "All Siemens rooms", "ops": [ … ] }
{ "make": "Siemens", "model": "Ysio Max", "note": "",                  "ops": [ … ] }
```

* `make` is required; `model` null means every model of the make. (make, model) is unique per
  definition. Matching against the unit's `Make` / `Model` text is trimmed, whitespace-collapsed
  and case-insensitive (the unit text, not the reference-model link — open question Q6).
* **Order:** base → the make layer (if any) → the make + model layer (if any). Within a layer ops
  apply in order; **one op per test id per layer**.

### 3.1 Ops

| Op | Shape | Effect |
|---|---|---|
| `add` | `{ "op": "add", "test": { …full test… }, "after": "<testId>" \| null }` | Adds a test. Its id must not exist in the suite as resolved so far. `after` null → end of its section (end of the suite if the section is new). |
| `replace` | `{ "op": "replace", "id": "x", "test": { …full test, same id… } }` | Replaces the whole test. |
| `remove` | `{ "op": "remove", "id": "x" }` | Leaves the test out for this scope. |
| `patch` | `{ "op": "patch", "id": "x", "set": { … } }` | Field-level change, below. |

**`patch` semantics** — a JSON Merge Patch (RFC 7396) over the test object:

* A value **replaces** that field (`"decimals": 2`, `"limits": { "max": "4" }` — objects merge
  recursively, so this keeps `limits.min`).
* `null` **removes** the field (it reverts to absent / its default): `"limits": { "min": null }`
  opens the lower limit.
* `id` and `kind` can't be patched (use `replace`).
* **`inputs` is keyed by input id** in a patch, not an array:
  `"inputs": { "kv80": { "nominal": 81 }, "kv150": { "label": "At 150 kVp set", "unit": "kVp", "nominal": 150 }, "kv60": null }`
  merges into `kv80`, appends new input `kv150`, removes `kv60`. Optional `"inputOrder": [ids]`
  reorders. Every other array (`equipment`, `walkthrough.steps`, `walkthrough.notes`,
  `manufacturerNotes`) is replaced whole.
* The patched test must still be a valid test (e.g. a new input needs a label; a formula may only
  use inputs that still exist).

### 3.2 Validation and conflicts

Validated on every draft save (shown as problems) and again on publish (errors block):

* **Every scope is resolved and validated as a whole suite**: the base, each make layer, and each
  make + model layer on top of its make layer (or the base when there's no make layer).
* **Errors:** an op whose target doesn't exist (in the base, or after the make layer — e.g. the make
  layer removed it); two ops on one id in a layer; an `add` whose id already exists (including one
  the base gained in this draft); a resolved test that fails test validation (unknown variable
  after an input was removed, missing label…); a duplicate (make, model).
* **When the base changes.** Because layers are copied into each new draft with the base, a conflict
  can only arise inside a draft. The validator compares the draft's base with the version it was
  based on (`BasedOnVersionID`):
  * base test removed or renamed under an op → **error** (dangling target); fix by deleting or
    retargeting the op;
  * base gains the id an `add` introduces → **error**; drop the `add` or rename;
  * base changed a field that a `patch` also sets (e.g. base `limits.max` 5 → 4, Siemens patch sets
    6) → **warning "shadowed base change"**; the override still wins (delta semantics), and the
    administrator must acknowledge it at publish;
  * base changed any field of a test that a `replace` covers → **warning "replace is stale"**, same
    acknowledgement.
* Acknowledged warnings are written into the publish audit entry.

---

## 4. Formula language (Stage A subset)

Every numeric result and limit is a formula: **Typst math syntax** (the inside of `$ … $`) with
variables in braces. Stage A evaluates formulas and shows them as text; typeset rendering is Stage B.
Every Stage A formula is valid Typst after a mechanical rewrite (`{x}` → its symbol, helper names →
`op("mean")`), so Stage B can typeset what Stage A stores.

### 4.1 Grammar (lowest precedence first)

```
formula  := or
or       := and ( "or" and )*
and      := not ( "and" not )*
not      := "not" not | cmp
cmp      := add ( cmpop add )?             // non-associative: a < b < c is an error
add      := mul ( ("+" | "-") mul )*
mul      := unary ( ("times" | "dot" | "*" | "/") unary | unary )*   // juxtaposition multiplies
unary    := ("-" | "+") unary | pow
pow      := primary ( "^" unary )?         // right-associative; -2^2 = -4
primary  := number | variable | "(" formula ")" | func "(" args ")"
cmpop    := "<" | ">" | "<=" | ">=" | "=" | "!=" | "lt" | "gt" | "lt.eq" | "gt.eq" | "eq" | "eq.not" | "≤" | "≥" | "≠"
number   := digits ( "." digits )?          // invariant culture; no 1e-3 (write 1 times 10^(-3))
variable := "{" name ( "." prop )? "}"
```

* `/` is a fraction; `times`, `dot` and `*` multiply; juxtaposition multiplies values
  (`2 {x}`, `{a} ({b} + 1)`), but two bare numbers (`2 3`) are an error. Because `×` and `/` are
  evaluated left to right, `a b / c` and Typst's `a (b/c)` give the same value.
* A function name must be followed directly by `(` (`sqrt(2)`, not `sqrt 2`).
* `=` / `!=` compare with a relative tolerance of 1e-9.

### 4.2 Functions

| Function | Meaning |
|---|---|
| `frac(a, b)` | a ÷ b (same as `a / b`) |
| `sqrt(a)`, `root(n, a)` | square root, nth root (Typst argument order) |
| `abs(a)` | absolute value |
| `exp(a)`, `ln(a)`, `log(a)` | eˣ, natural log, log₁₀ (needed for HVL by log interpolation) |
| `min(a, b, …)`, `max(a, b, …)` | smallest / largest argument (≥ 1) |
| `mean(a, b, …)` | arithmetic mean (≥ 1) |
| `sd(a, b, …)` | sample standard deviation (≥ 2) |
| `worst(a, b, …)` | the argument of largest magnitude, sign kept (≥ 1) |

`sd`, `worst`, `exp`, `ln`, `log` and `and`/`or`/`not` go beyond the plan's list (arithmetic,
fractions, powers/roots, abs, min/max, mean, comparisons) because the seed mapping of today's
`cov`, `percentError` and `deviation` methods needs `sd` and `worst`, and HVL/CTDI calculations need
logs. They are small and pure.

### 4.3 Variables, naming and scope

| Variable | Value | Where allowed |
|---|---|---|
| `{kv80}` | the reading entered for input `kv80` of **this test** | formula, limits |
| `{kv80.average}` | mean of the input's readings — in Stage A the single reading (forward-compatible with multi-reading inputs; `.mean` is accepted as a synonym, as in `docs/formula-language.md`) | formula, limits |
| `{kv80.target}` | the target: the value the physicist changed it to in this session (`kv80:target`, as today), else the input's nominal | formula, limits |
| `{const.name}` | a suite constant | formula, limits |
| `{result}` | this test's result, rounded to its decimals | limits only |

* Names: `^[a-z][A-Za-z0-9]*$`, ≤ 40 chars, case-sensitive in formulas but unique case-insensitively
  within their scope. Input ids are scoped to their test (two tests may both have `dose`). Constant
  ids are scoped to the suite. Reserved, never an input or constant id: `const`, `result`, `test`,
  `unit`, `session`, `suite`, `i`, `n`.
* **Bare words are never variables**: `kv80` without braces is an error ("variables need braces:
  `{kv80}`"). Greek letters and other symbols aren't values in Stage A.

### 4.4 Types and limits

Values are numbers or booleans. The validator checks statically: the test formula and `min`/`max`
are numbers, `pass` is boolean; operands of arithmetic are numbers, of `and`/`or`/`not` booleans.

Evaluation of a numeric test:

1. Evaluate the formula → result *r* (must be finite).
2. Round *r* to `decimals` (`Math.Round`, as today, so stored values don't move).
3. Either `min`/`max` (each a numeric formula, either may be absent = open), pass when
   `min ≤ r ≤ max` (boundary passes; limits aren't rounded) — **or** `pass` (a boolean formula over
   `{result}`, inputs and constants; `min`/`max` must then be absent).
4. Store the result, and the *evaluated* `LimitMin`/`LimitMax` numbers on the test result (D7).
   A `pass` test stores null limits and shows its `criteria` text.

A numeric test with neither limits nor `pass` passes once it has a result (today's behaviour);
an *Informational* kind is deferred. Checklist tests have items (inputs with labels, answers
Pass/Fail/N/A) and pass when no item is Fail, exactly as today.

### 4.5 Error reporting

| Stage | When | Example | Effect |
|---|---|---|---|
| **Parse** | every save / keystroke later | `F101 Unexpected ")" at 14` · `F102 Unclosed "{"` · `F103 "sum" is not supported in this version` · `F104 Write sqrt(2), not sqrt 2` | Draft saves with problems; publish blocked |
| **Validate** | save and publish | `F201 Unknown variable {kv08} — did you mean {kv80}?` · `F202 Unknown property .avg — did you mean .average?` · `F203 {result} is only allowed in limits` · `F204 max needs at least 1 argument` · `F205 A limit must be a number, this is a comparison` | Same |
| **Evaluate** | in the testing dialog | `Reading "Measured at 80 kVp set" is empty` · `Division by zero` · `No target for "At 80 kVp"` · `sd needs at least 2 values` · `Result is not a finite number` | Test is **Incomplete** with this detail |

Each error carries a code, message, start position, length and an optional suggestion
(Levenshtein ≤ 2 against names in scope). The lexer, parser and evaluator are total: they never
throw to the UI and never silently return 0 (fuzz test). `worst()` remembers which argument won;
when that argument uses exactly one input, the detail reads "Worst: <input label>", as today.

### 4.6 Code

`Models/Testing/Formulas/`: `FormulaLexer`, `FormulaParser` (→ AST), `FormulaValidator`,
`FormulaEvaluator`, `FormulaFunctions`, `FormulaError`, `FormulaScope`. Pure, no UI or database
(architecture §13 "A calculation").

### 4.7 Deferred to later stages

Multi-reading inputs and list properties (`.sd .min .max .count .first .last .median .range .cov
.worst .sum .1 .i`) · `sum`/`product` with an index · `cases(…)` · conditional tests (`when`) ·
`{test.<id>.result}` (open question Q1) · `{unit.<attribute>}` (overrides cover model-specific
values in Stage A) · strings, `//` comments, scientific `1e-3` · `floor`, `ceil`, `round` · physics
helpers (`percenterror`, `deviation`, `linearity`, `interpolate`, `halfvalue`, `linfit`) · Greek
letters as values · `[ ]` grouping · typesetting (`MathBlock`), colour highlighting and
autocomplete (`FormulaEditor`). `docs/formula-language.md` stays the target language; Step 6 marks
which parts Stage A implements.

---

## 5. Lifecycle

```
           create / copy from any version                publish (validate, change note,
 (none) ───────────────────────────────► Draft ─────────── number, hash, audit) ───► Published ── retire ──► Retired
                                          │ delete                                     │ copy into new draft
                                          ▼                                            ▼
                                        (gone)                                       Draft
```

* **Draft suite version** — administrators only. **At most one draft per suite** (Q4). Created empty
  (new suite) or as a copy of any published or retired version (`BasedOnVersionID`). Editable and
  deletable. No test session can reference a draft (assignment only returns published versions).
* **Publish** — atomic, one transaction: run the suite validator (errors block, warnings need
  acknowledgement), require a change note, set `VersionNumber` = highest + 1, compute the canonical
  JSON (`SuiteJson.Canonical`: schema property order, no whitespace, invariant round-trip numbers)
  and its SHA-256 `ContentHash`, set `PublishedDate/By`, audit with the diff summary against the
  previous published version.
* **Published is immutable.** `SuiteManager` refuses any change to `Definition`, `VersionNumber`,
  `SchemaVersion` or the state except Published → Retired. On load the hash is verified; a mismatch
  is logged as `[ERROR]`, shown on the admin page, and blocks putting the version into a new
  release (sessions already on it still open — clinical work isn't blocked).
* **Retire** — refused while any *published* release includes the version. Retired versions stay
  readable and usable by sessions already stamped with them (drafts, retests, amendments); they are
  never offered for new releases. No un-retire: copy it into a new draft instead.
* A suite can be deleted only while it has no published version. Published versions are never
  deleted.
* **Releases** have the same three states. A draft release is editable (name, notes, items,
  template). Publish requires ≥ 1 item, every item a *published* (not retired) version with a valid
  hash, and freezes it. Retire is refused while it is the practice default; retiring a pinned release
  asks for confirmation listing the pinned users (they fall back, §6). Releases are never deleted
  once published.
* Audit entities: `TestSuiteVersion` (publish, retire, import), `Release` (publish, retire),
  `PracticeDefaultRelease` (change), `UserReleasePin` (set, clear). Draft edits aren't audited.
* Access: every write calls `ClientAccess.EnsureAdministrator(…)` (D18). Physicists read published
  versions (they run them); clients see nothing new.

---

## 6. Assignment rules

Resolution runs once, when a test session is created (New Test), and its outcome is stamped on the
session (§2.2). `ReleaseManager.ResolveFor(user, unit)` → `Assignment(SuiteVersion, Release,
Source, OverrideMake, OverrideModel, Notice?)` or a *not testable* problem.

1. **Release.** If the signed-in user has a pin to a **published** release → that release
   (`pin`). If the pinned release is **retired** → the practice default (`pinFallback`), with the
   notice "Your pinned release 'X' was retired; the practice default is used."
2. **Suite version.** The release's item for the unit's normalised modality. If the *pinned*
   release has no item for it → the practice default's item (`pinFallback`, notice "'X' has no
   <modality> suite; the practice default is used."). If the default has none either, or no default
   is set → **not testable**: New Test is disabled with "No test suite is released for <modality>.
   Ask an administrator."
3. **Overrides.** `SuiteResolver.Resolve(version, unit.Make, unit.Model)` applies the matching
   layers (§3). A unit with no make/model gets the base. The matched layer keys are stamped.
4. **Stamp** `SuiteVersionID`, `ReleaseID`, `OverrideMake/Model`, `AssignmentSource`,
   `ReportTemplate`, and the legacy `ProtocolName/Version`.

Edge cases:

| Case | Behaviour |
|---|---|
| Re-opening a draft test session, completing it, amending a signed one | Always its stamped version and layers, even if retired or the user's assignment changed since |
| Retest Failed | The original session's version and layers (`retest`) so results compare like for like |
| Unit make/model edited after a session | That session keeps its stamped layers |
| Another physicist opens someone's draft test session | Stamped version; their own pin doesn't apply |
| Pinned user is an administrator trying a new release | Same rules; a pin is how a release is trialled in Stage A |
| Practice default changed while sessions are in draft | Drafts keep their version; new sessions get the new default |
| Unit modality stored in a legacy spelling | `Modalities.Normalize` before lookup |
| Pin to a release that is later retired | Pin row kept (history), inactive; falls back as in 1 |

The unit's Testing tab shows the assignment: "CT annual survey v3 · release 'Spring 2027' (pinned) ·
overrides: Siemens, Siemens Ysio Max" (replacing today's "Protocol: … (v1) · file").

---

## 7. Version diff

`SuiteDiff.Compare(SuiteDefinition a, SuiteDefinition b)` — any two versions of the same suite,
drafts included, either order. Tests are matched by id.

* **Header:** name, description, equipment, general notes, constants (added / removed / changed by
  id).
* **Tests added and removed** (id, name, section).
* **Tests changed**, field by field with old → new: name, section, position (moved within or across
  sections), kind, reference, criteria, result unit, decimals, **formula**, **limits** (`min`, `max`,
  `pass`), inputs (keyed: `inputs[kv80].nominal`, input added / removed / reordered), walkthrough
  fields, manufacturer notes, sample.
* **Formulas and limits** are compared on their token streams: a whitespace-only edit is reported as
  "formatting only" and not counted; `5` vs `5.0` is equal.
* **Overrides:** layers matched by (make, model): added / removed layers, and within a layer ops
  matched by target id (added, removed, changed — with the field paths a patch sets).
* Output: a `SuiteDiff` record (`HeaderChanges`, `Added`, `Removed`, `Changed[TestChange(Id, Name,
  FieldChanges[(Path, Old, New)])]`, `OverrideChanges`) and `Summary()` text such as
  "2 added, 1 removed, 3 changed (formula 1, limits 2); overrides: Siemens changed". The summary is
  the publish audit value. `ReleaseDiff` lists per-modality version changes between two releases.

---

## 8. JSON import / export

### 8.1 File format (`*.olympus-suite.json`, one suite version)

```json
{
  "format": "olympus-test-suite",
  "schemaVersion": 1,
  "exportedAt": "2026-11-08T14:02:11Z", "exportedBy": "Admin", "app": "Olympus 2.x",
  "suite":   { "modality": "X-Ray (Room)", "name": "Radiographic room annual survey", "description": "…" },
  "version": { "number": 3, "state": "Published", "publishedDate": "…", "changeNote": "…", "contentHash": "…" },
  "definition": {
    "equipment": ["…"], "generalNotes": ["…"],
    "constants": [ { "id": "mmAlPerMmCu", "value": 30.5, "unit": "", "label": "mm Al per mm Cu" } ],
    "tests": [
      {
        "id": "kvpAccuracy", "name": "kVp accuracy", "section": "Generator", "kind": "numeric",
        "reference": "AAPM Report 74", "criteria": "Within ±5 % of the set value at every station.",
        "inputs": [ { "id": "kv80", "label": "Measured at 80 kVp set", "unit": "kVp", "nominal": 80 } ],
        "formula": "({kv80} - {kv80.target}) / {kv80.target} times 100",
        "resultUnit": "%", "decimals": 1,
        "limits": { "min": "-5", "max": "5" },
        "walkthrough": { "purpose": "…", "equipment": ["…"], "steps": ["…"], "notes": ["…"],
                         "manufacturerNotes": [ { "make": "Siemens", "model": "Ysio Max", "note": "…" } ] },
        "sample": { "spread": 0.012, "bias": 0.004, "style": null }
      }
    ],
    "overrides": [ { "make": "Siemens", "model": null, "note": "", "ops": [ { "op": "patch", "id": "kvpAccuracy", "set": { "limits": { "max": "4" } } } ] } ]
  }
}
```

* `limits` values are formula strings (`"5"`, `"0.1 times {kv80.target}"`); `pass` is a boolean
  formula string. Checklist tests have `"kind": "checklist"`, `inputs` as items, and no
  formula/limits.
* `definition` is exactly what `TestSuiteVersions.Definition` stores; the envelope is export-only.
* **Versioning:** `schemaVersion` is the file format (not the suite's version number). A reader
  accepts its own and older schema versions (upgraded step by step in code) and refuses a newer one
  ("made by a newer Olympus"). Unknown properties are **errors**, with their JSON path — real tests
  will be hand-written as JSON until the Stage B designer, so typos must surface.
* **Import always creates a draft suite version** (never published), for the suite of
  `suite.modality` (created if missing). If that suite already has a draft, import asks to replace
  it. Then the normal validator runs; the administrator reviews, diffs and publishes. Audited.
* Export is available for any version state; a published export includes its hash, and import warns
  if the definition doesn't match it (edited by hand).

### 8.2 Legacy protocol import

A file with `unitType` and `tests[].method` and no `format` is a **legacy protocol** (today's
`TestProtocols/*.json` shape). Import maps it with the seed mapper (§8.3) into a new draft. This is
also how the practice's real tests can arrive in the old format.

### 8.3 Mapping from `TestProtocols/*.json` to seed v1

| Legacy | Suite definition |
|---|---|
| `unitType` | `suite.modality` (normalised) |
| `name`, `description`, `equipment`, `generalNotes` | header, unchanged |
| `version` | recorded in `Source` / change note only |
| test `id`, `name`, `section`, `reference`, `criteria`, `resultUnit`, `decimals`, `walkthrough` (incl. `manufacturerNotes`), `sample` | unchanged |
| test `inputs` (`id`, `label`, `nominal`, `unit`) | unchanged (one reading each) |
| `limits.min` / `limits.max` numbers | formula strings of the same numbers (invariant) |
| no `overrides` | `[]` (manufacturer notes stay walkthrough content in Stage A — Q5) |

Methods become formulas over the test's inputs `a, b, …` (today each method works across all of a
test's inputs):

| Method (count in shipped files) | Formula |
|---|---|
| `value` (49) | one input: `{a}`; several: `mean({a}, {b}, …)` |
| `percentError` (13) | `worst(({a} - {a.target}) / {a.target} times 100, …)` (one input: no `worst`) |
| `deviation` (5) | `worst({a} - {a.target}, …)` |
| `cov` (2) | `sd({a}, {b}, …) / mean({a}, {b}, …)` |
| `linearity` (2) | with `p = {a} / {a.target}` per input: `(max(p…) - min(p…)) / (max(p…) + min(p…))` written out |
| `checklist` (16) | `"kind": "checklist"`, inputs become items |

`sample.style` is set to `linearity` / `repeat` for the two methods whose demo readings
`DemoDataService` generates differently today, so demonstration data doesn't depend on `method`.

Known behaviour differences, both outside realistic data: `linearity` with a negative target is
computed instead of Incomplete; `linearity` with max + min = 0 becomes Incomplete (division by zero)
instead of 0. The "Mean …, SD …" detail of `cov` becomes a generic detail. Values and statuses are
otherwise identical — proven by the differential test in Step 3.

---

## 9. Steps 2–6 against this spec

Each step is its own branch and PR, 0 errors / 0 warnings, full `dotnet test` green, board OK before
the next. Estimated new unit tests in brackets (suite today: 529).

| Step | Delivers | Spec | Tests |
|---|---|---|---|
| **2. Model and persistence** | `Models/Testing/Suites/` (`TestSuite`, `SuiteVersion`, `SuiteDefinition`, `SuiteTest`, `SuiteInput`, `SuiteLimits`, `SuiteConstant`, `OverrideLayer`, `OverrideOp`, `Release`, `ReleaseItem`, `UserReleasePin`); `SuiteManager`, `ReleaseManager`, `Data/AppSettings.cs` with their tables and columns; `LegacyProtocolMapper`; seed + back-fill in `EnsureCreated`; glossary rows and architecture decision rows for the new concepts. Nothing in the UI changes yet. | §1, §2, §8.3 | migration (fresh, old DB, idempotent, re-run), seed of all 14 files, back-fill, mapper per method, invalid local file fallback (~25) |
| **3. Formula engine** | §4 in `Models/Testing/Formulas/`; `SuiteTestEvaluator` returning today's `TestEvaluation`. | §4 | lexer/parser/validator/evaluator per construct and error code; known QC values: kVp accuracy, HVL by log interpolation, CTDIw/CTDIvol, CT noise, timer, reproducibility; **differential test**: every shipped test × seeded random readings, old `TestEvaluator` vs mapped formula, equal value (1e-9) and status; parser fuzz never throws (~70) |
| **4. Versioning, diff, import/export** | Lifecycle and immutability in `SuiteManager` (one draft, publish, retire, hash); `SuiteValidator` incl. override conflicts (§3.2); `SuiteResolver`; `SuiteDiff`, `ReleaseDiff`; `SuiteJson` import/export + legacy import. | §3, §5, §7, §8 | state transitions and refusals, published-is-immutable, hash, each override op and conflict, diff categories, JSON round-trip (export → import → diff empty), schema-version refusal, unknown-property errors (~35) |
| **5. Releases and assignment** | Release lifecycle, practice default, pins, `ResolveFor`; testing dialog, report, retest, previous-readings copy, demo data and `UnitTestingViewModel` on `ResolvedSuite`; session stamping; migration self-check; `TestEvaluator`/`TestProtocolService` left only as legacy mapper/reader. | §5 (releases), §6, §2.3 step 6 | every row of §6's edge-case table; golden: demo-data sessions re-evaluate identically; existing `TestingTests` moved onto suites (~35) |
| **6. Admin screens and docs** | Admin-only **Test Suites** page (tabs Suites, Releases): versions list, new draft from…, a simple form-based draft editor (header, tests list with add/remove/move, test form incl. inputs grid, formula and limit text boxes, live problems list), override layers (pick make/model, then per test remove / replace / patch selected fields with base values shown), publish (problems, warnings to acknowledge, diff, change note), retire, diff dialog, import/export; Releases tab (items per modality, template "Standard", publish, retire, set as practice default); Admin › Users release pin. `PageOpeningTests`; glossary, architecture, CODEBASE §8 rewrite, `formula-language.md` Stage A markers; final `--no-incremental` build and full test run. | all | view-model tests for the done walkthrough (create suite → add tests → override → publish → release → default → pin → diff → export/import) (~15) |

Step 2 can seed formulas before the engine exists (the mapper only writes strings); Step 3's
differential test is what proves them.

---

## 10. Documentation changes (made with the code, not in this step)

* **glossary.md** (Step 2, rows appended): test suite, suite version, suite definition, draft /
  published / retired (suite version and release), override layer, override op, resolved suite,
  formula, formula variable (not "reference" — already overloaded: test `reference`, reference
  model, reference comparison), constant, release, practice default release, pinned release,
  report-template reference, assignment. "Overloaded words" gains **version** (suite version ·
  release · test session version (amendment) · protocol version (legacy) · `schemaVersion`),
  **draft** (test session · suite version · release), **retired** (suite version · release · test
  instrument), **override** (override layer · a changed target is not an override). "Known drift":
  `TestProtocol` / "Protocol:" label → test suite, until the legacy names go; `TestSessions.
  ProtocolName/ProtocolVersion` columns hold the suite name and version number.
* **architecture.md**: D6 marked *superseded by D31*; D31 versioned suites as JSON snapshots in the
  database (publish = immutable, hash); D32 formula language (Typst-math subset, pure engine,
  Incomplete on error); D33 releases, practice default, per-user pins, stamped sessions; D34
  overrides as delta layers inside the version. §5.1, §5.4 (session stamping), §5.6 and §13 ("Real
  tests for a unit modality" → Test Suites page or import) updated.
* **CODEBASE.md** §3.3 tables, §8.1–8.5 rewritten, new §8.18 Test suites; §14.2 recipes.

---

## 11. Departures from the 2026-11-07 design (S1 + S2)

| 2026-11-07 design | Stage A | Why |
|---|---|---|
| Typesetting, `MathBlock`, `FormulaEditor` in S1 | Text only; Stage B | Designer UI is Stage B; formulas stay Typst-valid |
| Full language (cases, sum, physics helpers, `{test.*}`, `{unit.*}`, `when`, multi-reading inputs) | Subset §4, rest deferred (§4.7) | The plan's subset plus what the seed mapping needs |
| `readings: "1" \| "3" \| "n"` | One reading per input | Today's dialog and data are one reading per input |
| Many drafts per suite; number at creation | One draft; number at publish | No draft-vs-draft conflicts; no gaps in numbering |
| `Users.ReleaseID` pin; draft releases pinnable | `UserReleasePins`; published releases only | Ownership of `Users`; who/when pinned; nothing unpublished reaches a session |
| Report template version per release item | One `ReportTemplate` text per release (`standard`) | Templates are Stage D |
| Manufacturer notes → `patch` ops | Kept as walkthrough content | Behaviour identical today; Stage C revisits |
| Rename data-folder `TestProtocols/` | Leave files untouched | Never alter user files in a migration |
| `previousIds` rename, test library, release notes panel, sandbox try, images | Deferred to B/C | Designer features |

---

## 12. Risks and open questions for the board

**Open questions** (my recommendation first):

| # | Question | Recommendation |
|---|---|---|
| Q1 | How much Typst syntax in Stage A? | §4 subset. Also decide whether `{test.<id>.result}` (one test using another's result) is needed now; I'd defer it to Stage B with `{unit.*}` and `cases`. |
| Q2 | Completed sessions keep placeholder results? | Yes, as stored, linked to the imported v1, never re-evaluated or migrated (§2.4). Amendments still work on v1. Alternative: lock legacy sessions against amendment — not recommended (regression of D14). |
| Q3 | Pin a user to a **release** or to a per-modality suite version? | Release (one bundle, includes the report template). Per-modality pins can be added later as a second table without changing the rules' order. |
| Q4 | One draft per suite at a time? | Yes for Stage A. |
| Q5 | Manufacturer notes: keep as walkthrough content or convert to override ops at seed? | Keep; revisit with the walkthrough editor (Stage C). |
| Q6 | Match overrides on the unit's make/model text or its reference-model link? | Text (always present; reference-model renames already rename units). |
| Q7 | The seed publishes "Imported protocols" and makes it the default without an administrator step. OK? | Yes — it reproduces today's behaviour exactly; the first real release is an admin action. |

**Risks**

| Risk | Mitigation |
|---|---|
| New evaluator disagrees with the old one on real data | Differential test over every shipped test (Step 3), golden demo-data test (Step 5), migration self-check log on the user's database (§2.3) |
| Migration on the user's database | Additive only, one transaction, idempotent marker, backup before seeding, user files untouched |
| Hand-written suite JSON before the designer exists | Strict import (unknown properties, schema version), full validator, import only to draft |
| Override conflicts confuse administrators | Every scope resolved and validated; errors name the layer, test and field; shadowed changes need acknowledgement |
| `TestSessionEditorViewModel` (~0.8 k lines) grows in Step 5 | Feed it a `ResolvedSuite`; no new responsibilities in the view model |
| Step 6 "minimal" screens creep toward the Stage B designer | Forms and text boxes only; no drag/drop, typesetting or wizard |
| Typst fidelity expectations | Documented subset; anything else is an explicit "not supported in this version" error |
