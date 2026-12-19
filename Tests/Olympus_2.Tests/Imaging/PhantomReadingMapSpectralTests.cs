using System.Globalization;
using Olympus.PhantomQa;
using Olympus.PhantomQa.Ct;
using Olympus.Simulation.Criteria;
using Olympus_2.Data;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Tests.Imaging;

/// <summary>Phantom reading fill for the spectral insert analysis (B4.01): a multi-energy phantom's inserts into the CT suite's Spectral CT tables.</summary>
public class PhantomReadingMapSpectralTests
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    private static IReadOnlyList<SuitePage> CtPages()
    {
        var file = PracticeDefaults.Files.Single(f => f.Modality == Modalities.CT).SuiteFile;
        return SuiteJson.ReadFile(PracticeDefaults.ReadResource(file)).Result.Definition!.Pages;
    }

    private static PhantomFillSource Source(SpectralMapKind kind, double? kev, params double[] means)
    {
        var readings = new Dictionary<string, double> { [SpectralInsertAnalyzer.KindReading] = (int)kind, [SpectralInsertAnalyzer.CountReading] = means.Length };
        if (kev is { } k) readings[SpectralInsertAnalyzer.KevReading] = k;
        for (int i = 0; i < means.Length; i++) readings[PhantomReadings.Mean(SpectralInsertAnalyzer.InsertRoi(i + 1))] = means[i];
        return new PhantomFillSource($"MECT {kind}", SpectralInsertAnalyzer.AnalyzerId, ProtocolFamily.AdultAbdomen, new Dictionary<string, double>(),
            new Dictionary<string, double>(), readings, "MECT");
    }

    private static PhantomFillPlan Plan(params PhantomFillSource[] sources) =>
        PhantomReadingMap.Plan(sources, CtPages(), (_, _, _, _) => null, Culture);

    [Fact]
    public void Each_map_fills_its_own_table_row_by_insert_number()
    {
        var plan = Plan(Source(SpectralMapKind.Monoenergetic, 70, 251.4, -88.2), Source(SpectralMapKind.Iodine, null, 2.04, 4.87, 10.3),
            Source(SpectralMapKind.EffectiveZ, null, 8.61));

        string Cell(string table, int row, string column) => plan.Cells.Single(c => c.TableId == table && c.Row == row && c.ColumnId == column).New;
        Assert.Equal("251.4", Cell("vmi", 1, "meas"));
        Assert.Equal("-88.2", Cell("vmi", 2, "meas"));
        Assert.Equal("70", Cell("vmi", 2, "kev"));
        Assert.Equal("10.30", Cell("iodine", 3, "meas"));
        Assert.Equal("8.61", Cell("zeff", 1, "meas"));
        Assert.Equal(new[] { "Yes", "Yes", "Yes" }, Enumerable.Range(1, 3).Select(r => Cell("tested", r, "performed")));
        Assert.Equal(2 * 2 + 3 + 1 + 3, plan.Cells.Count);
        Assert.All(plan.Cells, c => Assert.Equal("spectral", c.PageId));
        Assert.Empty(plan.Notes);
    }

    [Fact]
    public void The_CT_suite_has_the_spectral_tests_and_their_editable_limits()
    {
        var definition = SuiteJson.ReadFile(PracticeDefaults.ReadResource(PracticeDefaults.Files.Single(f => f.Modality == Modalities.CT).SuiteFile)).Result.Definition!;
        foreach (string id in new[] { "spectralVmi", "spectralIodine", "spectralZeff" })
            Assert.False(string.IsNullOrEmpty(definition.Tests.Single(t => t.Id == id).Applies));
        foreach (string c in new[] { "vmiTol", "iodineAbsTol", "iodineRelTol", "zeffTol" }) Assert.Contains(definition.Constants, k => k.Id == c);
    }
}
