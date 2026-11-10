# Test suites — Stage B design spec: full formula language, multi-reading inputs, test designer

Date: 2026-11-09 · Status: **Draft 1, approved by the board** · Follows Stage A (`docs/specs/test-suites-stage-a.md`)

Stage B finishes the authoring side of test suites. It makes the suite formula engine the only
formula engine and brings it up to the whole language of `docs/formula-language.md`, adds
multi-reading inputs, Informational tests, conditions and unit attributes to the suite definition,
turns the Step 6 form-based draft editor into the **test designer**, and gives physicists a read-only
view of their suite and a note when their release changes.

It is the Stage B cut of `docs/superpowers/specs/2026-11-07-test-suite-designer-design.md`
(sub-projects S1 integration and S3). Where it departs from that design it says so (§12). The
walkthrough editor with images is Stage C; report templates and the Report Designer are Stage D.

> Wording follows `glossary.md`: a `{…}` name in a formula is a **formula variable** (never a bare
> "reference"); "test" is one check in a suite; "draft" is always qualified (*draft suite version*);
> "override" always means an *override layer*.

## Board decisions already taken (2026-11-09)

| # | Question | Decision |
|---|---|---|
| B-Q1 | How is an Informational test shown and counted? | A fifth result status, **Recorded** (§4). |
| B-Q2 | Where does the test designer live? | The Step 6 **Test Suites** page is upgraded in place; no second page (§7). |
| B-Q3 | Stage order after Stage A | B, then C, then D. |

## 1. What Stage A leaves, and what Stage B assumes

Stage B starts after Stage A Step 6. It assumes, by the names in the Stage A spec:

