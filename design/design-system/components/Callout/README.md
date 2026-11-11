# Callout

An inset note inside a panel: `SurfaceInsetColor` with a 1px `BorderColor` border, `MdCornerRadius` and `InsetRowPadding` (8 × 12).

Hand-written from `Styles/Controls.axaml` (`Border.Callout`, `.Warning`). Static HTML rendition.

## Use it

- Use the plain Callout for notes, descriptions and help that belong to the panel.
- Use `.Warning` (`WarningColor10` fill, `WarningColor60` border) only for something the user must not miss. Put a `triangle-alert` icon in `WarningForegroundColor` first.
- Keep it to one or two sentences: say what is true and what to do.
- A notes box in a details pane is at least `NotesMinHeight` (80px).

## The consumer provides

The text and, optionally, a leading 16px Lucide icon.
