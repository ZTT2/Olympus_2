using Avalonia.Headless.XUnit;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Imaging;

/// <summary>Suggest scan setting and linked test on Save series (DCM.08).</summary>
public class SaveSeriesSuggestionTests
{
    private static readonly string[] CtOptions = ["ACR – Adult Head", "ACR – Adult Abdomen", "ACR – Pediatric Head", "ACR – Pediatric Abdomen", "Daily water", "Chest routine"];

    [Theory]
    [InlineData("CT", "ACR 464 Head", null, "ACR – Adult Head")]
    [InlineData("CT", "ACR phantom", "PED ABDOMEN QA", "ACR – Pediatric Abdomen")]
    [InlineData("CT", "Daily QA water", null, "Daily water")]
    [InlineData("CT", "chest routine", null, "Chest routine")]   // a scan setting the unit already has, spelled as it is there
    [InlineData("CT", "Head routine", null, null)]               // no phantom named, no scan setting of that name
    [InlineData("MR", "ACR T1", null, null)]
    public void The_header_names_the_phantom_and_protocol(string modality, string description, string? study, string? expected) =>
        Assert.Equal(expected, SaveSeriesSuggestion.ScanSetting(modality, description, study, CtOptions));

    [Fact]
    public void The_open_session_closest_to_the_acquisition_date_is_suggested()
    {
        var open = new[] { new OpenSessionChoice(1, new DateTime(2026, 1, 10)), new OpenSessionChoice(2, new DateTime(2026, 12, 1)) };
        Assert.Equal(2, SaveSeriesSuggestion.Session(open, new DateTime(2026, 11, 20))!.Id);
        Assert.Equal(1, SaveSeriesSuggestion.Session(open, new DateTime(2026, 2, 1))!.Id);
        Assert.Equal(2, SaveSeriesSuggestion.Session(open, null)!.Id);
        Assert.Null(SaveSeriesSuggestion.Session([], DateTime.Today));
    }

    [AvaloniaFact]
    public async Task Use_suggestion_fills_the_scan_setting_and_links_the_open_test()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var draft = TestingTestData.CompleteSession(unit, new DateTime(2026, 12, 1), status: TestSession.Draft);
        using var t = new TempFolder();
        SyntheticDicom.WriteCtSeries(t.Path, 2, size: 16, seriesDescription: "ACR Head 464", studyDate: new DateTime(2026, 12, 2));
        var scan = await DicomSeriesLoader.ScanAsync([t.Path], null, TestContext.Current.CancellationToken);

        var vm = new SaveSeriesViewModel(new DialogManager(), scan.Series);
        vm.SelectedSite = vm.Sites.Single(s => s.SiteID == site.SiteID);
        vm.SelectedUnit = vm.Units.Single(u => u.id == unit.id);

        Assert.True(vm.HasSuggestion, "no suggestion for an ACR head series with an open test");
        Assert.Contains("ACR – Adult Head", vm.SuggestionText);
        Assert.Null(vm.SelectedSession?.Id);   // nothing is filled until the user says so
        vm.UseSuggestionCommand.Execute(null);
        Assert.Equal("ACR – Adult Head", vm.Rows.Single().ScanSetting);
        Assert.Equal(draft.Id, vm.SelectedSession?.Id);
        Assert.False(vm.HasSuggestion);
    }
}
