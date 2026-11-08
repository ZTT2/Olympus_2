# Test suite designer, report designer, releases — design

Date: 2026-11-07 · Status: approved in conversation, awaiting written review · Owner: Zack

## 1. Purpose

Olympus ships sample test protocols as JSON files with placeholder limits. The practice needs its
own, real tests: defined in the app by administrators, versioned, adjusted per make and model,
with editable walkthrough instructions and images, a customisable report, and control over which
version each physicist uses. This design replaces the JSON protocol files with **versioned test
suites**, adds a **formula language** for calculations, a **Test Designer**, a **Report Designer**
built on block-based templates, and **releases** that bundle suite and template versions for
assignment to users.

Success looks like: an administrator can author a complete modality suite without editing files,
publish it, see exactly what changed, put it in a release and roll it out to chosen users; a
physicist runs it in the existing testing dialog with typeset formulas and illustrated steps; the
PDF matches the practice's own layout; every historic session still renders as it was run.

Out of scope (hooks only in v1): accreditation layouts (ACR/MQSA), DICOM input mappings (see
`claude/dicom-import-plan.md` phase 4), linked (non-copy) library tests, free-form report canvases.

## 2. Glossary of new terms

| Term | Definition | Code |
|---|---|---|
| Test suite | The set of tests for one unit modality. Replaces *test protocol*. | `TestSuite`, table `TestSuites` |
| Suite version | One revision of a suite: Draft, Published (immutable) or Retired. | `TestSuiteVersion`, table `TestSuiteVersions` |
| Definition | The JSON document of a suite version: sections, tests, walkthroughs, constants, overrides. | `SuiteDefinition` |
| Override | A make or make+model layer of ops (add / replace / patch / remove) applied over the default tests. | `SuiteOverride`, `OverrideOp` |
| Resolved suite | The tests a given unit actually gets: default + its make ops + its make+model ops. | `ResolvedSuite`, `SuiteResolver` |
| Formula | A Typst-math expression with `{path}` references that computes a result, a limit or a condition. | `Formula*` in `Models/Testing/Formulas/` |
| Reference | A `{…}` variable inside a formula: `{kvp80.average}`, `{test.hvl.result}`, `{unit.hasTomo}`, `{const.mu0}`. | `ReferencePath` |
| Symbol | Typst math for how an input, constant or attribute is typeset. | `TestInput.Symbol` |
| Result kind | Numeric (formula), Checklist, or Informational (recorded, no pass/fail). | `ResultKind` |
| Test library | Reusable test definitions copied into suites. | table `TestLibrary` |
| Report template / template version | A block-based PDF layout and its Draft/Published/Retired revisions. | `ReportTemplate`, `ReportTemplateVersion` |
| Block | One element of a template: text, table, image, columns … | `ReportBlock`, `IBlockRenderer` |
| Release | A published bundle: per modality, one suite version and one template version. | `Release`, tables `Releases`, `ReleaseItems` |
| Practice default release | The release used by every user who isn't pinned. | `AppSettings.DefaultReleaseID` |
| Pinned release | A release assigned to one user, overriding the default. | `Users.ReleaseID` |
| Change note | Text recorded when a version or release is published. | `ChangeNote` |
| Release notes panel | One-time "What changed in your test protocols" shown after a user's release changes. | `ReleaseNotesViewModel` |

`glossary.md` gets these rows; "Known drift" records `TestProtocol` → `TestSuite` until the old
names are gone.

## 3. Domain model and storage

### 3.1 Tables (all created by their managers from `DatabaseSchema.EnsureCreated`; columns added with `Db.HasColumn` + `ALTER TABLE`)

