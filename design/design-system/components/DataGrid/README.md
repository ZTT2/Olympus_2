# DataGrid

Rows of records in a TreeDataGrid or ListBox: quiet column headers, a faint hover and an accent selection with a 3px edge on the left.

Hand-written from `Styles/Controls.axaml` (`TreeDataGrid`, `TreeDataGridColumnHeader`, `TreeDataGridRow`, `ListBoxItem`, `Border.GroupHeader`). Static HTML rendition; cell padding is approximated.

## Rules

- Column headers: 13px semibold `ForegroundLeadColor` over a full `BorderColor` rule.
- Rows: 14px `ForegroundColor`, transparent background (the Panel shows through).
- Hover: `PrimaryColor10`. Selected: `AccentColor20` fill and a 3px `AccentColor` left edge (`SelectedRowEdgeThickness`) — the same cue as the current sidebar page. List items use exactly the same hover and selection; ShadUI's tick on the selected item is hidden.
- Group header rows (`GroupHeader`): `SurfaceRaisedColor` with `BorderColor` rules above and below, 5 × 8 padding, semibold.
- Show empty cells as "—" in `MutedColor`. Show results with a StatusBadge, not coloured text.
- Put a grid in a Panel; let it reach the panel edges (no `.Padded`).

## The consumer provides

Columns, rows, the grouping key and the selected row.
