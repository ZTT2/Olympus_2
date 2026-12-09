# Foundation parts: how page workers use them

Wave 1 (FND-01..08) is on master as of 2.66.0. Every page worker uses these parts instead of building page-local copies. Each part's source file summary and CODEBASE.md have the full rules; this is the short version.

## Styles (FND-02, `Styles/Controls.axaml`)
- Text: `PageTitle`, `PanelTitle`, `ItemTitle`, `Body`, `FieldLabel`, `Caption`, `SectionLabel` (caps).
- Buttons: `Primary`, `Secondary`, `Ghost`, `Destructive`, `Link`, `IconButton`. One Primary per page or sheet.
- Tabs: `TabControl Classes="Tabs"`, a count after a tab name in `Border.TabCount`. `Segmented.ViewSwitch` only for view modes.
- Status: `<controls:StatusPill Tone="Ok|Warn|Bad|Info|Neutral"/>` or `Border.Pill.<Tone>`. Always a word, never colour alone.
- Old names to drop on your page: `Outline`, `SubTabs`, `StatusBadge` Pass/Warning/Fail, `RowTitle`, `Hint`.

## Page header (FND-01, `Controls/PageHeader.cs`)
`<controls:PageHeader Title=".." Lead=".." ScopeText="All sites" PrimaryText="Add Instrument" PrimaryIcon="Plus" PrimaryCommand="{Binding AddCommand}" PrimaryKey="Create" RefreshCommand="{Binding RefreshCommand}">`
- `PageHeader.Secondary` for secondary buttons, `PageHeader.MenuItems` for the ⋯ menu (rare and destructive actions). Refresh (F5) goes to the top of the menu automatically.
- A changeable scope goes in `Scope` (any control) instead of `ScopeText`. Child content is an optional row under the lead.
- The header shows keys but binds none: the page still binds them (`ListShortcuts.AddCommand`, `ReloadCommand`).
- Header bars: `PageBar`, `PanelBar` (`.Tools` for a toolbar band), `GroupBar` (`.Accent`). Old classes (ScreenHeader, PanelHeader, SectionHeader, ListHeader, WorkGroupBand, GroupHeading, ToolbarBand) are aliases: move your page to the three names. Example: Sim Physics.

## Filter bar (FND-04, `Controls/FilterBar.cs`, `ViewModels/FilterBarState.cs`)
- VM: `public FilterBarState Filters { get; } = new();` then `Filters.AddToggle("Overdue","Overdue",FilterChip.Bad).Count = n`, `Filters.AddChoice("Modality","Modality",modalities)`, optional `SetViewModes(..)`, `SetSortOptions(..)`.
- Filtering: on `Filters.Changed`, `if (await Filters.FilterAsync(all, (r,q) => q.Matches(r.Name, r.Serial) && (!q.IsOn("Overdue") || r.IsOverdue)) is { } rows) Rows.ReplaceAll(rows);` (off the UI thread; null when overtaken).
- Saved views: `CaptureListView() => Filters.CaptureInto(new ListViewState())`, `ApplyListView(s) => Filters.ApplyFrom(s)`.
- View: `<controls:FilterBar x:Name="Filters" State="{Binding Filters}" Watermark=".."><controls:FilterBar.BulkActions>..</controls:FilterBar.BulkActions></controls:FilterBar>` and `controls:ListShortcuts.FilterBox="{Binding #Filters}"` on the list panel (Ctrl+F). Bulk bar appears at 2+ selected rows.

## Side sheet (FND-03, `Controls/SideSheet.cs`, `ViewModels/SideSheetState.cs`)
- VM: `SideSheetState<TEditor> Sheet`; open with `Sheet.Open(editor, (e, saved) => { if (saved) Refresh(); })`. The editor calls `Sheet.Close(saved)` and sets `IsDirty` when a field changes.
- View: `<controls:SideSheet IsOpen="{Binding Sheet.IsOpen}" Title=.. IsDirty=.. CancelCommand=.. PrimaryText=.. PrimaryCommand=..>` with `SideSheet.MenuItems` for destructive actions, the fields view as body (`DataContext="{Binding Sheet.Editor}"`). Auto column `Width="{DynamicResource SideSheetWidth}"` or replace the detail pane. Example: Test Equipment.
- Keys: Ctrl+S / Ctrl+Enter save, Esc closes (asks if dirty).

## Feedback kit (FND-05)
- Reversible action: `DoWithUndo(title, "Acknowledged the report", action, undo, reload, failure)` from ViewModelBase (10 s Undo toast). Deletes keep `DeleteWithUndo`.
- Banner: `<controls:Banner Tone="Info|Warn|Bad|Ok" Text="{Binding Notice}" ActionText=".." ActionCommand=".."/>` (hidden while Text is null).
- Skeleton: `<controls:Skeleton IsActive="{Binding Loading.ShowsSkeleton}">..</controls:Skeleton>` or `Rows="5"` for a list; lazy tabs bind `LazyTab.ShowsSkeleton`.
- Empty state: `<controls:EmptyState Icon=".." Title="No units yet" Hint=".." ActionText="Add unit" ActionCommand=".."/>`.
- `<controls:UpdatedNote State="{Binding Loading}"/>` in the header for "Updated N min ago". Example: Dosimetry.

