using System.Globalization;
using System.IO;
using System.Linq;
using Olympus.PhantomQa;
using Olympus.PhantomQa.Ct;
using Olympus.PhantomQa.Mr;
using Olympus_2.Models.Imaging;
using Olympus_2.Services;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.TestSupport;
using SkiaSharp;

namespace Olympus_2.Tests.Imaging;

/// <summary>The accreditation worksheet (DCM.20): field lists, rows and verdicts, CSV and PDF, from synthetic data only.</summary>
public class AccreditationWorksheetTests
{
    private static WorksheetDefinition Ct => AccreditationWorksheet.Load(AccreditationWorksheet.CtResource);
    private static WorksheetDefinition Mr => AccreditationWorksheet.Load(AccreditationWorksheet.MrResource);

    internal static byte[] Png(int width = 64, int height = 64, byte grey = 128)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(new SKColor(grey, grey, grey));
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    /// <summary>An accepted CT series: bone passes, air fails, the wire count waits, noise has no limit, distance and kVp recorded.</summary>
    private static AcceptedSeries CtSeries(string label = "Adult Head") => new(label, AcrCt464Analyzer.AnalyzerId, "ACR Head", "ACR CT 2017 · Adult Head",
        new DateTime(2026, 12, 11, 9, 0, 0),
        [
            new AcceptedResult("ct-number:bone", "CT number: Bone", "HU", 905.2, WorksheetVerdict.Pass, "850 to 970 · ACR", string.Empty),
            new AcceptedResult("ct-number:air", "CT number: Air", "HU", -950, WorksheetVerdict.Fail, "−1005 to −970 · ACR", string.Empty),
            new AcceptedResult("slice-width", "Slice width", "mm", null, WorksheetVerdict.Confirm, string.Empty, "Count by eye"),
            new AcceptedResult("noise", "Noise SD", "HU", 4.1, null, string.Empty, string.Empty),
            new AcceptedResult("distance", "Bead distance", "mm", 100.2, null, string.Empty, string.Empty),
            new AcceptedResult("cnr", "CNR", "", null, WorksheetVerdict.Missing, string.Empty, "Needs module 2"),
        ],
        new Dictionary<string, double> { [PhantomReadings.Kvp] = 120 },
        [new AcceptedImage(AcrCt464Analyzer.StationId(1), "Adult Head · Module 1", Png()), new AcceptedImage(AcrCt464Analyzer.StationId(3), "Adult Head · Module 3", Png())]);

    private static WorksheetRow RowOf(IEnumerable<WorksheetRow> rows, string field) => rows.Single(r => r.FieldId == field);

    [Fact]
    public void Rows_take_the_analysis_verdicts_and_mark_what_is_missing_or_to_confirm()
    {
        var rows = AccreditationWorksheet.Build(Ct, [CtSeries()]);
        Assert.Equal(WorksheetVerdict.Pass, RowOf(rows, "ct-bone").Verdict);
        Assert.Equal("850 to 970 · ACR", RowOf(rows, "ct-bone").Limit);   // the limit that judged it
        Assert.Equal(WorksheetVerdict.Fail, RowOf(rows, "ct-air").Verdict);
        Assert.Equal(WorksheetVerdict.Confirm, RowOf(rows, "slice-width").Verdict);
        Assert.Equal("To confirm", RowOf(rows, "slice-width").ValueText);
        Assert.Equal(WorksheetVerdict.Confirm, RowOf(rows, "noise").Verdict);   // no limit judged it
        Assert.Equal("Against the unit's baseline", RowOf(rows, "noise").Limit);
        Assert.Equal(WorksheetVerdict.Recorded, RowOf(rows, "distance").Verdict);
        Assert.Equal(WorksheetVerdict.Missing, RowOf(rows, "cnr").Verdict);
        Assert.Equal("Needs module 2", RowOf(rows, "cnr").Note);
        Assert.Equal(WorksheetVerdict.Missing, RowOf(rows, "ct-water").Verdict);   // not in the snapshot
        Assert.Equal(WorksheetVerdict.Recorded, RowOf(rows, "kvp").Verdict);
        Assert.Equal(120, RowOf(rows, "kvp").Value);
        Assert.Equal(WorksheetVerdict.Missing, RowOf(rows, "mas").Verdict);
    }

