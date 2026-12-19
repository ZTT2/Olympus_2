using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using FellowOakDicom;
using Olympus_2.Services.Assistant;

namespace Olympus_2.Services.Privacy;

/// <summary>What the patient-detail scan made of a file (B3.29).</summary>
public enum PatientDetailOutcome
{
    /// <summary>Read, and no patient detail was found.</summary>
    Clean,

    /// <summary>Patient details were found: the person chooses before the file is attached.</summary>
    Found,

    /// <summary>Olympus could not read the file's text here (a picture, a scan, a spreadsheet): it is attached as before.</summary>
    NotRead
}

/// <summary>One kind of patient detail found, and on which page (0: the file has no pages, or Claude did not say).</summary>
public sealed record PatientDetailFinding(string Kind, int Page);

/// <summary>
/// The patient-detail scan of one file (B3.29): the outcome, what was found and where, whether Olympus can make a redacted copy, and
/// a note for the person (why a file was not read).
/// </summary>
public sealed record PatientDetailScanResult(string FileName, PatientDetailOutcome Outcome, IReadOnlyList<PatientDetailFinding> Findings,
    bool CanRedact, string? Note = null)
{
    /// <summary>"Patient name and MRN (page 1), date of birth (page 2)", or the note.</summary>
    public string Summary => Findings.Count == 0
        ? Note ?? string.Empty
        : string.Join(", ", Findings.GroupBy(f => f.Page).OrderBy(g => g.Key).Select(g =>
        {
            var kinds = g.Select(f => f.Kind).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var first = char.ToUpperInvariant(kinds[0][0]) + kinds[0][1..];
            var text = kinds.Count == 1 ? first : string.Join(", ", kinds.Take(kinds.Count - 1).Select((k, i) => i == 0 ? first : k)) + " and " + kinds[^1];
            return g.Key > 0 ? $"{text} (page {g.Key})" : text;
        }));
}

/// <summary>
/// The patient-detail scan of a file before it is attached to a record (B3.29, b2 #23): attachments sync to the practice server, so a
/// service report or screenshot that names a patient is caught first. Runs on this computer only and sends nothing: PDF text
/// (PDFium), plain text, Word documents and DICOM headers are read; the labels are those the Claude privacy scrub cuts
/// (<see cref="AssistantPrivacy.LabelledIdentifiers"/>: patient name or ID, MRN, date of birth, accession, NHS or social security
/// number). Pictures and scanned PDFs have no text Olympus can read here (there is no OCR); a picture is checked only when an
/// administrator let the Claude assistant do it (<see cref="PatientDetailAssistant"/>). Never changes or drops a file by itself.
/// </summary>
public static class PatientDetailScan
{
    /// <summary>The most PDF pages read.</summary>
    public const int MaxPages = 60;

    private static readonly string[] TextTypes = ["txt", "md", "csv"];

    /// <summary>True for a file the scan reads as plain text (and can redact).</summary>
    public static bool IsPlainText(string fileName) => TextTypes.Contains(Extension(fileName), StringComparer.OrdinalIgnoreCase);

    /// <summary>True for a picture (by its extension).</summary>
    public static bool IsPicture(string fileName) => AttachableFileTypes.Images.Contains(Extension(fileName), StringComparer.OrdinalIgnoreCase);

    private static string Extension(string fileName) => Path.GetExtension(fileName).TrimStart('.');

    /// <summary>The patient details labelled in <paramref name="text"/>, one per kind, on page <paramref name="page"/>.</summary>
    public static IReadOnlyList<PatientDetailFinding> FindInText(string? text, int page = 0) =>
        AssistantPrivacy.LabelledIdentifiers(text).Select(m => KindOf(m.Label)).Distinct().Select(k => new PatientDetailFinding(k, page)).ToList();