## Page lifetime (FND-06)
1. Add `IKeptPage` to the page VM; in `RefreshOnReturn` re-read what the page shows while keeping the user's choices (don't `ReplaceAll` a selection-bound list whose data hasn't changed). Example: Dosimetry `LoadSites`.
2. Tabs: each tab's content is a `LazyTab<T>`; call `tabs.OpenAsync(index)` on tab change and `tabs.RefreshAsync()` from `RefreshOnReturn`.
3. Long plain lists: `<controls:VirtualItemsControl>`. Not for DICOM Viewer or Sim pages (heavy resources).

## Key map (FND-07, `ViewModels/KeyMap.cs`)
- Use a `KeyMap` entry; lists set `ListShortcuts.AddCommand` (Ctrl+N), `SecondaryAddCommand` (Ctrl+Shift+N), Edit, Delete, Open, Reload. Code-behind: `KeyMap.X.Matches(e.Key, e.KeyModifiers)`. Tooltips: `{controls:KeyTip 'text', EntryName}` or `KeyMap.Tip`.
- To start using a reserved key (Ctrl+Shift+V Start Visit, Ctrl+T Start/Continue Test, Ctrl+B sites tree, Ctrl+Shift+W Site Workspace, Ctrl+P, Ctrl+1..9), remove its `ReservedFor`. Page keys go in `KeyboardShortcuts.Build` in their area; run KeyMapTests. Equipment Manager's four Ctrl+N bindings are listed in `KeyMapTests.KnownPageClashes` until EQM-10 removes that line.
- Verbs (glossary "Verbs" table): Add for a list row, New for a document, Log for an event, Record for a measured result, Reload not Refresh.

## Editor frame (FND-08, `Controls/EditorFrame.cs`)
- Wrap the existing editor unchanged: `<controls:EditorFrame BackText=".." BackCommand=".." Title=".." StateText=".." StateTone=".." IsDirty=".." LastSaved=".." Message=".." PrimaryText=".." PrimaryCommand=".." SaveCommand="..">`, `Secondary` and `MenuItems` slots, `Padding="0"` for edge-to-edge editors, `BackOnEscape="False"` if the surface uses Esc. Example: dose report editor.
- The report designer's WYSIWYG page canvas goes inside the frame unchanged.

## Hub hand-off (SWS-05, `Services/SiteWorkspaceNavigator.cs`)
Waves 3, 4 and 7 open the Site Workspace from their rows with one call; never switch pages yourself.
- Build a `SiteWorkspaceRequest` with a factory, which knows the hub's row keys: `Site(siteId, tab?)`, `Unit(siteId, unitId, tab?)`, `UnitRow(siteId, unitId)` (the unit as a row of its site's Units tab), `FollowUp(siteId, unitId?, issueId)`, `Test(siteId, unitId, sessionId)`, `DoseReport(siteId, id)`, `ShieldingDesign(siteId, designId)`, `Document(siteId, documentId)`, `AttachedReport(siteId, unitId, reportId)`. Tabs are `WorkspaceTabKind` (Overview, Units, Visits, Tests, FollowUps, Shielding, DoseReports = the Dosimetry tab, Documents, Contacts, ReferenceModel; Reports and Documents find each other).
- Call `SiteWorkspaceNavigator.Open(request)` (any thread). Hide the link while `SiteWorkspaceNavigator.IsAvailable` is false (tests, no shell).
- Return chip: the hub shows "Back to <your page title>" and brings your page back through the sidebar route. Say more with `request with { ReturnLabel = "Follow-ups · 7 open" }` (words after "Back to"). Your filters, selection and scroll come back only if your page is an `IKeptPage` (FND-06), so make your page kept when you add the hand-off.
- Keys: put the hand-off on Enter (Open) of a lens row and on Ctrl+Enter (`KeyMap.OpenInHubOrConfirm`, still reserved: remove its `ReservedFor` in the first wave that binds it) and as an "Open in Site Workspace" row action.
- Not built yet (SWS-01): the record's side sheet does not open by itself; the hand-off lands with the row selected and its details pane open. When SWS-01 adds the hub's sheets, the same request will open them; callers need no change.
- Example: `SiteWorkspaceNavigator.Open(SiteWorkspaceRequest.FollowUp(item.SiteId, item.UnitId, item.Id) with { ReturnLabel = $"Follow-ups · {OpenCount} open" });` Tests: `SiteWorkspaceHubTests` (a `HomeViewModel` with a fake page factory).

## Sites and units read once (P4, `Services/SitesAndUnits.cs`)
- `SitesAndUnits.Read()` reads the Sites and Units tables once (off the UI thread). Pass it to every read of one refresh that needs a site, a site's units (`UnitsOf`) or site names (`SiteName`) instead of calling `EquipmentManager.GetSites()` / `GetUnits()` again. It is a snapshot: read a new one on the next refresh. It does not filter by access.
- The Site Workspace reads it once per tree read and reuses it for each record read while the user moves through the tree (`WorkspaceTreeData.Data`); a reload after a save reads it again. The Dashboard (wave 4) should read it once in its load and pass it to its tiles and charts.

## Known follow-ups for page waves
- Test Equipment: the check-source row is tight in the sheet's width; leaving the page with unsaved sheet changes doesn't warn yet.
- Shielding Grid.TableHeader / BarrierHeader become GroupBar in wave 3.
- TabControls with no class (ReferenceModelEditor, ShieldingDesign/Verification, TestSessionEditor, ClientReportViewer, Resources' modality tabs) changed look with FND-02: check them on your page.
- `DoWithUndo` for client Acknowledge/Withdraw needs an inverse operation (wave 7).
- Not built yet: sign-in skeleton (wave 8). P4 is built (see "Sites and units read once" above); other pages adopt it in their wave.
