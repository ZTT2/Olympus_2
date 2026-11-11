// Builds project/tokens.json for the Olympus design system from Themes/*.json and Styles/Theme.axaml values.
const fs = require('fs'), path = require('path');
const repo = process.argv[2], out = process.argv[3];
const themeOrder = ['dark', 'light', 'aurora-dark', 'aurora-light', 'nord-dark', 'nord-light', 'synthwave-dark', 'synthwave-light'];
const themes = themeOrder.map(id => ({ id, ...JSON.parse(fs.readFileSync(path.join(repo, 'Themes', id + '.json'), 'utf8')) }));

// #AARRGGBB -> #rrggbb or #rrggbbaa
const css = v => { const h = v.replace('#', '').toLowerCase(); if (h.length !== 8) return '#' + h; const a = h.slice(0, 2), rgb = h.slice(2); return a === 'ff' ? '#' + rgb : '#' + rgb + a; };

const usage = {
  WindowBackgroundColor: 'Window and page background; the darkest surface in dark themes.',
  SidebarBackgroundColor: 'Sidebar background.',
  TitleBarBackgroundColor: 'Custom title bar background; matches the window.',
  CardBackgroundColor: 'Panel (Border.Panel) and card background: the standard surface for every content block.',
  SurfaceRaisedColor: 'One step raised: PanelHeader, ScreenHeader, GroupHeader rows, Panel.Raised, Avatar fill.',
  SurfaceInsetColor: 'One step sunk: Callout, KeyChip, PhotoFrame and the neutral StatusBadge fill.',
  DialogBackgroundColor: 'Dialog surface.',
  DialogOverlayColor: 'Scrim behind a modal dialog.',
  ForegroundColor: 'Primary text and titles on every surface (CardBackgroundColor, DialogBackgroundColor, WindowBackgroundColor).',
  ForegroundLeadColor: 'Secondary text: Secondary, FieldLabel, PanelIntro, grid column headers, inactive Strip tabs. On CardBackgroundColor.',
  MutedColor: 'Hints, GroupLabel, empty values, EmptyState text and icons, idle sidebar icons. On CardBackgroundColor.',
  MutedForegroundColor: 'Same as MutedColor (ShadUI name): KeyChip text, Pending and Neutral badges.',
  BorderColor: 'Panel borders, dividers (HDivider, VDivider), header rules, control outlines.',
  BorderColor60: 'Subtle divider (HDivider.Subtle).',
  BorderColor30: 'Faintest line, 30% of BorderColor.',
  OutlineColor: 'Outline of inputs; the line down the left of open sidebar sub-items.',
  BackgroundColor: 'Transparent base (ShadUI). Not a surface: use WindowBackgroundColor.',
  GhostColor: 'Ghost button fill (ShadUI). Several themes make it equal to the card, so never use it for selection.',
  GhostHoverColor: 'Ghost button hover fill.',
  GhostHoverColor50: 'Ghost hover at half strength.',
  SelectionColor: 'Text selection and faint pressed fills.',
  WindowButtonHoverColor: 'Hover fill of the title bar window buttons.',
  BusyAreaOverlayColor: 'Overlay over an area that is loading.',
  PrimaryColor: 'Primary button fill, the selected SubTabs underline, the Accent StatusBadge fill and the Strip focus ring.',
  PrimaryColor75: 'PrimaryColor at 75%: primary button hover.',
  PrimaryColor50: 'PrimaryColor at 50%: disabled primary.',
  PrimaryColor10: 'Hover fill of a grid row or list item.',
  PrimaryForegroundColor: 'Text and icons on PrimaryColor.',
  SecondaryColor: 'Secondary (outline) button fill.',
  SecondaryColor75: 'SecondaryColor at 75%: hover.',
  SecondaryColor50: 'SecondaryColor at 50%: disabled.',
  SecondaryForegroundColor: 'Text on SecondaryColor.',
  DestructiveColor: 'Delete and other destructive buttons. Destructive actions keep their own red, apart from status colours.',
  DestructiveColor75: 'DestructiveColor at 75%: hover.',
  DestructiveColor50: 'DestructiveColor at 50%.',
  DestructiveForegroundColor: 'Text on DestructiveColor.',
  InfoColor: 'Info fill and border (notifications). Not for text: use InfoForegroundColor.',
  SuccessColor: 'Success fill and border; the Pass StatusBadge uses SuccessColor20 fill and SuccessColor60 border. Not for text.',
  WarningColor: 'Warning fill and border; Callout.Warning uses WarningColor10 fill and WarningColor60 border. Not for text.',
  ErrorColor: 'Error fill and border: the TextBox.Error border, the Fail StatusBadge (ErrorColor20 fill, ErrorColor60 border, ErrorColor text).',
  SuccessForegroundColor: 'Success text and icons on CardBackgroundColor and DialogBackgroundColor (4.5:1).',
  WarningForegroundColor: 'Warning text and icons on CardBackgroundColor and DialogBackgroundColor (4.5:1).',
  ErrorForegroundColor: 'Error text (ErrorText) and icons on CardBackgroundColor and DialogBackgroundColor (4.5:1).',
  InfoForegroundColor: 'Info text and icons on CardBackgroundColor and DialogBackgroundColor (4.5:1).',
  AccentColor: 'The one hue of the UI: current sidebar page (3px left edge and icon), selected tab, active tool or segment, links.',
  AccentColor10: 'Fill of the current sidebar page and an active Segment button.',
  AccentColor20: 'Fill of a selected grid row or list item (with a 3px AccentColor left edge).',
  ImageViewportBackgroundColor: 'Black behind medical images. Does not follow the theme.',
  DocumentPageColor: 'Paper of a rendered report page. Does not follow the theme.',
  DocumentInkColor: 'Text on DocumentPageColor.',
  DocumentInkMutedColor: 'Secondary text on DocumentPageColor.',
  DocumentPageShadow: 'Shadow colour under a report page.',
  ChartLimitColor: 'Limit lines on charts.',
  ResultPassColor: 'Fill of a Pass result cell or chip.',
  ResultPassForegroundColor: 'Text on ResultPassColor.',
  ResultFailColor: 'Fill of a Fail result cell or chip.',
  ResultFailForegroundColor: 'Text on ResultFailColor.',
  ResultWarningColor: 'Fill of a Warning result cell or chip.',
  ResultWarningForegroundColor: 'Text on ResultWarningColor.',
  ResultPendingColor: 'Fill of a Pending (not yet measured) result.',
  ResultPendingForegroundColor: 'Text on ResultPendingColor.',
  FormulaInputColor: 'Formula syntax: input references (MathBlock, formula editor).',
  FormulaTestColor: 'Formula syntax: references to other tests.',
  FormulaUnitColor: 'Formula syntax: units.',
  FormulaConstantColor: 'Formula syntax: constants.',
  FormulaFunctionColor: 'Formula syntax: function names.',
  FormulaNumberColor: 'Formula syntax: numbers.',
  FormulaStringColor: 'Formula syntax: strings.',
  FormulaCommentColor: 'Formula syntax: comments.',
  FormulaErrorColor: 'Formula syntax: errors.',
  SwitchBackgroundColor: 'Track of an off switch.',
  SwitchForegroundColor: 'Thumb of a switch.',
  TabItemSelectedColor: 'Fill of the selected pill tab (ShadUI TabControl).',
  TabItemsBackgroundColor: 'Track behind the pill tabs.',
  SystemAccentColor: 'Fluent accent, kept grayscale so TreeDataGrid focus and selection do not take the OS blue.',
};
const scaleNote = (name) => {
  let m = /^(Info|Success|Warning|Error|Primary|Secondary|Destructive|Accent|BorderColor)(?:Color)?(\d+)$/.exec(name.replace('BorderColor', 'BorderColor'));
  if (/^(Info|Success|Warning|Error)Color(\d+)$/.test(name)) { const [, k, p] = /^(\w+?)Color(\d+)$/.exec(name); return `${k}Color at ${p}% for tinted fills and borders.`; }
  if (/^SystemAccentColor(Dark|Light)\d$/.test(name)) return 'Fluent accent ramp step, grayscale.';
  if (/^ChartSeries\d$/.test(name)) return `Chart series ${name.slice(-1)} and floor-plan markers. The same in every theme.`;
  return null;
};

