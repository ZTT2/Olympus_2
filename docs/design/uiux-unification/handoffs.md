# UI/UX unification: handoff notes

One section per worktree. A worker that stops before its page is finished writes here: what is done, what is half-done, the exact next step, and any trap. The next worker reads its section first.

## Report Templates (uix-report-templates)

Done in 93c5e2ab: RPT-01 (EditorFrame round the unchanged designer), RPT-02 (grouped list, `TemplateListViewModel.Groups.cs`), RPT-03 (toasts, read-only Banner), RPT-07 (one Sample select, `ReportDesignerViewModel.Sample.cs`), RPT-10 (New template SideSheet, `NewTemplateEditorViewModel`), RPT-09 half (Used by release names on version rows).

Next steps:
- RPT-04/05: `ReportPreviewViewModel` lists sessions (`ReloadSessions`, line ~212) and builds the context (~231) on the UI thread; move both to `Task.Run` (seams `ListSessions`/`BuildContext` already exist), add a skeleton row, a searchable picker (site, unit, date) with the last used session first, keep the last PDF dimmed while rendering, and an "Out of date" Warn pill on the Preview tab header bound to `MarkersStale`. F5 already runs `PreviewCommand` (Preview tab + RefreshPreviewCommand).
- RPT-06: the canvas bar has - % + at its end; add page n of N (`ReportDesignerViewModel.PageCount`) and Fit width; give `ReportPreviewPane.axaml` the same order (it is % - + today).
- RPT-08: group `BlockPropertiesPane` fields under Content / Show when / Copies / Style and show `BlockPropertiesViewModel.Message` under the refused field; Internal pill on the block is `Controls/BlockCanvas*` work.
- RPT-09 rest: "Where it is used" in `PublishTemplateView` (use `TemplateListViewModel.ReleaseUse()`), and "Open in Site Workspace" on the preview header (needs the session's site and unit ids from `PreviewSessionChoice`).
Traps: the page's list is built with `autoSelectFirst: false`; tests that open a version use `page.OpenVersionCommand` or set `List.SelectedTemplate` then `List.SelectedVersion`. `ReportDesignerTests.cs` is over 800 lines already (ratchet allows it); add new tests to `ReportTemplatesListTests.cs`.
