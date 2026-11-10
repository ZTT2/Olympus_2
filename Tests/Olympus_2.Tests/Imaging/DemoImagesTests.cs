using FellowOakDicom;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;

namespace Olympus_2.Tests.Imaging;

/// <summary>Synthetic image series in the demonstration data (plan B, Task B14; spec §7, ruling R2).</summary>
public class DemoImagesTests
{
    public DemoImagesTests() => TestEnvironment.UseInvariantNumbers();

    private static readonly DateTime Today = new(2026, 11, 6);

    private static DemoDataResult AddDemo()
    {
        TestingTestData.AddSite(DemoDataService.MainSite);
        TestingTestData.AddSite(DemoDataService.SecondSite);
        return DemoDataService.Add(Today);
    }

    private static Units Unit(string serial) => EquipmentManager.GetUnits().First(u => u.SerialNumber == serial);

    internal static int SeriesCount() => Db.Query("SELECT COUNT(*) FROM ImageSeries", r => r.Int(0) ?? 0).Single();

    /// <summary>Mean HU of a 9 × 9 pixel square at the centre of the middle slice.</summary>
    private static async Task<double> CentreMean(ImageSeries s)
    {
        var scan = await DicomSeriesLoader.ScanAsync(new[] { ImageSeriesManager.FullFolder(s) }, null, TestContext.Current.CancellationToken);
        var series = Assert.Single(scan.Series);
        var (header, frame) = series.FrameAt(series.FrameCount / 2);
        var f = DicomPixelLoader.Load(header, frame);
        double sum = 0;
        for (var y = f.Height / 2 - 4; y <= f.Height / 2 + 4; y++)
        for (var x = f.Width / 2 - 4; x <= f.Width / 2 + 4; x++)
            sum += f.Values[y * f.Width + x];
        return sum / 81;
    }

    /// <summary>What the demonstration data logged about series it could not save (it carries on without them).</summary>
    private static string NotSavedLog()
    {
        if (!File.Exists(LogService.CurrentFile)) return "No log.";
        using var stream = new FileStream(LogService.CurrentFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var lines = new StreamReader(stream).ReadToEnd().Split('\n');
        var at = Array.FindLastIndex(lines, l => l.Contains("was not saved"));
        return at < 0 ? "Nothing logged." : string.Join(" | ", lines.Skip(at).Take(12).Select(l => l.Trim()));
    }

    private static async Task AssertAddedWithBaselines(DemoDataResult result)
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var result = AddDemo();
        Assert.True(result.ImageSeries > 0, result.Message);
        Assert.Equal(result.ImageSeries, SeriesCount());
        Assert.Contains("image series", result.Message);

        foreach (var serial in new[] { "DEMO-CT-401", "DEMO-CT-402", "DEMO-CT-904" })
        {
            var unit = Unit(serial);
            var sessions = TestManager.GetSessions(unit.id!.Value);
            var series = ImageSeriesManager.ForUnit(unit.id!.Value).Where(s => s.Kind == SeriesKinds.Test).ToList();
            foreach (var setting in new[] { DemoDataService.AcrCtSetting, DemoDataService.WaterSetting })
            {
                var ofSetting = series.Where(s => s.ScanSetting == setting).ToList();
                Assert.True(sessions.Count == ofSetting.Count, $"{serial} {setting}: {sessions.Count} sessions, {ofSetting.Count} series. " + NotSavedLog());
                Assert.All(ofSetting, s => Assert.NotNull(s.TestSessionId));
                var baseline = Assert.Single(ofSetting, s => s.IsBaseline);
                Assert.Equal(sessions.Min(x => x.TestDate).Date, baseline.AcquisitionDate?.Date);
                Assert.Equal(baseline.Id, ImageSeriesManager.BaselineFor(unit.id!.Value, setting)?.Id);
            }
            Assert.Equal(8, series.First(s => s.ScanSetting == DemoDataService.AcrCtSetting).ImageCount);
            Assert.Equal(4, series.First(s => s.ScanSetting == DemoDataService.WaterSetting).ImageCount);
        }

        var mr = ImageSeriesManager.ForUnit(Unit("DEMO-MR-501").id!.Value);
        Assert.Contains(mr, s => s.ScanSetting == DemoDataService.AcrT1Setting && s.Modality == "MR");
        Assert.Contains(mr, s => s.ScanSetting == DemoDataService.AcrT2Setting && s.Modality == "MR");

        var ct402 = Unit("DEMO-CT-402");
        var artifact = Assert.Single(ImageSeriesManager.ForUnit(ct402.id!.Value), s => s.Kind == SeriesKinds.Artifact);
        Assert.Equal("Ring artifact at the isocentre", artifact.Description);
        var openIssue = TestIssues.Get(ct402.id!.Value).FirstOrDefault();
        Assert.Equal(openIssue?.Id, artifact.TestIssueId);

        // DEMO-CT-401's latest year drifted by +6 HU in the disc; the baseline didn't.
        var acr401 = ImageSeriesManager.ForUnit(Unit("DEMO-CT-401").id!.Value).Where(s => s.ScanSetting == DemoDataService.AcrCtSetting).ToList();
        var baselineMean = await CentreMean(acr401.Single(s => s.IsBaseline));
        var latestMean = await CentreMean(acr401.OrderByDescending(s => s.AcquisitionDate).First());
        Assert.Equal(100, baselineMean, 1);
        Assert.Equal(106, latestMean, 1);
    }

