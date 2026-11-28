using System.Security.Cryptography;
using System.Text;
using FellowOakDicom;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;

namespace Olympus_2.Tests.Imaging;

/// <summary>Anonymisation of saved series (plan B, Task B2). Synthetic DICOM only.</summary>
public class AnonymiserTests
{
    /// <summary>A synthetic CT slice carrying every identifying field the anonymiser must handle.</summary>
    private static DicomDataset Identified(string? seriesUid = null, string? studyUid = null, int instance = 1)
    {
        var ds = SyntheticDicom.CtSlice(size: 8, seriesUid: seriesUid, studyUid: studyUid, instance: instance);
        ds.AddOrUpdate(DicomTag.PatientBirthDate, "19700101");
        ds.AddOrUpdate(DicomTag.PatientSex, "F");
        ds.AddOrUpdate(DicomTag.PatientAge, "056Y");
        ds.AddOrUpdate(DicomTag.PatientWeight, "70");
        ds.AddOrUpdate(DicomTag.AccessionNumber, "ACC123");
        ds.AddOrUpdate(DicomTag.ReferringPhysicianName, "WHO^REFERRED");
        ds.AddOrUpdate(DicomTag.PerformingPhysicianName, "WHO^PERFORMED");
        ds.AddOrUpdate(DicomTag.OperatorsName, "WHO^OPERATED");
        ds.AddOrUpdate(DicomTag.InstitutionAddress, "1 Synthetic Way");
        ds.AddOrUpdate(DicomTag.InstitutionalDepartmentName, "Synthetic Radiology");
        ds.AddOrUpdate(DicomTag.RequestedProcedureDescription, "CT abdomen request");
        ds.AddOrUpdate(DicomTag.PerformedProcedureStepDescription, "CT abdomen performed");
        ds.AddOrUpdate(DicomTag.AcquisitionDate, "20261107");
        ds.AddOrUpdate(DicomTag.AcquisitionTime, "101500");
        ds.AddOrUpdate(DicomTag.StationName, "CT-ROOM-1");
        ds.AddOrUpdate(DicomTag.SoftwareVersions, "VA40");
        ds.AddOrUpdate(DicomTag.FrameOfReferenceUID, "1.2.826.0.1.3680043.2.1125.99." + (studyUid ?? "1").GetHashCode().ToString("x").Replace("-", ""));
        return ds;
    }

    private static string? Text(DicomDataset ds, DicomTag tag) => ds.TryGetString(tag, out var v) ? v : null;

    [Fact]
    public void Identifying_fields_are_removed_or_replaced()
    {
        var result = new DicomAnonymiser("PHANTOM").Anonymise(Identified());
        Assert.Equal("PHANTOM", Text(result, DicomTag.PatientName));
        Assert.StartsWith("OLY-", Text(result, DicomTag.PatientID));
        Assert.Equal("YES", Text(result, DicomTag.PatientIdentityRemoved));
        foreach (var tag in new[]
                 {
                     DicomTag.PatientBirthDate, DicomTag.PatientSex, DicomTag.PatientAge, DicomTag.PatientWeight, DicomTag.AccessionNumber,
                     DicomTag.ReferringPhysicianName, DicomTag.PerformingPhysicianName, DicomTag.OperatorsName, DicomTag.InstitutionName,
                     DicomTag.InstitutionAddress, DicomTag.InstitutionalDepartmentName, DicomTag.RequestedProcedureDescription,
                     DicomTag.PerformedProcedureStepDescription,
                 })
            Assert.True(string.IsNullOrEmpty(Text(result, tag)), $"{tag.DictionaryEntry.Name} still holds '{Text(result, tag)}'");
    }

    [Fact]
    public void Dates_and_technique_are_kept()
    {
        var source = Identified();
        var result = new DicomAnonymiser("PHANTOM").Anonymise(source);
        foreach (var tag in new[]
                 {
                     DicomTag.StudyDate, DicomTag.AcquisitionDate, DicomTag.AcquisitionTime, DicomTag.KVP, DicomTag.CTDIvol,
                     DicomTag.ConvolutionKernel, DicomTag.SliceThickness, DicomTag.PixelSpacing, DicomTag.ImagePositionPatient,
                     DicomTag.ImageOrientationPatient, DicomTag.Manufacturer, DicomTag.ManufacturerModelName, DicomTag.DeviceSerialNumber,
                     DicomTag.StationName, DicomTag.SoftwareVersions,
                 })
            Assert.Equal(Text(source, tag), Text(result, tag));
        Assert.True(result.Contains(DicomTag.PixelData));
    }

