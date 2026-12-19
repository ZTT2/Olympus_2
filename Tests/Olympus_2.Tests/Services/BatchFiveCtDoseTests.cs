using System.Globalization;
using FellowOakDicom;
using FellowOakDicom.Imaging;
using FellowOakDicom.IO.Buffer;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services.Dicom;
using Olympus_2.Tests.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Services;

/// <summary>Batch 5 group G4: typical values and local DRLs (B5.15), lung screening dose (B5.16), organ doses (B5.18), scan length outliers (B5.20), patient centering (B5.21).</summary>
public class BatchFiveCtDoseTests
{
    public BatchFiveCtDoseTests() => TestEnvironment.UseInvariantNumbers();

    private static DoseMonitoringStudy Study(string protocol = "CT CHEST", double? ctdi = 10, double? dlp = 300, int unit = 1, double? ssde = null, double? length = null,
        bool derived = false, double? weight = null, string? region = null, int day = 1) => new()
    {
        UnitId = unit, Protocol = protocol, TargetRegion = region, CtdivolMgy = ctdi, DlpMgyCm = dlp, SsdeMgy = ssde, PhantomCm = 32, ScanLengthCm = length, ScanLengthDerived = derived,
        PatientWeightKg = weight, StudyDate = new DateTime(2026, 11, day), StudyUidHash = Guid.NewGuid().ToString("N")
    };

    // ------------------------------------------------------------------ AAPM 204 size conversion

    [Fact]
    public void The_ssde_factor_is_the_report_204_fit_and_inverts()
    {
        Assert.Equal(3.704369 * Math.Exp(-0.03671937 * 32), DoseSsde.Factor(32), 9);
        Assert.Equal(1.874799 * Math.Exp(-0.03871313 * 16), DoseSsde.Factor(16, 16), 9);
        Assert.Equal(25.0, DoseSsde.DiameterOf(DoseSsde.Factor(25))!.Value, 9);
        Assert.Null(DoseSsde.DiameterOf(DoseSsde.Factor(60)));   // outside the report's range
        Assert.Null(DoseSsde.DiameterFrom(null, 5, 32));
        // A smaller patient may receive less CTDIvol for the same size-specific dose.
        Assert.True(DoseSsde.ScaledLimit(3, 30, 24) < 3 && DoseSsde.ScaledLimit(3, 30, 36) > 3);
        Assert.Equal(3, DoseSsde.ScaledLimit(3, 30, 30), 9);
    }

    // ------------------------------------------------------------------ B5.16

    [Fact]
    public void The_lung_screening_limit_is_scaled_to_the_size_the_scanner_reports()
    {
        var settings = LungScreeningSettings.Default;
        var f24 = DoseSsde.Factor(24);
        var scaled = 3.0 * DoseSsde.Factor(25) / f24;
        Assert.Equal(2.892, scaled, 3);   // the standard size is a water-equivalent diameter of 25 cm

        var above = LungScreeningDose.Evaluate(Study("LCS LOW DOSE CHEST", ctdi: 3.0, ssde: 3.0 * f24), settings);
        var within = LungScreeningDose.Evaluate(Study("LCS LOW DOSE CHEST", ctdi: 2.8, ssde: 2.8 * f24), settings);
        Assert.Equal(LungScreeningStatus.Above, above.Status);
        Assert.Equal(LungScreeningStatus.Within, within.Status);
        Assert.Equal(24.0, above.DiameterCm!.Value, 6);
        Assert.Equal(scaled, above.LimitMgy!.Value, 9);

        // No SSDE: the unscaled limit, and the exam says its size is unknown.
        Assert.Equal(LungScreeningStatus.WithinSizeUnknown, LungScreeningDose.Evaluate(Study(ctdi: 2.9), settings).Status);
        Assert.Equal(LungScreeningStatus.AboveSizeUnknown, LungScreeningDose.Evaluate(Study(ctdi: 3.2), settings).Status);
        Assert.Equal(LungScreeningStatus.NoDose, LungScreeningDose.Evaluate(Study(ctdi: null), settings).Status);
    }

    [Fact]
    public void Screening_protocols_are_found_by_the_keywords_and_rolled_up_by_scanner_with_the_size_coverage()
    {
        var settings = LungScreeningSettings.Default;
        Assert.True(LungScreeningDose.IsScreening(Study("Lung Cancer Screening LDCT"), settings.Keywords));
        Assert.True(LungScreeningDose.IsScreening(Study("Chest", region: "low dose lung"), settings.Keywords));
        Assert.False(LungScreeningDose.IsScreening(Study("CT ABDOMEN PELVIS"), settings.Keywords));

        var f = DoseSsde.Factor(30);
        var studies = new[]
        {
            Study("LCS", ctdi: 2, ssde: 2 * f, unit: 1), Study("LCS", ctdi: 4, ssde: 4 * f, unit: 1), Study("LCS", ctdi: 2.5, unit: 2), Study("CT ABDOMEN", ctdi: 20, unit: 2)
        };
        var exams = LungScreeningDose.Exams(studies, settings);
        Assert.Equal(3, exams.Count);
        var rows = LungScreeningDose.ByScanner(exams, s => $"CT {s.UnitId}");
        Assert.Equal("All scanners", rows[0].Scanner);
        Assert.Equal((3, 3, 2, 1), (rows[0].Exams, rows[0].Checked, rows[0].SizeKnown, rows[0].Above));
        Assert.Equal(100.0 * 2 / 3, rows[0].CompliantPercent!.Value, 6);
        Assert.Equal(100.0 * 2 / 3, rows[0].CoveragePercent!.Value, 6);
        Assert.Equal("Fail", rows.First(r => r.Scanner == "CT 1").StateClass);
        Assert.Equal("Pass", rows.First(r => r.Scanner == "CT 2").StateClass);
    }

