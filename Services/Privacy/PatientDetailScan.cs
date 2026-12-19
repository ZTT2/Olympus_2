using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using FellowOakDicom;
using Olympus_2.Models;
using Olympus_2.Services.Dicom;

namespace Olympus_2.Services.Privacy;

/// <summary>What the patient-detail scan made of a file (B3.29).</summary>
public enum PatientDetailOutcome
{
    /// <summary>Read, and no patient detail was found.</summary>
    Clean,

    /// <summary>Patient details were found (in the file or its name): the person chooses before the file is attached.</summary>
    Found,

    /// <summary>Olympus could not read the file's text here (a picture, a scan, a spreadsheet): it is attached as before.</summary>
    NotRead
}

/// <summary>One kind of patient detail found, and where: a page (from 1), 0 for the file's text, <see cref="InFileName"/> for its name.</summary>
public sealed record PatientDetailFinding(string Kind, int Page)
{
    public const int InFileName = -1;
}

/// <summary>
/// The patient-detail scan of one file (B3.29): the outcome, what was found and where, whether Olympus can make a redacted copy, and
/// a note for the person (only part of the file was checked, some pages have no text, why a file was not read).
/// </summary>
public sealed record PatientDetailScanResult(string FileName, PatientDetailOutcome Outcome, IReadOnlyList<PatientDetailFinding> Findings,
    bool CanRedact, string? Note = null)
{
    /// <summary>A DICOM header's patient name and ID (kept in memory only), so a name typed for the file is checked against them too.</summary>
    public string? HeaderPatientName { get; init; }

    public string? HeaderPatientId { get; init; }

    /// <summary>True when the file name itself holds a patient detail (the copy and the original are renamed).</summary>
    public bool NameHasIdentifier => Findings.Any(f => f.Page == PatientDetailFinding.InFileName);

    /// <summary>True when the file's content holds patient details (not only its name).</summary>
    public bool ContentHasIdentifier => Findings.Any(f => f.Page != PatientDetailFinding.InFileName);

    /// <summary>"Patient name and MRN (page 1), date of birth (page 2), patient name in the file name", or the note.</summary>
    public string Summary
    {
        get
        {
            if (Findings.Count == 0) return Note ?? string.Empty;
            var text = string.Join(", ", Findings.GroupBy(f => f.Page).OrderBy(g => g.Key == PatientDetailFinding.InFileName ? int.MaxValue : g.Key).Select(g =>
            {
                var kinds = g.Select(f => f.Kind).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                var list = kinds.Count == 1 ? kinds[0] : string.Join(", ", kinds.Take(kinds.Count - 1)) + " and " + kinds[^1];
                return g.Key switch
                {
                    PatientDetailFinding.InFileName => $"{list} in the file name",
                    > 0 => $"{list} (page {g.Key})",
                    _ => list
                };
            }));
            return char.ToUpperInvariant(text[0]) + text[1..];
        }
    }
}

/// <summary>
/// The patient-detail scan of a file before it is attached to a record (B3.29, b2 #23): attachments sync to the practice server, so a
/// service report or screenshot that names a patient is caught first. Runs on this computer only and sends nothing: PDF text (PDFium),
/// plain text and csv/tsv tables (<see cref="PatientTextFile"/>), Word documents (body, headers, footers, comments, notes, text boxes
/// and deleted text) and DICOM headers are read for the patient labels (<see cref="PatientLabels"/>), and the file name too. Pictures and
/// scanned PDFs have no text Olympus can read here (there is no OCR); a picture is checked only when an administrator let the Claude
/// assistant do it (<see cref="PatientDetailAssistant"/>). Never changes or drops a file by itself.
/// </summary>
public static partial class PatientDetailScan
{
    /// <summary>The most PDF pages read (and redacted).</summary>
    public const int MaxPages = 60;

    /// <summary>Documents the scan can't read: they are attached with a "not checked" note.</summary>
    private static readonly string[] UnreadDocuments = ["xls", "xlsx", "doc", "rtf", "ppt", "pptx"];

    /// <summary>True for a picture (by its extension).</summary>
    public static bool IsPicture(string fileName) => AttachableFileTypes.Images.Contains(Extension(fileName), StringComparer.OrdinalIgnoreCase);

    private static string Extension(string fileName) => Path.GetExtension(fileName).TrimStart('.').ToLowerInvariant();

    /// <summary>True for a DICOM file: by its extension, or by the "DICM" mark after the 128-byte preamble.</summary>
    public static bool IsDicom(string fileName, byte[] data) =>
        Extension(fileName) == "dcm" || data.Length > 132 && data[128] == 'D' && data[129] == 'I' && data[130] == 'C' && data[131] == 'M';

