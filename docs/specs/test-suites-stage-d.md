# Test suites — Stage D design spec: test report templates, renderer and report designer

Date: 2026-11-09 · Status: **Draft 1, approved by the board** · Follows Stage C (`docs/specs/test-suites-stage-c.md`)

Stage D makes the test report's layout the practice's own. The fixed PDF of
`Services/TestReportService.cs` becomes a **test report template**: a versioned, block-based layout
that a renderer turns into the PDF. Releases choose a template per modality, test sessions are
stamped with the template version they were created under, and administrators build templates in a
**report designer**.

It is the Stage D cut of `docs/superpowers/specs/2026-11-07-test-suite-designer-design.md`
(sub-projects S4 and S5). Departures are in §12.

> Wording follows `glossary.md`: "report" is overloaded, so this is always the **test report** and
> its **test report template** (short: template, once the context is clear). A template has
> **template versions** (draft, published, retired). One element of a template is a **block**.
> Pictures from an image series on a report are **key images**; a picture placed in a template is a
> **template image**.

## 1. What Stage D assumes

Stages A to C as built, and in particular: `ResolvedSuite`, `SuiteAssignment`, releases with
`ReleaseItems`, session stamping, the one formula engine with `FormulaTypesetter` and
`MathRenderer.RenderPng`, `DraftEditorViewModel<T>` (Stage B §8.5), `ContentImageStore` and
`ExportEnvelope` (Stage C §2, §6), and the lifecycle helper `Data/VersionedStore.cs` that
`SuiteManager` already uses (Stage A Step 4). `ReleaseManager.ResolveFor` answers with an
`AssignmentResult`, which holds the `SuiteAssignment`. The reconciliation rule of Stage B §1
applies here too.

## 2. Storage

### 2.1 Tables and columns (additive; created with the suite tables)

| Table | Owner | Columns |
|---|---|---|
| `ReportTemplates` | `ReportTemplateManager` | ID, Name TEXT UNIQUE, Scope TEXT (a canonical unit modality, or `Any`), Description, CreatedDate, CreatedBy |
| `ReportTemplateVersions` | `ReportTemplateManager` | ID, TemplateID, VersionNumber INTEGER NULL (set at publish), State, SchemaVersion, Layout TEXT (JSON), ContentHash, BasedOnVersionID, ChangeNote, Source, CreatedDate, CreatedBy, ModifiedDate, PublishedDate, PublishedBy, RetiredDate, RetiredBy. Unique index (TemplateID, VersionNumber); partial unique index on TemplateID where State = 'Draft' |
| `ReleaseItems` (+) | `ReleaseManager` | TemplateVersionID INTEGER NULL |
| `TestSessions` (+) | `TestManager` | TemplateVersionID INTEGER NULL |

`Olympus.Sync.Contracts.SyncSchema` gains both tables (roots, like `TestSuites` and
`TestSuiteVersions`) and the two columns in its `ReleaseItems` and `TestSessions` lists.

### 2.2 Lifecycle

The same rules as suite versions (Stage A §5), through `VersionedStore`: at most one draft per
template; publish validates (§6), needs a change note, numbers, computes the canonical JSON and its
SHA-256, and audits with the `TemplateDiff` summary; published is immutable; retire is refused
while a published release includes the version; a template with a published version is never
deleted. Audit entity `ReportTemplateVersion` (publish, retire, import). Writes need
`ClientAccess.EnsureAdministrator`.

### 2.3 The Standard template

* The layout that reproduces today's PDF ships as the embedded resource
  `ReportTemplates/standard.json`.
* A seed step (after the suite seed, marker `AppSettings['ReportTemplateSeedCompleted']`) creates
  the template **Standard** (scope `Any`) with published version 1 from it (`PublishedBy` =
  `system`, deterministic `Uid`).
* **A null `TemplateVersionID` always means Standard version 1**, on a release item and on a test
  session. Published releases are therefore not touched by the upgrade, and every session created
  before Stage D keeps rendering as it did. A later Standard version 2 changes nothing for them.
* If the seed failed or Standard v1 can't be read, `ReportTemplateManager.StandardLayout()` returns
  the embedded layout, so a test report can always be made.