* `Models/Testing/Suites/`: `SuiteDefinition`, `SuiteTest`, `SuiteInput`, `SuiteLimits`,
  `SuiteConstant`, `OverrideLayer`, `OverrideOp`; `SuiteManager` (lifecycle), `SuiteValidator`,
  `SuiteResolver` → `ResolvedSuite`, `SuiteDiff`, `ReleaseDiff`, `SuiteJson`;
  `ReleaseManager.ResolveFor` → `AssignmentResult` (holds the `SuiteAssignment`, or why the unit
  can't be tested).
* `Models/Testing/Suites/Formulas/` (the **formula engine**): `FormulaLexer`, `FormulaParser` →
  `Expr`, `FormulaValidator`, `FormulaEvaluator`, `FormulaFunctions`, `FormulaScope`,
  `SuiteDependencyGraph`, `SuiteTestEvaluator`.
* The testing dialog, reports, demonstration data and `UnitTestingViewModel` run on `ResolvedSuite`.
* The admin **Test Suites** page (tabs Suites, Releases) with a form-based draft editor, whose view
  models live in `ViewModels/Designer/` (`TestSuitesViewModel`, `SuiteDraftViewModel`,
  `TestEditorViewModel`, `InputRowViewModel`, `ScopeViewModel`; the implementation plan gives
  Step 6 these names for this reason). Stage B extends these classes; it does not replace them.

**Reconciliation rule.** Where Stage A's code landed with a different name or signature than its
spec, the code wins: the first task of Stage B lists the differences and corrects this spec before
any other task starts.

## 2. One formula engine with the whole language

### 2.1 Which engine survives

The suite engine (`Olympus_2.Models.Testing.Suites.Formulas`) survives, with its error codes,
stored/compared rounding, 1e-9 tolerances, cross-test results and propagation rules unchanged
(Stage A §4). The older editor engine in `Models/Testing/Formulas/` is deleted. Three of its parts
are kept and moved onto the suite AST: `FormulaTypesetter` (+ `MathLayout.cs`, the `MathNode` records), `FormulaEditorModel`
and `FormulaGuide`. `Controls/MathBlock.cs`, `MathRenderer.cs` and `FormulaEditor.cs` stay where
they are and switch namespace.

This closes the "Formulas" row of `architecture.md` §12.

### 2.2 Language added to the suite engine

`docs/formula-language.md` is the target. Stage A implements its §4 subset; Stage B adds the rest:

| Area | Added |
|---|---|
| Numbers and text | `1e-3`; `// comment`; `[ … ]` grouping; `"text"` (only as a `cases` label or compared with a text unit attribute) |
| Functions | `floor`, `ceil`, `round(a, d)`; `avg` (same as `mean`), `median`, `count`; list forms of `min max mean avg sd median worst` (`max({x})`) |
| Big operators | `sum_(i=1)^(n) body`, `product_(i=1)^(n) body`; inside them `{x.i}` and the bound index `i`; `n` is the reading count of the test's first multi-reading input |
| Conditional | `cases(a "if" c, b "otherwise")`: the first branch whose condition is true; no true branch and no `"otherwise"` → E313 |
| Input properties | `.sd .cov .min .max .range .sum .count .median .first .last .worst .1 .2 … .i` (Stage A has `.average`, `.mean`, `.target`) |
| Unit attributes | `{unit.<key>}` (§5) |
| Built-in constants | `{const.pi}`, `{const.e}`; a suite constant with the same id is an error at validation |
| Physics helpers | `percenterror(x, t)`, `deviation(x, t)`, `cov(x)`, `linearity(x, t)`, `worst(x)`, `interpolate(xs, ys, at)`, `halfvalue(thickness, reading)`, `linfit(xs, ys)_1/_2/_3` |
| Greek letters | `pi`, `alpha`, `mu` … are symbols for typesetting only; using one as a value is F103 with the hint "use {const.pi}" |

**Values** are numbers, booleans, lists of numbers and text. A formula's result must be a number
(test formula, `min`, `max`) or a boolean (`pass`, `when`).

**Targets stay one per input.** `{x.target}` is a single number, as stored today (`<id>:target`).
The helpers therefore take the comparison value as a number **or a list of the same length**:

| Helper | Meaning |
|---|---|
| `percenterror(x, t)` | worst `(xᵢ − tᵢ) / tᵢ × 100`, sign kept; `t` a number or a list |
| `deviation(x, t)` | worst `xᵢ − tᵢ`, sign kept |
| `linearity(x, t)` | `(max − min) / (max + min)` of `xᵢ / tᵢ` |
| `cov(x)` | `sd(x) / mean(x)` |

So mAs linearity is two multi-reading inputs (`output` in mGy, `mas` in mAs):
`linearity({output}, {mas})`. Guide §7.4 is corrected to this form (its `{mas.target}` version
cancels the target and is wrong).

**Rounding inside formulas.** `round(a, d)` rounds halves away from zero (the editor engine's
documented behaviour). A test's own result keeps Stage A's rule (compare at `decimals`, store at
`decimals + 2`, `ToEven`).

### 2.3 Error codes added

Existing codes keep their meaning. New ones:

| Code | When | Message (example) |
|---|---|---|
| F213 | validate | `{x.3}: "x" takes 2 readings` |
| F214 | validate | `{x.i} is only allowed inside sum or product` |
| F215 | validate | `Unknown unit attribute {unit.kvMax} — did you mean maxKvp?` |
| F216 | validate | `A condition may only use {unit.…} and {const.…}` |
| F217 | validate | `linfit(…) needs _1 (slope), _2 (intercept) or _3 (r²)` |
| E308 | evaluate | `"Output" has 2 readings; reading 3 is needed` |
| E309 | evaluate | `The value 3.2 is outside the measured range 0 to 3` (`interpolate`, `halfvalue`) |
| E310 | evaluate | `This unit has no value for "Max tube potential"` |
| E311 | evaluate | `Not performed: needs "HVL", which doesn't apply to this unit` |
| E312 | evaluate | `"Output" and "mAs" need the same number of readings (3 and 4)` |
| E313 | evaluate | `No case applies` |
| S408 | suite | `Previous id 'kvp' is also used by 'kvpAccuracy'` |
| S409 | suite | `An Informational test can't have limits` |
| W507 | suite | `'filtration' uses 'hvl', which has a condition; it will be Not performed where 'hvl' is left out` |
| W508 | suite | `'output' has no limits, so it always passes. Make it Informational?` |

Type mismatches (a list where a number is needed, text in arithmetic) stay **F212**. A missing
reading stays **E301** ("Reading 3 of "Output" is empty"). `sd`, `linfit` and friends with too few
values stay **E304**. E308–E310, E312 and E313 make the test Incomplete; **E311 makes it Not
performed** and propagates exactly like E307.

### 2.4 Typesetting and the editor

* `FormulaTypesetter.Typeset(Expr root, IFormulaSymbols? symbols = null, bool substituteValues = false)`
  → `MathNode`; `TypesetOrRaw(string source, …)` for an invalid formula. The AST keeps what the
  typesetter needs and the evaluator ignores: the multiply spelling (`times`, `dot`, `*`,
  juxtaposition) and the bracket kind.
* Symbols come from the definition: `SuiteInput.Symbol`, `SuiteConstant.Symbol` (Typst math text;
  absent → the id, upright). Unit attributes print as their reference-field label, upright.
  Decorations are those of guide §2.5.
* `FormulaEditorModel.Highlight(string source, ValidationContext? context)` and
  `Completions(string source, int caret, ValidationContext? context)` take the suite engine's
  `ValidationContext` in place of `FormulaSchema` + `FormulaKind`. `FormulaEditor` gets a `Context`
  property in place of `Schema` and `Kind`.
* `ValidationContext` gains: each input's readings rule (§3), the unit attributes of the suite's
  modality with their kinds (§5), and `FormulaPart.When`.

### 2.5 Proof before deletion

A **differential test** runs every formula in the guide's examples and every seeded formula through
both engines over seeded random readings (single- and multi-reading) and requires equal values
(1e-9) and equal problem/no-problem outcomes. Listed exceptions: `linearity` and `percenterror`
with a list target (new), cross-test Not performed propagation (suite rule wins), and a sum or product
up to bare `n` whose body reads `{x.i}` of an input with a different reading count than `n` (E312 here;
the old engine took `n` from the first input read in the body). Only when it is
green are the editor engine's lexer, parser, evaluator, validator, functions, nodes, values, scope,
schema and `ReferencePath` deleted and its unit tests ported to the suite engine (same cases, new
entry points). The fuzz test (never throws, never loops) is extended to the new grammar.

`docs/formula-language.md` is rewritten to the final truth: §2.2 (any order, cycles rejected,
Not performed propagates), §3.1 (list targets), §7.4, real unit attribute keys in the examples.
`FormulaGuideTests` keep enforcing guide ↔ `FormulaFunctions` both ways.

## 3. Multi-reading inputs

* `SuiteInput.Readings` (JSON `readings`, string): `"1"` (default), a fixed count `"2"`…`"20"`, or
  `"n"` (as many as entered, 1 to 50).
* **Storage is unchanged in type.** `TestResult.Inputs` stays `Dictionary<string, string?>`. A
  single-reading input keeps the key `<id>`. A multi-reading input uses `<id>#1`, `<id>#2`, …
  (1-based). `<id>:target` is unchanged. `#` and `:` can't occur in an id, so no key collides, and
  every stored row stays valid.
* For `"n"` the count is the highest index that has a value; an empty reading below it is E301.
  A fixed-count input is Incomplete until every reading is entered (as today's rule per input).
* **Testing dialog.** `TestInputViewModel.Readings` holds one `ReadingViewModel` per slot; the
  readings wrap in a row of numeric boxes. For `"n"` an empty box appears after the last filled one,
  up to 50. Enter moves to the next reading, then the next input. Meter file import fills the first
  empty reading of the matching input. "Fill From Previous" and Start from last copy by
  (test id, input id, index).
* **Report** (until Stage D): readings print comma-separated with their mean, e.g.
  "12.1, 12.3, 12.2 (mean 12.2)".
* **Demonstration data**: a fixed-count input gets that many sample readings; `"n"` gets 3.
* Changing `readings` between versions: carried readings are copied by index where they exist.

## 4. Informational tests and the Recorded status

* `SuiteTest.Kind` gains `"informational"`: inputs and a formula, **no limits** (S409).
* New result status **Recorded** (`TestStatus.Recorded = "Recorded"`): the test has a value and no
  pass/fail judgement. Without a value it is Incomplete, like any numeric test.
* **Overall result**: `TestStatus.Overall` treats Recorded as it treats Pass. Fail if any test
  failed; else Incomplete if any test is Incomplete; else Pass if at least one test is Pass or
  Recorded; else Incomplete. Not performed still doesn't count against a pass.
* **Counts**: the testing dialog's summary gains `RecordedCount`. Every pass rate leaves Recorded
  results out of both numerator and denominator: `TestStatistics`, `PerformanceAverages`,
  `PerformanceAveragesViewModel`, `SiteSummaryViewModel`, `UnitTestingViewModel`. Averages, history
  charts and reference comparisons include their values. A Recorded result never opens a follow-up
  and is never part of Retest Failed.
* **Display**: `StatusBadge.Neutral` with the text "Recorded"; the report prints "Recorded" in the
  status column and no limits.
* **Cross-test results**: a Recorded result is a value like any other.
* Existing numeric tests without limits are **not** converted; they keep Pass. The validator gives
  W508 so an administrator can change them in a new suite version.
* `TestResults.Method` stores `informational` for these rows (it already stores `formula` and
  `checklist`); no new column.

## 5. Unit attributes and conditions

* `{unit.<key>}`: `make`, `model`, `serial` from the unit record, and every
  `ReferenceModelSchema` field key of the unit's modality group, read from the unit's linked
  reference model. Kinds: Number field → number (invariant parse); Yes/No → boolean; Choice and Text
  → text. Text may only be compared with `=` / `!=` against a `"text"` literal, case-insensitively.
* A suite belongs to one modality, so the validator knows the allowed keys (F215).
* **Missing value** (no linked reference model, empty or unparsable field): in a test formula or
  limit → Incomplete, E310. In a condition → the test is **kept** and the suite assignment carries
  the notice "'<test>' was included because this unit has no value for '<field label>'." A missing
  value never silently drops a test.
* **Condition.** `SuiteTest.When` (JSON `when`): a boolean formula over `{unit.…}` and
  `{const.…}` only (F216). False → the test is left out of that unit's resolved suite (not shown,
  not "Not performed"). A test that reads a left-out test is Not performed with E311; the validator
  warns at authoring time (W507).
* **Snapshot.** New column `TestSessions.UnitAttributes` (TEXT, JSON object of the attribute values
  the resolved suite uses, taken when the session is created). `SuiteResolver.Resolve(definition, make,
  model, attributes)` therefore gives the same tests whenever the session is re-opened, amended or
  retested, whatever happens to the unit or its reference model later (`architecture.md` §5.4).
  Null on older sessions, whose versions use no unit attribute.

## 6. Renaming a test: `previousIds`

* `SuiteTest.PreviousIds` (JSON `previousIds`, string array). In a draft suite version **Rename…**
  changes a published test's id and appends the old id. The dialog says how many stored results
  carry the old id ("214 results across 31 units stay linked through the previous id").
* Every history join uses the id set `{id} ∪ previousIds`: previous value, Start from last and
  Fill From Previous matching, Performance tab, statistics, reference comparisons, site summary.
  One helper, `ResolvedSuite.IdsOf(testId)`, is the only place that builds the set.
* `SuiteDiff` matches a renamed test by its previous id and reports "renamed kvp → kvpAccuracy",
  not removed + added.
* Validation: a previous id may not equal any current id or another test's previous id (S408).
  Dropping a previous id that the last published version had is also S408 (history would detach).
* Removing a test that has stored results asks first: "214 results across 31 units will be listed
  under 'No longer in suite'." The Performance tab lists such results under that heading.

## 7. Definition format: schema version 2

New optional properties; a version-1 definition needs no change, and published version-1 rows are
never rewritten (their hash covers the stored text).

| Path | Type | Default / range |
|---|---|---|
| `…tests[].kind` | adds `"informational"` | — |
| `…tests[].when` | string (boolean formula) | absent = always |
| `…tests[].previousIds` | string[] | `[]`; id rule each |
| `…inputs[].readings` | string | `"1"`; `"1"`–`"20"` or `"n"` |
| `…inputs[].symbol` | string (Typst math) | absent = the id |
| `…inputs[].dicom` | object \| null | reserved for DICOM input mappings; stored and exported unchanged, not used |
| `…constants[].symbol` | string (Typst math) | absent = the id |

`SuiteJson` reads schema 1 and 2 and writes 2; the JSON Schema file from Stage A Step 4 gains these
rows. Unknown properties remain errors.

**Display format** (named in the 2026-11-07 design without a definition) is not part of Stage B:
`decimals` covers today's needs. See §13, open question O1.

## 8. The test designer (Test Suites page)

The Test Suites page keeps its **Suites** and **Releases** tabs and gains **Test Library**. The
Suites tab's draft editor becomes the three-pane test designer. Administrators only
(`ClientAccess.EnsureAdministrator`), as in Stage A.

### 8.1 Panes

1. **Suite list** (unchanged from Step 6): per modality the published version, the draft, the
   releases using it; New Draft From…, Import, Export, Diff, Delete Draft, Publish, Retire.
2. **Outline**: sections → tests. Drag a test to reorder it within or across sections (drop
   indicator line); Alt+Up / Alt+Down do the same from the keyboard. Add, Duplicate, Remove, filter
   box. A **Scope** picker: Base, or one override layer (make, or make + model), plus Add Layer….
3. **Test editor**, collapsible groups:
   * **Identity**: id (locked once published; Rename…, §6), name, section, kind, reference,
     criteria, condition (`when`, a `FormulaEditor`).
   * **Inputs** grid (id, label, readings, unit, nominal, symbol) or **Checklist items**.
   * **Calculation**: `FormulaEditor` with the typeset preview, a **Formula Reference** flyout that
     shows the guide, result unit, decimals.
   * **Limits**: min and max (number or formula) or a pass formula; quick-fill "Within ± % Of
     Target" asks for a percentage and an input and writes the pair of guide §5, e.g. for 5 %:
     `-0.05 times {x.target}` and `0.05 times {x.target}` (limits on a deviation from the target).
   * **Walkthrough**: the Step 6 fields (purpose, equipment, steps, notes, manufacturer notes) as
     plain lists. Stage C replaces this group.
   * **Live preview**: the testing dialog's own test card (§8.5) fed by sample readings through
     `SuiteTestEvaluator`; a small table of "other results" for `{test.…}` variables; a unit picker
     for `{unit.…}`.
   * **Problems** strip: the validator's problems for the edited test, re-run 300 ms after the last
     change; the whole suite is validated on save and publish.

**Suite header editor** (shown when no test is selected): name, description, general notes,
equipment, suite constants (id, value, unit, label, symbol).

### 8.2 Editing in an override layer

With a layer chosen in Scope, the outline shows that scope's **resolved suite**: each test is
tinted by origin (base, make layer, model layer), and the editor shows the selected test **side by
side with the base test**, changed fields highlighted. Toolbar: Add Test Here, Override This Test,
Remove In This Scope, Revert To Base.

The administrator edits the resolved test; the op is derived, never written by hand. The
implementation plan has Step 6 write this function and the scope's basic editing (pick a layer,
edit the resolved test with the base value beside each changed field), so Stage B adds the tinted
outline, the side-by-side comparison and the toolbar on top of it:

