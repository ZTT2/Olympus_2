Olympus is a desktop app for a medical physics practice: client sites, their imaging units, performance testing, shielding design, reference data and reports. The interface is a calm, dense, neutral-grayscale workspace. Colour carries meaning only: one accent hue for "where you are", and status hues for results.

## Principles

- **Grayscale first.** Every surface, line and text colour is a neutral gray. Do not add hues for decoration.
- **One accent.** `AccentColor` marks the current place and the current choice: the current sidebar page, the selected tab, row or segment, and links. Use it for nothing else.
- **Status is a fill plus a word or an icon.** Never show Pass, Warning or Fail by colour alone. Pair the colour with the label and a Lucide icon (`CircleCheck`, `TriangleAlert`, `CircleX`).
- **Dense but quiet.** Physicists read many numbers. Keep text at `Body` (14px) and use weight and `ForegroundLeadColor`, not size, to make hierarchy.
- **Tokens, never ad-hoc values.** All sizes are in a 2560 × 1440 reference canvas; the main window scales the whole UI to the monitor. Use the spacing, padding, radius and size tokens, or star-sized grid columns.

## Content

- Write labels in sentence case: "Equipment Manager", "Client Report Viewer", "Units at this site". Product and page names keep their capitals.
- Use the canonical term from the project glossary for every concept. One concept, one name, everywhere (code, database and screen).
- Write short, plain, active sentences. Say what happened and what to do: "Sorted by instance number", "Leave empty to use the site default."
- Show an empty value as "—" or "Not set" in `MutedColor`. Do not leave a field blank.
- No emoji. Icons come from Lucide only.
- Address the user as "you" only when you must. Prefer labels and verbs ("Add unit", "Export CSV").

## Colour

- **Surfaces.** `WindowBackgroundColor` is the page. `CardBackgroundColor` is every panel and card. `SurfaceRaisedColor` is one step up: panel headers, screen headers, group-header rows. `SurfaceInsetColor` is one step down: callouts, key chips, photo frames. `DialogBackgroundColor` is a dialog, over `DialogOverlayColor`.
- **Text.** `ForegroundColor` for titles, values and body copy. `ForegroundLeadColor` for secondary text, field labels and column headers. `MutedColor` for hints, group labels, empty values and idle icons. All three read on `CardBackgroundColor`, `DialogBackgroundColor` and `WindowBackgroundColor`.
- **Lines.** `BorderColor` for panel borders, dividers and header rules. `BorderColor60` for a subtle divider. `OutlineColor` for input outlines.
- **Actions.** Primary buttons fill with `PrimaryColor` and set text in `PrimaryForegroundColor`. In dark themes the primary button is near-white; in light themes it is near-black. Destructive buttons use `DestructiveColor`; when disabled, fade them to 35% opacity.
- **Selection.** Hover a row or list item with `PrimaryColor10`. Select it with an `AccentColor20` fill and a 3px `AccentColor` edge on the left. The current sidebar page uses `AccentColor10` and the same 3px edge.
- **Status.** Each status has a fill colour and a text colour. Use `SuccessColor`, `WarningColor`, `ErrorColor` and `InfoColor` (and their 60, 20, 10 and 5 percent steps) for fills and borders only. Set status text and icons in `SuccessForegroundColor`, `WarningForegroundColor`, `ErrorForegroundColor` and `InfoForegroundColor`, which hold 4.5:1 on cards and dialogs.
- **Results.** A test result cell uses `ResultPassColor`, `ResultFailColor`, `ResultWarningColor` or `ResultPendingColor` with its matching `…ForegroundColor` text.
- **Media.** `ImageViewportBackgroundColor` (black), `DocumentPageColor` and `DocumentInkColor` never follow the theme: medical images and report pages must look the same in every theme.
- **Charts.** `ChartSeries1`–`ChartSeries8` in order; `ChartLimitColor` for limit lines. They are the same in every theme.
- **Formulas.** The formula editor and MathBlock colour each kind of reference with a `Formula…Color` token.
- **Brand.** `BrandTealColor` is the peak of the Peak O mark. Use it in the logo and on brand material, not as a UI state.

### Themes

