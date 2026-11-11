# StatusBadge

A pill that shows the state of a test, unit or record: a 12px Lucide icon and a short label on a tinted fill.

Hand-written from `Styles/Controls.axaml` (`Border.StatusBadge`). Static HTML rendition.

## Variants

| Class | Fill / border | Text | Icon |
|---|---|---|---|
| `.Pass` | `SuccessColor20` / `SuccessColor60` | `ForegroundColor` | `circle-check` |
| `.Warning` | `WarningColor20` / `WarningColor60` | `ForegroundColor` | `triangle-alert` |
| `.Fail` | `ErrorColor20` / `ErrorColor60` | `ErrorColor` | `circle-x` |
| `.Pending` | `SurfaceInsetColor` / `BorderColor` | `MutedForegroundColor` | `clock` |
| `.Neutral` | `SurfaceInsetColor` / `BorderColor` | `MutedForegroundColor` | none |
| `.Accent` | `PrimaryColor` | `PrimaryForegroundColor` | optional |

## Rules

- Always show the word. Pass, Warning and Fail also carry their icon, so the state never depends on colour alone.
- Use `BadgePadding` (2 × 8); `.Lg` uses `BadgePaddingLg` (4 × 14) for a summary line. Text is 13px semibold.
- Use `.Accent` only to mark "current" or "selected", not a result.

## The consumer provides

The label, the state class and (for Pass, Warning, Fail, Pending) the icon.