    [Fact]
    public void Rows_follow_the_module_order_then_the_series_order()
    {
        var rows = AccreditationWorksheet.Build(Ct, [CtSeries("Adult Head"), CtSeries("Adult Abdomen")]);
        var modules = rows.Select(r => r.ModuleId).Distinct().ToList();
        Assert.Equal(Ct.Modules.Select(m => m.Id), modules);
        var moduleOne = rows.Where(r => r.ModuleId == "module-1").Select(r => r.Series).Distinct().ToList();
        Assert.Equal(["Adult Head", "Adult Abdomen"], moduleOne);
        Assert.Equal(Ct.Modules.Sum(m => m.Fields.Count) * 2, rows.Count);
    }

    [Fact]
    public void A_range_field_is_judged_by_its_min_and_max()
    {
        var module = new WorksheetModule
        {
            Id = "m", Title = "M",
            Fields = [new WorksheetField { Id = "d", Label = "Distance", Unit = "mm", Result = "distance", Decide = WorksheetDecision.Range, Min = 99, Max = 101 }],
        };
        var field = module.Fields[0];
        AcceptedSeries With(double value) => CtSeries() with { Results = [new AcceptedResult("distance", "Distance", "mm", value, null, string.Empty, string.Empty)] };
        Assert.Equal(WorksheetVerdict.Pass, AccreditationWorksheet.Row(module, field, With(100.4)).Verdict);
        Assert.Equal(WorksheetVerdict.Fail, AccreditationWorksheet.Row(module, field, With(101.5)).Verdict);
        Assert.Equal("99 to 101 mm", AccreditationWorksheet.Row(module, field, With(100)).Limit);
    }

    [Fact]
    public void Module_states_are_fail_then_confirm_then_info_then_ok()
    {
        var statuses = AccreditationWorksheet.Statuses(Ct, [CtSeries()]);
        WorksheetModuleState Of(string module) => statuses.Single(s => s.ModuleId == module).State;
        Assert.Equal(WorksheetModuleState.Fail, Of("module-1"));      // air fails
        Assert.Equal(WorksheetModuleState.Confirm, Of("module-2"));   // CNR missing
        Assert.Equal(WorksheetModuleState.Confirm, Of("module-3"));   // noise has no limit
        var technique = CtSeries() with
        {
            Readings = new Dictionary<string, double> { [PhantomReadings.Kvp] = 120, [PhantomReadings.ExposureMas] = 200, [PhantomReadings.SliceThicknessMm] = 5 },
        };
        Assert.Equal(WorksheetModuleState.Info, AccreditationWorksheet.Statuses(Ct, [technique]).Single(s => s.ModuleId == "technique").State);
        var bonePass = new WorksheetRow("A", "m", "M", "f", "F", 1, "1", "", "", WorksheetVerdict.Pass, string.Empty);
        Assert.Equal(WorksheetModuleState.Ok, AccreditationWorksheet.State([bonePass]));
    }

    [Fact]
    public void Both_field_lists_load_with_modules_in_order_and_unique_field_ids()
    {
        Assert.Equal(2, AccreditationWorksheet.All.Count);
        Assert.Equal(["technique", "module-1", "module-2", "module-3", "module-4"], Ct.Modules.Select(m => m.Id));
        Assert.Equal(8, Mr.Modules.Count);
        Assert.Same(AccreditationWorksheet.ForAnalyzer(AcrMriLargeAnalyzer.AnalyzerId), AccreditationWorksheet.All[1]);
        Assert.Null(AccreditationWorksheet.ForAnalyzer(WaterCtAnalyzer.AnalyzerId));
        Assert.Contains("check it against the current ACR form", Ct.FieldListCaption);
        Assert.Throws<InvalidDataException>(() => AccreditationWorksheet.Read("{ \"key\": 3 }"));
    }