    // ------------------------------------------------------------------ B5.20

    [Fact]
    public void A_scan_much_longer_than_its_protocol_is_flagged_and_a_small_protocol_is_not_judged()
    {
        var studies = Enumerable.Range(0, 20).Select(i => Study(length: 30, day: 1 + i % 20)).ToList();
        var long1 = Study(length: 45);
        studies.Add(long1);
        studies.AddRange(Enumerable.Range(0, 3).Select(_ => Study("CT HEAD", length: 18)));
        studies.Add(Study("CT HEAD", length: 60));   // only 4 head studies: fewer than the minimum

        var (rows, flags) = ScanLengthOutliers.Analyse(studies, ScanLengthSettings.Default);
        var chest = rows.Single(r => r.Protocol == "CT CHEST");
        Assert.Equal(30, chest.Median!.Value, 9);
        Assert.Equal(1, chest.Flagged);
        Assert.Equal(39, chest.Threshold!.Value, 9);   // the higher of the 95th percentile (30) and 1.3 × the median (39): both must be exceeded
        var flag = Assert.Single(flags);
        Assert.Same(long1, flag.Study);
        Assert.Contains("× the median", flag.Why);
        Assert.False(rows.Single(r => r.Protocol == "CT HEAD").EnoughStudies);
        Assert.Equal("—", rows.Single(r => r.Protocol == "CT HEAD").FlaggedText);
    }

    [Fact]
    public void Scan_length_comes_from_the_report_else_dlp_over_ctdivol_and_each_test_can_be_turned_off()
    {
        Assert.Equal((25.0, false), ScanLengthOutliers.LengthOf(Study(length: 25))!.Value);
        Assert.Equal((30.0, true), ScanLengthOutliers.LengthOf(Study(ctdi: 10, dlp: 300))!.Value);
        Assert.Null(ScanLengthOutliers.LengthOf(Study(ctdi: null, dlp: 300)));

        var studies = Enumerable.Range(0, 19).Select(_ => Study(length: 30)).Append(Study(length: 36)).ToList();   // 1.2 × the median
        Assert.Empty(ScanLengthOutliers.Analyse(studies, new ScanLengthSettings(null, 1.3, 10)).Flags);          // the multiple only: 36 < 39
        Assert.Single(ScanLengthOutliers.Analyse(studies, new ScanLengthSettings(95, null, 10)).Flags);          // the percentile only: 36 > 30
        Assert.Contains("percentile", ScanLengthOutliers.Analyse(studies, new ScanLengthSettings(95, null, 10)).Flags[0].Why);
    }

    [Fact]
    public void The_rdsr_scanning_length_is_read_and_the_longest_scan_counts_without_the_localizer()
    {
        var ds = SyntheticRdsr.Ct("1.2.3.4", new[]
        {
            new SyntheticRdsr.Acquisition("Scout", "Chest", 0.1, 5, ScanLengthMm: 600, Localizer: true),
            new SyntheticRdsr.Acquisition("Chest", "Chest", 8, 240, ScanLengthMm: 300),
            new SyntheticRdsr.Acquisition("Chest late", "Chest", 4, 80, ScanLengthMm: 200),
        }, dlpTotal: 325);
        var study = RdsrReader.Read(ds)!;
        Assert.Equal(30.0, study.ScanLengthCm!.Value, 9);
        Assert.False(study.ScanLengthDerived);

        var without = RdsrReader.Read(SyntheticRdsr.Ct("1.2.3.5", new[] { new SyntheticRdsr.Acquisition("Chest", "Chest", 10, 300) }))!;
        Assert.Equal(30.0, without.ScanLengthCm!.Value, 9);   // DLP ÷ CTDIvol
        Assert.True(without.ScanLengthDerived);
    }