`OverrideOpBuilder.Derive(SuiteTest? baseTest, SuiteTest? edited, string? afterId) → OverrideOp?`

| Base | Edited | Result |
|---|---|---|
| present | equal | `null` (no op; an existing op is dropped) |
| present | same id and kind, fields differ | `patch` with the smallest JSON Merge Patch (inputs keyed by id, Stage A §3.1) |
| present | kind differs | `replace` |
| present | absent | `remove` |
| absent | present | `add` with `after` |

Property that tests pin: for every pair, `Resolve(base + Derive(base, edited)) == edited`.

### 8.3 New-test patterns

**Suggest From Pattern** creates a ready test (inputs, formula, limits, symbols), then opens it in
the editor. `TestPatterns.Create(TestPattern pattern, PatternOptions options) → SuiteTest`:

| Pattern | Formula written |
|---|---|
| Percent error vs target | `percenterror({x}, {x.target})`, limits `-p` and `p` |
| Coefficient of variation | `{x.cov} times 100`, max only |
| Deviation vs target | `deviation({x}, {x.target})`, limits as numbers in the result unit |
| Within ± of target | `deviation({x}, {x.target})`, limits `-p/100 × target` and `p/100 × target` as in §8.1 |
| Linearity | `linearity({output}, {setting})` |
| Interpolated half-value | `halfvalue({thickness}, {reading})` |
| Checklist | kind checklist, three placeholder items |
| Informational | kind informational, `{x.average}` |