    /// <summary>Every field of the CT list reads a result key the ACR CT analysis gives (a renamed key fails here).</summary>
    [Fact]
    public void Every_CT_field_maps_to_a_key_of_the_ACR_CT_analysis()
    {
        var result = new AcrCt464Analyzer().Analyse(PhantomAnalysisInputs.Of(AcrCt464Analyzer.AxialRole, CtVolume()), PhantomAnalysisSettings.For(AcrCt464Analyzer.Acr2017Preset), TestContext.Current.CancellationToken);
        AssertEveryFieldKnown(Ct, result, AcrCt464Analyzer.AnalyzerId, new AcrCt464Analyzer().Stations);
    }

    /// <summary>Every field of the MRI list reads a result key the ACR MRI analysis gives (measured or not).</summary>
    [Fact]
    public void Every_MRI_field_maps_to_a_key_of_the_ACR_MRI_analysis()
    {
        var result = new AcrMriLargeAnalyzer().Analyse(PhantomAnalysisInputs.Of(AcrMriLargeAnalyzer.AxialRole, MrVolume()), PhantomAnalysisSettings.For(AcrMriLargeAnalyzer.Acr2005Preset), TestContext.Current.CancellationToken);
        AssertEveryFieldKnown(Mr, result, AcrMriLargeAnalyzer.AnalyzerId, new AcrMriLargeAnalyzer().Stations);
    }

    private static void AssertEveryFieldKnown(WorksheetDefinition definition, PhantomAnalysisResult result, string analyzerId, IReadOnlyList<StationInfo> stations)
    {
        Assert.Equal(analyzerId, definition.Analyzer);
        var tests = result.Metrics.Select(m => m.Test).ToHashSet();
        foreach (var field in definition.Modules.SelectMany(m => m.Fields))
        {
            if (field.ReadingKey is { } key) Assert.True(result.Readings.ContainsKey(key), $"{field.Id}: no reading '{key}'");
            else Assert.True(tests.Contains(field.Result), $"{field.Id}: no metric '{field.Result}'");
        }
        foreach (var station in definition.Modules.SelectMany(m => m.Stations))
            Assert.Contains(stations, s => s.Id == station);
    }

