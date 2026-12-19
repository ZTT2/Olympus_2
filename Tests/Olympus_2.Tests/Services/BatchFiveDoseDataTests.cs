using System.Globalization;
using Avalonia.Headless.XUnit;
using FellowOakDicom;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services.Dicom;
using Olympus_2.Tests.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Services;

/// <summary>Batch 5 group G5: breast dose cross-check (B5.17), MR protocol SAR library (B5.19), fluoroscopy dose by operator (B5.22).</summary>
public class BatchFiveDoseDataTests
{
    public BatchFiveDoseDataTests() => TestEnvironment.UseInvariantNumbers();

    // ------------------------------------------------------------------ B5.17

    private static MammoExam Exam(double thicknessMm = 50, double kvp = 28, double mas = 100, string target = "Mo", string filter = "Mo", double? agd = null,
        bool tomo = false, int unit = 1, string key = "k") => new()
    {
        UnitId = unit, ExamKeyHash = key, ThicknessMm = thicknessMm, Kvp = kvp, Mas = mas, Target = target, Filter = filter, HeaderAgdMgy = agd, IsTomo = tomo,
        StudyDate = new DateTime(2026, 11, 2)
    };

    private static readonly BreastUnitInputs Unit = new() { OutputMgyPerMas = 0.1, OutputKvp = 28, HvlMm = 0.40 };

    [Fact]
    public void The_factor_tables_interpolate_in_thickness_and_hvl()
    {
        var f = BreastDoseFactors.Default;
        Assert.Equal(0.209, f.GFactor(5.0, 0.40), 6);
        // Halfway between 3 and 4 cm and between HVL 0.30 and 0.35: the mean of the four corners.
        Assert.Equal((0.274 + 0.309 + 0.207 + 0.235) / 4, f.GFactor(3.5, 0.325), 6);
        Assert.Equal(0.390, f.GFactor(1.0, 0.30), 6);    // thinner than the table: the first row
        Assert.Equal(0.139, f.GFactor(12, 0.60), 6);     // thicker and wider than the table (11 cm is the last row): the last cell
        Assert.Equal(0.172, f.GFactor(9, 0.60), 6);      // 9 cm: the reviewer-recalled end value
        Assert.Equal(0.069, f.GFactor(11, 0.30), 6);
        Assert.Equal(1.042, f.SFactor("Tungsten", "Rhodium"));
        Assert.Null(f.SFactor("Cu", "Cu"));
    }

    [Fact]
    public void The_factor_text_round_trips_and_names_the_bad_line()
    {
        var f = BreastDoseFactors.Default;
        var again = BreastDoseFactors.Parse(f.ToText(), out var problem)!;
        Assert.Null(problem);
        Assert.Equal(f.GFactor(4.5, 0.45), again.GFactor(4.5, 0.45), 9);
        Assert.Equal(f.S.Count, again.S.Count);

        Assert.Null(BreastDoseFactors.Parse("HVL: 0.3 0.4\ng 2.0: 0.39", out problem));
        Assert.Contains("one value per HVL column", problem);
        Assert.Null(BreastDoseFactors.Parse("HVL: 0.3 0.4\ng 2.0: x y", out problem));
        Assert.Contains("not a positive number", problem);
    }

    [Fact]
    public void The_estimate_is_output_times_mas_times_inverse_square_times_g_c_s()
    {
        var e = BreastDoseModel.Estimate(Exam(), Unit, BreastDoseFactors.Default)!;
        var k = 0.1 * 100 * Math.Pow((66 - 4.5) / (66 - 5.0), 2);
        Assert.Equal(k, e.KMgy, 9);
        Assert.Equal(k * 0.209 * 1 * 1.000, e.AgdMgy, 9);
        Assert.Contains("= ", e.Working);

        // A higher kVp raises the output by (kVp ÷ measured kVp)^exponent; W/Rh brings its s factor; tomosynthesis its T.
        var w = BreastDoseModel.Estimate(Exam(kvp: 31, target: "W", filter: "Rh", tomo: true), Unit, BreastDoseFactors.Default)!;
        Assert.Equal(k * Math.Pow(31.0 / 28, 2) * 0.209 * 1.042, w.AgdMgy, 9);

        Assert.Null(BreastDoseModel.Estimate(Exam(), new BreastUnitInputs { HvlMm = 0.4 }, BreastDoseFactors.Default));      // no output
        Assert.Null(BreastDoseModel.Estimate(Exam(), new BreastUnitInputs { OutputMgyPerMas = 0.1 }, BreastDoseFactors.Default));   // no HVL
        Assert.Null(BreastDoseModel.Estimate(Exam(thicknessMm: 0), Unit, BreastDoseFactors.Default));
    }