### 8.4 Try, publish, library

* **Try This Draft On Unit…**: pick a unit of the suite's modality; the testing dialog opens on the
  draft definition resolved for that unit (its make, model and unit attributes, with the draft's
  override layers) in **trial mode**: the title reads "Trial run: nothing is saved",
  Save Draft, Complete and Export PDF are hidden, and closing discards everything.
* **Publish** keeps the Step 6 flow (problems, warnings to acknowledge, diff, change note, confirm)
  and ends with an optional **Add To Release…** (pick a draft release, or create the next one).
* **Test Library** tab. Table `TestLibrary` (ID, Name, Modality nullable, Definition (JSON, one
  test, schema as §7), ModifiedDate, ModifiedBy), owned by the static class `TestLibrary`
  (`Models/Testing/Suites/`). Save To Library copies a
  suite test in; Add To Suite… copies a library test into the draft (its id is made unique). The
  same test editor edits a library test. Copies are independent: a library edit changes no suite.
  Library changes are not audited (like draft edits).

### 8.5 Shared pieces and behaviour

* `DraftEditorViewModel<T>` (`ViewModels/Designer/`): the working copy, `IsDirty`, Undo / Redo on a
  stack of serialised snapshots (100 deep; edits within one second in the same field are one
  entry), and autosave of the draft row every 2 minutes while dirty. Stage D reuses it for report
  templates. The clock and timer are injected so tests don't wait.