    /// <summary>The label as one name: "Pt. name" and "patient's name" are both "patient name".</summary>
    internal static string KindOf(string label)
    {
        var l = new string(label.ToLowerInvariant().Where(char.IsLetter).ToArray());
        return l switch
        {
            _ when l.StartsWith("mrn", StringComparison.Ordinal) || l.StartsWith("medicalrecord", StringComparison.Ordinal) => "MRN",
            _ when l.Contains("birth", StringComparison.Ordinal) || l is "dob" => "date of birth",
            _ when l.StartsWith("accession", StringComparison.Ordinal) => "accession number",
            _ when l.StartsWith("nhs", StringComparison.Ordinal) => "NHS number",
            _ when l.StartsWith("ssn", StringComparison.Ordinal) || l.StartsWith("socialsecurity", StringComparison.Ordinal) => "social security number",
            _ when l.EndsWith("id", StringComparison.Ordinal) || l.EndsWith("no", StringComparison.Ordinal) || l.EndsWith("number", StringComparison.Ordinal) => "patient ID",
            _ => "patient name"
        };
    }

    /// <summary>Scans a file's bytes on this computer (no network). A file that can't be read is <see cref="PatientDetailOutcome.NotRead"/>.</summary>
    public static PatientDetailScanResult Scan(string fileName, byte[] data)
    {
        var ext = Extension(fileName).ToLowerInvariant();
        try
        {
            switch (ext)
            {
                case "pdf":
                {
                    var pages = PdfText.PageTexts(data, MaxPages, out var count);
                    if (pages.All(string.IsNullOrWhiteSpace))
                        return new(fileName, PatientDetailOutcome.NotRead, [], false, "Not checked for patient details: a scanned PDF has no text Olympus can read.");
                    var found = pages.SelectMany((text, i) => FindInText(text, i + 1)).ToList();
                    var note = count > MaxPages ? $"Only the first {MaxPages} of {count} pages were checked." : null;
                    return Result(fileName, found, canRedact: true, note);
                }
                case "txt" or "md" or "csv":
                    return Result(fileName, FindInText(Encoding.UTF8.GetString(data)), canRedact: true);
                case "docx":
                {
                    using var stream = new MemoryStream(data);
                    return Result(fileName, FindInText(DocxReader.Read(stream).PlainText), canRedact: false);
                }
                case "dcm":
                    return Result(fileName, DicomFindings(data), canRedact: true,
                        "A redacted copy clears the patient fields of the header; text burned into the image itself stays.");
                default:
                    return new(fileName, PatientDetailOutcome.NotRead, [], false,
                        IsPicture(fileName) ? "Not checked for patient details: Olympus can't read text in pictures." : null);
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return new(fileName, PatientDetailOutcome.NotRead, [], false, "Not checked for patient details: Olympus could not read the file.");
        }
    }

    private static PatientDetailScanResult Result(string fileName, IReadOnlyList<PatientDetailFinding> found, bool canRedact, string? note = null) =>
        found.Count == 0
            ? new(fileName, PatientDetailOutcome.Clean, [], false, null)
            : new(fileName, PatientDetailOutcome.Found, found, canRedact, note);

    /// <summary>The patient fields a DICOM header fills (name, ID, date of birth, accession), unless they read as anonymised.</summary>
    internal static IReadOnlyList<PatientDetailFinding> DicomFindings(byte[] data)
    {
        using var stream = new MemoryStream(data);
        var dataset = DicomFile.Open(stream, FileReadOption.SkipLargeTags).Dataset;
        var found = new List<PatientDetailFinding>();
        void Check(DicomTag tag, string kind)
        {
            var value = dataset.TryGetString(tag, out var text) ? text : null;
            if (!string.IsNullOrWhiteSpace(value) && !IsPlaceholder(value)) found.Add(new PatientDetailFinding(kind, 0));
        }

        Check(DicomTag.PatientName, "patient name");
        Check(DicomTag.PatientID, "patient ID");
        Check(DicomTag.PatientBirthDate, "date of birth");
        Check(DicomTag.AccessionNumber, "accession number");
        return found;
    }

    /// <summary>A phantom or anonymised header value ("ANON", "PHANTOM", "Anonymized", "QA").</summary>
    private static bool IsPlaceholder(string value) =>
        value.ToUpperInvariant().Split(['^', ' ', '_', '-'], StringSplitOptions.RemoveEmptyEntries)
            .All(p => p is "ANON" or "ANONYMOUS" or "ANONYMIZED" or "ANONYMISED" or "QA" or "TEST" or "WATER" or "ACR" ||
                      p.StartsWith("PHANTOM", StringComparison.Ordinal) || p.StartsWith("ANON", StringComparison.Ordinal));
}