| Table | Owner | Columns |
|---|---|---|
| `TestSuites` | `SuiteManager` | ID, Modality (unit type string as in `Units.Modality`), Name, Description, CreatedDate |
| `TestSuiteVersions` | `SuiteManager` | ID, SuiteID, VersionNumber, State (Draft/Published/Retired), Definition (JSON), ChangeNote, CreatedDate, ModifiedDate, PublishedDate, PublishedBy, RetiredDate |
| `TestLibrary` | `SuiteManager` | ID, Name, Modality (nullable), Definition (JSON, one test), ModifiedDate |
| `ReportTemplates` | `ReportTemplateManager` | ID, Name, Scope (modality or `Any`), Description, CreatedDate |
| `ReportTemplateVersions` | `ReportTemplateManager` | ID, TemplateID, VersionNumber, State, Layout (JSON), ChangeNote, dates, PublishedBy |
| `Releases` | `ReleaseManager` | ID, Name, State (Draft/Published/Retired), Notes, dates, PublishedBy |
| `ReleaseItems` | `ReleaseManager` | ReleaseID, Modality, SuiteVersionID, TemplateVersionID (PK ReleaseID+Modality) |
| `AppSettings` | `ReleaseManager` (first user) | Key, Value — `DefaultReleaseID` |
| `Users` (+) | `UserManager` | ReleaseID (nullable), LastSeenReleaseID (for the release notes panel) |
| `TestSessions` (+) | `TestManager` | SuiteVersionID, TemplateVersionID, ReleaseID |
| `TestResults` (+) | `TestManager` | ResultKind, DisplayFormat, Detail; `InputData` accepts `{id: value | [values], "id:target": value}` |

Relationships are enforced in code as elsewhere. A Published version is never deleted; a Draft
version may be deleted only while no session references it. Retiring a version is refused while a
Published release includes it.

### 3.2 Definition JSON (suite version)

```json
{
  "schema": 2,
  "name": "CT annual survey", "description": "…",
  "equipment": ["Ion chamber", "CT dose phantom"],
  "generalNotes": ["…"],
  "constants": [ { "id": "mmAlPerMmCu", "value": 30.5, "unit": "", "symbol": "k_(\"Al/Cu\")" } ],
  "sections": ["Generator", "Image quality"],
  "tests": [
    {
      "id": "kvpAccuracy", "previousIds": [], "name": "kVp accuracy", "section": "Generator",
      "kind": "numeric", "reference": "AAPM Report 74", "criteria": "Within ±5 % of set value.",
      "when": null,
      "inputs": [
        { "id": "kvp80", "label": "Measured at 80 kVp set", "readings": "1", "unit": "kVp",
          "nominal": 80, "symbol": "\"kVp\"_80", "dicom": null }
      ],
      "formula": "({kvp80.average} - {kvp80.target}) / {kvp80.target} times 100",
      "resultUnit": "%", "decimals": 1, "displayFormat": null,
      "limits": { "min": "-5", "max": "5" },
      "walkthrough": {
        "purpose": "…", "equipment": ["…"],
        "steps": [ { "text": "…", "image": "TestSuites/images/3f2a….png", "caption": "…" } ],
        "notes": ["…"]
      },
      "sample": { "spread": 0.012, "bias": 0.004 }
    }
  ],
  "overrides": [
    { "make": "Siemens", "model": null,       "ops": [ { "op": "patch", "id": "kvpAccuracy", "fields": { "limits": { "min": "-4", "max": "4" } } } ] },
    { "make": "Siemens", "model": "Ysio Max", "ops": [ { "op": "add", "after": "kvpAccuracy", "test": { … } }, { "op": "remove", "id": "timerAccuracy" } ] }
  ]
}
```

* `readings`: `"1"`, a fixed count `"3"`, or `"n"` (as many as entered).
* `limits.min` / `limits.max`: a number string or a formula; either may be null (open).
* Checklist tests have `items: ["…"]` instead of `inputs`/`formula`/`limits`.
* Informational tests have inputs and a formula but no limits.
* `sample` keeps the demonstration-data parameters.
* Images are relative paths under the data folder (`architecture.md` §5.5); files are never
  overwritten (GUID names), so old versions keep their pictures.

### 3.3 Storage rationale

Versions are snapshots; JSON-in-a-row keeps them immutable, diffable and importable without a
migration per designer feature (same pattern as `FloorplanData` and `ReferenceUnitModels.Data`).
Results stay in `TestResults` rows keyed by `TestID` with the name, unit, limits, kind and detail
snapshotted, so new tests need no schema change and old sessions render as run. History joins on
`TestID IN (id ∪ previousIds)`.