* **No unsaved-changes prompt.** A draft is not live, so the designer saves it when the
  administrator leaves the page (the page view model's `Dispose`, which `HomeViewModel` already
  calls) or switches suite, and Undo covers mistakes. On app exit the open designer is flushed from
  the `desktopLifetime.Exit` handler in `App.axaml.cs`, **before** the exit backup, so the backup
  holds the latest draft. This avoids adding a navigation veto to the shell (§12).
* The testing dialog's test card and inputs template are moved out of `TestSessionEditorView` into
  `Views/TestEntryCard.axaml` so the dialog and the live preview draw the same control.
* Shortcuts: Ctrl+S save, Ctrl+N new test, Ctrl+Shift+I new input, F2 rename, Ctrl+D duplicate,
  Ctrl+P publish, Ctrl+Z / Ctrl+Y, Ctrl+Space completion.
* Drag and drop follows the DICOM Viewer's series list (`ViewerSeriesTab.axaml.cs`): 4 px
  threshold, press args kept for `DragDrop.DoDragDropAsync` (`CODEBASE.md` §14.3). The inputs grid
  follows the TreeDataGrid pitfalls there.
* View models hold no Avalonia type; moves are methods (`MoveTest(id, section, index)`) that the
  view calls, so they are tested without a window.

## 9. For physicists