    [Fact]
    public void W_Al_has_an_s_factor_and_a_tomosynthesis_row_per_thickness_and_the_text_round_trips()
    {
        var f = BreastDoseFactors.Default;
        Assert.Equal(1.05, f.SFactor("Tungsten", "Aluminum"));
        Assert.Equal(1.05, f.SFactor("W", "Al", 5, tomo: false));
        Assert.Equal(1.145, f.SFactor("W", "Al", 5, tomo: true)!.Value, 6);
        Assert.Equal(1.21, f.SFactor("W", "Al", 9, tomo: true)!.Value, 6);          // beyond the last row: the last value
        Assert.Equal(1.042, f.SFactor("W", "Rh", 5, tomo: true));                    // no per-thickness rows: the plain s
        var again = BreastDoseFactors.Parse(f.ToText(), out var problem)!;
        Assert.Null(problem);
        Assert.Equal(1.145, again.SFactor("W", "Al", 5, tomo: true)!.Value, 6);
        Assert.Equal(1.05, again.SFactor("W", "Al"));
    }

    [Fact]
    public void An_exam_with_another_target_filter_than_the_measured_one_has_no_estimate_and_c_of_one_is_said()
    {
        var unit = Unit with { TargetFilter = "Mo/Mo" };
        var same = BreastDoseModel.Estimate(Exam(target: "Molybdenum", filter: "MOLY"), unit, BreastDoseFactors.Default);
        Assert.NotNull(same);
        Assert.Contains("50 % glandularity assumed (c = 1)", same!.Working);
        Assert.Contains(same.Notes, n => n.Contains("50 % glandularity", StringComparison.Ordinal));
        Assert.Null(BreastDoseModel.Estimate(Exam(target: "W", filter: "Rh"), unit, BreastDoseFactors.Default));
        var rows = BreastDoseReview.Review(new[] { Exam(target: "W", filter: "Rh", agd: 1.2, key: "x") }, _ => unit, BreastDoseFactors.Default);
        Assert.Contains("measured with Mo/Mo, this exam used W/Rh", rows[0].NoEstimateReason);
        Assert.Equal("Agrees (50 % glandularity assumed (c = 1))", BreastDoseReview.Review(new[] { Exam(key: "y", agd: BreastDoseModel.Estimate(Exam(), Unit, BreastDoseFactors.Default)!.AgdMgy) },
            _ => Unit, BreastDoseFactors.Default)[0].FlagText);
        Assert.Equal("Mo/Mo", BreastUnitInputs.Parse(unit.ToText()).TargetFilter);
    }

    [Fact]
    public void A_header_dose_far_from_the_estimate_is_flagged_and_a_close_one_is_not()
    {
        var estimate = BreastDoseModel.Estimate(Exam(), Unit, BreastDoseFactors.Default)!.AgdMgy;
        var rows = BreastDoseReview.Review(new[] { Exam(agd: estimate * 1.10, key: "a"), Exam(agd: estimate * 1.60, key: "b"), Exam(key: "c") },
            _ => Unit, BreastDoseFactors.Default, 25);

        Assert.False(rows[0].Differs);
        Assert.Equal(10, rows[0].DifferencePercent!.Value, 6);
        Assert.True(rows[1].Differs);
        Assert.Contains("differs", rows[1].FlagText);
        Assert.Null(rows[2].DifferencePercent);   // no header dose: nothing to compare
        Assert.Equal("Fail", rows[1].FlagClass);
    }

    [Fact]
    public void An_exposure_far_outside_its_thickness_bands_spread_is_an_outlier_only_with_enough_exposures()
    {
        var doses = new[] { 1.4, 1.5, 1.5, 1.6, 1.6, 1.7, 1.5, 1.6, 6.0 };
        var exams = doses.Select((d, i) => Exam(thicknessMm: 52 + i % 3, agd: d, key: $"k{i}")).ToList();
        var rows = BreastDoseReview.Review(exams, _ => new BreastUnitInputs(), BreastDoseFactors.Default);
        Assert.True(rows[^1].Outlier);
        Assert.Contains("50–60 mm", rows[^1].FlagText);
        Assert.DoesNotContain(rows.Take(8), r => r.Outlier);

        var few = BreastDoseReview.Review(exams.Take(5).Append(exams[^1]).ToList(), _ => new BreastUnitInputs(), BreastDoseFactors.Default);
        Assert.DoesNotContain(few, r => r.Outlier);   // six exposures: no spread yet
    }