Dark is the default and the app starts in it. The user can pick any of eight themes in Settings › Appearance: Dark, Light, Aurora Dark, Aurora Light, Nord Dark, Nord Light, Synthwave Dark and Synthwave Light. Every token exists in every theme. Never hard-code a colour: a value that is right in Dark is wrong in Nord Light.

Known contrast gaps in the source: `ResultPassForegroundColor` on `ResultPassColor` is 4.39:1 in Light, and `MutedColor` on `WindowBackgroundColor` is about 4.45:1 in Aurora Light and Nord Light. Keep muted text on cards there.

## Type

- One family: **Inter**, bundled with the app so metrics match on Windows, macOS and Linux. `"Cascadia Mono", Consolas, Menlo, monospace` is for the formula editor only.
- Weights: 400 for text, 500 for values and form labels, 600 for titles, badges and item titles. Never use bold 700.
- Use the text roles, never a free font size: `PageTitle` (28), `Title` (22), `SectionTitle` (18), `PanelTitle` (16), `Body` and `Secondary` (14), `FormLabel` (13), `GroupLabel` and `Hint` (12). `StatValue` (48) is only for the big number on a stat card.
- Trim long titles with an ellipsis (`Title`, `ItemTitle`, `FieldValue`). Let `Body` wrap.

## Space and shape

- Spacing steps: `SpaceXs` 4, `SpaceSm` 8, `SpaceMd` 12, `SpaceLg` 16, `SpaceXl` 24, `Space2Xl` 32.
- Pad a page with `PagePadding` (24), a padded panel with `PanelPadding` (20), a panel header with `PanelHeaderPadding` (10 × 16, minimum height 56), a card with `CardPadding` (12).
- Radii: `SmCornerRadius` 6 for chips and thumbnails, `MdCornerRadius` 8 for buttons, inputs and callouts, `PanelCornerRadius` 12 for panels and photo frames, `FullCornerRadius` for pills and avatars.
- Borders, not shadows. Panels are 1px `BorderColor` on `CardBackgroundColor`. The app uses no drop shadows in the UI; only a report page has `DocumentPageShadow`.
- No gradients. No motion beyond the control defaults.

## Components (in the app)

The app is Avalonia with ShadUI. Shared looks are style classes in `Styles/Controls.axaml`. Use these classes in views, never per-control sizes or colours:

- **Panel** (`Border.Panel`, `.Padded`, `.Raised`) with a **PanelHeader** strip: the standard content block.
- **StatusBadge** (`.Pass`, `.Warning`, `.Fail`, `.Pending`, `.Neutral`, `.Accent`): a pill with a 12px icon and a label.
- **Callout** (`.Warning`): an inset note inside a panel.
- **Buttons**: ShadUI primary, secondary, outline, ghost and destructive; `IconButton` (36px square); `Segment` with `.Active`.
- **Tabs**: ShadUI pill tabs; `SubTabs` (underline) for a tab control inside another; `Strip` for a sideways-scrolling strip.
- **Lists and grids**: TreeDataGrid with quiet 13px semibold headers and accent selection; `GroupHeader` rows.
- **Small parts**: `KeyChip`, `Avatar` (22px initials circle), `HelpTip`, `EmptyState`, `HDivider` / `VDivider`, `Breadcrumb`.

## Iconography

- Icons are **Lucide** (the `Lucide.Avalonia` package, `LucideIcon Kind="…"`). Stroke icons, no fills, no emoji.
- Sizes: `IconSizeSm` 16 in buttons and toolbars, `IconSizeMd` 20 in the sidebar, `IconSizeLg` 32 in an empty state, `BadgeIconSize` 12 in a badge.
- Icon colour follows text: `MutedColor` when idle, `ForegroundColor` on hover, `AccentColor` when current.

## Logo

- The mark is **Peak O**: a Gaussian peak (`BrandTealColor`) inside a ring, with the wordmark "Olympus" set in Inter SemiBold and the line "Medical Physics Solutions" in Inter Medium.
- Use the full logo where there is room and the badge where there is not. Pick the "on-dark" file on dark grounds and the "on-light" file on light grounds. The app picks the variant from the theme.
- Use the one-colour masters (black or white) for print, fax and partner material.
- Never redraw, recolour, stretch or re-letter the mark. Change it only in `design/peak-o/build-brand.mjs`.