    [Fact]
    public void Uids_are_consistent_within_a_series()
    {
        var series = DicomUIDGenerator.GenerateDerivedFromUUID().UID;
        var study = DicomUIDGenerator.GenerateDerivedFromUUID().UID;
        var a = Identified(series, study, 1);
        var b = Identified(series, study, 2);
        var anonymiser = new DicomAnonymiser("PHANTOM");
        var ra = anonymiser.Anonymise(a);
        var rb = anonymiser.Anonymise(b);
        foreach (var tag in new[] { DicomTag.SeriesInstanceUID, DicomTag.StudyInstanceUID, DicomTag.FrameOfReferenceUID })
        {
            Assert.Equal(Text(ra, tag), Text(rb, tag));
            Assert.NotEqual(Text(a, tag), Text(ra, tag));
            Assert.False(string.IsNullOrEmpty(Text(ra, tag)));
        }
        Assert.NotEqual(Text(ra, DicomTag.SOPInstanceUID), Text(rb, DicomTag.SOPInstanceUID));
        Assert.NotEqual(Text(a, DicomTag.SOPInstanceUID), Text(ra, DicomTag.SOPInstanceUID));
        // A new anonymiser (another save) gives new UIDs.
        Assert.NotEqual(Text(ra, DicomTag.SeriesInstanceUID), Text(new DicomAnonymiser("PHANTOM").Anonymise(a), DicomTag.SeriesInstanceUID));
    }

    [Fact]
    public void Short_name_parts_are_found_as_whole_words_only()
    {
        var source = Identified();
        source.AddOrUpdate(DicomTag.PatientName, "Li^Wu");
        source.AddOrUpdate(DicomTag.SeriesDescription, "Follow up for Wu");
        var anonymiser = new DicomAnonymiser("PHANTOM");
        var result = anonymiser.Anonymise(source);
        Assert.Null(Text(result, DicomTag.SeriesDescription));
        Assert.Contains(anonymiser.LeftoverHits, h => h.Contains("Series Description"));
        Assert.True(DicomAnonymiser.ContainsPatientText("Li scan", "Li^Wu", null));
        Assert.False(DicomAnonymiser.ContainsPatientText("Lime scan", "Li^Wu", null));
    }

