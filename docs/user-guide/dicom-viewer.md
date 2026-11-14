# DICOM Viewer

The DICOM Viewer opens DICOM images from files, measures on them, and saves anonymised image series to a unit so they can be linked to tests and compared with a baseline.

## Who can see it

DICOM Viewer is in the PHYSICIST APPLICATIONS group of the sidebar, so only Administrator and Physicist accounts see it. Client accounts can still open a saved series in a read-only viewer window from their reports (see "Open a saved series" below).

## Open images

1. Open **DICOM Viewer**.
2. On the **Series** tab of the side panel, use **Import files…** to import DICOM files, a DICOMDIR or a ZIP, or **Import folder…** to import a folder (subfolders included). You can also drop files or folders onto a pane.
3. Wait for "Reading files…" (select **Cancel** to stop). The status line then reads "Imported N series (N images)."
4. Double-click a series in the list to show it in the active pane. A series that had to be put in order by instance number is marked "Sorted by instance number".

Files that could not be read are listed in an expandable section under the list. Select **Clear** to empty it. Imported files are only read, never changed.

## Look at a series

- **Mouse:** the wheel changes slice, Ctrl and wheel zooms, middle-drag (hold the wheel button) changes the window and level (**W / L**, shown on the pane), and right-drag pans. A right click without dragging opens a menu to choose a tool, **Reset View**, or, on a measurement, **Delete Measurement**. The left button uses the tool chosen in the toolbar.
- **Keys:** Up and Down change slice by one, Page Up and Page Down by ten, Space plays or stops cine, Escape returns to the pointer, and Delete removes the selected measurement.
- **Tool keys:** press a letter to choose a tool: Escape Select, P Pan, Z Zoom, D Distance, A Angle, E Ellipse, R Rectangle, F Freehand, L Profile, X Probe. Text has no key (T shows or hides the image text). The key is shown in each tool's tooltip and beside the tool in the right-click menu (**Choose tool**). It works with a pane active, not while you type in a box such as **W** or **L**, and not with Ctrl, Alt or Cmd held.
- **Window/level presets (CT only):** keys 1 to 6 apply Soft tissue, Lung, Bone, Brain, ACR phantom and ACR low contrast. The same presets appear as buttons in the toolbar.
- **Toolbar buttons:** invert grey scale, reset zoom, pan and window, and play or stop cine.
- **Panes:** under **Panes** choose **1**, **2** or **4**. Tick **Sync slices** (panes follow each other by slice position), **Sync W/L** and **Sync zoom** to link them.
- **Header tab:** shows a summary of the DICOM header for the slice shown. See [The Header tab](#the-header-tab).

## Measure

1. Choose a tool in the toolbar: Pointer, Pan, Zoom, Distance, Angle, Ellipse, Rectangle, Freehand, Profile, Probe or Text.
2. Draw on the image. Ellipse, Rectangle and Freehand give mean, SD and area. Profile gives a line profile with FWHM on the **Profile** tab. Probe reads a pixel value.
3. See and rename measurements on the **Measurements** tab. Each belongs to the slice it was drawn on. Use the delete button beside one to remove it.

With **Sync slices** on, a new ROI is copied to the other panes with the difference in mean (Δ mean).

Select **Export PNG** to save the active pane's image with its measurements.

## The Header tab

The **Header** tab of the side panel opens on a summary of the slice shown: series, device, technique, dose and image values, with units. The summary has no patient name or ID.

1. Select **Show all tags** to list every element of the file, one line per tag, under collapsible groups. Sequences collapse too. The file is read only while the list is on screen.
2. Type in "Filter by tag, name or value" to narrow the list. Typing in the filter also shows the list.
3. Select **Back to summary** to return to the summary.
4. Select **Copy summary** to copy the summary to the clipboard.

## Text over the image

A pane can write text over its image: the four corners (what the image is, where the slice is, how it was acquired and how it is displayed), a measurement label beside each measurement (its name and values; a leader line joins it when the label is moved), orientation letters (R, L, A, P, H, F) at the middle of each edge, and a scale bar at the bottom centre that follows the zoom. Each corner lists its facts one per line (the top corners from the top edge down, the bottom corners from the bottom edge up). The text is as large as the app's caption text; a small pane shows fewer lines, dropping the last acquisition values first. CTDIvol is shown to two decimals (for example 9.85 mGy), here and in the Header tab summary; the file and the tag list keep the full value.

1. Turn the text on or off with **Image text** under **Layout › Panes** on the ribbon, or with the T key.
2. Exported PNGs follow the switch. The black-out editor shows no image text.

Images in test reports are always drawn with the same text. Key images in test reports are drawn in the colour table they were marked with.

## Choose a colour table

Each pane can show its grey values in a colour table (a colour LUT). Choose one from the **Colour** drop-down in the ribbon's **Window** group, or under **Colour** in the pane's right-click menu.

- **Grey** (the default), **Inverted Grey**, **Rainbow**, **Jet**, **Cool** and **Bone**.
- The DICOM standard palettes **Hot Iron**, **PET**, **Hot Metal Blue** and **PET 20 Step**.

The colour table applies after the window and level and after **Invert**. Colour images (such as RGB pictures) are shown in their own colours and ignore it. A pane goes back to Grey when you show a new series.

When a colour table other than Grey is chosen and image text is on, a colour bar runs down the pane's right edge with the window's top and bottom values. The colour bar is hidden for Grey, for colour images and when image text is off.

Thumbnails in the series list follow the colour table of the pane that shows their series.

**Export PNG** saves the pane's image in its colour table, with the colour bar when it is shown.

## Save a series to a unit

1. Import and show the series, then select **Save to unit…**.
2. Under UNIT choose the **Site** and **Unit**.
3. Under KIND choose **Test series** (and tick **This is a phantom / QA acquisition**) or **Artifact record** (enter a **Description**, optional **Notes**).
4. Under SERIES tick the series to save and enter a **Scan setting** for each. Tick **Mark as baseline** if it should become the baseline for that scan setting. Select **Black out…** if the images have burned-in text (see below).
5. Optionally, under LINKS, choose a **Test session** or **Follow-up**. If the test is already signed, enter an **Amendment reason**.
6. Read the ANONYMISATION PREVIEW. Patient details, institution and private tags are removed; dates, technique and device are kept.
7. Select **Save**.

## Black out burned-in text

1. In the save window select **Black out…** for the series.
2. Drag rectangles over names, IDs, dates of birth and institution text. Use **New rectangles cover every image** to apply them to all images, **Preview the black-out** to see the result, and **Suggest from ultrasound regions** to cover everything outside the scanner's image regions.
3. Tick **No identifying text remains**, then select **Done**.

Pixels are blacked out in the saved copy only.

## Open a saved series

Saved image series open in a viewer window titled "<unit> · <scan setting>" from the unit's **Images** tab and from test and follow-up pages. For Physicists and Administrators it also offers **Mark as key image** (the slice, its window/level and its colour table go into the test report, and a key image keeps the colour table it was marked with), **Mark as baseline** and **Compare with baseline**, which opens the unit's baseline beside this series. For Clients the window is read-only: no import, **Save to unit…**, key image or baseline buttons.

## Messages and problems

| Message | What it means | What to do |
|---|---|---|
| No DICOM images found. | Nothing readable was in what you picked. | Pick other files; check the skipped list. |
| Could not read the files: ... | The import failed. | Read the reason; try again. |
| Import or open a series first. / Open a series first. | There is nothing in the active pane. | Double-click a series first. |
| Saved N series to the unit. | The save worked. | Nothing. |
| Tick at least one series to save. | No series ticked. | Tick one. |
| Tick "This is a phantom / QA acquisition" to save a test series. | Confirmation missing. | Tick the box. |
| Describe the artifact or image quality problem. | Artifact record needs a description. | Fill in **Description**. |
| Enter a scan setting for <series>. | A ticked series has no scan setting. | Fill in **Scan setting**. |
| Black out burned-in text first: <series>. | The images show patient text that is not covered. | Use **Black out…**. |
| Enter an amendment reason: this test is signed. | Linking to a signed test needs a reason. | Fill in **Amendment reason**. |
| Tick "No identifying text remains" to finish. | The black-out is not confirmed. | Check the images and tick the box. |
| Some files of this series are missing. | Saved image files are gone from the asset folder. | Restore from an [asset backup](admin.md). |
| No baseline for <scan setting> yet. | Nothing to compare with. | Mark a series as baseline first. |
| Could not save the image: ... | PNG export failed. | Choose another folder. |

## Related pages

- [Equipment Manager](equipment-manager.md) — a unit's **Images** tab lists its saved series.
- [Follow-ups](follow-ups.md) — link an artifact record to a follow-up.
- [Admin](admin.md) — back up the image series with the asset backup.