    private static DicomDataset MammoReport(string studyUid, double thicknessMm = 50, double agdGy = 0.0016, bool tomo = false)
    {
        var ds = SyntheticRdsr.Ct(studyUid, Array.Empty<SyntheticRdsr.Acquisition>(), deviceSerial: "MG-1", accession: null);
        var evt = SyntheticRdsr.Container("113706", "Irradiation Event X-Ray Data", new[]
        {
            SyntheticRdsr.CodeItem("113721", "Irradiation Event Type", SyntheticRdsr.Code("113611", "DCM", tomo ? "Rotation" : "Stationary Acquisition")),
            SyntheticRdsr.CodeItem("111031", "Image View", SyntheticRdsr.Code("R-10242", "SRT", "cranio-caudal")),
            SyntheticRdsr.CodeItem("111027", "Image Laterality", SyntheticRdsr.Code("T-04030", "SRT", "Left")),
            SyntheticRdsr.Num("113733", "KVP", 29, "kV"),
            SyntheticRdsr.Num("113736", "Exposure", 82000, "uAs"),
            SyntheticRdsr.CodeItem("113734", "Anode Target Material", SyntheticRdsr.Code("C-1190E", "SRT", "Molybdenum")),
            SyntheticRdsr.Container("113771", "X-Ray Filters", new[] { SyntheticRdsr.CodeItem("113772", "X-Ray Filter Material", SyntheticRdsr.Code("C-120F9", "SRT", "Rhodium")) }),
            SyntheticRdsr.Num("111633", "Compression Thickness", thicknessMm, "mm"),
            SyntheticRdsr.Num("111632", "Average Glandular Dose", agdGy, "Gy"),
            SyntheticRdsr.Num("111636", "Entrance Exposure at RP", 5.2, "mGy"),
        });
        ds.AddOrUpdate(new DicomSequence(DicomTag.ContentSequence, ds.GetSequence(DicomTag.ContentSequence).Items.Append(evt).ToArray()));
        return ds;
    }

    [Fact]
    public void A_mammography_report_gives_its_events_with_units_converted()
    {
        var report = RdsrReader.Read(MammoReport("5.1"))!;
        var e = Assert.Single(report.MammoEvents);
        Assert.Equal((29.0, "Molybdenum", "Rhodium", 50.0), (e.Kvp, e.Target, e.Filter, e.ThicknessMm));
        Assert.Equal(82.0, e.Mas);                 // 82000 µAs
        Assert.Equal(1.6, e.HeaderAgdMgy!.Value, 9);   // 0.0016 Gy
        Assert.Equal(5.2, e.EsakMgy);
        Assert.Equal(("L", "cranio-caudal", false), (e.Laterality, e.View, e.IsTomo));
        Assert.True(RdsrReader.Read(MammoReport("5.2", tomo: true))!.MammoEvents[0].IsTomo);
        Assert.Empty(RdsrReader.Read(SyntheticRdsr.AbdomenPelvis("5.3"))!.MammoEvents);   // a CT report has none
    }

    [Fact]
    public void An_image_header_gives_the_exposure_and_its_organ_dose_is_read_as_decigray()
    {
        var ds = new DicomDataset(DicomTransferSyntax.ExplicitVRLittleEndian)
        {
            { DicomTag.Modality, "MG" }, { DicomTag.SOPClassUID, "1.2.840.10008.5.1.4.1.1.1.2" }, { DicomTag.KVP, "28" }, { DicomTag.AnodeTargetMaterial, "TUNGSTEN" },
            { DicomTag.FilterMaterial, "RHODIUM" }, { DicomTag.BodyPartThickness, "47" }, { DicomTag.Exposure, "95" }, { DicomTag.DistanceSourceToDetector, "660" },
            { DicomTag.OrganDose, "0.021" }, { DicomTag.EntranceDoseInmGy, "6.1" }, { DicomTag.ImageLaterality, "R" }, { DicomTag.ViewPosition, "MLO" },
        };
        var e = MammoRdsr.FromImage(ds)!;
        Assert.Equal((28.0, 47.0, 95.0, 66.0), (e.Kvp, e.ThicknessMm, e.Mas, e.SidCm));
        Assert.Equal(2.1, e.HeaderAgdMgy!.Value, 9);
        Assert.Equal(6.1, e.EsakMgy);
        Assert.Equal(("R", "MLO"), (e.Laterality, e.View));
        Assert.Null(MammoRdsr.FromImage(new DicomDataset { { DicomTag.Modality, "CT" } }));
    }

