# Shielding

Shielding holds the shielding designs for rooms that need them (barriers, floorplan, required thickness) and the shielding verifications that check the installed barriers against a design.

## Who can see it

The page is in the **RADIATION SAFETY** group of the sidebar and is shown to Administrator and Physicist accounts only. Client accounts never see it. Clients see shielding designs read-only on the Shielding Designs tab of the [Client Report Viewer](client-report-viewer.md).

## Find a design

The page opens on every shielding design at every site, grouped by site. Use the search box ("Search site, room, unit or design") and the filter chips (site, status, method, not verified, needs review) to narrow the list; **Clear all** removes every filter. The view switch has three views:

- **Designs**: one row per design with its status pill (Draft, In Review, Approved) and its last verification result. Select a row to see its summary beside the list (floor plan thumbnail and a compact barrier table: **Barrier**, **Area beyond**, **Required**, **Specified**, **OK**). Press Enter or choose **Open Design** to open it. The row's **...** menu also has **Open in Site Workspace** (the design's room on the Site Workspace's Shielding tab), **Show Units and Designs** (the site view below), **Edit design** (F2), **View report**, **Export PDF…**, **Start Verification** (Ctrl+Shift+N), **New Design** (Ctrl+N) and **Delete design…**.
- **Verifications**: every verification at every site with its result pill (Pass, Fail, Inconclusive, Incomplete). Enter or **Open Verification** opens it.
- **Rooms**: for the site the Site chip picks, a tile per shielded room with its state: No design, Draft, Approved (not verified), Verified pass or Verified fail. Click a tile to open the room's newest design, or to start one when it has none.

Page-level notices (for example barriers whose lead equivalent needs a review) show as one banner at the top with an action such as **Show them**.

The site view below is still there: choose **Show Units and Designs** on a row, and **All sites** goes back to the list.

1. In the site view, pick a site from the site cards. Use the filter box ("Filter sites by name, shortcode or state") or the states drop-down ("All states") to narrow them, and **Clear Filter** if nothing matches. Sites are added on the [Equipment Manager](equipment-manager.md) page.
2. The site band at the top shows the site's photo, a **SITE** drop-down (tooltip "Change site"), and its **Address**, **Contact**, **Facility** and **Phone**. Click **All sites** (tooltip "Back to the list of sites") to return to the cards.
3. In **Units**, pick a unit. **Shielded modalities only** (on by default) shows only units whose rooms need shielding: x-ray, fluoroscopy, CT, mammography, gamma camera and PET. Untick it to see every unit.
4. The **Designs** list shows the designs for that unit. Select one to see its summary: its floor plan, its **Verifications**, its **Details** (**Design type**, **Designer**, **Workload distribution**, **Total workload**, **Last modified**), its **Barriers** and its **Notes**.
5. Click **Open Design** (or press Enter) to open the design. The **...** button (tooltip "More actions for this design") has **Edit design** (F2), **View report**, **Export PDF…** and **Delete design…**. Delete asks for confirmation and removes the design and all its barriers permanently.

## Create a shielding design

1. Select a unit and click **New Design** (Ctrl+N). The design opens in the design editor, which takes over the whole page.
2. The editor uses the same frame as the other full-page editors. At the top you see the back button with the path (Shielding · site · unit and room), the design's name with its status pill, the revision line (revision, method and when it was last saved), and the buttons **Export PDF**, **Cancel** and **Create Design** (**Save** for an existing design, Ctrl+S). A design opened with **Open Design** starts in view mode, with **Close** and **Edit** instead. The editor has two tabs, **Floorplan** (it opens here) and **Details**.
3. On the **Details** tab fill in **Design Name** (required), **Revision**, **Design Type**, **Status** and **Designer**.
4. Choose the **Calculation Method**:
   - **NCRP 147 Radiographic**: enter **Workload Distribution**, **Patients per Week**, **Workload per Patient**, **Beam kVp** and, optionally, **Tube Output at 1 m**. Tube output is in mGy/mA·min (typically 3 to 6); a value in mGy/mAs is multiplied by 60, and a value below 0.5 shows a warning under the box. **Total weekly workload** is shown below.
   - **NCRP 147 CT**: enter head and body **Procedures per Week**, **DLP per Procedure**, **Scanned With and Without Contrast (%)** and **CT kVp (transmission fits)**.
   - **Nuclear Medicine (TG-108 method)**: the workload is entered on each source location on the **Floorplan** tab. Optionally tick **Also limit uncontrolled areas to 0.02 mSv in any one hour**.
   - **Outside design (no calculation)**: record **Outside Designer**, **Company** and **Design Report**. For each barrier enter the **Specified** and **Required** shielding the outside designer gave. Olympus calculates nothing.
5. Add barriers (see below), then click **Create Design** (or **Save** when editing). **Cancel** leaves the editor.
6. To leave the editor with unsaved changes, click the back button, **Cancel** or press Esc. Olympus asks "Save your changes?" with **Save** (**Create Design** for a new design), **Discard** and **Cancel**. **Cancel** keeps you in the editor. The same question appears if you click another page in the sidebar while a design is open.

