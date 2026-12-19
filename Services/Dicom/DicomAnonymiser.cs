using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using FellowOakDicom;

namespace Olympus_2.Services.Dicom;

/// <summary>What anonymising a sample file will do: each field's action and any leftover patient text found.</summary>
public sealed record AnonymisationPreview(IReadOnlyList<(string Field, string Action)> Changes, IReadOnlyList<string> LeftoverHits);

/// <summary>
/// Anonymises copies of DICOM datasets before an image series is saved (glossary: image series). Uses fo-dicom's
/// PS3.15 basic profile, keeping dates and device identity, then: puts back the technique and geometry values the
/// profile may drop, replaces the patient's name and ID, removes every private tag except Siemens' reconstruction method and
/// strength with their private creator (D102, <see cref="PrivateReconstruction.Siemens"/>), and removes any remaining text
/// element that still contains part of the original patient name or ID (the leftover check, which covers the kept method too).
/// Use one instance per series so its new UIDs stay consistent across the series; the source datasets are never changed.
/// </summary>
public sealed class DicomAnonymiser
{
    public const string TestSeriesName = "PHANTOM";
    public const string ArtifactName = "ANON";
    public const string Method = "Olympus basic profile; dates and technique kept";

    private readonly string _patientName;
    private readonly DicomAnonymizer _anonymizer;
    private readonly List<string> _leftoverHits = new();

    public DicomAnonymiser(string patientNameReplacement)
    {
        DicomSetup.EnsureInitialised();
        _patientName = patientNameReplacement;
        var profile = DicomAnonymizer.SecurityProfile.LoadProfile(null,
            DicomAnonymizer.SecurityProfileOptions.BasicProfile
            | DicomAnonymizer.SecurityProfileOptions.RetainLongFullDates
            | DicomAnonymizer.SecurityProfileOptions.RetainDeviceIdent);
        _anonymizer = new DicomAnonymizer(profile);
    }

    /// <summary>Fields found by the leftover check in every dataset anonymised so far, e.g. "(0008,1030) Study Description".</summary>
    public IReadOnlyList<string> LeftoverHits => _leftoverHits;

    /// <summary>Always removed or emptied, whatever the profile does.</summary>
    internal static readonly DicomTag[] Identifying =
    {
        DicomTag.PatientBirthDate, DicomTag.PatientSex, DicomTag.PatientAge, DicomTag.PatientWeight, DicomTag.AccessionNumber,
        DicomTag.ReferringPhysicianName, DicomTag.PerformingPhysicianName, DicomTag.OperatorsName, DicomTag.InstitutionName,
        DicomTag.InstitutionAddress, DicomTag.InstitutionalDepartmentName, DicomTag.RequestedProcedureDescription,
        DicomTag.PerformedProcedureStepDescription, DicomTag.ScheduledProcedureStepDescription, DicomTag.RequestingPhysician,
        DicomTag.OtherPatientIDsRETIRED, DicomTag.OtherPatientNames, DicomTag.PatientAddress, DicomTag.PatientTelephoneNumbers,
        DicomTag.AdmissionID, DicomTag.StudyID, DicomTag.PatientComments, DicomTag.ImageComments, DicomTag.StudyDescription,
    };

    /// <summary>Type 2 identifying attributes: kept present but empty so the file stays conformant.</summary>
    private static readonly HashSet<DicomTag> EmptiedNotRemoved = new()
    {
        DicomTag.PatientBirthDate, DicomTag.PatientSex, DicomTag.AccessionNumber, DicomTag.ReferringPhysicianName, DicomTag.StudyID,
    };

    /// <summary>Dates, technique, device identity and geometry: put back from the source if the profile changed them.</summary>
    private static readonly DicomTag[] Kept = new[]
        {
            DicomTag.StudyDate, DicomTag.SeriesDate, DicomTag.AcquisitionDate, DicomTag.ContentDate, DicomTag.AcquisitionDateTime,
            DicomTag.StudyTime, DicomTag.SeriesTime, DicomTag.AcquisitionTime, DicomTag.ContentTime,
            DicomTag.Manufacturer, DicomTag.ManufacturerModelName, DicomTag.SoftwareVersions, DicomTag.DeviceSerialNumber, DicomTag.StationName,
            DicomTag.SeriesDescription, DicomTag.ExposureTime, DicomTag.ExposureInuAs, DicomTag.SpacingBetweenSlices,
            DicomTag.DataCollectionDiameter, DicomTag.AcquisitionMatrix, DicomTag.ScanningSequence, DicomTag.ImagingFrequency,
            DicomTag.PixelSpacing, DicomTag.ImagePositionPatient, DicomTag.ImageOrientationPatient, DicomTag.SliceLocation,
            DicomTag.BodyPartExamined, DicomTag.ImageType, DicomTag.BurnedInAnnotation,
        }
        .Concat(DicomFileReader.TechniqueTags.Select(t => t.Tag))
        .Distinct()
        .ToArray();

