# Dosimetry

Dosimetry holds patient dose reports for every site, filed by site. Each report records the patient, the exam, the units used and a worksheet that calculates the dose as you type. The working is saved with the report and printed in the PDF.

## Who can see it

The page is in the sidebar group RADIATION SAFETY and is shown to Administrator and Physicist accounts only. Client accounts never see this page. They can read the site's dose reports, read-only, in the [Client Report Viewer](client-report-viewer.md) through its site drop-down.

## Find a report

1. Open **Dosimetry**. The header says **Dosimetry** with a short line under it, and the scope box beside the title shows **All sites**: the list holds every site's reports. Choose a site in the box to see only that site's reports; choose **All sites** to go back.
2. The filter bar under the header narrows the list:
   - Type in **Search MRN, patient, exam or site** (Ctrl+F). The list follows when you pause typing.
   - Click a chip to show only those reports: **Above notification level**, **Fetal dose** and **This year** (each with its count), or choose one **Exam type**. **Clear all** turns them all off. The count at the end says how many reports are shown ("3 of 64 reports").
   - The view switch on the right: **List** (the default), **Levels** (each report against the practice's notification levels), **Timeline** (each report on its exam date) and **Dose Monitoring**. The chart shows above the list only in Levels and Timeline; reports the filters leave out are dimmed on it. A thin line runs under the bar while the reports are read.
3. The list is grouped by exam month, newest first, with the columns **Site**, **Patient**, **MRN**, **Exam type**, **Result** and **Level**. To keep patients private on a shared screen, the list shows only the patient's initials and the last four characters of the MRN; the panel on the right shows them in full. **Level** is a pill: **Above level**, **Below level** or **No level set** (point at it to see the level, for example "Above 1 Gy"). If nothing matches, click **Clear Filters**.
4. The page keeps your place: go to another page and come back, and the scope, filters, view and selected report are as you left them. The list is read again when you come back, so reports added elsewhere meanwhile are there. Beside the list title, a small note says how fresh the list is: **Updating…** while it is read again, then **Updated just now** (later **Updated 5 min ago**). Reload is in the header's **⋯** menu (F5).
5. Select a row to read it in the panel on the right. It shows the **Patient**, **MRN**, **Date of birth**, **Exam date**, **Result**, **Exam type**, **Method**, **Site**, **Units** and **Physicist**, then **RESULTS**, **VALUES USED**, **CALCULATION** and **NOTES**.
6. Press Enter on a row, or choose **Open in Site Workspace** in the row's right-click menu or the panel's **⋯** menu, to open the report's site in the [Site Workspace](site-workspace.md) on its Dosimetry tab with the report selected. **Back to Dosimetry · All sites** there brings you back to the list as you left it. You can add, edit and duplicate the site's reports there too, in the same editor.

## Add a report

1. Click **New Dose Report** in the header (Ctrl+N). If the page shows **All sites**, choose the **Site** first at the top of the editor; its units are then listed under Units used.
2. Under PATIENT enter **MRN** (required), and optionally **Date of birth** (pick it from the calendar, or type it as yyyy-mm-dd) and **Name**.
3. Under EXAM choose **Exam type**: Radiography, Fluoroscopy, CT or Fetal dose. Pick **Exam date** from the calendar (or type it as yyyy-mm-dd), choose the **Method** and check **Physicist** (filled with your name).
4. Under UNITS USED tick the units at the site that were used.
5. Add **Notes** if useful (clinical question, assumptions, recommendations). For a report above a notification level, write what happens next for the patient in **Follow-up plan**; it shows in the panel and prints on the PDF.
6. Fill in the WORKSHEET. Fields marked * are required. The RESULT section updates as you type and shows the step-by-step working.
7. Click **Save Report** (top right, or press Ctrl+S).

The editor's header shows where you came from (**Dosimetry · site name**, click it or press Esc to go back), the title with a **New** or **Saved** pill, and a line that says "Not saved yet", "No unsaved changes" or "Unsaved changes". Going back with unsaved changes asks "Discard your unsaved changes?": **Keep Editing** returns to the report, **Discard** leaves without saving. A problem that stops the save shows in red under the title and under the field it is about.

Worksheets by exam type:

- Radiography: tube output x mAs, corrected for distance and backscatter (entrance surface dose, with an option for several exposures).
- Fluoroscopy: air kerma rate x screening time, or from the unit's reference air kerma (Ka,r). Gives an estimated skin dose.
- CT: CTDIvol x scan length gives dose-length product. Body region adds effective dose and CTDI phantom with AP and lateral size adds the size-specific dose estimate. When a ticked unit has CT clinical protocols, choose one under **Protocol** to compare the CTDIvol with its reference (the ACR value when the protocol is mapped, else its practice level): a pill says **Within reference**, **Above reference** or **Over pass/fail**. The protocol is not saved with the report.
- Fetal dose: CT with the fetus in the scanned range, entrance dose x depth-dose fraction, or a value you enter from another method.

Changing the exam type or method keeps any value that is still on the new worksheet.

## Edit, export or delete a report

The panel on the right has one row of actions at the top. A report above a notification level with no follow-up plan shows **Add Follow-up Plan** first; it opens the editor.

1. **Export PDF…** saves the report as a PDF; choose where to save it.
2. **Edit** (F2) opens the report in the editor. Click **Save Report**.
3. **⋯** holds **Duplicate Report** (a new report with the same values and today's exam date), **Open in Site Workspace** and **Delete Report…**. Delete asks first; after **Delete** a message offers **Undo** for 10 seconds. The Delete key also deletes the selected report.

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
| No dose reports for this site yet / No dose reports yet | The site (or every site) has none. | Click **New Dose Report**. |
| Choose the site the exam was performed at. | A new report started in All sites has no site yet. | Choose the **Site** at the top of the editor. |
| No dose reports match these filters | The search or chips hide every report. | Click **Clear Filters**. |
| Report added / Report saved / Report deleted | Done. | None. |
| Report saved to {path} | PDF exported. | None. |
| Could not export the report / load the reports / save the report: … | A file or database error. | Check the folder is writable, then try again. |

## Related pages

- [Client Report Viewer](client-report-viewer.md) — where clients read dose reports.
- [Equipment Manager](equipment-manager.md) — the units used in reports.
- [Test Equipment](test-equipment.md) — instruments whose output you measure for the worksheet.