    [Fact]
    public void The_scan_length_is_stored_with_the_study()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        var (_, unit) = db.AddSiteAndUnit(serial: "CT-9");
        var report = RdsrReader.Read(SyntheticRdsr.Ct("1.9.9.9", new[] { new SyntheticRdsr.Acquisition("Chest", "Chest", 8, 240, ScanLengthMm: 300) }, deviceSerial: "CT-9"))!;
        DoseMonitoringStudies.Import(new[] { report }, new[] { unit }, null, "Admin");
        var stored = DoseMonitoringStudies.ForUnits(new[] { unit.id!.Value }).Single();
        Assert.Equal((30.0, false), (stored.ScanLengthCm!.Value, stored.ScanLengthDerived));
    }

    // ------------------------------------------------------------------ B5.15

    private static List<DoseMonitoringStudy> Scanner(int unit, int exams, double ctdi, double dlp, double? weight = null) =>
        Enumerable.Range(0, exams).Select(i => Study(ctdi: ctdi - 1 + 2.0 * i / Math.Max(1, exams - 1), dlp: dlp - 10 + 20.0 * i / Math.Max(1, exams - 1), unit: unit, weight: weight)).ToList();

    [Fact]
    public void A_local_drl_is_the_75th_percentile_of_the_scanners_typical_values_and_needs_enough_of_them()
    {
        var studies = Scanner(1, 10, 10, 300, 70).Concat(Scanner(2, 10, 12, 330, 70)).Concat(Scanner(3, 10, 14, 360, 70)).Concat(Scanner(4, 9, 30, 900, 70)).ToList();   // scanner 4 has too few exams
        var settings = new TypicalValueSettings(10, 3, [30, 50, 90]);
        var rows = DoseTypicalValues.Compute(studies, s => $"CT {s.UnitId}", settings, withEntities: true);

        var summary = rows.Single(r => r.IsSummary);
        Assert.Equal((4, 3, 39), (summary.Entities, summary.QualifyingEntities, summary.Exams));
        Assert.Equal(12, summary.CtdivolTypical!.Value, 9);       // median of 10, 12, 14
        Assert.Equal(13, summary.CtdivolLocalDrl!.Value, 9);      // 75th percentile of 10, 12, 14
        Assert.Equal(345, summary.DlpLocalDrl!.Value, 9);
        Assert.Equal(TypicalLabel.LocalDrl, summary.Label);
        Assert.Equal(12, summary.CtdivolAchievable!.Value, 9);
        Assert.Equal("Chest", summary.National!.Exam);
        Assert.Equal(5, rows.Count);
        Assert.Equal(TypicalLabel.TooFewExams, rows.Single(r => r.Entity == "CT 4").Label);

        // Fewer scanners than the minimum: typical values, never a DRL.
        var few = DoseTypicalValues.Compute(studies, s => $"CT {s.UnitId}", settings with { MinimumEntities = 4 }, false).Single();
        Assert.Equal(TypicalLabel.TypicalValue, few.Label);
        Assert.Equal("—", few.LocalDrlText);
        Assert.Contains("too few scanners", few.LabelText);
    }

    [Fact]
    public void The_national_drl_is_shown_only_beside_the_standard_adult_band_and_the_defaults_ask_for_many_exams_and_scanners()
    {
        Assert.Equal((30, 10), (TypicalValueSettings.Default.MinimumExams, TypicalValueSettings.Default.MinimumEntities));
        var settings = new TypicalValueSettings(10, 1, [30, 50, 90]);
        var row = (double? weight) => DoseTypicalValues.Compute(Scanner(1, 10, 10, 300, weight), _ => "CT 1", settings, false).Single();
        Assert.NotNull(row(70).National);
        Assert.Null(row(null).National);   // weight unknown
        Assert.Null(row(20).National);     // paediatric
        Assert.Null(row(120).National);    // not the standard size
    }

    [Fact]
    public void Patients_are_grouped_into_size_bands_by_weight()
    {
        var edges = new[] { 30.0, 50, 90 };
        Assert.Equal("Under 30 kg", DoseTypicalValues.BandOf(12, edges));
        Assert.Equal("30–50 kg", DoseTypicalValues.BandOf(30, edges));
        Assert.Equal("50–90 kg", DoseTypicalValues.BandOf(70, edges));
        Assert.Equal("90 kg and over", DoseTypicalValues.BandOf(120, edges));
        Assert.Equal(DoseTypicalValues.Unknown, DoseTypicalValues.BandOf(null, edges));

        var studies = Scanner(1, 10, 10, 300, weight: 70).Concat(Scanner(1, 10, 25, 700, weight: 120)).ToList();
        var rows = DoseTypicalValues.Compute(studies, _ => "CT 1", new TypicalValueSettings(10, 1, edges), false);
        Assert.Equal(2, rows.Count);
        Assert.Contains(rows, r => r.Band == "50–90 kg" && Math.Abs(r.CtdivolTypical!.Value - 10) < 1e-9);
        Assert.Contains(rows, r => r.Band == "90 kg and over" && Math.Abs(r.CtdivolTypical!.Value - 25) < 1e-9);
    }

    [Fact]
    public void A_practice_drl_set_is_saved_dated_and_comes_back_with_its_rows()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        var studies = Scanner(1, 10, 10, 300).Concat(Scanner(2, 10, 12, 330)).Concat(Scanner(3, 10, 14, 360)).ToList();
        var rows = DoseTypicalValues.Compute(studies, s => $"CT {s.UnitId}", new TypicalValueSettings(10, 3, [30, 50, 90]), true);

        DoseDrlSets.Save("Spring set", "All sites", "scanner", "at least 10 exams", rows, "Admin");
        var set = Assert.Single(DoseDrlSets.All());
        Assert.Equal("Spring set", set.Name);
        var back = Assert.Single(set.Rows);   // the scanner rows are not kept
        Assert.Equal(13, back.CtdivolLocalDrl!.Value, 9);
        Assert.Equal(TypicalLabel.LocalDrl, back.Label);
        Assert.Contains(DoseDrlSets.CsvRows(set), r => r.Any(c => c?.StartsWith("Practice DRL set: Spring set") == true));
        DoseDrlSets.Delete(set.Id!.Value);
        Assert.Empty(DoseDrlSets.All());
    }

    // ------------------------------------------------------------------ B5.21

    /// <summary>A body-shaped ellipse (semi-axes in mm) centred <paramref name="downMm"/> below the image centre, with a thin table strip touching its underside.</summary>
    private static float[] Phantom(int size, double pixelMm, double semiLateral, double semiAp, double downMm, double rightMm = 0, bool table = true)
    {
        var hu = new float[size * size];
        var centre = (size - 1) / 2.0;
        var bodyBottom = centre * pixelMm + downMm + semiAp;
        for (var r = 0; r < size; r++)
            for (var c = 0; c < size; c++)
            {
                double y = r * pixelMm - centre * pixelMm - downMm, x = c * pixelMm - centre * pixelMm - rightMm;
                var inside = x * x / (semiLateral * semiLateral) + y * y / (semiAp * semiAp) <= 1;
                var yMm = r * pixelMm;
                var onTable = table && yMm > bodyBottom && yMm <= bodyBottom + 6 && Math.Abs(x) < 200;
                hu[r * size + c] = inside ? 40f : onTable ? 100f : -1000f;
            }

        return hu;
    }

    [Fact]
    public void A_patient_30_mm_too_low_is_measured_without_the_table_pulling_the_centroid()
    {
        var m = PatientCentering.Measure(Phantom(256, 2, 150, 100, 30), 256, 256, 2)!;
        Assert.Equal(30, m.VerticalMm, 1.5);
        Assert.Equal(0, m.LateralMm, 1.5);
        Assert.InRange(m.ApMm, 196, 210);   // the 2 mm grid and the opening cost a few mm at the edges
        Assert.InRange(m.LateralExtentMm, 296, 310);
        Assert.False(m.LateralClipped);

        var high = PatientCentering.Measure(Phantom(256, 2, 150, 100, -25, rightMm: 20), 256, 256, 2)!;
        Assert.Equal(-25, high.VerticalMm, 1.5);
        Assert.Equal(20, high.LateralMm, 1.5);

        // A finer matrix gives the same answer.
        Assert.Equal(30, PatientCentering.Measure(Phantom(512, 1, 150, 100, 30), 512, 512, 1)!.VerticalMm, 1.5);
    }

    [Fact]
    public void An_image_with_no_patient_or_one_cut_off_at_the_top_is_not_measured()
    {
        Assert.Null(PatientCentering.Measure(Enumerable.Repeat(-1000f, 256 * 256).ToArray(), 256, 256, 2));
        Assert.Null(PatientCentering.Measure(Phantom(256, 2, 150, 100, -165), 256, 256, 2));   // the patient reaches the top of the image
        Assert.Null(PatientCentering.Measure(new float[10], 5, 2, 2));
        var series = PatientCentering.Median([new CenteringMeasure(10, 0, 200, 300, false), new CenteringMeasure(30, 0, 220, 300, false), new CenteringMeasure(12, 0, 210, 300, true)])!;
        Assert.Equal(12, series.VerticalMm);
        Assert.Equal(210, series.ApMm);
        Assert.Null(PatientCentering.Median([]));
    }

    private static CenteringSeries Series(int unit, double v, int day, string protocol = "CT CHEST", string? hash = null) => new()
    {
        UnitId = unit, VerticalMm = v, LateralMm = 0, ApMm = 220, Protocol = protocol, SeriesDate = new DateTime(2026, 10, 1).AddDays(day), SeriesKeyHash = hash ?? Guid.NewGuid().ToString("N")
    };

    [Fact]
    public void The_spread_the_share_off_centre_and_the_trend_are_worked_out_per_scanner_and_protocol()
    {
        var older = Enumerable.Range(0, 6).Select(i => Series(1, 20 + i, i));                  // median 22.5, long ago
        var recent = Enumerable.Range(0, 6).Select(i => Series(1, 5 + i, 100 + i));           // median 7.5, the last 90 days
        var other = Enumerable.Range(0, 4).Select(i => Series(2, -4 + i, i, "CT HEAD"));
        var rows = CenteringAudit.Rows(older.Concat(recent).Concat(other), id => $"CT {id}", limitMm: 10);

        var total = rows.First(r => r.Scanner == "CT 1" && r.IsTotal);
        Assert.Equal(12, total.Series);
        Assert.Equal(15, total.MedianVerticalMm, 9);   // the middle two of 12 values are 10 and 20
        Assert.Equal(50, total.OutsidePercent, 9);        // the six older ones are above 10 mm
        Assert.Equal(50, total.LowPercent, 9);
        Assert.Contains("7.5", total.TrendText);
        Assert.Contains("22.5", total.TrendText);
        Assert.Equal("Fail", total.StateClass);
        var head = rows.Single(r => r.Scanner == "CT 2" && !r.IsTotal);
        Assert.Equal("CT HEAD", head.Protocol);
        Assert.Equal("Pass", head.StateClass);
        Assert.Contains(CenteringAudit.CsvRows(rows), r => r.Any(c => c?.Contains("Li et al.") == true));
    }

    [Fact]
    public void The_audit_is_off_for_every_unit_until_one_is_switched_on_and_a_series_is_stored_once()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        var (_, unit) = db.AddSiteAndUnit(serial: "CT-5");
        Assert.Empty(CenteringAudit.EnabledUnits());
        CenteringAudit.SetEnabled(unit.id!.Value, true, "Admin");
        Assert.Equal([unit.id.Value], CenteringAudit.EnabledUnits());
        CenteringAudit.SetEnabled(unit.id.Value, false, "Admin");
        Assert.Empty(CenteringAudit.EnabledUnits());

        Assert.True(CenteringAudit.Add(Series(unit.id.Value, 12, 1, hash: "abc")));
        Assert.False(CenteringAudit.Add(Series(unit.id.Value, 99, 2, hash: "abc")));
        var stored = Assert.Single(CenteringAudit.ForUnits([unit.id.Value]));
        Assert.Equal(12, stored.VerticalMm);
    }

    private static string WriteSeries(string folder, int slices, double downMm, string serial, string modality = "CT", string imageType = "ORIGINAL\\PRIMARY\\AXIAL", string? uid = null, double? dccY = 0, string orientation = "1\\0\\0\\0\\1\\0", int acquisition = 1)
    {
        var seriesUid = uid ?? DicomUID.Generate().UID;
        var hu = Phantom(128, 4, 150, 100, downMm);
        var bytes = new byte[hu.Length * 2];
        for (var i = 0; i < hu.Length; i++) BitConverter.GetBytes((short)hu[i]).CopyTo(bytes, i * 2);
        for (var n = 1; n <= slices; n++)
        {
            var ds = new DicomDataset(DicomTransferSyntax.ExplicitVRLittleEndian)
            {
                { DicomTag.SOPClassUID, DicomUID.CTImageStorage }, { DicomTag.SOPInstanceUID, DicomUID.Generate().UID }, { DicomTag.StudyInstanceUID, "1.2.9" },
                { DicomTag.SeriesInstanceUID, seriesUid }, { DicomTag.Modality, modality }, { DicomTag.PatientName, "DOE^JOHN" }, { DicomTag.PatientID, "MRN-1" },
                { DicomTag.StudyDate, "20261105" }, { DicomTag.DeviceSerialNumber, serial }, { DicomTag.StationName, "CT1" }, { DicomTag.ProtocolName, "CHEST ROUTINE" },
                { DicomTag.ImageType, imageType.Split('\\') }, { DicomTag.InstanceNumber, n.ToString(CultureInfo.InvariantCulture) },
                { DicomTag.KVP, "120" }, { DicomTag.TableHeight, "-85" }, { DicomTag.AcquisitionNumber, acquisition.ToString(CultureInfo.InvariantCulture) },
                { DicomTag.Rows, (ushort)128 }, { DicomTag.Columns, (ushort)128 }, { DicomTag.PixelSpacing, "4\\4" }, { DicomTag.SliceThickness, "5" },
                { DicomTag.ImagePositionPatient, $"-254\\-254\\{n * 5}" }, { DicomTag.ImageOrientationPatient, orientation },
                { DicomTag.PhotometricInterpretation, "MONOCHROME2" }, { DicomTag.SamplesPerPixel, (ushort)1 }, { DicomTag.BitsAllocated, (ushort)16 }, { DicomTag.BitsStored, (ushort)16 },
                { DicomTag.HighBit, (ushort)15 }, { DicomTag.PixelRepresentation, (ushort)1 }, { DicomTag.RescaleSlope, "1" }, { DicomTag.RescaleIntercept, "0" },
            };
            if (dccY is { } y) ds.AddOrUpdate(DicomTag.DataCollectionCenterPatient, 0.0, y, n * 5.0);
            var pixels = DicomPixelData.Create(ds, true);
            pixels.AddFrame(new MemoryByteBuffer(bytes));
            SyntheticRdsr.Save(ds, Path.Combine(folder, seriesUid, $"{n:D3}.dcm"));
        }

        return Path.Combine(folder, seriesUid);
    }

    [Fact]
    public void A_received_series_gives_only_numbers_for_an_audited_unit_and_nothing_for_another()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        var (_, unit) = db.AddSiteAndUnit(serial: "CT-5");
        var folder = Path.Combine(Path.GetTempPath(), "olympus-centering-" + Guid.NewGuid().ToString("N"));
        try
        {
            var series = WriteSeries(folder, 8, 24, "CT-5");
            var stored = new List<CenteringSeries>();
            Assert.Equal(CenteringOutcome.NotEnabled, CenteringAuditService.Process(series, [], stored.Add_));
            Assert.Equal(CenteringOutcome.Added, CenteringAuditService.Process(series, [unit], stored.Add_));
            var s = Assert.Single(stored);
            Assert.Equal(unit.id, s.UnitId);
            Assert.InRange(s.VerticalMm, 22, 27);
            Assert.Equal("CHEST ROUTINE", s.Protocol);
            Assert.Equal(-85, s.TableHeightMm);
            Assert.Equal(120, s.Kvp);
            Assert.NotEqual("DOE^JOHN", s.SeriesKeyHash);
            Assert.Equal(64, s.SeriesKeyHash.Length);

            // Another serial matches no audited unit; a localizer, another modality and a short series are not audited.
            Assert.Equal(CenteringOutcome.Skipped, CenteringAuditService.Process(WriteSeries(folder, 8, 24, "OTHER-9"), [unit], stored.Add_));
            Assert.Equal(CenteringOutcome.Skipped, CenteringAuditService.Process(WriteSeries(folder, 8, 24, "CT-5", imageType: "ORIGINAL\\PRIMARY\\LOCALIZER"), [unit], stored.Add_));
            Assert.Equal(CenteringOutcome.Skipped, CenteringAuditService.Process(WriteSeries(folder, 8, 24, "CT-5", modality: "MR"), [unit], stored.Add_));
            Assert.Equal(CenteringOutcome.Skipped, CenteringAuditService.Process(WriteSeries(folder, 2, 24, "CT-5"), [unit], stored.Add_));
            Assert.Single(stored);
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void The_isocentre_is_the_data_collection_centre_not_the_image_centre()
    {
        var folder = Path.Combine(Path.GetTempPath(), "olympus-centering-" + Guid.NewGuid().ToString("N"));
        try
        {
            // The image centre is (0, 0); the patient sits 24 mm below it. With the isocentre 10 mm below the image centre the patient is 14 mm too low.
            var reading = CenteringAuditService.Read(WriteSeries(folder, 8, 24, "CT-5", dccY: 10), out _)!;
            Assert.InRange(reading.Measure.VerticalMm, 12, 17);
            Assert.InRange(CenteringAuditService.Read(WriteSeries(folder, 8, 24, "CT-5"), out _)!.Measure.VerticalMm, 22, 27);

            // No data collection centre: the isocentre is unknown, so nothing is measured.
            Assert.Null(CenteringAuditService.Read(WriteSeries(folder, 8, 24, "CT-5", dccY: null), out var skipped));
            Assert.False(skipped);

            // Known-answer shift: the isocentre 7 mm to the patient's left (x) and 3 mm down moves the measure by exactly that.
            var shifted = CenteringAuditService.RelativeToIsocentre(new CenteringMeasure(20, 5, 200, 300, false), [-254, -254, 0], [1, 0, 0, 0, 1, 0], 4, 128, 128, [7, 3]);
            Assert.Equal(20 - 3, shifted.VerticalMm, 9);
            Assert.Equal(5 - 7, shifted.LateralMm, 9);
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void Only_original_primary_axial_images_in_an_axial_plane_are_measured_and_one_acquisition_counts_once()
    {
        var folder = Path.Combine(Path.GetTempPath(), "olympus-centering-" + Guid.NewGuid().ToString("N"));
        try
        {
            Assert.Null(CenteringAuditService.Read(WriteSeries(folder, 8, 24, "CT-5", imageType: "DERIVED\\SECONDARY\\AXIAL"), out var skipped));
            Assert.True(skipped);
            Assert.Null(CenteringAuditService.Read(WriteSeries(folder, 8, 24, "CT-5", orientation: "1\\0\\0\\0\\0\\-1"), out skipped));   // a coronal reformat
            Assert.True(skipped);
            Assert.True(CenteringAuditService.IsAxialOrientation([-1, 0, 0, 0, 1, 0]));
            Assert.False(CenteringAuditService.IsAxialOrientation([0.9, 0.4, 0, 0, 1, 0]));

            // Two reconstructions (kernels) of one acquisition give the same key; another acquisition does not.
            var soft = CenteringAuditService.Read(WriteSeries(folder, 8, 24, "CT-5"), out _)!;
            var sharp = CenteringAuditService.Read(WriteSeries(folder, 8, 24, "CT-5"), out _)!;
            var later = CenteringAuditService.Read(WriteSeries(folder, 8, 24, "CT-5", acquisition: 2), out _)!;
            Assert.Equal(soft.SeriesUid, sharp.SeriesUid);
            Assert.NotEqual(soft.SeriesUid, later.SeriesUid);
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void Air_inside_the_body_does_not_pull_the_centroid()
    {
        var hu = Phantom(256, 2, 150, 100, 30);
        // a lung-like air cavity of 45 mm radius, 70 mm to the patient's right of the body centre: without hole filling the centroid moves left
        for (var r = 0; r < 256; r++)
            for (var c = 0; c < 256; c++)
            {
                double x = c * 2 - 127.5 * 2 - 70, y = r * 2 - 127.5 * 2 - 30;
                if (x * x + y * y < 45 * 45) hu[r * 256 + c] = -800f;
            }

        var m = PatientCentering.Measure(hu, 256, 256, 2)!;
        Assert.Equal(0, m.LateralMm, 1.5);
        Assert.Equal(30, m.VerticalMm, 1.5);
    }

    // ------------------------------------------------------------------ B5.18

    [Fact]
    public void The_placeholder_table_parses_round_trips_and_says_it_is_a_placeholder()
    {
        var table = OrganDoseTable.Placeholder;
        Assert.True(table.IsPlaceholder);
        Assert.Contains("PLACEHOLDER", table.Source);
        Assert.True(table.Organs.Count >= 10);
        var again = OrganDoseTable.Parse(table.ToText(), out var problem)!;
        Assert.Null(problem);
        Assert.Equal(table.Organs.Count, again.Organs.Count);
        Assert.Equal(table.Landmarks.Count, again.Landmarks.Count);
        Assert.True(again.IsPlaceholder);

        Assert.Null(OrganDoseTable.Parse("source; x\norgan; Lungs; 30; 20; 1; 5;\nlandmark; A; 0\nlandmark; B; 1", out problem));
        Assert.Contains("Line 2", problem);
        Assert.Null(OrganDoseTable.Parse("organ; Lungs; 20; 30; 1; 5;\nlandmark; A; 0\nlandmark; B; 1", out problem));
        Assert.Contains("source", problem);
        var real = OrganDoseTable.Parse("source; Published table X, 2020\nreference; 170; 30\nlandmark; A; 0\nlandmark; B; 50\norgan; Lungs; 10; 30; 1.2; 4;", out problem)!;
        Assert.False(real.IsPlaceholder);
        Assert.Equal((170, 30), (real.ReferenceHeightCm, real.ReferenceDiameterCm));
    }

    [Fact]
    public void Landmarks_move_with_the_height_like_the_organs_and_a_head_scan_uses_the_16_cm_fit_and_unknown_sex_has_no_sex_organ()
    {
        var table = OrganDoseTable.Parse("source; test table\nreference; 170; 32\nlandmark; A; 0\nlandmark; B; 100\n" +
                                         "organ; In; 31; 62; 1.2; 5;\norgan; Womb; 40; 50; 1; 5; F\norgan; Testes; 80; 85; 1; 5; M", out _)!;
        // A patient 10 % taller has the organ 10 % further down; the scan starting at the same landmark (30 cm) starts at 33 cm and the
        // organ at 34.1 to 68.2: the organ lies wholly in a 40 cm long scan from 33 cm.
        var tall = CtOrganDose.Compute(table, 10, 120, 30, 70, heightCm: 187).Single(d => d.Organ == "In");
        Assert.Equal(1.0, tall.InRangeShare, 6);
        Assert.Equal(12, tall.DoseMgy, 6);
        // The scan landmark 34 cm is 37.4 cm on this patient, below the organ's top at 34.1 cm: without the scaling the organ would count as wholly inside.
        Assert.True(CtOrganDose.Compute(table, 10, 120, 34, 80, heightCm: 187).Single(d => d.Organ == "In").InRangeShare < 1);

        var body = CtOrganDose.Compute(table, 10, 120, 30, 70, diameterCm: 18).Single(d => d.Organ == "In").DoseMgy;
        var head = CtOrganDose.Compute(table, 10, 120, 30, 70, diameterCm: 18, phantomCm: 16).Single(d => d.Organ == "In").DoseMgy;
        Assert.Equal(12 * DoseSsde.Factor(18, 32) / DoseSsde.Factor(32, 32), body, 9);
        Assert.Equal(12 * DoseSsde.Factor(18, 16) / DoseSsde.Factor(32, 16), head, 9);

        var unknown = CtOrganDose.Compute(table, 10, 120, 0, 100, includeSexSpecific: false);
        Assert.DoesNotContain(unknown, d => d.Organ is "Womb" or "Testes");
        Assert.Contains(unknown, d => d.Organ == "In");
        Assert.Contains("PLACEHOLDER", CtOrganDose.PlaceholderLabel);
    }

    [Fact]
    public void Organ_dose_is_ctdivol_times_the_coefficient_inside_the_scan_and_falls_off_outside_it()
    {
        var table = OrganDoseTable.Parse("source; test table\nreference; 175; 32\nlandmark; A; 0\nlandmark; B; 100\nkvp; 80; 0.8\nkvp; 120; 1\n" +
                                         "organ; In; 31; 62; 1.2; 5;\norgan; Out; 2; 20; 1; 5;\norgan; Half; 20; 40; 1; 5;\norgan; Womb; 40; 50; 1; 5; F", out _)!;
        var doses = CtOrganDose.Compute(table, 10, 120, 30, 70).ToDictionary(d => d.Organ, d => d.DoseMgy);
        Assert.Equal(12, doses["In"], 9);      // 10 mGy × 1.2, wholly inside the scan
        // Brain-like: the mean of e^(−distance ÷ 5) over 2 to 20 cm with the scan starting at 30 cm.
        var expected = 10 * 5.0 / 18 * (Math.Exp(-10 / 5.0) - Math.Exp(-28 / 5.0));
        Assert.Equal(expected, doses["Out"], 2);
        Assert.True(doses["Half"] > doses["Out"] && doses["Half"] < 10);
        Assert.Equal(1.0, CtOrganDose.Compute(table, 10, 120, 30, 70).Single(d => d.Organ == "In").InRangeShare);

        Assert.Equal(8, CtOrganDose.Compute(table, 10, 80, 30, 70).Single(d => d.Organ == "Womb").DoseMgy, 9);   // the 80 kV factor
        Assert.Equal(9, CtOrganDose.Compute(table, 10, 100, 30, 70).Single(d => d.Organ == "Womb").DoseMgy, 9);  // interpolated
        Assert.DoesNotContain(CtOrganDose.Compute(table, 10, 120, 30, 70, sex: "M"), d => d.Organ == "Womb");     // an organ of the other sex
        Assert.Contains(CtOrganDose.Compute(table, 10, 120, 30, 70, sex: "F"), d => d.Organ == "Womb");

        // A smaller patient (effective diameter 24 cm against the reference 32) gets more per CTDIvol, by the AAPM 204 ratio.
        var small = CtOrganDose.Compute(table, 10, 120, 30, 70, diameterCm: 24).ToDictionary(d => d.Organ, d => d.DoseMgy);
        Assert.Equal(doses["In"] * DoseSsde.Factor(24) / DoseSsde.Factor(32), small["In"], 9);
        Assert.Empty(CtOrganDose.Compute(table, 0, 120, 30, 70));
        Assert.Empty(CtOrganDose.Compute(table, 10, 120, 70, 30));
    }

    [Fact]
    public void A_scan_is_placed_on_the_body_from_the_protocol_words_and_its_length()
    {
        var table = OrganDoseTable.Placeholder;
        var range = CtOrganDose.RangeFor(table, "CT CHEST WITH CONTRAST", null, 30)!.Value;
        Assert.Equal(("Lung apex", 31, 61), (range.StartName, range.Start, range.End));
        Assert.Null(CtOrganDose.RangeFor(table, "SPINE", null, 30));
        Assert.Equal("Vertex", CtOrganDose.RangeFor(table, "x", "Head", 20)!.Value.StartName);
    }

    [Fact]
    public void The_organ_calculator_names_the_placeholder_in_its_answer()
    {
        var calculator = PhysicsCalculators.Create().Single(c => c.Name == "Organ dose (CT)");
        calculator.Fields[0].Text = "10";
        Assert.True(calculator.HasResults);
        Assert.Contains("PLACEHOLDER", calculator.Problem);
        Assert.Contains("±20", calculator.Problem);
        Assert.Contains(calculator.Results, r => r.Label.StartsWith("Lungs", StringComparison.Ordinal) && r.Label.Contains("PLACEHOLDER — not organ dose", StringComparison.Ordinal));
        Assert.DoesNotContain(calculator.Results, r => r.Label == "Testes");   // the default patient is female
        Assert.All(calculator.Results, r => Assert.Equal("mGy", r.Unit));
    }

    [Fact]
    public void The_practice_table_and_the_settings_are_kept_and_brought_back()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        using (var c = Olympus_2.Data.Db.Open())
            Olympus_2.Data.Db.Execute(c, "CREATE TABLE IF NOT EXISTS AppSettings (Key TEXT NOT NULL PRIMARY KEY, Value TEXT, Uid TEXT)");
        Assert.True(OrganDoseTable.Read().IsPlaceholder);
        OrganDoseTable.Save("source; Published table X\nlandmark; A; 0\nlandmark; B; 50\norgan; Lungs; 10; 30; 1.2; 4;");
        Assert.Equal("Published table X", OrganDoseTable.Read().Source);
        OrganDoseTable.Save(null);
        Assert.True(OrganDoseTable.Read().IsPlaceholder);

        LungScreeningSettings.Save("LCS, SCREEN", 2.5, 28);
        var lung = LungScreeningSettings.Read();
        Assert.Equal((2.5, 28.0), (lung.LimitMgy, lung.StandardDiameterCm));
        Assert.Equal(["LCS", "SCREEN"], lung.Keywords);
        LungScreeningSettings.Save(null, null, null);
        Assert.Equal(3.0, LungScreeningSettings.Read().LimitMgy);

        ScanLengthSettings.Save(null, 1.5, 8);   // the percentile test turned off
        var length = ScanLengthSettings.Read();
        Assert.Equal((null, 1.5, 8), (length.Percentile, length.Multiple, length.MinimumStudies));
        TypicalValueSettings.Save(12, 4, "40, 80");
        var typical = TypicalValueSettings.Read();
        Assert.Equal((12, 4, "40, 80"), (typical.MinimumExams, typical.MinimumEntities, typical.EdgeText));
        CenteringAudit.SaveLimitMm(15);
        Assert.Equal(15, CenteringAudit.ReadLimitMm());
    }
}

internal static class StoreExtensions
{
    /// <summary>The store callback for a list: adds and says it was new.</summary>
    public static bool Add_(this List<CenteringSeries> list, CenteringSeries s)
    {
        list.Add(s);
        return true;
    }
}
