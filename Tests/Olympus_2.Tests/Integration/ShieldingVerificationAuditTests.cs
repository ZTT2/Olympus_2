using System.Globalization;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Shielding;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// The audit of a saved verification (finding A04-17): every changed header value and every changed point, void,
/// inspection item and barrier value is recorded under the verification, and old points keep one key across reads.
/// </summary>
public class ShieldingVerificationAuditTests
{
    private static (int UnitId, ShieldingDesign Design) AddDesign(TestDatabase db)
    {
        var (_, unit) = db.AddSiteAndUnit("Audit Hospital", "SN-AUD");
        var id = ShieldingManager.AddDesign(new ShieldingDesign
        {
            UnitID = unit.id, Name = "Rad Room", Status = "Approved", DesignType = ShieldingOptions.DesignTypes[0],
            Barriers =
            {
                new ShieldingBarrier { Name = "North", WallId = "w1", Material = "Lead", SpecifiedThickness = "1/16 in", RequiredLeadEquivalent = 0.9 },
                new ShieldingBarrier { Name = "Floor", Material = "Concrete", Thickness = "6 in" }
            }
        });
        return (unit.id!.Value, ShieldingManager.GetDesign(id)!);
    }

    /// <summary>A saved draft verification with one point on each barrier, one void and one inspection answer.</summary>
    private static (int Id, string Key) AddVerification(TestDatabase db)
    {
        var (unitId, design) = AddDesign(db);
        var v = new ShieldingVerification
        {
            DesignId = design.DesignID!.Value, UnitId = unitId, Date = new DateTime(2026, 11, 7), Surveyor = "T. Physicist",
            SourceNuclide = "Cs-137", SourceActivity = 10, SourceActivityUnit = ActivityUnits.MicroCurie,
            SourceReferenceDate = new DateTime(2020, 1, 1), ReadingUnit = ReadingUnits.MicroSievertPerHour, Background = 0.1,
            Barriers = ShieldingVerificationManager.BarriersFromDesign(design)
        };
        v.Points.Add(new ShieldingVerificationPoint { BarrierKey = "w1", Label = "N1", OpenReading = 100, ShieldedReading = 85 });
        v.Points.Add(new ShieldingVerificationPoint { BarrierKey = "Floor", Label = "F1", OpenReading = 100, ShieldedReading = 1 });
        v.Voids.Add(new ShieldingVoid { VoidKey = "void-1", BarrierKey = "w1", Label = "V1", Reading = 12, Description = "Gap at seam" });
        v.InspectionItems.Add(new ShieldingInspectionItem { BarrierKey = "w1", ItemCode = InspectionItems.Seams, Result = InspectionItemResults.Pass });
        ShieldingVerificationManager.Save(v);
        return (v.Id!.Value, v.Id!.Value.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Saves the verification and returns only the audit rows that this save wrote.</summary>
    private static List<AuditEntry> AuditOfSave(string key, ShieldingVerification v)
    {
        var last = AuditTrail.For(ShieldingVerificationManager.Entity, key).Select(e => e.Id).DefaultIfEmpty(0).Max();
        ShieldingVerificationManager.Save(v);
        return AuditTrail.For(ShieldingVerificationManager.Entity, key).Where(e => e.Id > last).ToList();
    }

    /// <summary>Makes the first point (N1) look like one stored before point keys existed; returns its row id.</summary>
    private static long MakeOldPoint(int verificationId)
    {
        var rowId = Db.Query("SELECT ID FROM ShieldingVerificationPoints WHERE VerificationID = $v AND Label = 'N1'",
            r => r.GetInt64(0), ("$v", verificationId)).Single();
        Db.Execute("UPDATE ShieldingVerificationPoints SET PointKey = NULL WHERE ID = $id", ("$id", rowId));
        return rowId;
    }

    private static string? StoredPointKey(int verificationId, string label) =>
        Db.Query("SELECT PointKey FROM ShieldingVerificationPoints WHERE VerificationID = $v AND Label = $l",
            r => r.IsDBNull(0) ? null : r.GetString(0), ("$v", verificationId), ("$l", label)).Single();

    [Fact]
    public void An_old_point_without_a_key_gets_the_same_key_on_every_read()
    {
        using var db = TestDatabase.Create();
        var (id, _) = AddVerification(db);
        var rowId = MakeOldPoint(id);

        var first = ShieldingVerificationManager.Get(id)!.Points.Single(p => p.Label == "N1").PointKey;
        var second = ShieldingVerificationManager.Get(id)!.Points.Single(p => p.Label == "N1").PointKey;
        Assert.Equal($"legacy-{rowId.ToString(CultureInfo.InvariantCulture)}", first);
        Assert.Equal(first, second);
        Assert.Null(StoredPointKey(id, "N1"));   // reading writes nothing
    }

    [Fact]
    public void Amending_a_signed_verification_audits_a_changed_reading_of_an_old_point()
    {
        using var db = TestDatabase.Create();
        var (id, key) = AddVerification(db);
        var draft = ShieldingVerificationManager.Get(id)!;
        draft.Status = VerificationStatuses.Complete;
        ShieldingVerificationManager.Save(draft);
        ShieldingVerificationManager.Sign(id, "T. Physicist", "DABR", new DateTime(2026, 11, 8));
        var rowId = MakeOldPoint(id);
        var pointKey = $"legacy-{rowId.ToString(CultureInfo.InvariantCulture)}";

        var signed = ShieldingVerificationManager.Get(id)!;
        signed.Points.Single(p => p.Label == "N1").ShieldedReading = 80;
        signed.AmendmentReason = "Reading misread";
        var rows = AuditOfSave(key, signed);

        var row = Assert.Single(rows, e => e.Action == AuditTrail.Changed);
        Assert.Equal($"Point {pointKey} · ShieldedReading", row.Field);
        Assert.Equal("85", row.OldValue);
        Assert.Equal("80", row.NewValue);
        Assert.Equal(2, rows.Count(e => e.Action == AuditTrail.Amended));
        Assert.Equal(3, rows.Count);
        Assert.Equal(pointKey, StoredPointKey(id, "N1"));
    }

    [Fact]
    public void A_changed_void_inspection_item_and_barrier_value_write_one_row_each()
    {
        using var db = TestDatabase.Create();
        var (id, key) = AddVerification(db);

        var v = ShieldingVerificationManager.Get(id)!;
        v.Voids.Single().Reading = 14.5;
        v.InspectionItems.Single().Result = InspectionItemResults.Fail;
        v.Barriers.Single(b => b.BarrierKey == "Floor").VoidBaseline = 0.25;
        var rows = AuditOfSave(key, v);

        Assert.Contains(rows, e => e.Field == "Void void-1 · Reading" && e.OldValue == "12" && e.NewValue == "14.5");
        Assert.Contains(rows, e => e.Field == "Item w1/seams · Result" && e.OldValue == "Pass" && e.NewValue == "Fail");
        Assert.Contains(rows, e => e.Field == "Barrier Floor · VoidBaseline" && e.OldValue == null && e.NewValue == "0.25");
        // The existing summary row for failed inspection items is kept as it was.
        Assert.Contains(rows, e => e.Field == "FailedInspectionItems" && e.NewValue == "w1:seams");
        Assert.Equal(4, rows.Count);
    }

    [Fact]
    public void Added_and_removed_points_are_audited_under_the_verification()
    {
        using var db = TestDatabase.Create();
        var (id, key) = AddVerification(db);

        var v = ShieldingVerificationManager.Get(id)!;
        var removed = v.Points.Single(p => p.Label == "F1");
        v.Points.Remove(removed);
        var added = new ShieldingVerificationPoint { BarrierKey = "Floor", Label = "F2", OpenReading = 100, ShieldedReading = 2 };
        v.Points.Add(added);
        var rows = AuditOfSave(key, v);

        Assert.Contains(rows, e => e.Field == $"Point {removed.PointKey}" && e.OldValue == "F1" && e.NewValue == ShieldingManager.AuditRemoved);
        Assert.Contains(rows, e => e.Field == $"Point {added.PointKey}" && e.OldValue == null && e.NewValue == ShieldingManager.AuditAdded);
        Assert.DoesNotContain(rows, e => e.Field is { } f && f.StartsWith("Point ", StringComparison.Ordinal) && f.Contains(" · ", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("ResultReason")]
    [InlineData("SourceName")]
    [InlineData("SourceActivityUnit")]
    [InlineData("SourceReferenceDate")]
    [InlineData("SourceCalibrationDue")]
    [InlineData("MeterSerialNumber")]
    [InlineData("MeterCalibrationDue")]
    [InlineData("MeterMaxReading")]
    [InlineData("DetectionMode")]
    [InlineData("ReferenceTolerancePercent")]
    [InlineData("PassFraction")]
    [InlineData("XrayMas")]
    [InlineData("XrayFiltration")]
    public void A_changed_header_field_writes_one_row(string field)
    {
        using var db = TestDatabase.Create();
        var (id, key) = AddVerification(db);

        var v = ShieldingVerificationManager.Get(id)!;
        switch (field)
        {
            case "ResultReason": v.ResultReason = "One barrier failed"; break;
            case "SourceName": v.SourceName = "Check source 2"; break;
            case "SourceActivityUnit": v.SourceActivityUnit = ActivityUnits.MegaBecquerel; break;
            case "SourceReferenceDate": v.SourceReferenceDate = new DateTime(2021, 2, 3); break;
            case "SourceCalibrationDue": v.SourceCalibrationDue = new DateTime(2027, 4, 5); break;
            case "MeterSerialNumber": v.MeterSerialNumber = "451-99"; break;
            case "MeterCalibrationDue": v.MeterCalibrationDue = new DateTime(2027, 6, 7); break;
            case "MeterMaxReading": v.MeterMaxReading = 1.0 / 3; break;
            case "DetectionMode": v.DetectionMode = DetectionModes.Integrate; break;
            case "ReferenceTolerancePercent": v.ReferenceTolerancePercent = 12.5; break;
            case "PassFraction": v.PassFraction = 0.75; break;
            case "XrayMas": v.XrayMas = 2.5; break;
            case "XrayFiltration": v.XrayFiltration = "2.5 mm Al"; break;
            default: throw new ArgumentOutOfRangeException(nameof(field));
        }

        var row = Assert.Single(AuditOfSave(key, v));
        Assert.Equal(AuditTrail.Changed, row.Action);
        Assert.Equal(field, row.Field);
        Assert.Empty(AuditOfSave(key, ShieldingVerificationManager.Get(id)!));
    }

    [Fact]
    public void A_verification_with_every_field_filled_in_saved_again_unchanged_writes_no_row()
    {
        using var db = TestDatabase.Create();
        var (id, key) = AddVerification(db);
        MakeOldPoint(id);

        // Values that are awkward to store and read back: thirds, 0.1 + 0.2, tiny and large numbers.
        var v = ShieldingVerificationManager.Get(id)!;
        v.Surveyor = "A. Surveyor"; v.Result = VerificationResults.Inconclusive; v.ResultReason = "Partly tested"; v.Notes = "notes";
        v.SourceName = "Source"; v.SourceActivity = 1.0 / 3; v.SourceActivityUnit = ActivityUnits.GigaBecquerel;
        v.SourceReferenceDate = new DateTime(2020, 1, 1, 13, 30, 0); v.SourceCalibrationDue = new DateTime(2027, 1, 2);
        v.SourceReferenceTime = new TimeSpan(9, 15, 0); v.SurveyTime = new TimeSpan(14, 5, 0);
        v.MeterName = "Meter"; v.MeterSerialNumber = "M-1"; v.MeterCalibrationDue = new DateTime(2027, 3, 1); v.MeterMaxReading = 1234567.891;
        v.ReadingUnit = ReadingUnits.MicroSievert; v.DetectionMode = DetectionModes.Integrate; v.Background = 0.1 + 0.2;
        v.ReferenceTolerancePercent = 100.0 / 3; v.PassFraction = 2.0 / 3; v.XrayKvp = 81; v.XrayMas = 1e-7; v.XrayFiltration = "2 mm Al";
        foreach (var b in v.Barriers)
        {
            b.BarrierName = $"{b.BarrierKey} wall"; b.Material = "Lead"; b.SpecifiedThickness = "1/16 in"; b.RequiredLeadEquivalent = 1.0 / 3;
            b.Result = VerificationResults.Pass; b.ResultReason = "ok"; b.Notes = "n"; b.ThicknessResult = VerificationResults.Pass;
            b.InspectionStage = InspectionStages.Final; b.InspectionHeight = 0.1 + 0.2; b.InspectionFullHeight = true;
            b.InspectionResult = VerificationResults.Pass; b.VoidTestResult = VoidTestResults.Pass; b.VoidTestMethod = VoidTestMethods.Visual;
            b.VoidTestCoverage = VoidTestCoverages.Spot; b.VoidBaseline = 1e-7; b.VoidThresholdFactor = 7.0 / 3; b.VoidThreshold = 2.0 / 3;
        }

        foreach (var p in v.Points)
        {
            p.X = 1.0 / 3; p.Y = 0.1 + 0.2; p.SourceDistance = 2.0 / 3; p.DetectorDistance = 1e-7; p.OpenDistance = 5.0 / 7;
            p.OpenReading = 1234567.891; p.ShieldedReading = 1.0 / 3; p.PointBackground = 1e-7; p.CountTimeSeconds = 60.5; p.Notes = "pn";
            p.Transmission = 1.0 / 7; p.InferredLeadEquivalent = 0.1 + 0.2; p.SpecifiedLeadEquivalent = 2.0 / 3; p.BelowDetection = true;
            p.MeetsRequired = false; p.Result = VerificationResults.Fail; p.ResultReason = "low";
        }

        var gap = v.Voids.Single();
        gap.X = 1.0 / 3; gap.Y = 0.1 + 0.2; gap.HeightAboveFloor = 1e-7; gap.Reading = 2.0 / 3; gap.ApproximateSize = "5 × 20 mm"; gap.Notes = "vn";
        var item = v.InspectionItems.Single();
        item.Notes = "in"; item.ItemName = "Seams overlap";
        ShieldingVerificationManager.Save(v);

        Assert.Empty(AuditOfSave(key, ShieldingVerificationManager.Get(id)!));
        Assert.Empty(AuditOfSave(key, ShieldingVerificationManager.Get(id)!));
    }

    [Fact]
    public void Audit_values_use_a_decimal_point_under_a_comma_decimal_culture()
    {
        using var db = TestDatabase.Create();
        var (id, key) = AddVerification(db);

        using (TestCulture.Use("de-DE"))
        {
            var v = ShieldingVerificationManager.Get(id)!;
            v.PassFraction = 0.75;
            v.Points.Single(p => p.Label == "N1").ShieldedReading = 85.5;
            v.Voids.Single().Reading = 12.25;
            var rows = AuditOfSave(key, v);
            Assert.Equal(3, rows.Count);
            Assert.Contains(rows, e => e.Field == "PassFraction" && e.OldValue == "0.9" && e.NewValue == "0.75");
            Assert.Contains(rows, e => e.Field is { } f && f.EndsWith(" · ShieldedReading", StringComparison.Ordinal) && e.OldValue == "85" && e.NewValue == "85.5");
            Assert.Contains(rows, e => e.Field == "Void void-1 · Reading" && e.OldValue == "12" && e.NewValue == "12.25");
        }
    }
}
