using System.Globalization;
using System.Text.Json;
using Olympus_2.Data;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Tests.Suites.Practice;

/// <summary>
/// The practice's radiographic suites (<c>PracticeSuites/xray</c>, built from the Radiographic V21 Excel template)
/// against 14 completed 2026 reports: every unit-capability combination, the Excel's own numbers, and its pass/fail
/// results, except the template faults listed in <see cref="ExcelFaults"/>.
/// </summary>
public class PracticeXRaySuiteTests
{
    private const double Tolerance = 1e-6;

    /// <summary>Tests whose Excel result is wrong by design of the template; the suite reproduces the intended check.</summary>
    private static readonly Dictionary<string, string> ExcelFaults = new()
    {
        ["kvpAccuracy"] = "Excel fails only a positive error (AE5 >= 0.05); the suite checks |error|.",
        ["timerAccuracy"] = "Excel gates timer accuracy on the mAs flag (Summary U20); the suite uses selectableTimer.",
        ["tableAecRepro"] = "Excel gates table AEC reproducibility on the wall flag and compares COV to an empty cell.",
        ["wallAecRepro"] = "Excel compares COV to an empty criteria cell, so it always passes.",
        ["fieldIndicator"] = "Excel fails only when both errors are >= +0.8 in (AND, signed).",
        ["fieldAlignment"] = "Excel compares signed errors, so negative errors never fail.",
        ["kvpVsOutput"] = "Excel prints a fixed Pass; the suite records the slope as informational.",
        ["exposureVariability"] = "Excel prints a fixed Pass; the suite asks for a checklist answer.",
        ["ese"] = "Excel prints a fixed Pass; the suite compares each site ESD with its DRL.",
    };

    /// <summary>Reports filled in outside the template's design; the listed tests are not compared.</summary>
    private static readonly Dictionary<string, (string Why, string[] Tests)> CaseExceptions = new()
    {
        ["rad-10"] = ("Fixed-kV handheld: its ~60 kV exposures were entered in the 80 kV rows, which the Excel passes only "
                      + "through its one-sided kV check.", new[] { "kvpAccuracy", "hvl" }),
    };

    private static readonly Dictionary<string, string> SummaryRow = new()
    {
        ["kVp Reproducibility"] = "kvpRepro", ["kVp Accuracy"] = "kvpAccuracy", ["Timer Reproducibility"] = "timerRepro",
        ["Timer Accuracy"] = "timerAccuracy", ["kVp vs. mR/mAs"] = "kvpVsOutput", ["Half Value Later (HVL)"] = "hvl",
        ["Exposure Linearity (mR/mAs) at fixed kVp"] = "linearity", ["Exposure Variablility"] = "exposureVariability",
        ["Exposure Reproducibility"] = "exposureRepro", ["Wall AEC Balance"] = "wallAecBalance",
        ["Wall AEC Reproducibility"] = "wallAecRepro", ["Table AEC Balance"] = "tableAecBalance",
        ["Table AEC Reproducibility"] = "tableAecRepro", ["Light Field vs. Numerical Indicator Accuracy"] = "fieldIndicator",
        ["Light Field vs. X-Ray Field Alignment"] = "fieldAlignment", ["Light Field Indicator Brightness"] = "lightBrightness",
        ["Entrance Skin Exposure"] = "ese",
    };