    /// <summary>The ACR CT phantom painted in memory, every 10 mm from −20 to 140 mm, with a kVp, mAs and slice thickness.</summary>
    internal static QaSeries CtVolume()
    {
        const int size = 256;
        const double spacing = 0.85, half = size * spacing / 2;
        var hu = AcrCt464Synthetic.Hu(AcrCt464Synthetic.Pose(6, -4, 0, 3));
        var slices = new List<QaSlice>();
        int index = 0;
        for (double z = -20; z <= 140; z += 10)
        {
            var values = new float[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                values[y * size + x] = (float)hu(-half + (x + 0.5) * spacing, -half + (y + 0.5) * spacing, z);
            slices.Add(new QaSlice(values, size, size, spacing, spacing, [-half + spacing / 2, -half + spacing / 2, z], [1, 0, 0, 0, 1, 0], index++));
        }
        var attributes = new Dictionary<string, string>
        {
            [QaAttributes.SliceThicknessMm] = "5", [QaAttributes.Kvp] = "120", [QaAttributes.ExposureMas] = "250", [QaAttributes.GantryTiltDeg] = "0",
        };
        return new QaSeries("CT", "HU", slices, attributes);
    }

    /// <summary>A plain 190 mm water cylinder as an 11-slice axial MR series (enough for every metric key, measured or not).</summary>
    internal static QaSeries MrVolume()
    {
        const int size = 256;
        const double spacing = 1, half = size * spacing / 2;
        var slices = new List<QaSlice>();
        for (int i = 0; i < AcrMriLargeAnalyzer.SliceCount; i++)
        {
            var values = new float[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                double xm = -half + (x + 0.5) * spacing, ym = -half + (y + 0.5) * spacing;
                values[y * size + x] = xm * xm + ym * ym <= 95 * 95 ? 1000 : 5;
            }
            slices.Add(new QaSlice(values, size, size, spacing, spacing, [-half + spacing / 2, -half + spacing / 2, i * 10.0], [1, 0, 0, 0, 1, 0], i));
        }
        var attributes = new Dictionary<string, string>
        {
            [QaAttributes.SliceThicknessMm] = "5", [QaAttributes.EchoTimeMs] = "20", [QaAttributes.MagneticFieldStrengthT] = "1.5",
        };
        return new QaSeries("MR", string.Empty, slices, attributes);
    }

    [Fact]
    public void The_CSV_has_a_header_and_one_row_per_module_series_and_field()
    {
        var csv = AccreditationWorksheetCsv.Build(Ct, [CtSeries()]);
        var lines = csv.TrimEnd().Split(Environment.NewLine);
        Assert.Equal("Module,Series,Field id,Field,Value,Unit,Value text,Limit,Result,Note,Field list", lines[0]);
        Assert.Equal(1 + Ct.Modules.Sum(m => m.Fields.Count), lines.Length);
        Assert.Contains(lines, l => l.Contains("ct-bone", StringComparison.Ordinal) && l.Contains(",905.2,", StringComparison.Ordinal) && l.Contains(",Pass,", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains("ct-air", StringComparison.Ordinal) && l.Contains(",-950,", StringComparison.Ordinal) && l.Contains(",Fail,", StringComparison.Ordinal));
        Assert.All(lines.Skip(1), l => Assert.EndsWith("acr-ct-worksheet version 1", l));
        Assert.EndsWith(".csv", AccreditationWorksheetCsv.FileName(Ct, new DateTime(2026, 12, 11)));
    }

    [Fact]
    public void The_PDF_has_a_summary_page_then_one_page_per_module_with_the_field_list_version()
    {
        var pdf = AccreditationWorksheetPdf.GeneratePdf(new AccreditationWorksheetDocument(ReportLetterhead.None, Ct, [CtSeries(), CtSeries("Adult Abdomen")],
            new DateTime(2026, 12, 11)));
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
        var pages = PdfText.PageTexts(pdf);
        Assert.Equal(1 + Ct.Modules.Count, pages.Count);
        Assert.Contains("Summary", pages[0]);
        for (int i = 0; i < Ct.Modules.Count; i++) Assert.Contains(Ct.Modules[i].Title, pages[i + 1]);
        Assert.All(pages, p => Assert.Contains("acr-ct-worksheet version 1", p));
        Assert.Contains("Adult Abdomen", pages[2]);
        Assert.Throws<InvalidOperationException>(() =>
            AccreditationWorksheetPdf.GeneratePdf(new AccreditationWorksheetDocument(ReportLetterhead.None, Ct, [], DateTime.Today)));
    }

    [Fact]
    public void The_MRI_PDF_prints_the_low_contrast_module_with_four_slices()
    {
        var images = new[] { "slice-8", "slice-9", "slice-10", "slice-11" }.Select(s => new AcceptedImage(s, "ACR T1 · " + s, Png(256, 256))).ToList();
        var series = new AcceptedSeries("ACR T1", AcrMriLargeAnalyzer.AnalyzerId, "ACR T1", string.Empty, DateTime.Now,
            [new AcceptedResult("low-contrast", "Spokes", "spokes", 38, WorksheetVerdict.Pass, "≥ 37", string.Empty)], new Dictionary<string, double>(), images);
        var pages = PdfText.PageTexts(AccreditationWorksheetPdf.GeneratePdf(new AccreditationWorksheetDocument(ReportLetterhead.None, Mr, [series], DateTime.Today)));
        Assert.Equal(1 + Mr.Modules.Count, pages.Count);
        Assert.Contains("7. Low-contrast object detectability", pages[^1]);
        Assert.Contains("ACR T1 · slice-11", pages[^1]);
    }

    [Fact]
    public void Numbers_use_the_current_culture_and_a_true_minus()
    {
        using var _ = TestCulture.Use("en-US");
        Assert.Equal("−950.0 HU", AccreditationWorksheet.Number(-950, "HU"));
        Assert.Equal("0.025", AccreditationWorksheet.Number(0.025, string.Empty));
    }
}
