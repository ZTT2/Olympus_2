# Tabs

Three tab styles, one per level: ShadUI pill tabs for a page, `SubTabs` for tabs inside tabs, and `Strip` for a sideways-scrolling row.

Hand-written from `Styles/Controls.axaml` (`TabControl.SubTabs`, `TabControl.Strip`) and the ShadUI tab colours (`TabItemsBackgroundColor`, `TabItemSelectedColor`). Static HTML rendition; pill tab sizes are approximated.

## Which one

- **Pill tabs** (ShadUI default): the top level of a page or dialog. Track `TabItemsBackgroundColor`; the selected tab fills with `TabItemSelectedColor`.
- **SubTabs**: a tab control nested in another, so the two rows look different. No fill; the selected tab has a 2px `PrimaryColor` underline.
- **Strip**: one row that scrolls sideways (the DICOM Viewer ribbon and side panel). Inset strip (`SurfaceInsetColor`, `BorderColor` rule). The selected tab takes `CardBackgroundColor`, a 2px `PrimaryColor` top edge and `BorderColor` sides, and joins the content under it. Tab text is `ForegroundLeadColor`, not muted: muted text on the inset strip is below 4.5:1 in Light.

## Rules

- Tab labels are nouns in sentence case, one or two words.
- Every tab of the selected unit starts `UnitTabInset` (12px) below the tab row.

## The consumer provides

The tab labels, the selected tab and each tab's content.
