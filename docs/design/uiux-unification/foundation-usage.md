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

## Known follow-ups for page waves
- Test Equipment: the check-source row is tight in the sheet's width; leaving the page with unsaved sheet changes doesn't warn yet.
- Shielding Grid.TableHeader / BarrierHeader become GroupBar in wave 3.
- TabControls with no class (ReferenceModelEditor, ShieldingDesign/Verification, TestSessionEditor, ClientReportViewer, Resources' modality tabs) changed look with FND-02: check them on your page.
- `DoWithUndo` for client Acknowledge/Withdraw needs an inverse operation (wave 7).
- Not built yet: sign-in skeleton (wave 8), P4 read sites and units once and share them (wave 2 hub).