// Brand colours from design/peak-o/build-brand.mjs (brand guide §4): peak teal differs on dark and light grounds.
const brandTeal = { name: 'BrandTealColor', value: {}, usage: 'Peak O mark: the Gaussian peak in the logo, badge and app icon. #2bb3a6 on dark grounds, #0b7268 on light. Brand only, not a UI state colour.' };
const tokens = [brandTeal];
for (const t of themes) brandTeal.value[t.id] = t.baseVariant === 'Dark' ? '#2bb3a6' : '#0b7268';
for (const name of Object.keys(themes[0].colors)) {
  const value = {}; for (const t of themes) value[t.id] = css(t.colors[name]);
  const u = usage[name] ?? scaleNote(name);
  if (!u) console.error('no usage:', name);
  tokens.push({ name, value, usage: u ?? '' });
}

// Contrast check of text tokens on their stated grounds, every theme.
const lum = hex => { const h = hex.slice(1, 7); const c = [0, 2, 4].map(i => parseInt(h.slice(i, i + 2), 16) / 255).map(v => v <= 0.03928 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4); return 0.2126 * c[0] + 0.7152 * c[1] + 0.0722 * c[2]; };
const ratio = (a, b) => { const [x, y] = [lum(a), lum(b)].sort((p, q) => q - p); return (x + 0.05) / (y + 0.05); };
const pairs = [['ForegroundColor', 'CardBackgroundColor'], ['ForegroundLeadColor', 'CardBackgroundColor'], ['MutedColor', 'CardBackgroundColor'], ['AccentColor', 'CardBackgroundColor'],
  ['SuccessForegroundColor', 'CardBackgroundColor'], ['WarningForegroundColor', 'CardBackgroundColor'], ['ErrorForegroundColor', 'CardBackgroundColor'], ['InfoForegroundColor', 'CardBackgroundColor'],
  ['PrimaryForegroundColor', 'PrimaryColor'], ['DestructiveForegroundColor', 'DestructiveColor'], ['ResultPassForegroundColor', 'ResultPassColor'], ['ResultFailForegroundColor', 'ResultFailColor'],
  ['ResultWarningForegroundColor', 'ResultWarningColor'], ['ResultPendingForegroundColor', 'ResultPendingColor'], ['MutedColor', 'WindowBackgroundColor']];