    /// <summary>The patient details labelled in <paramref name="text"/>, one per kind, on page <paramref name="page"/>.</summary>
    public static IReadOnlyList<PatientDetailFinding> FindInText(string? text, int page = 0) =>
        PatientLabels.Find(text).Select(s => s.Kind).Distinct().Select(k => new PatientDetailFinding(k, page)).ToList();

    // "DOE^JANE" (a DICOM person name) in a file name
    [GeneratedRegex(@"[A-Za-z]{2,}\^[A-Za-z]{2,}", RegexOptions.CultureInvariant)]
    private static partial Regex DicomPersonName();

    /// <summary>The patient details in a file name: a labelled value, a DICOM person name, or the DICOM header's patient name or ID.</summary>
    internal static IReadOnlyList<PatientDetailFinding> NameFindings(string fileName, string? patientName = null, string? patientId = null)
    {
        var stem = Path.GetFileNameWithoutExtension(fileName).Replace('_', ' ');
        var kinds = PatientLabels.Find(stem).Select(s => s.Kind).ToList();
        if (DicomPersonName().IsMatch(stem)) kinds.Add(PatientLabels.NameKind);
        if (DicomAnonymiser.ContainsPatientText(stem, patientName, patientId)) kinds.Add(PatientLabels.NameKind);
        return kinds.Distinct().Select(k => new PatientDetailFinding(k, PatientDetailFinding.InFileName)).ToList();
    }

    /// <summary>"attachment.pdf": the name a file whose name holds a patient detail is given by default.</summary>
    public static string NeutralName(string fileName) => "attachment" + Path.GetExtension(fileName).ToLowerInvariant();