    private static async Task AssertAnonymised()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        AddDemo();
        var units = EquipmentManager.GetUnits().Where(u => u.SerialNumber!.StartsWith(DemoDataService.SerialPrefix)).ToList();
        var checkedFiles = 0;
        foreach (var s in units.SelectMany(u => ImageSeriesManager.ForUnit(u.id!.Value)))
        {
            Assert.True(s.Anonymised);
            foreach (var f in ImageSeriesManager.Files(s.Id))
            {
                var ds = (await DicomFile.OpenAsync(ImageSeriesManager.FullPath(f))).Dataset;
                Assert.Equal(s.Kind == SeriesKinds.Artifact ? DicomAnonymiser.ArtifactName : DicomAnonymiser.TestSeriesName,
                    ds.GetSingleValueOrDefault(DicomTag.PatientName, ""));
                Assert.NotEqual(SyntheticDicom.PatientId, ds.GetSingleValueOrDefault(DicomTag.PatientID, ""));
                Assert.False(ds.Contains(DicomTag.InstitutionName) && ds.GetSingleValueOrDefault(DicomTag.InstitutionName, "") == SyntheticDicom.Institution);
                checkedFiles++;
            }
        }
        Assert.True(checkedFiles > 50, $"{checkedFiles} files checked");
    }

    private static HashSet<string> TempFolders() =>
        Directory.Exists(DemoDataService.ImageTempRoot) ? Directory.GetFileSystemEntries(DemoDataService.ImageTempRoot).ToHashSet() : new HashSet<string>();

    private static void AssertRemoved(HashSet<string> tempBefore)
    {
        using var db = TestDatabase.Create(includeSuites: true);
        AddDemo();
        var unitIds = EquipmentManager.GetUnits().Where(u => u.SerialNumber!.StartsWith(DemoDataService.SerialPrefix))
            .Select(u => u.id!.Value).ToList();
        Assert.Contains(unitIds, id => Directory.Exists(Path.Combine(GlobalConfig.assetPath_Images, id.ToString())));

        DemoDataService.Remove();

        Assert.Equal(0, SeriesCount());
        Assert.Equal(0, Db.Query("SELECT COUNT(*) FROM ImageSeriesFiles", r => r.Int(0) ?? 0).Single());
        Assert.Equal(0, Db.Query("SELECT COUNT(*) FROM ImageAnnotations", r => r.Int(0) ?? 0).Single());
        Assert.All(unitIds, id => Assert.False(Directory.Exists(Path.Combine(GlobalConfig.assetPath_Images, id.ToString()))));
        // Nothing this run wrote is left in the temporary folder (another Olympus on this computer may be using it too).
        Assert.Empty(TempFolders().Except(tempBefore));
    }

    [Fact]
    // Over 3 s: generating the synthetic DICOM series. One test, in order: series folders are keyed by unit id under one
    // folder for the whole run, so the removal must follow the checks on the same database.
    public async Task Demo_add_creates_anonymised_series_and_baselines_and_remove_deletes_them()
    {
        using var db = TestDatabase.Create();
        var tempBefore = TempFolders();
        var result = AddDemo();

        await AssertAddedWithBaselines(result);
        await AssertAnonymised();
        AssertRemoved(tempBefore);
    }

    [Fact]
    public void Adding_demonstration_data_leaves_another_runs_temporary_series_alone()
    {
        // The temporary folder is shared by every Olympus on the computer (and every test run): a series another
        // run is writing there must survive this run finishing. It used to be deleted with everything else.
        var theirs = Path.Combine(DemoDataService.ImageTempRoot, "other-run-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(theirs);
        var file = Path.Combine(theirs, "0001.dcm");
        File.WriteAllBytes(file, new byte[] { 1 });
        try
        {
            using var db = TestDatabase.Create();
            TestingTestData.AddSite(DemoDataService.MainSite);
            TestingTestData.AddSite(DemoDataService.SecondSite);

            Assert.True(DemoDataService.Add(Today, includeImages: false).Units > 0);
            Assert.True(File.Exists(file));

            DemoDataService.Remove();
            Assert.True(File.Exists(file));
        }
        finally
        {
            Directory.Delete(theirs, true);
        }
    }
}