## Draw the floorplan

Use the **Floorplan** tab. The hint line under the toolbar changes with the tool.

1. Choose **Source** (in the **INSERT** group) and click to place the floorplan source (click an existing one to move it). Each source has a **Kind**: x-ray tube, CT isocentre or NM source location.
2. Choose **Barrier**, **Door** or **Window** (in the **DRAW** group) and drag to draw. Hold Shift for horizontal or vertical lines; ends snap to other walls. Doors and windows are calculated like any barrier and are only drawn differently.
3. Choose **Area** and drag a rectangle over the room beyond each barrier. Set **Room name**, **Occupancy T** and **Area type** (controlled or uncontrolled sets the **Design Goal**).
4. Select a barrier to set its **Type**, **Material**, **Thickness**, **Use factor U**, **Preshielding** or **Secondary kerma**. Under **Sources**, untick floorplan sources that cannot irradiate it; the barrier shows **All sources (n)** or **k of n sources**.
5. **Symbols** inserts doors, windows, equipment, furniture or people; **Text** and **Image** add a text box or picture. Symbols are annotations and do not change the calculation. For NM, select a symbol and use **Use as source location** so its source moves with it (**Unlink** undoes this).
6. **Select**, **Pan** (or drag with the middle or right mouse button), **Grid** (grid lines, snap size, opacity), **Distances** and **Export PNG** help with layout. The zoom buttons on the drawing zoom out, show 100 % and zoom in, and one fits the floorplan (Ctrl+0). **Occupied point beyond barrier (m)** defaults to 0.3 m.

