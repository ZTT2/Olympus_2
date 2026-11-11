const fs = require('fs'), path = require('path');
const root = path.join(process.argv[2], 'ds', 'project', 'components');
const head = `<meta charset="utf-8">
<link href="https://fonts.googleapis.com/css2?family=Inter:wght@400;500;600&display=swap" rel="stylesheet">
<script src="https://cdn.jsdelivr.net/npm/lucide@0.469.0/dist/umd/lucide.min.js"></script>
<style>html,body{margin:0;background:var(--WindowBackgroundColor);} .stage{padding:24px;display:flex;flex-direction:column;gap:16px;} .row{display:flex;flex-wrap:wrap;gap:8px;align-items:center;}</style>`;
const doc = (marker, body) => `${marker}
<!doctype html>
<html><head>${head}</head>
<body class="oly-root"><div class="stage">
${body}
</div>
<script>if (window.lucide) lucide.createIcons();</script>
</body></html>
`;
const comps = {
  Panel: {
    marker: '<!-- @dsCard group="Surfaces" height=300 subtitle="Border.Panel + PanelHeader" -->',
    body: `<div class="oly-Panel" style="max-width:560px">
  <div class="oly-PanelHeader">
    <h3 class="oly-PanelTitle">Unit details</h3>
    <button class="oly-Button oly-Ghost oly-IconButton" aria-label="Edit"><i data-lucide="pencil"></i></button>
    <button class="oly-Button oly-Ghost oly-IconButton" aria-label="Reload"><i data-lucide="refresh-cw"></i></button>
  </div>
  <div style="padding:var(--SectionPadding)">
    <div class="oly-MetricRow"><span class="oly-FieldLabel">Manufacturer</span><span class="oly-FieldValue">Hologic</span></div>
    <hr class="oly-HDivider oly-Subtle">
    <div class="oly-MetricRow"><span class="oly-FieldLabel">Serial number</span><span class="oly-FieldValue">SN-40218</span></div>
    <hr class="oly-HDivider oly-Subtle">
    <div class="oly-MetricRow"><span class="oly-FieldLabel">Room</span><span class="oly-FieldValue oly-Empty">Not set</span></div>
  </div>
</div>`,
    readme: `# Panel

The standard surface for every content block: a \`CardBackgroundColor\` card with a 1px \`BorderColor\` border and \`PanelCornerRadius\`, often topped by a PanelHeader strip.

Hand-written from \`Styles/Controls.axaml\` (\`Border.Panel\`, \`Border.PanelHeader\`, \`Grid.MetricRow\`, \`HDivider\`). In the app it is an Avalonia \`Border\`; this card is a static HTML rendition.

## Use it

- Put every block of page content in a Panel. Do not put a Panel inside a Panel; use \`.Raised\` for a block inside a panel.
- Add \`.Padded\` (\`PanelPadding\`, 20px) when the content is not a list or grid that reaches the edges.
- Add a **PanelHeader** for the title (\`PanelTitle\`, 16px semibold) and the panel's toolbar. It is \`SurfaceRaisedColor\`, \`PanelHeaderPadding\`, at least 56px high, with a \`BorderColor\` rule under it.
- Lay out detail values as **MetricRow**s: \`FieldLabel\` left in \`ForegroundLeadColor\`, \`FieldValue\` right. Show an empty value as "Not set" or "—" with \`.Empty\` (\`MutedColor\`).

## The consumer provides

The title, the toolbar buttons (IconButton, ghost) and the content.

## Classes here

\`oly-Panel\` (+ \`oly-Padded\`, \`oly-Raised\`), \`oly-PanelHeader\`, \`oly-PanelTitle\`, \`oly-PanelIntro\`, \`oly-MetricRow\`, \`oly-FieldLabel\`, \`oly-FieldValue\` (+ \`oly-Empty\`), \`oly-HDivider\` (+ \`oly-Subtle\`).
`,
  },
  StatusBadge: {
    marker: '<!-- @dsCard group="Status" height=140 subtitle="Border.StatusBadge" -->',
    body: `<div class="row">
  <span class="oly-StatusBadge oly-Pass"><i data-lucide="circle-check"></i>Pass</span>
  <span class="oly-StatusBadge oly-Warning"><i data-lucide="triangle-alert"></i>Warning</span>
  <span class="oly-StatusBadge oly-Fail"><i data-lucide="circle-x"></i>Fail</span>
  <span class="oly-StatusBadge oly-Pending"><i data-lucide="clock"></i>Pending</span>
  <span class="oly-StatusBadge oly-Neutral">Retired</span>
  <span class="oly-StatusBadge oly-Accent">Current</span>
</div>
<div class="row"><span class="oly-StatusBadge oly-Lg oly-Pass"><i data-lucide="circle-check"></i>All tests passed</span></div>`,
    readme: `# StatusBadge

A pill that shows the state of a test, unit or record: a 12px Lucide icon and a short label on a tinted fill.

Hand-written from \`Styles/Controls.axaml\` (\`Border.StatusBadge\`). Static HTML rendition.

## Variants

| Class | Fill / border | Text | Icon |
|---|---|---|---|
| \`.Pass\` | \`SuccessColor20\` / \`SuccessColor60\` | \`ForegroundColor\` | \`circle-check\` |
| \`.Warning\` | \`WarningColor20\` / \`WarningColor60\` | \`ForegroundColor\` | \`triangle-alert\` |
| \`.Fail\` | \`ErrorColor20\` / \`ErrorColor60\` | \`ErrorColor\` | \`circle-x\` |
| \`.Pending\` | \`SurfaceInsetColor\` / \`BorderColor\` | \`MutedForegroundColor\` | \`clock\` |
| \`.Neutral\` | \`SurfaceInsetColor\` / \`BorderColor\` | \`MutedForegroundColor\` | none |
| \`.Accent\` | \`PrimaryColor\` | \`PrimaryForegroundColor\` | optional |

## Rules

- Always show the word. Pass, Warning and Fail also carry their icon, so the state never depends on colour alone.
- Use \`BadgePadding\` (2 × 8); \`.Lg\` uses \`BadgePaddingLg\` (4 × 14) for a summary line. Text is 13px semibold.
- Use \`.Accent\` only to mark "current" or "selected", not a result.

## The consumer provides

The label, the state class and (for Pass, Warning, Fail, Pending) the icon.
`,
  },
  Button: {
    marker: '<!-- @dsCard group="Actions" height=200 subtitle="ShadUI Button, IconButton, Segment" -->',
    body: `<div class="row">
  <button class="oly-Button"><i data-lucide="plus"></i>Add unit</button>
  <button class="oly-Button oly-Secondary">Cancel</button>
  <button class="oly-Button oly-Outline"><i data-lucide="download"></i>Export CSV</button>
  <button class="oly-Button oly-Ghost">Show all</button>
  <button class="oly-Button oly-Destructive"><i data-lucide="trash-2"></i>Delete</button>
  <button class="oly-Button oly-Destructive" disabled>Delete</button>
</div>
<div class="row">
  <button class="oly-Button oly-Ghost oly-IconButton" aria-label="Add"><i data-lucide="plus"></i></button>
  <button class="oly-Button oly-Ghost oly-IconButton" aria-label="Edit"><i data-lucide="pencil"></i></button>
  <span class="oly-VDivider"></span>
  <button class="oly-Button oly-Ghost oly-IconButton" aria-label="Report"><i data-lucide="file-text"></i></button>
  <span class="oly-VDivider"></span>
  <button class="oly-Button oly-Ghost oly-IconButton" aria-label="Delete"><i data-lucide="trash-2"></i></button>
  <span style="width:24px"></span>
  <span class="oly-Segments">
    <button class="oly-Button oly-Outline oly-Segment oly-Active">Day</button>
    <button class="oly-Button oly-Outline oly-Segment">Week</button>
    <button class="oly-Button oly-Outline oly-Segment">Month</button>
  </span>
</div>`,
    readme: `# Button

ShadUI buttons in five variants, plus Olympus's square IconButton and the Segment group.

Partly hand-written from \`Styles/Controls.axaml\` (\`Button.IconButton\`, \`Button.Segment.Active\`, \`Button.Destructive:disabled\`, \`StackPanel.ButtonContent\`). The base variants come from the ShadUI package, whose styles are compiled and not in this repo: their height, padding and radius here use Olympus tokens (\`IconButtonSize\` 36px high, 16px across, \`MdCornerRadius\`) and are an approximation. Colours are exact.

## Variants

- **Primary** (default): \`PrimaryColor\` fill, \`PrimaryForegroundColor\` text. Near-white in dark themes, near-black in light. One per view: the main action.
- **Secondary**: \`SecondaryColor\` fill. Cancel and other second actions.
- **Outline**: \`BorderColor\` outline. Export, filters, tools.
- **Ghost**: no fill until hover (\`GhostHoverColor\`). Toolbar actions.
- **Destructive**: \`DestructiveColor\` fill. Delete only. Disabled, it fades to 35% so it does not read as active.

## IconButton and toolbars

- \`IconButton\` is a 36px square with a 16px Lucide icon. Give it a tooltip and an accessible name.
- Group toolbar buttons and separate the groups with a short \`VDivider.Toolbar\` (20px high, 4px gap): add and edit | reports | delete | reload.
- The sidebar footer buttons are 54px with 24px icons (\`SidebarFooterButtonSize\`).

## Segment

A row of buttons where one is current. Set \`.Active\` on the current one: \`AccentColor10\` fill and an \`AccentColor\` border.

## Labels

Verb first, sentence case: "Add unit", "Export CSV". An icon and a label sit 8px apart (\`ButtonContent\`).
`,
  },
  Callout: {
    marker: '<!-- @dsCard group="Surfaces" height=170 subtitle="Border.Callout" -->',
    body: `<div class="oly-Callout" style="max-width:560px"><i data-lucide="info"></i><span>Readings are stored in the units of the protocol. Change units in the protocol, not here.</span></div>
<div class="oly-Callout oly-Warning" style="max-width:560px"><i data-lucide="triangle-alert"></i><span>This unit has no physicist assigned. Reports cannot be signed until you assign one.</span></div>`,
    readme: `# Callout

An inset note inside a panel: \`SurfaceInsetColor\` with a 1px \`BorderColor\` border, \`MdCornerRadius\` and \`InsetRowPadding\` (8 × 12).

Hand-written from \`Styles/Controls.axaml\` (\`Border.Callout\`, \`.Warning\`). Static HTML rendition.

## Use it

- Use the plain Callout for notes, descriptions and help that belong to the panel.
- Use \`.Warning\` (\`WarningColor10\` fill, \`WarningColor60\` border) only for something the user must not miss. Put a \`triangle-alert\` icon in \`WarningForegroundColor\` first.
- Keep it to one or two sentences: say what is true and what to do.
- A notes box in a details pane is at least \`NotesMinHeight\` (80px).

## The consumer provides

The text and, optionally, a leading 16px Lucide icon.
`,
  },
  Tabs: {
    marker: '<!-- @dsCard group="Navigation" height=260 subtitle="TabControl, .SubTabs, .Strip" -->',
    body: `<div class="oly-Tabs" role="tablist"><button aria-selected="true">Overview</button><button>Tests</button><button>Documents</button><button>History</button></div>
<div class="oly-SubTabs" role="tablist" style="max-width:560px"><button aria-selected="true">Results</button><button>Images</button><button>Notes</button></div>
<div style="max-width:560px;border:1px solid var(--BorderColor);border-radius:var(--PanelCornerRadius);overflow:hidden">
  <div class="oly-Strip" role="tablist"><button>Layout</button><button aria-selected="true">Window / level</button><button>Measure</button><button>Annotate</button><button>Export</button></div>
  <div style="background:var(--CardBackgroundColor);padding:var(--SectionPadding);color:var(--ForegroundLeadColor)">Ribbon tools for the selected tab.</div>
</div>`,
    readme: `# Tabs

Three tab styles, one per level: ShadUI pill tabs for a page, \`SubTabs\` for tabs inside tabs, and \`Strip\` for a sideways-scrolling row.

Hand-written from \`Styles/Controls.axaml\` (\`TabControl.SubTabs\`, \`TabControl.Strip\`) and the ShadUI tab colours (\`TabItemsBackgroundColor\`, \`TabItemSelectedColor\`). Static HTML rendition; pill tab sizes are approximated.

## Which one

- **Pill tabs** (ShadUI default): the top level of a page or dialog. Track \`TabItemsBackgroundColor\`; the selected tab fills with \`TabItemSelectedColor\`.
- **SubTabs**: a tab control nested in another, so the two rows look different. No fill; the selected tab has a 2px \`PrimaryColor\` underline.
- **Strip**: one row that scrolls sideways (the DICOM Viewer ribbon and side panel). Inset strip (\`SurfaceInsetColor\`, \`BorderColor\` rule). The selected tab takes \`CardBackgroundColor\`, a 2px \`PrimaryColor\` top edge and \`BorderColor\` sides, and joins the content under it. Tab text is \`ForegroundLeadColor\`, not muted: muted text on the inset strip is below 4.5:1 in Light.

## Rules

- Tab labels are nouns in sentence case, one or two words.
- Every tab of the selected unit starts \`UnitTabInset\` (12px) below the tab row.

## The consumer provides

The tab labels, the selected tab and each tab's content.
`,
  },
  DataGrid: {
    marker: '<!-- @dsCard group="Data" height=300 subtitle="TreeDataGrid and ListBox rows" -->',
    body: `<div class="oly-Panel" style="max-width:640px">
<table class="oly-DataGrid">
  <thead><tr><th>Unit</th><th>Modality</th><th>Last tested</th><th>Result</th></tr></thead>
  <tbody>
    <tr class="oly-GroupHeader"><td colspan="4">Northside Imaging</td></tr>
    <tr><td>Room 1</td><td>Mammography</td><td>3 Mar 2026</td><td><span class="oly-StatusBadge oly-Pass"><i data-lucide="circle-check"></i>Pass</span></td></tr>
    <tr aria-selected="true"><td>Room 2</td><td>CT</td><td>12 Jan 2026</td><td><span class="oly-StatusBadge oly-Warning"><i data-lucide="triangle-alert"></i>Warning</span></td></tr>
    <tr><td>Room 3</td><td>Fluoroscopy</td><td class="oly-Muted">—</td><td><span class="oly-StatusBadge oly-Pending"><i data-lucide="clock"></i>Pending</span></td></tr>
  </tbody>
</table>
</div>`,
    readme: `# DataGrid

Rows of records in a TreeDataGrid or ListBox: quiet column headers, a faint hover and an accent selection with a 3px edge on the left.

Hand-written from \`Styles/Controls.axaml\` (\`TreeDataGrid\`, \`TreeDataGridColumnHeader\`, \`TreeDataGridRow\`, \`ListBoxItem\`, \`Border.GroupHeader\`). Static HTML rendition; cell padding is approximated.

## Rules

- Column headers: 13px semibold \`ForegroundLeadColor\` over a full \`BorderColor\` rule.
- Rows: 14px \`ForegroundColor\`, transparent background (the Panel shows through).
- Hover: \`PrimaryColor10\`. Selected: \`AccentColor20\` fill and a 3px \`AccentColor\` left edge (\`SelectedRowEdgeThickness\`) — the same cue as the current sidebar page. List items use exactly the same hover and selection; ShadUI's tick on the selected item is hidden.
- Group header rows (\`GroupHeader\`): \`SurfaceRaisedColor\` with \`BorderColor\` rules above and below, 5 × 8 padding, semibold.
- Show empty cells as "—" in \`MutedColor\`. Show results with a StatusBadge, not coloured text.
- Put a grid in a Panel; let it reach the panel edges (no \`.Padded\`).

## The consumer provides

Columns, rows, the grouping key and the selected row.
`,
  },
};
for (const [name, c] of Object.entries(comps)) {
  const dir = path.join(root, name);
  fs.mkdirSync(dir, { recursive: true });
  fs.writeFileSync(path.join(dir, 'preview.html'), doc(c.marker, c.body));
  fs.writeFileSync(path.join(dir, 'README.md'), c.readme);
}
console.log(Object.keys(comps).join(', '));
