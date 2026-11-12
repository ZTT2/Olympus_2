# Olympus Glossary

The single source of truth for what things are called in Olympus. Every domain term,
internal concept name and on-screen label with a technical counterpart is defined here
once. CODEBASE.md, CLAUDE.md, code comments, commit messages, plans and agent reports
use the **canonical term**.

**How to read the tables**

- **Term**: the canonical term. Use it in docs, plans and conversation.
- **Definition**: one line, canonical.
- **On screen**: the label users see (blank when the concept has no label).
- **Code / database**: classes, members, tables and columns that hold it.

**Rules**

1. One concept, one canonical term. Synonyms are listed under *Avoid* and are not used in new text.
2. One term, one concept. If a word already means something here, a new concept gets a different name.
3. Before naming a new concept, label, class, table or column, check this file. Adding or renaming
   a concept updates this file in the same change.
4. When the on-screen label and the code name differ, both are recorded here; neither is renamed
   without updating this file. Mismatches that should be fixed go under [Known drift](#known-drift).

---

## Practice, sites and units

| Term | Definition | On screen | Code / database |
|---|---|---|---|
| Practice | The medical physics practice that runs Olympus and looks after client sites. | | `PracticeBrand` (its identity on reports) |
| Practice brand | The practice's name, up to three contact lines and logo, entered on the Admin page and printed as the report letterhead. Only an administrator changes it; one per installation. *Avoid:* company settings, branding (alone). | Admin › Practice Brand | `PracticeBrand`, `PracticeBrandManager`; table `PracticeBrand`; `Assets/Practice/` |
| Report letterhead | The practice brand block at the top of the first page of a test, visit, shielding or dose report (in a visit report, at the start of each test); absent when no practice brand is set. *Avoid:* report header (that is the line repeated on every page). | | `ReportLetterhead`; `ReportContext.Letterhead`, `ShieldingReportData.Letterhead`, `DoseReportDisplay.Letterhead` |
| Site | A client location where units are installed and tested. *Avoid:* facility, location, client. | Site, Sites (Dashboard count); Add Site / Edit Site (one dialog) | `Sites` class; table `Sites`; `SiteID`; `SiteEditorViewModel`; Dashboard `SiteCount` |
| Parent facility | The hospital or organisation a site belongs to. | Parent Facility | `Sites.FacilityName`; `EquipmentManagerViewModel.ParentFacility` |
| Shortcode | A short abbreviation that identifies a site. | Shortcode | `Sites.Shortcode` |
| Primary physicist | The physicist responsible for a site or unit. *Avoid:* owner. | Primary physicist (details panes); Primary Physicist (editors) | `Sites.Owner`, `Units.Owner` |
| Site contact | A person to call at a site; at most one is the primary contact. *Avoid:* point of contact (code name only). | Point of Contact | `Models/SitePointsOfContact.cs`; table `SiteContacts` (`IsPrimary`) |
| Unit | One piece of imaging equipment at a site. *Avoid:* machine, device, system, equipment. | Unit, Units | `Units` class; table `Units`; `UnitID` / `id` |
| Make | The manufacturer of a unit or instrument. | Manufacturer | `Make` |
| Model | The manufacturer's model name of a unit, as text. Not the same as a reference model. | Model | `Units.Model` |
| Model number | The manufacturer's catalogue number for the model. | Model Number / Model No. | `Units.ModelNumber` |
| Serial number | The manufacturer's serial number; unique across units. | Serial Number / Serial No. | `Units.SerialNumber` |
| Local ID | The site's own identifier for a unit. | Local ID | `Units.LocalID` |
| Room | The room a unit is installed in. | Room | `Units.Room` |
| Unit photo / site photo | Picture stored in the asset folder for a unit or site. | Unit Photo / Site Photo | `Photopath` / `PhotoPath` |
| Attached report | A document file (any format) attached to a unit, such as a service report. Not a test report. | Reports tab | `UnitReport`, `UnitReportManager`; table `UnitReports`; `Assets/Reports/<unit>/` |

## Modalities

| Term | Definition | On screen | Code / database |
|---|---|---|---|
| Unit modality | One of the 14 kinds of unit, e.g. "X-Ray (Room)", "Fluoroscopy (C-Arm)", "Nuclear Medicine (PET)". *Avoid:* unit type (code name only). | Modality; Unit type (reference model editor) | `Data/Modalities.cs`; `Units.Modality`; `UnitType` in test protocols, `TestSession`, `ReferenceModel` |
| Modality group | One of the seven major modalities (X-Ray, Fluoroscopy, CT, MRI, Ultrasound, Mammography, Nuclear Medicine) that group unit modalities. *Avoid:* major modality, group (alone). | Resources tabs | `ModalityGroup`; `ReferenceUnitModels.Modality`, `Resources.Modality` |
| Legacy spelling | An older stored spelling of a unit modality ("PET", "Mammography") that `Modalities.Normalize` maps to the canonical one. | | `Modalities.Is`, `Modalities.Normalize` |

## Resources and reference data

| Term | Definition | On screen | Code / database |
|---|---|---|---|
| Reference model | The baseline specification for one make and model in a modality group, kept on the Resources page. *Avoid:* reference unit model, model (alone). | Resources › Reference Models | `ReferenceModel`, `ReferenceDataManager`; table `ReferenceUnitModels`; `Units.ReferenceModelID` |
| Reference field | One specification field of a reference model, defined per modality group. | Basic Details tab | `ReferenceField`, `ReferenceModelSchema`; JSON in `ReferenceUnitModels.Data` |
| Linked unit | A unit whose `ReferenceModelID` points at a reference model. | | `Units.ReferenceModelID` |
| Legacy unit | A unit not yet linked to a reference model; it can't be compared until linked. *Avoid:* unlinked unit. | | `ReferenceModelID IS NULL` |
| Fleet | Every unit linked to the same reference model at any site, the unit itself included. | Units compared | `ComparisonRow.Fleet`, `PerformanceAverages.FindUnits` |
| Performance averages | Test statistics across a reference model's fleet. | Performance Averages tab | `PerformanceAverages`, `PerformanceAveragesViewModel` |
| CT default protocol | One of the four ACR CT accreditation scan protocols with reference and pass/fail CTDIvol values, recorded on a CT reference model. Not a test protocol. | Default Manufacturer Protocols tab | `Models/CtProtocols.cs`, `AcrCtProtocol`, `CtdiStatus`; keys `ctp.<protocol>.<parameter>` |
| Resource | A reference document or web link filed under a resource tab. *Avoid:* document (alone). | Resources › resources | `ResourceItem`; table `Resources` |
| Resource tab | A modality group or the General tab on the Resources page. | X-Ray … General | `ModalityGroup.ResourceTabs`, `ModalityGroup.General` |
| Resource subtype | The category of a resource (e.g. Policy / Procedure). | Type | `ResourceSubTypes`; `Resources.SubType` |
| Resource library | Copies of resource files kept in the data folder. A linked resource points at a file outside it. | | `Assets/Resources/<tab>/`; `CopyIntoLibrary` |

## Testing

| Term | Definition | On screen | Code / database |
|---|---|---|---|
| Test protocol | The JSON file that defines every test for one unit modality. *Avoid:* protocol (alone). | | `TestProtocol`, `TestProtocolService`; `TestProtocols/*.json` |
| Test | One check defined in a test protocol (e.g. kVp accuracy). *Avoid:* test item, check. | Tests tab | `TestDefinition` (`id`) |
| Section | The heading a test is grouped under in a test protocol. | | `TestDefinition.Section` |
| Input | A slot for one reading defined by a test. | | `TestInput` |
| Reading | A measured value (or checklist answer) entered for an input. A number entered in a reading cell of a page table or page cell is also a reading. *Avoid:* measurement, value (alone). | | `TestInputViewModel.Value`; `TestResults.InputData` |
| Reading index | The 1-based position of one reading of a multi-reading input; stored in the flat key `<id>#n`. | | `ReadingKeys` |
| Target | The nominal or set value a reading is compared with; can be changed per test session. | Target | `TestInput.Nominal`; stored as `<id>:target` |
| Limits | The minimum and/or maximum a test result must fall within. | Limits | `TestLimits`; `LimitMin`, `LimitMax` |
| Test method | How a test's readings become a result: value, percentError, deviation, cov, linearity, checklist. | | `TestMethods`, `TestEvaluator` |
| Checklist test | A test with no numeric result that passes when no item is Fail; items are Pass, Fail or N/A. | | `method = checklist` |
| Test session | One run of a unit's test protocol on a test date, with all its test results. *On screen it is called a "test".* *Avoid:* session (alone), survey. | Test (New Test, Sign Test) | `TestSession`, `TestManager`; table `TestSessions` |
| Test type | Why a test session was run: Annual survey, Acceptance test, Post-repair, Quarterly QC, Other. | Test type | `TestSession.TestType` |
| Draft / Complete | The state of a test session. Only Complete test sessions count in statistics, due dates and the client view. *Avoid:* finished, submitted. | Save Draft, Complete | `TestSession.Status` |
| Test result | The stored outcome of one test in one test session, keeping the name, unit and limits used. | Result | `TestResult`; table `TestResults` |
| Result status | Pass, Fail, Incomplete, Not performed or Recorded for one test result. | Status | `TestStatus`; `TestResults.Status` |
| Recorded | The result status of an informational test: it has a value and no pass/fail judgement. Left out of pass rates; counts as Pass in the overall result. | Recorded | `TestStatus.Recorded` |
| Not performed | A test deliberately skipped in a test session. | Not performed | `TestStatus.NotPerformed` |
| Overall result | Session-level outcome: Fail if any test failed, Pass if every performed test passed, otherwise Incomplete. | Overall result | `TestSession.OverallResult`; `TestStatus.Overall` |
| Unit status | The overall result of a unit's latest Complete test session. | Status (unit details) | `Units.CurrentStatus` |
| Last tested | The test date of a unit's latest Complete test session. | Last Tested | `Units.LastTested` |
| Site test status | The stored test status of a site. Not the Dashboard's Due for Testing panel. | Test Status (site details); Site Test Status (site header) | `Sites.CurrentTestStatus` |
| Testing dialog | The dialog for entering a test session, with Tests, Testing Walkthrough, Summary, Test Equipment and Images tabs. *Avoid:* test dialog, test editor. | | `TestSessionEditorViewModel`, `TestSessionEditorView` |
| Walkthrough | Step-by-step instructions for performing one test. | Testing Walkthrough tab | `TestWalkthrough`, `WalkthroughEntryViewModel`, `WalkthroughEntryView` (the entry, shared by the testing dialog, the designer preview and View Suite) |
| Manufacturer note | A walkthrough note that applies to one make (and optionally model). | | `ManufacturerNote`, `ManufacturerNoteRowViewModel` |
| Walkthrough step | One numbered step of a test's walkthrough: text, an optional step image and an optional caption. *Avoid:* instruction, item, card (on screen the editor's cards are "steps"). | Step 1, Step 2 … (Walkthrough editor; testing dialog) | `WalkthroughStep`, `WalkthroughStepViewModel`, `WalkthroughStepDisplay` |
| Step image | The picture attached to one walkthrough step, a PNG file in `Assets/TestSuites/images/` named by its content. *Avoid:* image (DICOM only), photo, key image, picture on a report. | Picture; Add Picture…, Replace, Remove Picture; "Image missing" | `ContentImageStore`; stored path in `WalkthroughStep.ImagePath` |
| Walkthrough editor | The Walkthrough tab of the Edit Test screen: purpose, equipment, notes, walkthrough steps, manufacturer notes and the preview. *Avoid:* walkthrough designer, steps tab. | Walkthrough tab (Edit Test); Fit To Tablet Width | `WalkthroughEditorViewModel`, `WalkthroughEditorPane`, `TestEditorPane` (Walkthrough group) |
| Previous value | A test's result from the unit's newest other Complete test session, shown for comparison. | Previous | `TestManager.GetPreviousCompleted` |
| Sharp change | A result that moved more than 10 % from its previous value, even if within limits. *Avoid:* drift (reserved for terminology drift in this file). | flag | `TestSessionFactory.IsSharpChange` |
| Meter file import | Filling test inputs from a Name/Value/Unit CSV, or a page table through temporary column mappings and per-cell replacement choices. Stored values start unticked; displayed defaults of unused rows start ticked. | Import Meter File; Import Meter File… (table) | `Services/MeterImport*.cs`; `TableImportResult`, `TableImportPlan`, `PlannedChange`, `CellWrite`; `MeterImportPreviewViewModel`, `MeterImportPreviewView`; `PageTableViewModel.ImportMeterFileCommand` |
| Test report | The PDF of one test session. | Export PDF, View Report | `TestReportService.GeneratePdfAsync` |
| Signature | The physicist's name, credentials and date recorded on a Complete test session. | Sign Test, Sign and Lock | `TestManager.Sign`; `SignedBy`, `SignedCredentials`, `SignedDate` |
| Signed test session | A test session with a signature. It is locked: changing it needs an amendment, and it can't be deleted. | Signed | `SignedDate IS NOT NULL` |
| Amendment | A recorded change to a signed test session, with a reason, that increases its version. | | `TestSession.AmendmentReason`, `TestSessions.Version` |
| Retest | A test session that re-runs only the failed tests of an earlier one and links back to it. | Retest Failed | `TestSessions.RetestOfSessionID` |
| Follow-up | A failed test result, or a failed barrier of a completed shielding verification, tracked until it is resolved: severity, who's responsible, date the site was told, resolution. *Avoid:* issue (code name only), ticket. | Follow-ups page; "Shielding verification · {barrier}" | `TestIssue`, `TestIssues`, `OpenForVerification`; table `TestIssues` (`VerificationID`) |
| Severity | How serious a follow-up is: Minor, Major or Critical. | Severity | `TestIssues.Severity` |
| Site summary | Dialog comparing the units of one unit modality at a site. | chart button in the Units panel | `SiteSummaryViewModel` |
| Reference comparison | A unit's average results compared with its fleet, as z-scores; unusual at \|z\| ≥ 2. | Reference Comparisons tab; Unusual for this model | `UnitTestingViewModel`, `ComparisonRow`, `TestStatistics.ZScore` |
| Test suite | The tests for one unit modality; exactly one per modality (14). Replaces the *test protocol*. The xUnit project is "unit tests", never a suite. *Avoid:* protocol, test set. | | `TestSuite`; table `TestSuites` |
| Suite version | One revision of a test suite: draft, published (immutable) or retired, holding a complete suite definition. Numbered at publish. *Avoid:* revision. | | `SuiteVersion`; table `TestSuiteVersions` (`VersionNumber`, `State`, `ContentHash`, `Source`) |
| Suite definition | The JSON document of a suite version: header, ordered tests, suite constants, override layers. | | `SuiteDefinition`; `TestSuiteVersions.Definition` |
| Draft / Published / Retired | The state of a suite version or of a release (not of a test session; see Overloaded words). A suite has at most one draft suite version. | | `SuiteStates`; `State` columns |
| Suite test | One check inside a suite definition: stable `id`, kind (numeric or checklist), inputs, formula, limits. The "test" of a test suite. | | `SuiteTest`, `SuiteInput`, `SuiteLimits`, `SuiteSample` |
| Suite input | One input of a suite test: id (the formula reads it as `{id}`), label, unit, target, readings rule and symbol. Edited in Edit Test › Input; an input the formula reads cannot be removed. *Avoid:* field, variable (alone). | Inputs; Add Input, Remove Input | `SuiteInput`; `InputRowViewModel`; `TestEditorViewModel.AddInputCommand`, `RemoveInputCommand` |
| Informational test | A suite test with inputs and a formula, no limits. Its result is Recorded. | | `SuiteTest.Informational`; JSON kind `informational` |
| Condition | Two kinds: the static condition `when` (a formula over unit attributes and suite constants; false leaves the suite test out of the resolved suite) and the live applies condition `applies` (false keeps the test listed as Not performed). *Avoid:* rule, filter. | | `SuiteTest.When`; JSON `when` |
| Previous id | A former id of a renamed suite test, keeping its stored results linked. The id set is built only by `ResolvedSuite.IdsOf`. | | `SuiteTest.PreviousIds`; JSON `previousIds` |
| Formula | The text that works out a suite test's result or one of its limits (Typst math subset). Replaces the test method for suite tests. *Avoid:* expression, equation. | | `SuiteTest.Formula`, `SuiteLimits.Min/Max/Pass`; mapped from methods by `LegacyProtocolMapper` |
| Formula dialog | The Edit Formula window for one formula box of a suite test (Condition, Formula or a limit): a large formula editor on a working copy, the problems list and the formula guide (shown as formatted sections, `FormulaGuideSections`). Apply writes the copy back to the box; Cancel discards it. *Avoid:* formula popup, expanded formula editor. | Edit Formula | `FormulaDialogViewModel`, `FormulaDialogView` (`ViewModels/Designer/`, `Views/Designer/`); opened by `TestEditorViewModel.ExpandFormulaCommand` |
| Formula variable | A name in braces in a formula, e.g. `{kv80}`, `{kv80.target}`, `{const.name}`, `{test.hvl.result}`. *Avoid:* reference (already overloaded). | | `VariableExpr`, `VariableKind`; values come from `FormulaScope` |
| Unit attribute | A value of the unit under test available to formulas as `{unit.<key>}`: make, model, serial and each reference model field of the modality group. *Avoid:* unit property, unit field. | | `UnitAttributeReader`; snapshot `TestSessions.UnitAttributes` |
| Suite constant | A suite-level named number, `{const.name}`. Not a shielding constant or dose rate constant. | | `SuiteConstant`; `SuiteDefinition.Constants` |
| Cross-test result | A formula's use of another test's stored result (rounded to decimals + 2) in the same session, `{test.<id>.result}`. Derived from formulas, never stored. | | `VariableKind.Test`, `TestOutcome`, `SuiteDependencyGraph` |
| Formula engine | The one formula engine: the pure code that reads, checks, evaluates and typesets formulas: lexer, parser, validator, evaluator, dependency graph, `SuiteTestEvaluator`, typesetter, editor model and guide. Not the legacy `TestEvaluator`. | | `Models/Testing/Suites/Formulas/` (namespace `Olympus_2.Models.Testing.Suites.Formulas`): `FormulaLexer`, `FormulaParser`, `FormulaValidator`, `FormulaEvaluator`, `FormulaFunctions`, `FormulaScope`, `FormulaTypesetter`, `FormulaEditorModel`, `FormulaGuide` |
| Big operator | A formula's sum or product over an index, written `sum_(i=1)^(n) body` or `product_(i=1)^(n) body`; its limits are whole numbers and bare `n` means the reading count of the test's first multi-reading input. *Avoid:* loop, series. | ∑ / ∏ with limits | `BigOperatorExpr`, `BigOperatorKind`, `ReadingCountExpr` |
| Formula error code | `F1xx` parse, `F2xx` validate, `E3xx` evaluate (spec §4.5). `E300` (formula not validated) and `F212` (wrong kind of value, or pass with min/max) are additions to the spec's list. | | `FormulaError.Code` |
| Propagated Not performed | A test that is Not performed (E307) because a test it reads is Not performed, marked or itself propagated; all along the chain. Its sources are E307 and E320 (a false applies condition). It names the test the physicist marked and does not set the physicist's mark (board decision 2026-11-08, replaces N5). It applies even when the dependant has no readings (board decision 2026-11-08). | | `SuiteTestResult.Error` (`E307`), `SuiteTestResult.PropagatedFrom`, `SuiteTestResult.MarkedNotPerformed` (false) |
| Stored value / compared value | A numeric result rounded to decimals + 2 (kept in `TestResults.ResultValue`, seen by other tests) and rounded to decimals (compared with limits). | | `SuiteTestResult.StoredValue`, `SuiteTestResult.CompareValue` |
| Override layer | Changes for one make, or one make + model, as delta ops over the base tests of a suite version. Not an interval override. | | `OverrideLayer`; `SuiteDefinition.Overrides` |
| Override op | One change in an override layer: add, replace, remove or patch a test. | | `OverrideOp` |
| Resolved suite | The tests a unit actually gets: base, then make layer, then make + model layer. Never stored. | | `ResolvedSuite`, `SuiteResolver` |
| Input page | A named arrangement of page tables and page cells in a suite definition, shared or owned by one suite test. | Input page | `SuitePage`; `SuiteDefinition.Pages`; schema 4 |
| Applies condition | A live formula over choice cells, unit attributes and constants. False makes the suite test Not performed (E320). | Applies when (live) | `SuiteTest.Applies`; `FormulaPart.Applies`; `SuiteTestResult.NotApplicable`, `Notice` |
| Page variable | A formula variable of the data family, naming an input page item. | | `VariableKind.Data`; `DataReference` |
| Calculated column / calculated cell | A page column or cell whose value is calculated at full precision. Yes/no calculated cells calculate for display without readers; naming them in a formula is F227. | | `PageEvaluator`, `PageSlots`, `CellSlot`, `PageContext` |
| Used row | A page table row with a stored reading that has no default or differs from it. A choice or text entry does not make a row used. | | `TableSlots.UsedRows`; `PageEntries` |
| Row statistic | A statistic over a used row's statColumns: mean, SD, CV, min, max, count, sum, median or range. | | `VariableKind.Row`; `RowSlot` |
| Choice variable | A text-valued formula variable naming one choice cell; compared with a text literal by = or !=. | | `PageItemContext`; `PageTableContext` |
| Page paste | One clipboard operation on page entry cells; numbers use separator rules independent of the dialog culture, except flagged three-digit ambiguity. | | `PageClipboard`, `PastedBlock`, `ParsedPageNumber`, `PagePasteResult` |
| Page table | A table of an input page, with columns and fixed or open rows. | | `PageTable`, `PageRows` |
| Page column | A page table column: reading, calculated, choice or text. | | `PageColumn` |
| Choice column / text column | A page column that holds a choice item or text. | | `PageColumn.Choice`, `PageColumn.Text`; `Items`, `Defaults`, `Demo` |
| Page cell | A reading or calculated cell outside a page table. | | `PageCell` |
| Shared page | An input page with no owning test. | | `SuitePage.Test = null` |
| Owning test | The suite test an input page belongs to. Avoid: owner (primary physicist). | | `SuitePage.Test` |
| Page op | An override layer change to an input page: add, patch or remove. | | `OverrideOp.AddPage/PatchPage/RemovePage`; `OverrideOp.Page` |
| Table mapping | File header names per page column, row header, skipped lines and decimal rule. | | `PageImport`; `PageTable.Import` |
| Page key | A stored page cell, table cell or revision key, starting with `@`. Its `#n` is a row position. | | `PageKeys`, `PageKey`; `TestResult.Inputs` |
| Input Pages card | The card on the suite home that lists a suite's input pages; shared pages are edited from it. | Input Pages | `InputPagesCardViewModel` (`ViewModels/Designer/`); opens `InputPagesScreen` (`Views/Designer/`) |
| Table cell | One cell of a page table, addressed by column and row position. | | `@<page>.<table>.<column>#<n>` in `PageKeys` |
| Entry | What the physicist puts in an entry cell: a reading (a number) in a reading cell, an item in a choice cell, text in a text cell. | | |
| Page conflict | Two copies of a shared page with the same revision and different content, after sync; the physicist keeps one (one Keep button per distinct version; Keep This / Keep Other when there are two). *Avoid:* merge. | Keep This; Keep Other | Revision key `@<page>#rev` in `PageKeys` |
| Input Page panel | The panel on the Edit Test screen that edits the input page this test owns. | Input page | `InputPagePanel` (`Views/Designer/`); `TestEditorViewModel.Pages.cs` |
| Page editor | The editor of one input page: its page tables, page cells and, in a layer, the origin tags and Revert To Base. | | `PageEditorViewModel`, `PageEditorView` (`ViewModels/Designer/`, `Views/Designer/`) |
| Make Shared | Input Pages card action: makes an owned input page shared (no owning test). | Make Shared | `InputPagesCardViewModel.MakeSharedCommand` |
| Make Owned By | Input Pages card action: makes a shared input page owned by one suite test, when no other test reads it. | Make Owned By... | `InputPagesCardViewModel.MakeOwnedByCommand` |
| Revert To Base | In a layer: drops the layer's change to an input page, a column or a cell, so the base version returns. | Revert To Base | `InputPagesCardViewModel.RevertToBaseCommand`; `PageEditorViewModel.RevertToBase` |
| CSV export | Writing the page values of a test session to CSV, as shown: one table to one file, or every table of the session. Not the results CSV, which holds no page values. | Export CSV… | `PageCsvFiles` (`Services/`); `InputPageEntryView` |
| Export Input Pages | The command on a test session that writes one CSV file per table of every input page of the session, and a cells file per page that has page cells, into a folder. | Export Input Pages… | `TestSessionEditorViewModel.Pages.cs`; `TestSessionEditorView` |
| Existing files ask | The one prompt of a folder export when files with the same names already exist: it lists them and offers Replace All, Keep Both or Cancel (Cancel writes no file). | Files already exist | `ExistingFilesViewModel`, `ExistingFilesView`, `ExistingFileChoice` |
| Suite problem | A finding from the suite validator or resolver: a code (`S4xx`, `W5xx`, `I5xx`), a severity (error, warning or info), a scope and the test it concerns. | Problems | `SuiteProblem` |
| Release | A named set: per modality one published suite version, plus one test report template version. Draft, published or retired. *Avoid:* bundle (for the file, see Release bundle), package. | | `Release`, `ReleaseItem`; tables `Releases`, `ReleaseItems` |
| Practice default release | The one published release every user gets unless they have a release pin. The seed creates "Imported protocols" and makes it the default. | | `ReleaseManager.DefaultRelease`; `AppSettings['DefaultReleaseID']` |
| Release pin | A published release assigned to one user, overriding the practice default. Not a floorplan marker. | TEST SUITE RELEASE (Admin › Users) | `UserReleasePin`; table `UserReleasePins`; picker `ReleasePinName` in `UserEditorViewModel` |
| Release bundle | The file `*.olympus-release.zip` that carries one release out of or into a practice: `release.json` (name, notes and, per modality, the content hashes of the suite version and template version) plus the suite and template files. Export Release and Import Release, then Check Again and Create Release From Bundle, on the Releases tab of the Test Suites page. *Avoid:* release package, release export. | Export Release, Import Release, Check Again, Create Release From Bundle | `ReleaseBundle`, `ReleaseBundleRead`, `BundleItem`, `BundleItemStatus` (`Models/Testing/Suites/ReleaseBundle.cs`); `ReleasesViewModel` |
| Report-template reference | Text naming the report layout a release uses; its only value is `standard`. Not read for the layout: the template version comes from `ReleaseItems.TemplateVersionID`. | | `Release.ReportTemplate` |
| Test report template | The layout of a test report: blocks placed in the header, body and footer regions, with page and text styles. Its versions are stored separately, and a release item names one version. *Avoid:* report layout, report design, template (alone). | Report Templates page | `ReportTemplate`, `ReportLayout`, `ReportTemplateManager`; tables `ReportTemplates`, `ReportTemplateVersions` |
| Template version | One version of a test report template: a draft, then published (immutable) or retired. Always qualify the state. *Avoid:* version (alone), template revision. | Report Templates page | `ReportTemplateVersion`; `ReleaseItems.TemplateVersionID`, `TestSessions.TemplateVersionID` |
| Template file | The file `*.olympus-template.json` (or `.zip` over 20 MB) holding one template version, exported and imported with Export and Import on the Report Templates page; Import makes it a draft. *Avoid:* template export file, template package. | Export, Import (Report Templates page) | `TemplateExchange` (`Models/Reporting/TemplateExchange.cs`) |
| Block | One element of a test report template, such as a heading, a readings table or a chart, placed in a region with its own settings, an optional `when` formula, tags and a hide-when-empty flag. *Avoid:* section, widget, component, element, field. | Block (report designer) | `ReportBlock` in `ReportLayout`; the types are listed in `BlockCatalogue` |
| Block catalogue | The one list of every block type: its name, placement, properties and renderer. The palette, the generic properties form, the validator and the diff read it. *Avoid:* block list. | | `BlockCatalogue` (`Models/Reporting/BlockCatalogue.cs`, `BlockCatalogue.Entries.cs`) |
| Report designer | The editor on the Report Templates page (sidebar "Report Templates", administrators only) for test report templates: palette, canvas, one generic properties form, preview, page-break markers and publishing. *Avoid:* report editor, template editor, layout editor (`LayoutEditor` is the model's name only). | Report Templates | `ReportTemplatesViewModel`, `ReportDesignerViewModel`, `TemplateDraftViewModel` (`ViewModels/Reporting/`) |
| Layout edit | One change to a test report template's layout: insert, move, remove or duplicate a block, set a block's property, condition or Internal tick, or set a page or style setting. Returns the new layout, a problem when the catalogue's placement rules forbid it, and the block involved; the input is never changed. *Avoid:* layout change, layout update. | | `LayoutEditor`, `LayoutEdit` (`Models/Reporting/LayoutEditor.cs`) |
| Block target | Where a block goes in a layout: its region, the columns block and column it sits in, and its position. A drop, a move and a keyboard step each name one, found with `BlockTargets`. *Avoid:* drop point, slot. | | `BlockTarget`, `BlockLocation`, `BlockTargets` (`Models/Reporting/BlockTargets.cs`) |
| Canvas card | The card a block shows on the report designer canvas: its name and a one-line summary of its settings, with sample values from the last preview when there is one. *Avoid:* block box, tile. | | `BlockSummaries.Summarize`, `SampleFacts` (`Models/Reporting/BlockSummaries.cs`); drawn by `Controls/BlockCanvas.cs` |
| Block preset | A ready-made block in the palette, such as the info panel for the site, with its settings filled in. Dragging it onto the canvas adds a new block of its type. *Avoid:* snippet, starter block. | Palette entries such as "Info panel — Site" | `BlockPreset`, `BlockPresets` (`Models/Reporting/BlockPresets.cs`); drag payload `preset:<key>` |
| Page-break marker | The dashed line on the canvas where the real PDF starts a new page by itself (not at a Page Break block): "Page N ends here in the PDF", after the block where PDF page N ends. Greyed when the layout has changed since the preview. Made from the anchor text `@@<blockId>@@` in the rendered PDF. *Avoid:* page break (the block that starts a new page), page number (for these labels). | "Page 2 ends here in the PDF" | `PageMap` (`Services/Reporting/PageMap.cs`, `MarkerFor`), `PageOverflow` / `PdfPageEnd`; `RenderOptions.Anchors`; `BlockCanvas` |
| Sheet | One page of the template as the canvas draws it: the top-level body blocks between two Page Breaks, with the header and footer repeated, labelled "Page N" (N counts sheets; a long sheet can fill several PDF pages). Add Page adds a Page Break at the end of the body, so one more sheet. *Avoid:* page (alone), tab. | "Page 1", "Add Page" | `BodySheet` / `BodySheets.Split`, `LayoutEditor.AddPage`, `ReportDesignerViewModel.AddPageCommand`, `BlockCanvas.Sheets.cs` |
| Token | A name in braces in the text of a test report template, such as `{session.testDate}`, replaced when the report is made. Names come only from `ReportTokenNames`. An optional segment `[[ ... ]]` is left out when a token inside it is empty or unknown. *Avoid:* placeholder, merge field. A formula variable is not a token. | Insert token (report designer) | `ReportTokenNames`, `ReportTokens`, `ReportContext` |
| Session variable | A value of the test session that a block's `when` formula may read, such as the pass count or the signed state. Its names and kinds are listed in `FormulaValidator`; it is not written in text. *Avoid:* session token (the text tokens are the `session.*` names), session field. | | `FormulaValidator` (session variables), `FormulaEvaluator.EvaluateBlockWhen`; `SessionVariableTests` |
| Client copy | The default copy of a test report: the same template version with the blocks tagged `internal` left out. Every report call uses it unless Internal Copy is ticked; a user with the Client access level always gets it. *Avoid:* client report (the Client Report Viewer is a page), public copy. | Internal Copy (unticked) | `RenderOptions.ClientCopy` |
| Internal block | A block tagged `internal`: drawn on the full copy and left out of a client copy. *Avoid:* hidden block, private block. | Tag `internal` (report designer) | Tag `"internal"` in `ReportBlock.Tags`; known tag in `TemplateValidator` |
| Template image | A picture used by a test report template block: a PNG file in `Assets/ReportTemplates/images/`, named by its content. *Avoid:* step image (a walkthrough picture), letterhead (the practice brand). | Picture (report designer) | `ContentImageStore("ReportTemplates/images")`, `ReportTemplateManager`; the path is stored in the layout JSON |
| Standard template | The built-in test report template `Standard`, seeded once as published version 1 from `ReportTemplates/standard.json`, built to match the 2.0.13 PDF; a stored copy that still holds exactly the 2.0.13 layout is corrected at start-up to the current built-in one (audited as Corrected). A null template version means this version. *Avoid:* default template, legacy template. | | `ReportTemplateManager.SeedStandard`; marker `ReportTemplateSeedCompleted` (`AppSettings`); `ReportTemplates/standard.json` |
| Suite assignment | The outcome of resolving which suite version and layers a new test session runs on: `ReleaseManager.ResolveFor` for a unit and user, `AssignmentFor` for a stamped session or a retest. Not an assigned site. | | `SuiteAssignment`, `ReleaseManager`; stamped on `TestSessions` (`SuiteVersionID`, `ReleaseID`, `OverrideMake`, `OverrideModel`, `AssignmentSource`, `ReportTemplate`, `TemplateVersionID`) by `TestSessionFactory.Stamp`; the stamp columns exist only after the suite seed upgrade |
| Suite seed | The first start-up after the upgrade: imports the 14 effective test protocols as published version 1 of each suite, creates the "Imported protocols" release and links existing test sessions (back-fill). Marker `SuiteSeedCompleted`. | | `SuiteSeeder`, `DatabaseSchema.EnsureCreated(includeSuites)`, `AppSettings` |
| Before-upgrade backup | The database copy taken before the suite seed changes anything; kept until deleted, one per pending upgrade. | Before upgrade (Admin › Backups) | `BackupService.BeforeUpgradePrefix`, `SuiteSeeder.TryBackupBeforeUpgrade` |
| Suite seed banner | The notice on the Admin page when the suite seed could not finish; Try Again runs it again. *Avoid:* seed error. | Try Again (banner) | `SuiteSeedBanner`, `SuiteSeedBannerViewModel`; `AdminView` |
| Test Suites page | The administrator page for suites and releases, opened from Physics Tools › Test Suites in the sidebar (or the footer shortcut). Three tabs: Suites, Releases and Test Library. The Suites tab shows one suite screen at a time (suite list, Versions, suite home, Tests and Outline, Edit Test, Scope, Preview, Input Pages, Problems, Publish). *Avoid:* suite editor (for the draft editor only), protocols page, Suites tab with a draft open (say the screen). | Test Suites | `TestSuitesViewModel` (`ViewModels/Designer/`), `TestSuitesView` (`Views/`); tabs use `SuiteListViewModel`, `ReleasesViewModel` and `LibraryViewModel`; screens `SuiteScreen` |
| Problems screen | The suite screen that lists the draft's errors (they block publishing) and warnings (acknowledged on the Publish screen), each with where it is (a test, the input pages or the suite) and Go To Fix, which opens Edit Test, Input Pages or Tests and Outline. *Avoid:* findings, issues (a test issue is a follow-up), validation list. | Problems (suite home card; screen title); Go To Fix | `TestSuitesViewModel.ProblemErrors`, `ProblemWarnings`, `GoToProblemCommand`, `ProblemRow`; `SuiteScreen.Problems`; `SuiteProblem.IsPageProblem` |
| Publish screen | The suite screen that publishes a draft as the next published suite version (no longer a dialog). It lists the draft's problems: errors block publishing; each warning must be acknowledged; a change note is entered and the changes since the last published version are shown. *Avoid:* publish dialog, publish window, Publish Suite Version (the old dialog title). | Publish (suite home card; Publish screen) | `PublishSuiteViewModel`, `PublishSuiteView` (`ViewModels/Designer/`, `Views/Designer/`); `SuiteScreen.Publish` |
| Test designer | The draft editing of a suite, made of the Tests and Outline screen (a ribbon; tabs Arrange Outline, with the outline and the selected test, and Find Tests, a filtered table of every test) and the Edit Test screen (tabs Definition with sub-tabs Identity, Input and Calculation And Limits; Walkthrough with sub-tabs Overview and Steps; Preview). Reached from the suite home. *Avoid:* suite editor, draft editor (for the whole designer), three-pane designer. | Tests and Outline; Edit Test | `SuiteDraftViewModel`, `OutlineViewModel`, `TestEditorViewModel`, `LivePreviewViewModel`; `EditTestScreen` (`Views/Designer/`) |
| Suite home | The card screen of one suite's draft: one card per part (Tests and Outline, Input Pages, Scope, Preview and Try, Problems, Publish), reached from the suite list or Versions. *Avoid:* home (alone: the sidebar Home page), draft home, dashboard. | Suite home (screen heading); Back To Suite | `SuiteHomeViewModel`, `SuiteHomeView` (`ViewModels/Designer/`, `Views/Designer/`); `SuiteScreen.Home` |
| Suite screen | One full-page step inside the Test Suites page (suite list, Versions, suite home, Tests and Outline, Edit Test, Scope, Preview, Input Pages, Problems, Publish). Say "screen", not "task" or "page" (a page is a sidebar page). *Avoid:* task (Calendar task), page, view, dialog. | Back To Suite; Back To Suite List; Back To Test Library | `SuiteScreen` (enum); `TestSuitesViewModel.Screen`, `ShowScreenCommand` |
| Breadcrumb (suite) | The crumb trail above a suite screen (for example Suite, then Tests and Outline, then Edit Test). Every crumb but the last opens a screen or a Test Suites page tab. *Avoid:* navigation trail, path. | Crumb trail (no caption) | `BreadcrumbItem` (record: `Text`, `Target`, `PageTab`); `TestSuitesViewModel.Breadcrumbs` |
| Home card | One card on the suite home that opens a suite screen: Tests and Outline, Input Pages, Scope, Preview and Try, Problems (opens the Problems screen, shows the problem counts) or Publish. Input Pages opens the Input Pages screen (`InputPagesAvailable`, true by default since P5). *Avoid:* tile, home button. | Card titles; Open (button on a card) | `SuiteHomeCardViewModel` (`Title`, `Summary`, `Screen`, `Tone`, `IsAvailable`, `UnavailableText`, `OpenCommand`); `SuiteHomeViewModel.Cards` |
| Leave check | The prompt shown when leaving an editing screen (Edit Test, or a library test) with unsaved edits: Save, Discard or Stay. Autosave is not an unsaved edit; Discard returns to the last saved state; Stay keeps the screen. *Avoid:* save changes prompt, navigation veto, unsaved changes dialog. | Save; Discard; Stay | `LeaveScreenViewModel`, `LeaveChoice` (`Save`, `Discard`, `Stay`), `LeaveScreenView`; `TestSuitesViewModel.RequestScreenAsync` |
| Group | A named set of tests in a suite's Outline; a suite test's group is its `Section` (default name "General"). Groups collapse, expand and rename in the Outline. *Avoid:* section (UI and docs), folder, category. | Group (Outline heading); Rename | `SuiteTest.Section`; `OutlineSectionViewModel` (`ViewModels/Designer/OutlineViewModel.cs`); `OutlineViewModel.ToggleGroupCommand`, `BeginRenameCommand` |
| Test pattern | A ready-made shape for a new suite test (percent error, coefficient of variation, deviation, within percent of target, linearity, interpolated half-value, checklist, informational). It writes the formula and limits; the author then changes them. *Avoid:* template, snippet. | Suggest From Pattern | `TestPattern`, `TestPatternInfo`, `TestPatterns.Create`, `PatternOptions` (`Models/Testing/Suites/TestPatterns.cs`) |
| Test library | A practice-wide collection of single suite tests, kept apart from any suite. Save To Library copies a suite test in; Add To Suite… copies one into a draft with a new unique id. Copies are independent of the library entry and of each other. Not audited. *Avoid:* template, snippet. | Test Library (tab on the Test Suites page) | `LibraryEntry`, `TestLibrary` (`Models/Testing/Suites/TestLibrary.cs`); table `TestLibrary` (sync group B) |
| Trial run | The testing dialog opened on a draft suite for one unit, through Try This Draft On Unit…. Its title is "Trial run: nothing is saved"; it writes nothing. *Avoid:* preview, dry run, test session. | Trial run: nothing is saved | `SessionMode.Trial`, `TestSessionEditorViewModel` (`IsTrial`), `TryDraftViewModel`, `SuiteDraftViewModel.BuildTrialDialog` |
| View Suite | Read-only dialog of the resolved suite a unit gets for the signed-in user: sections, tests, typeset formulas, limits, criteria and walkthrough. Shows what the Testing tab's suite assignment and layers resolve to; changes nothing. *Avoid:* suite viewer (code name only), preview (that is the test designer's Live preview). | View Suite (unit's Testing tab) | `SuiteViewerViewModel`, `SuiteViewerView` |
| Release notes panel | Dialog "What changed in your tests", shown once after sign-in when the user's effective release differs from the one last seen: per modality with units, the suite version change, a summary, and the change notes of the versions between. "Got It" records the release as seen; the first sign-in after the update records it silently. *Avoid:* release notes (alone), changelog, protocol changes. | What changed in your tests; Got It | `ReleaseNotesViewModel`, `ReleaseNotesView`; table `UserReleaseNotices` (`UserID`, `ReleaseID`, `SeenDate`), `ReleaseManager` |
| App setting | A key/value pair kept in the database so it travels with backups. Not a settings-file option. | | `AppSettings` (`Data/AppSettings.cs`); table `AppSettings` |

## Due dates, visits and the schedule

| Term | Definition | On screen | Code / database |
|---|---|---|---|
| Test interval | Months between test sessions for a unit. | Test interval | `TestSchedule` |
| Standard interval | The test interval for a unit modality (12 months unless changed). | Admin › Test Intervals | table `TestIntervals` |
| Interval override | A unit's own test interval; empty = standard interval, 0 = not scheduled. | Test interval (unit editor) | `Units.TestIntervalMonths` |
| Custom interval | A test interval typed as a whole number of months (1–120) through the "Custom…" choice, for a standard interval or an interval override (e.g. mammography, 14 months). Stored like any other interval. | Custom… · Custom interval (months) | `TestSchedule.CustomChoice`, `TryParseCustom`; `IntervalChoice.IsCustom` |
| Due date | Last tested plus the unit's test interval. *Avoid:* next test date. | Next Due | `DueItem` |
| Due state | Not scheduled, Never tested, Overdue, Due soon (within 30 days) or Up to date. *Avoid:* Testing Status (old Dashboard label). | Due State (Dashboard) | `DueState`, `TestSchedule.StateOf` |
| Work state | Where the work on a unit's test stands: its due state, unless work is under way. In progress: Being tested (a Draft test session), Report being finalized (the latest test session is Complete and not signed), Scheduled (an open "Test due" calendar task). Otherwise Done, Due soon, Overdue (also never tested) or Not scheduled. Derived, never stored. *Avoid:* status, progress. | Units by Work State (Dashboard chart) | `WorkState`, `UnitWork` |
| Site visit | A day's testing at one site: the units due within 30 days, most urgent first. | Plan Visit | `Models/SiteVisit.cs` |
| Visit report | One PDF combining a day's test reports at a site. | Visit Report | `TestReportService.GenerateCombinedPdfAsync` |
| Schedule | The Dashboard's calendar panel of calendar tasks. *Avoid:* calendar (alone). | Schedule | `DashboardViewModel`, `CalendarDayCell` |
| Calendar task | An item on the schedule with an assignee, start and end; removed once completed and approved. *Avoid:* event, appointment. | Task | `CalendarTask`, `CalendarTaskRepository`; table `CalendarTasks` |

## Test equipment

| Term | Definition | On screen | Code / database |
|---|---|---|---|
| Instrument | A piece of test equipment (meter, ion chamber, phantom, light meter) used to test units. *Avoid:* device, tool, meter (as a general term). | Test Equipment | `TestInstrument`, `InstrumentManager`; table `TestInstruments` |
| Calibration | An instrument's calibration date, due date, laboratory and certificate number. | | `CalibrationDate`, `CalibrationDue`, `CalibratedBy`, `CertificateNumber` |
| Calibration state | Not recorded, Expired, Due soon (within 30 days) or Current. | | `CalibrationState` |
| Retired instrument | An instrument kept for history but no longer offered for test sessions. | Show retired | `TestInstruments.Retired` |
| Session instrument | The copy of an instrument's calibration kept with a test session that used it. | | `SessionInstrument`; table `TestSessionInstruments` |
| Check source (inventory) | An instrument of category Check source: nuclide, activity and the certificate's reference date; its activity is decay-corrected to any day. Its calibration due date is the next certificate or leak-test date. | Check source; Activity today | `TestInstrument.CheckSourceCategory`, `IsCheckSource`, `Nuclide`, `Activity`, `ActivityUnit`, `ActivityReferenceDate`, `ActivityReferenceTime` (optional local time of day, `HH:mm`), `ActivityReferenceMoment`, `ActivityOn`, `InventoryDetail`; `InstrumentManager.GetCheckSources`; `InstrumentEditorViewModel.ForCheckSource` |
| Maximum reading | A meter's full-scale reading on its highest range, in its reading unit; readings expected or entered above it are flagged. *Avoid:* range (alone). | Maximum Reading | `TestInstruments.MaxReading`, `ReadingUnit`; `ShieldingVerification.MeterMaxReading` |

## Daily and weekly QC

| Term | Definition | On screen | Code / database |
|---|---|---|---|
| QC | Routine quality control done by technologists between test sessions. Not a test session. | QC (page; covers daily and weekly checks) | `Models/Qc/QualityControl.cs`; `ApplicationPageNames.QualityControl` |
| QC check | One routine check defined for a unit, daily or weekly, with optional limits. *Avoid:* QC test. | Check | table `QcChecks` |
| QC record | One performance of a QC check: Pass, Fail or Recorded. | | table `QcRecords` |
| QC due state | Due, Done or Missed for the current day or week (weeks run Monday to Sunday). | | `QualityControl.DueFor` |
| Standard checks | The ACR starting checklists offered for CT, mammography, MRI and nuclear medicine. | | `QualityControl.StandardChecks` |

## Dosimetry

| Term | Definition | On screen | Code / database |
|---|---|---|---|
| Dose report | A patient dose estimate filed by site, listing the units used, the working and the results. *Avoid:* dosimetry report. | Dosimetry page; Client Report Viewer (Dose Report) | `DoseReports`; tables `DoseReports`, `DoseReportUnits` |
| Exam type | The kind of dose report: Radiography, Fluoroscopy, CT or Fetal dose. | | `DoseReports.ExamTypes` |
| Worksheet | The fields and calculation for one exam type, showing the working. | Worksheet | `DoseWorksheet`, `DoseCalculator` |
| MRN | The patient's medical record number. Never written to the audit trail. | MRN | `DoseReports.PatientMRN` |

## Shielding

| Term | Definition | On screen | Code / database |
|---|---|---|---|
| Shielding design | An NCRP 147 shielding calculation for one unit's room, with revision, type, status and designer. *Avoid:* design (alone) outside shielding. | Shielding Designs | `ShieldingDesign`, `ShieldingManager`; table `ShieldingDesigns` |
| Barrier | A wall, door or window with its shielding inputs and required thickness. | Barrier | `ShieldingBarrier`; table `ShieldingBarriers` |
| Barrier type | Primary or Secondary. | | `ShieldingBarriers.BarrierType` |
| Workload | Tube use per week (mA·min), from patients per week × workload per patient. | Total workload | `TotalWorkload`, `WorkloadPerPatient` |
| Workload distribution | The NCRP 147 clinical workload spectrum used for kerma values. | Workload distribution | `WorkloadDistribution` |
| Occupancy factor (T) / use factor (U) / design goal (P) | NCRP 147 barrier inputs. | Occupancy factor T, Use factor U, design goal P | `OccupancyFactor`, `UseFactor`, `DesignGoal` |
| Preshielding | Attenuation already provided by the image receptor and table (NCRP 147 Table 4.6). | Preshielding | `Preshielding`, `PreshieldingCustom` |
| Required thickness / lead equivalent | The calculated barrier thickness needed, in the chosen material and in lead. | | `RequiredThickness`, `RequiredLeadEquivalent` |
| Floorplan | The 2D room drawing of a shielding design: walls, zones, items, sources, optional imported drawing. | Floorplan tab | `FloorplanModel`; `ShieldingDesigns.FloorplanData` |
| Zone | A floorplan area with an occupancy and a controlled/uncontrolled flag (sets the design goal). | Area | `FloorplanZone` |
| Source | A radiation source position on a floorplan; a design can have several. *Avoid:* "source" alone once check sources exist; say floorplan source or check source. | Source | `FloorplanSource`; `FloorplanModel.Sources` (older JSON `Source` is read into the list) |
| Source kind | What a source stands for: X-ray tube, CT isocentre or NM source location. | Kind | `FloorplanSource.Kind`, `FloorplanSourceKinds` |
| Included sources | The sources a barrier is calculated for: all of them unless the barrier singles some out. Their unshielded kerma is summed. | Sources: All (n) / k of n sources | `FloorplanWall.SourceIds` (null = all), `FloorplanModel.IncludedSources`, `ContributionsFor`, `CombinedSourcesFor`; `BarrierInputs.Sources`, `SourceContribution` |
| Source location | A source linked to a symbol (CT gantry, gamma camera, uptake chair…) that moves with it and is removed with it. | Use as source location | `FloorplanSource.LinkedItemId`, `FloorplanSymbols.Symbol.SourceKind`, `FloorplanModel.LinkSource`, `SyncLinkedSources` |
| Floorplan item | A symbol, text box or image placed on a floorplan. | Symbols | `FloorplanItem`, `FloorplanSymbols` |
| Imported drawing | An architect's drawing (image or one page of a PDF) shown under the floorplan to trace over. *Avoid:* background, underlay (code only). | Imported drawing, Import Image, Import PDF | `FloorplanModel.UnderlayPath`, `UnderlayWidth`, `UnderlayOpacity`; `PdfDrawingImporter`, `DrawingImportViewModel` |
| Set Scale | Tool that resizes the imported drawing and everything traced on it so two clicked points are a typed real distance apart; symbols keep their size. | Set Scale | `FloorplanTool.SetScale`, `FloorplanCanvas.MeasuredLength`, `FloorplanModel.Rescale`, `LengthParser`, `DrawingImportViewModel` |
| Method inputs | The shielding design editor's inputs that belong to one calculation method: the CT workload (procedures per week, DLP, kVp, contrast repeats), the nuclear medicine hourly check, and the outside designer's record (designer, company, report reference). Not the radiographic workload, which stays on the editor. *Avoid:* workload (for this group). | the method-specific panels of the Design tab | `ShieldingMethodInputsViewModel`, `ShieldingDesignEditorViewModel.MethodInputs` |
| Shielding report | The PDF of a shielding design. | Report (save), View Report (local viewer) | `ShieldingReportService`; `GenerateReportCommand`, `ViewDesignReportCommand` |
| Shielding verification report | PDF of a saved shielding verification, with recorded results, instrument snapshots, signature/version, barrier sections and photos; any floorplan is the current design drawing, not a historical snapshot. | Verification PDF (save), View Report (local viewer) | `ShieldingVerificationReportService`, `ShieldingVerificationReportData`; `GenerateVerificationReportCommand`, `ViewVerificationReportCommand` |
| Shielding constants | The data-folder JSON of workload-distribution constants, Archer parameters and preshielding values. | | `shielding-constants.json`; `ShieldingConstants` |
| Calculation method | How a shielding design works out required thicknesses: NCRP 147 Radiographic, NCRP 147 CT, Nuclear Medicine (TG-108 method) or Outside design (no calculation). Null in older designs means radiographic. *Avoid:* method (alone). | Calculation Method | `ShieldingDesign.CalculationMethod`, `EffectiveCalculationMethod`; `ShieldingOptions.CalculationMethods`, `AvailableCalculationMethods` |
| CT DLP method | NCRP 147 §5.6 CT shielding: secondary kerma per procedure from the dose-length product, summed over head and body procedures and spread over the isocentres by inverse square. | NCRP 147 CT | `ShieldingOptions.MethodCt`, `CtShieldingCalculator`, `CtBarrierInputs`, `NcrpCtData`; `ShieldingDesign.IsCt` |
| DLP (dose-length product) | Typical DLP per head or body procedure, mGy·cm (NCRP 147 Table 5.2: head 1200, body 550). | Head / Body DLP per Procedure | `ShieldingDesigns.HeadDlp`, `BodyDlp`; `NcrpCtData.TypicalHeadDlp`, `TypicalBodyDlp` |
| CT procedures per week | Head and body CT procedures a week (the CT workload). *Avoid:* patients per week for CT. | Head / Body Procedures per Week | `ShieldingDesigns.HeadProceduresPerWeek`, `BodyProceduresPerWeek` |
| Scatter fraction (κ) | Secondary kerma at 1 m per unit DLP: 9 × 10⁻⁵ cm⁻¹ (head), 3 × 10⁻⁴ cm⁻¹ (body, × 1.2). *Avoid:* kappa factor. | | `NcrpCtData.KappaHead`, `KappaBody`, `BodyFactor` |
| Contrast allowance | Multiplier 1 + f for the share f of CT procedures scanned with and without contrast (NCRP 147 example: 40 %, × 1.4). | Scanned With and Without Contrast (%) | `ShieldingDesigns.CtContrastRepeatPercent`; `NcrpCtData.ContrastFactor` |
| CT kVp | Tube voltage choosing the CT-scatter transmission fits (120 or 140 kVp). Not the radiographic beam kVp. | CT kVp (transmission fits) | `ShieldingDesigns.CtKvp`; `NcrpCtData.Fits` |
| CT isocentre share | Each CT isocentre's equal share of a CT design's workload; singling one out keeps its share. | | `FloorplanModel.CtSharesFor`, `SourceShare` |
| Nuclear medicine method (TG-108) | Shielding for NM and PET rooms: weekly dose from each source location (activity, patients, decay before and during the stay, body transmission), each through its own nuclide's curve; thickness solved numerically. | Nuclear Medicine (TG-108 method) | `ShieldingOptions.MethodNuclearMedicine`, `NmShieldingCalculator`, `NmBarrierInputs`, `NmSourceInput`; `ShieldingDesign.IsNm` |
| NM source location | A source of an NM design: nuclide, activity per patient, patients per week, delay before arriving, time there, patient or vial, body transmission, voiding. *Avoid:* hot spot. | Source (Floorplan tab) | `FloorplanSource.Nuclide`, `ActivityMBq`, `PatientsPerWeek`, `DelayHours`, `HoursAtLocation`, `IsVial`, `BodyTransmission`, `VoidsBeforeArriving`; `FloorplanModel.NmSourcesFor`, `NmSourcesAt` |
| Dose rate constant | Effective dose rate at 1 m per MBq, µSv·m²/(MBq·h): TG-108's 0.143 for F-18; otherwise the air-kerma rate constant taken as dose. *Avoid:* gamma constant. | | `Radionuclide.DoseRateConstant`, `TabulatedDoseRateConstant`, `DoseRateFromAirKerma`; `radionuclide-data.json` `DoseRateConstant` |
| Reduction factor (R_t) | TG-108 average-over-time factor for decay during a stay of t hours: 1.443·(T½/t)·(1 − e^(−0.693·t/T½)). | | `NmShieldingCalculator.ReductionFactor` |
| Body transmission | Fraction of the dose rate that leaves a patient's body (TG-108: 0.64 for F-18; 1 for vials and non-positron nuclides by default). *Avoid:* self-attenuation factor (TG-108's 0.36 is the absorbed part). | Body transmission (0–1) | `FloorplanSource.BodyTransmission`, `Radionuclide.DefaultBodyTransmission` |
| Hourly check | Also holding uncontrolled areas (P < 0.1 mSv/wk) to 0.02 mSv in any one hour, no occupancy factor. | Also limit uncontrolled areas to 0.02 mSv in any one hour | `ShieldingDesigns.NmHourlyCheck` (null = on), `NmBarrierInputs.HourlyCheck` |
| Outside design | A shielding design done by someone else, recorded but not calculated. | Outside design (no calculation) | `ShieldingOptions.MethodOutside`, `ShieldingDesign.IsOutside`, `OutsideDesigner`, `OutsideCompany`, `OutsideReportReference`; `OutsideDesign.RequirementFrom` |
| Specified shielding | The shielding a design calls for installing (recorded for outside designs). *Avoid:* existing (that is what is already there). | Specified | `ShieldingBarriers.SpecifiedThickness` |
| Required by designer | An outside design's stated requirement, free text. | Required (designer) | `ShieldingBarriers.RequiredByDesigner` |
| Shielded modalities | Unit modalities whose rooms need a shielding design: radiographic plus gamma camera and PET. | Shielded modalities | `ShieldingOptions.ShieldedModalities`, `IsShielded`; `ShieldingViewModel.ShieldedModalitiesOnly` |
| Radionuclide data | Half-life, exposure-rate constant, lead layers and broad-beam transmission fits for each radionuclide: the built-in table plus data-folder overrides. | | `RadionuclideTable`, `RadionuclideDataService`, `Radionuclide`; `radionuclide-data.json` |
| Exposure-rate constant (Γ) | Exposure rate at 1 cm per unit activity, R·cm²/(mCi·h); converted to the air-kerma rate constant in µGy·m²/(MBq·h). *Avoid:* gamma constant, specific gamma-ray constant. | | `ExposureRateConstant`, `AirKermaRateConstant` |
| Lead layers | Lead thicknesses giving transmission 1/2, 1/4, 1/10, 1/100 and 1/1000 for a nuclide (HVL, QVL, TVL, CVL, MVL). | | `RadionuclideTable.LeadLayers` |
| Shielding verification | A survey of an installed room against its shielding design: each barrier's transmission measured, its lead equivalent inferred and compared with the specification. Draft → Complete → Signed. *Avoid:* shielding survey, verification survey (that is a design type), verification (alone) outside shielding. | Shielding Verification | `ShieldingVerification`, `ShieldingVerificationManager`; table `ShieldingVerifications` |
| Verification method | How transmission is measured: Check source or X-ray beam. *Avoid:* method (alone). | Method | `ShieldingVerification.Method`, `VerificationMethods` |
| Check source | A sealed radioactive source used to measure barrier transmission (decay-corrected from its reference date). Kept in the Test Equipment inventory (see Check source (inventory)); its details, including its calibration due date, are kept on the verification as they were when used. *Avoid:* source (alone). | Check source | `ShieldingVerification.SourceNuclide`, `SourceActivity`, `SourceActivityUnit`, `SourceReferenceDate`, `SourceReferenceTime`, `SourceReferenceMoment`, `SourceCalibrationDue`, `SourceActivityMBq`, `UseCheckSource`, `UseMeter`; `ShieldingVerificationCalculator.DecayCorrectedActivityMBq` |
| Survey time | The optional local time of day of a verification's survey, kept with the survey date; decay is corrected to this moment. Empty = not recorded (decay to the start of the day). No screen field yet (phase 2). *Avoid:* reading time (a per-point time is not built). | Survey time (phase 2) | `ShieldingVerification.SurveyTime`, `SurveyMoment`; `PlannerSettings.SurveyTime`; column `ShieldingVerifications.SurveyTime` |
| Short-lived nuclide | A radionuclide with a half-life under 48 hours (Tc-99m, F-18, I-123, In-111, Ga-67), for which the time of day changes the decayed activity. A check source of one without a reference time or survey time gets the warning "Decay corrected to the day only…". | Warning text | `Radionuclide.IsShortLived`, `ShortLivedHours`; `ReferenceTimes.DayOnlyWarning`, `DayOnlyProblem` |
| Verification barrier | A design barrier as recorded on a verification, keyed by its floorplan wall id or name, with a snapshot of the specification. | Barrier | `ShieldingVerificationBarrier`, `BarrierKey`; table `ShieldingVerificationBarriers` |
| Measurement point | One place on a barrier where open and shielded readings were taken. *Avoid:* survey point, reading (alone). | Point | `ShieldingVerificationPoint`; table `ShieldingVerificationPoints` |
| Open / shielded reading | The meter reading without the barrier between source and detector, and with it. | Open, Shielded | `OpenReading`, `ShieldedReading`, `OpenDistance` |
| Inferred lead equivalent | The lead thickness giving the measured transmission at the check energy; "≥ X mm Pb" when the shielded reading is below detection. | Inferred (mm Pb) | `InferredLeadEquivalent`, `BelowDetection`, `InferredDisplay` |
| Specified lead equivalent | The specified shielding converted to lead at the same check energy. | Specified (mm Pb) | `SpecifiedLeadEquivalent`; `VerificationEnergy.LeadEquivalentOf` |
| Check energy | The nuclide or beam kVp a verification measures at; every lead equivalent is quoted with it because lead equivalence depends on energy. | | `VerificationEnergy` (`ForNuclide`, `ForKvp`), `Label` |
| Pass fraction | A barrier passes when its inferred lead equivalent is at least this share (0.9) of the specified one. | | `ShieldingVerification.PassFraction` |
| Below detection | A shielded reading not distinguishable from background: Currie's L_D in count mode, else a net reading ≤ 0. Gives a lower bound. | | `BelowDetection`, `ShieldingVerificationCalculator.CurrieDetectionLimit` |
| Survey planner | Guidance before a check-source verification: each barrier's expected open and shielded readings at the check energy, the detection limit, the minimum activity or counting time to detect the shielded reading, the largest activity within the meter's maximum, and which inventory check sources are strong enough. Nothing is stored. *Avoid:* survey plan (a design type is "verification survey"). | Survey planner | `SurveyPlanner`, `PlannerSource`, `PlannerSettings`, `BarrierPlan` |
| Detection limit (planner) | The smallest net reading the planner counts as detected: Currie's L_D in count mode (from background and counting time), the background itself in rate mode (a reading twice background), or the user's own value. | Detection limit | `BarrierPlan.DetectionLimit`, `DetectionLimitBasis`; `PlannerSettings.DetectionLimit` |
| Design goals panel | The Shielding page's quick reference, following the selected design's calculation method: NCRP 147 (mGy/wk), AAPM TG-108 (mSv/wk) or the outside designer's. | Design Goals | `DesignGoalSummary.For`; `ShieldingViewModel.DesignGoals` |
| Verification result | Pass, Fail, Inconclusive (below detection, bound short of the specification), Incomplete (something missing), Not tested (barrier with no points); worst-of from point to barrier to verification. *Avoid:* status for these (status is Draft/Complete/Signed). | Result | `VerificationResults`, `Result`, `ResultReason` |
| Reading unit | The unit a survey meter reads in: µSv/h, µGy/h, mR/h, µR/h, cpm, or integrated µSv, µGy, mR, µR. | Reading unit | `ShieldingVerification.ReadingUnit`, `ReadingUnits`, `DetectionMode`, `DetectionModes` |
| Verification editor | The dialog where a shielding verification is set up, measured and signed: Setup (with the survey planner), Measurements, Results. *Avoid:* survey form. | Shielding Verification; New / Amend Signed Shielding Verification | `ShieldingVerificationEditorViewModel`, `ShieldingVerificationEditorView` |
| Verifications list | The selected design's shielding verifications on the Shielding page (date, method, status, result). | Verifications | `ShieldingViewModel.VerificationList`, `VerificationListRow` |
| Point marker | A numbered dot on the floorplan for a measurement point, coloured by its verification result: green Pass, red Fail, amber Inconclusive or Incomplete, grey no readings. *Avoid:* pin, survey point. | | `FloorplanMarker`, `FloorplanMarkerState`, `FloorplanMarkerRenderer`; `FloorplanCanvas.Markers` |
| Place Points | The Measurements-tab mode in which clicking a wall on the floorplan adds a measurement point there. Floors, ceilings and other listed barriers get points from Add Point. | Place Points; Add Point | `ShieldingVerificationEditorViewModel.IsPlacingPoints`, `PickCommand`, `AddPointTo`; `FloorplanPick` |
| Listed barrier | A verification barrier that isn't a floorplan wall (a floor, a ceiling or a hand-entered row); its points have no position. | Listed (floor, ceiling…) | `VerificationBarrierViewModel.IsOnFloorplan` = false |
| Signed verification / verification amendment | A signed shielding verification is locked; changing it needs a reason and saves a new version, as for test sessions. | Sign; Amend; Save Amendment | `ShieldingVerificationManager.Sign`, `ShieldingVerification.AmendmentReason`, `Version` |
| Barrier section | One part of a verification barrier's checks: Thickness (its measurement points), Inspection, Void test. The barrier result is the worst of its *tested* sections; the reason names the governing section. *Avoid:* tab (that is the UI), part. | Thickness, Inspection, Void Test (barrier tabs) | `ShieldingVerificationSections.Combine`, `SectionResult`; `ShieldingVerificationBarriers.ThicknessResult`, `InspectionResult` |
| Inspection (verification) | The visual checklist of a barrier at one construction stage: six items, each Pass, Fail or N/A with notes and photos. Nothing answered = Not tested; some unanswered = Incomplete; any Fail = Fail. *Avoid:* inspection (alone) outside shielding, walkthrough. | Inspection | `BarrierInspectionViewModel`, `InspectionItemViewModel`, `ShieldingVerificationSections.EvaluateInspection`; table `ShieldingInspectionItems` |
| Inspection stage | When a barrier was inspected: Before drywall, During construction, Final. | Stage | `ShieldingVerificationBarriers.InspectionStage`, `InspectionStages` |
| Inspection item | One checklist line: labelling and observed thickness, seams overlapped, penetrations backed, door and window frames, height, floor and ceiling continuity. Stored by a stable code. | (item names) | `InspectionItems` (`labelling`, `seams`, `penetrations`, `frames`, `height`, `continuity`), `ShieldingInspectionItem`, `InspectionItemResults` |
| Inspection height | The height the shielding must reach: 2.1 m (7 ft) for x-ray and CT rooms, full height (floor to deck) for nuclear medicine and PET, editable per barrier. | Inspection height (m); Full height (floor to deck) | `ShieldingVerificationBarriers.InspectionHeight`, `InspectionFullHeight`; `UseDefaultInspectionHeight` |
| Void | A gap in a barrier's shielding (seam, penetration, fixing), even where the thickness is sufficient: position (✕ on the floorplan), height above floor, description, reading, approximate size, notes, photos. Any void fails the barrier and opens its own follow-up. *Avoid:* hole, defect, leak. | Void, V1, V2… | `ShieldingVoid` (`VoidKey`), `VoidViewModel`; table `ShieldingVoids` |
| Void test | A barrier's search for voids: Pass, Fail or Not tested as entered (any recorded void makes it Fail), method (scan with check source, x-ray, visual) and coverage (full; seams, joints and penetrations; spot). | Void Test | `ShieldingVerificationBarriers.VoidTestResult`, `VoidTestMethod`, `VoidTestCoverage`; `VoidTestResults`, `VoidTestMethods`, `VoidTestCoverages`; `BarrierVoidTestViewModel` |
| Void baseline / void threshold | The reading through intact shielding (default: the median shielded reading of the barrier's points; editable) and the reading above which a void is suspected: the lower of factor × baseline (factor 2, editable) and the expected reading through the specification + 10 % plus background. *Avoid:* baseline (alone); see Overloaded words. | Baseline reading; × baseline; Threshold | `VoidBaseline`, `VoidThresholdFactor`, `VoidThreshold`; `ShieldingVerificationSections.EvaluateVoidTest`, `VoidTestEvaluation` |
| Suggested void | A measurement point whose shielded reading is above the void threshold, offered to record as a void. | Suggested voids; Record as Void | `VoidTestEvaluation.SuggestedPoints`, `SuggestedVoidViewModel` |
| Place Voids | The Measurements-tab mode in which clicking a wall records a void there; listed barriers use Add Void. | Place Voids; Add Void | `ShieldingVerificationEditorViewModel.IsPlacingVoids`, `AddVoidTo` |
| Start verification dialog | The small dialog opened by + on a design: shows site, unit, design and barrier count and asks for the date and surveyor. Start opens the full-page editor; nothing is saved until the editor saves. | New shielding verification (title); Survey date *; Start verification | `ShieldingVerificationStartViewModel`, `ShieldingVerificationStartView` |
| No-barriers hint | Inline text on the Verifications panel when a design has no barriers; + is disabled while it shows. | Add barriers to the design before starting a verification | `ShieldingViewModel.HasDesignBarriers`, `ShowNoVerificationsHint` |
| Void marker | A red ✕ on the floorplan with the void's label. *Avoid:* pin. | | `FloorplanMarkerState.Void`, `FloorplanMarkerRenderer` |
| Verification photo | A photo of a verification, a measurement point, an inspection item or a void, copied into `Assets/Shielding/Verifications/<id>/` (portable path) and saved with backups. *Avoid:* image (that is DICOM), picture. | Photos; Add Photos | `ShieldingVerificationPhoto` (`OwnerKind`, `OwnerKey`), `PhotoOwnerKinds`, `VerificationPhotoStore`, `PhotoListViewModel`; table `ShieldingVerificationPhotos` |
| Point key | A measurement point's stable id across saves (rows are replaced), used by its photos. | | `ShieldingVerificationPoints.PointKey` |

## DICOM and images

| Term | Definition | On screen | Code / database |
|---|---|---|---|
| DICOM header | The values read from one DICOM file without its pixel data: identity, device, technique, geometry, dose quantities. Patient fields are held only in memory. | Header tab | `DicomHeader`, `DicomImageInfo`, `DicomFileReader` (`Services/Dicom/`) |
| Quantity (DICOM) | A canonical value Olympus reads from DICOM (kVp, mAs, CTDIvol, KAP …), converted to Olympus units. | | `DicomTagMap.Quantities` |
| Window/level | The grey-scale mapping of an image: window width and centre (level), DICOM linear function. *Avoid:* contrast/brightness. | W / L | `WindowLevel` |
| Window/level preset | A named window for a modality: built-in (CT: soft tissue, lung, bone, brain, ACR phantom, ACR low contrast; keys 1–6) or custom (see Custom window/level preset). Shows "Custom" when the window matches none. | Presets dropdown | `WindowPresets`, `WindowPreset`, `DicomViewerViewModel.PresetButtonText` |
| Imported series | A series read by the DICOM Viewer from files the user picked; not saved anywhere. Not an image series (saved). Can be dragged from the Series tab of the side panel onto a pane. | Series tab | `ImportedSeries`, `ImportedSeriesItem` |
| Preload | Decoding every frame of the imported series straight after an import, so a pane never waits for a slice; limited to half of the free memory. *Avoid:* cache (the frame cache is the per-pane one), buffering. | | `SeriesPreloader`, `DecodedFrames`; `DicomViewerViewModel.PreloadTask` |
| Pane | One image view in the DICOM Viewer; 1, 2 or 4 per page, optionally synchronised by slice position, window/level and zoom. A series can be dropped on a pane. *Avoid:* viewport, window (for a pane). | Panes 1 / 2 / 4 | `ViewerPaneViewModel`, `DicomImageCanvas` |
| Ribbon | The tab strip across the top of the DICOM Viewer page (Home, Series, Layout, Image), each tab a row of ribbon groups; can be hidden. *Avoid:* toolbar. | Ribbon; "Hide the ribbon" / "Show the ribbon" | `RibbonGroup`, `ViewerRibbonLayout`, `DicomViewerViewModel.SelectedRibbonTab`, `IsRibbonMinimised` |
| Ribbon group | A titled block of commands on a ribbon tab (Home: Tools, Window; Series: Import, Series; Layout: Panes, Side panel; Image: Saved image, Export). | Group title | `RibbonGroup`, `RibbonGroupInfo` |
| Viewer context menu | The menu a right click (not a drag) opens on a viewer pane: Delete Measurement when on an annotation, the tools of the ribbon's Tools group, Reset View. *Avoid:* popup, right-click menu. | Delete Measurement · tool names · Reset View | `ViewerContextMenu`, `ViewerMenuEntry`; `DicomImageCanvas.Menu.cs` |
| Side panel | The Series, Measurements, Profile and Header tabs of the DICOM Viewer as one control. Docked beside the panes (520 px wide), expanded in place, or popped out into a side panel window. | "Expand" / "Restore width"; "Pop out" / "Dock back" | `ViewerSidePanelView`, `SidePanelMode`, `SidePanelLayout`, `DicomViewerViewModel.ToggleExpandSidePanelCommand` |
| Side panel window | The side panel popped out into its own window, titled "<series> · Side panel". It shares the page's view model and closes when the page is disposed or left. *Avoid:* viewer window (the saved-series window). | Window title "<series> · Side panel" | `ViewerSidePanelWindow`, `DicomViewerViewModel.PopOutSidePanelCommand`, `DockSidePanelCommand`, `IsSidePanelDocked`, `SidePanelWindowTitle` |
| Series picker | A dropdown in the ribbon's Series group listing the imported series with thumbnail and name; each series expands to its slices ("n / N · position mm"). Choosing a series or slice opens it in the active pane. | Series dropdown; "No series loaded" | `SeriesPicker`, `SeriesPickerRow`, `SeriesRow`, `SliceRow`, `DicomViewerViewModel.PickerRows`, `OpenSliceCommand`, `ToggleSeriesExpandedCommand` |
| Custom window/level preset | A window/level an account saves under its own name for one modality (*Save* in the Presets dropdown). Only that account sees it, only for the modality it was saved on; can be deleted; not audited. *Avoid:* user preset, favourite. | Presets dropdown (after the built-in presets); "Name for the current window" | `WindowPresetManager`, `WindowLevelPresets`, `WindowPreset.IsCustom` |
| Annotation | A measurement or note drawn on one slice: distance, angle, ellipse/rectangle/freehand ROI, profile, probe, text. On an image series it is saved per slice (working notes, not audited). | Measurements tab; measurement label on the image | `Annotation`, `AnnotationKind`; saved: `SavedAnnotation`, table `ImageAnnotations` |
| Image series | One saved, anonymised DICOM series belonging to a unit, its files under `Assets/Images/<unit>/<uid>/`. *Avoid:* study, scan (alone), images (alone). | Images tab | `ImageSeries`, `ImageSeriesManager`; tables `ImageSeries`, `ImageSeriesFiles`, `ImageSeriesTests`; `GlobalConfig.assetPath_Images` |
| Series kind | Whether an image series is a test series or an artifact record. | Kind | `ImageSeries.Kind`, `SeriesKinds` |
| Images tab | A unit's saved image series, grouped by scan setting with artifact records last; baseline history, storage used, *Open*, *Compare with baseline*, *Mark as baseline*, *Edit details*, *Download DICOM (ZIP)*, *Delete*, *Add image series…*. Read-only in the Client Report Viewer. | Images | `UnitImagesViewModel`, `ImageSeriesRow`, `ImageSeriesGroup`, `UnitImagesPanel`; `ImageSeriesDetailsViewModel` (*Edit details*); `ImageSeriesPicker` |
| Image links (testing dialog) | The testing dialog's Images tab: image series linked to the test session and to its tests; a new test is saved as a draft first; a signed test needs the amendment reason to add or unlink. Tests with linked series show an image chip. | Images tab, *Add image series…*, *Add from unit library…*, *Unlink*, chip "🖼 n" | `TestSessionEditorViewModel.LinkedSeries`, `ImagesTab`, `EnsureSessionSaved`, `LinkFromLibrary`; `TestEntryViewModel.ImageCount`; `ImageSeriesLinkViewModel`; table `ImageSeriesTests` |
| DICOM ZIP | The anonymised files of one image series as `<scan setting>/0001.dcm…` plus a README; refused for series a client may not see; client downloads are logged. | *Download DICOM (ZIP)* | `SeriesZipExporter` |
| Test series | An image series of a phantom/QA acquisition, optionally linked to a test session and its tests; patient name saved as PHANTOM. | Test series | `SeriesKinds.Test` (`Kind = "Test"`) |
| Artifact record | An anonymised clinical or QA series kept as evidence of an artifact or image quality problem, optionally linked to an existing follow-up; patient name saved as ANON. | Artifact record; Follow-ups: *Link artifact record*, "Images" column | `SeriesKinds.Artifact` (`Kind = "Artifact"`), `ImageSeries.TestIssueId`; `FollowUpsViewModel.LinkedArtifacts`, `IssueRow.ArtifactCount` |
| QC record images | An image series (e.g. the daily water scan) attached to one QC record; saved as a test series with no test session. | *Attach image series…*, *Open images* | `ImageSeries.QcRecordId`, `SaveSeriesContext.QcRecordId`, `QcHistoryRow` |
| Scan setting | Label for what an image series acquired, e.g. "ACR – Adult abdomen", "Daily water". Not a test protocol or a CT default protocol. | Scan setting | `ImageSeries.ScanSetting` |
| Baseline series | The image series marked as the reference for a unit and scan setting; marking a new one closes the previous one, history kept. *Avoid:* baseline (alone). | Baseline, *Mark as baseline*, *Compare with baseline* | `ImageSeries.IsBaseline`, `BaselineSince`, `BaselineUntil`; `ImageSeriesManager.SetBaseline`, `BaselineFor`; `DicomViewerViewModel.CompareWithBaselineCommand` |
| Viewer window | A window hosting the DICOM Viewer for saved image series (no series list, import or Series tab), opened from the Images tab, testing dialog, follow-ups, the QC page and the Client Report Viewer; read-only for clients. Measurements on a saved series are saved per slice 0.5 s after a change. | Window title "<unit> · <scan setting>" | `DicomViewerWindow`, `ViewerHostOptions` (`ReadOnly`, `SaveAnnotations`), `DicomViewerViewModel.OpenSavedAsync`, `ViewerPaneViewModel.SavedSeries`, `SavedAnnotationMapper` |
| Key image | A slice of an image series, with its window/level, marked for the test report; changes are audited. | *Mark as key image* | `SavedAnnotation.IsKeyImage` (`Kind = "KeyImage"`), `ImageAnnotations.IsKeyImage` |
| Report images | The key images ticked *Show in report* on the image series linked to a test session, rendered with their window/level and measurements (≤ 1024 px wide) and printed two per row with captions in the test report's Images section; a missing file prints only "Image file missing: …". | Images (test report) | `ReportImages`, `ReportImage`, `ReportContext.KeyImages` |
| Show in report | Whether a key image is printed in the test report; ticked when the key image is marked, changed on the testing dialog's Images tab; audited, and on a signed test needs the amendment reason. | *Show in report* | `ImageAnnotations.ShowInReport`, `ImageSeriesManager.SetShowInReport`, `KeyImageRow` |
| Anonymisation | Removing patient identifiers from the saved copy of a series (PS3.15 basic profile; dates, technique and device kept; private tags removed; leftover patient text removed; UIDs replaced consistently). | Anonymisation preview | `DicomAnonymiser`, `AnonymisationPreview`; `ImageSeries.SourceUidHash` |
| Black-out | Pixels covered (set to the minimum stored value) in the saved copy to remove burned-in text; required for US, burned-in YES, secondary capture and similar. | Black-out | `DicomBlackout`, `BlackoutRect`, `BlackoutPlan` |
| Black-out editor | Dialog over *Save to unit…* where rectangles are drawn (or suggested from ultrasound regions) on all images or one, previewed, and confirmed with "No identifying text remains". | *Black out…* | `BlackoutEditorViewModel`, `BlackoutRegionItem`, `BlackoutEditorView`; `ViewerPaneViewModel.BlackoutPreview` |
| Mirrored ROI | A copy of an ROI placed in the other panes at the same patient position while slices are synchronised, showing Δ mean from the original. | Δ in the value | `Annotation.MirrorOf` |
| Series tab (side panel) | The side panel's first tab: import buttons, import progress, the series list, skipped files. Not in a viewer window. | Series | `SidePanelTab.Series`, `ViewerSidePanelView` |
| Header summary | The Header tab's default view: the values of the slice shown that are usually needed, in sections (Series, Device, Technique, Dose, Image), from the DICOM header in memory. | Header tab; "Back to summary" | `DicomHeaderSummary`, `HeaderSummarySection`, `HeaderSummaryRow`, `DicomViewerViewModel.HeaderSummary` |
| Tag list | The Header tab's view of every element of the file, one line per tag under collapsible groups. Read from the file only while it is on screen. | "Show all tags" | `DicomTagRow`, `HeaderItems`, `DicomViewerViewModel.ShowAllTags` |
| Image text | Everything written over an image in a pane or an exported image: corner text, measurement labels, orientation letters and the scale bar. *Avoid:* overlay (alone), annotations (for corner text). | Image text (ribbon switch) | `ImageTextContent`, `ImageTextLayout`, `ImageTextPlan`, `DicomViewerViewModel.ShowImageText` |
| Corner text | The four blocks of image text in a pane's corners: what the image is, where the slice is, how it was acquired, how it is displayed. | | `ImageTextContent`, `CornerBlock` |
| Measurement label | The block of image text beside an annotation: its name, if it has one, then its values on short lines. Not `Annotation.Label` (see Known drift). | | `Annotation.LabelLines`, `ImageTextLayout` |
| Orientation letters | R, L, A, P, H, F at the middle of a pane's edges, from Image Orientation (Patient) or Patient Orientation. | | `ImageGeometry.EdgeLetters` |
| Scale bar | A ruler with a round length in mm at the bottom centre of a pane; follows the zoom. | | `ScaleBar`, `ImageTextLayout.ScaleBarLengthMm` |
| Colour LUT | The colour table a pane applies to its grey values, after window/level and inversion: Grey (default), Inverted Grey, Rainbow, Jet, Cool, Bone, and the DICOM standard palettes Hot Iron, PET, Hot Metal Blue and PET 20 Step. Chosen per pane, reset on a new series; colour frames ignore it. Key images, report images and PNG export use it. *Avoid:* palette, colour map, colormap (except the DICOM standard's own "color palette" wording). | Colour (Window group; pane context menu, Colour group) | `ColourLut`, `ColourLuts`, `LutFiles` (`Services/Imaging/`), `ViewerPaneViewModel.Lut`; `ImageAnnotations.Lut` (LUT name, NULL = Grey) |
| Colour bar | The strip at a pane's right edge with the window's top and bottom values in the colour LUT's colours; hidden for Grey, colour frames and when image text is off. Laid out once by the image text plan, drawn by the canvas and by the PNG export. | | `ColourBarPlan`, `ImageTextLayout.BuildColourBar`, `ImageTextContent.WithColourBar` |

## Accounts and access

| Term | Definition | On screen | Code / database |
|---|---|---|---|
| Account | A person's sign-in with name, contact details and access level. *Avoid:* user (in UI text), login. | User Accounts | `User`, `UserManager`; table `Users` |
| Access level | Administrator (0), Physicist (1) or Client (2). *Avoid:* role (the `Role` column is a job title field). | Access level | `AccessLevels`; `Users.AccessLevel` |
| Administrator | Access level with everything, including the Admin page. | Administrator | `AccessLevels.Administrator` |
| Physicist | Access level for the physicist and client applications. Also the person recorded on a test session. | Physicist | `AccessLevels.Physicist`; `TestSessions.Physicist` |
| Client account | An account with the Client access level: read-only, limited to its assigned sites. | Client | `AccessLevels.Client` |
| Assigned site | A site a client account may view. | Sites this client can view | `ClientAccess`; table `ClientSites` |
| Visible sites | The sites the signed-in account can see: all for administrators and physicists, assigned sites for clients. | | `ClientAccess.VisibleSiteIds` |
| Sign in / sign out | Starting and ending a session in the app. *Avoid:* log in, log out, login. | Sign In; Sign out (see drift for the code names) | `UserAuthentication.SignIn`, `Logout`; `LoginViewModel` |
| Password change required | The flag that makes an account choose a new password before sign-in completes. *Avoid:* password reset (for the flag). | Choose a new password | `Users.PasswordResetFlag`; `User.PasswordResetRequired` |
| Physicist applications / client applications | The two sidebar groups of pages, by access level. *Avoid:* page group (for these). | PHYSICIST APPLICATIONS, CLIENT APPLICATIONS | `CanUsePhysicistApplications` |
| Page group | A sidebar header that opens and closes to show the pages under it; not a page. Opens by itself when one of its pages becomes the current page; when closed, its header is highlighted if it holds the current page. *Avoid:* sidebar group, section, menu. | the headers below | `SidebarPageGroup`; `HomeViewModel.PageGroups` |
| Physics Testing | Page group: Equipment Manager, QC, Follow-ups, Test Equipment. | Physics Testing | `HomeViewModel.PhysicsTesting` |
| Radiation Safety | Page group: Shielding, Dosimetry. | Radiation Safety | `HomeViewModel.RadiationSafety` |
| Physics Tools | Page group: DICOM Viewer, Resources. | Physics Tools | `HomeViewModel.PhysicsTools` |
| Current page | The page shown in the home layout, highlighted in the sidebar. | | `HomeViewModel.CurrentPageName`, `CurrentRoute` (= `Sidebar.CurrentRoute`; each `SidebarItem.Route` is its page name) |

## App structure

| Term | Definition | On screen | Code / database |
|---|---|---|---|
| Page | A sidebar destination. *Avoid:* screen, view (for a page). | sidebar entries | `ApplicationPageNames`, `PageViewModel` |
| Dashboard | Start page for physicists: counts, due dates, calibrations, QC and the schedule. | Dashboard | `DashboardViewModel` |
| Chart carousel · position dot | The Dashboard panel that shows one dashboard chart at a time (27 charts: equipment, due dates, testing, follow-ups, QC, test equipment, radiation safety), each with a note saying what it counts and over which period. The arrows at its sides step through the charts and wrap round; one position dot per chart below it shows where you are, and a click on a dot opens that chart. The Go to chart dropdown in its header lists every chart by title and opens the one picked. A reload keeps the chart shown. *Avoid:* slideshow, chart tabs, graph (for a chart), task dot (the schedule's marker). | Previous chart, Next chart, Go to chart; Chart 3 of 27: {chart title} (dot tooltip); 3 of 27 | `DashboardCharts` (`Load`, one builder per chart), `DashboardChart` (`Kind` Pie / Columns / Rows / Line, `Note`), `DashboardViewModel.ChartIndex`, `ChartDots` / `ChartDot`, `GoToChartCommand`, `ChartTitles` (dropdown items; `DashboardView.OnGoToChartPicked` runs `GoToChartCommand` and resets it), `NextChartCommand`, `PreviousChartCommand`
| Equipment Manager | Page for sites, units and everything recorded about them. | Equipment Manager | `EquipmentManagerViewModel` |
| Unit tab view model | The child view model of one tab of the selected unit, with its own load state and banner. The Reports and Shielding Designs tabs, and the Performance and Reference Comparisons tabs inside Testing, read when first shown for the unit; the Test Results and Images tabs read when the unit is selected. | Test Results, Performance, Reference Comparisons, Images, Reports, Shielding Designs tabs | `UnitTestingViewModel`, `UnitImagesViewModel`, `UnitReportsViewModel`, `UnitDesignsViewModel` |
| Selected unit details | The values the Unit Details panel shows for the selected unit, as one record; null when no unit is selected. | Unit Details | `SelectedUnitDetails`, `EquipmentManagerViewModel.SelectedUnit` |
| Client Report Viewer | Read-only Equipment Manager for client accounts, limited to visible sites. | Client Report Viewer | `ClientReportViewerViewModel` |
| Admin page | Accounts, backups, test intervals, audit trail and demonstration data. | Administration (tooltip) | `AdminViewModel`; `ApplicationPageNames.Admin` |
| Unit tab | A tab of the selected unit: Details, Test Results, Performance, Reference Comparisons, Reports, Images (plus Shielding Designs in the Client Report Viewer). | Test Results (both views) | `SelectedUnitTabIndex` |
| Unit editor | Dialog to add or edit a unit. | | `UnitEditorViewModel` |
| Dialog | A modal window opened from a page through its `DialogManager`. | | ShadUI `DialogManager` |
| Global search | The Ctrl+K box in the header that finds sites, units and test sessions in visible sites. | Search sites, units, serial numbers, tests… | `Models/GlobalSearch.cs` |
| List shortcuts | The keys and the double-click shared by the lists of the list pages: Ctrl+N add, F2 edit, Delete delete, F5 reload, Enter or double-click open, Ctrl+F filter box. *Avoid:* hotkeys, accelerators. | key in the button's tooltip, e.g. "Reload (F5)" | `Controls/ListShortcuts.cs` (attached properties) |
| Grouped list | A list whose grid shows group header rows with a count over their item rows ("MRI (6)"), expanded on open; selecting a group header row selects no item. *Avoid:* tree (alone), hierarchy, category rows. | group header text, e.g. "MRI (6)" | `GroupRow<T>`, `GroupedRows`, `GridColumns.Grouped`; `Controls/GroupHeaderCell` |
| Toast | A short notification shown on a page. | | ShadUI `ToastManager`; `ViewModelBase.NotifyUser` |
| Load state · load error banner | A view model's reads: whether one is running, the message of the last one that failed, and Retry. A failed load keeps what was shown and logs. The banner shows the message above the page's content with a Retry button, and is hidden when no load has failed. *Avoid:* error toast (for a failed load). | "Could not load …" and Retry | `LoadState` (`ViewModelBase.Loading`, `Loading.Run`), `Controls/LoadErrorBanner` |
| Logo (Peak O) | The Olympus brand mark: the badge plus the outlined word OLYMPUS and the tagline MEDICAL PHYSICS SOLUTIONS. Versions: on dark, on light, one colour. *Avoid:* emblem, crest. Rules: `brand-guide` on OLY-31. | login page | `Assets/Logos/Olympus Logo-on-dark.*`, `…-on-light.*`; masters in `design/peak-o/` |
| Badge · app icon | Badge: the ring with the Gaussian peak, without text. App icon: the badge on a dark rounded tile (exe, taskbar, window). *Avoid:* symbol, avatar (for the badge). | sidebar header | `Assets/Logos/Olympus Badge-on-dark.png`, `…-on-light.png`; `Assets/Icons/Olympus Icon.ico` |
| Backlog | The user's living list of bugs, layout errors and wanted changes; entries have a Kind (BUG, LAY, CHG, ADD, REM) and an ID such as LAY-014. *Avoid:* issue list, bug list (Paperclip issues are a different system). | | `docs/backlog.md`, `docs/backlog-archive.md` |
| Accent colour | The one brand colour (teal). Only for the primary button, focus ring, selected sidebar item, selected grid row or list item (architecture.md D39) and the logo's peak. Never a status colour. | | `AccentColor*` in `Styles/Theme.axaml` (added with the OLY-31 wiring spec) |

## Data and operations

| Term | Definition | On screen | Code / database |
|---|---|---|---|
| Data folder | The per-user folder holding the database, assets, protocols, logs and backups. | Open Data Folder | `GlobalConfig.appFolder`; `%APPDATA%\Olympus\Olympus2` |
| Asset folder | `Assets/` inside the data folder: photos, attached reports, resources, shielding images. | | `GlobalConfig.assetsRoot` |
| Portable path | A path stored relative to the asset folder. | | `ToStoredAssetPath`, `ResolveAssetPath` |
| Backup | A copy of the database in `Backups/`: automatic (start-up, exit) or manual, with its assets file beside it when there are files to include; the rest of the asset folder is copied by the asset backup. | Admin › Backups | `BackupService` |
| Backup assets file | The ZIP written beside a backup (`<backup> assets.zip`) holding the asset folders backups include (shielding verification photos); restored with the backup, pruned with it. | | `BackupService.AssetsPathFor`, `WriteAssets`, `RestoreAssets`, `IncludedAssetFolders`; `BackupInfo.HasAssets` |
| Safety copy | The backup of the current database taken just before a restore. | | `BackupService.Restore` |
| Asset backup | Incremental copy of the asset folder into `<chosen folder>/Olympus Assets`: new or changed files only (size + modified time), via `.partial` files; never deletes at the destination; skips `Images/.staging`; audited and logged; optionally after each automatic backup (closing waits at most 60 s). Only a run that copied every file counts as the last asset backup. *Avoid:* asset sync. | Admin › Backups › Asset backup | `AssetBackupService`, `AssetBackupResult`; `BackupSettings.AssetBackupFolder`, `AssetBackupAfterAutomatic`, `LastAssetBackup`; audit entity `AssetBackup` |
| *Back up assets now* | Runs the asset backup to the chosen folder now, with progress. | *Back up assets now* | `AdminViewModel.BackUpAssetsNowCommand` |
| Log | Daily text log in `Logs/`, kept 14 days. | | `LogService` |
| Sync service | The server for multi-user sync: holds the master database, accounts, devices and files; the desktop app syncs with it over HTTPS. | | `Olympus.SyncService` project; `Tests/Olympus.SyncService.Tests` |
| Sync device | One installation registered on the sync service by signing in; it holds a refresh token and can be revoked. Not the same as a test instrument. | | table `Devices` (service); `DeviceUid` |
| Access token / refresh token | Opaque random tokens for the sync service: the access token (15 minutes) authorises requests; the refresh token (30 days, sliding, used once) replaces it. The service stores only their SHA-256 hashes. | | `TokenService`; tables `AccessTokens`, `Devices` |
| Blob store | The sync service's content-addressed file store (`blobs/ab/cd/<sha256>`), never modified once written. | | `BlobStore` |
| Row store | The sync service's master database of generic rows (table, Uid, payload, sequence number) behind one interface. | | `IRowStore`, `SqliteRowStore` |
| Uid | The 32-character lowercase hex name of a record on every installation and on the sync service; the local row `ID` never leaves the installation. Random, or computed for seeded rows. Not the DICOM UID. | | column `Uid` on 25 tables; `SyncUid`; `UX_<Table>_Uid` |
| Computed Uid | The Uid of a row every installation creates for itself (default `Admin`, a seeded suite, a modality's interval, a setting by its key): the first 32 hex characters of SHA-256 of `olympus:<Table>:<key>`. Two installations that seed the same row get one record. | | `SyncUid.Deterministic`, `SyncStore.Seeded` |
| Sync catalogue | The list of every table and column with its sync group and kind (synced, link, embedded link, path, local-only, derived). The app and the sync service read the same list; a test fails when a table or column is missing from it. | | `SyncSchema` in `Olympus.Sync.Contracts` |
| Record table | A table whose rows are the units of conflict in sync: aggregate roots and stand-alone rows, with a Uid. Not: a child table (its rows travel inside the root). | | `TableDef.IsRecord`; `SyncSchema.Tables` |
| Local-only column | A column that stays on the installation (`DoseReports` patient columns and `Notes`, `Users.LastLoggedIn`). | | `ColumnKind.LocalOnly` |
| Pre-upgrade backup (sync) | The manual-kind backup taken once, before the first Uid column is added to a database that holds data. | Admin › Backups ("Olympus backup before sync upgrade …") | `SyncStore.PreUpgradePrefix` |
| Audit trail | Append-only record of who changed what, when, with old and new values. One row is an audit entry. | Admin › Audit Trail | `AuditTrail`; table `AuditLog` |
| Demonstration data | Sample units (serials starting `DEMO-`), reference models, test sessions and synthetic image series (DEMO-CT-401/402/904: "ACR – Adult abdomen" and "Daily water" per test, first year the baseline, 401's latest +6 HU; DEMO-MR-501: "ACR – T1"/"ACR – T2"; a ring-artifact record on 402), plus records for the newer features: 12 test instruments (one expired, one due soon, one retired) recorded on each test, signatures, resolved follow-ups and retests, overdue/due-soon units and a 6-month interval override, daily/weekly QC, six dosimetry reports (MRNs `DEMO-`), site contacts, calendar tasks for the signed-in account, and shielding designs for DEMO-XR-101/CT-401/NM-801 with a signed verification (west wall fails) and a draft. Everything carries the "[Demonstration data]" marker or a `DEMO-` prefix and can be added and removed. Series are saved through `SeriesSaver`, so they are anonymised. *Avoid:* test data, demo data (in docs). | Demonstration Data | `DemoDataService` (partial: `.Records.cs`, `.Shielding.cs`), `DemoDataResult.ImageSeries`, `DemoDataExtras`; `SyntheticDicom.Disc`, `RingArtifact`, `WriteMrSeries` |

---

## Overloaded words

Words that mean several things. Always qualify them.

| Word | Use instead |
|---|---|
| report | attached report · test report · visit report · dose report · shielding report · (page) Client Report Viewer |
| brand | practice brand (on client PDF reports) · Olympus brand (the app's own logo, icon and colours, OLY-31) |
| status | unit status · site test status · Draft/Complete · result status · overall result · due state · calibration state · QC due state · shielding design status · verification status (Draft/Complete/Signed; its outcome is the verification result) |
| test | test (one check in a test suite) · test session (one run) · test suite (the tests for a modality) · QC check (never "test") · unit tests (the xUnit project; never a "suite") |
| protocol | test protocol (legacy name of a test suite) · CT default protocol |
| modality | unit modality · modality group |
| model | model (text) · reference model · view model (MVVM) |
| physicist | Physicist access level · primary physicist · test session's physicist |
| facility | parent facility only; a client location is a site |
| check | QC check only |
| issue | follow-up (UI and docs); `TestIssue` in code |
| design | shielding design; UI design work is "layout" |
| method | test method (how readings become a result) · calculation method (shielding design) · verification method (check source or x-ray beam) |
| source | floorplan source (radiation source on a shielding floorplan) · check source (shielding verification and the Test Equipment inventory) · data source / citation (`DataSource`, reference values) |
| session | test session; time signed in is a "sign-in" |
| window | window/level (image grey scale) · the app window · viewer window or side panel window (see those rows); a viewer image area is a "pane" |
| series | imported series (DICOM Viewer, not saved) · image series (saved to a unit: test series or artifact record); never a test session |
| group | sidebar group (PHYSICIST / CLIENT APPLICATIONS headings) · page group (Physics Testing, Radiation Safety, Physics Tools) · modality group · suite group (a suite test's Group in the Outline; code `SuiteTest.Section`) |
| reference | formula reference (a `{path}` variable in a formula) · reference model (baseline specification of a make and model) · reference field · regulatory reference (a cited rule, `DataSource`); never bare "reference" |
| condition | static condition (`when`) · applies condition (`applies`) |
| export | CSV export (Export CSV… for one table · Export Input Pages… for every table of a session; both write page values) · Export PDF (a test report) · Export (a template file on the Report Templates page) |
| input | test input · page column · page cell; use each specific name |
| reading | reading (one measured value or checklist answer) · reading index (the position in a multi-reading input, `<id>#n`) · row position (a page key’s `#n`) |
| baseline | baseline series (image series reference for a unit and scan setting) · a reference model is the "baseline specification" of a make and model · void baseline (shielding verification void test); keep them distinct |
| version | suite version · release (no version number) · test session version (amendment) · protocol version (legacy `TestProtocol.Version`) · `schemaVersion` (suite definition format) |
| draft | Draft test session · draft suite version · draft release; always qualify |
| retired | retired suite version · retired release · retired test instrument |
| override | override layer · interval override · radionuclide data-folder override; a changed target is not an override |
| constant | suite constant · shielding constant · dose rate constant |
| pin | release pin; floorplan markers are never "pins" |
| assignment / assigned | suite assignment · assigned site |
| picture | step image (a walkthrough step's picture) · unit photo · verification photo · image series (DICOM); never "image" for a step |
| Series tab | the ribbon's Series tab (Import, Series picker) · the side panel's Series tab (the series list); docs say which one each time |
| block | test report block (an element of a test report template); image text block (corner text, measurement label); ribbon group (prose only) |
| template | test report template; template version; template file (an exported template version); XAML data template (code only) |
| release | release (a named set of suite versions and template versions) · release bundle (the `*.olympus-release.zip` file) · release notes panel (the dialog); never "release" for the file |
| home | suite home (the suite's card screen) · Home (the sidebar page; `HomeViewModel`) |
| page | sidebar page (Test Suites page, Report Templates page) · PDF page (a page of a report: the "Page N" marker, `{page.number}`) · input page (`SuitePage`) · page-break block (a block that starts a new page; see Page-break marker) |
| palette | Colour LUT (DICOM Viewer; the DICOM standard's own "color palette" wording only) · report designer palette (the block list on the Report Designer) |

---

## Known drift

Places where a concept has more than one name, or one name covers two concepts. Fix these in
code and on screen when the area is next touched (it needs a build and tests), then remove the row.

| Where | Problem | Canonical fix |
|---|---|---|
| Field label case | Details panes of the Equipment Manager and Client Report Viewer use sentence case ("Parent facility", "Serial no.", "Last tested", "Next due"); editor dialogs and grid columns still show Title Case ("Parent Facility", "Serial Number"), which is what this glossary's On screen column lists. | Sentence case for field labels everywhere (CODEBASE.md §14.1) when the dialogs and grids are next touched. |
| Accent colour | This glossary says teal and that the primary button uses it; `Styles/Theme.axaml` has a blue `AccentColor` (architecture.md D45) and a neutral `PrimaryColor` button. | Board decides between the brand guide (OLY-31) and D45; then align this row or the theme. |
| Database column `Modality` | Holds a unit modality in `Units`/`TestIntervals` but a modality group in `ReferenceUnitModels`/`Resources`. | Treat by table; any new column uses `ModalityGroup` for groups. |
| `UnitType` | Code/JSON name for unit modality (`TestProtocol`, `TestSession`, `ReferenceModel`). | Keep in code; say "unit modality" in docs. |
| `Owner` columns | Mean primary physicist. | Keep in database; say "primary physicist". |
| `TestIssue` | Code name for a follow-up. | Keep in code; say "follow-up". |
| `Logout` in code | The screen says "Sign In" and "Sign out"; the code still says `Logout` (`UserAuthentication.Logout`, `MainViewModel.Logout`, `LogoutCommand`, `OnLogoutClick`) and `LoginViewModel`. | `SignOut` in code when next touched. |
| Test type "Quarterly QC" | A test session type that sounds like a QC check. | Consider "Quarterly test". |
| "Default Manufacturer Protocols" tab | Holds the ACR CT accreditation protocols. | Consider "CT Default Protocols". |
| `TestProtocol` / "Protocol:" label | The legacy name of a test suite; `TestSessions.ProtocolName` / `ProtocolVersion` hold the suite name and version number. The reports and the testing screens use suites; `TestProtocol`, `TestProtocolService` and `TestEvaluator` remain as the legacy reader and mapper. | Test suite; remove the legacy reader and mapper once no protocol file is read. |
| `Annotation.Label` | In code "label" is the name the user gives a measurement; on screen and in docs "measurement label" is the block drawn beside the shape. | Keep the code name; say "name" for what the user gives a measurement, and "measurement label" only for the block on the image. |
| `Release.ReportTemplate`, `TestSessions.ReportTemplate` | The text column (a layout name, always `standard`) is still written from the release but is no longer read; the template version is `TemplateVersionID` on release items and test sessions. | Keep the column (additive schema); remove this row when the column is dropped. |
| Admin page | Tooltip says "Administration"; page and code say Admin. | Minor; leave. |
| Serial No. / Model No. | Short forms of Serial Number / Model Number in grids. | Acceptable abbreviations. |
| Test Suites page path | The spec (section 10) names `ViewModels/TestSuitesViewModel.cs`; the code is `ViewModels/Designer/TestSuitesViewModel.cs`. | Keep the code path; fix the spec when it is next edited. |
| `SuiteTest.Section` and "section" in code | The code and JSON call a suite test's group a section (`SuiteTest.Section`, `OutlineSectionViewModel`, `TestPatterns`' `Section`); the screen says Group. | Keep the code and JSON names; say "group" in the UI and docs. |
| Publish view names | `PublishSuiteView` and `PublishSuiteViewModel` still say "publish dialog"; the Publish is now a suite screen (`SuiteScreen.Publish`). | Keep the code names; say "Publish screen" in docs. |
| Release pin picker label | On screen "TEST SUITE RELEASE" (Admin › Users) for what this glossary calls a release pin. | Board decides: keep the label, or rename it to "Release pin" to match this glossary. |
| "Survey" in shielding verification labels | The start dialog and editor say "Survey date *", "Surveyor", "SURVEY", "barriers to survey", while the glossary avoids "shielding survey" for a verification; the editor's method label is "Verification method", glossary "Method". | Keep "survey" only for the act of measuring (date, surveyor); call the record a shielding verification. Align the method label when next touched. |
| "dosimetry report" | The dose report PDF's page header ("PATIENT DOSIMETRY REPORT") and the demonstration data summary text still say "dosimetry report"; the canonical term is dose report (the Dosimetry page and the Client Report Viewer now use it). | "dose report" there too. |
| "Make" for the manufacturer | The Shielding page's unit grid, the Resources grids and the Equipment Manager's unit filter placeholder say "Make"; the canonical label is Manufacturer (the Equipment Manager unit grid and the unit editor use it). | "Manufacturer". |
| "Session notes" | The testing dialog's notes field; on screen a test session is a "test". | "Test notes". |
| "issue" in follow-up messages | Two `TestIssues` errors (`Models/Testing/TestIssues.cs`) shown to users still say "That issue no longer exists." / "That issue is already resolved or no longer exists." | "follow-up" in the messages. |