    /// <summary>Value representations searched by the leftover check: free text and names (not UIDs, dates or numbers).</summary>
    private static readonly HashSet<string> TextVrs = new(StringComparer.Ordinal) { "LO", "SH", "ST", "LT", "UT", "PN", "UC" };

    /// <summary>SHA-256 of a Series Instance UID (lower-case hex), stored instead of the UID itself.</summary>
    public static string SourceUidHash(string seriesInstanceUid) =>
        Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(seriesInstanceUid.Trim()))).ToLowerInvariant();

    /// <summary>An anonymised copy of <paramref name="source"/>; <paramref name="source"/> is not changed.</summary>
    public DicomDataset Anonymise(DicomDataset source)
    {
        var patterns = PatientPatterns(source);
        var result = source.Clone();
        _anonymizer.AnonymizeInPlace(result);

        RemovePrivate(result);
        KeepReconstruction(source, result, patterns);
        foreach (var tag in Kept)
            if (source.GetDicomItem<DicomItem>(tag) is { } original and not DicomSequence)
                result.AddOrUpdate(original);
        foreach (var tag in Identifying)
        {
            if (EmptiedNotRemoved.Contains(tag)) { if (result.Contains(tag)) result.AddOrUpdate(tag, string.Empty); }
            else result.Remove(tag);
        }

        foreach (var hit in RemoveLeftovers(result, patterns))
            if (!_leftoverHits.Contains(hit)) _leftoverHits.Add(hit);

        var studyUid = result.GetSingleValueOrDefault(DicomTag.StudyInstanceUID, Guid.NewGuid().ToString("N"));
        result.AddOrUpdate(DicomTag.PatientName, _patientName);
        result.AddOrUpdate(DicomTag.PatientID, "OLY-" + SourceUidHash(studyUid)[..8]);
        result.AddOrUpdate(DicomTag.PatientIdentityRemoved, "YES");
        result.AddOrUpdate(DicomTag.DeidentificationMethod, Method);
        return result;
    }

    /// <summary>What <see cref="Anonymise"/> would do to <paramref name="sample"/> (shown in the save dialog).</summary>
    public AnonymisationPreview Preview(DicomDataset sample)
    {
        // A throw-away anonymiser, so previewing doesn't use up this series' UID mapping or leftover list.
        var probe = new DicomAnonymiser(_patientName);
        var result = probe.Anonymise(sample);
        var kept = new HashSet<DicomTag>(Kept);
        var keptPrivate = PrivateReconstruction.ElementsOf(sample, PrivateReconstruction.Siemens);
        var changes = new List<(string, string)>();
        foreach (var item in sample)
        {
            var tag = item.Tag;
            if (tag == DicomTag.PixelData) continue;
            var isKeptPrivate = keptPrivate.Any(e => ReferenceEquals(e, item));
            var name = isKeptPrivate ? KeptPrivateName(tag) : tag.IsPrivate ? $"Private tag {tag}" : tag.DictionaryEntry.Name;
            string action;
            if (tag == DicomTag.PatientName) action = "Replaced with " + _patientName;
            else if (tag == DicomTag.PatientID) action = "Replaced";
            else if (!result.Contains(tag) || (EmptiedNotRemoved.Contains(tag) && Text(result, tag).Length == 0 && Text(sample, tag).Length > 0)) action = "Removed";
            else if (item.ValueRepresentation == DicomVR.UI && Text(result, tag) != Text(sample, tag)) action = "New UID";
            else if (kept.Contains(tag) || isKeptPrivate) action = "Kept";
            else if (Text(result, tag) != Text(sample, tag)) action = "Replaced";
            else continue;
            changes.Add((name, action));
        }
        return new AnonymisationPreview(changes, probe.LeftoverHits.ToList());
    }

    private static string Text(DicomDataset ds, DicomTag tag) => ds.TryGetString(tag, out var v) ? v ?? string.Empty : string.Empty;

    /// <summary>The preview's name for a kept Siemens element: "Reconstruction method (0029,1011)" and so on.</summary>
    private static string KeptPrivateName(DicomTag tag)
    {
        var number = $"({tag.Group:X4},{tag.Element:X4})";
        if (tag.Element <= 0xFF) return "Private creator " + number;
        return ((byte)tag.Element == PrivateReconstruction.Siemens.MethodOffset ? "Reconstruction method " : "Reconstruction strength ") + number;
    }

    /// <summary>
    /// Puts back Siemens' reconstruction method and strength and their private creator from <paramref name="source"/> (D102): nothing
    /// else of that block or any other private block. A method that contains patient text is not put back (the leftover check, for
    /// a value whose VR the text check below would not search).
    /// </summary>
    private void KeepReconstruction(DicomDataset source, DicomDataset result, IReadOnlyList<string> patterns)
    {
        var siemens = PrivateReconstruction.Siemens;
        // Creators first, so each element finds its own block when it is added.
        foreach (var element in PrivateReconstruction.ElementsOf(source, siemens).OrderBy(e => e.Tag.Element > 0xFF))
        {
            var tag = element.Tag;
            if (tag.Element > 0xFF && (byte)tag.Element == siemens.MethodOffset
                && PrivateReconstruction.MethodOf(element) is { } method
                && patterns.Any(p => MentionsPattern(method, p)))
            {
                var hit = $"({tag.Group:X4},{tag.Element:X4}) Reconstruction method";
                if (!_leftoverHits.Contains(hit)) _leftoverHits.Add(hit);
                continue;
            }
            result.AddOrUpdate(element);
        }
    }

    /// <summary>
    /// Name parts of 2+ characters and the patient ID (3+ characters), to search for in leftover text. A pattern of
    /// 3+ characters matches anywhere in the text; a 2-character name part ("Li", "Wu") only as a whole word.
    /// </summary>
    private static List<string> PatientPatterns(DicomDataset source) =>
        PatientPatterns(source.TryGetString(DicomTag.PatientName, out var name) ? name : null,
            source.TryGetString(DicomTag.PatientID, out var id) ? id : null);

    private const int MinShortPart = 2;
    private const int MinSubstringPattern = 3;

    /// <summary>True when <paramref name="text"/> mentions <paramref name="pattern"/> (short patterns: as a whole word only).</summary>
    private static bool MentionsPattern(string text, string pattern)
    {
        if (pattern.Length >= MinSubstringPattern) return text.Contains(pattern, StringComparison.OrdinalIgnoreCase);
        for (var at = text.IndexOf(pattern, StringComparison.OrdinalIgnoreCase); at >= 0;
             at = text.IndexOf(pattern, at + 1, StringComparison.OrdinalIgnoreCase))
        {
            var before = at == 0 || !char.IsLetterOrDigit(text[at - 1]);
            var end = at + pattern.Length;
            var after = end >= text.Length || !char.IsLetterOrDigit(text[end]);
            if (before && after) return true;
        }

        return false;
    }

    private static List<string> PatientPatterns(string? name, string? id)
    {
        var patterns = new List<string>();
        if (!string.IsNullOrWhiteSpace(name))
            patterns.AddRange(name.Split(new[] { '^', ' ', '=', ',' }, StringSplitOptions.RemoveEmptyEntries).Where(p => p.Length >= MinShortPart));
        if (id?.Trim() is { Length: >= 3 } trimmed) patterns.Add(trimmed);
        return patterns.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// True when <paramref name="text"/> contains a part of the patient's name or ID (the leftover check), e.g. before
    /// header text is used as a default that would be stored or audited.
    /// </summary>
    public static bool ContainsPatientText(string? text, string? patientName, string? patientId) =>
        !string.IsNullOrWhiteSpace(text) && PatientPatterns(patientName, patientId).Any(p => MentionsPattern(text, p));

    private static void RemovePrivate(DicomDataset ds)
    {
        foreach (var tag in ds.Where(i => i.Tag.IsPrivate).Select(i => i.Tag).ToList()) ds.Remove(tag);
        foreach (var seq in ds.OfType<DicomSequence>())
        foreach (var item in seq.Items)
            RemovePrivate(item);
    }

    /// <summary>Removes text elements (in sequences too) that contain a patient pattern; returns them as "(gggg,eeee) Name".</summary>
    private static List<string> RemoveLeftovers(DicomDataset ds, IReadOnlyList<string> patterns)
    {
        var hits = new List<string>();
        if (patterns.Count == 0) return hits;
        foreach (var element in ds.OfType<DicomElement>().ToList())
        {
            if (element.Tag == DicomTag.PatientName || element.Tag == DicomTag.PatientID) continue;
            if (!TextVrs.Contains(element.ValueRepresentation.Code)) continue;
            var value = Text(ds, element.Tag);
            if (patterns.Any(p => MentionsPattern(value, p)))
            {
                ds.Remove(element.Tag);
                hits.Add($"{element.Tag} {element.Tag.DictionaryEntry.Name}");
            }
        }
        foreach (var seq in ds.OfType<DicomSequence>())
        foreach (var item in seq.Items)
            hits.AddRange(RemoveLeftovers(item, patterns));
        return hits;
    }
}
