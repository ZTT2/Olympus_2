# Client Report Viewer

The Client Report Viewer lets you look at your sites, their units, completed test results, reports, shielding designs, saved images and dosimetry reports. It is read-only.

## Who can see it
- Everyone. Client accounts start on this page.
- Client accounts see only the sites assigned to them ("Sites this client can view" in the [Admin](admin.md) page), and only completed tests. Drafts are never shown.
- Administrators and physicists see every site here, so they can check what a client sees. The page then says "You're seeing every site. Client accounts see only the sites assigned to them on the Admin page."
- Nothing can be added, edited, signed or deleted on this page.

## Find your site
1. When you open the page, you see a card for each site you can see, with its photo, name, address and number of units. The line above the cards says how many sites you can see: "Showing the site assigned to your account." or "Showing the n sites assigned to your account."
2. Use the filter box ("Filter sites by name, shortcode or state") or the states drop-down ("All states"; tooltip "Show the sites of one state") if the list is long. The reload button (tooltip "Reload (F5)") refreshes the list. If nothing matches, click **Clear Filter**.
3. Click a site card. The site band at the top shows its photo, a **SITE** drop-down (tooltip "Change site") to jump to another site, and its **Address**, **Contact**, **Facility** and **Phone**. Click **Site details** to see **Shortcode**, **Site test status**, **Primary physicist** and the **UNITS AT SITE** count by type.
4. Click **Contacts** (tooltip "See every contact for this site") to see all contacts for the site.
5. Click **All Sites** (tooltip "Back to the list of sites") to return to the cards.

## Look at a unit's details and results
1. Make sure the drop-down above the Units pane says **Units**.
2. In the **Units** pane, filter by "modality, make, model or serial" if you like, then click a unit.
3. In **Unit Details**, use the tabs:
   - **Details**: make, model, **Serial no.**, **Model no.**, **Local ID**, **Room**, **Department**, **Primary physicist**, **Last tested**, **Status**, **Next due**, **Test interval** and **NOTES**.
   - **Test Results**: the unit's completed tests. Select one and click **Open** to read the results, or open the **...** button ("More actions for the selected test") and choose **View report** or **Export PDF…**.
   - **Performance**: how the unit's results change over time, with a **Results over time** chart for the test you pick and a **RESULTS BY TEST** table.
   - **Reference Comparisons**: compares this unit with other units of the same make and model. Results flagged "Unusual for this model" are 2 or more standard deviations from the model average.
   - **Shielding Designs**: see below.
   - **Reports**: see below.
   - **Images**: see below.

## View a shielding design
1. Select a unit and open **Shielding Designs**.
2. Select a design in the list (Design, Revision, Type, Status, Updated).
3. Click **View Design Report** (tooltip "Show the design's report (barriers, workload and floorplan)").

## View a report
1. Select a unit and open **Reports**. These are files your physicist attached to the unit, such as an annual survey or service report. The list shows Date, Report, Type and File.
2. Select one and click **View Report** (tooltip "Open the report in the viewer").

## View saved images
1. Select a unit and open **Images**.
2. Select a series, then click **Open** to view it, **Compare with baseline** to see it next to the baseline, or **Download DICOM (ZIP)** to save the files (downloads by client accounts are logged).
3. You will not see buttons to add, edit or delete images. If the tab says no images have been shared, ask your physicist.

## View dosimetry reports
1. Change the drop-down above the Units pane from **Units** to **Dose reports**.
2. Select a report in the list. Each entry shows the exam, the patient and a result summary.
3. The **Dose Report** panel shows its details. Click **Export PDF** to save a copy.

## Messages and problems
| Message | What it means | What to do |
|---|---|---|
| No sites have been assigned to your account yet. Please contact your medical physicist. | Your account is not linked to any site. | Ask your physicist or an administrator to assign your sites. |
| No sites yet | There is nothing for you to see. | Same as above. |
| Select a unit / Select a unit to see its tests / reports / images / shielding designs | No unit is selected. | Click a unit. |
| No sites match the filter | The filter or state matches no site. | Click **Clear Filter**. |
| No completed tests have been recorded for this unit. | There are no Complete tests yet. | Nothing to do; ask your physicist. |
| No reports yet | No report files are attached. | Nothing to do. |
| No images have been shared for this unit yet. | Your physicist has not shared images. | Nothing to do. |
| No shielding designs for this unit | None exist for this unit. | Nothing to do. |
| No dose reports for this site / Select a report to see it | The site has no dose reports, or none is selected. | Pick a report from the list. |
| This unit isn't linked to a reference model. … | The unit cannot be compared with its make and model. | Ask your physicist. |

## Related pages
- [Equipment Manager](equipment-manager.md) — the editable version used by your physicist to manage sites and units.
- [Dosimetry](dosimetry.md) — where dose reports are created.
- [Shielding](shielding.md) — where shielding designs are created.
- [Settings](settings.md) — your account and display options.
- [Guide index](README.md) — signing in and an overview.
