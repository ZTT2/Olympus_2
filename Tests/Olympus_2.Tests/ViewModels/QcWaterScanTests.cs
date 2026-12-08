using System.Globalization;
using Avalonia.Headless.XUnit;
using Olympus.PhantomQa.Ct;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Qc;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Daily QC from a water scan (ADD-015 Phase 3): which checks a water phantom analysis fills, and the QC page's fill.</summary>
public class QcWaterScanTests
{
    private static StoredPhantomAnalysis Analysis(Dictionary<string, double>? confirmed = null) =>
        new(WaterCtAnalyzer.AnalyzerId, WaterCtAnalyzer.DailyPreset, new Dictionary<string, int>(),
            new Dictionary<string, double> { [WaterCtAnalyzer.WaterTest] = 1.23, [WaterCtAnalyzer.NoiseTest] = 4.56, [WaterCtAnalyzer.UniformityTest] = 2.04 },
            confirmed ?? new Dictionary<string, double>(), DateTime.UtcNow);

    [Theory]
    [InlineData("Water phantom: mean CT number", QcScanMeasure.WaterMean)]
    [InlineData("Water phantom: noise (SD)", QcScanMeasure.Noise)]
    [InlineData("Water mean", QcScanMeasure.WaterMean)]
    [InlineData("Uniformity (edge − centre)", QcScanMeasure.Uniformity)]
    [InlineData("Artifacts seen (0 = none, 1 = yes)", QcScanMeasure.Artifacts)]
    [InlineData("Laser alignment", null)]
    public void A_check_name_says_what_a_water_scan_fills(string name, QcScanMeasure? expected) =>
        Assert.Equal(expected, QcWaterScan.MeasureFor(name));

    [Fact]
    public void The_values_are_HU_to_one_decimal_and_artifacts_wait_for_confirmation()
    {
        var c = CultureInfo.InvariantCulture;
        Assert.Equal("1.2", QcWaterScan.Value("Water phantom: mean CT number", Analysis(), c));
        Assert.Equal("4.6", QcWaterScan.Value("Water phantom: noise (SD)", Analysis(), c));
        Assert.Null(QcWaterScan.Value("Artifacts seen", Analysis(), c));
        Assert.Equal("0", QcWaterScan.Value("Artifacts seen", Analysis(new() { [WaterCtAnalyzer.ArtifactsTest] = 0 }), c));
        Assert.Null(QcWaterScan.Value("Laser alignment", Analysis(), c));
    }

    [AvaloniaFact]
    public async Task The_QC_page_fills_open_checks_keeps_typed_values_and_links_the_scan_to_the_first_record()
    {
        using var db = TestDatabase.Create();
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            var (site, _) = db.AddSiteAndUnit();
            EquipmentManager.AddUnit(new Units
            {
                SiteID = site.SiteID, Modality = Modalities.CT, Make = "Siemens", Model = "go.Top", SerialNumber = "CT-1", Room = "CT", Department = "Radiology"
            });
            var unitId = EquipmentManager.GetUnits().Single(u => u.SerialNumber == "CT-1").id!.Value;
            var checks = QualityControl.StandardChecks(Modalities.CT);
            foreach (var check in checks)
            {
                check.UnitId = unitId;
                check.CreatedDate = DateTime.Today;
                check.WorkingDays = QcWorkingDays.EveryDay;
            }
            QualityControl.AddChecks(checks);
            var seriesId = ImageSeriesManagerTests.Register(unitId);
            GlobalConfig.currentUser = new User { UserId = 97, Username = "phys.qc", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };

            var page = new QualityControlViewModel { WaterScanAnalysisOf = _ => Task.FromResult<StoredPhantomAnalysis?>(Analysis()) };
            page.SelectedSite = page.Sites.Single(s => s.SiteID == site.SiteID);
            page.SelectedUnit = page.Units.Single(u => u.Unit.id == unitId);
            Assert.True(page.CanFillFromWaterScan);
            QcCheckRow Row(string name) => page.Checks.Single(c => c.Name.Contains(name, StringComparison.Ordinal));
            Row("noise").Value = "5";   // typed before the fill: kept

            await page.FillFromWaterScanAsync(ImageSeriesManager.Get(seriesId)!);

            Assert.Equal("1.2", Row("mean CT number").Value);
            Assert.Equal("5", Row("noise").Value);
            Assert.True(string.IsNullOrEmpty(Row("Artifacts").Value));

            page.SelectedCheck = Row("mean CT number");
            Row("mean CT number").RecordCommand.Execute(null);

            var recordId = QualityControl.History(page.Checks.Single(c => c.Name.Contains("mean CT number", StringComparison.Ordinal)).Check.Id!.Value).Single().Id;
            Assert.Equal(recordId, ImageSeriesManager.Get(seriesId)!.QcRecordId);
            Assert.NotEqual("4.6", Row("noise").Value);                 // the typed check never takes the scan's value
        }
        finally
        {
            GlobalConfig.currentUser = null;
            CultureInfo.CurrentCulture = culture;
        }
    }
}