const fails = {};
for (const t of themes) for (const [fg, bg] of pairs) { const r = ratio(css(t.colors[fg]), css(t.colors[bg])); if (r < 4.5) (fails[fg + ' on ' + bg] ??= []).push(`${t.id} ${r.toFixed(2)}`); }
for (const [pair, list] of Object.entries(fails)) {
  console.log('FAIL', pair, list.join(', '));
  const tok = tokens.find(x => x.name === pair.split(' ')[0]);
  tok.usage += ` Below 4.5:1 on ${pair.split(' on ')[1]} in: ${list.join(', ')} (source value kept).`;
}

const px = n => n + 'px';
const json = {
  name: 'Olympus', version: 1,
  meta: { source: 'github', repo: 'ZTT2/Olympus_2', ref: 'master@a427cb0', paths: { tokens: ['Styles/Theme.axaml', 'Themes/*.json', 'Styles/Controls.axaml'], assets: ['Assets/Logos', 'Assets/Icons'], docs: ['design/peak-o/README.md'] }, synced: '2026-11-11', note: 'Sizes are in the 2560x1440 reference canvas; MainWindow scales the whole UI to the monitor.' },
  color: { themes: themes.map(t => ({ id: t.id, name: t.name })), tokens },
  type: {
    fonts: [],
    families: { sans: '"Inter", system-ui, sans-serif', mono: '"Cascadia Mono", Consolas, Menlo, monospace' },
    groups: [
      { name: 'Display and titles', family: 'sans', styles: [
        { name: 'StatValue', fontSize: px(48), fontWeight: 600, usage: 'Big number on a stat card (FontSizeDisplay).', sample: '128' },
        { name: 'PageTitle', fontSize: px(28), fontWeight: 600, usage: 'Title of a page (FontSizeHeadline), ForegroundColor.', sample: 'Equipment Manager' },
        { name: 'Title', fontSize: px(22), fontWeight: 600, usage: 'Dialog or record title, trimmed with an ellipsis (FontSizeTitle).', sample: 'Hologic 3Dimensions' },
        { name: 'TileValue', fontSize: px(22), fontWeight: 600, usage: 'Value in a summary tile (FontSizeTitle).', sample: '14 units' },
        { name: 'SectionTitle', fontSize: px(18), fontWeight: 600, usage: 'Section heading inside a page (FontSizeSubtitle).', sample: 'Performance tests' },
        { name: 'PanelTitle', fontSize: px(16), fontWeight: 600, usage: 'Title in a PanelHeader (FontSizeBodyLarge).', sample: 'Units at this site' } ] },
      { name: 'Text', family: 'sans', styles: [
        { name: 'Body', fontSize: px(14), fontWeight: 400, usage: 'Body copy, wraps; ForegroundColor (FontSizeBody).', sample: 'The survey meter is due for calibration in 12 days.' },
        { name: 'Secondary', fontSize: px(14), fontWeight: 400, usage: 'Secondary line and PanelIntro; ForegroundLeadColor.', sample: 'Last tested 3 March 2026' },
        { name: 'FieldLabel', fontSize: px(14), fontWeight: 400, usage: 'Label left of a value in a detail list; ForegroundLeadColor.', sample: 'Serial number' },
        { name: 'FieldValue', fontSize: px(14), fontWeight: 500, usage: 'Value in a detail list; ForegroundColor, MutedColor when empty.', sample: 'SN-40218' },
        { name: 'ItemTitle', fontSize: px(14), fontWeight: 600, usage: 'Title of a list item, trimmed.', sample: 'Room 2 – Mammography' },
        { name: 'FormLabel', fontSize: px(13), fontWeight: 500, usage: 'Label stacked above a form control (FontSizeSmall).', sample: 'Site name' },
        { name: 'BadgeLabel', fontSize: px(13), fontWeight: 600, usage: 'Text in a StatusBadge and grid column headers (FontSizeSmall).', sample: 'Pass' },
        { name: 'GroupLabel', fontSize: px(12), fontWeight: 600, usage: 'Small label over a group of fields; MutedColor (FontSizeCaption).', sample: 'Physics Testing' },
        { name: 'Hint', fontSize: px(12), fontWeight: 400, usage: 'Hint under a field and other small print; MutedColor (FontSizeCaption).', sample: 'Leave empty to use the site default.' } ] },
      { name: 'Code', family: 'mono', styles: [
        { name: 'Formula', fontSize: px(14), fontWeight: 400, usage: 'Formula editor text, coloured with the Formula* tokens.', sample: 'abs(kVp - kVpSet) / kVpSet * 100' } ] },
    ],
  },
  spacing: { tokens: [
    { name: 'SpaceXs', value: '4px', usage: 'Tightest gap: icon to text in a hint, stacked lines in a list row.' },
    { name: 'SpaceSm', value: '8px', usage: 'Gap between buttons, icon and label in ButtonContent, breadcrumb items, EmptyState lines.' },
    { name: 'SpaceMd', value: '12px', usage: 'Column gap in a MetricRow; card padding (CardPadding).' },
    { name: 'SpaceLg', value: '16px', usage: 'Gap between sections (SectionGap); section padding across.' },
    { name: 'SpaceXl', value: '24px', usage: 'Page padding (PagePadding) and large gaps between blocks.' },
    { name: 'Space2Xl', value: '32px', usage: 'Largest gap, between page regions.' },
  ] },
  padding: { note: 'Avalonia Thickness values written as CSS padding (top right bottom left).', tokens: [
    { name: 'PagePadding', value: '24px', usage: 'Padding of a page.' },
    { name: 'PanelPadding', value: '20px', usage: 'Padding of Border.Panel.Padded and EmptyState margin.' },
    { name: 'PanelHeaderPadding', value: '10px 16px', usage: 'PanelHeader and ScreenHeader (min height 56px).' },
    { name: 'SectionPadding', value: '12px 16px', usage: 'A section inside a panel; HeaderPadding is the same.' },
    { name: 'CardPadding', value: '12px', usage: 'A card.' },
    { name: 'InsetRowPadding', value: '8px 12px', usage: 'Compact inset row; Callout uses the same.' },
    { name: 'BadgePadding', value: '2px 8px', usage: 'StatusBadge and KeyChip.' },
    { name: 'BadgePaddingLg', value: '4px 14px', usage: 'Large StatusBadge.' },
    { name: 'IconButtonPadding', value: '8px', usage: 'IconButton.' },
    { name: 'CellPadding', value: '3px 6px', usage: 'Table cell in the Test Suites screens.' },
  ] },
  radius: { tokens: [
    { name: 'SmCornerRadius', value: '6px', usage: 'KeyChip, image thumbnails, small controls.' },
    { name: 'MdCornerRadius', value: '8px', usage: 'Buttons, inputs, Callout.' },
    { name: 'LgCornerRadius', value: '10px', usage: 'Larger controls and menus.' },
    { name: 'PanelCornerRadius', value: '12px', usage: 'Border.Panel, PhotoFrame; PanelHeaderCornerRadius rounds only its top corners.' },
    { name: 'XlCornerRadius', value: '14px', usage: 'Dialogs (XLCornerRadius is the same value).' },
    { name: '2XLCornerRadius', value: '18px', usage: 'Large sheets.' },
    { name: '3XLCornerRadius', value: '22px', usage: 'Rare, largest surfaces.' },
    { name: '4XLCornerRadius', value: '26px', usage: 'Rare, largest surfaces.' },
    { name: 'FullCornerRadius', value: '999px', usage: 'Pills: StatusBadge, switches, Avatar.' },
  ] },
  size: { note: 'Fixed component sizes in reference-canvas px.', tokens: [
    { name: 'IconSizeSm', value: '16px', usage: 'Icons in buttons, toolbars, HelpTip.' },
    { name: 'IconSizeMd', value: '20px', usage: 'Sidebar icons; height of a toolbar divider.' },
    { name: 'IconSizeLg', value: '32px', usage: 'EmptyState icon.' },
    { name: 'BadgeIconSize', value: '12px', usage: 'Icon in a StatusBadge.' },
    { name: 'IconButtonSize', value: '36px', usage: 'Square icon-only toolbar button.' },
    { name: 'SidebarFooterButtonSize', value: '54px', usage: 'Exit, settings and admin buttons at the foot of the sidebar (24px icons).' },
    { name: 'SidebarCollapsedWidth', value: '56px', usage: 'Sidebar collapsed to icons.' },
    { name: 'FormFieldWidth', value: '300px', usage: 'Default form field width.' },
    { name: 'SearchBoxWidth', value: '480px', usage: 'Global search box.' },
    { name: 'DetailLabelWidth', value: '220px', usage: 'Label column of a detail list.' },
    { name: 'InspectorWidth', value: '320px', usage: 'Inspector pane.' },
    { name: 'SidePanelWidth', value: '424px', usage: 'Right-hand side panel.' },
    { name: 'DialogWidthSm', value: '420px', usage: 'Confirm and small dialogs.' },
    { name: 'DialogWidthMd', value: '560px', usage: 'Standard form dialog.' },
    { name: 'DialogWidthLg', value: '760px', usage: 'Large dialog.' },
    { name: 'DialogWidthXl', value: '980px', usage: 'Extra-large dialog.' },
    { name: 'DialogWidthEditor', value: '1280px', usage: 'Tabbed editor dialogs (Testing dialog).' },
    { name: 'DialogWidthEditorWide', value: '1640px', usage: 'Shielding verification editor.' },
    { name: 'StatCardMinHeight', value: '168px', usage: 'Dashboard stat card.' },
    { name: 'RibbonRowHeight', value: '72px', usage: 'DICOM Viewer ribbon row; never wraps.' },
  ] },
};
fs.mkdirSync(out, { recursive: true });
fs.writeFileSync(path.join(out, 'tokens.json'), JSON.stringify(json, null, 2));
console.log('colors', tokens.length, 'themes', themes.length);