    /// <summary>Scans a file's bytes on this computer (no network). A file that can't be read is <see cref="PatientDetailOutcome.NotRead"/>.</summary>
    public static PatientDetailScanResult Scan(string fileName, byte[] data)
    {
        var ext = Extension(fileName);
        try
        {
            if (IsDicom(fileName, data)) return ScanDicom(fileName, data);
            if (PatientTextFile.Handles(fileName))
                return Result(fileName, PatientTextFile.Kinds(fileName, PatientTextFile.Decode(data).Text).Select(k => new PatientDetailFinding(k, 0)).ToList(), true);
            switch (ext)
            {
                case "pdf":
                {
                    var pages = PdfText.PageTexts(data, MaxPages, out var count);
                    var blank = pages.Count(string.IsNullOrWhiteSpace);
                    if (blank == pages.Count) return NotRead(fileName, "Not checked for patient details: a scanned PDF has no text Olympus can read.");
                    var notes = new List<string>();
                    if (count > MaxPages) notes.Add($"Only the first {MaxPages} of {count} pages were checked.");
                    if (blank > 0) notes.Add($"{blank.Plural("page")} {(blank == 1 ? "has" : "have")} no text (a scan) and {(blank == 1 ? "was" : "were")} not checked.");
                    var found = pages.SelectMany((text, i) => FindInText(text, i + 1)).ToList();
                    return Result(fileName, found, count <= MaxPages, notes.Count > 0 ? string.Join(" ", notes) : null);
                }
                case "docx":
                    return Result(fileName, FindInText(DocxText(data)), false);
                default:
                    return NotRead(fileName, IsPicture(fileName) ? "Not checked for patient details: Olympus can't read text in pictures."
                        : UnreadDocuments.Contains(ext) ? $"Not checked for patient details: Olympus can't read .{ext} files." : null);
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return NotRead(fileName, "Not checked for patient details: Olympus could not read the file.");
        }
    }

    /// <summary>NotRead, but a name that holds a patient detail is still found (the person renames it).</summary>
    private static PatientDetailScanResult NotRead(string fileName, string? note) =>
        NameFindings(fileName) is { Count: > 0 } named
            ? new(fileName, PatientDetailOutcome.Found, named, true, note)
            : new(fileName, PatientDetailOutcome.NotRead, [], false, note);

    private static PatientDetailScanResult Result(string fileName, IReadOnlyList<PatientDetailFinding> found, bool canRedact, string? note = null,
        IReadOnlyList<PatientDetailFinding>? named = null)
    {
        var all = found.Concat(named ?? NameFindings(fileName)).ToList();
        if (all.Count == 0) return new(fileName, PatientDetailOutcome.Clean, [], false, note);
        // a copy is needed only for the content; a name alone is fixed by renaming
        return new(fileName, PatientDetailOutcome.Found, all, found.Count == 0 || canRedact, note);
    }

    private static PatientDetailScanResult ScanDicom(string fileName, byte[] data)
    {
        using var stream = new MemoryStream(data);
        var dataset = DicomFile.Open(stream, FileReadOption.SkipLargeTags).Dataset;
        var (found, name, id) = DicomFindings(dataset);
        var note = found.Count > 0 ? "A redacted copy clears the patient fields of the header; text burned into the image itself stays." : null;
        return Result(fileName, found, true, note, NameFindings(fileName, name, id)) with { HeaderPatientName = name, HeaderPatientId = id };
    }

    /// <summary>The patient details of a DICOM file's header (for tests and the re-scan of a copy).</summary>
    internal static IReadOnlyList<PatientDetailFinding> DicomFindings(byte[] data)
    {
        using var stream = new MemoryStream(data);
        return DicomFindings(DicomFile.Open(stream, FileReadOption.SkipLargeTags).Dataset).Found;
    }

    /// <summary>
    /// The patient fields a DICOM header fills (name, ID and every patient field of the anonymiser's identifying list), unless they read
    /// as a phantom or anonymised; the other identifying fields (descriptions, comments) count when they hold the patient's name or ID.
    /// </summary>
    private static (List<PatientDetailFinding> Found, string? Name, string? Id) DicomFindings(DicomDataset dataset)
    {
        string? Value(DicomTag tag) => dataset.TryGetString(tag, out var text) && !string.IsNullOrWhiteSpace(text) ? text : null;
        var name = Value(DicomTag.PatientName) is { } n && !IsPlaceholder(n) ? n : null;
        var id = Value(DicomTag.PatientID) is { } i && !IsPlaceholder(i) ? i : null;
        var found = new List<PatientDetailFinding>();
        if (name is not null) found.Add(new(PatientLabels.NameKind, 0));
        if (id is not null) found.Add(new("patient ID", 0));
        foreach (var tag in DicomAnonymiser.Identifying)
        {
            if (Value(tag) is not { } value || IsPlaceholder(value)) continue;
            var kind = tag == DicomTag.PatientBirthDate ? "date of birth"
                : tag == DicomTag.AccessionNumber ? "accession number"
                : tag == DicomTag.OtherPatientNames ? PatientLabels.NameKind
                : tag == DicomTag.OtherPatientIDsRETIRED || tag == DicomTag.AdmissionID ? "patient ID"
                : tag == DicomTag.PatientAddress ? "patient address"
                : tag == DicomTag.PatientTelephoneNumbers ? "patient telephone number"
                : DicomAnonymiser.ContainsPatientText(value, name, id) ? "patient name in another field" : null;
            if (kind is not null && found.All(f => f.Kind != kind)) found.Add(new(kind, 0));
        }

        return (found, name, id);
    }

    /// <summary>A phantom or anonymised header value ("ANON", "TEST^PHANTOM", "Anonymized", "QA").</summary>
    private static bool IsPlaceholder(string value) =>
        value.StartsWith("OLY-", StringComparison.Ordinal) ||   // the practice's own anonymised ID (DicomAnonymiser)
        value.ToUpperInvariant().Split(['^', ' ', '_', '-'], StringSplitOptions.RemoveEmptyEntries)
            .All(p => p is "ANON" or "ANONYMOUS" or "ANONYMIZED" or "ANONYMISED" or "QA" or "TEST" or "WATER" or "ACR" ||
                      p.StartsWith("PHANTOM", StringComparison.Ordinal) || p.StartsWith("ANON", StringComparison.Ordinal));

    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    /// <summary>
    /// The text of a Word document, one paragraph a line: the body, headers, footers, comments, footnotes and endnotes, with text boxes
    /// (w:txbxContent) and deleted text (w:delText).
    /// </summary>
    internal static string DocxText(byte[] data)
    {
        using var zip = new ZipArchive(new MemoryStream(data), ZipArchiveMode.Read);
        var parts = zip.Entries.Where(e => e.FullName.StartsWith("word/", StringComparison.OrdinalIgnoreCase) && Path.GetFileName(e.FullName) is var f &&
                                            (f is "document.xml" or "comments.xml" or "footnotes.xml" or "endnotes.xml" ||
                                             f.StartsWith("header", StringComparison.OrdinalIgnoreCase) || f.StartsWith("footer", StringComparison.OrdinalIgnoreCase)) &&
                                            f.EndsWith(".xml", StringComparison.OrdinalIgnoreCase));
        var lines = new List<string>();
        foreach (var part in parts)
        {
            using var stream = part.Open();
            var xml = XDocument.Load(stream);
            foreach (var paragraph in xml.Descendants(W + "p"))
                lines.Add(string.Concat(paragraph.Descendants().Where(e => (e.Name == W + "t" || e.Name == W + "delText") &&
                                                                          e.Ancestors(W + "p").First() == paragraph).Select(e => e.Value)));
        }

        return string.Join("\n", lines);
    }
}