## 4. Formula language

Full specification and examples: `docs/formula-language.md` (embedded as a resource; the
designer's Formula reference panel renders it; the parser tests are generated from its examples).

Summary:

* **Syntax**: a documented subset of Typst math. Variables are always `{path}` references; bare
  words are Typst functions, operators and symbols. Juxtaposition multiplies (`2 {x}`).
  Operators `+ - / ^ times dot *`, `sqrt root abs floor ceil round`, `sum_(i=1)^(…) …`,
  `product`, `max min avg sd median` (as functions), comparisons (`<= >= = != lt.eq gt.eq eq.not`),
  `and or not`, `cases(a "if" c, b "otherwise")`, strings, numbers (`1.5`, `1e-3`,
  `1 times 10^(-3)`), `//` comments. Not supported: `#` code mode, markup, user functions.
* **References**: `{input}` (list or single reading), `{input.average|mean|sd|cov|min|max|range|
  sum|count|median|first|last|worst}`, `{input.target}`, `{input.1}`, `{input.i}` (inside sum/
  product), `{test.<id>.result}`, `{unit.<attribute>}` (reference-model field values plus make,
  model, serial), `{const.<id>}` (suite constants, built-in `pi`, `e`).
* **Physics helpers**: `interpolate(xs, ys, at)`, `halfvalue(thicknesses, readings)`,
  `linfit(xs, ys)` (→ slope, intercept, r2 via `_1 _2 _3`), `percenterror(x, t)`, `deviation(x,
  t)`, `cov(x)`, `linearity(x, t)`, `worst(x)`.
* **Values**: numbers, booleans, lists. Division by zero, a missing reading, a non-finite result or
  a type error makes the test **Incomplete** with a detail message; the evaluator never throws to
  the UI.
* **Validation** (`FormulaValidator`, on keystroke for the edited test and on publish for the
  suite): parse; every reference resolves; properties match the referenced kind; `{test.*}` points
  at an earlier test; no cycles; arity and list/number types where static. Errors carry position
  and, where possible, a suggestion ("`.avg` — did you mean `.average`?") with click-to-fix.
* **Implementation**: `Models/Testing/Formulas/` — `FormulaLexer` (tokens with classes used for
  colouring), `FormulaParser` → AST, `FormulaEvaluator`, `FormulaFunctions`, `FormulaValidator`,
  `FormulaTypesetter` (AST → layout tree). Pure, no UI or database dependency.
* **Typesetting**: `Controls/MathBlock.cs` draws the layout tree with Skia text primitives:
  fractions, sub/superscripts, radicals, stretched brackets, Σ/Π with limits, cases braces, Greek,
  upright operator names. The same tree renders to `SKBitmap` for QuestPDF. References typeset
  with their Symbol and a property decoration (average → overline, sd → `sigma_(…)`, count →
  `n_(…)`, target → superscript `"set"`, `.i` → subscript `i`, max/min → `max(…)`). "Shown work"
  substitutes values for references.
* **Editor**: `Controls/FormulaEditor.cs` — TextBox plus a highlighted overlay built from lexer
  tokens; theme resources per token class (input blue, test purple, unit attribute teal, constant
  orange, function bold accent, number green, string grey italic, comment muted, error red
  underline with hover message); matching-bracket highlight; `{` and `.` autocomplete; Ctrl+Space.
  The typeset preview reuses the four reference hues.
* **Migration**: the seed importer rewrites the six old methods: `value` → `{x.average}`,
  `percentError` → `percenterror({x}, {x.target})`, `deviation` → `deviation({x}, {x.target})`,
  `cov` → `{x.cov}`, `linearity` → `linearity({x}, {x.target})`, `checklist` → kind checklist.
  Golden test: every demo-data session re-evaluates to identical values and statuses.

## 5. Overrides, lifecycle, releases, assignment

* **Resolution**: `SuiteResolver.Resolve(version, make, model)` applies default → make ops →
  make+model ops (case/whitespace-insensitive matching) and records each test's origin
  (default / make / model) for the dialog tag and report footnote. Cached per (version, make,
  model). Manufacturer notes are `patch` ops on `walkthrough.notes`.
* **Lifecycle**: Draft (editable, admins only, many per suite, cloned from any version) →
  Published (immutable; `SuiteValidator` must pass: unique ids; ids stable vs. previous published
  or declared in `previousIds`; every formula valid; `{test.*}` earlier; limits or Informational;
  ≥ 1 walkthrough step; override targets exist; images on disk) → Retired (hidden from new
  releases). Publish shows the full error list, the diff and asks for a change note; audited.
* **Releases**: Draft/Published/Retired; one item per modality; release validation requires
  Published item versions and template blocks that name tests to match the suite. "Create next
  release" clones the default and pre-selects each suite's newest published version. A release
  needn't cover every modality: resolution falls back to the default release's item, else the
  unit is *not testable* with a clear message.
* **Assignment**: `AppSettings.DefaultReleaseID`; `Users.ReleaseID` nullable pin (a Draft
  release may be pinned for a trial). `ReleaseManager.ResolveFor(user, modality)` →
  `(suiteVersion, templateVersion, release)`. Admin › Users gets a Release picker; the Releases
  page lists who is pinned where.
* **Sessions**: stamped with `SuiteVersionID`, `TemplateVersionID`, `ReleaseID` at creation; a
  draft session finishes on its version; Retest Failed uses the original session's version.
  Legacy sessions resolve to imported version 1 of their modality.
* **Diff**: `SuiteDiff.Compare(a, b)` → added / removed / changed tests with field-level changes
  and override changes; `TemplateDiff` for blocks. Shown before publish, when picking versions
  for a release, and stored as the audit value.
* **Import / export**: `.olympus-suite.json` (definition + images base64; zip when large);
  import creates a suite or a new draft version (matched by name + modality) and re-homes images.
  Releases export as bundles. The first-run seed uses this path.
* **Release notes panel**: on sign-in, if `Users.LastSeenReleaseID` differs from the user's
  effective release, show "What changed in your test protocols" built from the stored diffs
  between the two releases' items; dismiss sets `LastSeenReleaseID`.
* **Access**: designers, releases and assignment need `ClientAccess.EnsureIsAdministrator()`
  (new) and sidebar rules. Physicists get read-only **View suite** from the unit's Testing tab
  (typeset formulas, walkthrough). Clients see nothing new.
* **Audit**: publish, retire, release publish/change, assignment, import — with the diff summary.
  Draft edits are not audited.

## 6. Test Designer (page `TestDesigner`, Administrator)

Tabs: **Suites**, **Test Library**.

Suites tab, three panes:

1. **Suite list** — per modality: published version, drafts, releases using it. New draft (from a
   chosen version), Import, Export, Diff, Delete draft, Publish.
2. **Outline** — sections → tests; drag to reorder within/across sections; add/duplicate/remove;
   filter. **Scope** picker (Default / make / make+model) shows the resolved suite with tests
   tinted by origin and a **side-by-side comparison** with the default, changed fields
   highlighted; toolbar: Add test here, Override this test, Remove in this scope, Revert to
   default. Overrides are edited as the resolved result; the view model derives the op.
3. **Test editor** — collapsible groups: Identity (id locked after first publish, Rename… writes
   `previousIds` and shows "N results across M units will move to 'No longer in suite'"; name,
   section, kind, reference, criteria, `when`); Inputs grid (id, label, readings, unit, nominal,
   Symbol, DICOM mapping) or Checklist items; Calculation (FormulaEditor, typeset preview,
   Formula reference flyout, result unit, decimals, display format); Limits (number or formula
   each; "within ± % of target" quick-fill); Walkthrough (purpose, equipment, ordered steps with
   text + image + caption, notes; preview *is* the testing-dialog walkthrough control, with a
   "Fit to tablet width" toggle); Live preview (mini testing-dialog card through the real
   evaluator, sample "other results" table, chosen unit for `{unit.*}`); Problems strip.

**New-test wizard** ("Suggest from pattern"): percent error vs target · coefficient of variation ·
deviation vs target · within ± of target · linearity · interpolated half-value · checklist ·
informational. Writes inputs, formula, limits and symbols; the editor opens for adjustment.

**Try this draft on unit…**: opens the real testing dialog in sandbox mode (nothing saved) against
the resolved draft for a chosen unit.

Suite header editor: name, description, general notes, equipment, constants table, change note.
Publish flow: validate → diff → change note → confirm → optional "Add to release…".

Test Library tab: same editor; Add to suite… (copy), Save to library from any suite test.

QoL: Ctrl+S save, Ctrl+N new test, Ctrl+Shift+I new input, F2 rename, Ctrl+D duplicate, Ctrl+P
publish, Ctrl+Space autocomplete, Undo/Redo (serialised-snapshot stack), autosave every 2 min,
unsaved-changes prompt.

Implementation: `ViewModels/Designer/` (`TestDesignerViewModel`, `SuiteDraftViewModel`,
`TestEditorViewModel`, `InputRowViewModel`, `WalkthroughStepViewModel`, `LibraryViewModel`,
`NewTestWizardViewModel`), shared `DraftEditorViewModel<T>` (dirty, undo, autosave, prompt),
`Views/TestDesignerView.axaml` + pane user controls, `Controls/FormulaEditor.cs`,
`Controls/MathBlock.cs`. List drag/drop via Avalonia `DragDrop` on `ListBox` items with a drop
indicator. TreeDataGrid pitfalls (CODEBASE §14.3) apply to the inputs grid.

## 7. Report templates and Report Designer

### 7.1 Template model (Layout JSON)

```json
{
  "page": { "size": "Letter", "orientation": "portrait", "margins": 36, "font": "Lato", "baseSize": 10 },
  "styles": { "accent": "#1F4E79", "tableStripe": true },
  "header": [ … ], "body": [ … ], "footer": [ … ]
}
```

Block: `{ "type", "id", "props", "when": "<formula over {session.*}>|null", "tags": ["internal"], "children": [...] }`.

Catalogue (v1): `text` (tokens from `ReportTokens`: `{site.*}`, `{unit.*}`, `{session.*}`,
`{user.*}`, `{suite.*}`), `heading`, `image`, `columns` (2–3), `infoPanel` (Site / Unit / Session /
Physicist / Instruments), `resultBadge`, `summaryTable` (chosen columns incl. previous value and
change; filter all/failed/section), `readingsBySection` (readings, targets, criteria, detail,
optional typeset formula + shown work, optional walkthrough images), `formula`, `chart` (history
or pass rate, LiveCharts → bitmap), `followUps`, `signature`, `notes`, `spacer`, `rule`,
`pageBreak`. The default template reproduces today's PDF (golden text comparison).

### 7.2 Renderer

`Services/Reporting/ReportRenderer.cs` walks the tree and emits QuestPDF; one `IBlockRenderer`
per type in a dictionary. `TestReportService.GeneratePdf` = resolve template version → render.
Bitmaps (charts, maths) are produced on the UI thread, the PDF off it. A failing block renders a
visible "block failed: …" box rather than failing the export. Client Report Viewer renders the
same template without `internal`-tagged blocks. Fonts: shipped Lato plus embeddable system fonts;
missing font → Lato with a warning.

### 7.3 Report Designer (page `ReportDesigner`, Administrator)

Panes: **Templates** list (versions, state, releases using it; New, Clone, Import, Export,
Publish, Diff) · **Canvas** (page-shaped, header/body/footer regions, blocks as nested cards in
reading order with compact live content from the sample session; palette → canvas insert, card
drag to reorder or into a `columns` child, drop indicator, Delete, Ctrl+Z/Y; **estimated
page-break markers** from the last preview render) · **Properties** (props form, `when`, tags;
page settings when nothing selected). **Preview** renders the real PDF for a chosen session into
`DocumentViewer`, with a Client view toggle. Scope validation: test-specific blocks must match the
suite in the release (checked at release time; warned in the designer against the current
published suite).

Implementation: `ViewModels/Reporting/` (`ReportDesignerViewModel`, `TemplateDraftViewModel` on
`DraftEditorViewModel<T>`, `BlockViewModel` per type, `BlockPaletteViewModel`),
`Views/ReportDesignerView.axaml`, `Controls/BlockCanvas.cs` (view-model free of Avalonia types),
`Services/Reporting/` renderers, `ReportTokens`. Images under `ReportTemplates/images/`.

## 8. Migration (first run after upgrade)

1. Create tables.
2. If `TestSuites` is empty: for each shipped `TestProtocols/*.json`, prefer the data-folder copy
   if it differs; import as suite + Published version 1 ("Imported from <file>"); manufacturer
   notes → `patch` ops; methods → formulas. Create default report template v1. Create release
   "Imported protocols" (Published) and set `DefaultReleaseID`.
3. Back-fill `TestSessions.SuiteVersionID` / `TemplateVersionID` by modality.
4. Delete `TestProtocolService`; rename the data folder's `TestProtocols/` to
   `TestProtocols.imported/`.
5. Golden tests: demo-data sessions re-evaluate identically; default template text equals the old
   PDF's.

## 9. Cross-cutting

Access (`EnsureIsAdministrator`, sidebar rules, `CanEdit` flags) · Audit (publish/retire/release/
assignment/import with diff summary) · Transactions (publish and release publish atomic; images
written before commit; orphan sweep at start-up) · Threading (PDF and image downscale off the UI
thread; bitmaps on it) · Errors (evaluator → Incomplete with detail; renderer → failed-block box)
· Docs: glossary rows, architecture §5.6/§13/decision record (formula language; JSON snapshots;
releases; block-based reports), CODEBASE §8.1–8.4 rewritten, new §8.18 Designer, §8.19 Reports,
`docs/formula-language.md`.

## 10. Sub-projects

| # | Sub-project | Delivers | Depends on |
|---|---|---|---|
| S1 | Formula language | lexer/parser/evaluator/validator/functions, typesetter, `MathBlock`, `FormulaEditor`, guide, data-driven tests | — |
| S2 | Suites, versions, releases, assignment | tables, model, resolver, lifecycle, releases, pins, migration + golden tests, testing dialog on resolved suites, stamped sessions, View suite, release notes panel | S1 |
| S3 | Test Designer page | suites tab, scope comparison, test editor incl. walkthrough + images, wizard, sandbox try, library, live preview, publish/diff/import/export | S1, S2 |
| S4 | Report templates + renderer | model, block renderers, default template golden test, `TestReportService` and Client Report Viewer on templates, templates in releases | S2 |
| S5 | Report Designer page | palette, block canvas, properties, preview with page-break markers, publish/diff/import/export | S4 |

S1 and S4's model work can proceed in parallel; S3 and S5 are the large UI builds. Two one-day
throwaway spikes first: Avalonia list drag/drop with a drop indicator; Skia fractions and
subscripts. Approximate test growth: 250 (S1 90, S2 60, S3 40, S4 35, S5 25).

Build approach: `VersionedDocumentStore<T>` and `VersionListPane` shared by suites and templates;
`DraftEditorViewModel<T>` shared by both designers; reuse `ImageService`, `DocumentViewer`,
`ExportService`, the shielding chart-to-bitmap path; S1+S2 ship before any designer UI so real
protocols can be authored as JSON through Import with full validation.

## 11. Deferred to v1.1

Linked (non-copy) library tests · `columns` nesting beyond two levels · a `chart` block variant
per section · conditional tests in the UI beyond the `when` field · DICOM mapping UI · ACR/MQSA
accreditation layouts.

## 12. Risks

| Risk | Mitigation |
|---|---|
| Formula evaluator differs from the old one | Golden test over every shipped protocol and demo session before `TestEvaluator` is removed; parser fuzzing (never throws) |
| Typst fidelity expectations | Documented subset; deviations listed in the guide; unsupported syntax → explicit "not supported" error |
| Avalonia drag/drop | Spike first; list/tree drag/drop with indicators, no free canvas; view models free of Avalonia types |
| Report fidelity | Default template golden test before replacing the fixed PDF |
| Scope creep | Hooks not UI for deferred items; library copy-in only |
| Performance | Resolved-suite cache; validate only the edited test on keystroke, whole suite on publish |
