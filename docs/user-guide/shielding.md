# Shielding

Shielding holds the shielding designs for rooms that need them (barriers, floorplan, required thickness) and the shielding verifications that check the installed barriers against a design.

## Who can see it

The page is in the **PHYSICIST APPLICATIONS** group of the sidebar and is shown to Administrator and Physicist accounts only. Client accounts never see it. Clients see shielding designs read-only on the Shielding Designs tab of the [Client Report Viewer](client-report-viewer.md).

## Find a design

1. In **Sites**, pick a site (use **Filter sites** to narrow the list).
2. In **Units**, pick a unit. **Shielded modalities** (on by default) shows only units whose rooms need shielding: x-ray, fluoroscopy, CT, mammography, gamma camera and PET. Untick it to see every unit.
3. The **Shielding Designs** list shows the designs for that unit. Select one to see its **Design Summary** (design type, designer, total workload, workload distribution, last modified), its floorplan, barriers and notes.
4. Use **Open** or the View, Edit and Delete buttons above the list. Delete asks for confirmation and removes the design and all its barriers permanently.

## Create a shielding design

1. Select a unit and choose the new-design button (**Create a new shielding design**), or **Create Design** when the unit has none.
2. On the **Design** tab fill in **Design Name** (required), **Revision**, **Design Type**, **Status** and **Designer**.
3. Choose the **Calculation Method**:
   - **NCRP 147 Radiographic**: enter **Workload Distribution**, **Patients per Week**, **Workload per Patient**, **Beam kVp** and, optionally, **Tube Output at 1 m**. **Total weekly workload** is shown below.
   - **NCRP 147 CT**: enter head and body **Procedures per Week**, **DLP per Procedure**, **Scanned With and Without Contrast (%)** and **CT kVp (transmission fits)**.
   - **Nuclear Medicine (TG-108 method)**: the workload is entered on each source location on the **Floorplan** tab. Optionally tick **Also limit uncontrolled areas to 0.02 mSv in any one hour**.
   - **Outside design (no calculation)**: record **Outside Designer**, **Company** and **Design Report**. For each barrier enter the **Specified** and **Required** shielding the outside designer gave. Olympus calculates nothing.
4. Add barriers (see below), then choose **Create Design** (or **Save Changes** when editing). **Cancel** discards changes. In view mode use **Edit** to change the design and **Close** to leave.

## Draw the floorplan

Use the **Floorplan** tab. The hint line under the toolbar changes with the tool.

1. Choose **Source** and click to place the floorplan source (click an existing one to move it). Each source has a **Kind**: x-ray tube, CT isocentre or NM source location.
2. Choose **Barrier**, **Door** or **Window** and drag to draw. Hold Shift for horizontal or vertical lines; ends snap to other walls. Doors and windows are calculated like any barrier and are only drawn differently.
3. Choose **Area** and drag a rectangle over the room beyond each barrier. Set **Room name**, **Occupancy T** and **Area type** (controlled or uncontrolled sets the **Design Goal**).
4. Select a barrier to set its **Type**, **Material**, **Thickness**, **Use factor U**, **Preshielding** or **Secondary kerma**. Under **Sources**, untick floorplan sources that cannot irradiate it; the barrier shows **All sources (n)** or **k of n sources**.
5. **Symbols** inserts doors, windows, equipment, furniture or people; **Text** and **Image** add a text box or picture. Symbols are annotations and do not change the calculation. For NM, select a symbol and use **Use as source location** so its source moves with it (**Unlink** undoes this).
6. **Select**, **Pan**, **Fit**, **Grid** (grid lines, snap size, opacity) and **Export PNG** help with layout. **Occupied point beyond barrier (m)** defaults to 0.3 m.

Imported drawing: on the **Design** tab, **Import Image** loads a picture and **Import PDF** loads a page of a PDF (use the page arrows for multi-page files); **Remove Image** clears it. Then use **Set Scale**: click two points a known distance apart, type the **Real distance** (for example 3.5 m, 350 cm or 12' 6"), and choose **Apply**. The drawing and everything traced on it resize together; symbols keep their real size. You can also enter the **Real width of the drawing (m)** and **Opacity**.

## Review barriers and required thickness

On the **Design** tab, **Barriers** lists each barrier with its type (primary or secondary), adjacent area, material, distance **d (m)**, occupancy **T**, use factor **U**, design goal **P**, preshielding, **EXISTING** and **ADDITIONAL** shielding. Hover a calculated value to see the working. Rows from walls drawn on the floorplan show a ruler icon: edit those on the **Floorplan** tab. Use **Add Barrier** for a barrier that is not drawn, or the remove button to delete a row. **Reload Constants** re-reads the constants file after it has been edited.

## Produce the shielding report

Select a design and choose **Export PDF** (or **Generate Report** inside the editor). Choose where to save the PDF. A toast confirms the location.

## Start a shielding verification

1. Select a design that has barriers. In **VERIFICATIONS**, choose the new button (**Start a new shielding verification**).
2. In the **New shielding verification** dialog check the site, unit, design and barrier count, set the date (required) and **Surveyor** (your name by default), then choose **Start verification**.
3. The editor opens. Nothing is saved until you save in the editor.

Existing verifications are listed with their result; select one and use Open or Delete. A signed verification cannot be deleted; amend it instead.

## Record the setup

On the **Setup** tab:

1. Set the date, **Surveyor**, **Verification method** (**Check source** or **X-ray beam**), **Reading unit**, **Detection mode**, **Background**, **Open-reading tolerance (%)** and **Pass at (% of specified Pb-eq)** (default 90).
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

1. **Save Draft** (Ctrl+S) saves without completing and can be done at any time.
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
