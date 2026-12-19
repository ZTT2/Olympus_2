using System;
using System.Collections.Generic;
using System.Globalization;
using Olympus_2.Models.Dosimetry;

namespace Olympus_2.Services;

/// <summary>
/// The fetal dose letter (DOS.01): a fetal dose report as a letter for the referring physician or for the patient, filled from the
/// report with the letters block (#9) and edited before it is saved as a PDF or copied. The dose context follows ICRP Publication 84.
/// Pure.
/// </summary>
public static class FetalDoseLetters
{
    public const string Physician = "Physician", Patient = "Patient";

    public static IReadOnlyList<string> Audiences { get; } = new[] { Physician, Patient };

    private const string PhysicianTemplate =
        "Dear Doctor,\n\n" +
        "Re: {patient}[[, date of birth {dob}]], MRN {mrn}\n\n" +
        "Your patient had a {exam} examination on {examDate}[[ at {site}]] while pregnant. We estimated the dose to the embryo or fetus " +
        "from the exam's recorded technique.\n\n" +
        "Estimated fetal dose: {dose} mGy[[ ({method})]].\n\n" +
        "{context}\n\n" +
        "[[{notes}\n\n]]" +
        "The method, the values used and the calculation are in the attached dose report. Please contact us with any questions.\n\n" +
        "Yours sincerely,\n\n{physicist}\nMedical physicist";

    private const string PatientTemplate =
        "Dear {patient},\n\n" +
        "You had a {exam} examination on {examDate}[[ at {site}]] while pregnant. A medical physicist estimated the radiation dose " +
        "to your baby from the details of the exam.\n\n" +
        "The estimated dose to your baby is {dose} mGy (milligray).\n\n" +
        "{context}\n\n" +
        "Please talk to your doctor if you have questions. Your doctor has the full report.\n\n" +
        "Yours sincerely,\n\n{physicist}\nMedical physicist";

    /// <summary>The fetal dose of a report in mGy, or null.</summary>
    public static double? DoseOf(DoseReport report) =>
        report.Results.TryGetValue(DoseWorksheet.FetalDose, out var v) ? v : null;

    /// <summary>The dose context for an audience (ICRP 84): below 50 mGy, 50 to below 100 mGy, 100 mGy or more.</summary>
    public static string Context(double doseMgy, string audience) => audience == Patient
        ? doseMgy < 50
            ? "At this dose, radiation is not expected to cause birth defects, growth problems or pregnancy loss. The risk is very small compared with the natural risks of every pregnancy."
            : doseMgy < 100
                ? "At this dose, the risk to your baby is small. Your doctor and the physicist will talk with you about what it means for you."
                : "At this dose, the effects depend on the stage of pregnancy and the dose. Your doctor and the physicist will talk with you about a detailed assessment."
        : doseMgy < 50
            ? "Below 50 mGy, no increase in malformations, growth restriction or pregnancy loss is expected (ICRP Publication 84; ACR–SPR practice parameter)."
            : doseMgy < 100
                ? "Between 50 and 100 mGy, the risk is small; ICRP Publication 84 states that termination of pregnancy is not justified on radiation risk below 100 mGy. A risk assessment by the physicist follows."
                : "At 100 mGy or more, effects depend on gestational age and dose (ICRP Publication 84). A detailed, individual risk assessment is needed.";

    private const string ReferenceTemplate =
        "Dear Colleague,\n\n" +
        "Re: your fetal dose request, your reference {reference}\n\n" +
        "The {exam} examination on {examDate}[[ at {site}]] gave an estimated dose to the embryo or fetus of {dose} mGy[[ ({method})]].\n\n" +
        "{context}\n\n" +
        "Please match this letter to your patient by your reference. Contact us with any questions.\n\n" +
        "Yours sincerely,\n\n{physicist}\nMedical physicist";

    /// <summary>
    /// The letter that goes back to a site while the practice keeps patient details off the sync server (D-NEW-B3G2a): only the site's reference,
    /// the exam date, the dose and its context; no name, MRN, date of birth or notes. Null when the report has no fetal dose result.
    /// </summary>
    public static LetterDraft? ForReference(DoseReport report, string? siteName, string reference)
    {
        if (DoseOf(report) is not { } dose) return null;
        var values = new Dictionary<string, string?>
        {
            ["reference"] = reference,
            ["exam"] = report.Method is { } m && m.Contains("CT", StringComparison.Ordinal) ? "CT" : "X-ray",
            ["examDate"] = report.ExamDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["site"] = siteName,
            ["dose"] = DoseWorksheet.F(dose),
            ["method"] = report.Method,
            ["context"] = Context(dose, Physician),
            ["physicist"] = report.Physicist ?? "Medical physicist",
        };
        return new LetterDraft("The site", null, $"Estimated fetal dose – your reference {reference}", LetterDrafts.Fill(ReferenceTemplate, values));
    }

    /// <summary>The draft for an audience; null when the report has no fetal dose result.</summary>
    public static LetterDraft? Draft(DoseReport report, string? siteName, string audience)
    {
        if (DoseOf(report) is not { } dose) return null;
        var patient = string.IsNullOrWhiteSpace(report.PatientName) ? $"MRN {report.PatientMrn}" : report.PatientName;
        var values = new Dictionary<string, string?>
        {
            ["patient"] = patient,
            ["dob"] = report.PatientDob?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["mrn"] = report.PatientMrn,
            ["exam"] = report.Method is { } m && m.Contains("CT", StringComparison.Ordinal) ? "CT" : "X-ray",
            ["examDate"] = report.ExamDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["site"] = siteName,
            ["dose"] = DoseWorksheet.F(dose),
            ["method"] = report.Method,
            ["context"] = Context(dose, audience),
            ["notes"] = report.Notes?.Trim(),
            ["physicist"] = report.Physicist ?? "Medical physicist",
        };
        var body = LetterDrafts.Fill(audience == Patient ? PatientTemplate : PhysicianTemplate, values);
        var to = audience == Patient ? patient : "Referring physician";
        return new LetterDraft(to, null, $"Estimated fetal dose – {patient}, exam {values["examDate"]}", body);
    }
}
