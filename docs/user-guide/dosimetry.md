# Dosimetry

Dosimetry holds patient dose reports for a site. Each report records the patient, the exam, the units used and a worksheet that calculates the dose as you type. The working is saved with the report and printed in the PDF.

## Who can see it

The page is in the sidebar group RADIATION SAFETY and is shown to Administrator and Physicist accounts only. Client accounts never see this page. They can read the site's dose reports, read-only, in the [Client Report Viewer](client-report-viewer.md) through its site drop-down.

## Find a report

1. Open **Dosimetry** and choose a site in the **Choose a site** drop-down. Reports are filed by site. The information button beside the title explains this.
2. The line in the header says how many reports are shown ("n shown").
3. Type in **Filter by MRN, name or exam** to narrow the list. The list is grouped by exam type and exam date, with the columns **Patient**, **Result** and **Physicist**. If nothing matches, click **Clear Filter**. The reload button (F5) reloads the list.
4. The page keeps your place: go to another page and come back, and the site, filter, tile and selected report are as you left them. The list is read again when you come back, so reports added elsewhere meanwhile are there. Beside the report count, a small note says how fresh the list is: **Updating…** while it is read again, then **Updated just now** (later **Updated 5 min ago**).
5. Select a row to read it in the panel on the right. It shows the **Patient**, **MRN**, **Date of birth**, **Exam date**, **Result**, **Exam type**, **Method**, **Site**, **Units** and **Physicist**, then **RESULTS**, **VALUES USED**, **CALCULATION** and **NOTES**.

## Add a report

1. Choose the site and click **Add Report** (tooltip "New dose report (Ctrl+N)").
2. Under PATIENT enter **MRN** (required), and optionally **Date of birth** (pick it from the calendar, or type it as yyyy-mm-dd) and **Name**.
3. Under EXAM choose **Exam type**: Radiography, Fluoroscopy, CT or Fetal dose. Pick **Exam date** from the calendar (or type it as yyyy-mm-dd), choose the **Method** and check **Physicist** (filled with your name).
4. Under UNITS USED tick the units at the site that were used.
5. Add **Notes** if useful (clinical question, assumptions, recommendations).
6. Fill in the WORKSHEET. Fields marked * are required. The RESULT section updates as you type and shows the step-by-step working.
7. Click **Save Report** (top right, or press Ctrl+S).

The editor's header shows where you came from (**Dosimetry · site name**, click it or press Esc to go back), the title with a **New** or **Saved** pill, and a line that says "Not saved yet", "No unsaved changes" or "Unsaved changes". Going back with unsaved changes asks "Discard your unsaved changes?": **Keep Editing** returns to the report, **Discard** leaves without saving. A problem that stops the save shows in red under the title and under the field it is about.

Worksheets by exam type:

- Radiography: tube output x mAs, corrected for distance and backscatter (entrance surface dose, with an option for several exposures).
- Fluoroscopy: air kerma rate x screening time, or from the unit's reference air kerma (Ka,r). Gives an estimated skin dose.
- CT: CTDIvol x scan length gives dose-length product. Body region adds effective dose and CTDI phantom with AP and lateral size adds the size-specific dose estimate.
- Fetal dose: CT with the fetus in the scanned range, entrance dose x depth-dose fraction, or a value you enter from another method.

Changing the exam type or method keeps any value that is still on the new worksheet.

## Edit, export or delete a report

1. Select the report, then click **Edit** (tooltip "Edit the selected report (F2)") in the panel on the right. Double-clicking the row also opens it. Click **Save Report**.
2. Click **Export PDF…** in the same panel and choose where to save it.
3. To delete, click the trash button in the header (tooltip "Delete the selected report (Delete)") and confirm with **Delete**. This cannot be undone.

The patient MRN and name are never written to the audit trail; only the exam facts are.

## Messages and problems

| Message | What it means | What to do |
|---|---|---|
| Enter the patient's MRN. | MRN is empty. | Enter it. |
| The MRN is too long (32 characters at most). | MRN exceeds 32 characters. | Shorten it. |
| Required: Exam date | Exam date is empty. | Pick the date. |
| The exam date is in the future. | Date is after tomorrow. | Correct it. |
| That is not a date. Type it as yyyy-mm-dd or pick it from the calendar. | A typed date could not be read. | Pick the date from the calendar, or clear the box. |
| The date of birth is after the exam date. | Dates are inconsistent. | Correct one of them. |
| Enter the {field}. | A required worksheet value is missing. | Fill in the field. |
| The calculation isn't complete. | The worksheet cannot give a result yet. | Complete every field marked *. |
| This site has no units recorded. | No units to tick. | Add units in the Equipment Manager. |
| No dose reports for this site yet | The site has none. | Click **Add Report**. |
| Choose a site to see its dose reports | No site is chosen. | Pick a site. |
| Report added / Report saved / Report deleted | Done. | None. |
| Report saved to {path} | PDF exported. | None. |
| Could not export the report / load the reports / save the report: … | A file or database error. | Check the folder is writable, then try again. |

## Related pages

- [Client Report Viewer](client-report-viewer.md) — where clients read dose reports.
- [Equipment Manager](equipment-manager.md) — the units used in reports.
- [Test Equipment](test-equipment.md) — instruments whose output you measure for the worksheet.