    [Fact]
    public void An_image_exposure_of_a_study_with_a_report_is_not_counted_twice_and_a_second_import_adds_nothing()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        var (_, unit) = db.AddSiteAndUnit(serial: "MG-1");
        var useful = new MammoEvent { ThicknessMm = 50, Kvp = 28, Mas = 90, HeaderAgdMgy = 1.5 };
        MammoSource Src(string study, string key, string source) => new(useful, DoseMonitoringStudies.Hash(study)!, DoseMonitoringStudies.Hash(key)!, new DateTime(2026, 11, 2), "MG-1", null, source);
        var sources = new[]
        {
            Src("s1", "s1#event1", MammoExams.FromReport), Src("s1", "sop#1", MammoExams.FromImage),   // the image repeats the report's exposure
            Src("s2", "sop#2", MammoExams.FromImage),
            new MammoSource(new MammoEvent { Kvp = 28 }, "x", "y", null, "MG-1", null, MammoExams.FromImage),   // no thickness or dose
        };

        var first = MammoExams.Import(sources, new[] { unit }, null, "Admin");
        var second = MammoExams.Import(sources, new[] { unit }, null, "Admin");

        Assert.Equal(2, first.ToAdd.Count);
        Assert.Equal(1, first.Duplicates);
        Assert.Equal(1, first.NotUseful);
        Assert.Empty(second.ToAdd);
        var stored = MammoExams.ForUnits(new[] { unit.id!.Value });
        Assert.Equal(2, stored.Count);
        Assert.Equal(1.5, stored[0].HeaderAgdMgy);
        Assert.Contains("already imported", second.Summary);
    }

    [Fact]
    public void The_units_inputs_and_the_factor_tables_are_kept()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        var (_, unit) = db.AddSiteAndUnit();
        using (var c = Olympus_2.Data.Db.Open())
            Olympus_2.Data.Db.Execute(c, "CREATE TABLE IF NOT EXISTS AppSettings (Key TEXT NOT NULL PRIMARY KEY, Value TEXT, Uid TEXT)");
        BreastUnitInputs.Save(unit.id!.Value, new BreastUnitInputs { OutputMgyPerMas = 0.12, OutputKvp = 28, HvlMm = 0.41, OutputHeightCm = 5, Source = "Typed" });
        var read = BreastUnitInputs.Read(unit.id.Value);
        Assert.Equal((0.12, 28.0, 0.41, 5.0, "Typed"), (read.OutputMgyPerMas, read.OutputKvp, read.HvlMm, read.OutputHeightCm, read.Source));
        Assert.True(read.IsComplete);

        var edited = BreastDoseFactors.Default.ToText().Replace("g 5.0: 0.164", "g 5.0: 0.170");
        BreastDoseFactors.Save(edited);
        Assert.Equal(0.170, BreastDoseFactors.Read().GFactor(5.0, 0.30), 6);
        BreastDoseFactors.Save(null);
        Assert.Equal(0.164, BreastDoseFactors.Read().GFactor(5.0, 0.30), 6);
    }

    // ------------------------------------------------------------------ B5.19

    private static DicomDataset MrHeader(string series, string protocol, double? sar, string? dbdt = null, string? mode = null, string? serial = "MR-9")
    {
        var ds = new DicomDataset(DicomTransferSyntax.ExplicitVRLittleEndian)
        {
            { DicomTag.Modality, "MR" }, { DicomTag.SOPClassUID, "1.2.840.10008.5.1.4.1.1.4" }, { DicomTag.SOPInstanceUID, DicomUID.Generate().UID }, { DicomTag.SeriesInstanceUID, series }, { DicomTag.StudyDate, "20261102" }, { DicomTag.ProtocolName, protocol },
            { DicomTag.MagneticFieldStrength, "3" }, { DicomTag.PatientName, "DOE^JANE" },
        };
        if (sar is { } s) ds.Add(DicomTag.SAR, s.ToString(CultureInfo.InvariantCulture));
        if (dbdt is not null) ds.Add(DicomTag.dBdt, dbdt);
        if (serial is not null) ds.Add(DicomTag.DeviceSerialNumber, serial);
        if (mode is not null)
        {
            var item = new DicomDataset { { new DicomTag(0x0018, 0x9177), "RF" }, { new DicomTag(0x0018, 0x9178), mode } };
            ds.Add(new DicomSequence(new DicomTag(0x0018, 0x9176), item));
        }

        return ds;
    }

    [Fact]
    public void An_mr_header_gives_sar_dbdt_mode_and_a_named_b1_tag()
    {
        var ds = MrHeader("1.1", "t2_tse_sag", 1.8, dbdt: "12.5", mode: "IEC_FIRST_LEVEL");
        ds.Add(DicomVR.DS, new DicomTag(0x0021, 0x1099), "2.4");
        var r = MrSafetyReader.FromDataset(ds, MrSafetyReader.B1Tags("0021,1099"))!.Record;
        Assert.Equal(("t2_tse_sag", 1.8, 12.5, "First level", 2.4, 3.0), (r.Protocol, r.WholeBodySarWkg, r.DbdtTPerS, r.OperatingMode, r.B1rmsUt, r.FieldStrengthT));
        Assert.Equal(64, r.SeriesKeyHash.Length);
        Assert.Null(MrSafetyReader.FromDataset(ds, Array.Empty<DicomTag>())!.Record.B1rmsUt);   // no tag named: B1+rms not read
        Assert.Null(MrSafetyReader.FromDataset(MrHeader("1.2", "localizer", null), Array.Empty<DicomTag>()));   // no numbers at all
        Assert.Null(MrSafetyReader.FromDataset(new DicomDataset { { DicomTag.Modality, "CT" } }, Array.Empty<DicomTag>()));
    }

    [Fact]
    public void An_enhanced_mr_header_gives_the_whole_body_and_head_sar_by_definition()
    {
        var ds = MrHeader("2.1", "dwi", null);
        var whole = new DicomDataset { { new DicomTag(0x0018, 0x9179), "IEC_WHOLE_BODY" }, { new DicomTag(0x0018, 0x9181), "2.1" } };
        var head = new DicomDataset { { new DicomTag(0x0018, 0x9179), "IEC_HEAD" }, { new DicomTag(0x0018, 0x9181), "3.0" } };
        ds.Add(new DicomSequence(new DicomTag(0x0018, 0x9239), whole, head));
        var r = MrSafetyReader.FromDataset(ds, Array.Empty<DicomTag>())!.Record;
        Assert.Equal((2.1, 3.0), (r.WholeBodySarWkg, r.HeadSarWkg));
    }

    private static MrSeriesRecord Series(int unit, string protocol, double? sar, string? mode = null, double? b1 = null, double? dbdt = null, string key = "") => new()
    {
        UnitId = unit, Protocol = protocol, WholeBodySarWkg = sar, OperatingMode = mode, B1rmsUt = b1, DbdtTPerS = dbdt, FieldStrengthT = 3, SeriesKeyHash = key
    };

    [Fact]
    public void The_library_summarises_each_scanners_protocols_and_the_implant_lookup_uses_the_highest_value()
    {
        var records = new[]
        {
            Series(1, "T2 TSE", 1.0, "Normal"), Series(1, "t2 tse", 1.4, "Normal"), Series(1, "T2 TSE", 2.2, "First level", b1: 2.0),
            Series(1, "Diffusion", 0.6, "Normal"), Series(2, "T2 TSE", 3.5, "Second level"),
        };
        var stats = MrProtocolLibrary.Stats(records);
        Assert.Equal(3, stats.Count);
        var t2 = stats.Single(s => s.UnitId == 1 && s.Protocol.Equals("T2 TSE", StringComparison.OrdinalIgnoreCase));
        Assert.Equal((3, 1.4, 2.2, 1), (t2.Series, t2.SarMedian, t2.SarMax, t2.WithB1rms));
        Assert.Equal("Normal 2, First level 1", t2.ModeText);
        Assert.Equal("Not in headers", stats.Single(s => s.Protocol == "Diffusion").B1rmsText);

        // An implant conditional at 3 T, whole-body SAR up to 2 W/kg, B1+rms up to 2.5 µT, normal mode only.
        var limits = new MrImplantLimits(FieldStrengthT: 3, MaxWholeBodySarWkg: 2, MaxB1rmsUt: 2.5, MaxOperatingMode: "NORMAL");
        var fits = MrProtocolLibrary.Check(stats.Where(s => s.UnitId == 1), limits);
        var diffusion = fits.Single(f => f.Protocol.Protocol == "Diffusion");
        Assert.False(diffusion.Fits);                   // B1+rms is absent in the headers: not known, never a pass
        Assert.Contains("B1+rms", diffusion.Unknown);
        Assert.StartsWith("Not known to fit", diffusion.Text);
        Assert.Empty(diffusion.Misses);
        var t2Fit = fits.Single(f => f.Protocol.Protocol.StartsWith("T2", StringComparison.OrdinalIgnoreCase));
        Assert.False(t2Fit.Fits);
        Assert.Contains(t2Fit.Misses, m => m.Contains("whole-body SAR up to 2.2"));
        Assert.Contains(t2Fit.Misses, m => m.Contains("first level mode"));

        var wrongField = MrProtocolLibrary.Check(stats, new MrImplantLimits(FieldStrengthT: 1.5));
        Assert.All(wrongField, f => Assert.False(f.Fits));
    }

    [Fact]
    public void Head_sar_is_checked_and_a_missing_field_strength_or_head_sar_is_not_known_not_a_pass()
    {
        var withHead = new MrSeriesRecord { UnitId = 1, Protocol = "brain", WholeBodySarWkg = 1, HeadSarWkg = 3.5, FieldStrengthT = 3 };
        var noHead = new MrSeriesRecord { UnitId = 1, Protocol = "knee", WholeBodySarWkg = 1, FieldStrengthT = null };
        var stats = MrProtocolLibrary.Stats(new[] { withHead, noHead });
        var fits = MrProtocolLibrary.Check(stats, new MrImplantLimits(FieldStrengthT: 3, MaxHeadSarWkg: 3.2));
        var brain = fits.Single(f => f.Protocol.Protocol == "brain");
        Assert.False(brain.Fits);
        Assert.Contains(brain.Misses, m => m.Contains("head SAR up to 3.5"));
        var knee = fits.Single(f => f.Protocol.Protocol == "knee");
        Assert.False(knee.Fits);
        Assert.Equal(new[] { "field strength", "head SAR" }, knee.Unknown);
        Assert.True(MrProtocolLibrary.Check(stats, new MrImplantLimits(MaxHeadSarWkg: 4)).Single(f => f.Protocol.Protocol == "brain").Fits);
    }

    [Fact]
    public void The_standard_B1rms_attribute_is_read_first_and_a_named_private_tag_is_the_fallback()
    {
        var ds = MrHeader("1.9", "t2", 1.0);
        ds.Add(DicomVR.DS, new DicomTag(0x0021, 0x1099), "2.4");
        Assert.Equal(2.4, MrSafetyReader.FromDataset(ds, MrSafetyReader.B1Tags("0021,1099"))!.Record.B1rmsUt);
        ds.Add(DicomVR.DS, new DicomTag(0x0018, 0x1320), "1.7");
        Assert.Equal(1.7, MrSafetyReader.FromDataset(ds, MrSafetyReader.B1Tags("0021,1099"))!.Record.B1rmsUt);
        Assert.Equal(1.7, MrSafetyReader.FromDataset(ds, Array.Empty<DicomTag>())!.Record.B1rmsUt);   // no setting needed
    }

    [Fact]
    public void An_mr_import_matches_units_by_serial_and_skips_duplicates()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        var (_, unit) = db.AddSiteAndUnit(serial: "MR-9");
        var a = MrSafetyReader.FromDataset(MrHeader("3.1", "t1", 0.8), Array.Empty<DicomTag>())!;
        var b = MrSafetyReader.FromDataset(MrHeader("3.2", "t1", 1.1, serial: "OTHER"), Array.Empty<DicomTag>())!;

        var first = MrProtocolLibrary.Import(new[] { a, b }, 2, new[] { unit }, null, "Admin");
        Assert.Single(first.ToAdd);
        Assert.Equal(1, first.NoUnit);
        Assert.Contains("had no SAR", first.Summary);
        var second = MrProtocolLibrary.Import(new[] { a }, 0, new[] { unit }, null, "Admin");
        Assert.Equal(1, second.Duplicates);
        var fits = MrProtocolLibrary.FittingProtocols(unit.id!.Value, new MrImplantLimits(MaxWholeBodySarWkg: 1));
        Assert.True(Assert.Single(fits).Fits);
    }

    [Fact]
    public void An_mr_folder_is_read_once_per_series_from_headers_only()
    {
        var folder = Path.Combine(Path.GetTempPath(), "mr-g5-" + Guid.NewGuid().ToString("N"));
        try
        {
            SyntheticRdsr.Save(MrHeader("4.1", "t1", 0.8), Path.Combine(folder, "a.dcm"));
            SyntheticRdsr.Save(MrHeader("4.1", "t1", 0.9), Path.Combine(folder, "b.dcm"));   // the same series
            SyntheticRdsr.Save(MrHeader("4.2", "scout", null), Path.Combine(folder, "c.dcm"));
            File.Create(Path.Combine(folder, "notes.txt")).Dispose();
            var sources = MrSafetyReader.ReadAll(folder, null, out var without, TestContext.Current.CancellationToken);
            Assert.Single(sources);
            Assert.Equal(1, without);
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }

    // ------------------------------------------------------------------ B5.22

    private static DoseMonitoringStudy Fluoro(string procedure, string? op, double kar, double kap = 20) => new()
    {
        Kind = DoseMonitoringStats.KindProjection, Protocol = procedure, OperatorName = op, AirKermaMgy = kar, KapGyCm2 = kap
    };

    [Fact]
    public void Operators_get_letters_by_hash_not_by_the_alphabet_and_the_same_names_get_the_same_letters()
    {
        var names = new[] { "Adams, Ann", "Baker, Bob", "ADAMS,  ann", null, "Chen, Cy" };
        var p = DoseOperators.Pseudonyms(names);
        Assert.Equal(3, p.Count);   // the first and third are one person
        Assert.Equal(new[] { "Operator A", "Operator B", "Operator C" }, p.Values.OrderBy(v => v));
        Assert.Equal(p, DoseOperators.Pseudonyms(names.Reverse()));
        Assert.Equal("AA", DoseOperators.Letters(26));
        Assert.Equal("Z", DoseOperators.Letters(25));
    }

    [Fact]
    public void A_stored_book_keeps_each_operators_letter_when_the_set_of_names_changes_and_the_book_round_trips()
    {
        var book = OperatorPseudonymBook.Create();
        var first = DoseOperators.Pseudonyms(new[] { "Adams, Ann", "Baker, Bob" }, book);
        Assert.True(book.Changed);
        var stored = OperatorPseudonymBook.Parse(book.ToText())!;
        // a later view holds another set of names (a unit's scope): the letters of the ones already seen do not move, a new name gets the next free one
        var later = DoseOperators.Pseudonyms(new[] { "Chen, Cy", "Baker, Bob", "adams,  ANN" }, stored);
        Assert.Equal(first[DoseOperators.Key("Adams, Ann")], later[DoseOperators.Key("Adams, Ann")]);
        Assert.Equal(first[DoseOperators.Key("Baker, Bob")], later[DoseOperators.Key("Baker, Bob")]);
        Assert.Equal("Operator C", later[DoseOperators.Key("Chen, Cy")]);
        Assert.DoesNotContain("Adams", book.ToText());   // only salted hashes are stored
        Assert.Null(OperatorPseudonymBook.Parse("salt\nnot-a-line"));
        // another installation (another salt) need not give the same letters
        Assert.NotEqual(book.HashOf("x"), OperatorPseudonymBook.Create().HashOf("x"));
    }

    [Fact]
    public void The_book_is_stored_in_a_setting_that_is_not_synced()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        using (var c = Olympus_2.Data.Db.Open())
            Olympus_2.Data.Db.Execute(c, "CREATE TABLE IF NOT EXISTS AppSettings (Key TEXT NOT NULL PRIMARY KEY, Value TEXT, Uid TEXT)");
        var book = OperatorPseudonymBook.Load();
        var letters = DoseOperators.Pseudonyms(new[] { "Adams, Ann", "Baker, Bob" }, book);
        Assert.True(book.Save());
        var again = DoseOperators.Pseudonyms(new[] { "Baker, Bob" }, OperatorPseudonymBook.Load());
        Assert.Equal(letters[DoseOperators.Key("Baker, Bob")], again[DoseOperators.Key("Baker, Bob")]);
        var synced = Olympus.Sync.Contracts.SyncSchema.Tables.Single(t => t.Name == "AppSettings").SyncedKeys!;
        Assert.DoesNotContain(OperatorPseudonymBook.SettingKey, synced);
    }

    [Fact]
    public void An_operator_is_compared_only_with_enough_cases_and_names_show_only_when_asked()
    {
        var studies = new List<DoseMonitoringStudy>();
        studies.AddRange(Enumerable.Repeat(0, 5).Select(_ => Fluoro("PCI", "Adams, Ann", 1000)));
        studies.AddRange(Enumerable.Repeat(0, 5).Select(_ => Fluoro("PCI", "Baker, Bob", 2000)));
        studies.AddRange(Enumerable.Repeat(0, 2).Select(_ => Fluoro("PCI", "Chen, Cy", 5000)));   // too few cases
        studies.Add(Fluoro("PCI", null, 1500));
        studies.Add(new DoseMonitoringStudy { Kind = DoseMonitoringStats.KindCt, Protocol = "Head", OperatorName = "Adams, Ann" });   // CT is not counted

        var hidden = DoseOperators.ByProcedureAndOperator(studies, 5, showNames: false);
        Assert.Equal(4, hidden.Count);
        Assert.DoesNotContain(hidden, r => r.Operator.Contains("Adams") || r.Operator.Contains("Baker") || r.Operator.Contains("Chen"));
        Assert.All(hidden.Where(r => r.Operator != DoseOperators.NotRecorded), r => Assert.StartsWith("Operator ", r.Operator));

        var shown = DoseOperators.ByProcedureAndOperator(studies, 5, showNames: true);
        var adams = shown.Single(r => r.Operator == "Adams, Ann");
        var baker = shown.Single(r => r.Operator == "Baker, Bob");
        var chen = shown.Single(r => r.Operator == "Chen, Cy");
        var unnamed = shown.Single(r => r.Operator == DoseOperators.NotRecorded);
        // The procedure's median Ka,r over all 13 cases is 2000 mGy.
        Assert.True(adams.EnoughCases);
        Assert.Equal(1000.0 / 2000, adams.KarRatio!.Value, 9);
        Assert.Equal(2000.0 / 2000, baker.KarRatio!.Value, 9);
        Assert.False(chen.EnoughCases);
        Assert.Null(chen.KarRatio);
        Assert.StartsWith("Fewer than", chen.CompareText);
        Assert.False(unnamed.EnoughCases);   // never compared
        Assert.Equal(("Pass", "Neutral"), (adams.CompareClass, chen.CompareClass));

        // A single operator with enough cases has nobody to be compared with.
        var alone = DoseOperators.ByProcedureAndOperator(studies.Where(s => s.OperatorName == "Adams, Ann" || s.OperatorName is null), 5, true);
        Assert.All(alone, r => Assert.False(r.EnoughCases));
    }

    [Fact]
    public void An_rdsr_names_its_operator_and_the_name_is_stored_and_filled_in_when_imported_again()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        var (_, unit) = db.AddSiteAndUnit(serial: "CT-12345");
        var ds = SyntheticRdsr.AbdomenPelvis("6.1");
        Assert.Null(RdsrReader.Read(ds)!.OperatorName);
        DoseMonitoringStudies.Import(new[] { RdsrReader.Read(ds)! }, new[] { unit }, null, "Admin");   // imported without a name

        ds.AddOrUpdate(DicomTag.OperatorsName, "DOE^JOHN^Q");
        var report = RdsrReader.Read(ds)!;
        Assert.Equal("DOE, JOHN Q", report.OperatorName);
        var again = DoseMonitoringStudies.Import(new[] { report }, new[] { unit }, null, "Admin");

        Assert.Equal(1, again.OperatorsAdded);
        Assert.Contains("1 operator name added", again.Summary(0));
        Assert.Equal("DOE, JOHN Q", DoseMonitoringStudies.ForUnits(new[] { unit.id!.Value }).Single().OperatorName);

        // The performing physician is used when there is no operator.
        var ds2 = SyntheticRdsr.AbdomenPelvis("6.2");
        ds2.AddOrUpdate(DicomTag.PerformingPhysicianName, "ROE^RICHARD");
        Assert.Equal("ROE, RICHARD", RdsrReader.Read(ds2)!.OperatorName);
    }

    [AvaloniaFact]
    public void The_show_choice_has_the_three_new_views_and_the_import_button_follows_it()
    {
        using var db = TestDatabase.Create();
        db.AddSiteAndUnit();
        var page = new DosimetryViewModel { IsMonitoring = true };
        Assert.Contains(DosimetryViewModel.MonitorOperators, page.MonitoringShows);
        Assert.Contains(DosimetryViewModel.MonitorMammo, page.MonitoringShows);
        Assert.Contains(DosimetryViewModel.MonitorMr, page.MonitoringShows);
        Assert.False(page.ShowOperatorNames);   // names are off by default

        page.MonitoringShow = DosimetryViewModel.MonitorMammo;
        Assert.True(page.IsMammoMonitoring);
        Assert.True(page.IsMoreMonitoring);
        Assert.Contains("Mammography", page.ImportButtonText);
        Assert.Contains("phantom limit", page.MonitoringSourceText);
        page.MonitoringShow = DosimetryViewModel.MonitorMr;
        Assert.Contains("MR Series", page.ImportButtonText);
        page.MonitoringShow = DosimetryViewModel.MonitorOperators;
        Assert.Contains("Operator A", page.MonitoringSourceText);
        Assert.Contains("RDSR", page.ImportButtonText);
    }
}