* **View Suite** on the unit's Testing tab: a read-only dialog of the suite that unit gets for the
  signed-in user (suite assignment and layers shown as on the tab): sections, tests, typeset
  formulas, limits, criteria and walkthrough. `SuiteViewerViewModel`.
* **Testing dialog**: each walkthrough entry gains a **Calculation** block with the typeset formula
  and limits (`MathBlock`). The Tests tab is unchanged.
* **Release notes panel.** After sign-in, when the user's effective release differs from the one
  they last saw, a dialog "What changed in your tests" lists, per modality the user has units for,
  the suite version change with `SuiteDiff.Summary()` and the change notes of the versions in
  between. Dismissing stores the release. Table `UserReleaseNotices` (UserID PK, ReleaseID,
  SeenDate), owned by `ReleaseManager`, deleted with the user in `UserManager.DeleteUser`. The first
  sign-in after Stage B stores the current release without showing anything.

## 10. Cross-cutting

* **Schema**: `TestLibrary`, `UserReleaseNotices`, column `TestSessions.UnitAttributes`. Additive,
  with migration tests. Both tables are created with the suite tables (`SuiteSeeder`'s schema
  step). `Olympus.Sync.Contracts.SyncSchema` lists every table with its columns, so the same change
  adds `TestLibrary` as a root like `TestSuites`, `UserReleaseNotices` as a child of `Users` like
  `UserReleasePins`, and `UnitAttributes` to the `TestSessions` column list; the sync schema tests
  must pass.
* **Access**: every write `EnsureAdministrator`; View Suite and the release notes panel are
  read-only for physicists; clients see nothing new.
* **Audit**: unchanged from Stage A (publish, retire, import, release changes). The publish entry's
  diff summary now includes renames.
* **Errors**: the engine stays total. A designer action that fails shows a toast and logs; a draft
  with problems always saves.
* **Threading**: validation is synchronous on the UI thread. Suites are small (the largest seeded
  suite has 9 tests), and only the edited test is validated while typing.
* **Docs**: glossary rows (test designer, Recorded, unit attribute, condition, reading index,
  previous id, test library, trial run, release notes panel; "formula engine" row loses the editor
  engine); `architecture.md` §12 row removed, decision rows for one engine, flat reading keys,
  Recorded, unit attribute snapshot, save-on-leave; `CODEBASE.md` §8.18 rewritten, §8.7 updated,
  new designer section; `docs/user-guide/` page for the Test Suites page; `PageOpeningTests`
  already covers the page (Step 6).

