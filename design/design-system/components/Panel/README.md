# Panel

The standard surface for every content block: a `CardBackgroundColor` card with a 1px `BorderColor` border and `PanelCornerRadius`, often topped by a PanelHeader strip.

Hand-written from `Styles/Controls.axaml` (`Border.Panel`, `Border.PanelHeader`, `Grid.MetricRow`, `HDivider`). In the app it is an Avalonia `Border`; this card is a static HTML rendition.

## Use it

- Put every block of page content in a Panel. Do not put a Panel inside a Panel; use `.Raised` for a block inside a panel.
- Add `.Padded` (`PanelPadding`, 20px) when the content is not a list or grid that reaches the edges.
- Add a **PanelHeader** for the title (`PanelTitle`, 16px semibold) and the panel's toolbar. It is `SurfaceRaisedColor`, `PanelHeaderPadding`, at least 56px high, with a `BorderColor` rule under it.
- Lay out detail values as **MetricRow**s: `FieldLabel` left in `ForegroundLeadColor`, `FieldValue` right. Show an empty value as "Not set" or "—" with `.Empty` (`MutedColor`).

## The consumer provides

The title, the toolbar buttons (IconButton, ghost) and the content.

## Classes here

`oly-Panel` (+ `oly-Padded`, `oly-Raised`), `oly-PanelHeader`, `oly-PanelTitle`, `oly-PanelIntro`, `oly-MetricRow`, `oly-FieldLabel`, `oly-FieldValue` (+ `oly-Empty`), `oly-HDivider` (+ `oly-Subtle`).