    [Fact]
    public void Leftover_patient_text_is_removed()
    {
        var source = Identified();
        source.AddOrUpdate(DicomTag.StudyDescription, "CT for TEST PHANTOM");
        source.AddOrUpdate(DicomTag.ImageComments, "SYN-0001");
        source.AddOrUpdate(DicomTag.SeriesDescription, "Axial phantom test series");   // "test" matches the name part TEST
        var anonymiser = new DicomAnonymiser("PHANTOM");
        var result = anonymiser.Anonymise(source);
        Assert.Null(Text(result, DicomTag.StudyDescription));
        Assert.Null(Text(result, DicomTag.ImageComments));
        Assert.Null(Text(result, DicomTag.SeriesDescription));
        Assert.Contains(anonymiser.LeftoverHits, h => h.Contains("Series Description"));
        // No string anywhere in the saved copy carries the original name or ID.
        var all = string.Join("|", result.Where(i => i is DicomElement e && e.ValueRepresentation.IsString)
            .Select(i => result.TryGetString(i.Tag, out var v) ? v : ""));
        Assert.DoesNotContain(SyntheticDicom.PatientId, all, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("TEST^PHANTOM", all, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(SyntheticDicom.Institution, all, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Private_tags_are_removed_except_siemens_reconstruction_method_and_strength()
    {
        var source = Identified();
        var creator = DicomDictionary.Default.GetPrivateCreator("ACME 1.0");
        source.Add(new DicomLongString(new DicomTag(0x0009, 0x0010), "ACME 1.0"));
        source.Add(new DicomLongString(new DicomTag(0x0009, 0x1001, creator), "vendor secret"));
        Assert.Contains(source, i => i.Tag.IsPrivate);
        var result = new DicomAnonymiser("PHANTOM").Anonymise(source);
        Assert.DoesNotContain(result, i => i.Tag.IsPrivate);

        // D102 (Q22): Siemens' creator, method and strength are kept, in whichever slot; nothing else of that block or any other.
        foreach (var block in new byte[] { 0x10, 0x12 })
        {
            var siemens = new DicomAnonymiser("PHANTOM").Anonymise(SiemensReconstructionFixture.With(Identified(), block));
            Assert.Equal(new[] { Tag(block, 0), Tag(block, SiemensReconstructionFixture.MethodOffset), Tag(block, SiemensReconstructionFixture.StrengthOffset) },
                PrivateTags(siemens));
            Assert.Equal(SiemensReconstructionFixture.Expected, PrivateReconstruction.Of(siemens));
        }
    }

    [Fact]
    public void A_kept_siemens_method_that_holds_patient_text_is_removed_and_reported()
    {
        var anonymiser = new DicomAnonymiser("PHANTOM");
        var result = anonymiser.Anonymise(SiemensReconstructionFixture.With(Identified(), method: "SAFIRE2 " + SyntheticDicom.PatientId));
        Assert.Equal(new[] { Tag(0x10, 0), Tag(0x10, SiemensReconstructionFixture.StrengthOffset) }, PrivateTags(result));
        Assert.Contains(anonymiser.LeftoverHits, h => h.Contains("(0029,1011)", StringComparison.Ordinal));
    }

    [Fact]
    public void Preview_lists_siemens_reconstruction_elements_as_kept_and_the_rest_of_the_block_as_removed()
    {
        var changes = new DicomAnonymiser("PHANTOM").Preview(SiemensReconstructionFixture.With(Identified())).Changes;
        Assert.Contains(changes, c => c.Field == "Private creator (0029,0010)" && c.Action == "Kept");
        Assert.Contains(changes, c => c.Field == "Reconstruction method (0029,1011)" && c.Action == "Kept");
        Assert.Contains(changes, c => c.Field == "Reconstruction strength (0029,1043)" && c.Action == "Kept");
        Assert.Contains(changes, c => c.Field.Contains("(0029,1010", StringComparison.OrdinalIgnoreCase) && c.Action == "Removed");
        Assert.Contains(changes, c => c.Field.Contains("(0029,1111", StringComparison.OrdinalIgnoreCase) && c.Action == "Removed");
        Assert.Contains(changes, c => c.Field.Contains("(0009,1011", StringComparison.OrdinalIgnoreCase) && c.Action == "Removed");
    }

    /// <summary>"(0029,bboo)" for offset <paramref name="offset"/> of block <paramref name="block"/>; offset 0 is the creator slot.</summary>
    private static string Tag(byte block, byte offset) =>
        offset == 0 ? $"(0029,{block:X4})" : $"(0029,{SiemensReconstructionFixture.Element(block, offset):X4})";

    private static string[] PrivateTags(DicomDataset ds) =>
        ds.Where(i => i.Tag.IsPrivate).Select(i => $"({i.Tag.Group:X4},{i.Tag.Element:X4})").Order(StringComparer.Ordinal).ToArray();

    [Fact]
    public void Test_series_name_is_PHANTOM_and_artifact_is_ANON()
    {
        Assert.Equal("PHANTOM", Text(new DicomAnonymiser(DicomAnonymiser.TestSeriesName).Anonymise(Identified()), DicomTag.PatientName));
        Assert.Equal("ANON", Text(new DicomAnonymiser(DicomAnonymiser.ArtifactName).Anonymise(Identified()), DicomTag.PatientName));
    }

    [Fact]
    public void Preview_lists_changes()
    {
        var preview = new DicomAnonymiser("PHANTOM").Preview(Identified());
        Assert.Contains(preview.Changes, c => c.Field == "Patient's Name" && c.Action == "Replaced with PHANTOM");
        Assert.Contains(preview.Changes, c => c.Field == "Institution Name" && c.Action == "Removed");
        Assert.Contains(preview.Changes, c => c.Field == "Series Instance UID" && c.Action == "New UID");
        Assert.Contains(preview.Changes, c => c.Field == "Device Serial Number" && c.Action == "Kept");
        Assert.Contains(preview.Changes, c => c.Field == "Study Date" && c.Action == "Kept");
        Assert.Empty(preview.LeftoverHits);
    }

    [Fact]
    public void Source_hash_is_stable_sha256()
    {
        const string uid = "1.2.840.113619.2.55.3";
        var expected = Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(uid))).ToLowerInvariant();
        Assert.Equal(expected, DicomAnonymiser.SourceUidHash(uid));
        Assert.Equal(64, DicomAnonymiser.SourceUidHash(uid).Length);
        Assert.Equal(DicomAnonymiser.SourceUidHash(uid), DicomAnonymiser.SourceUidHash(uid));
    }
}