## 11. Steps

Each step is its own branch, 0 errors / 0 warnings, full suite green, board OK before the next.
Approximate new unit tests in brackets.

| Step | Delivers | Spec |
|---|---|---|
| **B1. One engine** | Language of §2.2 in the suite engine; typesetter, editor model, guide loader and controls on the suite AST; differential test; editor engine deleted and its tests ported; guide rewritten. (~70 new, ~230 ported) | §2 |
| **B2. Definition additions** | Schema 2; multi-reading inputs in storage, evaluator, testing dialog, report, demo data, meter import, Start from last; Informational and Recorded through every consumer; unit attributes, conditions and the session snapshot; `previousIds` in history joins and diff. (~75) | §3–§7 |
| **B3. Designer core** | `DraftEditorViewModel<T>`; outline with drag and keyboard moves; test editor groups with `FormulaEditor`, live preview and problems strip; suite header editor; shortcuts; save on leave. (~45) | §8.1, §8.5 |
| **B4. Designer extras** | Layer scope with the tinted outline, side-by-side comparison and toolbar; patterns; trial run; Add To Release; Test Library. (~35) | §8.2–§8.4 |
| **B5. Physicists and docs** | View Suite; Calculation block in the testing dialog; release notes panel; docs and user guide. (~20) | §9, §10 |

## 12. Departures from the 2026-11-07 design

| Design | Stage B | Why |
|---|---|---|
| A separate `TestDesigner` page | The Test Suites page, upgraded in place (B-Q2) | One editor for one kind of data |
| The suite engine is replaced by the S1 engine | The suite engine survives and gains the S1 language | It carries the proven rounding, codes, cross-test rules and differential tests (`architecture.md` §12) |
| `InputData` accepts `{id: value \| [values]}` | Flat keys `<id>#<n>` | `TestResult.Inputs` keeps its type; every stored row and reader stays valid |
| `linearity({x}, {x.target})` with one target | Comparison value may be a list | With one target the target cancels |
| `Users.LastSeenReleaseID` | Table `UserReleaseNotices` | `Users` stays owned by `UserManager` (as Stage A's pins) |
| Unsaved-changes prompt | Save on leave, Undo, autosave | No navigation veto exists in the shell; a draft is not live |
| "What changed in your test protocols" | "What changed in your tests" | Glossary: "protocol" is the legacy name |
| Many drafts per suite | One (Stage A board Q4) | Unchanged decision |
| Two one-day spikes (list drag and drop; Skia fractions) | None | Both exist already (`ViewerSeriesTab`, `MathBlock`) |
| `TestResults` gains ResultKind, DisplayFormat, Detail | `Method = informational`; no new column | Kind is already carried by `Method`; display format is open (O1); detail text is derived on display |

## 13. Open questions and risks

**Open questions** (a recommended default is built unless the board says otherwise):

| # | Question | Default |
|---|---|---|
| O1 | Does any real test need a display format beyond decimals (scientific notation, significant figures)? | No: leave it out. |
| O2 | Maximum readings for `"n"` | 50. |
| O3 | Should W508 (no limits, always passes) need acknowledgement at publish? | No: a plain warning. |

**Risks**

| Risk | Mitigation |
|---|---|
| The merged engine changes a result | Differential test over the guide and every seeded formula before the old engine is deleted; Stage A's differential, golden and fuzz tests keep running |
| Recorded is missed by a consumer and counted as a failure or a pass | One test per consumer named in §4, each with a session that holds a Recorded result; the step's review greps every use of `TestStatus.Pass` and `TestStatus.Fail` (13 files today) |
| Flat reading keys confuse older code paths (CSV export, meter import) | Tests for each reader with a multi-reading session; the legacy reader ignores `#` keys it doesn't know |
| A condition silently drops a test | Missing values keep the test and raise a notice; W507 at authoring; the resolved suite is shown in View Suite |
| The designer grows past its panes | No free canvas, no linked library tests, no display format; Stage C owns the walkthrough editor |
| `TestSessionEditorViewModel` grows further | Readings and trial mode go into `TestInputViewModel` / a `SessionMode` value; the test card moves to its own view |
