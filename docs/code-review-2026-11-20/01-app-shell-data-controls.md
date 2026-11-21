# Code review notes: Application shell, data layer, styles and controls

Part of the [code review of 20 November 2026](README.md). Commit `0d8c37f`, version 2.9.3. Notes only: no code was changed.

Each finding: category, severity (P1 data loss or wrong regulated result or access failure; P2 wrong result or failed operation under stated conditions, or a significant maintainability or speed cost; P3 minor), where, evidence, why it matters, direction, confidence. A **Verification** line means a second, stronger model re-traced the claim against the code.

## A01: `(root)`, `Data`, `Factories`, `Styles`

Slice: 25 files (App/Program/ViewLocator/AppFonts, Data/*, Factories/PageFactory, Styles/Controls.axaml, Styles/Theme.axaml). All read in full.
Spot-verified (no finding): Dark/Light theme dictionaries have the same 116 keys; NCRP 147 Table 4.7 rows are internally consistent (leakage + side = L+Side, leakage + fwd/back = total, within rounding); Archer fits for Tc-99m lead, I-131 lead and Lu-177 lead reproduce their listed HVL; NCRP 147 CT kappa values (9e-5, 3e-4) and body factor 1.2 are as published; every ApplicationPageNames member has a DI registration and a switch arm in App.axaml.cs.

### A01-01 · BUG · P2 · The shipped app can only ever open Olympus2_Test.db; the Prod database path is unreachable
- Where: `Data/GlobalConfig.cs:22,55-58`, `ViewModels/AdminViewModel.cs:131`
- Evidence: `public static string appState = "Design";` ... `currentDBPath => appState == "Prod" ? dbLocation_prod : dbLocation_test;`
- Why it matters: grep of the whole repo (`grep -rn "appState" --include=*.cs --include=*.axaml`) finds no assignment of `"Prod"` outside tests (tests only set "Design"). A release therefore writes every customer record to `Olympus2_Test.db`, Admin shows "Test database", and `dbLocation_prod` plus the "Prod" branch are dead. `architecture.md:195` and `CODEBASE.md:293` describe Prod/Design as a working switch, and the sync design says "only the Prod database syncs", which cannot hold while nothing selects Prod. The tech-debt plan (`docs/superpowers/plans/2026-11-09-technical-debt-elimination.md:98`) records this as known and deferred, so it is a decision, not a surprise.
- Direction: replace the string flag with one explicit selector (`GlobalConfig.UseDatabase(path)` as the plan proposes, or a build/env choice), default a release to the Prod file, keep tests on their own path. Until then correct the architecture text.
- Confidence: high on the trace; not verified whether packaging scripts rename the file.
- **Verification:** CONFIRMED, severity P3. `Data/GlobalConfig.cs:22` initialises `appState = "Design"` and `:58` selects `dbLocation_prod` only when `appState == "Prod"`; a repo-wide grep (cs, axaml, csproj, Packaging, tools, Program.cs, App.axaml.cs) finds no assignment other than the two test files (`Tests/.../TestEnvironment.cs:119`, `TestingTests.cs:277`), both setting "Design". `dbLocation_test` is never reassigned in production code either. So the running app always uses `Olympus2_Test.db`, and `ViewModels/AdminViewModel.cs:131` always shows "Test database". `docs/superpowers/plans/2026-11-09-technical-debt-elimination.md:98` records this explicitly as known and left for the user to decide. **Correction:** impact is overstated for P2. No data is lost or misrouted (all data consistently lives in one file, and `SyncStore`/`BackupService` key off `currentDBPath`, not the flag); the harm is a misleading file name/Admin label and stale docs (`architecture.md:195`, `CODEBASE.md:183,293`, sync design `2026-11-08-multi-user-sync-design.md:782` "only Prod syncs" is not enforced anywhere in code). It is a known, deliberately deferred decision, so P3 (docs/label), plus a decision the user owes before release. Note a later switch to Prod would make existing users' data in `Olympus2_Test.db` appear to vanish; any fix needs a migration/rename step.

### A01-02 · PERF · P3 · IX_Units_Site is bypassed because Units.SiteID is TEXT and every query casts it
- Where: `Data/DatabaseSchema.cs:41,83`; casts at `Models/EquipmentManager.cs:117`, `Models/Qc/QualityControl.cs:340`, `Models/CalendarTaskRepository.cs:567`, `Models/Imaging/ImageSeriesManager.cs:125`
- Evidence: `SiteID  TEXT NOT NULL` (Sites.ID is INTEGER) and `CREATE INDEX IF NOT EXISTS IX_Units_Site ON Units(SiteID)`; queries use `WHERE CAST(SiteID AS INTEGER) = $id` / `ON us.ID = CAST(lu.SiteID AS INTEGER)`.
- Why it matters: an expression on the column cannot use an index on the raw column, and a TEXT column joined to an INTEGER one is compared with numeric affinity, so the index is not used there either. Site delete, QC site queries and calendar joins scan Units. Small tables today, so P3.
- Direction: add an expression index `ON Units(CAST(SiteID AS INTEGER))` (additive, fits the `HasColumn`/IF NOT EXISTS migration style), or migrate the column to INTEGER and drop the casts.
- Confidence: medium. Did not read every Units query (only grepped for `SiteID`), and SQLite's planner was not run.

### A01-03 · BUG · P3 · Db.Value stores DateTime as "O" text whose suffix depends on DateTime.Kind
- Where: `Data/Db.cs:114-120`, reader `Data/Db.cs:136-139`
- Evidence: `DateTime d => d.ToString("O", CultureInfo.InvariantCulture)`
- Why it matters: Local values serialise with an offset (`...-05:00`), Utc with `Z`, Unspecified with none. Any SQL `ORDER BY`/`>=`/`<` on such a column compares text, so rows written with different kinds (or across a DST change in local time) sort and filter in the wrong order. The calendar avoids this with its own `Iso()` format (`CalendarTaskRepository.cs:525`), which shows the problem is known elsewhere. 79 `DateTime.Now/UtcNow` uses exist in Models, so mixing is plausible.
- Direction: normalise in `Db.Value` (always UTC `O`, or always the same fixed local format) and document it; or make `Db.Date` the only reader and forbid SQL range queries on columns not written through one path.
- Confidence: low. Inferred from the format string; I did not trace which columns are range-queried with mixed kinds.

### A01-04 · CONSISTENCY · P3 · Five near-identical Archer-fit structs, copied field by field between layers
- Where: `Data/NcrpCtData.cs:41`, `Data/NcrpTableA1.cs:24`, `Data/RadionuclideTable.cs:37`; plus `Services/CtShieldingCalculator.cs:33` (`UsedFit`) and `Services/ShieldingConstants.cs:299` (`Fit`)
- Evidence: `public readonly record struct Fit(double Alpha, double Beta, double Gamma);` declared in both NcrpCtData and NcrpTableA1; callers re-wrap (`new UsedFit(ct.Alpha, ct.Beta, ct.Gamma, ...)`, `new Fit(f.Alpha, f.Beta, f.Gamma, ...)`).
- Why it matters: every new source of fits (the radionuclide table already added a third) needs another struct and another copy loop, and the Archer maths cannot take one parameter type. The tables also disagree on key handling: Table 4.5/4.7 use `StringComparer.OrdinalIgnoreCase`, `NcrpTableA1.Fits` and `NcrpCtData.Fits` are case-sensitive, so `"lead"` finds a Table 4.7 row but no fit.
- Direction: one `ArcherFit(Alpha, Beta, Gamma, string? Source)` in Data used by all tables and calculators; build the fit dictionaries with one comparer.
- Confidence: high on duplication; behavioural impact of the case difference not traced (materials come from a drop-down).

### A01-05 · DEAD · P3 · ShieldingOptions.AvailableCalculationMethods is a copy of CalculationMethods; its guards can never fire
- Where: `Data/ShieldingOptions.cs:19-26,39`
- Evidence: both arrays hold `{ MethodRadiographic, MethodCt, MethodNuclearMedicine, MethodOutside }`; `return AvailableCalculationMethods.Contains(preferred) ? preferred : MethodRadiographic;`
- Why it matters: `DefaultCalculationMethodFor`'s fallback is unreachable and `ShieldingDesignEditorViewModel.State.cs:265` `ShowCalculationMethod => ...Length > 1` is always true. `CalculationMethods` itself is referenced only by tests and one doc cref (grep `CalculationMethods\b` over *.cs/*.axaml, excluding `Available`).
- Direction: keep one array; if a method is ever hidden again, re-introduce a filtered view then.
- Confidence: high.

### A01-06 · PERF · P3 · Modalities.Is allocates an array per call and Normalize calls it 14 times
- Where: `Data/Modalities.cs:42-50,54-55`, callers `Data/ShieldingOptions.cs:77-85`
- Evidence: `string[] legacy = modality switch { MammoRoom => new[] { "Mammography" }, ... _ => Array.Empty<string>() };` and `All.FirstOrDefault(m => Is(value, m)) ?? value`
- Why it matters: `Modalities.Normalize` is used in 30+ files (list loads, suite/seed code) and `IsShielded` runs `Is` up to 11 times per unit; each call may allocate and runs a LINQ `Any` plus lambda. Cheap per call, wasteful in per-row loops.
- Direction: one static `Dictionary<string,string>(OrdinalIgnoreCase)` from every spelling (canonical and legacy) to the canonical name; `Normalize` = one lookup, `Is(v, m)` = `Normalize(v) == m`.
- Confidence: medium (not profiled).

### A01-07 · BUG · P3 · ResolveAssetPath follows ".." segments out of the Assets folder
- Where: `Data/GlobalConfig.cs:142-170,210-214`
- Evidence: `var parts = relative.Split('/', RemoveEmptyEntries); return Path.Combine(new[] { assetsRoot }.Concat(parts).ToArray());` then `File.Exists(candidate)` returns it.
- Why it matters: a stored photo path such as `../../../x/secret.png` (arriving through sync or a hand-edited database) resolves to a file outside the data folder, which Olympus then loads or embeds. The first branch (`Path.IsPathRooted(stored) && File.Exists(stored)`) also accepts any absolute path by design. Impact is limited to image rendering, hence P3.
- Direction: after combining, `Path.GetFullPath` and require it to start with `assetsRoot + separator`; reject `..` parts in `CombineUnderAssets`.
- Confidence: medium; did not trace every consumer of the returned path.

### A01-08 · BUG · P3 · Some status text colours miss the 4.5:1 rule the theme states (Light theme)
- Where: `Styles/Controls.axaml:1192-1194` (`TextBox.PageCell.Ambiguous` uses `WarningColor`), `Styles/Theme.axaml:278-279` (`ResultPassColor` #2E8A57 with `ResultPassForegroundColor` #111112), used by `Controls/FloorplanMarkers.cs:45,62`
- Evidence: Theme.axaml line 67 says "*Color = fills and borders; *ForegroundColor = text and icons on cards (4.5:1)". Computed (WCAG formula, by hand): Light WarningColor #C27C0E on white = 3.4:1 (the style paints 20 px body text); #111112 on #2E8A57 = 4.4:1 and white on it 4.3:1.
- Why it matters: ambiguous page-cell numbers and pass-marker labels are harder to read in the Light theme, and `ThemeContrastTests` only checks the `*ForegroundColor` pairs, so neither is covered. Similar: `TextBlock.TileValue.Due/Severe` use fill colours but at 40 px (large text, passes 3:1).
- Direction: use `WarningForegroundColor` for `PageCell.Ambiguous` (and `ErrorForegroundColor` for `.Error/.Draft` for consistency); darken light `ResultPassColor` to about #24794B or give it a white foreground; add both pairs to `ThemeContrastTests`.
- Confidence: medium; contrast computed manually, not with a tool.

### A01-09 · BUG · P3 · Dark FormulaErrorColor text is about 2.5:1 on the card
- Where: `Styles/Theme.axaml:141` (Dark `#FF9D4042`), used as the text brush at `Controls/FormulaEditor.cs:339` and `Controls/MathBlock.cs:146`
- Evidence: Dark CardBackgroundColor #172124 vs #9D4042 computes to about 2.5:1; Light #B4282C on white is 5.4:1. Comment at Theme.axaml:132 says "Error = ErrorColor", but ErrorColor (#E0686A) is not what the key holds.
- Why it matters: error runs in a formula, the very thing the user must notice, are the dimmest text in the dark editor. Stale comment hides the divergence.
- Direction: point dark `FormulaErrorColor` at the `ErrorForegroundColor` value (#F58486) or similar and fix the comment; add the pair to `ThemeContrastTests`.
- Confidence: medium (colours computed by hand; the editor background was assumed to be the card).

### A01-10 · DEAD · P3 · Theme tokens nothing consumes
- Where: `Styles/Theme.axaml` keys `PanelGap` (368), `StatCardMinHeight` (434), `SummaryHeaderMinHeight` (426), `PageListWidth` (517), `InfoColor5/20`, `SuccessColor5/20/60`, `WarningColor5`, `ErrorColor5/20`
- Evidence: scripted search over every *.axaml/*.cs outside Theme.axaml and Tests found no reference; `PageListWidth` appears only in `Tests/.../DesignerStyleTests.cs:28`. (ShadUI/Fluent override keys such as `GhostHoverColor`, `SwitchBackgroundColor`, `SystemAccentColor*`, `LgCornerRadius` also show no Olympus references but are consumed by the libraries, so they are not listed; `ChartSeries2-7` are read via `$"ChartSeries{i+1}"` in tests/`ChartStyle`.)
- Why it matters: every theme (Nord, Aurora, ...) must supply every key, so each dead key is maintenance in every palette.
- Direction: delete the listed keys (and the `PageListWidth` test entry), keeping the status tint scale to the steps actually used (10, 60).
- Confidence: medium; keys built by string concatenation elsewhere would be missed (I grepped `Color{`/`Color$"` patterns in Services/Controls only).

### A01-11 · CONSISTENCY · P3 · Tokens are named per call-site, so one value has several names
- Where: `Styles/Theme.axaml`: `0,0,0,8` is `SidebarSeparatorGap`, `DashboardAgendaRowMargin`, `RowGapBottom`, `RowGapSm`, `HistoryEntryGap`; `4` is `SidebarLogoMargin`, `HelpTipPadding`, `SegmentedPadding`, `RibbonTilePadding`, `ViewerPaneMargin`, `OverlayPadding`, `PhotoRemoveMargin`; photo sizes 104x78 appear as `PhotoThumb*` and `BandPhoto*` (and 104x76 as `DashboardThumbnail*`); `PhotoTileMargin` equals `DashboardThumbnailMargin`.
- Evidence: counts of non-Theme uses: `RowGapBottom` 2, `RowGapSm` 5, `RowGapXs` 2, `PhotoTileMargin` 1, `DashboardThumbnailMargin` 1, `CardGridMargin` 1, `HeaderPadding` 1.
- Why it matters: the "design token" file is a 360-key catalogue of literals; changing one rhythm (e.g. the 8 px row gap) means editing five tokens and finding which view used which, defeating the purpose of tokens. `LgCornerRadius` (10) is smaller than `MdCornerRadius` (12).
- Direction: collapse to the semantic scale (`Space*`, `RowGap*`, `Inset*`) and have per-screen sizes reference it; fix the radius order or document that Lg/Xl are ShadUI-owned.
- Confidence: high on duplication; deleting needs a views sweep.

### A01-12 · CONSISTENCY · P3 · Controls.axaml still holds literal sizes that duplicate existing tokens
- Where: `Styles/Controls.axaml:13,14,21` (64, 12 vs `WorklistThumbnailSize`, `BadgeIconSize`), `:265` (`MinHeight 56`) vs `:1263` (`64`), `:608-609` (`RibbonTool` 52/4 vs `RibbonTileMinWidth`/`RibbonTilePadding`; Theme.axaml:581 says they are "same metrics"), `:634,853,1111` (3 px edges vs `SelectedRowEdgeThickness`), `:720-722` (Avatar 22/11), `:982,1066` (`8,5` twice), `:1153,1167-1173` (gap classes 2/4/8)
- Evidence: `<Setter Property="MinWidth" Value="52" />` beside the token `RibbonTileMinWidth` = 52.
- Why it matters: the file's own banner says "final literals sweep"; these values drift silently when the token changes (e.g. the sidebar edge is documented as "same width as the current sidebar page" but is a separate literal).
- Direction: replace with the tokens; `GapBottomXs/Sm`, `GapRightSm`, `StackXxs` should reference spacing tokens.
- Confidence: high.

### A01-13 · CONSISTENCY · P3 · Copy-pasted style blocks in Controls.axaml
- Where: `Button.Ghost.AttentionTile` (1461-1474) vs `Button.Ghost.SiteCard` (1552-1565) are the same 9 setters plus pointerover rule; `Panel.SetupLocked TextBox/ComboBox` and their `/template/ Border` forms (1857-1872) are four rules with identical setters; `Border.StatusBadge.Pending` and `.Neutral` (799-816) repeat the base rule exactly; `ListBox.Zebra > ListBoxItem:selected` is declared twice (1335, 1345) and its Padding setter repeats the base; `RibbonTile` Button/ToggleButton (1519-1534) are identical.
- Evidence: e.g. `<Style Selector="Border.StatusBadge.Neutral"><Setter Property="Background" Value="{DynamicResource SurfaceRaisedColor}" />` is the base background.
- Why it matters: one change to a "card button" look must be made twice and is easy to miss; ~30 lines of no-op rules obscure the real variants.
- Direction: share via a selector list (`Button.Ghost.AttentionTile, Button.Ghost.SiteCard`; `Panel.SetupLocked :is(TextBox), ...`), drop the no-op Pending/Neutral variants (keep the class names, they cost nothing) and merge the duplicate Zebra rule.
- Confidence: high.

### A01-14 · DEAD · P3 · Stale comments that contradict the code
- Where: `App.axaml:7` ("Always dark" while `ThemeService.Apply` at `App.axaml.cs:180` applies the saved Light/other theme); `Styles/Controls.axaml:847-849` ("SelectionColor is visible in every theme" above a setter that uses `AccentColor10`); `Data/GlobalConfig.cs:43,52` ("Settings > Simulation will store it; until then the default" while `SimulationStorageSettings.LoadAndApply` at `App.axaml.cs:145` already loads it); `Styles/Theme.axaml:132` (see -09); `Styles/Controls.axaml:979-980` ("GroupHeaderRow below", it is above); `Data/AppSettings.cs:19` (Uid comment sits over a `TableSql` with no Uid column; the column is added by `SyncStore.EnsureSchema`).
- Evidence: each quoted in place.
- Why it matters: they send the next reader to the wrong place (e.g. believing the app cannot show a light theme).
- Direction: reword or delete.
- Confidence: high.

### A01-15 · CONSISTENCY · P3 · ImportedSeriesRowTemplate hard-codes the warning text instead of binding it
- Where: `Styles/Controls.axaml:22`, `ViewModels/DicomViewerViewModel.cs:37,44-48`, `Services/Dicom/DicomSeriesLoader.cs:62,193`
- Evidence: `<TextBlock ... Text="Sorted by instance number" />` shown when `HasWarnings`; the view model already exposes `WarningText` (the tooltip uses it) and the real message is "Slices sorted by instance number (positions missing or inconsistent)".
- Why it matters: today only one warning exists so it is right; the next warning added to `ImportedSeries.Warnings` will display the wrong sentence on the row.
- Direction: bind `{Binding WarningText}` (ellipsis-trimmed, tooltip full text).
- Confidence: high (grepped `warnings.Add` in the DICOM loader: one message).

### A01-16 · SPAGHETTI · P3 · App.OnFrameworkInitializationCompleted does DI, storage start-up, sweeps, exit hooks and window creation in one 170-line method
- Where: `App.axaml.cs:27-196`
- Evidence: three parallel lists must stay in step (enum `ApplicationPageNames`, the `AddTransient` block 29-49, the switch 51-74); `ApplicationLifetime as IClassicDesktopStyleApplicationLifetime` is evaluated twice (82 and 182); the exit handler calls `Services.Simulation.SimulationJobs.CancelAllAndWait()` (159) outside the try that protects `FlushOpenDraft`.
- Why it matters: if `CancelAllAndWait` ever throws, the draft flush and the exit backup (`RunOnExit`) are skipped; I did not find a throwing path in `SimulationJobs.Lifecycle.cs:80-86`, so this is defensive. A new page needs three edits and a forgotten switch arm only fails at navigation time.
- Direction: split into `ConfigureServices()`, `InitialiseStorage(bool desktop)`, `HookExit(lifetime)`; register pages from one `Dictionary<ApplicationPageNames, Func<IServiceProvider, PageViewModel>>`; wrap the whole exit handler in the one try.
- Confidence: medium.

### A01-17 · CONSISTENCY · P3 · Db and AppSettings keep parallel connection/transaction overloads with duplicated bodies
- Where: `Data/Db.cs:85-105` (two identical reader loops), `:48-79`; `Data/AppSettings.cs:46-56`
- Evidence: `Query(SqliteConnection...)` and `Query(SqliteTransaction...)` differ only by `command.Transaction = transaction`; `Set`/`Remove` each exist for connection and transaction.
- Why it matters: a fix (e.g. adding a command timeout or logging) has to be made in each copy; `Db.HasColumn`/`TableExists` run on a connection that has an open transaction without joining it (`SyncStore.BackfillDeterministic`, lines 148/157), unlike the other helpers.
- Direction: let the connection overload call the transaction overload through a small `DbScope`/`Func<SqliteCommand>` helper so there is one command-building path.
- Confidence: medium.

### A01-18 · DEAD · P3 · TabControl.Strip template carries a permanently hidden second content presenter
- Where: `Styles/Controls.axaml:485-489`
- Evidence: `<ContentPresenter Name="PART_SelectedContentHost2" ... IsVisible="False" />` next to `PART_SelectedContentHost`
- Why it matters: Avalonia's TabControl only fills `PART_SelectedContentHost`; the hidden copy never shows content (likely left from copying ShadUI's cross-fade template).
- Direction: remove it after a visual check of the DICOM Viewer strip.
- Confidence: low (did not check ShadUI's template or Avalonia 12 source).

### A01-19 · CONSISTENCY · P3 · Users.State is declared DATETIME
- Where: `Data/DatabaseSchema.cs:74`
- Evidence: `State DATETIME,` in the Users table (Sites.State is TEXT).
- Why it matters: gives the column NUMERIC affinity; a numeric-looking value would be converted and read back as a different string. Harmless for "TX", wrong for odd data, and misleading.
- Direction: leave existing databases alone, fix the declaration for new ones (TEXT).
- Confidence: high on the declaration; impact speculative.

#### Files with no findings
`AppFonts.cs`, `Data/ApplicationPageNames.cs`, `Data/DbErrors.cs`, `Data/IsoDate.cs`, `Data/NcrpTable45.cs`, `Data/NcrpTable47.cs`, `Data/UsStates.cs`, `Data/VersionedStore.cs`, `Factories/PageFactory.cs`, `Program.cs`, `ViewLocator.cs`

#### Not covered
(none)

## A02: `Controls`

### A02-01 · CONSISTENCY · P3 · BlockCanvas re-implements LayoutEditor's private Subtree walk
- Where: `Controls/BlockCanvas.Input.cs:301,310-318` vs `Models/Reporting/LayoutEditor.cs:322-333`
- Evidence: identical `Subtree` iterator and `layout.Header.Concat(layout.Body).Concat(layout.Footer).SelectMany(Subtree)` in both
- Why it matters: two copies of "walk every block incl. nested columns" must stay in step if nesting rules change; `SiblingId` also re-derives list lookup that `BlockTargets.Locate` already knows.
- Direction: expose one `ReportLayout.AllBlocks()` / `ReportBlock.Subtree()` in the model and use it from both; ideally have `BlockTargets` return the sibling id.
- Confidence: high (grepped `Subtree` across src; only these two plus a test helper `Flatten`).

### A02-02 · BUG · P2 · async void OnPointerMoved: a failed drag-drop call is unobserved
- Where: `Controls/BlockCanvas.Input.cs:192-206`
- Evidence: `protected override async void OnPointerMoved(...)` ... `await DragDrop.DoDragDropAsync(press, ...)` inside try/finally (no catch)
- Why it matters: any exception from the platform drag start (e.g. OS drag failure, disposed pointer) is rethrown on the dispatcher sync context and takes down the app instead of being reported; the house convention is Try/Attempt wrappers.
- Direction: catch and report (or route through the `Attempt` helper) inside the handler.
- Confidence: low (inferred; not traced what DoDragDropAsync throws in practice).
- **Verification:** REFUTED, severity P3. `Controls/BlockCanvas.Input.cs:191-205` is indeed `async void OnPointerMoved` awaiting `DragDrop.DoDragDropAsync` in try/finally without catch. But an exception from an `async void` on the UI thread is re-posted to the Avalonia sync context and surfaces through `Dispatcher.UIThread.UnhandledException`, which `Services/CrashHandler.cs:81-105` handles: it logs, saves the draft, sets `e.Handled = true` and shows a "you can keep working" message (only closing after a burst of repeated errors). `CrashHandler.Install()` is called at `App.axaml.cs:87`. So the claimed "takes down the app" outcome does not occur; the failure is reported (generically) to the user and logged. **Correction:** not unobserved and not a crash; at most a style point (a local catch would give a specific message instead of the generic crash dialog). If fixed, fix all six sites together.

### A02-03 · PERF · P3 · Each of Facts / PageMap / MarkersStale / Host triggers a full canvas rebuild
- Where: `Controls/BlockCanvas.cs:160-176`, `Controls/BlockCanvas.cs:113,183-185`
- Evidence: `else if (change.Property == FactsProperty || change.Property == PageMapProperty || change.Property == MarkersStaleProperty) Rebuild();` plus `Rebuild()` in the ctor and again on attach
- Why it matters: when a page sets Host, Facts, PageMap and MarkersStale (bindings applied one after another) the entire control tree and all theme bindings are rebuilt 4-6 times; a preview refresh sets PageMap then MarkersStale = two rebuilds.
- Direction: coalesce with a dirty flag and a single dispatcher-posted rebuild; skip the attach rebuild when nothing changed.
- Confidence: medium (did not measure; did not inspect how the view binds them).

### A02-04 · CONSISTENCY · P2 · Press / drag-threshold / async-void drag start is hand-copied in six views
- Where: `Controls/BlockCanvas.Input.cs:17-26,172-226`, `Controls/BoardView.axaml.cs:21-25,122-161`; also `Views/ViewerSeriesTab.axaml.cs:50`, `Views/Designer/OutlinePane.axaml.cs:423`, `Views/Reporting/BlockPalettePane.axaml.cs:56`, `Views/Designer/WalkthroughStepsPanel.axaml.cs:227`
- Evidence: each keeps `_press`/`_pressAt`/`_press...Id` fields, clears them in Pressed/Released/CaptureLost, and in `async void OnPointerMoved` checks `DragThreshold.Exceeded` then `await DragDrop.DoDragDropAsync(press, ...)` (grep `DoDragDropAsync` over src, non-test: these 6 sites)
- Why it matters: the same state machine is maintained six times (only `DragThreshold` is shared); a fix such as catching exceptions from the awaited drag (finding 02) or handling capture loss must be repeated everywhere and has already diverged (BoardView hooks capture-lost with Direct routing, BlockCanvas overrides it).
- Direction: one `DragStarter` helper in Controls (Press(e, payload factory), Moved(e) -> starts drag with try/catch + finally callback) used by all six.
- Confidence: high for the duplication; did not diff the four files outside my slice line by line.

### A02-05 · CONSISTENCY · P3 · ColorPickerButton hard-codes fonts and colours instead of theme tokens
- Where: `Controls/ColorPickerButton.cs:51,53,75-76,108,112-113,135,145,186`
- Evidence: `FontSize = 12`, `Foreground = Brushes.IndianRed`, `Color.Parse("#55FFFFFF")`, `new FontFamily("Consolas, Menlo, ...")`
- Why it matters: BlockCanvas/BoardView in the same folder bind sizes and brushes to design-token resources (`FontSizeCaption`, `BorderColor`, `Token(...)`); this control will not follow theme variants or the token scale (the error red and hover colours are fixed for light and dark).
- Direction: use `Themed`-style resource bindings (a shared helper) for sizes, border/hover/error brushes.
- Confidence: medium (did not check the token names available for error text).

### A02-06 · BUG · P3 · ColorPickerButton basic colour swatches cannot be chosen by keyboard
- Where: `Controls/ColorPickerButton.cs:77-93`
- Evidence: swatches are plain `Border`s that only react to `PointerReleased` (no Focusable, no KeyDown, no automation name)
- Why it matters: a keyboard-only or screen-reader user can open the flyout but only reach the Default button and the text box; the 18 basic colours are unreachable (the typed hex route still works).
- Direction: make swatches `Button`s with a retemplated minimal style (or `Focusable` + Enter/Space handling and `AutomationProperties.Name`).
- Confidence: medium (not run; inferred from code).

### A02-07 · BUG · P3 · BoardView keeps a CollectionChanged subscription on the VM after it leaves the visual tree
- Where: `Controls/BoardView.axaml.cs:58-65`
- Evidence: `_watched.Columns.CollectionChanged += OnColumnsChanged;` only removed when the DataContext changes
- Why it matters: if a board view is removed from the tree but its `BoardViewModel` outlives it (pages cache VMs), the VM's collection holds the view alive and each reload calls `UpdateColumnWidth` on a detached control.
- Direction: hook/unhook in `OnAttachedToVisualTree`/`OnDetachedFromVisualTree` (as `BlockCanvas.Hook` does).
- Confidence: low (did not check whether the pages null the DataContext on navigation).

### A02-08 · DEAD · P3 · DialogKeys comment says a footer without Primary leaves Enter alone; the code swallows it
- Where: `Controls/DialogKeys.cs:87-89` vs `Controls/DialogKeys.cs:93-99`
- Evidence: comment "A footer without a Primary command (a viewer, Sign Test) leaves Enter alone." / code `e.Handled = true;` before looking up the primary button
- Why it matters: the comment and the doc-block promise one behaviour and the code does another: in a viewer dialog an Enter that no inner control handled is consumed (cannot reach a handler outside the dialog). Whoever relies on the comment will debug the wrong thing.
- Direction: either set `Handled` only when a Primary command exists (matching the comment) or reword the comment ("handled either way" is already stated at line 95).
- Confidence: medium (traced the handler; did not test with a viewer dialog).

### A02-09 · BUG · P3 · DialogHeader restores the host's close button when ANY header detaches (no count)
- Where: `Controls/DialogHeader.cs:67-73,97-103`
- Evidence: attach adds `HasDialogHeader` and hides `PART_CloseButton`; detach unconditionally restores it and removes the class
- Why it matters: DialogKeys is written for a dialog opened over another dialog (comment at DialogKeys.cs:84-87). If both headers share one `DialogHost`, closing the inner dialog brings back ShadUI's own X and its Escape hot key under the still-open outer dialog (the second close path the class exists to remove).
- Direction: keep a per-host header count (attached property) and restore only at zero.
- Confidence: low (did not verify whether a nested dialog gets its own `DialogHost` instance).

### A02-10 · BUG · P3 · DateField.CommitPending accepts current-culture dates the picker itself would reject
- Where: `Controls/DateField.cs:183-184`
- Evidence: `ParseTyped(text) ?? (DateTime.TryParse(text, CultureInfo.CurrentCulture, DateTimeStyles.None, out var parsed) ? parsed.Date : null)`
- Why it matters: the field advertises and reads only `yyyy-MM-dd`; on Ctrl+S, text like "03/04/2026" is read in the machine's culture (March 4 vs April 3 flips between en-US and en-GB) while Tab/blur goes through the picker's own parsing, so the same text can give different dates (or an error) depending on how the box is left.
- Direction: drop the culture fallback (or share one parser with the picker) so there is a single accepted format.
- Confidence: low (did not check what CalendarDatePicker does on blur with the field's culture).

### A02-11 · BUG · P2 · Losing pointer capture mid-tool leaves a measurement drag or shape "stuck" to the pointer
- Where: `Controls/DicomImageCanvas.cs:516-520` (reset) vs `Controls/DicomImageCanvas.Tools.cs:15-19,30-55,57-76`
- Evidence: `OnPointerCaptureLost` clears only `_windowDrag = null; _panDrag = null; _rightPress = null;`; `_moving`, `_drawingShape`, `_zoomDrag` are cleared only in `OnToolReleased`
- Why it matters: if capture is lost while a tool drag is active (window deactivated, Alt+Tab, a popup/menu stealing capture, touch cancel), no release reaches `OnToolReleased`. The canvas still has `_moving`/`_drawingShape` set, so later plain mouse moves (no button down) keep dragging the annotation or extending the half-drawn shape, `pane.EndShape/FinishMove` are never called (unfinished shape/undo state), and the next left press starts a second shape on top.
- Direction: in `OnPointerCaptureLost` also cancel the tool state (call a `CancelTool()` that ends/cancels the shape and clears `_moving`, `_drawingShape`, `_zoomDrag`); additionally ignore moves when no button is pressed.
- Confidence: medium (traced the three handlers; did not check what `EndShape`/`FinishMove` do or reproduce).
- **Verification:** PLAUSIBLE, severity P3. `Controls/DicomImageCanvas.cs:516-520` clears only `_windowDrag/_panDrag/_rightPress`; `_moving`, `_drawingShape`, `_zoomDrag` are cleared only in `OnToolReleased` (`DicomImageCanvas.Tools.cs:78-87`), and `OnToolMoved` (`:57-76`) never checks that a button is down, so if capture is lost and no release arrives, later hover moves keep moving the annotation / extending the shape / zooming. In the view model, `BeginShape` (`ViewModels/ViewerPaneViewModel.Annotations.cs:118-138`) overwrites `_drawing` on the next press, so the old shape stays in `Annotations` without `EndShape`: never `TooSmall`-pruned, ROI stats left cleared (`Remeasure whileDrawing` clears ROI measurement, `:270`), and `AnnotationCompleted` never raised, so it is not mirrored/saved (`DicomViewerViewModel.Saved.cs:194`) nor turned into a blackout region (`BlackoutEditorViewModel.cs:104-110`). **Correction:** consequences are milder than stated: no wrong number is recorded (the stuck ROI shows no stats and is not saved; blackout is protected by the preview plus the "No identifying text remains" confirmation). Fix as proposed (cancel tool state on capture lost via `pane.EndShape`/`Remove` and `FinishMove`, and ignore moves with no button pressed). P3.

### A02-12 · BUG · P3 · Middle/right/Pan-tool drags take no pointer capture, so a release outside the pane is lost
- Where: `Controls/DicomImageCanvas.cs:459-475,477-501`
- Evidence: `_windowDrag = point.Position;` / `_panDrag = point.Position;` set in `OnPointerPressed` without `e.Pointer.Capture(this)` (only `OnToolPressed` captures); `OnPointerMoved` does not test which buttons are down
- Why it matters: drag a pan or window/level beyond the pane edge and release there: `OnPointerReleased` is not raised here, `_windowDrag/_panDrag` stay set, and moving back over the pane pans / changes window/level with no button held until the next click. A pending right press also opens the context menu on a later unrelated release.
- Direction: capture the pointer in these branches, and/or guard `OnPointerMoved` with `e.GetCurrentPoint(this).Properties` (clear state when the relevant button is up).
- Confidence: medium (relies on Avalonia not capturing implicitly on press; not run).

### A02-13 · BUG · P3 · Ctrl + horizontal wheel zooms the image out
- Where: `Controls/DicomImageCanvas.cs:414-421`
- Evidence: `pane.SetZoom(pane.Zoom * (e.Delta.Y > 0 ? 1.15 : 1 / 1.15), ...)` with no `e.Delta.Y == 0` guard (the other branches at 409 and 422 have one)
- Why it matters: a touchpad/tilt-wheel event with only `Delta.X` while Ctrl is held takes the `else` arm and zooms out by 15 %, and also re-pans.
- Direction: return early when `e.Delta.Y == 0` before the Ctrl branch.
- Confidence: high (traced).

### A02-14 · BUG · P3 · DicomImageCanvas never detaches from its pane or frees its bitmap
- Where: `Controls/DicomImageCanvas.cs:109-120,66-67`; `Controls/DicomImageCanvas.Tools.cs:21-26`
- Evidence: `pane.PropertyChanged += OnPanePropertyChanged;` and `pane.AnnotationsChanged += ...` are removed only when `Pane` changes; the class has no `OnDetachedFromVisualTree` and `_bitmap` is never disposed except on resize
- Why it matters: when a viewer window or page tab is closed while the pane view model outlives it (the VM raises events into the dead control; the control, its cached `WriteableBitmap` and measure cache stay rooted), memory is retained until the VM dies.
- Direction: unsubscribe in `OnDetachedFromVisualTree` (resubscribe on attach, as `BlockCanvas.Hook` does) and dispose `_bitmap`.
- Confidence: low (did not check whether windows set `Pane`/DataContext to null on close).

### A02-15 · PERF · P3 · Window/level drag and every redraw allocate full buffers and many brushes
- Where: `Controls/DicomImageCanvas.cs:229-246,329-340,373-376`; `Services/Imaging/ImageRenderer.cs:24-28`; `Controls/DicomImageCanvas.Tools.cs:119,131`
- Evidence: `EnsureBitmap` calls `ImageRenderer.ToBgra` (allocates `new byte[n*4]` and a 64 K table) on every Window change, i.e. every mouse move of a window/level drag, on the UI thread inside `Render`; the colour bar creates `new SolidColorBrush(...)` per row per frame; `DrawBlock` builds a `FormattedText` per run per frame; crosses allocate a `new[] {(-1,0),...}`
- Why it matters: a 4 MP frame allocates 16 MB per drag step; with the colour bar enabled hundreds of brushes per redraw; this produces GC churn and stutter on large CR/MR frames.
- Direction: let `ToBgra` write into a reusable buffer (or straight into the locked framebuffer); cache the colour-bar strip (one `LinearGradientBrush` or a small bitmap keyed by LUT/window) and the `FormattedText` per run text.
- Confidence: medium (read ToBgra's first 50 lines only; did not profile).

### A02-16 · DEAD · P3 · DragThreshold's summary describes a single use that is no longer true
- Where: `Controls/DragThreshold.cs:6-8`
- Evidence: "When a press on the series list becomes a drag" while `DragThreshold.Exceeded` is used by BlockCanvas, BoardView, OutlinePane, WalkthroughStepsPanel, BlockPalettePane and the canvas right-click (grep `DragThreshold`)
- Why it matters: the doc suggests it is private to the series list; someone tuning the 4 px for that list changes five other gestures.
- Direction: reword to "when any press becomes a drag".
- Confidence: high.

### A02-17 · BUG · P2 · Capture loss during a NewWall / NewZone drag leaves a zero-size barrier or zone in the shielding model
- Where: `Controls/FloorplanCanvas.Input.cs:60-92` (add on press), `450-466` (remove on release), `468-475` (capture lost)
- Evidence: press does `Model.Walls.Add(wall)` / `Model.Zones.Add(zone)` immediately; only `OnPointerReleased` removes a wall `< 0.05 m` / zone `< 0.05`; `OnPointerCaptureLost` just sets `_drag = DragMode.None; _dragWall = null; ...`
- Why it matters: if capture is lost before release (window deactivated, Alt+Tab, popup opening) the half-created stub stays in the design: a barrier of length ~0 (named "Barrier n") that appears in the barrier list and shielding calculation/report, or an empty zone, with no hint to the user.
- Direction: move the "discard a click-without-drag" test into `EndDrag` (called from both release and capture-lost) or add the wall/zone to the model only once the pointer has moved past a threshold.
- Confidence: medium (traced the handlers; did not check how a zero-length barrier is treated downstream).
- **Verification:** PLAUSIBLE, severity P3. `Controls/FloorplanCanvas.Input.cs` press adds the wall/zone immediately (`Model.Walls.Add(wall)` ~:75, `Model.Zones.Add(zone)` ~:85); only `OnPointerReleased` (~:450-466) removes a wall with `Length < 0.05` or a zone with width/height `< 0.05`, and `OnPointerCaptureLost` (~:468-475) just resets `_drag`, `_dragWall`, `_dragZone`, `_dragItem` with no discard. Downstream, `ShieldingDesignEditorViewModel.FloorplanSync.cs:62-94` creates a barrier row for every `Floorplan.Walls` entry with no length filter and calls `Recalculate()`, so a stub wall does become a "Barrier n"/"Door n" row in the calculation (and the report reads the same rows); a stub zone becomes an "Area n" choice. **Correction:** the claim is accurate on mechanics; impact is an extra spurious barrier/area row, not a wrong result on real barriers, so P3. Fix as proposed (discard test in a shared end path called from capture-lost too).

### A02-18 · CONSISTENCY · P3 · Grid snapping logic is written three times; Snap re-implements SnapGrid
- Where: `Controls/FloorplanCanvas.cs:529-531,537-539,544-546`
- Evidence: `var g = Model is { GridSize: > 0 } gm ? gm.GridSize : 0.25;` in `Snap`, `SnapGrid` and `SnapDelta`; the tail of `Snap` equals `SnapGrid(world)`
- Why it matters: a change to the grid fallback (0.25) or the snapping rule must be made in three places; the default already appears as a magic number three times.
- Direction: `private double Grid => Model is { GridSize: > 0 } m ? m.GridSize : 0.25;` and let `Snap` end with `return SnapGrid(world);`.
- Confidence: high.

### A02-19 · PERF · P3 · Every pointer move re-runs hit tests, snaps and string formatting with fresh allocations
- Where: `Controls/FloorplanCanvas.Input.cs:301-311,446-447`; `Controls/FloorplanCanvas.cs:427-470,491-532`
- Evidence: each move calls `Snap` (allocates `new[] { w.Start, w.End }` per wall and `ZoneCorners` per zone), `UpdateCursor` -> `HitTest` (`Walls.Reverse().OrderBy(...)`, `Sources.Reverse()`) and a `new Cursor(...)`, `string.Format` for `CursorText` (a one-way-to-source property, so it also pushes a binding update per move), and `Render` creates a new `Pen` per frame
- Why it matters: cost is O(walls+zones+items) with several allocations per mouse event even when nothing is being dragged or drawn; the hover snap is only needed for drawing tools; large floorplans with many walls will stutter. `new Cursor(StandardCursorType...)` also creates a native cursor object each time (not disposed).
- Direction: compute hover/snap only when a drawing tool is active; hit-test only when the cursor target could change (e.g. throttle or cache the hit result); cache the `Cursor` instances (static readonly) and the pens; avoid LINQ `Reverse().OrderBy` by a reverse for-loop.
- Confidence: medium (did not profile; native cursor caching depends on the platform back end).

### A02-20 · BUG · P3 · New source / zone names use Count+1 and can duplicate after a deletion
- Where: `Controls/FloorplanCanvas.Input.cs:84,110`
- Evidence: `Name = $"Area {Model.Zones.Count + 1}"`, `Label = ... + (Model.Sources.Count > 0 ? $" {Model.Sources.Count + 1}" : "")`
- Why it matters: with "Area 1, Area 2, Area 3", delete Area 2 and add one: the new zone is again "Area 3" (two zones with the same name; same for sources, and `WallKinds.DefaultName` uses the same count-based scheme for barriers). Duplicate names in the barrier/zone lists and the shielding report make items hard to tell apart.
- Direction: one `NextName(prefix, existingNames)` helper that picks the first unused number, used for walls, zones and sources.
- Confidence: medium (traced name creation; did not check whether names are required to be unique).

### A02-21 · BUG · P3 · Escape is always consumed by the canvas, even when the Select tool is already active
- Where: `Controls/FloorplanCanvas.Input.cs:513-517`
- Evidence: `if (e.Key == Key.Escape) { Tool = FloorplanTool.Select; e.Handled = true; }`
- Why it matters: the canvas takes focus on every press (line 26), so inside a dialog with a floorplan editor Esc is swallowed by the canvas and never reaches the dialog's Cancel key binding (`DialogKeys`), unless the user first clicks something else. Only the first Esc should be consumed when something is being cancelled.
- Direction: handle Esc only when `Tool != Select` or a drag/set-scale measurement is in progress; otherwise leave it unhandled.
- Confidence: low (did not verify the editor is hosted in a DialogKeys dialog, or the order in which Avalonia evaluates key bindings versus the bubbling handler).

### A02-22 · DEAD · P3 · No-op `_ = model;` and redundant WallLabel computation in BeginSelectDrag
- Where: `Controls/FloorplanCanvas.Input.cs:181,290,205-209,249-253`
- Evidence: `var model = Model!;` ... `_ = model;` as the last statement; `FloorplanRenderer.WallLabel(lw, labelView)` is evaluated twice for the selected wall and twice per wall in the label loop (`LabelContains(WallLabel(w,...))` then `WallLabel(w,...).Center`)
- Why it matters: leftover discard hides that `model` is used earlier (line 247); repeated label layout per wall on every press is needless work.
- Direction: delete the discard; compute each label once into a local.
- Confidence: high.

### A02-23 · BUG · P3 · FloorplanItemRenderer.ImageCache keeps failed loads forever and is never refreshed or evicted
- Where: `Controls/FloorplanItemRenderer.cs:22-31`
- Evidence: `bmp = ImageService.TryLoad(path); ImageCache[path] = bmp;` (null stored too); plain static `Dictionary`
- Why it matters: an image that was missing once (asset folder not yet synced, file on a share) shows "Image not found" until the app restarts even after the file appears; a replaced file at the same path keeps showing the old bitmap; every bitmap loaded stays in memory for the process lifetime; and the dictionary is unsynchronised while the renderer is also used for PNG/report export (not verified which thread runs the export).
- Direction: do not cache null (or cache with a timestamp), key by path + file write time or provide `Invalidate(path)` when an asset is replaced, and use a lock or `ConcurrentDictionary`.
- Confidence: medium (read `LoadImage` and `ImageService.TryLoad` start; did not check whether asset paths are unique per upload or what thread exports run on).

### A02-24 · CONSISTENCY · P3 · Chair and UptakeChair symbols are the same drawing pasted twice inside a 280-line switch
- Where: `Controls/FloorplanItemRenderer.cs:300-307` and `394-402` (switch spans `139-416`)
- Evidence: both cases draw the same four rectangles (`new Rect(x0 + w * 0.12, y0 + h * 0.22, w * 0.76, h * 0.78)`, `new Rect(x0, y0, w, h * 0.2)`, two arm rects)
- Why it matters: a tweak to the chair art must be made twice; the whole symbol catalogue lives in one switch that every new symbol must edit (other cases such as DoseCalibrator/ShieldedWaste already share a body).
- Direction: `case UptakeChair: case Chair:` sharing one body; optionally split `DrawSymbol` into per-symbol static methods registered in a dictionary keyed by kind.
- Confidence: high (compared the two blocks line by line).

### A02-25 · PERF · P3 · Marker renderer looks up theme resources and builds FormattedText for every marker on every frame
- Where: `Controls/FloorplanMarkers.cs:45-72,83-98,114`
- Evidence: `BrushFor`/`ForegroundFor` call `Application.Current.TryGetResource(...)` per marker; `new FormattedText(...)` per marker; `FailBrush` looked up again for each void label
- Why it matters: a verification plan with a few hundred points does hundreds of resource lookups and text layouts on every pan/zoom/hover redraw (the canvas invalidates on every pointer move).
- Direction: resolve the five brushes once per `Render` call (or hold them in `FloorplanPalette`, which is already cached per theme) and cache formatted labels per marker label.
- Confidence: medium (did not profile; relies on lookup cost in Avalonia resource dictionaries).

### A02-26 · PERF · P2 · Every redraw recomputes all barrier outlines (O(walls^2)) and rebuilds pens/dash styles; redraws happen on every pointer move
- Where: `Controls/FloorplanRenderer.cs:114,347-362,382-392,426-442,453-495`; invalidation from `Controls/FloorplanCanvas.Input.cs:446-447`
- Evidence: `model.Walls.ToDictionary(w => w, w => WallOutline(w, model.Walls, view))`; `WallOutline` does `all.Where(...).ToList()` and `EndCorners` scans `others` again (twice per wall, plus the T-junction loop); `DrawJunctionFills` is O(ends^2); pens, `DashStyle` arrays and brushes are created per zone/wall/label/source inside the loops
- Why it matters: with n barriers each frame costs O(n^2) geometry plus many allocations, and `OnPointerMoved` calls `InvalidateVisual()` for every mouse move (even a pure hover), so a plan with 100+ barriers redraws sluggishly and churns the GC; panning/zooming recomputes geometry that only changes when the model or zoom changes.
- Direction: cache outlines per (model revision, scale/offset) and invalidate from `FloorplanChangeTracker`; recompute only when the view or a wall changed; hoist pens/dash styles to static or per-render locals; don't invalidate on hover unless the crosshair/hover state changed.
- Confidence: medium (read the loops; did not profile or count typical wall counts).

### A02-27 · SPAGHETTI · P3 · FloorplanRenderer.Render is a ~170-line method doing seven layers inline
- Where: `Controls/FloorplanRenderer.cs:49-217`
- Evidence: one method draws underlay, grid, zones (with label text assembly), distance lines (source selection logic), wall outlines/halos/windows, labels with leaders, items, zone handles and sources, with 8 nested local concepts (`isSel` is declared in three different scopes)
- Why it matters: any change to one layer (e.g. the selection look) requires reading all of it, and the layers cannot be reused (the PNG export and canvas both go through the full method, no way to draw only the barriers).
- Direction: split into `DrawZones`, `DrawDistanceLines`, `DrawBarriers`, `DrawBarrierLabels`, `DrawSources`, each taking `(ctx, model, view, pal, selected, readOnly)`.
- Confidence: high.

### A02-28 · CONSISTENCY · P3 · Barrier type "Primary" is a string literal compared in many places
- Where: `Controls/FloorplanRenderer.cs:120,307,492` (also `Services/ShieldingReportService.cs:140,400`, `Models/ShieldingDesign.cs:178`, `ViewModels/BarrierRowViewModel.cs:220`, `Services/DemoDataService.Shielding.cs:90-197`, `ViewModels/ShieldingDesignEditorViewModel.FloorplanSync.cs:77`; grep `"Primary"`)
- Evidence: `var primary = w.BarrierType == "Primary";` repeated, while `Data/ShieldingOptions.cs:42` holds `BarrierTypes = { "Primary", "Secondary" }`
- Why it matters: a rename/typo (e.g. case) silently makes a primary barrier draw and calculate as secondary in one place and not another (note a case-sensitive `==`, whereas `WallKinds.Normalize` uses case-insensitive matching for kinds).
- Direction: `FloorplanWall.IsPrimary` (or constants in `ShieldingOptions`) used by all of these.
- Confidence: high for the duplication; did not check whether stored values can differ in case.

### A02-29 · BUG · P3 · FormulaEditor accepts a completion on any Tapped inside the list, including the scrollbar or empty area
- Where: `Controls/FormulaEditor.cs:152,470-474`
- Evidence: `_completionList.Tapped += OnCompletionTapped;` -> `AcceptCompletion(); _input?.Focus();` with no check of what was tapped
- Why it matters: the list is capped at 260 px (axaml `MaxHeight="260"`), so long lists show a scroll bar; a tap that lands on the scroll bar or blank padding raises `Tapped` on the ListBox and inserts whatever entry is currently selected (index 0 by default) into the formula.
- Direction: accept only when `e.Source` is inside a `ListBoxItem` (`(e.Source as Visual)?.FindAncestorOfType<ListBoxItem>()`).
- Confidence: low (inferred from Avalonia's Tapped routing; not run).

### A02-30 · PERF · P3 · Each keystroke rebuilds the whole highlight three times and re-tokenises twice
- Where: `Controls/FormulaEditor.cs:188-198,218-232,263-272,276-301`
- Evidence: a typed character triggers `RebuildHighlight()` from `OnTextChanged`, again from the `CaretIndex` change in `OnInputPropertyChanged`, and a third time from `ValidateNow` 150 ms later (which also re-tokenises via `HighlightWithErrors` after `ErrorsOf` already parsed)
- Why it matters: each rebuild constructs an `InlineCollection` of per-segment `Run`s for the entire text (O(n) with `Substring` per segment); for long suite formulas typing feels heavier than needed and `ShowTip` additionally calls `FormulaEditorModel.FixFor` twice on every pointer move over an error (`:543,547`).
- Direction: coalesce into one rebuild per UI turn (dirty flag + `Dispatcher.Post`), compute `FixFor` once into a local in `ShowTip`.
- Confidence: medium (traced the call chain; did not measure).

### A02-31 · CONSISTENCY · P3 · Monospace font stack is hard-coded in four places with two different lists
- Where: `Controls/FormulaEditor.axaml:45,104`; `Controls/ColorPickerButton.cs:186`
- Evidence: `"Cascadia Mono, Consolas, Menlo, monospace"` vs `"Consolas, Menlo, DejaVu Sans Mono, monospace"`
- Why it matters: the monospace look differs between controls and Linux/macOS fall back to different faces; changing the app's code font needs several edits.
- Direction: one `FontFamilyMono` theme resource referenced via `DynamicResource`/`FindResource`.
- Confidence: medium (grepped only the Controls folder files in this slice).

### A02-32 · BUG · P2 · ListShortcuts steals Enter / Delete / F2 from buttons and combo boxes inside the panel
- Where: `Controls/ListShortcuts.cs:79,108-121` (key path) vs `132-141` (double-tap path)
- Evidence: the tunnel handler is on the owner and only skips sources "inside a TextBox" (`!IsInside<TextBox>(source, owner)`); `IsOnRow` (used for double-click) additionally excludes `Button` and `ToggleButton`, the key path does not
- Why it matters: when the owner panel also holds a toolbar (Add / Reload buttons, a filter ComboBox, a CheckBox), pressing Enter on the focused button runs the list's Open command instead (the tunnel handler marks the key handled before the button sees it) and Delete on a focused control runs the Delete command; a keyboard user cannot activate toolbar buttons with Enter while an Open command is set, and a stray Delete can remove the selected row.
- Direction: apply the same exclusion as `IsOnRow` (Button, ToggleButton, ComboBox, TextBox, CheckBox ...) to the Enter/Delete/F2 branch, or restrict those keys to sources inside a row/list.
- Confidence: medium (traced the handler and Avalonia's tunnel-before-target order; did not test a page that combines a toolbar and an Open command in one owner).
- **Verification:** CONFIRMED, severity P3. `Controls/ListShortcuts.cs:79` registers a Tunnel KeyDown handler on the owner; `:111-119` maps F2/Delete/Enter whenever the source is not inside a `TextBox`, with no `Button`/`ToggleButton`/`ComboBox` exclusion (unlike `IsOnRow`, `:132-141`, used only for double-tap); `:86` sets `Handled` when the command ran, so the focused button's own Enter handling is skipped. Real owners combine both: e.g. `Views/DosimetryView.axaml:25-31` puts OpenCommand=EditCommand and DeleteCommand on the panel Border that also holds the site ComboBox, "Add Report", Delete and Reload buttons; `Views/TestEquipmentView.axaml:20-26` likewise (CheckBox, Add Instrument, Reload). `ListShortcutsTests.cs` has no case for Enter/Delete on a focused button, so nothing pins it as intended. **Correction:** the "stray Delete can remove the selected row" consequence is overstated: the delete commands checked all confirm first (`DosimetryViewModel.cs:231`, `ShieldingViewModel.cs:561`, `UnitReportsViewModel.cs:143`, `UnitServiceLogViewModel.cs:140`, `UnitComponentsViewModel.cs:192`). Space still activates the buttons. Impact is a wrong keyboard action, P3. Fix as proposed (exclude Button/ToggleButton/ComboBox/CheckBox for Enter/Delete/F2, or restrict to sources inside a row/list), with a test.

### A02-33 · BUG · P3 · FormulaEditor and MathBlock do not repaint when a colour-only theme is applied (Dark to Nord Dark)
- Where: `Controls/FormulaEditor.cs:97,343-344`; `Controls/MathBlock.cs:49,135-151`
- Evidence: both redraw only on `ActualThemeVariantChanged` and read `Formula*Color` imperatively with `TryFindResource`; `ThemeService.Changed` says it is "raised ... even when the variant stays the same (Dark to Nord Dark)" and `FloorplanCanvas`/`ColourBar`/`QcMarks` subscribe to it for exactly this reason
- Why it matters: after switching between two themes of the same variant the formula text keeps the previous theme's token colours (stale `Run` brushes until the next keystroke/caret move) and typeset maths keeps old colours until something else invalidates it.
- Direction: subscribe to `ThemeService.Changed` while attached (as `FloorplanCanvas` does; use the weak subscription helper `WeakThemeSubscription` if attachment lifetime is a concern) and call `RebuildHighlight()` / `InvalidateVisual()`.
- Confidence: medium (read `ThemeService.Apply`; did not run a theme switch).

### A02-34 · BUG · P3 · GantrySchematic tick loop never ends for a huge ScanPlaneZ
- Where: `Controls/GantrySchematic.cs:251-257`
- Evidence: `for (var t = first; t <= z + HalfWindowMm; t += TickMm)` with `z` any finite double
- Why it matters: for |z| around 4e17 or more `t + 20 == t` in double arithmetic, so the loop never terminates and the UI thread hangs inside `Render`. Only reachable if the set-up accepts an absurd z value (not verified), but a typo such as 1e20 in a number field is enough.
- Direction: loop by index (`for (var i = 0; i <= 2 * HalfWindowMm / TickMm; i++)` with `t = first + i * TickMm`) or clamp `z` to a sane range before drawing.
- Confidence: medium on the arithmetic; low on reachability (did not check the set-up field's validation).

### A02-35 · DEAD · P3 · GantrySchematic sets an automation name that its own peer overrides
- Where: `Controls/GantrySchematic.cs:142-148,272-278`
- Evidence: `AutomationProperties.SetName(this, Description)` in `OnPropertyChanged`, while `GantrySchematicAutomationPeer.GetNameCore()` returns `Description` without calling the base
- Why it matters: the attached property is never read by the peer, so the code does nothing (and it only runs on two of the properties that make up `Description`, so it would be stale if it were used).
- Direction: remove the `OnPropertyChanged` override (or let the peer read `AutomationProperties.GetName`).
- Confidence: medium (assumes a `GetNameCore` override that does not call the base ignores the attached property, which is how `ControlAutomationPeer` is documented to work).

#### Files with no findings
- `Controls/BlockDrag.cs`
- `Controls/BoardCardDrag.cs`
- `Controls/BoardView.axaml`
- `Controls/BlockCanvas.Sheets.cs` (only the int edge constants `Border_Bottom`/`Border_Top` are awkward; not worth a finding)
- `Controls/ColourBar.cs`
- `Controls/DeferredContentControl.cs`
- `Controls/DialogFooter.cs`
- `Controls/DicomImageCanvas.Menu.cs`
- `Controls/DispatcherDraftTimer.cs`
- `Controls/FloorplanPalette.cs`
- `Controls/FormulaEditor.axaml` (font stack duplication is in finding 31)
- `Controls/GroupHeaderCell.cs`
- `Controls/LoadErrorBanner.axaml`
- `Controls/LoadErrorBanner.axaml.cs`

#### Not covered
None. All 34 files in the bundle were read in full.

## A03: `Controls`, `Views`, `Views/Boards`, `Views/Reporting`, `Views/Shared`

All 64 files of the slice were read in full. Nothing here is a P1; the slice is mostly presentation code and is largely clean. Greps were run over `/home/claude/oly/src` (`--include=*.cs --include=*.axaml`) where a claim depends on usage.

### A03-01 · BUG · P3 · SitePicker keeps a stale SelectedState when the state list no longer contains it
- Where: `Views/Shared/SitePicker.axaml.cs:179-181` (States change -> `RebuildStates`), `:231-244` (`SyncStateBox`); VM side `ViewModels/EquipmentManagerViewModel.SiteCards.cs:80`
- Evidence: `SyncStateBox` selects index 0 ("All states") when `items.IndexOf(SelectedState) < 0` but never clears `SelectedState`; the VM replaces `SiteStates` (`if (!states.SequenceEqual(SiteStates)) SiteStates = states;`) without resetting `SelectedSiteState`.
- Why it matters: filter to state "AK", reload after the last AK site was removed or reassigned: the drop-down shows "All states" while the page still filters by AK, so the picker shows "No sites match the filter" (or a partial list) under a drop-down that claims no state filter. `Clear Filter` recovers it, but the display contradicts the data.
- Direction: when `RebuildStates` finds the selected state missing, set `SelectedState = null` (two-way) or have the VM clear `SelectedSiteState` whenever it drops that state from `SiteStates`.
- Confidence: medium (traced the picker and the Equipment Manager VM; did not run a reload scenario or check the Shielding / Client Report Viewer VMs).

### A03-02 · PERF · P3 · SitePicker rebuilds every card on each filter keystroke, twice
- Where: `Views/Shared/SitePicker.axaml.cs:173-177` (FilterText/Add/Reload/ShowEmptyStates -> `Refresh`), `:190`, `:193-211`
- Evidence: `CardsHost.ItemsSource = null; CardsHost.ItemsSource = _items.ToList();` inside `Refresh`, which runs for `FilterTextProperty` changes and again from `OnCardsChanged` when the page replaces the (already filtered) cards.
- Why it matters: typing in the filter box recreates all card visuals (each with a photo `Image`) once when the text changes and once when the page's `ReplaceAll` raises CollectionChanged. The `_items` field is also only scratch space (cleared, filled, then copied with `ToList()`).
- Direction: `Refresh` should only re-assign `ItemsSource` for Cards/AddCommand/AddText changes; for FilterText, ReloadCommand and ShowEmptyStates only recompute the flags. Drop `_items` and use a local list.
- Confidence: medium (did not measure; the number of sites per practice is not known).

### A03-03 · BUG · P3 · async void drag and drop handlers can crash the app on a failed drag/import
- Where: `Views/Reporting/BlockPalettePane.axaml.cs:50-57`, `Views/ViewerSeriesTab.axaml.cs:45-51`, `Views/ViewerFileDrop.cs:19`
- Evidence: `private async void OnPointerMoved(...) { ... await DragDrop.DoDragDropAsync(press, ...); }`; `target.AddHandler(DragDrop.DropEvent, async (_, e) => await OnDrop(viewModel(), e));`
- Why it matters: an exception from `DoDragDropAsync` (platform drag failure) or from `vm.ImportDroppedAsync` is raised on the UI sync context with no handler (async void / async lambda), which terminates the app. (`ViewerHeaderTab.OnCopySummaryClick` does wrap its await in try/catch; these three do not.) `ImportDroppedAsync` materialises the path list with `ToList()` before its first await, so the lazy `TryGetLocalPath` enumeration is safe.
- Direction: wrap the awaited call in try/catch that logs via `LogService.Warn` (or route through the app's `TryAsync`/`AttemptAsync` helper on the view model).
- Confidence: low-medium (did not check whether `ImportPathsAsync` already catches everything, and drag failures are rare).

### A03-04 · CONSISTENCY · P3 · The "remember press, start drag after threshold" gesture is copy-pasted
- Where: `Views/Reporting/BlockPalettePane.axaml.cs:18-65` and `Views/ViewerSeriesTab.axaml.cs:16-59` (also `Controls/BoardCardDrag.cs` family, not read)
- Evidence: both have `_press`/`_pressAt`/`_press*Item` fields, a tunnelled pressed handler that stores the event, a moved handler testing `DragThreshold.Exceeded`, an ended handler, a `Clear` method, and the same four `AddHandler` registrations.
- Why it matters: two copies of a subtle input state machine (tunnel vs bubble, `handledEventsToo`, capture-lost) that must be kept identical; a fix in one is easy to miss in the other.
- Direction: one helper, e.g. `PressDrag.Attach<T>(Control host, Func<object?, T?> itemOf, Func<T, DataTransfer> create, Func<bool> canDrag)` next to `DragThreshold`, used by both (and by the board cards if they share the pattern).
- Confidence: high that they are duplicates; did not diff against the board-card code.

### A03-05 · CONSISTENCY · P3 · Ctrl+wheel zoom and middle-drag wiring duplicated between the report preview and the document viewer
- Where: `Views/Reporting/ReportPreviewPane.axaml.cs:19-39` and `Views/DocumentViewerView.axaml.cs:45-47,113-117`
- Evidence: both define an identical `internal bool ZoomByWheel(double wheelDelta, KeyModifiers modifiers)` (Control/Meta test, `wheelDelta > 0 ? ZoomInCommand : ZoomOutCommand).Execute(null)`) plus a tunnelled `PointerWheelChangedEvent` handler and a `MiddleDragPan.Attach(scroll)` call.
- Why it matters: two copies of the same behaviour; `Execute(null)` also skips `CanExecute` in both.
- Direction: add `ScrollZoom.Attach(ScrollViewer scroll, Func<DocumentViewerViewModel?> viewer)` beside `MiddleDragPan` (or fold both into one `PannableZoomScroll.Attach`), call it from both views.
- Confidence: high (grep `ZoomByWheel` in `Views/*.cs` shows the two definitions).

### A03-06 · CONSISTENCY · P3 · Status badge markup hand-copied in several views while `StatusBadgeCell` builds the same thing in code
- Where: `Views/Shared/SitePicker.axaml:90-107` (3 badges), `Views/UnitPerformancePanel.axaml:22-39`, `Views/Reporting/TemplateListPane.axaml:80-91` (3 badges), `Views/ViewerHeaderTab.axaml:51-54`, `Views/ViewerRibbonTabs.axaml:280-285`; code version `Controls/StatusBadgeCell.cs:23-48`
- Evidence: each repeats `<Border Classes="StatusBadge Pass|Warning|Fail|Neutral|Accent" IsVisible=...><StackPanel Orientation="Horizontal" Spacing=...><LucideIcon Kind=.../><TextBlock .../></StackPanel></Border>`; the icon per state (CircleCheck, CircleX, TriangleAlert, Clock) is decided separately in XAML and in `StatusBadgeCell.IconFor`.
- Why it matters: the state-to-icon mapping lives in many places; a new state or icon change needs edits in each view, and the three-copies-per-template pattern needs one `IsVisible` flag per state in the VM.
- Direction: a small `StatusBadge` control (`State`, `Text`, optional `ToolTip`) using `StatusBadgeCell.Normalize/IconFor`; `StatusBadgeCell.Create` becomes a thin wrapper.
- Confidence: high.

### A03-07 · CONSISTENCY · P3 · Two different ways to hand focus back to the viewer pane
- Where: `Controls/SeriesPicker.axaml.cs:58` vs `Views/ViewerRibbonTabs.axaml.cs:28,45,55`
- Evidence: SeriesPicker does `this.FindAncestorOfType<DicomViewerView>()?.FocusActivePane();` while the ribbon raises `PaneFocusRequested` for tool and preset picks.
- Why it matters: the picker (in the `Controls` namespace) reaches up into a specific view type, and sits inside `ViewerRibbonTabs`, which is also hosted in the Simulation Ribbon workspace; where no `DicomViewerView` ancestor exists the focus step silently does nothing.
- Direction: have SeriesPicker raise its own `PaneFocusRequested` (or have `ViewerRibbonTabs` subscribe to the picker) so the host decides; drop the `Views` using from the control.
- Confidence: medium (did not check where the Simulation ribbon host places the picker; `IsHosted` hides the Series group there).

### A03-08 · CONSISTENCY · P3 · Built-in and custom window/level preset rows are near-duplicate templates
- Where: `Views/ViewerRibbonTabs.axaml:56-71` and `:73-93`
- Evidence: both `DataTemplate x:DataType="vm:PresetChoice"` have a ghost `PresetRow` button with Check icon, name (`Preset.Name`) and value (`Preset.ValueText`), `Click="OnPresetChosen"`; the built-in one adds a key column, the custom one a delete button.
- Why it matters: row layout changes need to be made twice.
- Direction: one row template with `IsVisible` on the key text and the delete button (or a shared `ControlTemplate`).
- Confidence: high.

### A03-09 · PERF · P3 · MathRenderer recomputes metrics (and creates FormattedText) on every paint; only `Box` is cached
- Where: `Controls/MathRenderer.cs:330-353` (`BracketMetrics`), `:364-386` (`BigOperatorMetrics`), `:272-294` (`ScriptsMetrics`), `:308-326` (`RadicalMetrics`); callers `PaintBracket:528`, `PaintBigOperator:628`, `PaintScripts:496`, `PaintRadical:505`, `Paint` row loop `:446` (`Layout(item,size)` dictionary + lock per item)
- Evidence: `BracketMetrics` calls `TextMetrics("(", ...)` plus open/close `TextMetrics`, each building a `FormattedText`; `PaintBracket` and `Compute` both call it. Only `Compute`'s `Box` goes in `SizeCache`.
- Why it matters: `MathBlock.Render` redraws on every invalidation (scroll, theme, resize); each bracket or big operator costs 1-3 text layouts beyond the unavoidable draw text, per frame.
- Direction: cache the whole layout record per node and size (store `object` in `SizeCache`, or cache the "(" glyph box per size in a static dictionary).
- Confidence: medium (not profiled).

### A03-10 · PERF · P3 · QC canvases rebuild their palette per instance and allocate pens/texts per cell each render
- Where: `Controls/QcMarks.cs:51-70,87,97-102` (`FromTheme` ~24 `TryFindResource` per instance and per theme change), `:129` (`Ink` allocates a `Pen` per call), `Controls/QcDayStrip.cs:72,136-137,148,168,191` (`cells.ToList()` on every focus and key press; `DayCount` LINQ `Max` on every measure; a `Text(...)` per caption per render), `Controls/QcDayHeader.cs:43-48` (`LineHeight` formats "Mo" up to four times per measure)
- Evidence: `cells.ToList().FindLastIndex(c => c.Mark != QcMark.Future)` in `OnKeyDown`; each `QcDayStrip`/`QcDayHeader`/`QcMarkIcon` calls `QcPalette.FromTheme(this)` itself.
- Why it matters: the QC grid has one strip per check (the doc comment says "hundreds of cells"); a theme switch runs ~24 lookups per strip and every repaint allocates many `Pen`/`FormattedText` objects.
- Direction: one static palette cached per theme variant (invalidated from `ThemeService.Changed`), cache pens in the palette, and use an index loop instead of `ToList()` (or expose `LastNonFutureIndex` from `QcDayGrid`).
- Confidence: medium (not profiled).

### A03-11 · PERF · P3 · Archive list is not virtualised and its 500-row cap is invisible
- Where: `Views/Boards/BoardsView.axaml:159-196`; cap in `Models/CalendarTaskRepository.Boards.cs:145` (`limit = 500`, called from `ViewModels/Boards/BoardsViewModel.cs:549` without a limit)
- Evidence: `<ScrollViewer ...><ItemsControl x:Name="ArchiveList" ItemsSource="{Binding ArchivedTasks}" ...>` (default `StackPanel` panel, so all rows are realised); the empty-state text is the only archive hint.
- Why it matters: up to 500 card rows (each with a multi-binding date format and three buttons) are created on every archive search keystroke, and a user with more archived tasks sees only the newest 500 with no indication that older ones exist.
- Direction: use a virtualising `ListBox`/`ItemsRepeater` for the archive, and show "Showing the latest 500" (or page/"Load more") when the cap is hit.
- Confidence: medium (did not measure; relies on the repository default limit).

### A03-12 · BUG · P3 · Double-clicking anywhere in the sessions grid opens the selected test
- Where: `Views/UnitTestingPanel.axaml:125-126`, `Views/UnitTestingPanel.axaml.cs:15-19`
- Evidence: `<TreeDataGrid ... DoubleTapped="OnSessionDoubleTapped" />`; the handler opens the test whenever `HasSelectedSession` is true.
- Why it matters: a quick double-click on a column header (sort/resize) or on the empty area below the rows opens the previously selected test instead of acting on the header.
- Direction: only open when `e.Source` is inside a `TreeDataGridRow` (or a data cell), e.g. `(e.Source as Visual)?.FindAncestorOfType<TreeDataGridRow>() is not null`.
- Confidence: low-medium (inferred from how `Tapped`/`DoubleTapped` bubble; not run).

### A03-13 · DEAD · P3 · ReadoutStepper `LargeChange` is never set, and the tooltips hard-code "x10"
- Where: `Controls/ReadoutStepper.axaml.cs:36-37,85-88,198-199`
- Evidence: `ToolTip.SetTip(DecreaseButton, $"Decrease {label} (Down arrow; Page Down ×10)");` while `EffectiveLargeChange` honours an explicit `LargeChange`. `grep -rn "LargeChange" Views/Simulation/Panels/InstrumentConsole.axaml` finds no use (all `ReadoutStepper` uses rely on the default).
- Why it matters: if anyone sets `LargeChange`, the tooltip lies; until then the property and the NaN logic are unused configurability.
- Direction: build the tooltip from `EffectiveLargeChange / SmallChange`, or remove `LargeChange`.
- Confidence: medium (grepped `.axaml` under `Views/`; the tests may set it).

### A03-14 · BUG · P3 · A read-only ReadoutStepper swallows arrow/Page/Home/End keys
- Where: `Controls/ReadoutStepper.axaml.cs:151-170`
- Evidence: the switch calls `StepBy(...)` / `GoTo(...)` (which return without doing anything when `!CanStep`) and then unconditionally sets `e.Handled = true`.
- Why it matters: in a locked set-up (not a Draft) a focused stepper still eats Up/Down/PageUp/PageDown/Home/End, so keyboard scrolling of the console stalls on that control. The comment says this is deliberate ("A key the stepper owns stops here"), so this may be accepted behaviour.
- Direction: only mark the key handled when `CanStep` (still handle Enter/Space when a flyout opens).
- Confidence: low (intent unclear; not run).

### A03-15 · DEAD · P3 · MathRenderer.PaintStretched has bracket cases the typesetter never produces
- Where: `Controls/MathRenderer.cs:570-572` (`"‖"` drawn identically to `"|"`), `:586-589` (`"{"`, `"}"`)
- Evidence: `FormulaTypesetter` creates `MathBracket` only with `(`, `)`, `[`, `]`, `|`, `⌊ ⌋`, `⌈ ⌉` (`Models/Testing/Suites/Formulas/FormulaTypesetter.cs:171,172,222,295,341,343,345`); no `‖`, `{` or `}`. The `Brace` helper itself is still used by `PaintCases`.
- Why it matters: a stretched `‖` would render as a single bar (indistinguishable from `|`) if it were ever produced.
- Direction: drop the `‖`/`{`/`}` cases (the default glyph branch covers them) or draw `‖` as two bars.
- Confidence: medium (grepped `Models/` and `FormulaTypesetter.cs` only, not user-supplied `MathBracket`s from other builders).

### A03-16 · CONSISTENCY · P3 · Literal sizes and fonts where the rest of the UI uses theme tokens
- Where: `Controls/StatusBadgeCell.cs:34` (`Spacing = 4`), `Views/UserEditorView.axaml:61` (`MaxHeight="200"`), `:70` (`Margin="0,4,12,4"`), `Views/WalkthroughEntryView.axaml:55` (`MaxHeight="480"`), `:110` (`Margin="0,4,0,0"`), `Views/ViewerHeaderTab.axaml:94` (`Width="24"`), `:106` (monospace font family literal, also in `Styles/Controls.axaml:1395`, `Controls/FormulaEditor.axaml:45,104`, `Views/DocumentViewerView.axaml:104`)
- Evidence: neighbouring lines use `{DynamicResource SpaceXs}`, `ListHeightMd`, `StackGapSm`, etc.
- Why it matters: these ignore the central token set the design-token doc maintains, so a density/typography change misses them; the monospace stack is repeated five times.
- Direction: add `MonoFontFamily` and list-height tokens and reference them; use `SpaceXs`-style resources in `StatusBadgeCell`.
- Confidence: high that they are literals; severity is cosmetic.

### A03-17 · CONSISTENCY · P3 · Working-area clamp duplicated in ViewerSidePanelWindow
- Where: `Views/ViewerSidePanelWindow.axaml.cs:47-57` (`MinimumSize`) and `:76-86` (`Show`)
- Evidence: both do `Math.Min(width, area.Width / scaling)` and `Math.Min(height, area.Height / scaling - 48)` with the magic `48` title-bar allowance.
- Why it matters: two copies of one rule with an unnamed constant; a change in one leaves the minimum and initial sizes inconsistent.
- Direction: a private `CapToWorkingArea(double width, double height, PixelRect area, double scaling)` with a named `TitleBarAllowance` constant used by both.
- Confidence: high.

#### Files with no findings
Controls/MiddleDragPan.cs, Controls/NodeSlider.cs, Controls/NotebookCell.cs, Controls/OverlayPalette.cs, Controls/QcTrendChart.cs, Controls/RibbonGroup.cs, Controls/SentenceEditor.cs, Controls/SentenceToken.cs, Controls/SeriesDrag.cs, Controls/SeriesPicker.axaml, Controls/StageGraph.cs, Controls/StageStepper.cs, Controls/ViewerImportButtons.axaml, Controls/ViewerImportButtons.axaml.cs, Controls/WorkspaceGlyph.cs, Views/Shared/SiteBand.axaml, Views/Shared/SiteBand.axaml.cs, Views/Shared/UnitDetailsCard.axaml, Views/Shared/UnitDetailsCard.axaml.cs, Views/Boards/BoardEditorView.axaml, Views/Boards/BoardEditorView.axaml.cs, Views/Boards/BoardsView.axaml.cs, Views/Reporting/BlockPropertiesPane.axaml, Views/Reporting/BlockPropertiesPane.axaml.cs, Views/Reporting/PublishTemplateView.axaml, Views/Reporting/PublishTemplateView.axaml.cs, Views/Reporting/TemplateListPane.axaml.cs, Views/UnitPerformancePanel.axaml.cs, Views/UnitReportEditorView.axaml, Views/UnitReportEditorView.axaml.cs, Views/UserEditorView.axaml, Views/UserEditorView.axaml.cs, Views/ViewerHeaderTab.axaml.cs, Views/ViewerSidePanelView.axaml, Views/ViewerSidePanelView.axaml.cs, Views/ViewerSidePanelWindow.axaml, Views/WalkthroughEntryView.axaml, Views/WalkthroughEntryView.axaml.cs, Views/ViewerSeriesTab.axaml, Views/Reporting/ReportPreviewPane.axaml, Views/Reporting/BlockPalettePane.axaml, Controls/ReadoutStepper.axaml

#### Not covered
None. Every file in the slice was read in full.