* `Releases.ReportTemplate` and `TestSessions.ReportTemplate` (Stage A's text, always `standard`)
  are no longer read; they stay in the tables.

## 3. Layout format (schema version 1)

```json
{
  "page":   { "size": "Letter", "orientation": "portrait", "margins": 43.2, "font": "Lato", "baseSize": 9 },
  "styles": { "accent": "#1F4E79", "tableStripe": true },
  "header": [ … ], "body": [ … ], "footer": [ … ]
}
```

A block:

```json
{ "type": "summaryTable", "id": "b12", "props": { … }, "when": null, "tags": [], "children": null }
```

* `page.size` `Letter` or `A4`; `orientation` `portrait` or `landscape`; `margins` in points
  (18–72); `baseSize` 8–12. `font` is a font family name; a family that isn't installed where the
  PDF is made falls back to Lato with warning W651 in the designer and one log line.
* `id`: unique in the layout, `b` + a number, given by the editor and never reused; diffs and
  page-break markers key on it.
* `when`: null, or a boolean formula over **session variables** (§3.3). False → the block is left
  out.
* `tags`: `internal` is the only tag in this version (§5.3).
* `children`: only for `columns`: an array of 2 or 3 columns, each an array of blocks.
* Unknown properties and unknown block types are errors on import (R601, R607), as for suites.

### 3.1 Block catalogue

`BlockCatalogue` (`Models/Reporting/BlockCatalogue.cs`) is the single description of every block
type: its name, icon, where it may be placed, and its properties with kind, default and range. The
validator, the palette, the properties pane and the defaults all read it.

| Type | Properties (default) | Notes |
|---|---|---|
| `text` | `text` (token text, §3.2), `style` (`body` \| `title` \| `subtitle` \| `caption` \| `small`), `align` (`left`), `size` (null = the style's), `semibold` (false), `letterSpacing` (null) | the last three refine a style; the Standard template's header needs them |
| `heading` | `text`, `level` 1–3 (2) | section heading with the accent rule |
| `image` | `image` (stored path), `width` pt (null = fit), `align`, `caption` | template image, §3.4 |
| `columns` | `widths` (relative numbers, 2 or 3) | holds `children`; may sit inside one other `columns` at most |
| `letterhead` | — | the practice brand; drawn once, on the first page |
| `infoPanel` | `title`, `rows`: list of `{ label, value }` where `value` is token text | an empty value prints "—"; palette presets "Equipment" and "Test" insert today's two panels |
| `instruments` | `title` ("Test equipment"), `hideWhenEmpty` (true) | the test equipment used, with calibration due dates |
| `resultBadge` | `showCounts` (false) | the overall result |
| `summaryTable` | `title` ("Summary of results"), `columns` (ordered subset of `number, test, section, result, limits, status, previous, change, notes`; default the first six, as today), `filter` (`all` \| `failed` \| `section`), `section`, `groupBySection` (false) | |
| `readings` | `title` ("Readings"), `sections` (null = all), `groupBySection` (false), `showTargets` (true), `showCriteria` (true), `showNotes` (true), `showFormula` (false), `showWork` (false), `showStepImages` (false), `skipNotPerformed` (false) | readings per test, as today for tests with readings or notes; typeset formula and "shown work" are bitmaps (§4.1) |
| `formula` | `testId`, `showWork` (false) | one test's typeset formula |
| `chart` | `title`, `kind` (`history` \| `passRate`), `testId` (history only), `sessions` 2–30 (10), `height` pt (160) | |
| `keyImages` | `title` ("Images"), `perRow` 1–3 (2), `showCaptions` (true), `hideWhenEmpty` (true) | the session's key images |
| `followUps` | `title` ("Follow-ups"), `filter` (`open` \| `all`), `hideWhenEmpty` (true) | follow-ups of this session |
| `notes` | `title` ("Notes"), `source` (`session` \| `suite`), `hideWhenEmpty` (true) | session notes, or the suite's general notes |
| `signature` | `lines` (token text each; default `["Medical physicist[[: {session.physicist}]]", "Date"]`), `showSigned` (true) | sign-off lines; when the session is signed and `showSigned` is on, prints the signature, its date and the amended note instead, as today |
| `spacer` | `height` pt (12) | |
| `rule` | `thickness` (0.75), `color` (`muted` \| `accent`) | |
| `pageBreak` | — | body only |

Placement: the header and footer hold only `text`, `heading`, `image`, `columns`, `letterhead`,
`rule` and `spacer`. A column holds anything the region allows except `pageBreak` and a third
level of `columns`. A violation is R604.

### 3.2 Tokens in text

Text properties may contain tokens in braces. They are replaced with text, never calculated.
`ReportTokens.Expand(string text, ReportContext context)`; an unknown token is R602.

| Group | Tokens |
|---|---|
| Site | `{site.name}` `{site.facility}` `{site.address}` (both address lines) `{site.city}` `{site.state}` `{site.zip}` |
| Unit | `{unit.label}` `{unit.make}` `{unit.model}` `{unit.serial}` `{unit.localId}` `{unit.modality}` `{unit.room}` |
| Session | `{session.testDate}` `{session.testDateLong}` `{session.testType}` `{session.status}` `{session.overall}` `{session.physicist}` `{session.version}` `{session.signedBy}` `{session.signedCredentials}` `{session.signedDate}` `{session.amendmentReason}` `{session.passCount}` `{session.failCount}` `{session.recordedCount}` `{session.notDoneCount}` |
| Suite | `{suite.name}` `{suite.version}` `{release.name}` |
| Other | `{user.name}` `{user.credentials}` (who makes the PDF), `{now}`, `{page.number}`, `{page.count}` |

Dates use the current culture's short form (`testDateLong` the long form), as today.

**Optional segment.** Text inside `[[ … ]]` is dropped when any token in it is empty, so
`{site.name} · {unit.modality}[[ · Room {unit.room}]]` prints no dangling "· Room" for a unit
without a room. Today's title line and sign-off line need this.

### 3.3 Session variables in `when`

A block's `when` is a boolean formula in the formula engine with one extra variable family, allowed
only here: `{session.overall}` (text), `{session.testType}` (text), `{session.status}` (text),
`{session.failCount}`, `{session.passCount}`, `{session.recordedCount}`, `{session.imageCount}`,
`{session.instrumentCount}` (numbers), `{session.isRetest}`, `{session.isSigned}`,
`{session.hasNotes}` (booleans). Example: `{session.overall} = "Fail"`. Engine change:
`VariableKind.Session`, `FormulaScope.Session`, `FormulaPart.BlockWhen`. An invalid `when` is R605.
A `when` that fails to evaluate keeps the block and logs a warning.

### 3.4 Template images

Stored through `ContentImageStore("ReportTemplates/images")` (Stage C §2): content-named PNG files
in the asset folder, never overwritten, swept when unreferenced and older than 30 days.

## 4. Renderer

### 4.1 Shape

```csharp
namespace Olympus_2.Services.Reporting;

public sealed record RenderOptions(bool ClientCopy = false, bool Anchors = false);

public interface IBlockRenderer
{
    string Type { get; }
    void Compose(IContainer container, ReportBlock block, ReportContext context);
}

public static class ReportRenderer
{
    public static byte[] Render(ReportLayout layout, ReportContext context, RenderOptions options);
    public static byte[] RenderCombined(IReadOnlyList<(ReportLayout Layout, ReportContext Context)> reports, string title, RenderOptions options);
}
```

* One `IBlockRenderer` per type, in a dictionary keyed by type. `ReportRenderer` walks header, body
  and footer, applies `when`, `tags` and `hideWhenEmpty`, and calls the renderer.
* **A failing block never fails the export.** Each block is composed inside a guard: an exception
  draws a bordered box "This block could not be drawn: <type> (<message>)", logs `[ERROR]`, and the
  rest of the report is made.
* `ReportContext` is plain data (`architecture.md` §13, "A PDF export"): site, unit, session,
  resolved suite (null for an unlinked legacy session), previous session, follow-ups, history
  points for the charts the layout asks for, key images, letterhead, the current user, and
  `Bitmaps` (PNG bytes keyed `formula:<testId>`, `work:<testId>`, `chart:<blockId>`,
  `step:<stored path>`).
* `ReportContextBuilder.CreateAsync(site, unit, session, layout, ct)` builds it on the UI thread:
  database reads, `MathRenderer.RenderPng` for the formulas the layout shows, the charts
  (LiveCharts in-memory `SKCartesianChart` → PNG, fixed report colours, not the app theme), key
  images through `ReportImages`. It prepares only what the layout's blocks need. QuestPDF then runs
  on the thread pool (`architecture.md` §6.8).
* An unlinked legacy session (no suite version) renders from its stored result rows: labels,
  limits and status come from `TestResults`; blocks that need a suite (`formula`, typeset formulas,
  step images) are left out.

### 4.2 Golden test

Before any report code changes, the first task of D1 saves the text of today's PDF for a fixed set
of demonstration sessions (one per modality, plus a retest, a signed and amended session, one with
key images, one with test equipment, one unlinked legacy session, and one on a small fixture suite
with a multi-reading input, an Informational test and a unit without a room) as fixtures in
`Tests/Olympus_2.Tests/Fixtures/reports/`. The golden test renders the same sessions through
Standard v1 and requires the same text per page after normalising white space and the "Generated
…" time. `PdfText.PageTexts(byte[] pdf)` (`Services/PdfText.cs`, Docnet page text) is the reader
for the fixtures, the golden test and the page-break markers (§7.4). The fixed composer is deleted
only when the golden test is green.

### 4.3 Wiring

* `TestReportService` becomes the one entry point, called on the UI thread:

  ```csharp
  public static Task<byte[]> GeneratePdfAsync(Sites site, Units unit, TestSession session, RenderOptions options, CancellationToken ct);
  public static Task<byte[]> GenerateCombinedPdfAsync(IReadOnlyList<(Sites Site, Units Unit, TestSession Session)> reports, string title, RenderOptions options, CancellationToken ct);
  ```

  Each resolves the layout (`session.TemplateVersionID`, else Standard v1), builds the context and
  renders on the pool. The four callers (`TestSessionEditorViewModel`, `UnitTestingViewModel` twice,
  `SiteViewModels`) lose their own `Task.Run`, letterhead and `ReportImages.AttachAsync` code.
* `TestReportData`, `GeneratePdf`, `GenerateCombinedPdf` and `ReportImages.AttachAsync` are removed
  with the fixed composer; `DefaultFileName` and `ReportImages.ForSessionAsync` stay.
* A combined site PDF renders each test report with its own template into one document.

## 5. Releases, sessions and copies

### 5.1 Releases

* The Releases tab gains a **Template** column per modality: a picker of published template
  versions whose scope is that modality or `Any`; empty means Standard v1.
* Release publish validates each item's template against its suite version: every test id and
  section the template names must exist in the resolved base suite (R603).
* `ReleaseDiff` reports template changes; the release notes panel adds "Report layout changed" for
  a modality whose template version changed.

### 5.2 Sessions

`ReleaseManager.ResolveFor` returns the item's template version in the `SuiteAssignment`; it is
stamped as `TestSessions.TemplateVersionID` when the session is created. Every later PDF of that
session (after an amendment, from the Client Report Viewer, in a site batch) uses the stamped
version, so a report can be reproduced. A retest takes the original session's template.

### 5.3 Client copy and internal blocks

A block tagged `internal` is left out of a **client copy**. A user with the Client access level
always gets a client copy. For physicists and administrators, View Report and Export PDF make a
client copy unless **Internal Copy** is ticked (the safe default: internal content is never sent
out by accident). See open question O1.

## 6. Template validation

| Code | Kind | Message (example) |
|---|---|---|
| R601 | error | `Unknown block type 'summryTable'` |
| R602 | error | `Unknown token {unit.serialNo} — did you mean {unit.serial}?` |
| R603 | error at release publish; warning in the designer | `Block b14 names test 'hvl', which CT annual survey v3 doesn't have` |
| R604 | error | `A page break can't be placed in the header` |
| R605 | error | `Condition of block b9: Unknown variable {session.fails}` |
| R606 | error | `Block b3 names a picture that is missing` |
| R607 | error | `summaryTable.columns: 'prev' is not a column` |
| W651 | warning | `Font 'Calibri' is not installed here; Lato will be used` |

A template whose scope is `Any` may not name a test or a section (R603 as an error at template
publish). `TemplateValidator.Validate(ReportLayout layout, string scope, ResolvedSuite? suite)`.

## 7. Report designer (Report Templates page)

A new administrator page **Report Templates** (`ApplicationPageNames.ReportTemplates`,
`ReportTemplatesViewModel`), opened the same way as the Test Suites page, added to
`PageOpeningTests` and the user guide.

### 7.1 Panes

* **Templates**: the list of templates and their versions (state, releases using each). New,
  New Draft From…, Import, Export, Diff, Delete Draft, Publish, Retire. The version list is the
  `VersionListPane` control extracted from the Test Suites page, so both pages share it.
* **Canvas**: a page-shaped surface with header, body and footer regions. Each block is a card in
  reading order showing its type, a one-line summary from the sample session ("Summary table · 12
  tests, 1 failed") and its tags; `columns` shows its columns side by side with their cards.
* **Palette**: the catalogue's block types and presets. Drag onto the canvas, or select a block and
  double-click / press Enter on a palette entry to insert after it.
* **Properties**: the selected block's properties, its `when` (a `FormulaEditor`) and the
  **Internal** tick; with nothing selected, the page and style settings.
* **Preview**: Refresh Preview renders the real PDF for a chosen session into the existing document
  viewer, with a Client Copy toggle. The session picker lists Complete test sessions of the
  template's scope modality (any modality for `Any`), newest first.

### 7.2 Editing model

* `LayoutEditor` (`Models/Reporting/LayoutEditor.cs`), pure functions over `ReportLayout`:
  `Insert(layout, type, target)`, `Move(layout, blockId, target)`, `Remove`, `Duplicate`,
  `SetProp`, where `target` is (region, parent columns block id or null, column index, position).
  Each refuses a placement the catalogue forbids and returns the problem.
* `ReportDesignerViewModel` and `TemplateDraftViewModel : DraftEditorViewModel<ReportLayout>` (undo,
  autosave, save on leave, as the test designer). They hold no Avalonia type.
* **One generic properties form.** The properties pane is built from the catalogue's property
  descriptions (kinds: text, token text, number, tick, choice, multi-choice, test picker, section
  picker, picture, rows editor). There is no hand-written form per block type.
* `Controls/BlockCanvas.cs` draws the cards and turns pointer gestures into `LayoutEditor` calls:
  drag to reorder or into a column, a drop indicator line, Delete, Alt+Up / Alt+Down, Ctrl+D,
  Ctrl+Z / Ctrl+Y. Drag and drop follows `ViewerSeriesTab.axaml.cs` (`CODEBASE.md` §14.3).

### 7.3 Publish, diff, import and export

* Publish: problems, diff against the previous published version, change note, confirm.
* `TemplateDiff.Compare(ReportLayout a, ReportLayout b)`: page and style changes; blocks matched by
  id: added, removed, moved, changed properties (path, old → new); `Summary()` such as
  "2 added, 1 removed, 3 changed; page: margins".
* Export `*.olympus-template.json` (or `.zip` over 20 MB) through `ExportEnvelope`: format
  `olympus-report-template`, schema version, template name and scope, version details, layout,
  images. Import always creates a draft template version (template created if the name is new).
* **Release bundle**: Export Release writes `*.olympus-release.zip` with `release.json` (name,
  notes, per modality the content hashes of its suite and template versions) and the suite and
  template exports. Import Release imports each as a draft, lists what must be published, and
  enables **Create Release From Bundle** once every item has a published version with the bundle's
  content hash; that creates a draft release with those items. See open question O2.

### 7.4 Page-break markers

Refresh Preview renders with `RenderOptions.Anchors`: each top-level body block is drawn in a
`Layers` container whose extra layer holds its id as 1 pt white text (`@@b12@@`; the bracket glyphs `⟦ ⟧` do not survive PDF text extraction, see AnchorSpikeTests), which does not
change the layout. `PdfText.PageTexts` then gives the pages each anchor appears on. The canvas
shows "Page 2" above the first block of each page and "continues on page 3" on a block that spans
pages. Markers go stale (greyed) as soon as the draft changes.

The first task of D3 is a short spike that proves the anchor text is found per page and that the
layer leaves the layout unchanged. If it fails, markers fall back to the first visible text of each
block, and a block without text takes the page of the block before it.

## 8. Cross-cutting

* **Access**: templates, the designer and release items are administrator-only. Physicists and
  clients only get PDFs.
* **Audit**: template publish, retire and import; release changes already audited (now with the
  template change).
* **Transactions**: template publish is one transaction; pictures are written before the draft that
  names them.
* **Threading**: `ReportContextBuilder` on the UI thread, `ReportRenderer` on the pool; the preview
  uses `LatestOnly<T>` so a slow render never overwrites a newer one.
* **Errors**: failed-block box; a preview that fails entirely shows the message in the preview pane.
* **Docs**: glossary rows (test report template, template version, block, block catalogue, report
  designer, token, session variable, client copy, internal block, template image, Standard
  template); `architecture.md` decision rows (block-based test reports, null means Standard v1,
  client copy default) and §13 rows ("A block type", "A report token"); `CODEBASE.md` §8.8
  rewritten, new report designer section, §14.2 recipe "Add a block type"; user guide page.

## 9. Adding a block type later

One catalogue entry, one `IBlockRenderer`, one canvas summary line, tests. Nothing else changes:
the validator, palette, properties pane, diff and import read the catalogue.

## 10. Steps

| Step | Delivers | Spec |
|---|---|---|
| **D1. Model and renderer** | Golden fixtures; a short spike that draws a LiveCharts chart to PNG off screen; tables, `ReportTemplateManager` on `VersionedStore`, Standard seed; `ReportLayout`, `BlockCatalogue`, `TemplateValidator`, `ReportTokens`, session variables; `ReportContext` and builder; `ReportRenderer` with all 19 block renderers; golden test green. (~60 unit tests) | §2–§4, §6 |
| **D2. Wiring** | `TestReportService` facade and its callers on the renderer; fixed composer deleted; template per release item, release validation, `ReleaseDiff`; session stamping; client copy; combined PDF. (~30) | §4.3, §5 |
| **D3. Report designer** | Anchor spike; `LayoutEditor`; Report Templates page with templates list (`VersionListPane` extracted), canvas, palette, generic properties form, preview and page-break markers; publish and `TemplateDiff`. (~45) | §7.1–§7.4 |
| **D4. Exchange and docs** | Template import and export; release bundle; docs and user guide. (~20) | §7.3, §8 |

## 11. Deferred

Accreditation layouts (ACR / MQSA) · a third level of `columns` · a chart per section · free-form
positioning · tags other than `internal` · per-client templates.

## 12. Departures from the 2026-11-07 design

| Design | Stage D | Why |
|---|---|---|
| 16 block types | 19: adds `letterhead`, `instruments`, `keyImages` | Today's PDF has them; the Standard template must reproduce it |
| `readingsBySection` | `readings`, with `groupBySection` off by default | Today's PDF lists readings in suite order, not by section |
| Tokens only | Tokens plus the `[[ … ]]` optional segment | Today's title and sign-off lines drop a part when a value is empty |
| `infoPanel` of fixed kinds (Site, Unit, Session, Physicist, Instruments) | Rows of label + token text, with presets | One block covers every panel; instruments is a table and gets its own block |
| A `BlockViewModel` per type | One generic form built from `BlockCatalogue` | 19 forms would repeat one pattern; a new block needs no new form |
| Template version on every release item, required | Null means Standard v1 | Published releases and old sessions stay untouched |
| Client Report Viewer hides internal blocks | Client copy for clients always, and by default for everyone | A physicist's exported PDF is what reaches the client |
| Page-break markers "estimated" | Exact, from anchors in the preview render; estimate only as fallback | The preview PDF already knows |
| "Embeddable system fonts" checked | Any installed family; missing → Lato with a warning | No embedding-rights check is available; QuestPDF embeds the subset it uses |
| Shielding chart-to-bitmap path reused | LiveCharts in-memory chart | No such path exists in the code today |
| Page name `ReportDesigner` | Page **Report Templates**; "report designer" names the editor | Same pattern as Test Suites and its test designer |

## 13. Open questions and risks

**Open questions** (the default is built unless the board says otherwise):

| # | Question | Default |
|---|---|---|
| O1 | Should a physicist's PDF be a client copy unless Internal Copy is ticked? | Yes. |
| O2 | Is the release bundle still wanted now that multi-user sync is planned? | Yes, as specified in §7.3; it is the last step and can be dropped without touching the rest. |
| O3 | Paper sizes | Letter and A4 only. |

**Risks**

| Risk | Mitigation |
|---|---|
| The Standard template doesn't reproduce today's PDF | Fixtures saved before any change; golden test per page; the fixed composer stays until it is green |
| A template error breaks a report in the field | Failed-block box; validation at publish and at release publish; Standard fallback |
| Internal content reaches a client | Client copy is the default and is forced for client users; a test renders every block type with and without the tag |
| The anchor technique doesn't survive text extraction | Spike first; fallback defined |
| LiveCharts can't draw off screen on every platform | The chart block is behind the failed-block guard; the spike in D1 checks Windows, the platform in use |
| The designer grows into a free canvas | Cards in reading order only; placement rules in the catalogue |
| Old sessions change when a template changes | Stamped template version; null is pinned to Standard v1, which is immutable |
