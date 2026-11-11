# Button

ShadUI buttons in five variants, plus Olympus's square IconButton and the Segment group.

Partly hand-written from `Styles/Controls.axaml` (`Button.IconButton`, `Button.Segment.Active`, `Button.Destructive:disabled`, `StackPanel.ButtonContent`). The base variants come from the ShadUI package, whose styles are compiled and not in this repo: their height, padding and radius here use Olympus tokens (`IconButtonSize` 36px high, 16px across, `MdCornerRadius`) and are an approximation. Colours are exact.

## Variants

- **Primary** (default): `PrimaryColor` fill, `PrimaryForegroundColor` text. Near-white in dark themes, near-black in light. One per view: the main action.
- **Secondary**: `SecondaryColor` fill. Cancel and other second actions.
- **Outline**: `BorderColor` outline. Export, filters, tools.
- **Ghost**: no fill until hover (`GhostHoverColor`). Toolbar actions.
- **Destructive**: `DestructiveColor` fill. Delete only. Disabled, it fades to 35% so it does not read as active.

## IconButton and toolbars

- `IconButton` is a 36px square with a 16px Lucide icon. Give it a tooltip and an accessible name.
- Group toolbar buttons and separate the groups with a short `VDivider.Toolbar` (20px high, 4px gap): add and edit | reports | delete | reload.
- The sidebar footer buttons are 54px with 24px icons (`SidebarFooterButtonSize`).

## Segment

A row of buttons where one is current. Set `.Active` on the current one: `AccentColor10` fill and an `AccentColor` border.

## Labels

Verb first, sentence case: "Add unit", "Export CSV". An icon and a label sit 8px apart (`ButtonContent`).