Imported drawing: in the **FLOORPLAN** section of the **Details** tab, **Import Image** loads a picture and **Import PDF** loads a page of a PDF (use the page arrows for multi-page files); **Remove Image** clears it. **Open Floorplan Editor** switches to the **Floorplan** tab. Then use **Set Scale**: click two points a known distance apart, type the **Real distance** (for example 3.5 m, 350 cm or 12' 6"), and choose **Apply**. The drawing and everything traced on it resize together; symbols keep their real size. You can also enter the **Real width of the drawing (m)** and **Opacity**.

## Review barriers and required thickness

On the **Details** tab, **BARRIERS** lists each barrier with its type (primary or secondary), adjacent area, material, distance **d (m)**, occupancy **T**, use factor **U**, design goal **P**, preshielding, **EXISTING** and **ADDITIONAL** shielding. Hover a calculated value to see the working. Rows from walls drawn on the floorplan show a ruler icon: edit those on the **Floorplan** tab. Use **Add Barrier** for a barrier that is not drawn, or the remove button to delete a row. **Reload Constants** re-reads the constants file after it has been edited.

## Produce the shielding report

Select a design, click the **...** button and choose **Export PDF…**, or click **Export PDF** in the design editor (it uses what is entered at that moment). Choose where to save the PDF. A toast confirms the location. **View report** in the same menu opens the report in the viewer instead.

## Start a shielding verification

1. Select a design that has barriers. In **Verifications**, click **Start Verification** (Ctrl+Shift+N; Ctrl+N is always **New Design** on this page).
2. The **New shielding verification** panel opens on the right, in place of the design summary. Check the site, unit, design and scope, set the **Survey date \*** and **Surveyor** (your name by default), then the **Method**, the **Check source** (check-source method only) and the **Meter**. Each instrument shows its calibration on the survey date ("Calibrated until …", "Calibration due in 12 days", "Calibration expired …"), so a lapsed one is seen before you go. A meter whose calibration has expired by the survey date can't be used: choose another or record its calibration on the Test Equipment page first. Choose **Start Verification** (Ctrl+S); Esc or **Cancel** closes the panel. You can still change the method and instruments in the editor.
3. The editor opens in the same frame as the design editor: the back button with the path (Shielding · design), the title with the result pill (Pass, Fail, Inconclusive, Incomplete or "No result yet") and a line that says "Unsaved changes" or the record's status. Nothing is saved until you save in the editor. The back button and Esc ask before discarding changes.

Existing verifications are listed with their result; select one and click **Open**, or use the **...** button for **View report**, **Save as PDF…** and **Delete verification…**. A signed verification cannot be deleted; amend it instead.

## Record the setup

On the **Setup** tab:

1. Set the **Survey date \***, **Surveyor**, **Method** (**Check source** or **X-ray beam**), **Reading unit**, **Detection mode**, **Background (reading unit)**, **Open-reading tolerance (%)** and **Pass at (% of specified Pb-eq)** (default 90).
2. Check source method: choose a **check source** and a **meter** from [Test Equipment](test-equipment.md); **Add** and **Edit** open the inventory. X-ray beam method: enter **kVp** (required), **mAs** and **Filtration**, and choose a meter.
3. Optional **SURVEY PLANNER**: enter distances, counting time and detection limit to see expected open and shielded readings, whether they will be detectable, and which inventory sources are strong enough. It is guidance only and stores nothing.
4. Add overall **NOTES** and **PHOTOS** (**Add Photos**) if wanted.

## Record measurements

1. Open the **Measurements** tab and select **Place Points**.
2. Click a wall on the floorplan to add a point there. For floors, ceilings and other listed barriers (**Listed (floor, ceiling…)**), select the barrier in the **BARRIERS** list and choose **Add Point**.
3. On the **Thickness** tab enter, for each point, the distances, **Open reading** and **Shielded reading**. Olympus shows **Transmission**, **Inferred Pb-eq** (shown as "≥ X mm Pb" when below detection) and the point **Result**.
4. Point markers: green Pass, red Fail, amber Inconclusive or Incomplete, grey no readings. Remove a point with **Remove Point**.

## Inspect a barrier

On the **Inspection** tab choose the **Stage** (**Before drywall**, **During construction** or **Final**) and the **Inspection height (m)** (or **Full height (floor to deck)**). Answer each of the six items Pass, Fail or N/A: labelling and observed thickness, seams overlapped, penetrations backed, door and window frames, height, and floor and ceiling continuity. Add notes and photos as needed.

## Run a void test

1. On the **Void Test** tab record the **Method**, **Coverage**, **× baseline** (default 2) and **Baseline reading**. Leave the baseline blank to use the median shielded reading. The **Threshold** is shown.
2. **SUGGESTED VOIDS** lists points reading above the threshold. Choose **Record as Void** to confirm one.
3. To mark a void by position, select **Place Voids** and click the wall. For a listed barrier use **Add Void**. Each void (V1, V2…) takes a height, reading, approximate size and description. **Remove Void** deletes one.
4. Any void fails the barrier and opens a follow-up when the verification is completed.

## Add photos

Photos of a point, an inspection item or a void are added on the **Measurements** tab; photos of the room as a whole are added on **Setup**. Use **Add Photos**, add a **Caption**, and remove with the remove-photo button.

## Complete and sign

1. **Save Draft** (Ctrl+S) saves without completing and can be done at any time. If you close the verification with unsaved changes, Olympus asks "Discard unsaved changes?" with **Discard** and **Keep Editing**.
2. Check the **Results** tab: overall result (Pass, Fail, Inconclusive, Incomplete or Not tested, the worst of its barriers) and the result of each barrier.
3. **Complete** saves the verification as complete. Failed barriers become [Follow-ups](follow-ups.md) titled "Shielding verification · {barrier}".
4. **Sign** locks it after you enter your name and credentials. Save changes and complete first.

## Amend a signed verification

1. Open the signed verification and choose **Amend**.
2. Enter the **Reason for the amendment**, make the changes and choose **Save Amendment** (or **Cancel Amendment**).
3. It is saved as a new version; the original signature is kept.

## Messages and problems

| Message | What it means | What to do |
|---|---|---|
| The design has no barriers to verify. Add barriers to the design first. | You started a verification on a design with no barriers. | Add barriers in the design editor, then start again. |
| Choose the date of the verification. | The start dialog has no date. | Pick a date. |
| Required: Design Name | The design has no name. | Enter a name. |
| Barrier n (name): ... | A barrier row has a missing or invalid value (name, distance, T, U, goal, preshielding). | Fix the named barrier. |
| Revision must be a whole number. / Patients per week must be a non-negative number. | A workload or revision field is not valid. | Correct the entry. |
| That PDF could not be opened. Check it isn't password-protected or damaged. | The imported PDF is unreadable. | Use an unprotected copy. |
| Enter the real distance, e.g. 3.5 m, 350 cm or 12' 6". | Set Scale could not read the distance. | Retype it with a unit. |
| Draw the floorplan (or import a drawing) before exporting it. | Export PNG with an empty floorplan. | Draw or import first. |
| Could not save the design: ... / Could not create the report: ... | The save or PDF failed. | Read the detail; retry. |
| A signed verification can't be deleted; amend it instead. | Delete on a signed verification. | Use Amend. |
| The meter's calibration expired on ... / The check source's certificate or leak test was due on ... | An instrument is out of date. A draft can be saved but not completed. | Choose another, or update it in [Test Equipment](test-equipment.md). |
| Calibration expired before the verification date: ... | Complete was blocked by an expired instrument. | Recalibrate, or save as a draft. |
| The pass percentage must be between 0 and 100. / The background "x" isn't a number. | A setup field is invalid. | Correct it. |
| Choose the survey date. | The editor date is empty. | Pick a date. |
| Give a reason for the amendment. | Save Amendment with no reason. | Enter the reason. |
| Save your changes before signing. / Complete the verification before signing it. | Sign is not yet available. | Save or Complete first. |
| "{wall}" has no barrier on this verification. Save the design so the wall becomes a barrier, then start a new verification. | The wall was added after the verification started. | Save the design, start a new verification. |
| In count mode the planner needs the meter's response (cpm per µSv/h) to predict readings. | The planner lacks a response factor. | Enter it or ignore the planner. |
| {file} is missing from the data folder. | A photo file has been moved or deleted. | Re-add the photo. |

## Related pages

- [Test Equipment](test-equipment.md) — check sources and meters
- [Follow-ups](follow-ups.md) — failed barriers and voids
- [Client Report Viewer](client-report-viewer.md) — read-only Shielding Designs tab for clients