    private static string RepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Olympus_2.sln"))) dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        return dir!;
    }

    internal static SuiteDefinition ReadSuite(string file)
    {
        var read = SuiteJson.Read(File.ReadAllText(Path.Combine(RepoRoot(), "PracticeSuites", "xray", file)));
        Assert.True(read.Ok, string.Join("; ", read.Errors.Select(e => $"{e.Path}: {e.Message}")));
        return read.Definition!;
    }

    internal static IEnumerable<JsonElement> Cases()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "practice-xray-golden.json")));
        return doc.RootElement.GetProperty("cases").EnumerateArray().Select(c => c.Clone()).ToList();
    }

    public static TheoryData<string> CaseIds() => new(Cases().Select(c => c.GetProperty("case").GetString()!));

    [Theory]
    [InlineData("xray-room.olympus-suite.json", "X-Ray (Room)", 20)]
    [InlineData("xray-portable.olympus-suite.json", "X-Ray (Portable)", 16)]
    public void The_suite_reads_and_has_no_validation_error(string file, string modality, int tests)
    {
        var definition = ReadSuite(file);
        Assert.Equal(tests, definition.Tests.Count);
        var errors = SuiteValidator.Validate(definition, modality: modality).Where(p => p.IsError).ToList();
        Assert.True(errors.Count == 0, string.Join("\n", errors.Select(e => $"{e.Code} {e.TestId}: {e.Message}")));
    }

    [Theory]
    [MemberData(nameof(CaseIds))]
    public void A_completed_report_gives_the_Excel_results(string caseId)
    {
        var c = Cases().Single(x => x.GetProperty("case").GetString() == caseId);
        var flags = c.GetProperty("flags");
        bool Flag(string name) => string.Equals(flags.GetProperty(name).GetString(), "Yes", StringComparison.OrdinalIgnoreCase);
        var skip = CaseExceptions.TryGetValue(caseId, out var exception) ? exception.Tests : Array.Empty<string>();
        var results = Evaluate(c, out _);
        var problems = new List<string>();

        // Unit capabilities: a "No" in the template is Not performed (N/A) here.
        foreach (var (flag, ids) in new[] { ("wallAec", new[] { "wallAecBalance", "wallAecRepro" }), ("tableAec", new[] { "tableAecBalance", "tableAecRepro" }),
                     ("timerControl", new[] { "timerAccuracy" }), ("masControl", new[] { "linearity" }) })
            foreach (var id in ids.Where(results.ContainsKey))
                if (results[id].NotApplicable == Flag(flag)) problems.Add($"{id}: applies should be {Flag(flag)}");

        // The Excel's own numbers.
        var x = c.GetProperty("excel");
        void Near(string id, double? expected, double scale = 1)
        {
            if (expected is null || skip.Contains(id) || !results.ContainsKey(id) || results[id].NotApplicable || results[id].MarkedNotPerformed) return;
            var actual = results[id].CompareValue ?? results[id].StoredValue;
            if (actual is null) { problems.Add($"{id}: no result ({results[id].Error?.Code} {results[id].Error?.Message})"); return; }
            if (Math.Abs(actual.Value - expected.Value * scale) > Tolerance * Math.Max(1, Math.Abs(expected.Value * scale)) + 0.006)
                problems.Add($"{id}: {actual:G6} vs Excel {expected * scale:G6}");
        }
        Near("kvpAccuracy", Numbers(x, "kvErr").Select(Math.Abs).DefaultIfEmpty().Max(), 100);
        Near("kvpRepro", Number(x, "kvCov80"), 100);
        if (Flag("timerControl")) Near("timerAccuracy", Numbers(x, "msErr").Select(Math.Abs).DefaultIfEmpty().Max(), 100);
        Near("timerRepro", Number(x, "msCov"), 100);
        Near("exposureRepro", Number(x, "reproCov"), 100);
        if (Numbers(x, "fit").Length == 2) Near("kvpVsOutput", Numbers(x, "fit")[0]);
        if (Number(x, "luxAvg") is { } lux) Near("lightBrightness", Math.Round(lux));
        Near("fieldAlignment", Number(x, "axisOffset"));
        var esd = Numbers(x, "esdMgy");
        if (esd.Length == 3 && !results["ese"].MarkedNotPerformed)
            for (var i = 0; i < 3; i++) Near(new[] { "eseLumbar", "eseChest", "eseAbdomen" }[i], esd[i]);

        // The Excel's pass/fail, except where the template itself is at fault.
        foreach (var row in x.GetProperty("summary").EnumerateObject())
        {
            if (!SummaryRow.TryGetValue(row.Name, out var id) || ExcelFaults.ContainsKey(id) || skip.Contains(id) || !results.ContainsKey(id)) continue;
            var excel = row.Value.ValueKind == JsonValueKind.String ? row.Value.GetString() : null;
            var mine = results[id].NotApplicable || results[id].MarkedNotPerformed ? "N/A" : results[id].Evaluation.Status == TestStatus.Pass ? "Pass"
                : results[id].Evaluation.Status == TestStatus.Fail ? "Fail" : results[id].Evaluation.Status;
            if (excel is "Pass" or "Fail" or "N/A" && excel != mine) problems.Add($"{id}: {mine} vs Excel {excel} ({results[id].Error?.Message})");
        }
        Assert.True(problems.Count == 0, $"{caseId} {c.GetProperty("make")} {c.GetProperty("model")}:\n" + string.Join("\n", problems));
    }

    internal static Dictionary<string, SuiteTestResult> Evaluate(JsonElement c, out ResolvedSuite resolved) =>
        Evaluate(c, out resolved, out _, out _, out _);

    internal static Dictionary<string, SuiteTestResult> Evaluate(JsonElement c, out ResolvedSuite resolved,
        out Dictionary<string, PageEntries> entries, out Dictionary<string, UnitAttributeValue> unitValues, out ISet<string> markedNotPerformed)
    {
        var flags = c.GetProperty("flags");
        var room = string.Equals(flags.GetProperty("wallAec").GetString(), "Yes", StringComparison.OrdinalIgnoreCase)
                   || string.Equals(flags.GetProperty("tableAec").GetString(), "Yes", StringComparison.OrdinalIgnoreCase);
        var definition = ReadSuite(room ? "xray-room.olympus-suite.json" : "xray-portable.olympus-suite.json");
        var make = c.GetProperty("make").GetString()!;
        var model = c.GetProperty("model").GetString()!;
        var unit = new Dictionary<string, UnitAttributeValue>(StringComparer.Ordinal)
        {
            ["make"] = new("Make", FormulaValue.Of(make)),
            ["model"] = new("Model", FormulaValue.Of(model)),
            ["selectableTimer"] = new("Selectable exposure time", FormulaValue.Of(Yes(flags, "timerControl"))),
            ["selectableMas"] = new("Selectable mAs", FormulaValue.Of(Yes(flags, "masControl"))),
        };
        if (room)
        {
            unit["aecWall"] = new("AEC on wall stand", FormulaValue.Of(Yes(flags, "wallAec")));
            unit["aecTable"] = new("AEC on table", FormulaValue.Of(Yes(flags, "tableAec")));
        }
        resolved = SuiteResolver.Resolve(definition, make, model, unit);
        unitValues = unit;
        entries = Entries(c);
        var pageEntries = entries;
        var pages = resolved.Pages.ToDictionary(p => p.Id, p => PageSlots.From(p, pageEntries.TryGetValue(p.Id, out var e) ? e : new PageEntries()), StringComparer.Ordinal);
        // An Excel "N/A" that no unit capability explains is the physicist's own Not performed mark.
        var marked = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in c.GetProperty("excel").GetProperty("summary").EnumerateObject())
            if (row.Value.ValueKind == JsonValueKind.String && row.Value.GetString() == "N/A" && SummaryRow.TryGetValue(row.Name, out var id)
                && resolved.Find(id)?.Test.Applies is null)
                marked.Add(id);
        markedNotPerformed = marked;
        return SuiteTestEvaluator.EvaluateSuite(resolved.TestList, definition.Constants,
            new Dictionary<string, IReadOnlyDictionary<string, string?>>(), notPerformed: marked, unit: unit, pages: pages).ToDictionary(r => r.TestId);
    }

    private static bool Yes(JsonElement flags, string name) =>
        string.Equals(flags.GetProperty(name).GetString(), "Yes", StringComparison.OrdinalIgnoreCase);

    /// <summary>The report's Data Entry readings, laid out on the suite's input pages.</summary>
    private static Dictionary<string, PageEntries> Entries(JsonElement c)
    {
        var pages = new Dictionary<string, PageEntries>(StringComparer.Ordinal);
        PageEntries Page(string id) => pages.TryGetValue(id, out var e) ? e : pages[id] = new PageEntries();
        void Cell(string page, string table, string col, int row, double? v) { if (v is { } d) Page(page).TableCell(table, col, row, S(d)); }
        void Single(string page, string cell, double? v) { if (v is { } d) Page(page).Cell(cell, S(d)); }

        // One shot table: shot 1 = 60 kV, shots 2 to 5 = the four 80 kV exposures, shot 6 = 100 kV, shot 7 = 120 kV. The fixture keeps the
        // Excel's own layout (a table per quantity, rows per station); a station's single reading goes on its first shot, HVL too.
        var st = c.GetProperty("stations");
        var kvSet = Numbers(st, "kvSet"); var mas = Numbers(st, "mas");
        var kvSingle = c.GetProperty("kvSingle");
        var ms = c.GetProperty("msSingle");
        var msSet = st.GetProperty("msSet").EnumerateArray().Select(e => e.ValueKind == JsonValueKind.Number ? e.GetDouble() : (double?)null).ToArray();
        var mR = st.GetProperty("mR").EnumerateArray().Select(e => e.ValueKind == JsonValueKind.Number ? e.GetDouble() : (double?)null).ToArray();
        int[][] stationShots = { new[] { 1 }, new[] { 2, 3, 4, 5 }, new[] { 6 }, new[] { 7 } };
        // The set values of every shot of the station: a unit without a selectable time has "N/A" for the set times, so Set Time keeps its default.
        for (var i = 0; i < 4; i++)
            foreach (var shot in stationShots[i])
            {
                Cell("technique", "shots", "kvp", shot, kvSet.ElementAtOrDefault(i));
                Cell("technique", "shots", "mas", shot, mas.ElementAtOrDefault(i));
                if (msSet.Length == 4) Cell("technique", "shots", "ms", shot, msSet[i]);
            }
        Cell("technique", "shots", "mkvp", 1, Number(kvSingle, "60"));
        var kv80 = Numbers(c, "kv80"); for (var j = 0; j < kv80.Length; j++) Cell("technique", "shots", "mkvp", 2 + j, kv80[j]);
        Cell("technique", "shots", "mkvp", 6, Number(kvSingle, "100"));
        Cell("technique", "shots", "mkvp", 7, Number(kvSingle, "120"));
        Cell("technique", "shots", "mms", 1, Number(ms, "ms60"));
        var ms100 = Numbers(c, "ms100"); for (var j = 0; j < ms100.Length; j++) Cell("technique", "shots", "mms", 2 + j, ms100[j]);
        Cell("technique", "shots", "mms", 6, Number(ms, "ms100kv"));
        Cell("technique", "shots", "mms", 7, Number(ms, "ms120"));
        Cell("technique", "shots", "mr", 1, mR[0]);
        var mR80 = Numbers(c, "mR80"); for (var j = 0; j < mR80.Length; j++) Cell("technique", "shots", "mr", 2 + j, mR80[j]);
        Cell("technique", "shots", "mr", 6, mR[2]);
        Cell("technique", "shots", "mr", 7, mR[3]);
        var hvl = Numbers(st, "hvl"); for (var i = 0; i < hvl.Length; i++) Cell("technique", "shots", "hvl", stationShots[i][0], hvl[i]);
        // Linearity
        Single("linearity", "kvp", Number(c, "linKvp"));
        var r = 0;
        foreach (var prop in new[] { "linLarge", "linSmall" })
        {
            foreach (var row in c.GetProperty(prop).EnumerateArray())
            {
                r++;
                var v = row.EnumerateArray().Select(e => e.ValueKind == JsonValueKind.Number ? e.GetDouble() : (double?)null).ToArray();
                if (v[1] is null) continue;
                Cell("linearity", "steps", "mas", r, v[0]); Cell("linearity", "steps", "mr", r, v[1]);
            }
        }
        // AEC
        foreach (var (prop, page) in new[] { ("wallAec", "aecWall"), ("tableAec", "aecTable") })
        {
            var a = c.GetProperty(prop);
            Cell(page, "setup", "kvp", 1, Number(a, "kvp")); Cell(page, "setup", "sid", 1, Number(a, "sid"));
            r = 0;
            foreach (var row in a.GetProperty("rows").EnumerateArray())
            {
                r++;
                var v = row.EnumerateArray().Select(e => e.ValueKind == JsonValueKind.Number ? e.GetDouble() : (double?)null).ToArray();
                var cols = new[] { "mrL", "masL", "mrC", "masC", "mrR", "masR" };
                for (var k = 0; k < 6; k++) Cell(page, "exposures", cols[k], r, v[k]);
            }
        }
        // Collimator
        var units = c.GetProperty("collUnits").GetString();
        if (units is not null) { Page("collimator").TableCell("indicator", "units", 1, units.Trim()); Page("collimator").TableCell("indicator", "units", 2, units.Trim()); }
        var coll = Numbers(c, "coll");
        for (var i = 0; i < coll.Length; i++) Cell("collimator", "indicator", i % 2 == 0 ? "indicated" : "measured", i / 2 + 1, coll[i]);
        var lux = Numbers(c, "lux"); for (var i = 0; i < lux.Length; i++) Cell("collimator", "lux", "lux", i + 1, lux[i]);
        var ticks = Numbers(c, "ticks"); for (var i = 0; i < ticks.Length; i++) Cell("collimator", "edges", "ticks", i + 1, ticks[i]);
        // ESE site protocols
        var ese = c.GetProperty("ese"); var exam = 0;
        foreach (var name in new[] { "lspine", "chest", "abdomen" })
        {
            exam++;
            var v = ese.GetProperty(name).EnumerateArray().Select(e => e.ValueKind == JsonValueKind.Number ? e.GetDouble() : (double?)null).ToArray();
            Cell("ese", "exams", "kvp", exam, v[0]); Cell("ese", "exams", "mas", exam, v[1]); Cell("ese", "exams", "sid", exam, v[2]);
        }
        return pages;
    }

    private static string S(double v) => v.ToString("R", CultureInfo.InvariantCulture);
    private static double? Number(JsonElement e, string name) =>
        e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number ? p.GetDouble() : null;
    private static double[] Numbers(JsonElement e, string name) =>
        e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Array
            ? p.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Number).Select(x => x.GetDouble()).ToArray() : Array.Empty<double>();
}
